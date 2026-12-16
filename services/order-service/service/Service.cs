using Google.Protobuf;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.OrderService.Entity.Service;
using PolesTaxi.OrderService.Gateway;
using PolesTaxi.OrderService.Repository;
using PolesTaxi.Shared.Consts;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using OrderEntity = PolesTaxi.OrderService.Entity.Service.Order;
using OrderLocation = PolesTaxi.OrderService.Entity.Service.Location;

namespace PolesTaxi.OrderService.Service;

public sealed class PricingConfig
{
    public decimal Base { get; init; } = 100m;
    public decimal PerKm { get; init; } = 15m;
    public decimal PerMin { get; init; } = 0m;
    public decimal ComfortMultiplier { get; init; } = 1.4m;
    public decimal BusinessMultiplier { get; init; } = 2.0m;
    public double Surge { get; init; } = 1;

    public static PricingConfig FromEnvironment() => new()
    {
        Base = Parse("PRICE_BASE", 100m),
        PerKm = Parse("PRICE_PER_KM", 15m),
        PerMin = Parse("PRICE_PER_MIN", 0m),
        ComfortMultiplier = Parse("PRICE_COMFORT_MULT", 1.4m),
        BusinessMultiplier = Parse("PRICE_BUSINESS_MULT", 2.0m),
        Surge = double.TryParse(Environment.GetEnvironmentVariable("SURGE"), out var surge) ? Math.Max(1, surge) : 1
    };

    private static decimal Parse(string key, decimal fallback) =>
        decimal.TryParse(Environment.GetEnvironmentVariable(key), out var value) ? value : fallback;
}

public interface IOrderAppService
{
    Task<OrderEntity> Create(string userId, OrderLocation pickup, OrderLocation dropoff, TaxiType taxiType, CancellationToken cancellationToken);
    Task<OrderEntity> Get(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
    Task<IReadOnlyList<OrderEntity>> List(string userId, IReadOnlyList<Role> roles, OrderStatus? status, int pageSize, CancellationToken cancellationToken);
    Task<OrderEntity> Cancel(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
    Task<OrderEntity> Rate(string userId, IReadOnlyList<Role> roles, string id, int score, string? comment, CancellationToken cancellationToken);
    Task<OrderEntity> Accept(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
    Task<OrderEntity> Decline(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
    Task<OrderEntity> Start(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
    Task<OrderEntity> Complete(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
}

public sealed class OrderAppService : IOrderAppService
{
    private readonly IOrderRepository _orders;
    private readonly IEventProducer _events;
    private readonly IWalletGateway? _wallets;
    private readonly IDriverGateway? _drivers;
    private readonly PricingConfig _pricing;

    public OrderAppService(
        IOrderRepository orders,
        IEventProducer events,
        IWalletGateway? wallets = null,
        IDriverGateway? drivers = null,
        PricingConfig? pricing = null)
    {
        _orders = orders;
        _events = events;
        _wallets = wallets;
        _drivers = drivers;
        _pricing = pricing ?? new PricingConfig();
    }

    public async Task<OrderEntity> Create(string userId, OrderLocation pickup, OrderLocation dropoff, TaxiType taxiType, CancellationToken cancellationToken)
    {
        if (taxiType == TaxiType.Unspecified)
        {
            throw AppException.Validation("taxi_type is required");
        }

        var distance = HaversineMeters(pickup, dropoff);
        var duration = (long)Math.Max(60, distance / 11.0);
        var price = Quote(distance, duration, taxiType);
        var id = Guid.NewGuid().ToString("N");
        if (_wallets is not null)
        {
            await _wallets.Debit(userId, id, price, cancellationToken);
        }

        try
        {
            var created = await _orders.Index(new OrderEntity
            {
                Id = id,
                UserId = userId,
                DriverId = null,
                TaxiType = taxiType,
                Status = OrderStatus.Created,
                Pickup = pickup,
                Dropoff = dropoff,
                DistanceMeters = distance,
                DurationSeconds = duration,
                Price = (double)price,
                Surge = _pricing.Surge,
                CreatedAt = DateTime.UtcNow
            }, cancellationToken);
            await PublishStatus(created, OrderStatus.Unspecified, OrderStatus.Created, cancellationToken);
            return created;
        }
        catch
        {
            if (_wallets is not null)
            {
                try
                {
                    await _wallets.Refund(userId, id, price, cancellationToken);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"refund after create failed: {ex.Message}");
                }
            }

            throw;
        }
    }

    public async Task<OrderEntity> Get(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken)
    {
        var order = await _orders.GetById(id, cancellationToken);
        EnsureCanSee(userId, roles, order);
        return order;
    }

    public async Task<IReadOnlyList<OrderEntity>> List(string userId, IReadOnlyList<Role> roles, OrderStatus? status, int pageSize, CancellationToken cancellationToken)
    {
        var query = new OrderSearch
        {
            Status = status,
            UserId = roles.Contains(Role.Analyst) || roles.Contains(Role.Admin) ? null : userId,
            PageSize = pageSize
        };
        if (roles.Contains(Role.Driver) && !roles.Contains(Role.User) && !roles.Contains(Role.Admin) && !roles.Contains(Role.Analyst))
        {
            query = new OrderSearch { Status = status, DriverId = userId, PageSize = pageSize };
        }

        return await _orders.Search(query, cancellationToken);
    }

    public async Task<OrderEntity> Cancel(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken)
    {
        var order = await Get(userId, roles, id, cancellationToken);
        if (order.Status is OrderStatus.Completed or OrderStatus.Cancelled)
        {
            throw AppException.Conflict("order cannot be cancelled");
        }

        if (order.UserId != userId && !roles.Contains(Role.Admin))
        {
            throw AppException.Forbidden("only the rider can cancel");
        }

        if (!string.IsNullOrEmpty(order.DriverId) && _drivers is not null)
        {
            await _drivers.DeclineTrip(order.DriverId, order.Id, cancellationToken);
        }

        if (_wallets is not null && order.Price > 0)
        {
            await _wallets.Refund(order.UserId, order.Id, (decimal)order.Price, cancellationToken);
        }

        var updated = await _orders.Update(Mutate(order, OrderStatus.Cancelled, finished: DateTime.UtcNow), cancellationToken);
        await PublishStatus(updated, order.Status, OrderStatus.Cancelled, cancellationToken);
        return updated;
    }

    public async Task<OrderEntity> Rate(string userId, IReadOnlyList<Role> roles, string id, int score, string? comment, CancellationToken cancellationToken)
    {
        if (score is < 1 or > 5)
        {
            throw AppException.Validation("score must be 1-5");
        }

        var order = await Get(userId, roles, id, cancellationToken);
        if (order.Status != OrderStatus.Completed)
        {
            throw AppException.Conflict("only completed orders can be rated");
        }

        var rated = Mutate(order, order.Status);
        rated = new OrderEntity
        {
            Id = order.Id,
            UserId = order.UserId,
            DriverId = order.DriverId,
            TaxiType = order.TaxiType,
            Status = order.Status,
            Pickup = order.Pickup,
            Dropoff = order.Dropoff,
            DistanceMeters = order.DistanceMeters,
            DurationSeconds = order.DurationSeconds,
            Price = order.Price,
            Surge = order.Surge,
            UserRating = roles.Contains(Role.Driver) ? order.UserRating : score,
            DriverRating = roles.Contains(Role.Driver) ? score : order.DriverRating,
            Comment = comment,
            CreatedAt = order.CreatedAt,
            AssignedAt = order.AssignedAt,
            StartedAt = order.StartedAt,
            FinishedAt = order.FinishedAt
        };
        var saved = await _orders.Update(rated, cancellationToken);
        var payload = new TripRatedEvent
        {
            OrderId = saved.Id,
            FromUserId = userId,
            FromRole = (Contracts.User.V1.Role)(int)(roles.Contains(Role.Driver) ? Role.Driver : Role.User),
            Score = score,
            OccurredAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow)
        };
        await _events.Publish(KafkaTopics.TripRated, saved.Id, payload.ToByteArray(), cancellationToken);
        return saved;
    }

    public async Task<OrderEntity> Accept(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken)
    {
        EnsureDriver(roles);
        var order = await _orders.GetById(id, cancellationToken);
        if (order.Status != OrderStatus.Created)
        {
            throw AppException.Conflict($"cannot accept from {order.Status}");
        }

        if (_drivers is not null)
        {
            var driver = await _drivers.GetByUserId(userId, cancellationToken);
            if (driver.Status != DriverStatus.Available)
            {
                throw AppException.Conflict("driver is not available");
            }

            if (driver.TaxiType != order.TaxiType)
            {
                throw AppException.Conflict("taxi type mismatch");
            }

            await _drivers.AcceptTrip(userId, order.Id, cancellationToken);
        }

        var updated = await _orders.Update(Mutate(order, OrderStatus.DriverAssigned, driverId: userId, assigned: DateTime.UtcNow), cancellationToken);
        await PublishStatus(updated, order.Status, OrderStatus.DriverAssigned, cancellationToken);
        return updated;
    }

    public async Task<OrderEntity> Decline(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken)
    {
        EnsureDriver(roles);
        var order = await _orders.GetById(id, cancellationToken);
        if (order.Status != OrderStatus.DriverAssigned || order.DriverId != userId)
        {
            throw AppException.Conflict("not your assigned order");
        }

        if (_drivers is not null)
        {
            await _drivers.DeclineTrip(userId, order.Id, cancellationToken);
        }

        var updated = await _orders.Update(Mutate(order, OrderStatus.Created, clearDriver: true), cancellationToken);
        await PublishStatus(updated, order.Status, OrderStatus.Created, cancellationToken);
        return updated;
    }

    public async Task<OrderEntity> Start(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken)
    {
        EnsureDriver(roles);
        var order = await _orders.GetById(id, cancellationToken);
        if (order.Status != OrderStatus.DriverAssigned || order.DriverId != userId)
        {
            throw AppException.Conflict("cannot start this order");
        }

        if (_drivers is not null)
        {
            await _drivers.StartTrip(userId, order.Id, cancellationToken);
        }

        var updated = await _orders.Update(Mutate(order, OrderStatus.InProgress, started: DateTime.UtcNow), cancellationToken);
        await PublishStatus(updated, order.Status, OrderStatus.InProgress, cancellationToken);
        return updated;
    }

    public async Task<OrderEntity> Complete(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken)
    {
        EnsureDriver(roles);
        var order = await _orders.GetById(id, cancellationToken);
        if (order.Status != OrderStatus.InProgress || order.DriverId != userId)
        {
            throw AppException.Conflict("cannot complete this order");
        }

        if (_drivers is not null)
        {
            await _drivers.CompleteTrip(userId, order.Id, cancellationToken);
        }

        var updated = await _orders.Update(Mutate(order, OrderStatus.Completed, finished: DateTime.UtcNow), cancellationToken);
        await PublishStatus(updated, order.Status, OrderStatus.Completed, cancellationToken);
        return updated;
    }

    private decimal Quote(long distanceMeters, long durationSeconds, TaxiType taxiType)
    {
        var km = distanceMeters / 1000m;
        var minutes = durationSeconds / 60m;
        var multiplier = taxiType switch
        {
            TaxiType.Comfort => _pricing.ComfortMultiplier,
            TaxiType.Business => _pricing.BusinessMultiplier,
            _ => 1m
        };
        var raw = (_pricing.Base + km * _pricing.PerKm + minutes * _pricing.PerMin) * multiplier * (decimal)_pricing.Surge;
        return Math.Round(raw, 2);
    }

    private async Task PublishStatus(OrderEntity order, OrderStatus from, OrderStatus to, CancellationToken cancellationToken)
    {
        var payload = new OrderStatusChangedEvent
        {
            OrderId = order.Id,
            UserId = order.UserId,
            DriverId = order.DriverId ?? string.Empty,
            FromStatus = (Contracts.Order.V1.OrderStatus)(int)from,
            ToStatus = (Contracts.Order.V1.OrderStatus)(int)to,
            OccurredAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow),
            Price = order.Price,
            DistanceMeters = order.DistanceMeters,
            TaxiType = (Contracts.Driver.V1.TaxiType)(int)order.TaxiType
        };
        await _events.Publish(KafkaTopics.OrderStatusChanged, order.Id, payload.ToByteArray(), cancellationToken);
    }

    private static void EnsureDriver(IReadOnlyList<Role> roles)
    {
        if (!roles.Contains(Role.Driver) && !roles.Contains(Role.Admin))
        {
            throw AppException.Forbidden("driver role required");
        }
    }

    private static void EnsureCanSee(string userId, IReadOnlyList<Role> roles, OrderEntity order)
    {
        if (roles.Contains(Role.Admin) || roles.Contains(Role.Analyst))
        {
            return;
        }

        if (order.UserId != userId && order.DriverId != userId)
        {
            throw AppException.Forbidden("not your order");
        }
    }

    private static OrderEntity Mutate(
        OrderEntity order,
        OrderStatus status,
        string? driverId = null,
        bool clearDriver = false,
        DateTime? assigned = null,
        DateTime? started = null,
        DateTime? finished = null) => new()
    {
        Id = order.Id,
        UserId = order.UserId,
        DriverId = clearDriver ? null : driverId ?? order.DriverId,
        TaxiType = order.TaxiType,
        Status = status,
        Pickup = order.Pickup,
        Dropoff = order.Dropoff,
        DistanceMeters = order.DistanceMeters,
        DurationSeconds = order.DurationSeconds,
        Price = order.Price,
        Surge = order.Surge,
        UserRating = order.UserRating,
        DriverRating = order.DriverRating,
        Comment = order.Comment,
        CreatedAt = order.CreatedAt,
        AssignedAt = assigned ?? (clearDriver ? null : order.AssignedAt),
        StartedAt = started ?? order.StartedAt,
        FinishedAt = finished ?? order.FinishedAt
    };

    private static long HaversineMeters(OrderLocation a, OrderLocation b)
    {
        const double r = 6371000;
        var dLat = Deg(b.Latitude - a.Latitude);
        var dLon = Deg(b.Longitude - a.Longitude);
        var lat1 = Deg(a.Latitude);
        var lat2 = Deg(b.Latitude);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return (long)(2 * r * Math.Asin(Math.Min(1, Math.Sqrt(h))));
    }

    private static double Deg(double value) => value * Math.PI / 180.0;
}
