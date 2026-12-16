using FluentAssertions;
using NSubstitute;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.WalletService.Entity.Service;
using PolesTaxi.WalletService.Repository;
using PolesTaxi.WalletService.Service;
using Xunit;

namespace PolesTaxi.WalletService.Tests;

public sealed class WalletAppServiceTests
{
    [Fact]
    public async Task Repeated_debit_key_hits_repository_once_per_call()
    {
        var repo = Substitute.For<IWalletRepository>();
        var existing = new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = Guid.NewGuid(),
            Type = WalletTxType.Debit,
            Amount = 40m,
            Status = WalletTxStatus.Completed,
            OrderId = "ord",
            IdempotencyKey = "ord:debit",
            CreatedAt = DateTime.UtcNow
        };
        repo.ApplyMoney("u1", WalletTxType.Debit, 40m, "ord", "ord:debit", Arg.Any<CancellationToken>())
            .Returns(existing);
        var service = new WalletAppService(repo, new NoopEventProducer(), signupBonus: 0);
        var first = await service.Debit("u1", "ord", 40m, "ord:debit", CancellationToken.None);
        var second = await service.Debit("u1", "ord", 40m, "ord:debit", CancellationToken.None);
        first.Id.Should().Be(second.Id);
        await repo.Received(2).ApplyMoney("u1", WalletTxType.Debit, 40m, "ord", "ord:debit", Arg.Any<CancellationToken>());
    }
}
