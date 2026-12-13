using Google.Protobuf;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.Shared.Consts;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Validation;
using PolesTaxi.WalletService.Entity.Service;
using PolesTaxi.WalletService.Repository;

namespace PolesTaxi.WalletService.Service;

public interface IWalletAppService
{
    Task<Wallet> CreateWallet(string userId, string currency, CancellationToken cancellationToken);
    Task<Wallet> GetMine(string userId, CancellationToken cancellationToken);
    Task<WalletTransaction> Debit(string userId, string? orderId, decimal amount, CancellationToken cancellationToken);
    Task<WalletTransaction> Credit(string userId, string? orderId, decimal amount, bool refund, CancellationToken cancellationToken);
    Task<IReadOnlyList<WalletTransaction>> ListTransactions(string userId, int pageSize, CancellationToken cancellationToken);
}

public sealed class WalletAppService : IWalletAppService
{
    private readonly IWalletRepository _wallets;
    private readonly IEventProducer _events;

    public WalletAppService(IWalletRepository wallets, IEventProducer events)
    {
        _wallets = wallets;
        _events = events;
    }

    public Task<Wallet> CreateWallet(string userId, string currency, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(userId, "user_id");
        var code = string.IsNullOrWhiteSpace(currency) ? "RUB" : currency.Trim().ToUpperInvariant();
        return _wallets.CreateWallet(userId, code, cancellationToken);
    }

    public Task<Wallet> GetMine(string userId, CancellationToken cancellationToken) =>
        _wallets.GetByUserId(userId, cancellationToken);

    public async Task<WalletTransaction> Debit(string userId, string? orderId, decimal amount, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(userId, "user_id");
        var tx = await _wallets.ApplyMoney(userId, WalletTxType.Debit, amount, orderId, cancellationToken);
        await PublishPayment(tx, userId, refund: false, cancellationToken);
        return tx;
    }

    public async Task<WalletTransaction> Credit(string userId, string? orderId, decimal amount, bool refund, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(userId, "user_id");
        var type = refund ? WalletTxType.Refund : WalletTxType.Credit;
        var tx = await _wallets.ApplyMoney(userId, type, amount, orderId, cancellationToken);
        await PublishPayment(tx, userId, refund, cancellationToken);
        return tx;
    }

    public Task<IReadOnlyList<WalletTransaction>> ListTransactions(string userId, int pageSize, CancellationToken cancellationToken) =>
        _wallets.ListTransactions(userId, pageSize, cancellationToken);

    private async Task PublishPayment(WalletTransaction tx, string userId, bool refund, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(tx.OrderId))
        {
            return;
        }

        var payload = new PaymentCompletedEvent
        {
            OrderId = tx.OrderId,
            UserId = userId,
            TransactionId = tx.Id.ToString(),
            Amount = (double)tx.Amount,
            IsRefund = refund,
            OccurredAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow)
        };
        await _events.Publish(KafkaTopics.PaymentCompleted, tx.Id.ToString(), payload.ToByteArray(), cancellationToken);
    }
}
