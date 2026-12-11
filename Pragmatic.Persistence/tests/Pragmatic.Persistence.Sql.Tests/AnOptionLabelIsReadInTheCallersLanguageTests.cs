using Pragmatic.Internationalization.Context;
using Xunit;

namespace PragmaticEntities.Tests;

/// <summary>
///     A DTO property marked <c>[OptionLabel("State")]</c>, read by the Sql engine's projection: the column holds the key, and the DTO carries
///     the label of the option in the culture of the caller, as <c>FromEntity</c> computes it.
/// </summary>
public class AnOptionLabelIsReadInTheCallersLanguageTests
{
    [Theory]
    [InlineData("en", "On the road", "Packed")]
    [InlineData("it", "In viaggio", "Imballata")]
    public async Task The_projection_carries_the_label_in_the_callers_language(string culture, string state, string previous)
    {
        using var session = ShapeRoundTripTests.Open(null);
        await session.InsertAsync(new Shipment { Code = "S-1", State = ShipmentState.Shipped, Previous = ShipmentState.Packed });
        await session.InsertAsync(new Shipment { Code = "S-2", State = ShipmentState.Delivered });

        var before = I18NContext.Current;
        I18NContext.Current = I18NContext.ForCulture(culture);
        try
        {
            var rows = await session.Query<Shipment>().OrderBy(s => s.Code).Project<ShipmentLabelDto>().ToListAsync();

            Assert.Equal((state, previous), (rows[0].StateLabel, rows[0].PreviousLabel));
            Assert.Equal(("delivered", (string?)null), (rows[1].StateLabel, rows[1].PreviousLabel));
        }
        finally
        {
            I18NContext.Current = before;
        }
    }
}
