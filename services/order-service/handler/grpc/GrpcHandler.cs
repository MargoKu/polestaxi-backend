using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using PolesTaxi.Contracts.Driver.V1;
using PolesTaxi.Contracts.Order.V1;
using PolesTaxi.OrderService.Service;
using PolesTaxi.Shared.Hosting;
using DomainTaxi = PolesTaxi.Shared.Types.TaxiType;
using DomainStatus = PolesTaxi.Shared.Types.OrderStatus;
using ProtoTaxi = PolesTaxi.Contracts.Driver.V1.TaxiType;
using ProtoLocation = PolesTaxi.Contracts.Order.V1.Location;
using ProtoOrderStatus = PolesTaxi.Contracts.Order.V1.OrderStatus;
using OrderEntity = PolesTaxi.OrderService.Entity.Service.Order;
using OrderLocation = PolesTaxi.OrderService.Entity.Service.Location;

namespace PolesTaxi.OrderService.Handler.Grpc;

public sealed class OrderGrpcHandler : global::PolesTaxi.Contracts.Order.V1.OrderService.OrderServiceBase
{
    private readonly IOrderAppService _service;

    public OrderGrpcHandler(IOrderAppService service)
    {
        _service = service;
    }

    public override async Task<OrderResponse> Create(CreateOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Create(
            CallContext.RequireUserId(context),
            MapLocation(request.Pickup),
            MapLocation(request.Dropoff),
            (DomainTaxi)(int)request.TaxiType,
            context.CancellationToken);
        return ToResponse(order);
    }

    public override async Task<OrderResponse> Get(GetOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Get(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.Id,
            context.CancellationToken);
        return ToResponse(order);
    }

    public override async Task<ListOrdersResponse> List(ListOrdersRequest request, ServerCallContext context)
    {
        var status = request.Status == ProtoOrderStatus.Unspecified ? (DomainStatus?)null : (DomainStatus)(int)request.Status;
        var orders = await _service.List(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            status,
            request.PageSize,
            context.CancellationToken);
        var response = new ListOrdersResponse();
        response.Orders.AddRange(orders.Select(ToResponse));
        return response;
    }

    public override async Task<OrderResponse> Cancel(GetOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Cancel(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.Id,
            context.CancellationToken);
        return ToResponse(order);
    }

    public override async Task<OrderResponse> Rate(RateOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Rate(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.Id,
            request.Score,
            request.Comment,
            context.CancellationToken);
        return ToResponse(order);
    }

    public override async Task<OrderResponse> Accept(GetOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Accept(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.Id,
            context.CancellationToken);
        return ToResponse(order);
    }

    public override async Task<OrderResponse> Decline(GetOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Decline(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.Id,
            context.CancellationToken);
        return ToResponse(order);
    }

    public override async Task<OrderResponse> Start(GetOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Start(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.Id,
            context.CancellationToken);
        return ToResponse(order);
    }

    public override async Task<OrderResponse> Complete(GetOrderRequest request, ServerCallContext context)
    {
        var order = await _service.Complete(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.Id,
            context.CancellationToken);
        return ToResponse(order);
    }

    private static OrderLocation MapLocation(ProtoLocation? location)
    {
        if (location is null)
        {
            throw PolesTaxi.Shared.Errors.AppException.Validation("location is required");
        }

        return new OrderLocation
        {
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            Address = string.IsNullOrWhiteSpace(location.Address) ? null : location.Address
        };
    }

    internal static OrderResponse ToResponse(OrderEntity order)
    {
        var response = new OrderResponse
        {
            Id = order.Id,
            UserId = order.UserId,
            DriverId = order.DriverId ?? string.Empty,
            TaxiType = (ProtoTaxi)(int)order.TaxiType,
            Status = (ProtoOrderStatus)(int)order.Status,
            Pickup = new ProtoLocation
            {
                Latitude = order.Pickup.Latitude,
                Longitude = order.Pickup.Longitude,
                Address = order.Pickup.Address ?? string.Empty
            },
            Dropoff = new ProtoLocation
            {
                Latitude = order.Dropoff.Latitude,
                Longitude = order.Dropoff.Longitude,
                Address = order.Dropoff.Address ?? string.Empty
            },
            DistanceMeters = order.DistanceMeters,
            DurationSeconds = order.DurationSeconds,
            Price = order.Price,
            Surge = order.Surge,
            UserRating = order.UserRating ?? 0,
            DriverRating = order.DriverRating ?? 0,
            Comment = order.Comment ?? string.Empty,
            CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(order.CreatedAt.ToUniversalTime(), DateTimeKind.Utc))
        };
        if (order.AssignedAt is { } assigned)
        {
            response.AssignedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(assigned.ToUniversalTime(), DateTimeKind.Utc));
        }

        if (order.StartedAt is { } started)
        {
            response.StartedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(started.ToUniversalTime(), DateTimeKind.Utc));
        }

        if (order.FinishedAt is { } finished)
        {
            response.FinishedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(finished.ToUniversalTime(), DateTimeKind.Utc));
        }

        return response;
    }
}
