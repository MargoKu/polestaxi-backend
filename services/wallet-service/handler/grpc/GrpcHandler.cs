using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using PolesTaxi.Contracts.Wallet.V1;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.WalletService.Entity.Service;
using PolesTaxi.WalletService.Service;

namespace PolesTaxi.WalletService.Handler.Grpc;

public sealed class WalletGrpcHandler : global::PolesTaxi.Contracts.Wallet.V1.WalletService.WalletServiceBase
{
    private readonly IWalletAppService _service;

    public WalletGrpcHandler(IWalletAppService service)
    {
        _service = service;
    }

    public override async Task<WalletResponse> CreateWallet(CreateWalletRequest request, ServerCallContext context)
    {
        var wallet = await _service.CreateWallet(request.UserId, request.Currency, context.CancellationToken);
        return ToWallet(wallet);
    }

    public override async Task<WalletResponse> GetMine(GetWalletRequest request, ServerCallContext context)
    {
        _ = request;
        var wallet = await _service.GetMine(CallContext.RequireUserId(context), context.CancellationToken);
        return ToWallet(wallet);
    }

    public override async Task<TransactionResponse> Debit(MoneyRequest request, ServerCallContext context)
    {
        var tx = await _service.Debit(request.UserId, EmptyToNull(request.OrderId), (decimal)request.Amount, EmptyToNull(request.IdempotencyKey), context.CancellationToken);
        return ToTx(tx);
    }

    public override async Task<TransactionResponse> Credit(MoneyRequest request, ServerCallContext context)
    {
        var key = EmptyToNull(request.IdempotencyKey);
        var refund = key is not null && key.Contains("refund", StringComparison.OrdinalIgnoreCase);
        var tx = await _service.Credit(request.UserId, EmptyToNull(request.OrderId), (decimal)request.Amount, refund, key, context.CancellationToken);
        return ToTx(tx);
    }

    public override async Task<ListTransactionsResponse> ListTransactions(ListTransactionsRequest request, ServerCallContext context)
    {
        var items = await _service.ListTransactions(CallContext.RequireUserId(context), request.PageSize, context.CancellationToken);
        var response = new ListTransactionsResponse();
        response.Items.AddRange(items.Select(ToTx));
        return response;
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static WalletResponse ToWallet(Wallet wallet) => new()
    {
        Id = wallet.Id.ToString(),
        UserId = wallet.UserId,
        Balance = (double)wallet.Balance,
        Currency = wallet.Currency,
        CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(wallet.CreatedAt.ToUniversalTime(), DateTimeKind.Utc))
    };

    private static TransactionResponse ToTx(WalletTransaction tx) => new()
    {
        Id = tx.Id.ToString(),
        WalletId = tx.WalletId.ToString(),
        Type = (TransactionType)(int)tx.Type,
        Amount = (double)tx.Amount,
        Status = (TransactionStatus)(int)tx.Status,
        OrderId = tx.OrderId ?? string.Empty,
        CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(tx.CreatedAt.ToUniversalTime(), DateTimeKind.Utc))
    };
}
