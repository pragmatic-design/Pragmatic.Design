using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Transforms;

/// <summary>The kinds of value a document field holds, each written and read one way.</summary>
internal enum DocKind
{
    String,
    Int32,
    Int64,

    /// <summary>A <c>ulong</c>, stored as an Int64 (BSON and JSON have no unsigned 64-bit number): a Pragmatic entity's RowVersion.</summary>
    UInt64,
    Double,
    Decimal,
    Boolean,
    Guid,
    DateTimeOffset,
    DateTime,
    Enum,
    Embedded,
    List,

    /// <summary>A <c>Pragmatic.Cryptography.ProtectedValue</c>: its packed bytes as Base64 text, as the audit trail's hashes are stored.</summary>
    Protected,

    /// <summary>A <c>Pragmatic.Internationalization.Types.LocalizedString</c>: the JSON text of culture → text EF Core's converter writes.</summary>
    Localized,

    /// <summary>A <c>DateOnly</c>, as its <c>yyyy-MM-dd</c> text: the Sql engine's text form, which sorts as the day does.</summary>
    DateOnly,

    /// <summary>A <c>TimeOnly</c>, as its <c>HH:mm:ss.fffffff</c> text: the Sql engine's text form, which sorts as the time does.</summary>
    TimeOnly,

    /// <summary>A <c>TimeSpan</c>, as its 64-bit ticks, as the Sql engine stores it.</summary>
    TimeSpan,

    /// <summary>An <c>[OptionSet]</c> enum, as its key (text), as EF Core's branch and the Sql engine store it: never its number.</summary>
    OptionSet,
}

/// <summary>One field of a document: the property, its stored name, its kind; an embedded type's model, a list's element.</summary>
internal sealed class DocField
{
    public DocField(IPropertySymbol property, string name, DocKind kind, bool nullable, INamedTypeSymbol? embedded, DocKind elementKind, ITypeSymbol? element)
    {
        Property = property;
        Name = name;
        Kind = kind;
        Nullable = nullable;
        Embedded = embedded;
        ElementKind = elementKind;
        Element = element;
    }

    public IPropertySymbol Property { get; }

    /// <summary>The field's name in the document: <c>_id</c> for the key, <c>_v</c> for the version, the property's name otherwise.</summary>
    public string Name { get; }

    public DocKind Kind { get; }

    /// <summary>A Nullable&lt;T&gt; of a value kind, or a reference that may be null.</summary>
    public bool Nullable { get; }

    /// <summary>The [Embedded] type of an embedded field, or of a list's elements; the owned type of an <see cref="Owned" /> field.</summary>
    public INamedTypeSymbol? Embedded { get; }

    /// <summary>
    ///     A Pragmatic entity's owned type (<c>[Owned]</c>, <c>[ValueObject]</c>, an identity record) as a nested document: it is not this
    ///     engine's partial, so it is written and read through the codec the generator emits for it (<see cref="Codec" />).
    /// </summary>
    public bool Owned { get; init; }

    /// <summary>The generated codec of an <see cref="Owned" /> field's type, fully qualified; null for any other field.</summary>
    public string? Codec => Owned ? DocOwnedCodec.QualifiedName(Embedded!) : null;

    /// <summary>The kind of a list's elements.</summary>
    public DocKind ElementKind { get; }

    /// <summary>The type of a list's elements.</summary>
    public ITypeSymbol? Element { get; }

    /// <summary>The scalar type the field stores (the Nullable's underlying type for a nullable value), fully qualified.</summary>
    public string ScalarName => (Property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n ? n.TypeArguments[0] : Property.Type).ToDisplayString(DocModel.Qualified);

    /// <summary>The generated <c>{Enum}Options</c> class of an <see cref="DocKind.OptionSet" /> field, fully qualified; null for any other field.</summary>
    public string? OptionsClass => Kind == DocKind.OptionSet ? OptionSets.Transforms.OptionSetTransform.OptionsClassOf(Property.Type) : null;

    /// <summary>
    ///     <paramref name="value" /> (code of the property's type) as the document stores it: an enum as its Int32, an option set as its key, a
    ///     null nullable one as null. Any other kind unchanged.
    /// </summary>
    public string ToStore(string value, bool nullable) => Kind switch
    {
        DocKind.Enum => (nullable ? "(int?)" : "(int)") + "(" + value + ")",
        DocKind.OptionSet => nullable ? $"(({value}) is {{ }} optionValue ? {OptionsClass}.ToKey(optionValue) : null)" : $"{OptionsClass}.ToKey({value})",
        _ => value,
    };
}

/// <summary>A [Document] or [Embedded] type as the generator reads it: its fields, its key and version, the collection it is stored in.</summary>
internal sealed class DocModel
{
    public const string DocumentAttribute = "Pragmatic.Persistence.Documents.Attributes.DocumentAttribute";
    public const string EmbeddedAttribute = "Pragmatic.Persistence.Documents.Attributes.EmbeddedAttribute";

    /// <summary>Pragmatic's <c>[Entity]</c>: a document too, its shape Pragmatic's (<c>PragmaticShape</c>), the relations kept as their keys.</summary>
    public const string EntityAttribute = "Pragmatic.Persistence.Entity.EntityAttribute";

    /// <summary>Fully qualified, without nullable annotations (a type's name in generated code).</summary>
    public static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat;

    private DocModel(INamedTypeSymbol type, string? collection, List<DocField> fields, string? partitionKey)
    {
        Type = type;
        Collection = collection;
        Fields = fields;
        Key = fields.FirstOrDefault(f => f.Name == "_id");
        Version = fields.FirstOrDefault(f => f.Name == "_v");
        PartitionKey = (partitionKey is null ? null : fields.FirstOrDefault(f => f.Property.Name == partitionKey)) ?? Key;
    }

    /// <summary>The field the documents are partitioned by (the [Document]'s PartitionKey; the key when it names none).</summary>
    public DocField? PartitionKey { get; }

    /// <summary>The field's name in Cosmos DB's JSON: <c>id</c> for the key.</summary>
    public static string JsonName(DocField field) => field.Name == "_id" ? "id" : field.Name;

    public INamedTypeSymbol Type { get; }

    public string FullName => Type.ToDisplayString(Qualified);

    /// <summary>The collection of a [Document]; null for an [Embedded] type.</summary>
    public string? Collection { get; }

    public List<DocField> Fields { get; }

    public DocField? Key { get; }

    public DocField? Version { get; }

    public bool IsEmbedded => Collection is null;

    /// <summary>The hierarchy a Pragmatic entity is in (<c>[Inheritance]</c> on its root); null outside one.</summary>
    public DocInheritanceTree? Inheritance { get; private init; }

    /// <summary>
    ///     True when the model was read under the snake_case naming convention (<c>PragmaticNamingConvention</c>): a Pragmatic entity's collection
    ///     and the fields derived from its members are in snake_case. The models read from this one (a parent, a reference, an owned type) follow it.
    /// </summary>
    public bool SnakeCase { get; private init; }

    /// <summary>A Pragmatic <c>[Entity]</c>: its reads carry the caller's filter families.</summary>
    public bool IsPragmaticEntity => IsPragmatic(Type);

    /// <summary>
    ///     The field of <paramref name="property" />; or, for a get-only property that only returns a stored one (a Pragmatic entity's
    ///     <c>Id =&gt; PersistenceId</c>), that one's field, as the Sql engine reads it as that column (<c>EntityModel.AliasTarget</c>).
    /// </summary>
    public DocField? Field(string property)
        => Fields.FirstOrDefault(f => f.Property.Name == property)
           ?? (AliasOf(property) is { } target ? Fields.FirstOrDefault(f => f.Property.Name == target) : null);

    private string? AliasOf(string property)
    {
        for (var type = Type; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(property).OfType<IPropertySymbol>().FirstOrDefault() is { } symbol)
                return EntityModel.AliasTarget(symbol);
        }

        return null;
    }

    public static bool IsDocument(ITypeSymbol? type) => type is INamedTypeSymbol named && named.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() is DocumentAttribute or EntityAttribute);

    /// <summary>True for a Pragmatic <c>[Entity]</c>.</summary>
    public static bool IsPragmatic(ITypeSymbol? type) => type is INamedTypeSymbol named && named.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == EntityAttribute);

    /// <summary>A Pragmatic entity, or a collection of them: a navigation, which a document leaves out (its key is the relation).</summary>
    internal static bool IsNavigation(ITypeSymbol type)
        => IsPragmatic(type) || (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } generic && type.SpecialType != SpecialType.System_String && IsPragmatic(generic.TypeArguments[0]));

    public static bool IsEmbeddedType(ITypeSymbol? type) => type is INamedTypeSymbol named && named.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == EmbeddedAttribute);

    /// <summary>
    ///     An owned type by the rule both other branches use (<c>EntityModel.IsOwned</c>): a class the developer did not make this engine's
    ///     <c>[Embedded]</c> partial. A struct is not one: its codec's null is the reference's.
    /// </summary>
    public static bool IsOwnedType(ITypeSymbol? type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Class } named && !IsEmbeddedType(named) && EntityModel.IsOwned(named);

    /// <summary>
    ///     The model of a [Document], [Embedded] or owned type, its unsupported properties reported; null when it is none of them, or has no key
    ///     (a document). An owned type is a field only of a Pragmatic entity, or of another owned type. Under <paramref name="snakeCase" /> a
    ///     Pragmatic entity's and an owned type's derived names are in snake_case; the engine's own <c>[Document]</c> and <c>[Embedded]</c> types,
    ///     a <c>[Document]</c>'s collection, a <c>[Column]</c> member and the <c>_id</c> and <c>_v</c> fields keep theirs.
    /// </summary>
    public static DocModel? Read(INamedTypeSymbol type, List<Diagnostic> diagnostics, bool snakeCase = false)
    {
        var document = type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == DocumentAttribute);
        var pragmatic = IsPragmatic(type);
        var owned = document is null && !pragmatic && IsOwnedType(type);
        if (document is null && !pragmatic && !IsEmbeddedType(type) && !owned)
            return null;
        // An owned type follows its owner, which read it under the convention (an identity record of a package, in the application's entity).
        var snake = owned ? snakeCase : pragmatic && EntityModel.ConventionApplies(type, snakeCase);
        // A Pragmatic entity's collection is its table's name (Pragmatic's plural), unless a [Document] next to it names one.
        var collection = document is null
            ? pragmatic ? EntityModel.ConventionName(PragmaticNames.Pluralize(type.Name), snake) : null
            : document.ConstructorArguments.FirstOrDefault().Value as string ?? (pragmatic ? EntityModel.ConventionName(PragmaticNames.Pluralize(type.Name), snake) : type.Name);
        // A hierarchy is one collection, its root's (#539).
        var inheritance = pragmatic ? DocInheritanceTree.Of(type, snake) : null;
        if (inheritance is { IsRoot: false } && Read(inheritance.Root, [], snakeCase) is { Collection: { } rootCollection })
            collection = rootCollection;
        var where = type.Locations.FirstOrDefault() ?? Location.None;
        var fields = new List<DocField>();
        var ok = true;
        var versioned = pragmatic && HasPragmatic(type, "ConcurrencyAwareAttribute");
        foreach (var property in Properties(type, pragmatic))
        {
            if (owned && property.GetAttributes().Any(a => a.AttributeClass?.Name == "NotMappedAttribute"))
                continue; // as the Sql engine leaves it out of the owner's columns
            // Pragmatic's shape: the key PersistenceId, the row version of a [ConcurrencyAware] entity (owner's decision of 2026-10-22: _v).
            var isKey = pragmatic ? property.Name == "PersistenceId" : property.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Persistence.Documents.Attributes.KeyAttribute");
            var isVersion = pragmatic ? versioned && property.Name == "RowVersion" : property.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Persistence.Documents.Attributes.VersionAttribute");
            var field = FieldOf(property, isKey ? "_id" : isVersion ? "_v" : FieldName(property, snake), pragmatic || owned, out var reason);
            if (field is null)
            {
                diagnostics.Add(Diagnostic.Create(DocDiagnostics.UnsupportedMember, property.Locations.FirstOrDefault() ?? where, type.Name, property.Name, property.Type.ToDisplayString(), reason));
                ok = false;
                continue;
            }

            if (isVersion && field.Kind is not (DocKind.Int32 or DocKind.Int64 or DocKind.UInt64))
            {
                diagnostics.Add(Diagnostic.Create(DocDiagnostics.UnsupportedMember, property.Locations.FirstOrDefault() ?? where, type.Name, property.Name, property.Type.ToDisplayString(), "a [Version] is an int or a long"));
                ok = false;
                continue;
            }

            fields.Add(field);
        }

        // A [Unique(Filter = …)] (#729): a SQL predicate no document index carries, so the index the schema declares is over every document.
        if (pragmatic)
        {
            foreach (var unique in type.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Persistence.Entity.UniqueAttribute"))
            {
                if (unique.NamedArguments.FirstOrDefault(n => n.Key == "Filter").Value.Value is string filter && !string.IsNullOrWhiteSpace(filter))
                    diagnostics.Add(Diagnostic.Create(DocDiagnostics.FilteredUniqueNotSupported, unique.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? where, type.Name, filter));
            }
        }

        if ((document is not null || pragmatic) && !fields.Any(f => f.Name == "_id"))
        {
            diagnostics.Add(Diagnostic.Create(DocDiagnostics.UnsupportedMember, where, type.Name, "(key)", "-", "a [Document] has one [Key] property, stored as _id"));
            return null;
        }

        // A Pragmatic tenant's entity is partitioned by its tenant (owner's decision of 2026-10-22), unless a [Document] next to it says otherwise.
        var partitionKey = document?.NamedArguments.FirstOrDefault(a => a.Key == "PartitionKey").Value.Value as string
                           ?? (pragmatic && type.AllInterfaces.Any(i => i.ToDisplayString() == "Pragmatic.MultiTenancy.ITenantEntity") ? "TenantId" : null);
        if (partitionKey is not null && !fields.Any(f => f.Property.Name == partitionKey && f.Kind is not (DocKind.Embedded or DocKind.List)))
        {
            diagnostics.Add(Diagnostic.Create(DocDiagnostics.UnsupportedMember, where, type.Name, partitionKey, "-", "the PartitionKey names a scalar property of the document"));
            return null;
        }

        return ok ? new DocModel(type, collection, fields, partitionKey) { Inheritance = inheritance, SnakeCase = snakeCase } : null;
    }

    /// <summary>
    ///     A member's field: its name, in snake_case under the convention unless it declares a <c>[Column]</c>, which the convention leaves as it
    ///     was (this engine has always stored that member under its own name).
    /// </summary>
    private static string FieldName(IPropertySymbol property, bool snake)
        => snake && !property.GetAttributes().Any(a => a.AttributeClass?.Name == "ColumnAttribute") ? EntityModel.ConventionName(property.Name, true) : property.Name;

    /// <summary>
    ///     The public instance properties with a getter and a setter, base types' first. A Pragmatic entity's setter may be its shape's private or
    ///     internal one (the readers are the type's own partial); its navigations and its <c>[NotMapped]</c> members are not fields.
    /// </summary>
    private static IEnumerable<IPropertySymbol> Properties(INamedTypeSymbol type, bool pragmatic)
    {
        var chain = new List<INamedTypeSymbol>();
        for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
            chain.Insert(0, t);
        foreach (var t in chain)
        {
            foreach (var property in t.GetMembers().OfType<IPropertySymbol>())
            {
                // A Pragmatic entity of another assembly is metadata, where a private setter does not show (Core.StoredProperty).
                if (property.IsStatic || property.IsIndexer || property.DeclaredAccessibility != Accessibility.Public || property.GetMethod is null || !Core.StoredProperty.HasSetter(property))
                    continue;
                if (pragmatic ? IsNavigation(property.Type) || property.GetAttributes().Any(a => a.AttributeClass?.Name == "NotMappedAttribute") : !Core.StoredProperty.HasPublicSetter(property))
                    continue;
                yield return property;
            }
        }
    }

    /// <summary>A Pragmatic trait's attribute on the type or a base type, by name.</summary>
    private static bool HasPragmatic(INamedTypeSymbol type, string attribute)
    {
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (t.GetAttributes().Any(a => a.AttributeClass?.Name == attribute && a.AttributeClass.ContainingNamespace.ToDisplayString() == "Pragmatic.Persistence.Entity"))
                return true;
        }

        return false;
    }

    // allowOwned: a Pragmatic entity's field, or an owned type's. An owned type there is a nested document, through its codec.
    private static DocField? FieldOf(IPropertySymbol property, string name, bool allowOwned, out string reason)
    {
        reason = "";
        var type = property.Type;
        var nullable = type.NullableAnnotation == NullableAnnotation.Annotated || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
        var scalar = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapped ? wrapped.TypeArguments[0] : type;
        if (ScalarKind(scalar) is { } kind)
            return new DocField(property, name, kind, nullable, null, kind, null);
        if (IsEmbeddedType(scalar))
            return new DocField(property, name, DocKind.Embedded, nullable, (INamedTypeSymbol)scalar, DocKind.Embedded, scalar);
        if (allowOwned && IsOwnedType(scalar))
            return new DocField(property, name, DocKind.Embedded, nullable, (INamedTypeSymbol)scalar.WithNullableAnnotation(NullableAnnotation.NotAnnotated), DocKind.Embedded, scalar) { Owned = true };
        if (scalar is INamedTypeSymbol { Name: "List", TypeArguments.Length: 1 } list && list.ContainingNamespace.ToDisplayString() == "System.Collections.Generic")
        {
            var element = list.TypeArguments[0];
            if (IsEmbeddedType(element))
                return new DocField(property, name, DocKind.List, nullable, (INamedTypeSymbol)element, DocKind.Embedded, element);
            if (ScalarKind(element) is { } elementKind and not (DocKind.Enum or DocKind.OptionSet or DocKind.Protected or DocKind.Localized or DocKind.DateOnly or DocKind.TimeOnly or DocKind.TimeSpan))
                return new DocField(property, name, DocKind.List, nullable, null, elementKind, element);
            reason = "a list holds [Embedded] documents or values of one kind (string, int, long, double, decimal, bool, Guid, DateTimeOffset)";
            return null;
        }

        reason = IsDocument(scalar)
            ? "a document does not hold another document: refer to it by its key, or make the type [Embedded]"
            : "the kinds are string, int, long, double, decimal, bool, Guid, DateTimeOffset, DateTime, DateOnly, TimeOnly, TimeSpan, an enum, a ProtectedValue, a LocalizedString, an [Embedded] type, and a List of these";
        return null;
    }

    /// <summary>
    ///     The result of a grouped Select as a model: its scalar members as the fields of the <c>$group</c> stage's documents (the key as
    ///     <c>_id</c>, an aggregate under its member's name). What a Where or an ordering after that Select translates against.
    /// </summary>
    public static DocModel Group(INamedTypeSymbol result, IReadOnlyDictionary<string, string> fieldOf)
    {
        var fields = new List<DocField>();
        foreach (var property in result.GetMembers().OfType<IPropertySymbol>())
        {
            if (fieldOf.TryGetValue(property.Name, out var name) && FieldOf(property, name, allowOwned: false, out _) is { } field)
                fields.Add(field);
        }

        return new DocModel(result, "", fields, null);
    }

    public static DocKind? ScalarKind(ITypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Enum)
            return OptionSets.Transforms.OptionSetTransform.IsOptionSet(type) ? DocKind.OptionSet : DocKind.Enum;
        switch (type.SpecialType)
        {
            case SpecialType.System_String: return DocKind.String;
            case SpecialType.System_Int32: return DocKind.Int32;
            case SpecialType.System_Int64: return DocKind.Int64;
            case SpecialType.System_UInt64: return DocKind.UInt64;
            case SpecialType.System_Double: return DocKind.Double;
            case SpecialType.System_Decimal: return DocKind.Decimal;
            case SpecialType.System_Boolean: return DocKind.Boolean;
            case SpecialType.System_DateTime: return DocKind.DateTime;
        }

        // Without the nullable annotation: a reference type's `?` (LocalizedString?) is in its display string, a struct's is a Nullable<T> unwrapped before.
        var name = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString();
        return name == "System.Guid" ? DocKind.Guid
            : name == "System.DateTimeOffset" ? DocKind.DateTimeOffset
            : name == "System.DateOnly" ? DocKind.DateOnly
            : name == "System.TimeOnly" ? DocKind.TimeOnly
            : name == "System.TimeSpan" ? DocKind.TimeSpan
            : name == Pragmatic.SourceGenerator.Core.ProtectedValueType.FullName ? DocKind.Protected
            : name == Pragmatic.SourceGenerator.Core.LocalizedStringType.FullName ? DocKind.Localized
            : null;
    }
}
