using Google.Protobuf;
using PolesTaxi.Contracts.Driver.V1;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.DriverService.Entity.Service;
using PolesTaxi.DriverService.Repository;
using PolesTaxi.Shared.Consts;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using PolesTaxi.Shared.Validation;
using DomainGeo = PolesTaxi.DriverService.Entity.Service.GeoPoint;
using DomainStatus = PolesTaxi.Shared.Types.DriverStatus;
using DomainTaxi = PolesTaxi.Shared.Types.TaxiType;
using DriverEntity = PolesTaxi.DriverService.Entity.Service.Driver;

namespace PolesTaxi.DriverService.Service;

public interface IDriverAppService
{
    Task<DriverEntity> Register(string userId, DomainTaxi taxiType, string licensePlate, CancellationToken cancellationToken);
    Task<DriverEntity> GetMe(string userId, CancellationToken cancellationToken);
    Task<DriverEntity> UpdateMe(string userId, DomainTaxi taxiType, string licensePlate, DomainGeo? location, CancellationToken cancellationToken);
    Task<DriverEntity> SetStatus(string userId, DomainStatus status, CancellationToken cancellationToken);
    Task AcceptTrip(string userId, string orderId, CancellationToken cancellationToken);
    Task DeclineTrip(string userId, string orderId, CancellationToken cancellationToken);
    Task StartTrip(string userId, string orderId, CancellationToken cancellationToken);
    Task CompleteTrip(string userId, string orderId, CancellationToken cancellationToken);
    Task<IReadOnlyList<DriverEntity>> FindAvailable(DomainTaxi taxiType, DomainGeo? near, int limit, CancellationToken cancellationToken);
}

public sealed class DriverAppService : IDriverAppService
{
    private readonly IDriverRepository _drivers;
    private readonly IEventProducer _events;

    public DriverAppService(IDriverRepository drivers, IEventProducer events)
    {
        _drivers = drivers;
        _events = events;
    }

    public async Task<DriverEntity> Register(string userId, DomainTaxi taxiType, string licensePlate, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(userId, "user_id");
        Fields.NotEmpty(licensePlate, "license_plate");
        if (taxiType == DomainTaxi.Unspecified)
        {
            taxiType = DomainTaxi.Economy;
        }

        var now = DateTime.UtcNow;
        var created = await _drivers.Insert(new DriverEntity
        {
            Id = string.Empty,
            UserId = userId,
            TaxiType = taxiType,
            LicensePlate = licensePlate.Trim(),
            Status = DomainStatus.Offline,
            Location = null,
            CreatedAt = now,
            UpdatedAt = now
        }, cancellationToken);

        var payload = new DriverRegisteredEvent
        {
            UserId = created.UserId,
            DriverId = created.Id,
            TaxiType = (Contracts.Driver.V1.TaxiType)(int)created.TaxiType,
            OccurredAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow)
        };
        await _events.Publish(KafkaTopics.DriverRegistered, created.Id, payload.ToByteArray(), cancellationToken);
        return created;
    }

    public Task<DriverEntity> GetMe(string userId, CancellationToken cancellationToken) =>
        _drivers.GetByUserId(userId, cancellationToken);

    public Task<DriverEntity> UpdateMe(string userId, DomainTaxi taxiType, string licensePlate, DomainGeo? location, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(licensePlate, "license_plate");
        return _drivers.Update(userId, new DriverPatch
        {
            TaxiType = taxiType == DomainTaxi.Unspecified ? DomainTaxi.Economy : taxiType,
            LicensePlate = licensePlate.Trim(),
            Location = location
        }, cancellationToken);
    }

    public async Task<DriverEntity> SetStatus(string userId, DomainStatus status, CancellationToken cancellationToken)
    {
        if (status == DomainStatus.Unspecified)
        {
            throw AppException.Validation("status is required");
        }

        var current = await _drivers.GetByUserId(userId, cancellationToken);
        if (!EnumMaps.CanTransition(current.Status, status))
        {
            throw AppException.Conflict($"cannot change status {current.Status} → {status}");
        }

        return await _drivers.SetStatus(userId, status, cancellationToken);
    }

    public Task AcceptTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(orderId, "order_id");
        return SetTripStatus(userId, DomainStatus.Available, DomainStatus.OnTrip, cancellationToken);
    }

    public Task DeclineTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(orderId, "order_id");
        return Release(userId, cancellationToken);
    }

    public Task StartTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(orderId, "order_id");
        return EnsureOnTrip(userId, cancellationToken);
    }

    public Task CompleteTrip(string userId, string orderId, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(orderId, "order_id");
        return SetTripStatus(userId, DomainStatus.OnTrip, DomainStatus.Available, cancellationToken);
    }

    public Task<IReadOnlyList<DriverEntity>> FindAvailable(DomainTaxi taxiType, DomainGeo? near, int limit, CancellationToken cancellationToken) =>
        _drivers.FindAvailable(taxiType, near, limit <= 0 ? 10 : limit, cancellationToken);

    private async Task EnsureOnTrip(string userId, CancellationToken cancellationToken)
    {
        var current = await _drivers.GetByUserId(userId, cancellationToken);
        if (current.Status == DomainStatus.OnTrip)
        {
            return;
        }

        await SetTripStatus(userId, DomainStatus.Available, DomainStatus.OnTrip, cancellationToken);
    }

    private async Task Release(string userId, CancellationToken cancellationToken)
    {
        var current = await _drivers.GetByUserId(userId, cancellationToken);
        if (current.Status is DomainStatus.OnTrip or DomainStatus.Available)
        {
            if (current.Status != DomainStatus.Available)
            {
                await _drivers.SetStatus(userId, DomainStatus.Available, cancellationToken);
            }

            return;
        }

        throw AppException.Conflict($"cannot release driver from {current.Status}");
    }

    private async Task SetTripStatus(string userId, DomainStatus from, DomainStatus to, CancellationToken cancellationToken)
    {
        var current = await _drivers.GetByUserId(userId, cancellationToken);
        if (current.Status != from && current.Status != to)
        {
            throw AppException.Conflict($"cannot apply trip action from {current.Status}");
        }

        if (current.Status != to)
        {
            await _drivers.SetStatus(userId, to, cancellationToken);
        }
    }
}
