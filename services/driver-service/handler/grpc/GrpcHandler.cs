using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using PolesTaxi.Contracts.Driver.V1;
using PolesTaxi.DriverService.Entity.Service;
using PolesTaxi.DriverService.Service;
using PolesTaxi.Shared.Hosting;
using DomainGeo = PolesTaxi.DriverService.Entity.Service.GeoPoint;
using DomainStatus = PolesTaxi.Shared.Types.DriverStatus;
using DomainTaxi = PolesTaxi.Shared.Types.TaxiType;
using DriverEntity = PolesTaxi.DriverService.Entity.Service.Driver;

namespace PolesTaxi.DriverService.Handler.Grpc;

public sealed class DriverGrpcHandler : global::PolesTaxi.Contracts.Driver.V1.DriverService.DriverServiceBase
{
    private readonly IDriverAppService _service;

    public DriverGrpcHandler(IDriverAppService service)
    {
        _service = service;
    }

    public override async Task<DriverResponse> Register(RegisterDriverRequest request, ServerCallContext context)
    {
        var driver = await _service.Register(
            request.UserId,
            (DomainTaxi)(int)request.TaxiType,
            request.LicensePlate,
            context.CancellationToken);
        return ToResponse(driver);
    }

    public override async Task<DriverResponse> GetMe(Empty request, ServerCallContext context)
    {
        var driver = await _service.GetMe(CallContext.RequireUserId(context), context.CancellationToken);
        return ToResponse(driver);
    }

    public override async Task<DriverResponse> UpdateMe(UpdateDriverRequest request, ServerCallContext context)
    {
        DomainGeo? location = request.Location is null
            ? null
            : new DomainGeo { Latitude = request.Location.Latitude, Longitude = request.Location.Longitude };
        var driver = await _service.UpdateMe(
            CallContext.RequireUserId(context),
            (DomainTaxi)(int)request.TaxiType,
            request.LicensePlate,
            location,
            context.CancellationToken);
        return ToResponse(driver);
    }

    public override async Task<DriverResponse> SetStatus(SetStatusRequest request, ServerCallContext context)
    {
        var driver = await _service.SetStatus(
            CallContext.RequireUserId(context),
            (DomainStatus)(int)request.Status,
            context.CancellationToken);
        return ToResponse(driver);
    }

    public override async Task<Empty> AcceptTrip(TripActionRequest request, ServerCallContext context)
    {
        await _service.AcceptTrip(TripUser(request, context), RequireOrder(request), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> DeclineTrip(TripActionRequest request, ServerCallContext context)
    {
        await _service.DeclineTrip(TripUser(request, context), RequireOrder(request), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> StartTrip(TripActionRequest request, ServerCallContext context)
    {
        await _service.StartTrip(TripUser(request, context), RequireOrder(request), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> CompleteTrip(TripActionRequest request, ServerCallContext context)
    {
        await _service.CompleteTrip(TripUser(request, context), RequireOrder(request), context.CancellationToken);
        return new Empty();
    }

    public override async Task<FindAvailableResponse> FindAvailable(FindAvailableRequest request, ServerCallContext context)
    {
        DomainGeo? near = request.Near is null
            ? null
            : new DomainGeo { Latitude = request.Near.Latitude, Longitude = request.Near.Longitude };
        var drivers = await _service.FindAvailable(
            (DomainTaxi)(int)request.TaxiType,
            near,
            request.Limit,
            context.CancellationToken);
        var response = new FindAvailableResponse();
        response.Drivers.AddRange(drivers.Select(ToResponse));
        return response;
    }

    private static string RequireOrder(TripActionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.OrderId))
        {
            throw PolesTaxi.Shared.Errors.AppException.Validation("order_id is required");
        }

        return request.OrderId;
    }

    private static string TripUser(TripActionRequest request, ServerCallContext context) =>
        string.IsNullOrWhiteSpace(request.UserId) ? CallContext.RequireUserId(context) : request.UserId;

    private static DriverResponse ToResponse(DriverEntity driver)
    {
        var response = new DriverResponse
        {
            Id = driver.Id,
            UserId = driver.UserId,
            TaxiType = (TaxiType)(int)driver.TaxiType,
            LicensePlate = driver.LicensePlate,
            Status = (DriverStatus)(int)driver.Status,
            CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(driver.CreatedAt.ToUniversalTime(), DateTimeKind.Utc)),
            UpdatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(driver.UpdatedAt.ToUniversalTime(), DateTimeKind.Utc))
        };
        if (driver.Location is not null)
        {
            response.Location = new PolesTaxi.Contracts.Driver.V1.GeoPoint
            {
                Latitude = driver.Location.Latitude,
                Longitude = driver.Location.Longitude
            };
        }

        return response;
    }
}
