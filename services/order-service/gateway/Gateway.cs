using PolesTaxi.Shared.Types;

namespace PolesTaxi.OrderService.Gateway;

public sealed class DriverInfo
{
    public required string Id { get; init; }
    public required string UserId { get; init; }
    public TaxiType TaxiType { get; init; }
    public DriverStatus Status { get; init; }
}

public interface IDriverGateway
{
    Task<DriverInfo> GetByUserId(string userId, CancellationToken cancellationToken);
    Task AcceptTrip(string userId, string orderId, CancellationToken cancellationToken);
    Task DeclineTrip(string userId, string orderId, CancellationToken cancellationToken);
    Task StartTrip(string userId, string orderId, CancellationToken cancellationToken);
    Task CompleteTrip(string userId, string orderId, CancellationToken cancellationToken);
}

public interface IWalletGateway
{
    Task Debit(string userId, string orderId, decimal amount, CancellationToken cancellationToken);
    Task Refund(string userId, string orderId, decimal amount, CancellationToken cancellationToken);
}
