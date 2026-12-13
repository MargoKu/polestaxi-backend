using Google.Protobuf;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.OrderService.Entity.Service;
using PolesTaxi.OrderService.Repository;
using PolesTaxi.Shared.Consts;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using OrderEntity = PolesTaxi.OrderService.Entity.Service.Order;
using OrderLocation = PolesTaxi.OrderService.Entity.Service.Location;

namespace PolesTaxi.OrderService.Service;

public interface IOrderAppService
{
    Task<OrderEntity> Create(string userId, OrderLocation pickup, OrderLocation dropoff, TaxiType taxiType, CancellationToken cancellationToken);
    Task<OrderEntity> Get(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
    Task<IReadOnlyList<OrderEntity>> List(string userId, IReadOnlyList<Role> roles, OrderStatus? status, int pageSize, CancellationToken cancellationToken);
    Task<OrderEntity> Cancel(string userId, IReadOnlyList<Role> roles, string id, CancellationToken cancellationToken);
    Task<OrderEntity> Rate(string userId, IReadOnlyList<Role> roles, string id, int score, string? comment, CancellationToken cancellationToken);
}

public sealed class OrderAppService : IOrderAppService
{
    private readonly IOrderRepository _orders;
    private readonly IEventProducer _events;

    public OrderAppService(IOrderRepository orders, IEventProducer events)
    {
        _orders = orders;
        _events = events;
    }

    public async Task<OrderEntity> Create(string userId, OrderLocation pickup, OrderLocation dropoff, TaxiType taxiType, CancellationToken cancellationToken)
    {
        if (taxiType == TaxiType.Unspecified)
        {
            throw AppException.Validation("taxi_type is required");
        }

        var distance = HaversineMeters(pickup, dropoff);
        var duration = (long)Math.Max(60, distance / 11.0);
        var km = distance / 1000.0;
        var multiplier = taxiType switch
        {
            TaxiType.Comfort => 1.4,
            TaxiType.Business => 2.0,
            _ => 1.0
        };
        var now = DateTime.UtcNow;
        var created = await _orders.Index(new OrderEntity
        {
            Id = string.Empty,
            UserId = userId,
            DriverId = null,
            TaxiType = taxiType,
            Status = OrderStatus.Created,
            Pickup = pickup,
            Dropoff = dropoff,
            DistanceMeters = distance,
            DurationSeconds = duration,
            Price = Math.Round(100 + km * 15 * multiplier, 2),
            Surge = 1,
            CreatedAt = now
        }, cancellationToken);

        await PublishStatus(created, OrderStatus.Unspecified, OrderStatus.Created, cancellationToken);
        return created;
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

        var updated = await _orders.Update(Clone(order, OrderStatus.Cancelled, DateTime.UtcNow), cancellationToken);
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

        var rated = new OrderEntity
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

    private async Task PublishStatus(OrderEntity order, OrderStatus from, OrderStatus to, CancellationToken cancellationToken)
    {
        var payload = new OrderStatusChangedEvent
        {
            OrderId = order.Id,
            UserId = order.UserId,
            DriverId = order.DriverId ?? string.Empty,
            FromStatus = (Contracts.Order.V1.OrderStatus)(int)from,
            ToStatus = (Contracts.Order.V1.OrderStatus)(int)to,
            OccurredAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow)
        };
        await _events.Publish(KafkaTopics.OrderStatusChanged, order.Id, payload.ToByteArray(), cancellationToken);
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

    private static OrderEntity Clone(OrderEntity order, OrderStatus status, DateTime finishedAt) => new()
    {
        Id = order.Id,
        UserId = order.UserId,
        DriverId = order.DriverId,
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
        AssignedAt = order.AssignedAt,
        StartedAt = order.StartedAt,
        FinishedAt = finishedAt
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
