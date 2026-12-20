using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Pragmatic.Persistence.Sql;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     The filter families a Pragmatic entity's reads carry on the runtime path (<c>IQueryable</c> over a session): the same marked predicates a
///     generated plan carries (<see cref="EntityModel.SoftDeletePredicate" />, <see cref="EntityModel.FamilyPredicate" />), numbered as one
///     statement numbers them, with a slot for each rule the runtime translates. The numbering is the entity's own: the runtime renumbers it
///     after the slots of the entities the statement already reads. As a to-one navigation's target the entity carries its live rows and its
///     tenancy, as a generated plan's join does (<see cref="EntityModel.NavigationFamilyPredicate" />), in the same numbering.
/// </summary>
internal static class EntityFamilies
{
    private static readonly Regex FamilyMark = new(@"\{fam:([^}]*)\}", RegexOptions.Compiled);

    private static readonly Regex DimensionValue = new(@"\{fv:([^}]+)\}", RegexOptions.Compiled);

    /// <summary>The families of <paramref name="entity" />; null when they exceed what one statement's mask holds (the runtime path then refuses the entity).</summary>
    public static EntityFamiliesModel? Of(EntityModel entity)
    {
        var text = Joined(entity.SoftDeletePredicate, entity.FamilyPredicate);
        var target = Joined(entity.SoftDeletePredicate, entity.NavigationFamilyPredicate); // its parts are the root's: no slot of its own

        var keys = new SortedSet<string>(StringComparer.Ordinal);
        if (text is not null)
            foreach (Match match in FamilyMark.Matches(text))
                keys.Add(match.Groups[1].Value);
        var slots = keys.ToList(); // in the ordinal order of their keys, as a plan numbers them
        var ruleKeys = entity.Rules.Select(entity.RuleKey).ToList();
        foreach (var key in ruleKeys)
        {
            if (!slots.Contains(key))
                slots.Add(key);
        }

        if (slots.Count > 32)
            return null; // a mask holds two bits per slot, 32 slots

        var root = Dialects(Numbered(text, slots));

        // The dimensions by name in ordinal order (the same in every dialect), each mark rewritten to its index.
        var dimensions = new SortedSet<string>(StringComparer.Ordinal);
        if (root[0] is { } sample)
            foreach (Match match in DimensionValue.Matches(sample))
                dimensions.Add(match.Groups[1].Value);
        var ordered = dimensions.ToArray();

        return new EntityFamiliesModel(
            slots.Select(PlanBuilder.Slot).ToEquatableArray(),
            Texts(root, ordered),
            Texts(Dialects(Numbered(target, slots)), ordered),
            ruleKeys.Select(k => slots.IndexOf(k)).ToEquatableArray(),
            ordered.ToEquatableArray());
    }

    private static string? Joined(string? first, string? second)
        => first is null ? second : second is null ? first : first + " AND " + second;

    private static string? Numbered(string? text, List<string> slots)
    {
        for (var i = 0; text is not null && i < slots.Count; i++)
            text = text.Replace("{fam:" + slots[i] + "}", "{f:" + Index(i) + "}").Replace("{/fam:" + slots[i] + "}", "{/f:" + Index(i) + "}");
        return text;
    }

    private static string?[] Dialects(string? text)
    {
        string? For(SqlDialect dialect) => text is null ? null : PlanBuilder.ResolveDimensions(PlanBuilder.ResolveScopes(text, dialect), dialect);
        return [For(SqlDialect.Sqlite), For(SqlDialect.PostgreSql), For(SqlDialect.SqlServer), For(SqlDialect.MySql), For(SqlDialect.Oracle)];
    }

    private static DialectTextsModel Texts(string?[] texts, string[] dimensions)
    {
        for (var t = 0; t < texts.Length; t++)
        {
            for (var k = 0; texts[t] is not null && k < dimensions.Length; k++)
                texts[t] = texts[t]!.Replace("{fv:" + dimensions[k] + "}", "{fv:" + Index(k) + "}");
        }

        return new DialectTextsModel(texts[0], texts[1], texts[2], texts[3], texts[4]);
    }

    private static string Index(int value) => value.ToString(CultureInfo.InvariantCulture);
}
