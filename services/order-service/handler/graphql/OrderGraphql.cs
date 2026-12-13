using HotChocolate;
using Microsoft.AspNetCore.Http;
using PolesTaxi.OrderService.Entity.Service;
using PolesTaxi.OrderService.Service;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Types;
using OrderEntity = PolesTaxi.OrderService.Entity.Service.Order;
using OrderLocation = PolesTaxi.OrderService.Entity.Service.Location;

namespace PolesTaxi.OrderService.Handler.Graphql;

public sealed class OrderQueries
{
    public async Task<OrderNode?> GetOrder(
        string id,
        [Service] IOrderAppService service,
        [Service] IHttpContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var (userId, roles) = GraphQlUser.From(GraphQlUser.RequireHttp(accessor));
        var order = await service.Get(userId, roles, id, cancellationToken);
        return OrderNode.From(order);
    }

    public async Task<OrderConnection> GetOrders(
        OrderFilter? filter,
        int? pageSize,
        [Service] IOrderAppService service,
        [Service] IHttpContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var (userId, roles) = GraphQlUser.From(GraphQlUser.RequireHttp(accessor));
        var items = await service.List(userId, roles, filter?.Status, pageSize ?? 20, cancellationToken);
        return new OrderConnection(items.Select(OrderNode.From).ToList(), null);
    }
}

public sealed class OrderMutations
{
    public async Task<OrderNode> CreateOrder(
        CreateOrderInput input,
        [Service] IOrderAppService service,
        [Service] IHttpContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var (userId, _) = GraphQlUser.From(GraphQlUser.RequireHttp(accessor));
        var order = await service.Create(
            userId,
            new OrderLocation { Latitude = input.Pickup.Latitude, Longitude = input.Pickup.Longitude, Address = input.Pickup.Address },
            new OrderLocation { Latitude = input.Dropoff.Latitude, Longitude = input.Dropoff.Longitude, Address = input.Dropoff.Address },
            input.TaxiType,
            cancellationToken);
        return OrderNode.From(order);
    }

    public async Task<OrderNode> CancelOrder(
        string id,
        [Service] IOrderAppService service,
        [Service] IHttpContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var (userId, roles) = GraphQlUser.From(GraphQlUser.RequireHttp(accessor));
        var order = await service.Cancel(userId, roles, id, cancellationToken);
        return OrderNode.From(order);
    }

    public async Task<OrderNode> RateOrder(
        RateOrderInput input,
        [Service] IOrderAppService service,
        [Service] IHttpContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var (userId, roles) = GraphQlUser.From(GraphQlUser.RequireHttp(accessor));
        var order = await service.Rate(userId, roles, input.Id, input.Score, input.Comment, cancellationToken);
        return OrderNode.From(order);
    }
}

public static class GraphQlUser
{
    public static HttpContext RequireHttp(IHttpContextAccessor accessor) =>
        accessor.HttpContext ?? throw PolesTaxi.Shared.Errors.AppException.Internal("no http context");

    public static (string UserId, IReadOnlyList<Role> Roles) From(HttpContext http)
    {
        var id = http.Request.Headers[CallContext.UserIdHeader].ToString();
        if (string.IsNullOrWhiteSpace(id))
        {
            throw PolesTaxi.Shared.Errors.AppException.Unauthorized("missing x-user-id");
        }

        var raw = http.Request.Headers[CallContext.UserRolesHeader].ToString();
        var roles = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(EnumMaps.RoleFromWire)
            .Where(r => r != Role.Unspecified)
            .ToList();
        return (id, roles);
    }
}

public sealed record LocationInput(double Latitude, double Longitude, string? Address);

public sealed record CreateOrderInput(LocationInput Pickup, LocationInput Dropoff, TaxiType TaxiType);

public sealed record RateOrderInput(string Id, int Score, string? Comment);

public sealed record OrderFilter(OrderStatus? Status);

public sealed record OrderConnection(IReadOnlyList<OrderNode> Nodes, string? NextPageToken);

public sealed record OrderNode(
    string Id,
    string UserId,
    string? DriverId,
    TaxiType TaxiType,
    OrderStatus Status,
    OrderLocation Pickup,
    OrderLocation Dropoff,
    long DistanceMeters,
    long DurationSeconds,
    double Price,
    double Surge,
    int? UserRating,
    int? DriverRating,
    string? Comment,
    DateTime CreatedAt,
    DateTime? AssignedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt)
{
    public static OrderNode From(OrderEntity order) => new(
        order.Id,
        order.UserId,
        order.DriverId,
        order.TaxiType,
        order.Status,
        order.Pickup,
        order.Dropoff,
        order.DistanceMeters,
        order.DurationSeconds,
        order.Price,
        order.Surge,
        order.UserRating,
        order.DriverRating,
        order.Comment,
        order.CreatedAt,
        order.AssignedAt,
        order.StartedAt,
        order.FinishedAt);
}
