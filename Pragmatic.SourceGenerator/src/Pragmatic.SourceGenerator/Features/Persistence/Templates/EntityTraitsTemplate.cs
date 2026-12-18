using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     Template for auto-generating entity trait properties: PersistenceId, Id,
///     IAuditable members, and ISoftDelete members. Detects existing manual declarations
///     and skips generation for properties the developer already provides, ensuring
///     backward compatibility with existing entity definitions.
/// </summary>
internal sealed class EntityTraitsTemplate : CSharpTemplate
{
    private readonly EntityMetadataModel _model;
    private readonly bool _declaresRowVersion;

    /// <param name="model">
    ///     The entity. A <c>[ConcurrencyAware]</c> one gets its token as a member, <c>RowVersion</c>, whichever engine persists it
    ///     (owner's decision of 2026-10-25: one form, EF Core's shadow property gone).
    /// </param>
    public EntityTraitsTemplate(EntityMetadataModel model)
    {
        _model = model;
        // Never on a derived entity, for the reason PersistenceId is not: the root of the hierarchy declares it.
        _declaresRowVersion = model is { IsConcurrencyAware: true, BaseEntityFullTypeName: null }
                              && !model.AllSourceMemberNames.Contains("RowVersion");
    }

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? SourceInfo => $"{_model.TypeName} from {_model.Namespace}";
    protected override string? TriggerInfo => $"[Entity] on {_model.TypeName}";

    public override Artifact RenderOutput()
    {
        return new Artifact(
            VirtualFolderHints.ForType(_model.TypeName, "Traits", _model.Namespace),
            ToSourceText());
    }

    protected override bool Validate()
    {
        // Only generate for valid, non-reference entities that need at least one trait
        return _model.IsValid && (_model.NeedsTraitGeneration || _declaresRowVersion || DeclaresFreeze || RegistersFreezeRules || DeclaresCustomFields
            || DeclaresDisplayName);
    }

    public override void RenderFile()
    {
        AddUsing("System");

        if (!string.IsNullOrEmpty(_model.Namespace) && _model.Namespace != "<global namespace>")
        {
            AppendNamespace(_model.Namespace);
            AppendLine();
        }

        XmlSummary($"Auto-generated trait properties for {_model.TypeName}.");

        // Build the list of interfaces to add on the partial declaration
        // Only add interfaces that the developer hasn't already declared
        var interfaces = BuildInterfaceList();

        Class(_model.TypeName, RenderBody,
            accessModifier: ParseAccessibility(_model.Accessibility),
            modifiers: new ClassModifiers { Partial = true },
            interfaces: interfaces);
    }

    private void RenderBody()
    {
        var needsSeparator = false;

        // PersistenceId + Id — never on a derived entity. The base of a hierarchy is what carries
        // [Entity], so it already declares both; re-emitting them here produces members that hide
        // the base's (CS0108) and an identity the derived type owns a second copy of. Only observable
        // since a hierarchy of declared entities became generable at all.
        if (!_model.HasManualPersistenceId && _model.BaseEntityFullTypeName is null)
        {
            RenderPersistenceIdProperties();
            needsSeparator = true;
        }

        // IAuditable properties
        if (_model is { IsAuditable: true, HasManualAuditableProps: false })
        {
            if (needsSeparator)
                AppendLine();

            RenderAuditableProperties();
            needsSeparator = true;
        }

        // ISoftDelete properties
        if (_model is { IsSoftDelete: true, HasManualSoftDeleteProps: false })
        {
            if (needsSeparator)
                AppendLine();

            RenderSoftDeleteProperties();
            needsSeparator = true;
        }

        if (DeclaresFreeze)
        {
            if (needsSeparator)
                AppendLine();

            RenderFreezableProperties();
            needsSeparator = true;
        }

        if (RegistersFreezeRules)
        {
            if (needsSeparator)
                AppendLine();

            RenderFreezeRuleRegistration();
            needsSeparator = true;
        }

        if (DeclaresCustomFields)
        {
            if (needsSeparator)
                AppendLine();

            Comment("IHasCustomFields — [HasCustomFields]; every engine's save judges the values against the tenant's definitions");
            AppendLine("public global::Pragmatic.Persistence.CustomFields.CustomFieldValues CustomFields { get; set; } = new();");
            needsSeparator = true;
        }

        if (DeclaresDisplayName)
        {
            if (needsSeparator)
                AppendLine();

            Comment("IHasDisplayName — [HasDisplayName]; every engine's save recomputes it in the database from the tenant's pattern");
            AppendLine($"public global::{LocalizedStringType.FullName} DisplayName {{ get; set; }} = new();");
            needsSeparator = true;
        }

        if (_declaresRowVersion)
        {
            if (needsSeparator)
                AppendLine();

            RenderRowVersionProperty();
        }
    }

    private void RenderRowVersionProperty()
    {
        // A ulong, wide enough for SQL Server's rowversion as for PostgreSQL's xmin. Its setter is internal because the
        // engine's maps, generated into this assembly, write it back after every save.
        Comment("[ConcurrencyAware]");
        AppendLine("public ulong RowVersion { get; internal set; }");
    }

    private void RenderPersistenceIdProperties()
    {
        Comment("IEntity");

        AppendLine("public global::System.Guid PersistenceId { get; set; } = global::System.Guid.CreateVersion7();");
        AppendLine();
        AppendLine("public global::System.Guid Id => PersistenceId;");
    }

    private void RenderAuditableProperties()
    {
        Comment("IAuditable");
        AppendLine("public global::System.DateTimeOffset CreatedAt { get; set; }");
        AppendLine("public string? CreatedBy { get; set; }");
        AppendLine("public global::System.DateTimeOffset? UpdatedAt { get; set; }");
        AppendLine("public string? UpdatedBy { get; set; }");
    }

    /// <summary>
    ///     <c>[Freezable]</c>: the state the save judges every write against. Never on a derived entity, which inherits it, nor on one that
    ///     declares the members itself.
    /// </summary>
    private bool DeclaresFreeze
        => _model is { IsFreezable: true, BaseEntityFullTypeName: null } && !_model.AllSourceMemberNames.Contains("IsFrozen");

    private void RenderFreezableProperties()
    {
        Comment("IFreezable — [Freezable]; the save stamps FrozenAt and FrozenBy");
        AppendLine("public bool IsFrozen { get; set; }");
        AppendLine("public global::System.DateTimeOffset? FrozenAt { get; set; }");
        AppendLine("public string? FrozenBy { get; set; }");
    }

    /// <summary><c>[HasCustomFields]</c>: the values column. Never on a derived entity, which inherits it.</summary>
    private bool DeclaresCustomFields => _model is { HasCustomFields: true, BaseEntityFullTypeName: null };

    /// <summary><c>[HasDisplayName]</c>: the name column. Never on a derived entity, which inherits it.</summary>
    private bool DeclaresDisplayName => _model is { HasDisplayName: true, BaseEntityFullTypeName: null };

    /// <summary>The entity's own freeze rule, and one per freezable aggregate it is a <c>[PartOf]</c>.</summary>
    private bool RegistersFreezeRules => DeclaresFreeze || _model.FrozenParents.Length > 0;

    private void RenderFreezeRuleRegistration()
    {
        var self = $"global::{_model.FullTypeName}";
        XmlSummary("Hands the entity's freeze rules to every engine's save.");
        AppendLine("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        Method(FreezeRuleSource.MethodName, () =>
            {
                if (DeclaresFreeze)
                {
                    var bypass = PermissionNaming.ValueForEntityMember(
                        _model.BoundaryName?.ToLowerInvariant(), _model.TypeName, PermissionNaming.WriteFrozenVerb);
                    AppendLine(FreezeRuleSource.Own(self, _model.EditableWhenFrozen, bypass));
                }

                foreach (var parent in _model.FrozenParents)
                    AppendLine(FreezeRuleSource.Parent(self, parent.ParentFullTypeName, parent.ForeignKeyPropertyName));
            },
            "void", [],
            accessModifier: AccessModifier.Internal,
            modifiers: new MethodModifiers { IsStatic = true });
    }

    private void RenderSoftDeleteProperties()
    {
        Comment("ISoftDelete");
        AppendLine("public bool IsDeleted { get; set; }");
        AppendLine("public global::System.DateTimeOffset? DeletedAt { get; set; }");
        AppendLine("public string? DeletedBy { get; set; }");
    }

    /// <summary>
    ///     Builds the interface list for the partial class declaration.
    ///     Only includes interfaces that the developer hasn't already declared on the type.
    /// </summary>
    private List<string> BuildInterfaceList()
    {
        var interfaces = new List<string>();

        // Only add IAuditable if the entity has [Auditable] and doesn't already implement it
        if (_model is { IsAuditable: true, HasManualAuditableInterface: false })
        {
            interfaces.Add("global::Pragmatic.Persistence.Entity.IAuditable");
        }

        // Only add ISoftDelete if the entity has [SoftDelete] and doesn't already implement it
        if (_model is { IsSoftDelete: true, HasManualSoftDeleteInterface: false })
        {
            interfaces.Add("global::Pragmatic.Persistence.Entity.ISoftDelete");
        }

        // [Freezable] → IFreezable, which every engine's save judges by.
        if (DeclaresFreeze)
        {
            interfaces.Add("global::Pragmatic.Persistence.Entity.IFreezable");
        }

        if (DeclaresCustomFields)
            interfaces.Add("global::Pragmatic.Persistence.CustomFields.IHasCustomFields");

        if (DeclaresDisplayName)
            interfaces.Add("global::Pragmatic.Persistence.DisplayNames.IHasDisplayName");

        // [Audited] → IAuditedEntity marker; the AuditLogInterceptor keys off it.
        if (_model.IsAudited)
        {
            interfaces.Add("global::Pragmatic.Persistence.Entity.IAuditedEntity");
        }

        return interfaces;
    }

    private static AccessModifier ParseAccessibility(string accessibility)
    {
        return accessibility.ToLowerInvariant() switch
        {
            "public" => AccessModifier.Public,
            "internal" => AccessModifier.Internal,
            "protected" => AccessModifier.Protected,
            "private" => AccessModifier.Private,
            _ => AccessModifier.Public
        };
    }
}
