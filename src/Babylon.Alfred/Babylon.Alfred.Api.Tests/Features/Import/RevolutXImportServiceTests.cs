using Babylon.Alfred.Api.Features.Import.Services;
using Babylon.Alfred.Api.Features.Investments.Models.Requests;
using Babylon.Alfred.Api.Features.Investments.Services;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;
using FluentAssertions;
using Moq;
using Moq.AutoMock;

namespace Babylon.Alfred.Api.Tests.Features.Import;

public class RevolutXImportServiceTests
{
    private readonly AutoMocker autoMocker = new();
    private readonly RevolutXImportService sut;

    private const string BtcBuyJson = """
        [
          {
            "id": "6b168904-68d2-aef9-9c25-9a7156649ce8",
            "status": "completed",
            "type": "buy",
            "source": { "currency": "EUR", "amount": "1253.00" },
            "destination": { "currency": "BTC", "amount": "0.02756958", "fee": "0.00027556", "fee_currency": "BTC" },
            "processed_date": "2026-12-07T10:23:00.906Z"
          }
        ]
        """;

    public RevolutXImportServiceTests()
    {
        sut = autoMocker.CreateInstance<RevolutXImportService>();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetExistingImportFingerprintsAsync(It.IsAny<Guid>(), It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new HashSet<string>());

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync("BTC-EUR"))
            .ReturnsAsync(new Security { Id = Guid.NewGuid(), Ticker = "BTC-EUR", SecurityName = "Bitcoin" });

        autoMocker.GetMock<ITransactionService>()
            .Setup(x => x.CreateBulk(It.IsAny<Guid>(), It.IsAny<List<CreateTransactionRequest>>()))
            .ReturnsAsync(new List<Transaction>());
    }

    [Fact]
    public async Task ImportRevolutXTransactions_WithKnownTicker_ImportsAndUsesRevolutXBroker()
    {
        // Arrange
        var userId = Guid.NewGuid();
        List<CreateTransactionRequest>? captured = null;
        autoMocker.GetMock<ITransactionService>()
            .Setup(x => x.CreateBulk(userId, It.IsAny<List<CreateTransactionRequest>>()))
            .Callback<Guid, List<CreateTransactionRequest>>((_, requests) => captured = requests)
            .ReturnsAsync(new List<Transaction>());

        // Act
        var result = await sut.ImportRevolutXTransactions(userId, BtcBuyJson);

        // Assert
        result.Imported.Should().Be(1);
        result.SkippedDuplicates.Should().Be(0);
        result.Errors.Should().BeEmpty();
        captured.Should().ContainSingle();
        var request = captured![0];
        request.Ticker.Should().Be("BTC-EUR");
        request.Broker.Should().Be("Revolut X");
        request.ImportSource.Should().Be("RevolutX");
        request.ImportFingerprint.Should().Be("6b168904-68d2-aef9-9c25-9a7156649ce8");
        request.Timestamp.Should().NotBeNull();
    }

    [Fact]
    public async Task ImportRevolutXTransactions_WithUnknownTicker_ReportsErrorAndDoesNotImport()
    {
        // Arrange
        var userId = Guid.NewGuid();
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync("BTC-EUR"))
            .ReturnsAsync((Security?)null);

        // Act
        var result = await sut.ImportRevolutXTransactions(userId, BtcBuyJson);

        // Assert
        result.Imported.Should().Be(0);
        result.Errors.Should().ContainSingle(e => e.Fingerprint == "6b168904-68d2-aef9-9c25-9a7156649ce8");
    }

    [Fact]
    public async Task ImportRevolutXTransactions_ReimportingSamePage_SkipsAsDuplicate()
    {
        // Arrange
        var userId = Guid.NewGuid();
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetExistingImportFingerprintsAsync(userId, It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new HashSet<string> { "6b168904-68d2-aef9-9c25-9a7156649ce8" });

        // Act
        var result = await sut.ImportRevolutXTransactions(userId, BtcBuyJson);

        // Assert
        result.Imported.Should().Be(0);
        result.SkippedDuplicates.Should().Be(1);
    }

    [Fact]
    public async Task ImportRevolutXTransactions_WithRevertedId_DeletesExistingTransactionAndReportsReverted()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var existingTransactionId = Guid.NewGuid();
        var json = """
            [
              {
                "id": "6b168904-68d2-aef9-9c25-9a7156649ce8",
                "status": "reverted",
                "type": "buy",
                "source": { "currency": "EUR", "amount": "1253.00" },
                "destination": { "currency": "BTC", "amount": "0.02756958" },
                "processed_date": "2026-12-07T10:23:00.906Z"
              }
            ]
            """;

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetByImportFingerprintAsync(userId, "6b168904-68d2-aef9-9c25-9a7156649ce8"))
            .ReturnsAsync(new Transaction { Id = existingTransactionId });

        // Act
        var result = await sut.ImportRevolutXTransactions(userId, json);

        // Assert
        result.Reverted.Should().Be(1);
        autoMocker.GetMock<ITransactionService>().Verify(x => x.Delete(userId, existingTransactionId), Times.Once);
    }

    [Fact]
    public async Task ImportRevolutXTransactions_WithRevertedIdNotPreviouslyImported_DoesNothing()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var json = """
            [
              {
                "id": "not-imported-id",
                "status": "reverted",
                "type": "buy",
                "source": { "currency": "EUR", "amount": "1253.00" },
                "destination": { "currency": "BTC", "amount": "0.02756958" },
                "processed_date": "2026-12-07T10:23:00.906Z"
              }
            ]
            """;

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetByImportFingerprintAsync(userId, "not-imported-id"))
            .ReturnsAsync((Transaction?)null);

        // Act
        var result = await sut.ImportRevolutXTransactions(userId, json);

        // Assert
        result.Reverted.Should().Be(0);
        autoMocker.GetMock<ITransactionService>().Verify(x => x.Delete(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }
}
