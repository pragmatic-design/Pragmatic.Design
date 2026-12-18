using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.Persistence.Tests.Fakes;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.CustomFields;

/// <summary>
///     <see cref="CustomFieldForms" />: a form shows the fields its caller may read, in their order, with the options still in use, and says which
///     of them the caller may write.
/// </summary>
public sealed class ACustomFieldFormFollowsTheCallerTests
{
    private static CustomFieldDefinition Field(string id, int order, string? read = null, string? write = null, params Option[] options)
        => new(id, options.Length > 0 ? CustomFieldKind.Choice : CustomFieldKind.Text, LocalizedString.From(id), false, [.. options], null, order,
            read, write);

    [Fact]
    public void TheFields_ComeInTheirOrder_ThenByTheirId()
    {
        var form = CustomFieldForms.For([Field("wing", 2), Field("floor", 1), Field("beds", 2)], new FakeCurrentUser(true));

        form.Select(f => f.FieldId).Should().Equal("floor", "beds", "wing");
    }

    [Fact]
    public void AFieldTheCallerMayNotRead_IsLeftOut()
    {
        var form = CustomFieldForms.For([Field("floor", 1), Field("cost", 2, read: "catalog.cost.read")], new FakeCurrentUser(true));

        form.Select(f => f.FieldId).Should().Equal("floor");
    }

    [Fact]
    public void AFieldTheCallerMayRead_ButNotWrite_IsShownReadOnly()
    {
        var form = CustomFieldForms.For([Field("cost", 1, read: "catalog.cost.read", write: "catalog.cost.write")],
            new FakeCurrentUser(true, ["catalog.cost.read"]));

        form.Should().ContainSingle().Which.Writable.Should().BeFalse();
    }

    [Fact]
    public void AFieldWithoutPermissions_IsWritable()
        => CustomFieldForms.For([Field("floor", 1)], new FakeCurrentUser(true)).Should().ContainSingle().Which.Writable.Should().BeTrue();

    [Fact]
    public void AnInactiveOption_IsNotOffered()
    {
        var form = CustomFieldForms.For(
            [Field("wing", 1, options: [new Option("east", LocalizedString.From("East"), true), new Option("west", LocalizedString.From("West"), false)])],
            new FakeCurrentUser(true));

        form.Should().ContainSingle().Which.Options.Select(o => o.Key).Should().Equal("east");
    }

    [Fact]
    public void NoCaller_SeesOnlyTheFieldsNoPermissionGuards()
    {
        var form = CustomFieldForms.For([Field("floor", 1), Field("cost", 2, read: "catalog.cost.read")], caller: null);

        form.Select(f => f.FieldId).Should().Equal("floor");
    }
}
