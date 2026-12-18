using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pragmatic.Persistence.EFCore.Diagnostics;
using Pragmatic.Telemetry;
using Pragmatic.Telemetry.Conventions;

namespace Pragmatic.Persistence.EFCore.Bulk;

public static partial class BulkExecutor
{
    private static async Task<int> ExecuteInsertCoreAsync<T>(
        DbContext db,
        IReadOnlyList<T> entities,
        BulkEntityDescriptor<T> descriptor,
        BulkSqlTemplates templates,
        DateTimeOffset? auditTimestamp,
        string? auditUserId,
        BulkInsertOptions options,
        CancellationToken ct) where T : class
    {
        if (templates.InsertColumns.Length == 0)
            return 0;

        // The raw-ADO bulk path bypasses SaveChanges, so TenantInterceptor never runs: the generated repository, which is handed the
        // tenant context, gives a tenant row its tenant before calling here.

        var entityName = typeof(T).Name;
        using var activity = PersistenceDiagnostics.ActivitySource.StartActivity($"BulkInsert.{entityName}");
        activity?.SetTag(DbTags.Operation, "INSERT");
        activity?.SetTag(DbTags.CollectionName, entityName);
        activity?.SetTag(DbTags.BulkBatchSize, options.BatchSize);
        activity?.SetTag(DbTags.BulkEntityCount, entities.Count);

        PersistenceDiagnostics.BulkOperations.Add(1,
            new KeyValuePair<string, object?>("operation", "insert"),
            new KeyValuePair<string, object?>("entity", entityName));

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var totalAffected = 0;
            var connection = db.Database.GetDbConnection();

            // Open the shared EF connection only if we found it closed and
            // restore it in finally — otherwise an exception between Open and
            // the next caller would leave a pooled connection in Open state
            // (subtle leak under pressure).
            var openedHere = connection.State != ConnectionState.Open;
            if (openedHere)
                await connection.OpenAsync(ct).ConfigureAwait(false);

            // Atomicity across batches: when the caller has no ambient transaction and the insert
            // spans more than one batch, open a local transaction so a mid-batch failure rolls back
            // all batches instead of leaving a partial commit. A caller-supplied transaction is
            // reused as-is (the caller owns commit/rollback).
            var ambientTransaction = db.Database.CurrentTransaction;
            var spansMultipleBatches = entities.Count > options.BatchSize;
            DbTransaction? localTransaction = null;
            if (ambientTransaction is null && spansMultipleBatches)
                localTransaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

            try
            {
                var activeTransaction = ambientTransaction?.GetDbTransaction() ?? localTransaction;

                for (var offset = 0; offset < entities.Count; offset += options.BatchSize)
                {
                    var batchSize = Math.Min(options.BatchSize, entities.Count - offset);

                    var cmd = connection.CreateCommand();
                    await using (cmd.ConfigureAwait(false))
                    {
                        cmd.CommandTimeout = options.CommandTimeout;
                        cmd.Transaction = activeTransaction;

                        // Cached prefix + dynamic value rows
                        var sb = new StringBuilder(
                            templates.InsertSqlPrefix.Length + batchSize * templates.InsertColumns.Length * 10);
                        sb.Append(templates.InsertSqlPrefix);
                        AppendValueRows(sb, cmd, templates.InsertColumns, templates, entities, descriptor, offset, batchSize,
                            auditTimestamp, auditUserId);

                        cmd.CommandText = sb.ToString();
                        totalAffected += await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                    }
                }

                if (localTransaction is not null)
                    await localTransaction.CommitAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                if (localTransaction is not null)
                    await localTransaction.RollbackAsync(ct).ConfigureAwait(false);
                throw;
            }
            finally
            {
                if (localTransaction is not null)
                    await localTransaction.DisposeAsync().ConfigureAwait(false);

                if (openedHere && connection.State == ConnectionState.Open)
                    await connection.CloseAsync().ConfigureAwait(false);
            }

            stopwatch.Stop();
            PersistenceDiagnostics.BulkInsertDuration.Record(stopwatch.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("entity", entityName),
                new KeyValuePair<string, object?>("result", "success"));
            activity?.SetTag(DbTags.RowsAffected, totalAffected);
            activity?.SetSuccess();

            return totalAffected;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            PersistenceDiagnostics.BulkFailures.Add(1,
                new KeyValuePair<string, object?>("operation", "insert"),
                new KeyValuePair<string, object?>("entity", entityName));
            PersistenceDiagnostics.BulkInsertDuration.Record(stopwatch.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("entity", entityName),
                new KeyValuePair<string, object?>("result", "failure"));
            activity?.RecordException(ex);
            throw;
        }
    }

    /// <summary>
    ///     Appends parameterized value rows: "(@p0_0, @p0_1), (@p1_0, @p1_1), ..."
    ///     Shared by INSERT and UPSERT — the only per-batch dynamic part of the SQL.
    /// </summary>
    private static void AppendValueRows<T>(
        StringBuilder sb,
        DbCommand cmd,
        (string PropertyName, string ColumnName, BulkColumnRole Role)[] insertColumns,
        BulkSqlTemplates templates,
        IReadOnlyList<T> entities,
        BulkEntityDescriptor<T> descriptor,
        int offset,
        int batchSize,
        DateTimeOffset? auditTimestamp,
        string? auditUserId) where T : class
    {
        for (var row = 0; row < batchSize; row++)
        {
            if (row > 0)
                sb.Append(", ");
            sb.Append('(');

            var entity = entities[offset + row];
            for (var col = 0; col < insertColumns.Length; col++)
            {
                if (col > 0)
                    sb.Append(", ");
                var paramName = $"@p{row}_{col}";
                if (templates.StoreCasts.TryGetValue(insertColumns[col].PropertyName, out var storeType))
                    sb.Append("CAST(").Append(paramName).Append(" AS ").Append(storeType).Append(')');
                else
                    sb.Append(paramName);

                var value = ResolveInsertValue(entity, insertColumns[col], descriptor, auditTimestamp, auditUserId);

                // The value as the column stores it, converted the way EF Core's own save would.
                if (value is not null && templates.Converters.TryGetValue(insertColumns[col].PropertyName, out var converter))
                    value = converter.ConvertToProvider(value);

                AddParameter(cmd, paramName, value);
            }

            sb.Append(')');
        }
    }


    private static object? ResolveInsertValue<T>(
        T entity,
        (string PropertyName, string ColumnName, BulkColumnRole Role) column,
        BulkEntityDescriptor<T> descriptor,
        DateTimeOffset? auditTimestamp,
        string? auditUserId) where T : class
    {
        return column.Role switch
        {
            // InsertOnly: CreatedAt -> auditTimestamp, CreatedBy -> auditUserId
            BulkColumnRole.InsertOnly when column.PropertyName.Equals("CreatedAt", StringComparison.Ordinal)
                => (object?)auditTimestamp ?? descriptor.ReadValue(entity, column.PropertyName),
            BulkColumnRole.InsertOnly when column.PropertyName.Equals("CreatedBy", StringComparison.Ordinal)
                => (object?)auditUserId ?? descriptor.ReadValue(entity, column.PropertyName),
            // SoftDelete defaults: IsDeleted=false, DeletedAt=null, DeletedBy=null
            BulkColumnRole.SoftDelete when column.PropertyName.Equals("IsDeleted", StringComparison.Ordinal)
                => false,
            BulkColumnRole.SoftDelete => null,
            // Key, LogicKey, Regular: read from entity
            _ => descriptor.ReadValue(entity, column.PropertyName),
        };
    }
}
