using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Diagnostics;

/// <summary>What an enum marked <c>[OptionSet]</c> cannot declare.</summary>
internal static class OptionSetDiagnostics
{
    /// <summary>PRAG0643: two values of an option set have the same key, so a stored key would not say which one it is.</summary>
    public static readonly DiagnosticDescriptor DuplicateKey = DiagnosticFactory.Error(
        "PRAG0643",
        "Two values of an option set have the same key",
        "[OptionSet] on '{0}': the key '{1}' names two values — give one of them another key with [Option(\"…\")]",
        "A row stores the key, not the number: two values with one key would read back as the same value.");

    /// <summary>PRAG0644: an option set on a [Flags] enum, whose combinations have no single key.</summary>
    public static readonly DiagnosticDescriptor FlagsEnum = DiagnosticFactory.Error(
        "PRAG0644",
        "An option set cannot be a [Flags] enum",
        "[OptionSet] on '{0}': a [Flags] enum holds combinations of values, and an option set stores one key per row — remove one of the two attributes",
        "An option is one choice from a list; a combination of flags is several, and has no key of its own.");

    /// <summary>PRAG0645: an option set declared inside a type, where its <c>{Enum}Options</c> class could not sit beside it.</summary>
    public static readonly DiagnosticDescriptor NestedEnum = DiagnosticFactory.Error(
        "PRAG0645",
        "An option set must be declared in a namespace",
        "[OptionSet] on '{0}': the enum is declared inside '{1}' — move it to the namespace, where its {0}Options class is generated",
        "The generated class that converts, checks and describes the options sits beside the enum, and a type cannot be extended from outside.");

    /// <summary>PRAG0646: a key the column cannot hold — empty, or longer than the 64 characters it is stored in.</summary>
    public static readonly DiagnosticDescriptor UnstorableKey = DiagnosticFactory.Error(
        "PRAG0646",
        "An option key must be 1 to 64 characters",
        "[OptionSet] on '{0}': the key '{1}' is empty or longer than 64 characters — name a shorter one with [Option(\"...\")]",
        "A key is stored in a column of 64 characters on every engine. An empty key names nothing a reader could send back.");

    /// <summary>PRAG0647: a <c>[Lookup(Active = …)]</c> that names no <c>bool</c> property of the row, so no write could be judged by it.</summary>
    public static readonly DiagnosticDescriptor LookupActiveNotABool = DiagnosticFactory.Error(
        "PRAG0647",
        "A lookup's Active member must be a bool property",
        "[Lookup] on '{0}': Active names '{1}', which is not a readable bool property of '{0}' — name the property that says whether a row may still be chosen",
        "A write that sets a reference to a lookup row reads this member to refuse an inactive row; a name that is not a bool property would leave every row choosable.");

    /// <summary>PRAG0648: <c>[TenantOptions]</c> on a member that cannot hold a key.</summary>
    public static readonly DiagnosticDescriptor TenantOptionsNotAString = DiagnosticFactory.Error(
        "PRAG0648",
        "A [TenantOptions] member must be a string",
        "[TenantOptions] on '{0}.{1}': the member is not a string — an option of a tenant's list is stored by its key, which is text",
        "The member holds the key of an option the tenant wrote; no write of another type could be looked up in the option table.");

    /// <summary>PRAG0649: <c>[TenantOptions]</c> naming a set the option table cannot store.</summary>
    public static readonly DiagnosticDescriptor TenantOptionsSetUnstorable = DiagnosticFactory.Error(
        "PRAG0649",
        "A [TenantOptions] set name must be 1 to 64 characters",
        "[TenantOptions] on '{0}.{1}': the set name '{2}' is empty or longer than 64 characters — name the list in 1 to 64 characters",
        "The option table stores the set's name in a column of 64 characters on every engine, and an empty name says nothing about which list a key comes from.");

    /// <summary>PRAG0653: a <c>[Lookup(Label = …)]</c> that names no text property of the row, so no DTO could read a label from it.</summary>
    public static readonly DiagnosticDescriptor LookupLabelNotText = DiagnosticFactory.Error(
        "PRAG0653",
        "A lookup's Label member must be a string or a LocalizedString property",
        "[Lookup] on '{0}': Label names '{1}', which is not a readable string or LocalizedString property of '{0}' — name the property a row is shown by",
        "A DTO member marked [OptionLabel] over a key to this lookup reads this member as the row's label; a name that is not text would give it nothing to read.");

    /// <summary>PRAG0654: a <c>[Sort(ByLabel = true)]</c> or <c>[Filter(ByLabel = true)]</c> over a member that holds no option, so there is no label to compare.</summary>
    public static readonly DiagnosticDescriptor ByLabelMemberHoldsNoOption = DiagnosticFactory.Error(
        "PRAG0654",
        "A sort or a filter by label must name a member that holds an option",
        "[{0}(ByLabel = true)] on '{1}.{2}' names '{3}' of '{4}', which is not an enum marked [OptionSet], a member marked [TenantOptions], or a foreign key to a [Lookup] that names its Label — name the member that holds the option, or drop ByLabel",
        "A label is the text of an option in the caller's language; the query computes it from the member's source, and a member that holds no option has none. Without this error the sort or the filter would compare nothing.");

    /// <summary>
    ///     PRAG0655: <c>ByLabel</c> on a <c>[Filter]</c> or <c>[Sort]</c> of a type that is not a <c>[Query]</c> — a filter object, a grid filter, a
    ///     resource's override — whose generator does not compute the label, and would compare the text with the stored key.
    /// </summary>
    public static readonly DiagnosticDescriptor ByLabelOutsideAQuery = DiagnosticFactory.Error(
        "PRAG0655",
        "A sort or a filter by label is computed only on a [Query]",
        "[{0}(ByLabel = true)] on '{1}.{2}': '{1}' is not a [Query], and only a [Query] computes an option's label — move the property to the query, or drop ByLabel",
        "A filter object ([FilterDto]), a grid filter and a resource's override read [Filter] and [Sort] without ByLabel: there, the text the caller sends would be compared with the stored key, and match nothing.");
}
