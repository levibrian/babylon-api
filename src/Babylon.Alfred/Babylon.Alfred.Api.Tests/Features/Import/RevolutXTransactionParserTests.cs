using Babylon.Alfred.Api.Features.Import.Services;
using Babylon.Alfred.Api.Shared.Data.Models;
using FluentAssertions;

namespace Babylon.Alfred.Api.Tests.Features.Import;

public class RevolutXTransactionParserTests
{
    // Real buy from the spec (.ai/planning/revolut-x-import.md), 7/12/2026 tramo 1.
    private const string BtcBuyJson = """
        [
          {
            "id": "6b168904-68d2-aef9-9c25-9a7156649ce8",
            "status": "completed",
            "type": "buy",
            "source": { "currency": "EUR", "amount": "1253.00", "account": { "type": "revolut", "display_name": "Personal" } },
            "destination": { "currency": "BTC", "amount": "0.02756958", "fee": "0.00027556", "fee_currency": "BTC", "account": { "type": "revolut_x", "display_name": "Crypto Primary" } },
            "created_date": "2026-12-07T10:23:00.905Z",
            "processed_date": "2026-12-07T10:23:00.906Z",
            "description": "Exchanged to BTC"
          }
        ]
        """;

    [Fact]
    public void Parse_WithRealBtcBuy_MapsFieldsAndComputesFeeFromTransaction()
    {
        // Act
        var result = RevolutXTransactionParser.Parse(BtcBuyJson);

        // Assert
        result.Rows.Should().ContainSingle();
        var row = result.Rows[0];
        row.Ticker.Should().Be("BTC-EUR");
        row.TransactionType.Should().Be(TransactionType.Buy);
        row.Timestamp.Should().Be(new DateTime(2026, 12, 7, 10, 23, 0, 906, DateTimeKind.Utc));
        row.SharesQuantity.Should().Be(0.02756958m);
        row.Fingerprint.Should().Be("6b168904-68d2-aef9-9c25-9a7156649ce8");
        row.Fees.Should().BeApproximately(12.40m, 0.01m);
        // TotalAmount (Amount + Fees) must reconstruct exactly to source.amount (cost basis includes the in-kind fee).
        (row.SharesQuantity * row.SharePrice + row.Fees).Should().BeApproximately(1253.00m, 0.01m);
        result.Errors.Should().BeEmpty();
        result.RevertedFingerprints.Should().BeEmpty();
    }

    [Fact]
    public void Parse_WithSell_MapsSharesFromSourceAndTotalAmountFromDestination()
    {
        var json = """
            [
              {
                "id": "11111111-1111-1111-1111-111111111111",
                "status": "completed",
                "type": "sell",
                "source": { "currency": "ETH", "amount": "1.5" },
                "destination": { "currency": "EUR", "amount": "3000.00" },
                "processed_date": "2026-12-07T11:00:00.000Z"
              }
            ]
            """;

        // Act
        var result = RevolutXTransactionParser.Parse(json);

        // Assert
        result.Rows.Should().ContainSingle();
        var row = result.Rows[0];
        row.Ticker.Should().Be("ETH-EUR");
        row.TransactionType.Should().Be(TransactionType.Sell);
        row.SharesQuantity.Should().Be(1.5m);
        row.SharePrice.Should().Be(2000m);
        row.Fees.Should().Be(0m);
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("failed")]
    public void Parse_WithNonCompletedStatus_IsSilentlyDropped(string status)
    {
        var json = $$"""
            [
              {
                "id": "22222222-2222-2222-2222-222222222222",
                "status": "{{status}}",
                "type": "buy",
                "source": { "currency": "EUR", "amount": "100.00" },
                "destination": { "currency": "BTC", "amount": "0.001", "fee": "0", "fee_currency": "BTC" },
                "processed_date": "2026-12-07T11:00:00.000Z"
              }
            ]
            """;

        // Act
        var result = RevolutXTransactionParser.Parse(json);

        // Assert
        result.Rows.Should().BeEmpty();
        result.Errors.Should().BeEmpty();
        result.RevertedFingerprints.Should().BeEmpty();
    }

    [Fact]
    public void Parse_WithRevertedStatus_IsCollectedSeparatelyNotAsError()
    {
        var json = """
            [
              {
                "id": "33333333-3333-3333-3333-333333333333",
                "status": "reverted",
                "type": "buy",
                "source": { "currency": "EUR", "amount": "100.00" },
                "destination": { "currency": "BTC", "amount": "0.001", "fee": "0", "fee_currency": "BTC" },
                "processed_date": "2026-12-07T11:00:00.000Z"
              }
            ]
            """;

        // Act
        var result = RevolutXTransactionParser.Parse(json);

        // Assert
        result.Rows.Should().BeEmpty();
        result.Errors.Should().BeEmpty();
        result.RevertedFingerprints.Should().ContainSingle("33333333-3333-3333-3333-333333333333");
    }

    [Theory]
    [InlineData("send")]
    [InlineData("receive")]
    [InlineData("stake")]
    [InlineData("un_stake")]
    [InlineData("reward")]
    public void Parse_WithUnsupportedType_ReportsAsError(string type)
    {
        var json = $$"""
            [
              {
                "id": "44444444-4444-4444-4444-444444444444",
                "status": "completed",
                "type": "{{type}}",
                "source": { "currency": "EUR", "amount": "100.00" },
                "destination": { "currency": "BTC", "amount": "0.001" },
                "processed_date": "2026-12-07T11:00:00.000Z"
              }
            ]
            """;

        // Act
        var result = RevolutXTransactionParser.Parse(json);

        // Assert
        result.Rows.Should().BeEmpty();
        result.Errors.Should().ContainSingle(e => e.Fingerprint == "44444444-4444-4444-4444-444444444444");
    }

    [Fact]
    public void Parse_WithUnmappedCurrency_ReportsAsError()
    {
        var json = """
            [
              {
                "id": "55555555-5555-5555-5555-555555555555",
                "status": "completed",
                "type": "buy",
                "source": { "currency": "EUR", "amount": "100.00" },
                "destination": { "currency": "DOGE", "amount": "500", "fee": "0", "fee_currency": "DOGE" },
                "processed_date": "2026-12-07T11:00:00.000Z"
              }
            ]
            """;

        // Act
        var result = RevolutXTransactionParser.Parse(json);

        // Assert
        result.Rows.Should().BeEmpty();
        result.Errors.Should().ContainSingle(e => e.Fingerprint == "55555555-5555-5555-5555-555555555555");
    }

    [Fact]
    public void Parse_WithHypeCurrency_MapsToHype32196UsdTicker()
    {
        var json = """
            [
              {
                "id": "66666666-6666-6666-6666-666666666666",
                "status": "completed",
                "type": "buy",
                "source": { "currency": "EUR", "amount": "481.00" },
                "destination": { "currency": "HYPE", "amount": "10", "fee": "0", "fee_currency": "HYPE" },
                "processed_date": "2026-12-07T11:00:00.000Z"
              }
            ]
            """;

        // Act
        var result = RevolutXTransactionParser.Parse(json);

        // Assert
        result.Rows.Should().ContainSingle();
        result.Rows[0].Ticker.Should().Be("HYPE32196-USD");
    }
}
