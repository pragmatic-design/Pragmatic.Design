using System.Linq.Expressions;
using System.Reflection;
using Pragmatic.Internationalization.Context;
using Pragmatic.Internationalization.Types;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     What a generated projection or query writes to read the label of an option kept in a table (<see cref="TenantOptionsAttribute" />, a
///     <c>[Lookup(Label = …)]</c>): a subquery on the table, in the query that reads the row, and the label in the caller's language.
/// </summary>
/// <remarks>
///     A generated projection is a static expression and has no database to name the table with. It names it with <see cref="Table{TOption}" />
///     instead, and the engine that runs the query puts its own table there: EF Core's <c>OptionTableQueryInterceptor</c> puts the context's
///     query root. Without a database, in <c>FromEntity</c>, the label is not read at all.
/// </remarks>
public static class OptionLabels
{
    /// <summary>The fallback language after the caller's culture and its language, as <see cref="LocalizedString" /> has it.</summary>
    private const string Fallback = "en";

    private static readonly MemberInfo CultureMember = ((MemberExpression)((Expression<Func<string>>)(() => Culture)).Body).Member;

    /// <summary>The option table, inside a query the engine runs: a stand-in the engine replaces, which cannot be read in memory.</summary>
    public static IQueryable<TOption> Table<TOption>()
        where TOption : class
        => OptionTable<TOption>.Instance;

    /// <summary>
    ///     The label read from the table, in the caller's content language (<see cref="LocalizedString.Content" />): a table's label is stored
    ///     content, not a text the application ships (#1141). Null when the row holds no option or the table no such key.
    /// </summary>
    public static string? Read(LocalizedString? label) => label?.Content;

    /// <summary>
    ///     The caller's culture inside an expression that <see cref="InCulture{T, TResult}" /> binds: a stand-in for the culture's name, written
    ///     into the query as a constant. Read anywhere else, it throws.
    /// </summary>
    /// <exception cref="InvalidOperationException">Always: the expression was run without <see cref="InCulture{T, TResult}" />.</exception>
    public static string Culture => throw new InvalidOperationException(
        "OptionLabels.Culture stands for the caller's culture inside an expression OptionLabels.InCulture binds; the expression was run without it.");

    /// <summary>
    ///     The label as a sort or a filter compares it inside the query: the first culture of <see cref="Cultures" /> the label holds; null when it
    ///     holds none of them. An engine translates it to the extraction of those members of the label's JSON, in order.
    /// </summary>
    /// <remarks>
    ///     A generated query binds <paramref name="culture" /> to the caller's whole order (<see cref="InCallersCulture{T, TResult}" />): the
    ///     content language, its fallback chain, <c>en</c>, then the supported cultures in ordinal order, which stand for the "any translation"
    ///     <see cref="LocalizedString.Get(string)" /> takes last (<see cref="I18NContext.QueryTranslationOrder" />). So a grid sorted on a
    ///     translated name is ordered by what its rows show, whenever the stored values hold supported cultures only.
    /// </remarks>
    public static string? Text(LocalizedString? label, string culture)
    {
        if (label is null)
            return null;
        IReadOnlyDictionary<string, string> translations = label;
        foreach (var candidate in Cultures(culture))
        {
            if (translations.TryGetValue(candidate, out var text))
                return text;
        }

        return null;
    }

    /// <summary>
    ///     The languages <see cref="Text" /> tries, in order. For an order a generated query bound (<see cref="InCallersCulture{T, TResult}" />),
    ///     the cultures it names, separated by <c>|</c>. For a single name: the culture, its language (<c>it-IT</c> → <c>it</c>), <c>en</c>. Each
    ///     once, the empty name of the invariant culture left out.
    /// </summary>
    /// <exception cref="ArgumentException">The name holds a character a culture's name does not (one outside letters, digits, '-' and '_').</exception>
    public static IReadOnlyList<string> Cultures(string culture)
    {
        Ensure.Ensure.ThrowIfNull(culture);
        // An engine writes the names into the statement (a JSON path is a literal on Oracle): only a culture name's own characters get there.
        foreach (var c in culture)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_' and not OrderSeparator)
                throw new ArgumentException($"'{culture}' is not the name of a culture.", nameof(culture));
        }

        if (culture.Contains(OrderSeparator, StringComparison.Ordinal))
        {
            var listed = new List<string>();
            foreach (var name in culture.Split(OrderSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!listed.Contains(name, StringComparer.OrdinalIgnoreCase))
                    listed.Add(name);
            }

            return listed;
        }

        var cultures = new List<string>(3);
        var separator = culture.IndexOfAny(['-', '_']);
        foreach (var candidate in new[] { culture, separator > 0 ? culture[..separator] : "", Fallback })
        {
            if (candidate.Length > 0 && !cultures.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                cultures.Add(candidate);
        }

        return cultures;
    }

    /// <summary>
    ///     <paramref name="expression" /> with every <see cref="Culture" /> in it replaced by <paramref name="culture" />, as a constant: a
    ///     statement that reads one language of a JSON label names the language in its text (Oracle's <c>JSON_VALUE</c> takes a literal path),
    ///     so the language is part of the query, not one of its values.
    /// </summary>
    public static Expression<Func<T, TResult>> InCulture<T, TResult>(Expression<Func<T, TResult>> expression, string culture)
    {
        Ensure.Ensure.ThrowIfNull(expression);
        Cultures(culture);
        return (Expression<Func<T, TResult>>)new OptionLabelCultureBinder(CultureMember, culture).Visit(expression);
    }

    /// <summary>
    ///     <see cref="InCulture{T, TResult}" /> in the caller's order: every culture a query tries for stored content read in the caller's
    ///     content language (<see cref="I18NContext.ContentCulture" />, <see cref="I18NContext.QueryTranslationOrder" />), as one constant.
    ///     What a generated sort or filter by label writes.
    /// </summary>
    /// <remarks>
    ///     The whole order is the constant, not the content language alone: the fallback chain may depend on the tenant, and EF Core caches the
    ///     statement it translates by the expression's constants.
    /// </remarks>
    public static Expression<Func<T, TResult>> InCallersCulture<T, TResult>(Expression<Func<T, TResult>> expression)
        => InCulture(expression, CallersOrder());

    /// <summary>The caller's order (<see cref="I18NContext.QueryTranslationOrder" /> in the content language), joined by <c>|</c>.</summary>
    public static string CallersOrder()
    {
        var context = I18NContext.Current;
        return string.Join(OrderSeparator, context.QueryTranslationOrder(context.ContentCulture.Code));
    }

    /// <summary>What separates the cultures of an order bound as one constant.</summary>
    private const char OrderSeparator = '|';

    /// <summary>
    ///     The label of the option <paramref name="member" /> holds, in the caller's culture (<see cref="Text" />'s order), inside a predicate or an
    ///     ordering key the Sql engine compiles: a declared query's <c>[Filter(ByLabel = true)]</c> and <c>[Sort(ByLabel = true)]</c>. The member is
    ///     a <see cref="TenantOptionsAttribute" /> member or a foreign key to a <c>[Lookup(Label = …)]</c>, read from the row; the generator writes a
    ///     subquery on the option's table. Read anywhere else, it throws.
    /// </summary>
    /// <exception cref="InvalidOperationException">Always: the expression was run instead of compiled.</exception>
    public static string? Label<TKey>(TKey member) => throw new InvalidOperationException(
        "OptionLabels.Label stands for the label of an option inside a predicate or an ordering key the Sql engine compiles; it was run instead.");

    /// <summary>
    ///     The <paramref name="index" />-th language <see cref="Label{TKey}" /> tries for the caller (the caller's order, see
    ///     <see cref="CallersOrder" />): the last of the order again where it names fewer than the statement does, so a compiled statement
    ///     always names the same number.
    /// </summary>
    /// <remarks>
    ///     ⚠️ A statement the Sql engine compiles names a fixed number of languages (sixteen): an order longer than that is cut, and a row
    ///     translated only in a culture past the cut orders as a row without a label.
    /// </remarks>
    public static string CallersCulture(int index)
    {
        var cultures = Cultures(CallersOrder());
        return cultures[Math.Min(index, cultures.Count - 1)];
    }
}
