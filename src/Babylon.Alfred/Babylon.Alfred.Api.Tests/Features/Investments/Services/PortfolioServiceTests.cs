using AutoFixture;
using Babylon.Alfred.Api.Features.Investments.Models.Requests;
using Babylon.Alfred.Api.Features.Investments.Services;
using Babylon.Alfred.Api.Infrastructure.CryptoPrices;
using Babylon.Alfred.Api.Infrastructure.Fx;
using Babylon.Alfred.Api.Infrastructure.Wallets;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;
using FluentAssertions;
using Moq;
using Moq.AutoMock;

namespace Babylon.Alfred.Api.Tests.Features.Investments.Services;

public class PortfolioServiceTests
{
    private readonly Fixture fixture = new();
    private readonly AutoMocker autoMocker = new();
    private readonly Mock<IChainBalanceClient> btcClient = new();
    private readonly Mock<IChainBalanceClient> ethClient = new();
    private readonly PortfolioService sut;

    public PortfolioServiceTests()
    {
        btcClient.Setup(c => c.Chain).Returns(Chain.Bitcoin);
        ethClient.Setup(c => c.Chain).Returns(Chain.Ethereum);
        autoMocker.Use<IEnumerable<IChainBalanceClient>>(new[] { btcClient.Object, ethClient.Object });
        autoMocker.GetMock<IExternalWalletRepository>()
            .Setup(x => x.GetActiveByUserIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(new List<ExternalWallet>());
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByTickersAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, Security>());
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
        fixture.Customize<CreateTransactionRequest>(c => c.With(t => t.Tax, 0m));

        sut = autoMocker.CreateInstance<PortfolioService>();

        // Setup default mocks for services that are always needed
        autoMocker.GetMock<IMarketPriceService>()
            .Setup(x => x.GetCurrentPricesAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, decimal>());
        autoMocker.GetMock<ICashBalanceService>()
            .Setup(x => x.GetBalanceAsync(It.IsAny<Guid>(), It.IsAny<string>()))
            .ReturnsAsync(0m);
        autoMocker.GetMock<IAllocationStrategyRepository>()
            .Setup(x => x.GetByUserIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(new List<AllocationStrategy>());
    }

    [Fact]
    public async Task GetPortfolio_WithNoTransactions_ShouldReturnEmptyPortfolio()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var emptyTransactions = new List<Transaction>();

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(emptyTransactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(emptyTransactions);

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Should().NotBeNull();
        result.Positions.Should().BeEmpty();
        result.TotalInvested.Should().Be(0);
        autoMocker.GetMock<ITransactionRepository>().Verify(x => x.GetOpenPositionsByUser(userId), Times.Once);
    }


    [Fact]
    public async Task GetPortfolio_WithSingleTransaction_ShouldReturnPortfolioWithOnePosition()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var company = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null)
            .With(c => c.Ticker, "AAPL")
            .With(c => c.SecurityName, "Apple Inc.")
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, company.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 5m)
            .With(t => t.Tax, 0m)  // Tax is not included in Buy cost basis
            .With(t => t.UserId, userId)
            .Create();
        var transactions = new List<Transaction> { transaction };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> securityIds) =>
            {
                var securityIdList = securityIds.ToList();
                var result = new List<Security>();
                if (securityIdList.Contains(company.Id))
                {
                    result.Add(company);
                }
                return result;
            });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Should().NotBeNull();
        result.Positions.Should().HaveCount(1);
        result.Positions.First().Ticker.Should().Be("AAPL");
        result.Positions.First().SecurityName.Should().Be("Apple Inc.");
        result.Positions.First().TotalInvested.Should().Be(transaction.TotalAmount);
        result.TotalInvested.Should().Be(transaction.TotalAmount);
    }

    [Fact]
    public async Task GetPortfolio_WithNonEurQuoteCurrency_ConvertsMarketValueToEur()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var hype = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null)
            .With(s => s.Ticker, "HYPE32196-USD")
            .With(s => s.QuoteCurrency, "USD")
            .With(s => s.Id, Guid.NewGuid())
            .Create();
        var buy = fixture.Build<Transaction>()
            .With(t => t.Broker, "Revolut X")
            .With(t => t.SecurityId, hype.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 48m)
            .With(t => t.Fees, 0m)
            .With(t => t.UserId, userId)
            .Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction> { buy });
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction> { buy });
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>())).ReturnsAsync(new List<Security> { hype });
        autoMocker.GetMock<IMarketPriceService>()
            .Setup(x => x.GetCurrentPricesAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, decimal> { ["HYPE32196-USD"] = 50m }); // USD price from Yahoo
        autoMocker.GetMock<IFxRateClient>()
            .Setup(x => x.GetRateAsync("USD", "EUR"))
            .ReturnsAsync(0.9m);

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        var position = result.Positions.Should().ContainSingle().Subject;
        position.CurrentMarketValue.Should().Be(10m * 50m * 0.9m);
    }

    [Fact]
    public async Task GetPortfolio_WithTransactionsFromTwoBrokers_ShouldBreakDownByBroker()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var company = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null)
            .With(c => c.Ticker, "BTC-EUR")
            .With(c => c.SecurityName, "Bitcoin")
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var trBuy = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, company.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 1m)
            .With(t => t.SharePrice, 40000m)
            .With(t => t.Fees, 0m)
            .With(t => t.UserId, userId)
            .Create();
        var revolutXBuy = fixture.Build<Transaction>()
            .With(t => t.Broker, "Revolut X")
            .With(t => t.SecurityId, company.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 0.5m)
            .With(t => t.SharePrice, 42000m)
            .With(t => t.Fees, 0m)
            .With(t => t.UserId, userId)
            .Create();
        var transactions = new List<Transaction> { trBuy, revolutXBuy };

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(transactions);
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(transactions);
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>())).ReturnsAsync(new List<Security> { company });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        var position = result.Positions.Should().ContainSingle().Subject;
        position.TotalShares.Should().Be(1.5m);
        position.Brokers.Should().BeEquivalentTo(new[]
        {
            new { Broker = "Trade Republic", Shares = 1m, Invested = 40000m },
            new { Broker = "Revolut X", Shares = 0.5m, Invested = 21000m }
        }, opts => opts.ExcludingMissingMembers());
    }

    [Fact]
    public async Task GetPortfolio_WithMultipleTransactionsSameTicker_ShouldGroupByTicker()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var company = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null)
            .With(c => c.Ticker, "AAPL")
            .With(c => c.SecurityName, "Apple Inc.")
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var transaction1 = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, company.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 5m)
            .With(t => t.Tax, 0m)  // Tax is not included in Buy cost basis
            .With(t => t.Date, new DateTime(2025, 1, 1))
            .With(t => t.UserId, userId)
            .Create();
        var transaction2 = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, company.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 160m)
            .With(t => t.Fees, 3m)
            .With(t => t.Tax, 0m)  // Tax is not included in Buy cost basis
            .With(t => t.Date, new DateTime(2025, 2, 1))
            .With(t => t.UserId, userId)
            .Create();
        var transactions = new List<Transaction> { transaction1, transaction2 };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> securityIds) =>
            {
                var securityIdList = securityIds.ToList();
                var result = new List<Security>();
                if (securityIdList.Contains(company.Id))
                {
                    result.Add(company);
                }
                return result;
            });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Should().NotBeNull();
        result.Positions.Should().HaveCount(1);
        result.Positions.First().Ticker.Should().Be("AAPL");
        result.Positions.First().TotalInvested.Should().Be(transaction1.TotalAmount + transaction2.TotalAmount);
        result.TotalInvested.Should().Be(transaction1.TotalAmount + transaction2.TotalAmount);
    }

    [Fact]
    public async Task GetPortfolio_WithMultipleTransactionsDifferentTickers_ShouldCreateSeparatePositions()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var securityApple = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null)
            .With(c => c.Ticker, "AAPL")
            .With(c => c.SecurityName, "Apple Inc.")
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var securityGoogle = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null)
            .With(c => c.Ticker, "GOOGL")
            .With(c => c.SecurityName, "Alphabet Inc.")
            .With(c => c.Id, Guid.NewGuid())
            .Create();
        var transactionApple = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, securityApple.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 5m)
            .With(t => t.Tax, 0m)  // Tax is not included in Buy cost basis
            .With(t => t.UserId, userId)
            .Create();
        var transactionGoogle = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, securityGoogle.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 2800m)
            .With(t => t.Fees, 10m)
            .With(t => t.Tax, 0m)  // Tax is not included in Buy cost basis
            .With(t => t.UserId, userId)
            .Create();
        var transactions = new List<Transaction> { transactionApple, transactionGoogle };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> securityIds) =>
            {
                var securityIdList = securityIds.ToList();
                var result = new List<Security>();
                if (securityIdList.Contains(securityApple.Id))
                {
                    result.Add(securityApple);
                }
                if (securityIdList.Contains(securityGoogle.Id))
                {
                    result.Add(securityGoogle);
                }
                return result;
            });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Should().NotBeNull();
        result.Positions.Should().HaveCount(2);
        result.Positions.Should().Contain(p => p.Ticker == "AAPL" && p.SecurityName == "Apple Inc.");
        result.Positions.Should().Contain(p => p.Ticker == "GOOGL" && p.SecurityName == "Alphabet Inc.");
        result.TotalInvested.Should().Be(transactionApple.TotalAmount + transactionGoogle.TotalAmount);
    }

    [Fact]
    public async Task GetPortfolio_WhenSecurityNotFound_ShouldUseFallbackTickerAsSecurityName()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var securityId = Guid.NewGuid();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, securityId)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 5m)
            .With(t => t.UserId, userId)
            .Create();
        var transactions = new List<Transaction> { transaction };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new List<Security>()); // Empty list = company not found

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Should().NotBeNull();
        result.Positions.Should().HaveCount(1);
        result.Positions.First().Ticker.Should().BeEmpty(); // No company found, so ticker is empty
        result.Positions.First().SecurityName.Should().BeEmpty(); // Fallback to empty string
    }

    [Fact]
    public async Task GetPortfolio_ShouldCalculateTotalInvestedCorrectly()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var securityApple = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(c => c.Ticker, "AAPL").With(c => c.Id, Guid.NewGuid()).Create();
        var securityGoogle = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(c => c.Ticker, "GOOGL").With(c => c.Id, Guid.NewGuid()).Create();
        var transaction1 = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, securityApple.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 150m)
            .With(t => t.Fees, 5m) // TotalAmount = 1505
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();
        var transaction2 = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, securityGoogle.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 5m)
            .With(t => t.SharePrice, 2800m)
            .With(t => t.Fees, 10m) // TotalAmount = 14010
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();
        var transactions = new List<Transaction> { transaction1, transaction2 };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(transactions);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> securityIds) =>
            {
                var securityIdList = securityIds.ToList();
                var result = new List<Security>();
                if (securityIdList.Contains(securityApple.Id))
                {
                    result.Add(securityApple);
                }
                if (securityIdList.Contains(securityGoogle.Id))
                {
                    result.Add(securityGoogle);
                }
                return result;
            });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Should().NotBeNull();
        result.TotalInvested.Should().Be(1505m + 14010m); // Total of all transactions
        result.Positions.Sum(p => p.TotalInvested).Should().Be(result.TotalInvested);
    }

    [Fact]
    public async Task GetPortfolio_AfterPartialSell_TotalInvestedShouldReflectCurrentPositionNotHistoricalBuys()
    {
        // Arrange — buy 10 @ 10 (no fees) = invested 100, then sell 2 @ 10.
        // TotalInvested must drop to 80 (current remaining cost basis), NOT stay at 100
        // (historical gross buys) and NOT be affected by the sell price/proceeds.
        var userId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(c => c.Ticker, "AAPL").With(c => c.Id, Guid.NewGuid()).Create();
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var buyTransaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, security.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, baseDate)
            .With(t => t.CreatedAt, baseDate)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 10m)
            .With(t => t.Fees, 0m)
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();
        var sellTransaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, security.Id)
            .With(t => t.TransactionType, TransactionType.Sell)
            .With(t => t.Date, baseDate.AddDays(1))
            .With(t => t.CreatedAt, baseDate.AddDays(1))
            .With(t => t.SharesQuantity, 2m)
            .With(t => t.SharePrice, 10m)
            .With(t => t.Fees, 0m)
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();

        // Position is still open (8 shares remain) so it appears in GetOpenPositionsByUser
        var openPositionTransactions = new List<Transaction> { buyTransaction };
        var allTransactions = new List<Transaction> { buyTransaction, sellTransaction };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(openPositionTransactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(allTransactions);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new List<Security> { security });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Positions.Should().HaveCount(1);
        result.Positions.First().TotalShares.Should().Be(8m);
        result.Positions.First().TotalInvested.Should().Be(80m);
        result.TotalInvested.Should().Be(80m);
    }

    [Fact]
    public async Task GetPortfolio_AfterSellAcrossMultipleLotsAtDifferentPrices_TotalInvestedShouldReflectFifoRemainingCost()
    {
        // Arrange — two buys at different prices (different lots), then a sell that spans
        // both lots. TotalInvested must reflect the FIFO-remaining cost basis of what's left,
        // not a simple average of historical buys and not the sell proceeds.
        //
        // Buy A: 10 @ 10, fee 0  -> cost 100 (10/share)
        // Buy B: 10 @ 20, fee 0  -> cost 200 (20/share)
        // Sell 15 @ 50: consumes all 10 from Lot A (cost 100) + 5 from Lot B (cost 100)
        //   costBasisConsumed = 200
        // Remaining: 5 shares from Lot B, cost 100
        var userId = Guid.NewGuid();
        var security = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(c => c.Ticker, "AAPL").With(c => c.Id, Guid.NewGuid()).Create();
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var buyA = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, security.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, baseDate)
            .With(t => t.CreatedAt, baseDate)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 10m)
            .With(t => t.Fees, 0m)
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();
        var buyB = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, security.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.Date, baseDate.AddDays(1))
            .With(t => t.CreatedAt, baseDate.AddDays(1))
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 20m)
            .With(t => t.Fees, 0m)
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();
        var sellTransaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, security.Id)
            .With(t => t.TransactionType, TransactionType.Sell)
            .With(t => t.Date, baseDate.AddDays(2))
            .With(t => t.CreatedAt, baseDate.AddDays(2))
            .With(t => t.SharesQuantity, 15m)
            .With(t => t.SharePrice, 50m)
            .With(t => t.Fees, 0m)
            .With(t => t.Tax, 0m)
            .With(t => t.UserId, userId)
            .Create();

        var openPositionTransactions = new List<Transaction> { buyA, buyB };
        var allTransactions = new List<Transaction> { buyA, buyB, sellTransaction };

        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetOpenPositionsByUser(userId))
            .ReturnsAsync(openPositionTransactions);
        autoMocker.GetMock<ITransactionRepository>()
            .Setup(x => x.GetAllByUser(userId))
            .ReturnsAsync(allTransactions);
        autoMocker.GetMock<ISecurityRepository>()
            .Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new List<Security> { security });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Positions.Should().HaveCount(1);
        result.Positions.First().TotalShares.Should().Be(5m);
        result.Positions.First().TotalInvested.Should().Be(100m);
        result.TotalInvested.Should().Be(100m);
    }

    [Fact]
    public async Task GetPortfolio_ShouldIncludeCashInTotalMarketValueButNotAsPosition()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var cashAmount = 5000m;

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ICashBalanceService>().Setup(x => x.GetBalanceAsync(userId, "Trade Republic")).ReturnsAsync(cashAmount);

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Should().NotBeNull();
        result.CashAmount.Should().Be(cashAmount);
        result.TotalMarketValue.Should().Be(null);
        result.TotalInvested.Should().Be(0);
        result.Positions.Should().BeEmpty();
    }

    [Fact]
    public async Task GetPortfolio_ShouldSumCashAcrossAllBrokersAndExposeBreakdown()
    {
        // Arrange
        var userId = Guid.NewGuid();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ICashBalanceService>().Setup(x => x.GetBalanceAsync(userId, "Trade Republic")).ReturnsAsync(5000m);
        autoMocker.GetMock<ICashBalanceService>().Setup(x => x.GetBalanceAsync(userId, "Revolut X")).ReturnsAsync(300m);

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.CashAmount.Should().Be(5300m);
        result.CashByBroker.Should().BeEquivalentTo(new[]
        {
            new { Broker = "Trade Republic", Amount = 5000m },
            new { Broker = "Revolut X", Amount = 300m }
        });
    }

    [Fact]
    public async Task GetPortfolio_CashNotShouldAffectAllocationPercentagesOfOtherPositions()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var cashAmount = 1000m;

        var security = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "AAPL").With(s => s.Id, Guid.NewGuid()).Create();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, security.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 0m)
            .With(t => t.UserId, userId)
            .Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>())).ReturnsAsync(new List<Security> { security });
        autoMocker.GetMock<ICashBalanceService>().Setup(x => x.GetBalanceAsync(userId, "Trade Republic")).ReturnsAsync(cashAmount);

        // Market Price for AAPL is 100
        autoMocker.GetMock<IMarketPriceService>().Setup(x => x.GetCurrentPricesAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, decimal> { { "AAPL", 100m } });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        // Total Assets (AAPL) = 1000
        // Cash = 1000
        // Total Market Value = 1000
        // AAPL Allocation should be 1000/2000 = 50%

        result.Should().NotBeNull();
        result.TotalMarketValue.Should().Be(1000m);
        result.Positions.Should().HaveCount(1);
        result.Positions.First().Ticker.Should().Be("AAPL");
        result.Positions.First().CurrentAllocationPercentage.Should().Be(50m);
    }

    [Fact]
    public async Task GetPortfolio_WithTargetButNoHoldings_ShouldAppearWithBuyAmount()
    {
        // Arrange — user has no VOO shares and no transactions, but set a 20% VOO target.
        // VOO must still appear as a position with a positive RebalancingAmount (buy).
        var userId = Guid.NewGuid();
        var cashAmount = 1000m;
        var voo = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "VOO").With(s => s.Id, Guid.NewGuid()).Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> securityIds) =>
                securityIds.Contains(voo.Id) ? new List<Security> { voo } : new List<Security>());
        autoMocker.GetMock<ICashBalanceService>().Setup(x => x.GetBalanceAsync(userId, "Trade Republic")).ReturnsAsync(cashAmount);
        autoMocker.GetMock<IAllocationStrategyRepository>().Setup(x => x.GetByUserIdAsync(userId))
            .ReturnsAsync(new List<AllocationStrategy> { new() { SecurityId = voo.Id, TargetPercentage = 20m } });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert — target market value = 20% of 1000 cash = 200; current = 0 -> buy 200
        result.Positions.Should().ContainSingle(p => p.Ticker == "VOO");
        var vooPosition = result.Positions.Single(p => p.Ticker == "VOO");
        vooPosition.TotalShares.Should().Be(0m);
        vooPosition.TargetAllocationPercentage.Should().Be(20m);
        vooPosition.RebalancingAmount.Should().Be(200m);
    }

    [Fact]
    public async Task GetPortfolio_WithWalletMatchingTarget_ShouldAddSharesAndValueAndUseWalletInclusiveBase()
    {
        // Arrange — 1 BTC in a wallet, no broker transactions, BTC-EUR targeted at 50%.
        var userId = Guid.NewGuid();
        var btcEur = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "BTC-EUR").With(s => s.Id, Guid.NewGuid()).Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> ids) => ids.Contains(btcEur.Id) ? [btcEur] : []);
        autoMocker.GetMock<IAllocationStrategyRepository>().Setup(x => x.GetByUserIdAsync(userId))
            .ReturnsAsync(new List<AllocationStrategy> { new() { SecurityId = btcEur.Id, TargetPercentage = 50m } });

        autoMocker.GetMock<IExternalWalletRepository>().Setup(x => x.GetActiveByUserIdAsync(userId))
            .ReturnsAsync([new ExternalWallet { UserId = userId, Address = "bc1", Chain = Chain.Bitcoin, Label = "MetaMask BTC", IsActive = true }]);
        btcClient.Setup(c => c.GetBalanceAsync("bc1")).ReturnsAsync(1m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(x => x.GetPriceAsync("BTC")).ReturnsAsync(1000m);
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByTickersAsync(It.Is<IEnumerable<string>>(t => t.Contains("BTC-EUR"))))
            .ReturnsAsync(new Dictionary<string, Security> { ["BTC-EUR"] = btcEur });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert — no cash, no broker positions, so allocation base is wallet-only: 1000
        var position = result.Positions.Should().ContainSingle(p => p.Ticker == "BTC-EUR").Subject;
        position.TotalShares.Should().Be(1m);
        position.CurrentMarketValue.Should().Be(1000m);
        position.CurrentAllocationPercentage.Should().Be(100m);
        position.TargetAllocationPercentage.Should().Be(50m);
        result.WalletsMarketValue.Should().Be(1000m);
        result.AllocationBase.Should().Be(1000m);
    }

    [Fact]
    public async Task GetPortfolio_WithWalletAndBrokerPosition_ShouldDilutePercentagesAcrossBothAndSumToHundred()
    {
        // Arrange — AAPL bought via broker (market value 1000), BTC in a wallet (market value 1000), no target on either.
        var userId = Guid.NewGuid();
        var aapl = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "AAPL").With(s => s.Id, Guid.NewGuid()).Create();
        var btcEur = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "BTC-EUR").With(s => s.Id, Guid.NewGuid()).Create();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, aapl.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 0m)
            .With(t => t.UserId, userId)
            .Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> ids) => new List<Security> { aapl, btcEur }.Where(s => ids.Contains(s.Id)).ToList());
        autoMocker.GetMock<IMarketPriceService>().Setup(x => x.GetCurrentPricesAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, decimal> { ["AAPL"] = 100m });

        autoMocker.GetMock<IExternalWalletRepository>().Setup(x => x.GetActiveByUserIdAsync(userId))
            .ReturnsAsync([new ExternalWallet { UserId = userId, Address = "bc1", Chain = Chain.Bitcoin, Label = "MetaMask BTC", IsActive = true }]);
        btcClient.Setup(c => c.GetBalanceAsync("bc1")).ReturnsAsync(1m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(x => x.GetPriceAsync("BTC")).ReturnsAsync(1000m);
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByTickersAsync(It.Is<IEnumerable<string>>(t => t.Contains("BTC-EUR"))))
            .ReturnsAsync(new Dictionary<string, Security> { ["BTC-EUR"] = btcEur });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert — BTC-EUR has no target but still appears (not lost); both positions split 50/50; sum ~= 100
        var btcPosition = result.Positions.Should().ContainSingle(p => p.Ticker == "BTC-EUR").Subject;
        btcPosition.TotalShares.Should().Be(1m);
        btcPosition.TargetAllocationPercentage.Should().BeNull();

        var aaplPosition = result.Positions.Should().ContainSingle(p => p.Ticker == "AAPL").Subject;
        aaplPosition.CurrentAllocationPercentage.Should().Be(50m);
        btcPosition.CurrentAllocationPercentage.Should().Be(50m);
        result.Positions.Sum(p => p.CurrentAllocationPercentage ?? 0m).Should().Be(100m);
    }

    [Fact]
    public async Task GetPortfolio_WhenWalletLookupFails_ShouldMarkPartialAndLeaveOtherPositionsUnaffected()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var aapl = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "AAPL").With(s => s.Id, Guid.NewGuid()).Create();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, aapl.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 0m)
            .With(t => t.UserId, userId)
            .Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>())).ReturnsAsync([aapl]);
        autoMocker.GetMock<IMarketPriceService>().Setup(x => x.GetCurrentPricesAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, decimal> { ["AAPL"] = 150m });

        autoMocker.GetMock<IExternalWalletRepository>().Setup(x => x.GetActiveByUserIdAsync(userId))
            .ReturnsAsync([new ExternalWallet { UserId = userId, Address = "bc1", Chain = Chain.Bitcoin, Label = "MetaMask BTC", IsActive = true }]);
        btcClient.Setup(c => c.GetBalanceAsync("bc1")).ThrowsAsync(new HttpRequestException("rate limited"));

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Partial.Should().BeTrue();
        result.PartialReasons.Should().ContainSingle(r => r.Contains("MetaMask BTC") && r.Contains("rate limited"));
        var aaplPosition = result.Positions.Should().ContainSingle(p => p.Ticker == "AAPL").Subject;
        aaplPosition.TotalShares.Should().Be(10m);
        aaplPosition.CurrentMarketValue.Should().Be(1500m);
    }

    [Fact]
    public async Task GetPortfolio_WithWalletValueOnAnUnrelatedTicker_ShouldNotChangeTotalInvestedOrTotalUnrealizedPnL()
    {
        // Arrange — AAPL bought at 1000, now worth 1500 (broker P&L = 500). A wallet adds 2000 of BTC-EUR on top.
        var userId = Guid.NewGuid();
        var aapl = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "AAPL").With(s => s.Id, Guid.NewGuid()).Create();
        var btcEur = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "BTC-EUR").With(s => s.Id, Guid.NewGuid()).Create();
        var transaction = fixture.Build<Transaction>()
            .With(t => t.Broker, "Trade Republic")
            .With(t => t.SecurityId, aapl.Id)
            .With(t => t.TransactionType, TransactionType.Buy)
            .With(t => t.SharesQuantity, 10m)
            .With(t => t.SharePrice, 100m)
            .With(t => t.Fees, 0m)
            .With(t => t.UserId, userId)
            .Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction> { transaction });
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> ids) => new List<Security> { aapl, btcEur }.Where(s => ids.Contains(s.Id)).ToList());
        autoMocker.GetMock<IMarketPriceService>().Setup(x => x.GetCurrentPricesAsync(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(new Dictionary<string, decimal> { ["AAPL"] = 150m });

        autoMocker.GetMock<IExternalWalletRepository>().Setup(x => x.GetActiveByUserIdAsync(userId))
            .ReturnsAsync([new ExternalWallet { UserId = userId, Address = "bc1", Chain = Chain.Bitcoin, Label = "MetaMask BTC", IsActive = true }]);
        btcClient.Setup(c => c.GetBalanceAsync("bc1")).ReturnsAsync(2m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(x => x.GetPriceAsync("BTC")).ReturnsAsync(1000m);
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByTickersAsync(It.Is<IEnumerable<string>>(t => t.Contains("BTC-EUR"))))
            .ReturnsAsync(new Dictionary<string, Security> { ["BTC-EUR"] = btcEur });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.TotalInvested.Should().Be(1000m);
        result.TotalUnrealizedPnL.Should().Be(500m);
        result.Positions.Single(p => p.Ticker == "AAPL").UnrealizedPnL.Should().Be(500m);
    }

    [Fact]
    public async Task GetPortfolio_WithTwoWalletsOfTheSameCoin_ShouldSumBalancesAndValuesIntoOnePosition()
    {
        // Arrange — two separate BTC wallets (e.g. MetaMask + a hardware wallet), same ticker.
        var userId = Guid.NewGuid();
        var btcEur = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "BTC-EUR").With(s => s.Id, Guid.NewGuid()).Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> ids) => ids.Contains(btcEur.Id) ? [btcEur] : []);

        autoMocker.GetMock<IExternalWalletRepository>().Setup(x => x.GetActiveByUserIdAsync(userId))
            .ReturnsAsync(
            [
                new ExternalWallet { UserId = userId, Address = "bc1-metamask", Chain = Chain.Bitcoin, Label = "MetaMask BTC", IsActive = true },
                new ExternalWallet { UserId = userId, Address = "bc1-ledger", Chain = Chain.Bitcoin, Label = "Ledger BTC", IsActive = true }
            ]);
        btcClient.Setup(c => c.GetBalanceAsync("bc1-metamask")).ReturnsAsync(1m);
        btcClient.Setup(c => c.GetBalanceAsync("bc1-ledger")).ReturnsAsync(2m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(x => x.GetPriceAsync("BTC")).ReturnsAsync(1000m);
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByTickersAsync(It.Is<IEnumerable<string>>(t => t.Contains("BTC-EUR"))))
            .ReturnsAsync(new Dictionary<string, Security> { ["BTC-EUR"] = btcEur });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert — 1 + 2 = 3 BTC, (1+2)*1000 = 3000
        var position = result.Positions.Should().ContainSingle(p => p.Ticker == "BTC-EUR").Subject;
        position.TotalShares.Should().Be(3m);
        position.CurrentMarketValue.Should().Be(3000m);
        result.WalletsMarketValue.Should().Be(3000m);
    }

    [Fact]
    public async Task GetPortfolio_WhenOneWalletFailsAndAnotherSucceeds_ShouldStillMergeTheSuccessfulOne()
    {
        // Arrange — BTC wallet fails, ETH wallet (different coin) succeeds; both must be attempted.
        var userId = Guid.NewGuid();
        var ethEur = fixture.Build<Security>()
            .With(s => s.QuoteCurrency, (string?)null).With(s => s.Ticker, "ETH-EUR").With(s => s.Id, Guid.NewGuid()).Create();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> ids) => ids.Contains(ethEur.Id) ? [ethEur] : []);

        autoMocker.GetMock<IExternalWalletRepository>().Setup(x => x.GetActiveByUserIdAsync(userId))
            .ReturnsAsync(
            [
                new ExternalWallet { UserId = userId, Address = "bc1", Chain = Chain.Bitcoin, Label = "MetaMask BTC", IsActive = true },
                new ExternalWallet { UserId = userId, Address = "0xabc", Chain = Chain.Ethereum, Label = "MetaMask ETH", IsActive = true }
            ]);
        btcClient.Setup(c => c.GetBalanceAsync("bc1")).ThrowsAsync(new HttpRequestException("rate limited"));
        ethClient.Setup(c => c.GetBalanceAsync("0xabc")).ReturnsAsync(2m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(x => x.GetPriceAsync("ETH")).ReturnsAsync(1500m);
        autoMocker.GetMock<ISecurityRepository>().Setup(x => x.GetByTickersAsync(It.Is<IEnumerable<string>>(t => t.Contains("ETH-EUR"))))
            .ReturnsAsync(new Dictionary<string, Security> { ["ETH-EUR"] = ethEur });

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert
        result.Partial.Should().BeTrue();
        result.PartialReasons.Should().ContainSingle(r => r.Contains("MetaMask BTC"));
        var ethPosition = result.Positions.Should().ContainSingle(p => p.Ticker == "ETH-EUR").Subject;
        ethPosition.TotalShares.Should().Be(2m);
        ethPosition.CurrentMarketValue.Should().Be(3000m);
    }

    [Fact]
    public async Task GetPortfolio_WhenWalletTickerHasNoMatchingSecurity_ShouldSkipItWithoutError()
    {
        // Arrange — wallet holds a coin (BTC) that has no Security row at all yet (add_security not called).
        var userId = Guid.NewGuid();

        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetOpenPositionsByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<ITransactionRepository>().Setup(x => x.GetAllByUser(userId)).ReturnsAsync(new List<Transaction>());
        autoMocker.GetMock<IExternalWalletRepository>().Setup(x => x.GetActiveByUserIdAsync(userId))
            .ReturnsAsync([new ExternalWallet { UserId = userId, Address = "bc1", Chain = Chain.Bitcoin, Label = "MetaMask BTC", IsActive = true }]);
        btcClient.Setup(c => c.GetBalanceAsync("bc1")).ReturnsAsync(1m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(x => x.GetPriceAsync("BTC")).ReturnsAsync(1000m);
        // GetByTickersAsync default setup (constructor) returns an empty dictionary -> "BTC-EUR" doesn't resolve.

        // Act
        var result = await sut.GetPortfolio(userId);

        // Assert — no crash, no position created, nothing merged, not reported as partial (lookup succeeded, just unmapped)
        result.Positions.Should().BeEmpty();
        result.WalletsMarketValue.Should().Be(0m);
        result.Partial.Should().BeFalse();
    }
}

