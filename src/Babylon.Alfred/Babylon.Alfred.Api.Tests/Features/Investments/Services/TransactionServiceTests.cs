using AutoFixture;
using Babylon.Alfred.Api.Features.Investments.Models.Requests;
using Babylon.Alfred.Api.Features.Investments.Models.Responses;
using Babylon.Alfred.Api.Features.Investments.Models.Responses.Portfolios;
using Babylon.Alfred.Api.Features.Investments.Services;
using Babylon.Alfred.Api.Features.Investments.Shared;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.AutoMock;
using Babylon.Alfred.Api.Infrastructure.YahooFinance.Services;

namespace Babylon.Alfred.Api.Tests.Features.Investments.Services;

public class TransactionServiceTests
{
    private readonly Fixture fixture = new();
    private readonly AutoMocker autoMocker = new();
    private readonly TransactionService sut;

    public TransactionServiceTests()
    {
        // Configure AutoFixture to handle recursive types
        fixture.Behaviors.OfType<ThrowingRecursionBehavior>()
            .ToList().ForEach(b => fixture.Behaviors.Remove(b));
        fixture.Behaviors.Add(new OmitOnRecursionBehavior());

        // Configure AutoFixture to handle DateOnly - prevents invalid date generation
        fixture.Customize<DateOnly>(composer => composer.FromFactory(() =>
        {
            var random = new Random();
            var year = random.Next(2020, 2030);
            var month = random.Next(1, 13);
            var day = random.Next(1, DateTime.DaysInMonth(year, month) + 1);
            return new DateOnly(year, month, day);
        }));

        // Force Tax to be 0 for all objects that have it
        fixture.Customize<Transaction>(c => c.With(t => t.Tax, 0m));
        fixture.Customize<PortfolioTransactionDto>(c => c.With(t => t.Tax, 0m));
        fixture.Customize<TransactionDto>(c => c.With(t => t.Tax, 0m));
        fixture.Customize<CreateTransactionRequest>(c => c.With(t => t.Tax, 0m).With(t => t.Broker, (string?)null));
        fixture.Customize<UpdateTransactionRequest>(c => c.With(t => t.Tax, (decimal?)null));

        sut = autoMocker.CreateInstance<TransactionService>();
    }

    [Fact]
    public async Task Create_WithValidRequest_ShouldCreateAndReturnTransaction()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Fees, 5m)
            .Create();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.SecurityId, security.Id)
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await sut.Create(Guid.NewGuid(), request);

        // Assert
        result.Should().NotBeNull();
        result.Should().Be(transaction);
        autoMocker.GetMock<ISecurityRepository>().Verify(x => x.GetByTickerAsync(request.Ticker), Times.Once);
        autoMocker.GetMock<ITransactionRepository>().Verify(x => x.Add(It.IsAny<Transaction>()), Times.Once);
    }

    [Fact]
    public async Task Create_WithImportFields_ShouldPersistImportSourceAndFingerprint()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Fees, 5m)
            .With(r => r.ImportSource, "TradeRepublic")
            .With(r => r.ImportFingerprint, "fp-123")
            .Create();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        Transaction? capturedTransaction = null;
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .Callback<Transaction>(t => capturedTransaction = t)
            .ReturnsAsync((Transaction t) => t);

        // Act
        await sut.Create(Guid.NewGuid(), request);

        // Assert
        capturedTransaction.Should().NotBeNull();
        capturedTransaction!.ImportSource.Should().Be("TradeRepublic");
        capturedTransaction.ImportFingerprint.Should().Be("fp-123");
    }

    [Fact]
    public async Task Create_WithNoBroker_ShouldDefaultToTradeRepublic()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Fees, 5m)
            .With(r => r.Broker, (string?)null)
            .Create();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        Transaction? capturedTransaction = null;
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .Callback<Transaction>(t => capturedTransaction = t)
            .ReturnsAsync((Transaction t) => t);

        // Act
        await sut.Create(Guid.NewGuid(), request);

        // Assert
        capturedTransaction!.Broker.Should().Be("Trade Republic");
    }

    [Fact]
    public async Task Create_WithBroker_ShouldPersistGivenBroker()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Fees, 5m)
            .With(r => r.Broker, "Revolut X")
            .Create();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        Transaction? capturedTransaction = null;
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .Callback<Transaction>(t => capturedTransaction = t)
            .ReturnsAsync((Transaction t) => t);

        // Act
        var userId = Guid.NewGuid();
        await sut.Create(userId, request);

        // Assert
        capturedTransaction!.Broker.Should().Be("Revolut X");
        autoMocker.GetMock<ICashBalanceService>().Verify(x =>
            x.ProcessTransactionAsync(userId, request.TransactionType, It.IsAny<decimal>(), "Revolut X"), Times.Once);
    }

    [Fact]
    public async Task Create_WithTimestamp_ShouldPreserveTimeOfDayOnDate()
    {
        // Arrange
        var timestamp = new DateTime(2026, 12, 7, 10, 23, 0, DateTimeKind.Utc);
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Fees, 5m)
            .With(r => r.Date, (DateOnly?)null)
            .With(r => r.Timestamp, timestamp)
            .Create();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        Transaction? capturedTransaction = null;
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .Callback<Transaction>(t => capturedTransaction = t)
            .ReturnsAsync((Transaction t) => t);

        // Act
        await sut.Create(Guid.NewGuid(), request);

        // Assert
        capturedTransaction!.Date.Should().Be(timestamp);
    }

    [Fact]
    public async Task Create_WithUnsupportedBroker_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Fees, 5m)
            .With(r => r.Broker, "Revolut-X")
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("*Unsupported broker*");
    }

    [Fact]
    public async Task CreateBulk_ShouldApplyCashImpactPerTransactionsOwnBroker()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, "AAPL")
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var requests = new List<CreateTransactionRequest>
        {
            fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
                .With(r => r.Ticker, "AAPL")
                .With(r => r.Tax, 0m)
                .With(r => r.SharesQuantity, 10m)
                .With(r => r.SharePrice, 100m)
                .With(r => r.Fees, 5m)
                .With(r => r.Broker, "Revolut X")
                .Create()
        };

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickersAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, Security> { ["AAPL"] = security });
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.AddBulk(It.IsAny<IList<Transaction?>>()))
            .ReturnsAsync((IList<Transaction?> t) => t);

        // Act
        await sut.CreateBulk(userId, requests);

        // Assert
        autoMocker.GetMock<ICashBalanceService>().Verify(x =>
            x.ProcessTransactionAsync(userId, TransactionType.Buy, It.IsAny<decimal>(), "Revolut X"), Times.Once);
    }

    [Fact]
    public async Task Create_WithNullTicker_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, (string)null!)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("Ticker cannot be null or empty*");
    }

    [Fact]
    public async Task Create_WithEmptyTicker_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, string.Empty)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("Ticker cannot be null or empty*");
    }

    [Fact]
    public async Task Create_WithWhitespaceTicker_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "   ")
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("Ticker cannot be null or empty*");
    }

    [Fact]
    public async Task Create_WithZeroSharesQuantity_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.SharesQuantity, 0m)
            .With(r => r.SharePrice, 100m)
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("SharesQuantity must be greater than zero*");
    }

    [Fact]
    public async Task Create_WithNegativeSharesQuantity_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.SharesQuantity, -10m)
            .With(r => r.SharePrice, 100m)
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("SharesQuantity must be greater than zero*");
    }

    [Fact]
    public async Task Create_WithZeroSharePrice_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 0m)
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("SharePrice must be greater than zero*");
    }

    [Fact]
    public async Task Create_WithNegativeSharePrice_ShouldThrowArgumentException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, -100m)
            .Create();

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("SharePrice must be greater than zero*");
    }

    [Fact]
    public async Task Create_WhenSecurityNotFound_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync((Security?)null);

        // Mock Yahoo search returning empty results to trigger the intended exception
        autoMocker.GetMock<IYahooMarketDataService>()
            .Setup(x => x.SearchAsync(request.Ticker))
            .ReturnsAsync(new List<Babylon.Alfred.Api.Infrastructure.YahooFinance.Models.YahooSearchResult>());

        // Act
        Func<Task> act = async () => await sut.Create(Guid.NewGuid(), request);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Security provided not found in our internal database.");
        autoMocker.GetMock<ISecurityRepository>().Verify(x => x.GetByTickerAsync(request.Ticker), Times.Once);
        autoMocker.GetMock<ITransactionRepository>().Verify(x => x.Add(It.IsAny<Transaction>()), Times.Never);
    }


    [Fact]
    public async Task Create_WithNullDate_ShouldUseCurrentUtcTime()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Date, (DateOnly?)null)
            .Create();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var beforeCreate = DateTime.UtcNow;

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        await sut.Create(Guid.NewGuid(), request);
        var afterCreate = DateTime.UtcNow;

        // Assert
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Add(It.Is<Transaction>(t =>
                t.Date >= beforeCreate &&
                t.Date <= afterCreate)),
            Times.Once);
    }

    [Fact]
    public async Task CreateBulk_WithValidRequests_ShouldCreateMultipleTransactions()
    {
        // Arrange
        var requests = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.TransactionType, TransactionType.Buy)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .CreateMany(5)
            .ToList();

        // Mock securities for bulk create
        var securities = requests.Select(r => fixture.Build<Security>()
            .With(c => c.Ticker, r.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create()).ToList();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickersAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync((IEnumerable<string> tickers) =>
            {
                return securities.Where(c => tickers.Contains(c.Ticker))
                    .ToDictionary(c => c.Ticker, c => c);
            });

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.AddBulk(It.IsAny<IList<Transaction?>>()))
            .ReturnsAsync((IList<Transaction?> transactions) => transactions);

        // Act
        var result = await sut.CreateBulk(Guid.NewGuid(), requests);

        // Assert
        result.Should().HaveCount(5);
        result.Should().AllBeOfType<Transaction>();
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.AddBulk(It.Is<IList<Transaction?>>(list => list.Count == 5)),
            Times.Once);
    }

    [Fact]
    public async Task CreateBulk_WithEmptyList_ShouldReturnEmptyListAndNotCallRepository()
    {
        // Arrange
        var requests = new List<CreateTransactionRequest>();

        // Act
        var result = await sut.CreateBulk(Guid.NewGuid(), requests);

        // Assert
        result.Should().BeEmpty();
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.AddBulk(It.IsAny<IList<Transaction?>>()),
            Times.Never);
        autoMocker.GetMock<ILogger<TransactionService>>().Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("No transactions to create")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateBulk_ShouldMapAllPropertiesCorrectly()
    {
        // Arrange
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Buy)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 150m)
            .With(r => r.Fees, 5m)
            .With(r => r.Date, new DateOnly(2025, 1, 15))
            .With(r => r.UserId, Guid.NewGuid())
            .Create();
        var requests = new List<CreateTransactionRequest> { request };

        // Mock security for bulk create
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickersAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync((IEnumerable<string> tickers) =>
            {
                return new Dictionary<string, Security> { { request.Ticker, security } };
            });

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.AddBulk(It.IsAny<IList<Transaction?>>()))
            .ReturnsAsync((IList<Transaction?> transactions) => transactions);

        // Act
        var result = await sut.CreateBulk(request.UserId!.Value, requests);

        // Assert
        var transaction = result.First();
        transaction.SecurityId.Should().Be(security.Id);
        transaction.TransactionType.Should().Be(TransactionType.Buy);
        transaction.SharesQuantity.Should().Be(10m);
        transaction.SharePrice.Should().Be(150m);
        transaction.Fees.Should().Be(5m);
        transaction.Date.Should().Be(new DateTime(2025, 1, 15, 0, 0, 0, DateTimeKind.Utc));
        transaction.UserId.Should().Be(request.UserId);
    }


    [Fact]
    public async Task GetAllByUser_WithUserId_ShouldReturnTransactionsOrderedByDateDescending()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var security1 = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.SecurityName, "Apple Inc.")
            .Create();
        var security2 = fixture.Build<Security>()
            .With(s => s.Ticker, "GOOGL")
            .With(s => s.SecurityName, "Alphabet Inc.")
            .Create();

        var oldDate = new DateTime(2024, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var newDate = new DateTime(2025, 1, 15, 10, 0, 0, DateTimeKind.Utc);
        var middleDate = new DateTime(2024, 6, 1, 10, 0, 0, DateTimeKind.Utc);

        // Repository returns transactions ordered by Date descending.
        var transactions = new List<Transaction>
        {
            fixture.Build<Transaction>()
                .With(t => t.Id, Guid.NewGuid())
                .With(t => t.SecurityId, security2.Id)
                .With(t => t.Security, security2)
                .With(t => t.TransactionType, TransactionType.Sell)
                .With(t => t.Date, newDate)
                .With(t => t.UpdatedAt, newDate)
                .With(t => t.SharesQuantity, 5m)
                .With(t => t.SharePrice, 2800m)
                .With(t => t.Fees, 10m)
                .With(t => t.UserId, userId)
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.Id, Guid.NewGuid())
                .With(t => t.SecurityId, security1.Id)
                .With(t => t.Security, security1)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.Date, middleDate)
                .With(t => t.UpdatedAt, middleDate)
                .With(t => t.SharesQuantity, 20m)
                .With(t => t.SharePrice, 160m)
                .With(t => t.Fees, 8m)
                .With(t => t.UserId, userId)
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.Id, Guid.NewGuid())
                .With(t => t.SecurityId, security1.Id)
                .With(t => t.Security, security1)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.Date, oldDate)
                .With(t => t.UpdatedAt, oldDate)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 150m)
                .With(t => t.Fees, 5m)
                .With(t => t.UserId, userId)
                .Create()
        };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(transactions);

        // Act
        var result = (await sut.GetAllByUser(userId)).ToList();

        // Assert
        result.Should().HaveCount(3);
        result.Should().BeInDescendingOrder(t => t.Date);
        result[0].Date.Should().Be(newDate);
        result[1].Date.Should().Be(middleDate);
        result[2].Date.Should().Be(oldDate);
        result[0].Ticker.Should().Be("GOOGL");
        result[0].SecurityName.Should().Be("Alphabet Inc.");
        result[1].Ticker.Should().Be("AAPL");
        result[2].Ticker.Should().Be("AAPL");
    }


    [Fact]
    public async Task GetAllByUser_ShouldMapAllPropertiesCorrectly()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "MSFT")
            .With(s => s.SecurityName, "Microsoft Corporation")
            .Create();
        var date = new DateTime(2025, 1, 15, 14, 30, 0, DateTimeKind.Utc);
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, date)
            .With(t => t.SharesQuantity, 15m)
            .With(t => t.SharePrice, 350m)
            .With(t => t.Fees, 7.5m)
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { transaction });

        // Act
        var result = (await sut.GetAllByUser(userId)).ToList();

        // Assert
        result.Should().HaveCount(1);
        var dto = result[0];
        dto.Id.Should().Be(transactionId);
        dto.Ticker.Should().Be("MSFT");
        dto.SecurityName.Should().Be("Microsoft Corporation");
        dto.Date.Should().Be(date);
        dto.SharesQuantity.Should().Be(15m);
        dto.SharePrice.Should().Be(350m);
        dto.Fees.Should().Be(7.5m);
        dto.TransactionType.Should().Be(TransactionType.Buy);
        dto.TotalAmount.Should().Be(5257.5m); // (15 * 350) + 7.5
        dto.Broker.Should().Be(transaction.Broker);
    }

    [Fact]
    public async Task GetAllByUser_WithRevolutXImport_ShouldExposeExternalId()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.UserId, userId)
            .With(t => t.Broker, "Revolut X")
            .With(t => t.ImportSource, "RevolutX")
            .With(t => t.ImportFingerprint, "6b168904-68d2-aef9-9c25-9a7156649ce8")
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { transaction });

        // Act
        var result = (await sut.GetAllByUser(userId)).ToList();

        // Assert
        result[0].Broker.Should().Be("Revolut X");
        result[0].ExternalId.Should().Be("6b168904-68d2-aef9-9c25-9a7156649ce8");
    }

    [Fact]
    public async Task GetAllByUser_WithTradeRepublicImport_ShouldNotExposeExternalId()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.UserId, userId)
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.ImportSource, "TradeRepublic")
            .With(t => t.ImportFingerprint, "some-tr-fingerprint")
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { transaction });

        // Act
        var result = (await sut.GetAllByUser(userId)).ToList();

        // Assert
        result[0].ExternalId.Should().BeNull();
    }

    [Fact]
    public async Task GetAllByUser_WithNoTransactions_ShouldReturnEmptyList()
    {
        // Arrange
        var userId = Guid.NewGuid();
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(fixture.CreateMany<Transaction>(0).ToList());

        // Act
        var result = await sut.GetAllByUser(userId);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAllByUser_WithNullSecurity_ShouldHandleGracefully()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Id, Guid.NewGuid())
            .With(t => t.SecurityId, Guid.NewGuid())
            .With(t => t.Security, (Security)null!)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, DateTime.UtcNow)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 5m)
            .With(t => t.UserId, userId)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { transaction });

        // Act
        var result = (await sut.GetAllByUser(userId)).ToList();

        // Assert
        result.Should().HaveCount(1);
        result[0].Ticker.Should().BeEmpty();
        result[0].SecurityName.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_WithValidRequest_ShouldUpdateAndReturnTransactionDto()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.SecurityName, "Apple Inc.")
            .Create();
        var existingTransaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, new DateTime(2024, 1, 1, 10, 0, 0, DateTimeKind.Utc))
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 5m)
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .With(t => t.UserId, userId)
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.Ticker, (string?)null)
            .With(r => r.TransactionType, (TransactionType?)null)
            .With(r => r.SharesQuantity, 20m)
            .With(r => r.SharePrice, 160m)
            .With(r => r.Fees, 10m)
            .With(r => r.Date, new DateOnly(2025, 1, 1))
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingTransaction);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Update(userId, transactionId, updateRequest);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(transactionId);
        result.SharesQuantity.Should().Be(20m);
        result.SharePrice.Should().Be(160m);
        result.Fees.Should().Be(10m);
        result.Ticker.Should().Be("AAPL");
        autoMocker.GetMock<ITransactionRepository>().Verify(x => x.GetById(transactionId, userId), Times.Once);
        autoMocker.GetMock<ITransactionRepository>().Verify(x => x.Update(It.IsAny<Transaction>()), Times.Once);
    }

    [Fact]
    public async Task Update_ShouldRevertAndApplyCashImpactOnTheTransactionsOwnBroker()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .Create();
        var existingTransaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, new DateTime(2024, 1, 1, 10, 0, 0, DateTimeKind.Utc))
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 5m)
            .With(t => t.Broker, "Revolut X")
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .With(t => t.UserId, userId)
            .Create();
        var originalTotalAmount = existingTransaction.TotalAmount;

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.Ticker, (string?)null)
            .With(r => r.TransactionType, (TransactionType?)null)
            .With(r => r.SharesQuantity, 20m)
            .With(r => r.SharePrice, 160m)
            .With(r => r.Fees, 10m)
            .With(r => r.Date, (DateOnly?)null)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingTransaction);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        await sut.Update(userId, transactionId, updateRequest);

        // Assert: both the revert of the old cash impact and the apply of the new one
        // must use the transaction's own broker ("Revolut X"), not the Trade Republic default.
        autoMocker.GetMock<ICashBalanceService>().Verify(x =>
            x.RevertTransactionAsync(userId, TransactionType.Buy, originalTotalAmount, "Revolut X"), Times.Once);
        autoMocker.GetMock<ICashBalanceService>().Verify(x =>
            x.ProcessTransactionAsync(userId, TransactionType.Buy, It.IsAny<decimal>(), "Revolut X"), Times.Once);
    }

    [Fact]
    public async Task Update_WithTickerChange_ShouldUpdateSecurityId()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var oldSecurity = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.Id, Guid.NewGuid())
            .Create();
        var newSecurity = fixture.Build<Security>()
            .With(s => s.Ticker, "GOOGL")
            .With(s => s.Id, Guid.NewGuid())
            .Create();
        var existingTransaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, oldSecurity.Id)
            .With(t => t.Security, oldSecurity)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .With(t => t.UserId, userId)
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.Ticker, "GOOGL")
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingTransaction);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync("GOOGL"))
            .ReturnsAsync(newSecurity);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Update(userId, transactionId, updateRequest);

        // Assert
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Update(It.Is<Transaction>(t => t.SecurityId == newSecurity.Id)),
            Times.Once);
    }

    [Fact]
    public async Task Update_WithTransactionNotFound_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var updateRequest = fixture.Create<UpdateTransactionRequest>();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync((Transaction?)null);

        // Act
        var act = async () => await sut.Update(userId, transactionId, updateRequest);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage($"Transaction {transactionId} not found for user {userId}");
        autoMocker.GetMock<ITransactionRepository>().Verify(x => x.Update(It.IsAny<Transaction>()), Times.Never);
    }

    [Fact]
    public async Task Update_WithInvalidTicker_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .Create();
        var existingTransaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.Ticker, "INVALID")
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingTransaction);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync("INVALID"))
            .ReturnsAsync((Security?)null);

        // Act
        var act = async () => await sut.Update(userId, transactionId, updateRequest);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Security provided not found in our internal database.");
    }

    [Fact]
    public async Task Update_WithZeroSharesQuantity_ShouldThrowArgumentException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .Create();
        var existingTransaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.Ticker, (string?)null)
            .With(r => r.SharesQuantity, 0m)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingTransaction);

        // Act
        var act = async () => await sut.Update(userId, transactionId, updateRequest);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("SharesQuantity must be greater than zero*");
    }

    [Fact]
    public async Task Update_WithZeroSharePrice_ShouldThrowArgumentException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .Create();
        var existingTransaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.Ticker, (string?)null)
            .With(r => r.SharePrice, 0m)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingTransaction);

        // Act
        var act = async () => await sut.Update(userId, transactionId, updateRequest);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("SharePrice must be greater than zero*");
    }

    [Fact]
    public async Task Update_WithPartialUpdate_ShouldOnlyUpdateProvidedFields()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .Create();
        var existingTransaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, new DateTime(2024, 1, 1, 10, 0, 0, DateTimeKind.Utc))
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 5m)
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .With(t => t.UserId, userId)
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.SharesQuantity, 20m)
            .With(r => r.SharePrice, (decimal?)null)
            .With(r => r.Fees, (decimal?)null)
            .With(r => r.Date, (DateOnly?)null)
            .With(r => r.TransactionType, (TransactionType?)null)
            .With(r => r.Ticker, (string?)null)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingTransaction);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Update(userId, transactionId, updateRequest);

        // Assert
        result.SharesQuantity.Should().Be(20m);
        result.SharePrice.Should().Be(150m); // Should remain unchanged
        result.Fees.Should().Be(5m); // Should remain unchanged
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Update(It.Is<Transaction>(t =>
                t.SharesQuantity == 20m &&
                t.SharePrice == 150m &&
                t.Fees == 5m)),
            Times.Once);
    }

    [Fact]
    public async Task Delete_WithValidTransactionId_ShouldDeleteTransaction()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Buy)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(transaction);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { transaction });

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Delete(transactionId, userId))
            .ReturnsAsync(transaction);

        // Act
        await sut.Delete(userId, transactionId);

        // Assert
        autoMocker.GetMock<ITransactionRepository>().Verify(x => x.Delete(transactionId, userId), Times.Once);
        autoMocker.GetMock<ICashBalanceService>().Verify(x => x.RevertTransactionAsync(userId, transaction.TransactionType, transaction.TotalAmount, transaction.Broker), Times.Once);
    }

    [Fact]
    public async Task Delete_WithInvalidTransactionId_ShouldPropagateException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync((Transaction?)null);

        // Act
        var act = async () => await sut.Delete(userId, transactionId);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage($"Transaction {transactionId} not found for user {userId}");
    }
    [Fact]
    public async Task Create_WhenSellTransaction_ShouldCalculateRealizedPnL()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 5m)
            .With(r => r.SharePrice, 180m)
            .With(r => r.Fees, 5m)
            .With(r => r.Date, new DateOnly(2025, 2, 1))
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        // Setup existing transactions to establish average price
        // Buy 10 @ 100 = 1000 cost basis
        // Buy 10 @ 200 = 2000 cost basis
        // Total = 20 shares, 3000 cost basis -> Average Price = 150
        var existingTransactions = new List<Transaction>
        {
            fixture.Build<Transaction>()
                .With(t => t.Tax, 0m)
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 100m)
                .With(t => t.Fees, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 1)) // Ensure order
                .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.Tax, 0m)
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 200m) // Avg price now 150
                .With(t => t.Fees, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 2))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 2)) // Ensure order
                .With(t => t.CreatedAt, new DateTime(2025, 1, 2))
                .Create()
        };

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(existingTransactions);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Create(userId, request);

        // Assert
        // FIFO: 5 shares from first buy (10 @ 100). Cost = 500.
        // Net Proceeds = (180 * 5 - 5) = 895.
        // PnL = 895 - 500 = 395.
        // PnL % = (395 / 500) * 100 = 79%
        result.RealizedPnL.Should().Be(395m);
        result.RealizedPnLPct.Should().Be(79m);

        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Update(It.Is<Transaction>(t =>
                t.RealizedPnL == 395m &&
                t.RealizedPnLPct == 79m)),
            Times.Once);
    }

    [Fact]
    public async Task Create_WhenSellTransactionSpansMultipleLots_ShouldCalculatePerTransactionRealizedPnLAndPercentageViaFifo()
    {
        // Arrange — this is the "Performance" (Profit % / Gain €) shown on a single sell
        // transaction's detail screen. Unlike Create_WhenSellTransaction_ShouldCalculateRealizedPnL
        // above (which only partially consumes the first lot), this sell spans across two lots,
        // with a fee, exercising the actual FIFO boundary-crossing math end to end through
        // TransactionService.Create — not just the calculator in isolation.
        //
        // Buy 1: 10 @ 100, fee 0 -> cost 1000 (100/share)
        // Buy 2: 10 @ 200, fee 0 -> cost 2000 (200/share)
        // Sell 15 @ 180, fee 5:
        //   consume all 10 from Lot 1 (cost 1000) + 5 from Lot 2 (5*200=1000) -> costConsumed = 2000
        //   netProceeds = 15*180 - 5 = 2695
        //   RealizedPnL (Gain) = 2695 - 2000 = 695
        //   RealizedPnLPct (Profit %) = 695 / 2000 * 100 = 34.75%
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Tax, 0m)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 15m)
            .With(r => r.SharePrice, 180m)
            .With(r => r.Fees, 5m)
            .With(r => r.Date, new DateOnly(2025, 2, 1))
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        var existingTransactions = new List<Transaction>
        {
            fixture.Build<Transaction>()
                .With(t => t.Tax, 0m)
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 100m)
                .With(t => t.Fees, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.Tax, 0m)
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 200m)
                .With(t => t.Fees, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 2))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 2))
                .With(t => t.CreatedAt, new DateTime(2025, 1, 2))
                .Create()
        };

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(existingTransactions);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Create(userId, request);

        // Assert
        result.RealizedPnL.Should().Be(695m);
        result.RealizedPnLPct.Should().Be(34.75m);

        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Update(It.Is<Transaction>(t =>
                t.RealizedPnL == 695m &&
                t.RealizedPnLPct == 34.75m)),
            Times.Once);
    }

    [Fact]
    public async Task Create_WhenSellTransactionWithNoHistory_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 5m)
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction>()); // Empty history

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var act = async () => await sut.Create(userId, request);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(ErrorMessages.InsufficientSharesToSell);
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Add(It.IsAny<Transaction>()),
            Times.Never);
    }

    [Fact]
    public async Task Create_WhenSellQuantityExceedsHoldings_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 150m)
            .With(r => r.Fees, 0m)
            .With(r => r.Date, new DateOnly(2025, 2, 1))
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        var existingTransactions = new List<Transaction>
        {
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 5m)
                .With(t => t.SharePrice, 100m)
                .With(t => t.Fees, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
                .Create()
        };

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(existingTransactions);

        // Act
        var act = async () => await sut.Create(userId, request);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(ErrorMessages.InsufficientSharesToSell);
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Add(It.IsAny<Transaction>()),
            Times.Never);
    }

    [Fact]
    public async Task Create_WhenBuyTransaction_ShouldNotCalculatePnL()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Buy)
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction>());

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Create(userId, request);

        // Assert
        result.RealizedPnL.Should().BeNull();
        result.RealizedPnLPct.Should().BeNull();
    }

    [Fact]
    public async Task Create_WhenMixedBuySellSequence_ShouldCalculateCorrectPnL()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 5m)
            .With(r => r.SharePrice, 200m)
            .With(r => r.Fees, 0m)
            .With(r => r.Tax, 0m)
            .With(r => r.Date, new DateOnly(2025, 3, 1))
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        // Sequence:
        // 1. Buy 10 @ 100. Cost 1000. Shares 10.
        // 2. Sell 5 @ 120. (Remains: Lot 1 with 5 shares @ 100).
        // 3. Buy 5 @ 200. (Total: Lot 1 with 5 @ 100, Lot 2 with 5 @ 200).
        // New Transaction: Sell 5 @ 200.
        // FIFO: Consumes Lot 1 (5 @ 100). Cost 500.
        // Expected PnL: (200 * 5) - 500 = 500.
        // Expected PnL%: (500 / 500) * 100 = 100%.

        var existingTransactions = new List<Transaction>
        {
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 100m)
                .With(t => t.Fees, 0m)
                .With(t => t.Tax, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Sell) // Previous sell
                .With(t => t.SharesQuantity, 5m)
                .With(t => t.SharePrice, 120m)
                .With(t => t.Fees, 0m)
                .With(t => t.Tax, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 2))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 2))
                .With(t => t.CreatedAt, new DateTime(2025, 1, 2))
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 5m)
                .With(t => t.SharePrice, 200m)
                .With(t => t.Fees, 0m)
                .With(t => t.Tax, 0m)
                .With(t => t.Date, new DateTime(2025, 2, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 2, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 2, 1))
                .Create()
        };

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(existingTransactions);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Create(userId, request);

        // Assert
        result.RealizedPnL.Should().Be(500m);
        result.RealizedPnLPct.Should().Be(100m);
    }

    [Fact]
    public async Task Create_WhenSellTransactionIsBackdated_ShouldUsePriorCostBasis()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 2m)
            .With(r => r.SharePrice, 150m)
            .With(r => r.Fees, 0m)
            .With(r => r.Tax, 0m)
            .With(r => r.Date, new DateOnly(2025, 2, 1))
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        var existingTransactions = new List<Transaction>
        {
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 100m)
                .With(t => t.Fees, 0m)
                .With(t => t.Tax, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 300m)
                .With(t => t.Fees, 0m)
                .With(t => t.Tax, 0m)
                .With(t => t.Date, new DateTime(2025, 3, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 3, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 3, 1))
                .Create()
        };

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(existingTransactions);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Create(userId, request);

        // Assert
        result.RealizedPnL.Should().Be(100m);
        result.RealizedPnLPct.Should().Be(50m);
    }

    [Fact]
    public async Task Create_WhenSellAfterSplit_ShouldUseAdjustedCostBasis()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var request = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 60m)
            .With(r => r.Fees, 0m)
            .With(r => r.Tax, 0m)
            .With(r => r.Date, new DateOnly(2025, 3, 1))
            .Create();

        var security = fixture.Build<Security>()
            .With(c => c.Ticker, request.Ticker)
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        var existingTransactions = new List<Transaction>
        {
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Buy)
                .With(t => t.SharesQuantity, 10m)
                .With(t => t.SharePrice, 100m)
                .With(t => t.Fees, 0m)
                .With(t => t.Tax, 0m)
                .With(t => t.Date, new DateTime(2025, 1, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 1, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
                .Create(),
            fixture.Build<Transaction>()
                .With(t => t.SecurityId, security.Id)
                .With(t => t.TransactionType, TransactionType.Split)
                .With(t => t.SharesQuantity, 2m)
                .With(t => t.SharePrice, 0m)
                .With(t => t.Fees, 0m)
                .With(t => t.Tax, 0m)
                .With(t => t.Date, new DateTime(2025, 2, 1))
                .With(t => t.UpdatedAt, new DateTime(2025, 2, 1))
                .With(t => t.CreatedAt, new DateTime(2025, 2, 1))
                .Create()
        };

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickerAsync(request.Ticker))
            .ReturnsAsync(security);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(existingTransactions);

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Add(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.Create(userId, request);

        // Assert
        result.RealizedPnL.Should().Be(100m);
        result.RealizedPnLPct.Should().Be(20m);
    }

    [Fact]
    public async Task CreateBulk_WhenSellTransactionsProvided_ShouldCalculateRealizedPnL()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var buyRequest = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Buy)
            .With(r => r.SharesQuantity, 10m)
            .With(r => r.SharePrice, 100m)
            .With(r => r.Fees, 0m)
            .With(r => r.Tax, 0m)
            .With(r => r.Date, new DateOnly(2025, 1, 1))
            .Create();
        var sellRequest = fixture.Build<CreateTransactionRequest>()
            .With(r => r.Timestamp, (DateTime?)null)
            .With(r => r.Broker, (string?)null)
            .With(r => r.Ticker, "AAPL")
            .With(r => r.TransactionType, TransactionType.Sell)
            .With(r => r.SharesQuantity, 5m)
            .With(r => r.SharePrice, 150m)
            .With(r => r.Fees, 0m)
            .With(r => r.Tax, 0m)
            .With(r => r.Date, new DateOnly(2025, 2, 1))
            .Create();
        var security = fixture.Build<Security>()
            .With(c => c.Ticker, "AAPL")
            .With(c => c.Id, Guid.NewGuid())
            .Create();

        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickersAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, Security> { { "AAPL", security } });

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.AddBulk(It.IsAny<IList<Transaction?>>()))
            .ReturnsAsync((IList<Transaction?> transactions) => transactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);

        // Act
        var result = await sut.CreateBulk(userId, [buyRequest, sellRequest]);

        // Assert
        var sellTransaction = result.Single(t => t.TransactionType == TransactionType.Sell);
        sellTransaction.RealizedPnL.Should().Be(250m);
        sellTransaction.RealizedPnLPct.Should().Be(50m);
    }

    [Fact]
    public async Task Update_WhenSellTransactionPriceChanges_ShouldRecalculateRealizedPnL()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.Id, Guid.NewGuid())
            .Create();

        var existingSell = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Sell)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 0m)
            .With(t => t.Tax, 0m)
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .With(t => t.Date, new DateTime(2025, 2, 1))
            .With(t => t.UpdatedAt, new DateTime(2025, 2, 1))
            .With(t => t.CreatedAt, new DateTime(2025, 2, 1))
            .Create();

        var existingBuy = fixture.Build<Transaction>()
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 0m)
            .With(t => t.Tax, 0m)
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .With(t => t.Date, new DateTime(2025, 1, 1))
            .With(t => t.UpdatedAt, new DateTime(2025, 1, 1))
            .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.SharePrice, 200m)
            .With(r => r.SharesQuantity, (decimal?)null)
            .With(r => r.Fees, (decimal?)null)
            .With(r => r.Tax, (decimal?)null)
            .With(r => r.Date, (DateOnly?)null)
            .With(r => r.TransactionType, (TransactionType?)null)
            .With(r => r.Ticker, (string?)null)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingSell);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { existingBuy, existingSell });

        // Act
        await sut.Update(userId, transactionId, updateRequest);

        // Assert
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Update(It.Is<Transaction>(t =>
                t.Id == transactionId &&
                t.RealizedPnL == 500m &&
                t.RealizedPnLPct == 100m)),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task Update_WhenSellQuantityExceedsHoldings_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.Id, Guid.NewGuid())
            .Create();

        var existingBuy = fixture.Build<Transaction>()
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 0m)
            .With(t => t.Date, new DateTime(2025, 1, 1))
            .With(t => t.UpdatedAt, new DateTime(2025, 1, 1))
            .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
            .Create();

        var existingSell = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Sell)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 0m)
            .With(t => t.Date, new DateTime(2025, 2, 1))
            .With(t => t.UpdatedAt, new DateTime(2025, 2, 1))
            .With(t => t.CreatedAt, new DateTime(2025, 2, 1))
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.SharesQuantity, 6m)
            .With(r => r.Ticker, (string?)null)
            .With(r => r.TransactionType, (TransactionType?)null)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingSell);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { existingBuy, existingSell });

        // Act
        var act = async () => await sut.Update(userId, transactionId, updateRequest);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(ErrorMessages.InsufficientSharesToSell);
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Update(It.IsAny<Transaction>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_WhenSellDateMovedBeforeHoldings_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.Id, Guid.NewGuid())
            .Create();

        var existingBuy = fixture.Build<Transaction>()
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 0m)
            .With(t => t.Date, new DateTime(2025, 1, 10))
            .With(t => t.UpdatedAt, new DateTime(2025, 1, 10))
            .With(t => t.CreatedAt, new DateTime(2025, 1, 10))
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .Create();

        var existingSell = fixture.Build<Transaction>()
            .With(t => t.Id, transactionId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Sell)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 0m)
            .With(t => t.RealizedPnL, (decimal?)null)
            .With(t => t.RealizedPnLPct, (decimal?)null)
            .With(t => t.Date, new DateTime(2025, 2, 1))
            .With(t => t.UpdatedAt, new DateTime(2025, 2, 1))
            .With(t => t.CreatedAt, new DateTime(2025, 2, 1))
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.Date, new DateOnly(2024, 12, 12))
            .With(r => r.Ticker, (string?)null)
            .With(r => r.TransactionType, (TransactionType?)null)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(transactionId, userId))
            .ReturnsAsync(existingSell);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { existingBuy, existingSell });

        // Act
        var act = async () => await sut.Update(userId, transactionId, updateRequest);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(ErrorMessages.InsufficientSharesToSell);
        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Update(It.IsAny<Transaction>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_WhenHistoricalBuyQuantityReduced_ShouldThrowIfFutureSellOversells()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var buyId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.Id, Guid.NewGuid())
            .Create();

        var existingBuy = fixture.Build<Transaction>()
            .With(t => t.Id, buyId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.Date, new DateTime(2025, 1, 1))
            .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
            .Create();

        var existingSell = fixture.Build<Transaction>()
            .With(t => t.Id, Guid.NewGuid())
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Sell)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.Date, new DateTime(2025, 1, 2))
            .With(t => t.CreatedAt, new DateTime(2025, 1, 2))
            .Create();

        var updateRequest = fixture.Build<UpdateTransactionRequest>()
            .With(r => r.SharesQuantity, 5m) // Reduce from 10 to 5
            .With(r => r.Ticker, (string?)null)
            .With(r => r.TransactionType, (TransactionType?)null)
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(buyId, userId))
            .ReturnsAsync(existingBuy);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.Update(It.IsAny<Transaction>()))
            .ReturnsAsync((Transaction t) => t);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { existingBuy, existingSell });

        // Act
        var act = async () => await sut.Update(userId, buyId, updateRequest);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(ErrorMessages.InsufficientSharesToSell);
    }

    [Fact]
    public async Task Delete_WhenHistoricalBuyDeleted_ShouldThrowIfFutureSellOversells()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var buyId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.Ticker, "AAPL")
            .With(s => s.Id, Guid.NewGuid())
            .Create();

        var existingBuy = fixture.Build<Transaction>()
            .With(t => t.Id, buyId)
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.Date, new DateTime(2025, 1, 1))
            .With(t => t.CreatedAt, new DateTime(2025, 1, 1))
            .Create();

        var existingSell = fixture.Build<Transaction>()
            .With(t => t.Id, Guid.NewGuid())
            .With(t => t.SecurityId, security.Id)
            .With(t => t.Security, security)
            .With(t => t.UserId, userId)
            .With(t => t.TransactionType, TransactionType.Sell)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.Date, new DateTime(2025, 1, 2))
            .With(t => t.CreatedAt, new DateTime(2025, 1, 2))
            .Create();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetById(buyId, userId))
            .ReturnsAsync(existingBuy);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(new List<Transaction> { existingBuy, existingSell });

        // Act
        var act = async () => await sut.Delete(userId, buyId);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(ErrorMessages.InsufficientSharesToSell);

        autoMocker.GetMock<ITransactionRepository>().Verify(
            x => x.Delete(buyId, userId),
            Times.Never);
    }
}

