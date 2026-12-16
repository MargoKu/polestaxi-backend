using Grpc.Core;
using PolesTaxi.Contracts.Driver.V1;
using PolesTaxi.Contracts.Wallet.V1;
using PolesTaxi.OrderService.Gateway;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Types;
using DomainTaxi = PolesTaxi.Shared.Types.TaxiType;
using DomainStatus = PolesTaxi.Shared.Types.DriverStatus;
using Google.Protobuf.WellKnownTypes;
using DriverClient = PolesTaxi.Contracts.Driver.V1.DriverService.DriverServiceClient;
using WalletClient = PolesTaxi.Contracts.Wallet.V1.WalletService.WalletServiceClient;

namespace PolesTaxi.OrderService.Gateway.Grpc;

public sealed class DriverGrpcGateway : IDriverGateway
{
    private readonly DriverClient _client;

    public DriverGrpcGateway(DriverClient client) => _client = client;

    public async Task<DriverInfo> GetByUserId(string userId, CancellationToken cancellationToken)
    {
        try
        {
            var headers = new Metadata { { CallContext.UserIdHeader, userId } };
            var driver = await _client.GetMeAsync(new Empty(), headers, cancellationToken: cancellationToken);
            return new DriverInfo
            {
                Id = driver.Id,
                UserId = driver.UserId,
                TaxiType = (DomainTaxi)(int)driver.TaxiType,
                Status = (DomainStatus)(int)driver.Status
            };
        }
        catch (RpcException ex)
        {
            throw Map(ex);
        }
    }

    public async Task AcceptTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        try
        {
            await _client.AcceptTripAsync(new TripActionRequest { UserId = userId, OrderId = orderId }, cancellationToken: cancellationToken);
        }
        catch (RpcException ex)
        {
            throw Map(ex);
        }
    }

    public async Task DeclineTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        try
        {
            await _client.DeclineTripAsync(new TripActionRequest { UserId = userId, OrderId = orderId }, cancellationToken: cancellationToken);
        }
        catch (RpcException ex)
        {
            throw Map(ex);
        }
    }

    public async Task StartTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        try
        {
            await _client.StartTripAsync(new TripActionRequest { UserId = userId, OrderId = orderId }, cancellationToken: cancellationToken);
        }
        catch (RpcException ex)
        {
            throw Map(ex);
        }
    }

    public async Task CompleteTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        try
        {
            await _client.CompleteTripAsync(new TripActionRequest { UserId = userId, OrderId = orderId }, cancellationToken: cancellationToken);
        }
        catch (RpcException ex)
        {
            throw Map(ex);
        }
    }

    private static AppException Map(RpcException ex) => ex.StatusCode switch
    {
        StatusCode.AlreadyExists => AppException.Conflict(ex.Status.Detail),
        StatusCode.NotFound => AppException.NotFound(ex.Status.Detail),
        StatusCode.InvalidArgument => AppException.Validation(ex.Status.Detail),
        StatusCode.PermissionDenied => AppException.Forbidden(ex.Status.Detail),
        StatusCode.Unauthenticated => AppException.Unauthorized(ex.Status.Detail),
        _ => AppException.Internal(ex.Status.Detail)
    };
}

public sealed class WalletGrpcGateway : IWalletGateway
{
    private readonly WalletClient _client;

    public WalletGrpcGateway(WalletClient client) => _client = client;

    public Task Debit(string userId, string orderId, decimal amount, CancellationToken cancellationToken) =>
        Money(debit: true, userId, orderId, amount, $"{orderId}:debit", cancellationToken);

    public Task Refund(string userId, string orderId, decimal amount, CancellationToken cancellationToken) =>
        Money(debit: false, userId, orderId, amount, $"{orderId}:refund", cancellationToken);

    private async Task Money(bool debit, string userId, string orderId, decimal amount, string key, CancellationToken cancellationToken)
    {
        var request = new MoneyRequest
        {
            UserId = userId,
            OrderId = orderId,
            Amount = (double)amount,
            IdempotencyKey = key
        };
        try
        {
            if (debit)
            {
                await _client.DebitAsync(request, cancellationToken: cancellationToken);
            }
            else
            {
                await _client.CreditAsync(request, cancellationToken: cancellationToken);
            }
        }
        catch (RpcException ex)
        {
            throw ex.StatusCode switch
            {
                StatusCode.AlreadyExists => AppException.Conflict(ex.Status.Detail),
                StatusCode.NotFound => AppException.NotFound(ex.Status.Detail),
                StatusCode.InvalidArgument => AppException.Validation(ex.Status.Detail),
                _ => AppException.Internal(ex.Status.Detail)
            };
        }
    }
}
