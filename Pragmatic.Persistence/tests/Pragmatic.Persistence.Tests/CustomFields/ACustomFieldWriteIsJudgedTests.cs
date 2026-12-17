using System.Text.Json;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.Persistence.Repository;
using Pragmatic.Persistence.Tests.Fakes;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.CustomFields;

/// <summary>
///     <see cref="CustomFieldWriteJudge" />: each kind takes its value and refuses another, an unknown field, a missing required one, an option
///     outside its set or inactive, and a change the caller may not write.
/// </summary>
public sealed class ACustomFieldWriteIsJudgedTests
{
    private sealed class Customer : IHasCustomFields
    {
        public CustomFieldValues CustomFields { get; set; } = new();
    }

    private sealed class Definition : CustomFieldDefinitionBase;

    private static Definition Field(string id, CustomFieldKind kind, bool required = false, string? write = null, string? optionSet = null, params Option[] options)
        => new()
        {
            EntityType = nameof(Customer), FieldId = id, Kind = kind, Required = required, WritePermission = write, OptionSet = optionSet,
            Options = [.. options],
        };

    private static Option Opt(string key, bool active = true) => new(key, LocalizedString.From(key), active);

    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>The set "segment" holds "retail" (active) and "legacy" (inactive).</summary>
    private static ValueTask<bool?> SegmentOptions(string set, string key, CancellationToken _)
        => ValueTask.FromResult<bool?>(set != "segment" ? null : key switch { "retail" => true, "legacy" => false, _ => null });

    private static async Task<CustomFieldError?> JudgeAsync(Customer row, Definition[] definitions, string[]? permissions = null, CustomFieldValues? original = null)
    {
        var judge = new CustomFieldWriteJudge(new FakeCurrentUser(true, permissions),
            (_, _) => ValueTask.FromResult<IReadOnlyList<CustomFieldDefinitionBase>>(definitions), SegmentOptions);
        try
        {
            await judge.JudgeAsync([new CustomFieldWrite(row, original is null, original ?? new CustomFieldValues())], CancellationToken.None);
            return null;
        }
        catch (PersistenceRuleViolationException refused)
        {
            return (CustomFieldError)refused.Error;
        }
    }

    private static Customer With(string fieldId, string json)
    {
        var row = new Customer();
        row.CustomFields.Set(fieldId, Json(json));
        return row;
    }

    [Theory]
    [InlineData(CustomFieldKind.Text, "\"blue\"", "42")]
    [InlineData(CustomFieldKind.TranslatedText, "{\"en\":\"Blue\",\"it\":\"Blu\"}", "\"Blue\"")]
    [InlineData(CustomFieldKind.Number, "9.5", "\"9.5\"")]
    [InlineData(CustomFieldKind.Boolean, "true", "\"true\"")]
    [InlineData(CustomFieldKind.Date, "\"2026-12-17\"", "\"17/12/2026\"")]
    [InlineData(CustomFieldKind.Link, "\"https://example.com/a\"", "\"ftp://example.com/a\"")]
    public async Task EachKind_TakesItsValue_AndRefusesAnother(CustomFieldKind kind, string valid, string invalid)
    {
        Definition[] fields = [Field("f", kind)];

        (await JudgeAsync(With("f", valid), fields)).Should().BeNull();
        (await JudgeAsync(With("f", invalid), fields))!.Reason.Should().Be(CustomFieldRefusal.WrongKind);
    }

    [Fact]
    public async Task ALinkThatIsNotAbsolute_IsRefused()
        => (await JudgeAsync(With("f", "\"/relative\""), [Field("f", CustomFieldKind.Link)]))!.Reason.Should().Be(CustomFieldRefusal.WrongKind);

    [Fact]
    public async Task AnEmptyTranslation_IsRefused()
        => (await JudgeAsync(With("f", "{}"), [Field("f", CustomFieldKind.TranslatedText)]))!.Reason.Should().Be(CustomFieldRefusal.WrongKind);

    [Fact]
    public async Task AFieldNoDefinitionDeclares_IsRefused()
    {
        var refusal = await JudgeAsync(With("ghost", "\"x\""), [Field("f", CustomFieldKind.Text)]);

        refusal!.Reason.Should().Be(CustomFieldRefusal.UnknownField);
        refusal.FieldId.Should().Be("ghost");
    }

    [Fact]
    public async Task ARequiredField_IsRefusedOnANewRowWithoutIt_AndTakenWithIt()
    {
        Definition[] fields = [Field("f", CustomFieldKind.Text, required: true)];

        (await JudgeAsync(new Customer(), fields))!.Reason.Should().Be(CustomFieldRefusal.Required);
        (await JudgeAsync(With("f", "\"x\""), fields)).Should().BeNull();
    }

    /// <summary>A field made required later does not lock the rows that predate it: a save that leaves the values alone passes.</summary>
    [Fact]
    public async Task ARequiredField_DoesNotRefuseASaveThatLeavesTheValuesAlone()
    {
        Definition[] fields = [Field("f", CustomFieldKind.Text, required: true), Field("g", CustomFieldKind.Text)];
        var row = With("g", "\"x\"");

        (await JudgeAsync(row, fields, original: row.CustomFields.Clone())).Should().BeNull();

        row.CustomFields.SetText("g", "y");
        (await JudgeAsync(row, fields, original: With("g", "\"x\"").CustomFields))!.Reason.Should().Be(CustomFieldRefusal.Required);
    }

    [Fact]
    public async Task AChoice_TakesAnActiveInlineOption_AndRefusesAnUnknownOrInactiveOne()
    {
        Definition[] fields = [Field("tier", CustomFieldKind.Choice, options: [Opt("gold"), Opt("tin", active: false)])];

        (await JudgeAsync(With("tier", "\"gold\""), fields)).Should().BeNull();
        (await JudgeAsync(With("tier", "\"silver\""), fields))!.Reason.Should().Be(CustomFieldRefusal.UnknownOption);
        (await JudgeAsync(With("tier", "\"tin\""), fields))!.Reason.Should().Be(CustomFieldRefusal.InactiveOption);
    }

    [Fact]
    public async Task AChoice_FromAnOptionSet_AsksTheSet()
    {
        Definition[] fields = [Field("segment", CustomFieldKind.Choice, optionSet: "segment")];

        (await JudgeAsync(With("segment", "\"retail\""), fields)).Should().BeNull();
        (await JudgeAsync(With("segment", "\"wholesale\""), fields))!.Reason.Should().Be(CustomFieldRefusal.UnknownOption);
        (await JudgeAsync(With("segment", "\"legacy\""), fields))!.Reason.Should().Be(CustomFieldRefusal.InactiveOption);
    }

    /// <summary>An option deactivated after a row chose it stays on that row: only a change is judged.</summary>
    [Fact]
    public async Task AnInactiveOption_AlreadyHeld_IsKept()
    {
        Definition[] fields = [Field("tier", CustomFieldKind.Choice, options: [Opt("tin", active: false)]), Field("note", CustomFieldKind.Text)];
        var row = With("tier", "\"tin\"");
        var original = row.CustomFields.Clone();
        row.CustomFields.SetText("note", "unrelated");

        (await JudgeAsync(row, fields, original: original)).Should().BeNull();
    }

    [Fact]
    public async Task AFieldWithAWritePermission_RefusesACallerWithoutIt_WhenTheSaveChangesIt()
    {
        Definition[] fields = [Field("salary", CustomFieldKind.Number, write: "hr.salary.write"), Field("note", CustomFieldKind.Text)];
        var row = With("salary", "100");

        var refusal = await JudgeAsync(row, fields);
        refusal!.Reason.Should().Be(CustomFieldRefusal.NotWritable);
        refusal.StatusCode.Should().Be(403);
        (await JudgeAsync(row, fields, permissions: ["hr.salary.write"])).Should().BeNull();
    }

    [Fact]
    public async Task AFieldWithAWritePermission_IsNotJudgedWhenTheSaveLeavesItAlone()
    {
        Definition[] fields = [Field("salary", CustomFieldKind.Number, write: "hr.salary.write"), Field("note", CustomFieldKind.Text)];
        var row = With("salary", "100");
        var original = row.CustomFields.Clone();
        row.CustomFields.SetText("note", "x");

        (await JudgeAsync(row, fields, original: original)).Should().BeNull();
    }

    [Fact]
    public async Task RemovingAValue_NeedsTheWritePermissionToo()
    {
        Definition[] fields = [Field("salary", CustomFieldKind.Number, write: "hr.salary.write")];
        var original = With("salary", "100").CustomFields;

        (await JudgeAsync(new Customer(), fields, original: original))!.Reason.Should().Be(CustomFieldRefusal.NotWritable);
    }

    [Fact]
    public async Task AnUnchangedRow_ReadsNoDefinitions()
    {
        var reads = 0;
        var judge = new CustomFieldWriteJudge(null, (_, _) =>
        {
            reads++;
            return ValueTask.FromResult<IReadOnlyList<CustomFieldDefinitionBase>>([]);
        }, SegmentOptions);
        var row = With("f", "\"x\"");

        await judge.JudgeAsync([new CustomFieldWrite(row, false, row.CustomFields.Clone())], CancellationToken.None);

        reads.Should().Be(0);
    }
}
