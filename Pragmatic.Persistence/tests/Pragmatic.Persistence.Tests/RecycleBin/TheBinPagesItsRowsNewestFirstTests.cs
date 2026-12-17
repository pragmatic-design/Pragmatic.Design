using Pragmatic.Persistence.RecycleBin;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Persistence.Tests.RecycleBin;

/// <summary>
///     The generated list action gathers the rows of every type of the bin and hands them to <see cref="RecycleBinPaging.Page" />: the
///     period, the order and the page are decided here, once, for every boundary.
/// </summary>
public class TheBinPagesItsRowsNewestFirstTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private static RecycleBinEntry Row(string type, int id, int hoursAgo) => new()
    {
        Type = type,
        Id = new Guid(id, 0, 0, new byte[8]),
        Name = $"{type} {id}",
        DeletedAt = Noon.AddHours(-hoursAgo),
        Restorable = true,
    };

    [Fact]
    public void Rows_AreOrderedNewestFirst_AcrossTypes()
    {
        var page = RecycleBinPaging.Page([Row("Property", 1, 5), Row("RoomType", 2, 1), Row("Amenity", 3, 3)], null, null, 1, 50);

        page.Items.Select(e => e.Id.ToString()[..8]).Should().Equal("00000002", "00000003", "00000001");
        page.TotalCount.Should().Be(3);
    }

    /// <summary>Two rows deleted in the same instant keep their order, so a row is never on two pages nor on none.</summary>
    [Fact]
    public void ATie_IsBrokenByTypeThenKey()
    {
        var page = RecycleBinPaging.Page([Row("RoomType", 2, 1), Row("Property", 9, 1), Row("Property", 4, 1)], null, null, 1, 50);

        page.Items.Select(e => (e.Type, e.Id.ToString()[..8])).Should()
            .Equal(("Property", "00000004"), ("Property", "00000009"), ("RoomType", "00000002"));
    }

    /// <summary>The start is inclusive and the end exclusive, so two consecutive periods share no row.</summary>
    [Fact]
    public void ThePeriod_IncludesItsStart_AndExcludesItsEnd()
    {
        var rows = new[] { Row("Property", 1, 10), Row("Property", 2, 5), Row("Property", 3, 1) };

        var page = RecycleBinPaging.Page(rows, Noon.AddHours(-10), Noon.AddHours(-1), 1, 50);

        page.Items.Select(e => e.Name).Should().Equal("Property 2", "Property 1");
        page.TotalCount.Should().Be(2, "the count is of the period, not of the bin");
    }

    [Fact]
    public void ASecondPage_HoldsWhatTheFirstLeftOut()
    {
        var rows = Enumerable.Range(1, 5).Select(i => Row("Property", i, i)).ToList();

        var second = RecycleBinPaging.Page(rows, null, null, 2, 2);

        second.Items.Select(e => e.Name).Should().Equal("Property 3", "Property 4");
        second.TotalCount.Should().Be(5);
        second.Page.Should().Be(2);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(1000, RecycleBinPaging.MaxPageSize)]
    public void APageSizeOutOfBounds_IsBroughtWithinThem(int asked, int expected)
        => RecycleBinPaging.Page([], null, null, 1, asked).PageSize.Should().Be(expected);

    [Fact]
    public void APageBelowOne_ReadsTheFirst()
    {
        var page = RecycleBinPaging.Page([Row("Property", 1, 1)], null, null, 0, 10);

        page.Page.Should().Be(1);
        page.Items.Should().ContainSingle();
    }
}
