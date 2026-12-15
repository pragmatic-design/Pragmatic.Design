namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

internal sealed partial class BoundaryDbContextTemplate
{
    /// <summary>
    ///     The call that names, in snake_case, the columns EF Core derived for this context's own entities, under
    ///     <c>PragmaticNamingConvention</c> = <c>SnakeCase</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The tables, and every column a configuration names itself, are already snake_case where the configuration writes them.
    ///         What is left is what EF Core derives on its own: a property's column, an owned type's <c>Owner_Member</c>, a shadow
    ///         foreign key, a discriminator. Naming each of those here would mean enumerating EF Core's model a second time, by hand,
    ///         and a column the enumeration missed would keep its PascalCase name in a database whose schema made it snake_case.
    ///     </para>
    ///     <para>
    ///         The entities are listed rather than found: a package's tables (the outbox, the jobs, the audit trail) share this model
    ///         and keep their names, and a list written at compile time is the one boundary between the two that cannot drift. An imported
    ///         package's entity is left out for the same reason: its rows keep their names on every engine.
    ///     </para>
    /// </remarks>
    private void RenderSnakeCaseNames()
    {
        var types = _model.Entities.Where(e => !e.IsFromImportedPackage).Select(e => e.FullTypeName)
            .Concat(_model.ReadAccessEntities.IsDefaultOrEmpty ? [] : _model.ReadAccessEntities.Where(e => !e.IsFromImportedPackage).Select(e => e.FullTypeName))
            .Distinct()
            .ToList();
        if (types.Count == 0)
            return;

        AppendLine();
        Comment("PragmaticNamingConvention = SnakeCase: the columns EF Core derived for this context's own entities");
        AppendLine("global::Pragmatic.Persistence.EFCore.Naming.SnakeCaseModelNames.Apply(modelBuilder,");
        AppendLine("[");
        IncreaseIndent();
        foreach (var type in types)
            AppendLine($"typeof({(type.StartsWith("global::", System.StringComparison.Ordinal) ? type : "global::" + type)}),");
        DecreaseIndent();
        AppendLine("]);");
    }
}
