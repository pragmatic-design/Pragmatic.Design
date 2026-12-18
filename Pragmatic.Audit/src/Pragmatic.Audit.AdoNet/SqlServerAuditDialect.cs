namespace Pragmatic.Audit.AdoNet;

/// <summary>SQL Server statements for the ADO.NET audit writer.</summary>
public sealed class SqlServerAuditDialect : IAuditSqlDialect
{
    /// <inheritdoc />
    public string InsertEntry =>
        """
        INSERT INTO [__AuditEntries]
            ([SegmentId],[OccurredAt],[Category],[Operation],[ActorRef],[SubjectRef],[TenantId],
             [CorrelationId],[BusinessOperation],[OnBehalfOfRef],[OriginOperation],[TargetType],[TargetId],[Outcome],[ValueHash],[Detail])
        VALUES (@segmentId,@occurredAt,@category,@operation,@actorRef,@subjectRef,@tenantId,
                @correlationId,@businessOperation,@onBehalfOfRef,@originOperation,@targetType,@targetId,@outcome,@valueHash,@detail)
        """;

    /// <summary>
    ///     Inserts only when absent.
    /// </summary>
    /// <remarks>
    ///     Written as a guarded INSERT rather than MERGE: MERGE on SQL Server has a documented history
    ///     of concurrency defects, and the primary key makes a losing race a duplicate-key error rather
    ///     than a wrong row — which is why it is caught and ignored by the writer.
    /// </remarks>
    public string UpsertSegment =>
        """
        IF NOT EXISTS (SELECT 1 FROM [__AuditSegments] WHERE [SegmentId] = @segmentId)
            INSERT INTO [__AuditSegments] ([SegmentId],[OpenedAt],[EntryCount])
            VALUES (@segmentId,@openedAt,0)
        """;

    /// <inheritdoc />
    public string SelectSegmentSealed =>
        "SELECT [SealedAt] FROM [__AuditSegments] WHERE [SegmentId] = @segmentId";

    /// <inheritdoc />
    /// <remarks>
    ///     SQL Server has no CREATE TABLE IF NOT EXISTS, so each statement is guarded by its own
    ///     existence check rather than relying on the batch failing harmlessly.
    /// </remarks>
    public string CreateSchema =>
        """
        IF OBJECT_ID(N'[__AuditSegments]', N'U') IS NULL
        CREATE TABLE [__AuditSegments] (
            [SegmentId] VARCHAR(32) PRIMARY KEY,
            [OpenedAt] BIGINT NOT NULL,
            [SealedAt] BIGINT NULL,
            [EntryCount] INT NOT NULL,
            [MerkleRoot] VARBINARY(MAX) NULL,
            [PreviousHash] VARBINARY(MAX) NULL,
            [SegmentHash] VARBINARY(MAX) NULL
        );
        IF OBJECT_ID(N'[__AuditEntries]', N'U') IS NULL
        CREATE TABLE [__AuditEntries] (
            [Seq] BIGINT IDENTITY(1,1) PRIMARY KEY,
            [SegmentId] VARCHAR(32) NOT NULL,
            [OccurredAt] BIGINT NOT NULL,
            [Category] INT NOT NULL,
            [Operation] NVARCHAR(128) NOT NULL,
            [ActorRef] NVARCHAR(128) NULL,
            [SubjectRef] NVARCHAR(128) NULL,
            [TenantId] NVARCHAR(128) NULL,
            [CorrelationId] NVARCHAR(64) NULL,
            [BusinessOperation] NVARCHAR(256) NULL,
            [OnBehalfOfRef] NVARCHAR(128) NULL,
            [OriginOperation] NVARCHAR(256) NULL,
            [TargetType] NVARCHAR(256) NULL,
            [TargetId] NVARCHAR(128) NULL,
            [Outcome] INT NOT NULL,
            [ValueHash] VARBINARY(MAX) NULL,
            [Detail] NVARCHAR(2048) NULL
        );
        IF OBJECT_ID(N'[__AuditPrunedRanges]', N'U') IS NULL
        CREATE TABLE [__AuditPrunedRanges] (
            [FromSegmentId] VARCHAR(32) NOT NULL,
            [UntilSegmentId] VARCHAR(32) NOT NULL,
            [PrunedAt] BIGINT NOT NULL,
            [LinkHash] VARBINARY(MAX) NOT NULL,
            PRIMARY KEY ([FromSegmentId], [UntilSegmentId])
        );
        IF OBJECT_ID(N'[__AuditFieldChanges]', N'U') IS NULL
        CREATE TABLE [__AuditFieldChanges] (
            [Id] UNIQUEIDENTIFIER PRIMARY KEY,
            [ValueHash] VARBINARY(32) NOT NULL,
            [OccurredAt] BIGINT NOT NULL,
            [TenantId] NVARCHAR(128) NULL,
            [TargetType] NVARCHAR(256) NOT NULL,
            [TargetId] NVARCHAR(128) NOT NULL,
            [Operation] NVARCHAR(128) NOT NULL,
            [ActorRef] NVARCHAR(128) NULL,
            [OnBehalfOfRef] NVARCHAR(128) NULL,
            [Member] NVARCHAR(128) NOT NULL,
            [Recorded] INT NOT NULL,
            [PersonalData] BIT NOT NULL,
            [OldValue] NVARCHAR(MAX) NULL,
            [NewValue] NVARCHAR(MAX) NULL
        );
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX___AuditFieldChanges_TargetType_TargetId_OccurredAt' AND object_id = OBJECT_ID(N'[__AuditFieldChanges]'))
        CREATE INDEX [IX___AuditFieldChanges_TargetType_TargetId_OccurredAt] ON [__AuditFieldChanges] ([TargetType], [TargetId], [OccurredAt]);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX___AuditEntries_SegmentId_Seq' AND object_id = OBJECT_ID(N'[__AuditEntries]'))
        CREATE INDEX [IX___AuditEntries_SegmentId_Seq] ON [__AuditEntries] ([SegmentId], [Seq]);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX___AuditEntries_OccurredAt' AND object_id = OBJECT_ID(N'[__AuditEntries]'))
        CREATE INDEX [IX___AuditEntries_OccurredAt] ON [__AuditEntries] ([OccurredAt]);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX___AuditEntries_SubjectRef_OccurredAt' AND object_id = OBJECT_ID(N'[__AuditEntries]'))
        CREATE INDEX [IX___AuditEntries_SubjectRef_OccurredAt] ON [__AuditEntries] ([SubjectRef], [OccurredAt]);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX___AuditEntries_CorrelationId' AND object_id = OBJECT_ID(N'[__AuditEntries]'))
        CREATE INDEX [IX___AuditEntries_CorrelationId] ON [__AuditEntries] ([CorrelationId]);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX___AuditSegments_SealedAt' AND object_id = OBJECT_ID(N'[__AuditSegments]'))
        CREATE INDEX [IX___AuditSegments_SealedAt] ON [__AuditSegments] ([SealedAt]);
        """;
}
