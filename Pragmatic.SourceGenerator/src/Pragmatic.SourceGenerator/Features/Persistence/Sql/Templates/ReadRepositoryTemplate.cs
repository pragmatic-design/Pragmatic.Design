using System.Linq;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Templates;

/// <summary>
///     Pragmatic's <c>IReadRepository&lt;T&gt;</c> and <c>IRepository&lt;T&gt;</c> for a Pragmatic entity on the Sql engine, nested in its partial
///     class, as source with chains on <c>SqlQuery&lt;T&gt;</c>: the generator binds and intercepts them like the application's own chains.
/// </summary>
internal sealed partial class ReadRepositoryTemplate(ReadRepositoryModel model) : CSharpTemplate
{
    private const string Task = "global::System.Threading.Tasks.Task";
    private const string Token = "global::System.Threading.CancellationToken ct = default";
    private const string Spec = "global::Pragmatic.Specification.ISpecification";
    private const string Matching = "Matching(global::Pragmatic.Persistence.Sql.SqlSpecifications.ToPredicate(spec))";
    private const string Including = "global::Pragmatic.Persistence.Repository.IIncludingReadRepository";
    private const string Autocompleting = "global::Pragmatic.Persistence.Repository.IAutocompleteReadRepository";

    /// <summary><c>new </c> on a hierarchy's derived type, whose base entity nests repositories of the same names.</summary>
    private string Hides => model.HidesBase ? "new " : "";

    protected override string? GeneratorName => "Pragmatic.Persistence.Sql";

    protected override string? SourceInfo => $"Pragmatic's read repository for {model.EntityName} on the Sql engine";

    public override Artifact RenderOutput() => new(model.Hint, ToSourceText());

    public override void RenderFile()
    {
        var type = model.EntityType;
        if (model.Namespace is not null)
            AppendLine($"namespace {model.Namespace};");
        AppendLine();
        AppendLine($"partial class {model.EntityName}");
        AppendLine("{");
        AppendLine($"    /// <summary>Pragmatic's read repository for {model.EntityName} on the Sql engine: every read a compiled plan, the session's filters applied.</summary>");
        var lookup = model.UserMatch is null ? "" : $", global::Pragmatic.Identity.IUserLookup<{type}>";
        AppendLine($"    public {Hides}sealed class SqlReadRepository(global::Pragmatic.Persistence.Sql.SqlSession session) : global::Pragmatic.Persistence.Repository.IReadRepository<{type}>, {Including}<{type}>, {Autocompleting}<{type}>{lookup}");
        AppendLine("    {");
        AppendLine($"        public async {Task}<{type}?> GetByIdAsync(global::System.Guid id, {Token})");
        AppendLine($"            => await session.Query<{type}>().FirstOrDefaultAsync((e, key) => e.PersistenceId == key, id, ct);");
        AppendLine();
        if (model.UserMatch is { } match)
        {
            // The [PragmaticUser]'s lookup, which its generated resolver reads through: a chain this generator compiles like the others, the
            // session's filters applied.
            AppendLine($"        /// <summary>The {model.EntityName} whose <c>{match.Replace("!", "")}</c> is <paramref name=\"identityKey\" />, or null.</summary>");
            AppendLine($"        public async {Task}<{type}?> FindByIdentityKeyAsync(string identityKey, {Token})");
            AppendLine($"            => string.IsNullOrEmpty(identityKey) ? null : await session.Query<{type}>().FirstOrDefaultAsync((e, key) => e.{match} == key, identityKey, ct);");
            AppendLine();
        }
        RenderGetByIdIncluding();
        RenderAutocomplete();
        AppendLine($"        public async {Task}<global::System.Collections.Generic.List<{type}>> FindAsync({Spec}<{type}> spec, {Token})");
        AppendLine($"            => await session.Query<{type}>().{Matching}.ToListAsync(ct);");
        AppendLine();
        AppendLine($"        public async {Task}<int> CountAsync({Spec}<{type}> spec, {Token})");
        AppendLine($"            => await session.Query<{type}>().{Matching}.CountAsync(ct);");
        AppendLine();
        AppendLine($"        public async {Task}<bool> ExistsAsync({Spec}<{type}> spec, {Token})");
        AppendLine($"            => await session.Query<{type}>().{Matching}.AnyAsync(ct);");
        AppendLine();
        AppendLine($"        public async {Task}<{type}?> FirstOrDefaultAsync({Spec}<{type}> spec, {Token})");
        AppendLine($"            => await session.Query<{type}>().{Matching}.FirstOrDefaultAsync(ct);");
        AppendLine();
        RenderPageAsync();
        AppendLine($"        /// <summary>Not served by the Sql engine: an IQueryable is EF Core's surface. Write the chain on session.Query&lt;{model.EntityName}&gt;(), or declare the read.</summary>");
        AppendLine($"        public global::System.Linq.IQueryable<{type}> Query()");
        AppendLine($"            => throw new global::System.NotSupportedException(\"The Sql engine does not serve IReadRepository<{model.EntityName}>.Query(): an IQueryable is EF Core's surface. Write the chain on SqlSession.Query<{model.EntityName}>(), or declare the read ([Query], a specification).\");");
        AppendLine();
        RenderRunAsync(model.Queries, paged: false);
        RenderRunAsync(model.PagedQueries, paged: true);
        AppendLine("    }");
        RenderRepository();
        AppendLine("}");
    }

    /// <summary>
    ///     <c>GetByIdIncludingAsync</c>: a case per set of include paths the compilation's loads declare, each a chain with its <c>Include</c>s
    ///     the generator binds and intercepts; a key no load declared refused.
    /// </summary>
    private void RenderGetByIdIncluding()
    {
        var type = model.EntityType;
        AppendLine($"        public async {Task}<{type}?> GetByIdIncludingAsync(global::System.Guid id, string includes, {Token})");
        AppendLine("        {");
        if (model.IncludeReads.Count > 0)
        {
            AppendLine("            switch (includes)");
            AppendLine("            {");
            foreach (var read in model.IncludeReads)
            {
                AppendLine($"                case {SqlInterceptorGenerator.Literal(read.Key)}:");
                AppendLine($"                    return await session.Query<{type}>(){string.Concat(read.Paths.Select(p => $".Include({Lambda(p)})"))}.FirstOrDefaultAsync((e, key) => e.PersistenceId == key, id, ct);");
            }

            AppendLine("            }");
            AppendLine();
        }
        else
        {
            AppendLine($"            await {Task}.CompletedTask; // no load of this entity declares an Include: every call is refused below");
        }

        AppendLine($"            throw new global::System.NotSupportedException($\"No load of {model.EntityName} the Sql engine compiled ([LoadEntity] or a mutation's) includes '{{includes}}'.\");");
        AppendLine("        }");
        AppendLine();
    }

    /// <summary>
    ///     <c>AutocompleteAsync</c>: a case per <c>[Autocomplete]</c> property, each a pair of chains (with the text, and without one) the generator
    ///     binds and intercepts; a property with no case refused.
    /// </summary>
    private void RenderAutocomplete()
    {
        var type = model.EntityType;
        AppendLine($"        public async {Task}<global::System.Collections.Generic.List<{type}>> AutocompleteAsync(string property, string? search, int take, {Token})");
        AppendLine("        {");
        if (model.Autocompletes.Count > 0)
        {
            AppendLine("            switch (property)");
            AppendLine("            {");
            foreach (var name in model.Autocompletes)
            {
                AppendLine($"                case {SqlInterceptorGenerator.Literal(name)}:");
                AppendLine("                    return string.IsNullOrEmpty(search)");
                AppendLine($"                        ? await session.Query<{type}>().Take(take).ToListAsync(ct)");
                // The text as the chain's argument: a value from outside the lambda reaches no compiled plan.
                AppendLine($"                        : await session.Query<{type}>().Where((e, text) => e.{name}.Contains(text), search).Take(take).ToListAsync(ct);");
            }

            AppendLine("            }");
            AppendLine();
        }
        else
        {
            AppendLine($"            await {Task}.CompletedTask; // no property of this entity is [Autocomplete]: every call is refused below");
        }

        AppendLine($"            throw new global::System.NotSupportedException($\"No [Autocomplete] property of {model.EntityName} is named '{{property}}'.\");");
        AppendLine("        }");
        AppendLine();
    }

    /// <summary>A path's lambda: its first navigation, then each next one below it with <c>Then</c> (<c>e => e.RoomTypes.Then(n1 => n1.Rates)</c>).</summary>
    private static string Lambda(string path)
    {
        var segments = path.Split('.');
        var body = segments[segments.Length - 1];
        for (var i = segments.Length - 1; i > 0; i--)
            body = $"{segments[i - 1]}.Then(n{i} => n{i}.{body})";
        return $"e => e.{body}";
    }

    /// <summary>One <c>RunAsync</c>: a case per declared query of the kind, a query the engine does not know refused.</summary>
    private void RenderRunAsync(EquatableArray<RunCaseModel> cases, bool paged)
    {
        var result = paged ? "global::Pragmatic.Persistence.Query.Results.PagedResult<TResult>" : "global::System.Collections.Generic.IReadOnlyList<TResult>";
        AppendLine($"        public async {Task}<{result}> RunAsync<TResult>(global::Pragmatic.Persistence.Query.Interfaces.{(paged ? "IPagedQuery" : "IQuery")}<{model.EntityType}, TResult> query, {Token}) where TResult : class");
        AppendLine("        {");
        if (cases.Count > 0)
        {
            AppendLine("            switch (query)");
            AppendLine("            {");
            foreach (var query in cases)
                RenderCase(query, paged);
            AppendLine("            }");
            AppendLine();
        }
        else
        {
            AppendLine($"            await {Task}.CompletedTask; // no declared query of this kind: every call is refused below");
        }

        AppendLine($"            throw new global::System.NotSupportedException($\"{{query.GetType().Name}} is not a declared query of {model.EntityName} the Sql engine compiled.\");");
        AppendLine("        }");
        AppendLine();
    }

    /// <summary>One declared query's case: its filters through Matching, its sorts through OrderedBy, its result projected, its page taken and counted.</summary>
    private void RenderCase(RunCaseModel query, bool paged)
    {
        if (query.Unsupported is not null)
        {
            AppendLine($"                case {query.QueryType}:");
            AppendLine($"                    throw new global::System.NotSupportedException({SqlInterceptorGenerator.Literal($"{query.QueryName} is not compiled for the Sql engine: {query.Unsupported}.")});");
            return;
        }

        var type = model.EntityType;
        // MapInMemory (#505): the entities with the navigations the mapper reads, then the result's Selector over them, as EF Core's MapEach.
        var project = query.Projected ? $".Project<{query.ResultType}>()" : string.Concat(query.Includes.Select(n => $".Include(e => e.{n})"));
        var filtered = $"session.Query<{type}>().Matching(global::Pragmatic.Persistence.Sql.SqlSpecifications.ToPredicate(q.ToSpecification()))";
        var read = query.InMemory ? "entities" : "rows";
        AppendLine($"                case {query.QueryType} q:");
        AppendLine("                {");
        if (query.Grouped is { } grouped)
        {
            // A grouped [QueryView] (#507): the filters, then the view's grouping and aggregates, in one statement. Not paged, not ordered (refused).
            AppendLine($"                    var rows = await {filtered}{grouped}.ToListAsync(ct);");
            // IncludeEmpty (#766): a row for each value of the key no row has, after the groups the statement read.
            if (query.EmptyGroups is { } emptyGroups)
                AppendLine($"                    {emptyGroups}");
            AppendLine("                    return (global::System.Collections.Generic.IReadOnlyList<TResult>)(object)rows;");
        }
        else if (query.Joined is { } joined)
        {
            // A [Join<T>] by key (#508): the filters and the sorts, then the join, the joined entity's filters in its ON clause. Not paged (refused).
            AppendLine($"                    var rows = await {filtered}.OrderedBy(q.ToSqlOrdering()){joined}.ToListAsync(ct);");
            AppendLine("                    return (global::System.Collections.Generic.IReadOnlyList<TResult>)(object)rows;");
        }
        else if (paged)
        {
            AppendLine($"                    var paged = (global::Pragmatic.Persistence.Query.Interfaces.IPagedQuery<{type}>)q;");
            AppendLine($"                    var {read} = await {filtered}.OrderedBy(q.ToSqlOrdering()){project}.Skip(paged.Skip).Take(paged.Take).ToListAsync(ct);");
            RenderInMemory(query);
            AppendLine($"                    var total = await {filtered}.CountAsync(ct);");
            AppendLine($"                    return (global::Pragmatic.Persistence.Query.Results.PagedResult<TResult>)(object)global::Pragmatic.Persistence.Query.Results.PagedResult<{query.ResultType}>.Success(rows, total, paged.Page, paged.PageSize);");
        }
        else
        {
            AppendLine($"                    var {read} = await {filtered}.OrderedBy(q.ToSqlOrdering()){project}.ToListAsync(ct);");
            RenderInMemory(query);
            AppendLine("                    return (global::System.Collections.Generic.IReadOnlyList<TResult>)(object)rows;");
        }

        AppendLine("                }");
    }

    /// <summary>The rows of a query that maps in memory: the result's generated Selector over the entities read.</summary>
    private void RenderInMemory(RunCaseModel query)
    {
        if (query.InMemory)
            AppendLine($"                    var rows = global::System.Linq.Enumerable.ToList(global::System.Linq.Enumerable.Select(entities, {query.ResultType}.Selector));");
    }

    /// <summary>
    ///     Pragmatic's <c>IRepository&lt;T&gt;</c> over a unit of work: the reads of the read repository, their rows tracked (the identity map,
    ///     the snapshot a save compares), the writes staged in the unit of work. A row staged without a read carries the check the save runs
    ///     first: the caller may write only a row it may read (the read by key, the session's filters applied). <c>RunAsync</c>'s rows are
    ///     not tracked: a declared query's result is read, not loaded for a change.
    /// </summary>
    private void RenderRepository()
    {
        var type = model.EntityType;
        AppendLine();
        AppendLine($"    /// <summary>Pragmatic's repository for {model.EntityName} on the Sql engine: the reads tracked by the unit of work, the writes staged in it.</summary>");
        AppendLine($"    public {Hides}sealed class SqlRepository(global::Pragmatic.Persistence.Sql.SqlUnitOfWork unitOfWork) : global::Pragmatic.Persistence.Repository.IRepository<{type}>, {Including}<{type}>, {Autocompleting}<{type}>,");
        AppendLine($"        global::Pragmatic.Persistence.Repository.INavigationLoader<{type}>, global::Pragmatic.Persistence.Repository.INavigationLinker<{type}>,");
        AppendLine($"        global::Pragmatic.Persistence.Repository.IBulkRepository<{type}>, global::Pragmatic.Persistence.Sql.ISqlRepository");
        AppendLine("    {");
        AppendLine("        private readonly SqlReadRepository _read = new(unitOfWork.Session);");
        AppendLine();
        AppendLine("        /// <summary>The unit of work this repository reads and writes through.</summary>");
        AppendLine("        public global::Pragmatic.Persistence.Sql.SqlUnitOfWork UnitOfWork => unitOfWork;");
        AppendLine();
        RenderBulk(type);
        AppendLine($"        public async {Task}<{type}?> GetByIdAsync(global::System.Guid id, {Token})");
        AppendLine("            => await _read.GetByIdAsync(id, ct) is { } row ? unitOfWork.Attach(row) : null;");
        AppendLine();
        // Tracked with its graph, the collections the paths name loaded: a link of keys may change them.
        AppendLine($"        public async {Task}<{type}?> GetByIdIncludingAsync(global::System.Guid id, string includes, {Token})");
        AppendLine("            => await _read.GetByIdIncludingAsync(id, includes, ct) is { } row ? unitOfWork.Attach(row, includes) : null;");
        AppendLine();
        // An autocomplete only reads: its rows are answered, never written, so they are not tracked.
        AppendLine($"        public {Task}<global::System.Collections.Generic.List<{type}>> AutocompleteAsync(string property, string? search, int take, {Token})");
        AppendLine("            => _read.AutocompleteAsync(property, search, take, ct);");
        AppendLine();
        AppendLine($"        public async {Task}<global::System.Collections.Generic.List<{type}>> FindAsync({Spec}<{type}> spec, {Token})");
        AppendLine("            => unitOfWork.AttachAll(await _read.FindAsync(spec, ct));");
        AppendLine();
        // A handed-over entity's graph: the read of its row with these paths (a compiled read of the set, as GetByIdIncludingAsync's), merged
        // into it. Not EF Core's planner of the missing paths: the paths are the ones the mutation's invoker compiled its read for.
        AppendLine("        /// <summary>Reads the entity's row with <paramref name=\"paths\" /> and merges the graph into it: 0 with no paths, 1 otherwise.</summary>");
        AppendLine($"        public async {Task}<int> EnsureLoadedAsync({type} entity, global::System.Collections.Generic.IReadOnlyList<string> paths, global::System.Threading.CancellationToken ct)");
        AppendLine("        {");
        AppendLine("            if (paths.Count == 0)");
        AppendLine("                return 0;");
        AppendLine("            var includes = string.Join(\",\", paths);");
        AppendLine("            if (await _read.GetByIdIncludingAsync(entity.PersistenceId, includes, ct) is { } read)");
        AppendLine("                unitOfWork.LoadGraph(entity, read, includes);");
        AppendLine("            return 1;");
        AppendLine("        }");
        AppendLine();
        RenderLinkAsync(type);
        AppendLine($"        public {Task}<int> CountAsync({Spec}<{type}> spec, {Token}) => _read.CountAsync(spec, ct);");
        AppendLine();
        AppendLine($"        public {Task}<bool> ExistsAsync({Spec}<{type}> spec, {Token}) => _read.ExistsAsync(spec, ct);");
        AppendLine();
        // A page is read, not loaded for a change, as a declared query's result: its rows are not tracked.
        AppendLine($"        public {Task}<global::Pragmatic.Persistence.Query.Results.PagedResult<{type}>> PageAsync({Spec}<{type}> spec, global::Pragmatic.Persistence.Query.Ordering<{type}> ordering, int page, int pageSize, {Token})");
        AppendLine("            => _read.PageAsync(spec, ordering, page, pageSize, ct);");
        AppendLine();
        AppendLine($"        public async {Task}<{type}?> FirstOrDefaultAsync({Spec}<{type}> spec, {Token})");
        AppendLine("            => await _read.FirstOrDefaultAsync(spec, ct) is { } row ? unitOfWork.Attach(row) : null;");
        AppendLine();
        AppendLine($"        public global::System.Linq.IQueryable<{type}> Query() => _read.Query();");
        AppendLine();
        AppendLine($"        public {Task}<global::System.Collections.Generic.IReadOnlyList<TResult>> RunAsync<TResult>(global::Pragmatic.Persistence.Query.Interfaces.IQuery<{type}, TResult> query, {Token}) where TResult : class => _read.RunAsync(query, ct);");
        AppendLine();
        AppendLine($"        public {Task}<global::Pragmatic.Persistence.Query.Results.PagedResult<TResult>> RunAsync<TResult>(global::Pragmatic.Persistence.Query.Interfaces.IPagedQuery<{type}, TResult> query, {Token}) where TResult : class => _read.RunAsync(query, ct);");
        AppendLine();
        AppendLine($"        public void Add({type} entity) => unitOfWork.Add(entity);");
        AppendLine();
        AppendLine($"        public void AddRange(global::System.Collections.Generic.IEnumerable<{type}> entities) {{ foreach (var entity in entities) unitOfWork.Add(entity); }}");
        AppendLine();
        AppendLine($"        public void Update({type} entity) => unitOfWork.Update(entity, Readable(entity));");
        AppendLine();
        AppendLine($"        public void Remove({type} entity) => unitOfWork.Remove(entity, Readable(entity));");
        AppendLine();
        AppendLine($"        public void RemoveRange(global::System.Collections.Generic.IEnumerable<{type}> entities) {{ foreach (var entity in entities) unitOfWork.Remove(entity, Readable(entity)); }}");
        AppendLine();
        AppendLine("        /// <summary>The check a row staged without a read gets: the caller reads it by key, filtered.</summary>");
        AppendLine($"        private global::System.Func<global::System.Threading.CancellationToken, {Task}<bool>> Readable({type} entity)");
        AppendLine("        {");
        AppendLine("            var key = entity.PersistenceId;");
        AppendLine("            return async ct => await _read.GetByIdAsync(key, ct) is not null;");
        AppendLine("        }");
        AppendLine("    }");
    }

    /// <summary>
    ///     <c>IBulkRepository</c>: the update and the delete are compiled where they are called (the generator intercepts the call, its plan run by
    ///     <c>SqlBulk</c>), so these bodies run only for a call the generator did not see, and say so; the insert and the upsert are the unit of
    ///     work's, the save's phases applied to the rows alone.
    /// </summary>
    private void RenderBulk(string type)
    {
        const string NotCompiled = "throw new global::System.NotSupportedException(\"{0} on the Sql engine is compiled where it is called: this call was not seen by the generator (written in another assembly, or reached by reflection). Call it on IBulkRepository<{1}> in an assembly the Pragmatic generator runs on.\");";
        AppendLine($"        public {Task}<int> BulkUpdateAsync({Spec}<{type}> filter, global::System.Action<global::Pragmatic.Persistence.Repository.IBulkSetters<{type}>> set, {Token})");
        AppendLine("            => " + string.Format(System.Globalization.CultureInfo.InvariantCulture, NotCompiled, "BulkUpdateAsync", model.EntityName));
        AppendLine();
        AppendLine($"        public {Task}<int> BulkDeleteAsync({Spec}<{type}> filter, {Token})");
        AppendLine("            => " + string.Format(System.Globalization.CultureInfo.InvariantCulture, NotCompiled, "BulkDeleteAsync", model.EntityName));
        AppendLine();
        AppendLine($"        public {Task}<int> BulkInsertAsync(global::System.Collections.Generic.IReadOnlyList<{type}> entities, global::System.Threading.CancellationToken ct)");
        AppendLine("            => unitOfWork.InsertManyAsync(entities, ct);");
        AppendLine();
        AppendLine($"        public {Task}<int> BulkUpsertAsync(global::System.Collections.Generic.IReadOnlyList<{type}> entities, global::System.Threading.CancellationToken ct)");
        AppendLine("            => unitOfWork.UpsertManyAsync(entities, async (entity, token) => await _read.GetByIdAsync(entity.PersistenceId, token) is not null, ct);");
        AppendLine();
        RenderUpsertByLogicKey(type);
    }

    /// <summary>
    ///     <c>INavigationLinker.LinkAsync</c>: a case per collection the entity declares, handing <c>SqlNavigationLinks</c> the collection, a stub
    ///     of the related entity by key (a many-to-many side's) and a compiled read of the chosen rows by key (a one-to-many's), typed here where
    ///     the related entity is known: the method's type argument is not, and nothing creates or reads it by reflection.
    /// </summary>
    private void RenderLinkAsync(string type)
    {
        AppendLine("        /// <summary>Makes the given keys the rows a collection points at: 1 when the chosen rows were read, 0 otherwise.</summary>");
        AppendLine($"        public {Task}<int> LinkAsync<TRelated>({type} entity, string navigation, global::System.Collections.Generic.IReadOnlyList<object> ids, string key,");
        AppendLine("            string strategy, global::System.Func<TRelated> stubFactory, global::System.Threading.CancellationToken ct) where TRelated : class");
        AppendLine("        {");
        AppendLine("            switch (navigation)");
        AppendLine("            {");
        foreach (var collection in model.Collections)
        {
            var related = collection.ElementType;
            AppendLine($"                case \"{collection.Name}\":");
            AppendLine($"                    return global::Pragmatic.Persistence.Sql.SqlNavigationLinks.LinkAsync<{related}>(unitOfWork, entity, navigation, entity.{collection.Name}, ids, key, strategy,");
            AppendLine($"                        id => {{ var stub = ({related})(object)stubFactory(); stub.PersistenceId = id; return stub; }},");
            AppendLine($"                        async (keys, token) => await unitOfWork.Session.Query<{related}>().Where((r, chosen) => chosen.Contains(r.PersistenceId), keys).ToListAsync(token), ct);");
        }

        AppendLine("                default:");
        AppendLine($"                    throw new global::System.ArgumentException($\"'{{navigation}}' is not a collection {model.EntityName} declares.\", nameof(navigation));");
        AppendLine("            }");
        AppendLine("        }");
        AppendLine();
    }
}
