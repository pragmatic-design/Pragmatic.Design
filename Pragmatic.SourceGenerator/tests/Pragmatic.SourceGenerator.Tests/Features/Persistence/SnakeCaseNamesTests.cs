using Pragmatic.Contracts;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     The snake_case form of a name the generator derives from a C# identifier: one rule, read by the schema, EF Core and both engines.
/// </summary>
public class SnakeCaseNamesTests
{
    [Theory]
    [InlineData("OrderLines", "order_lines")]
    [InlineData("CustomerId", "customer_id")]
    [InlineData("PersistenceId", "persistence_id")]
    [InlineData("Identity_Email", "identity_email")]
    [InlineData("Price_Amount", "price_amount")]
    [InlineData("HTTPRequests", "http_requests")]
    [InlineData("IOStream", "io_stream")]
    [InlineData("Address2Line", "address2_line")]
    [InlineData("Line2", "line2")]
    [InlineData("IX_OrderLines_CustomerId", "ix_order_lines_customer_id")]
    [InlineData("already_snake", "already_snake")]
    [InlineData("Id", "id")]
    public void AnIdentifier_IsLowercasedAndSplitAtEachWord(string name, string expected)
        => SnakeCaseNames.Of(name).Should().Be(expected);

    [Fact]
    public void AnEmptyName_StaysEmpty()
        => SnakeCaseNames.Of("").Should().Be("");

    private static readonly Dictionary<string, string> Renamed = new() { ["IsDeleted"] = "is_deleted", ["ValidTo"] = "valid_to" };

    [Theory]
    [InlineData("\"IsDeleted\" = false", "\"is_deleted\" = false")]
    [InlineData("[IsDeleted] = 0", "[is_deleted] = 0")]
    [InlineData("\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"", "\"valid_to\" IS NULL OR \"valid_to\" >= \"ValidFrom\"")]
    [InlineData("\"Status\" = 'IsDeleted'", "\"Status\" = 'IsDeleted'")]
    [InlineData("\"Note\" = 'it''s \"IsDeleted\"'", "\"Note\" = 'it''s \"IsDeleted\"'")]
    public void AQuotedIdentifier_IsRenamed_AndNothingElseIs(string sql, string expected)
        => SnakeCaseNames.RenameQuoted(sql, Renamed).Should().Be(expected);
}
