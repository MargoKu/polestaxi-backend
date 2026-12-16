using FluentAssertions;
using NSubstitute;
using PolesTaxi.DriverService.Entity.Service;
using PolesTaxi.DriverService.Repository;
using PolesTaxi.DriverService.Service;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using Xunit;

namespace PolesTaxi.DriverService.Tests;

public sealed class DriverTripTests
{
    [Fact]
    public async Task Accept_from_available_goes_on_trip()
    {
        var repo = Substitute.For<IDriverRepository>();
        repo.GetByUserId("d1", Arg.Any<CancellationToken>()).Returns(Driver("d1", DriverStatus.Available));
        repo.SetStatus("d1", DriverStatus.OnTrip, Arg.Any<CancellationToken>())
            .Returns(Driver("d1", DriverStatus.OnTrip));
        var service = new DriverAppService(repo, new NoopEventProducer());
        await service.AcceptTrip("d1", "ord1", CancellationToken.None);
        await repo.Received(1).SetStatus("d1", DriverStatus.OnTrip, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Decline_from_on_trip_goes_available()
    {
        var repo = Substitute.For<IDriverRepository>();
        repo.GetByUserId("d1", Arg.Any<CancellationToken>()).Returns(Driver("d1", DriverStatus.OnTrip));
        var service = new DriverAppService(repo, new NoopEventProducer());
        await service.DeclineTrip("d1", "ord1", CancellationToken.None);
        await repo.Received(1).SetStatus("d1", DriverStatus.Available, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Accept_from_offline_is_conflict()
    {
        var repo = Substitute.For<IDriverRepository>();
        repo.GetByUserId("d1", Arg.Any<CancellationToken>()).Returns(Driver("d1", DriverStatus.Offline));
        var service = new DriverAppService(repo, new NoopEventProducer());
        var act = () => service.AcceptTrip("d1", "ord1", CancellationToken.None);
        await act.Should().ThrowAsync<AppException>().Where(e => e.Code == ErrorCodes.Conflict);
    }

    private static Driver Driver(string userId, DriverStatus status) => new()
    {
        Id = "id",
        UserId = userId,
        TaxiType = TaxiType.Economy,
        LicensePlate = "A000AA",
        Status = status,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };
}
