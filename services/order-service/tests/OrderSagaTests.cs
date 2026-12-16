using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using PolesTaxi.OrderService.Entity.Service;
using PolesTaxi.OrderService.Gateway;
using PolesTaxi.OrderService.Repository;
using PolesTaxi.OrderService.Service;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using Xunit;
using OrderEntity = PolesTaxi.OrderService.Entity.Service.Order;
using OrderLocation = PolesTaxi.OrderService.Entity.Service.Location;

namespace PolesTaxi.OrderService.Tests;

public sealed class OrderSagaTests
{
    private static OrderLocation A => new() { Latitude = 55.75, Longitude = 37.62, Address = "A" };
    private static OrderLocation B => new() { Latitude = 55.76, Longitude = 37.64, Address = "B" };

    [Fact]
    public async Task Create_debit_fail_does_not_index_order()
    {
        var repo = Substitute.For<IOrderRepository>();
        var wallets = Substitute.For<IWalletGateway>();
        wallets.Debit(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<decimal>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(AppException.Conflict("insufficient funds"));
        var service = new OrderAppService(repo, new NoopEventProducer(), wallets, Substitute.For<IDriverGateway>());

        var act = () => service.Create("u1", A, B, TaxiType.Economy, CancellationToken.None);
        await act.Should().ThrowAsync<AppException>().Where(e => e.Code == ErrorCodes.Conflict);
        await repo.DidNotReceive().Index(Arg.Any<OrderEntity>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_accept_start_complete()
    {
        var store = new MemoryOrders();
        var wallets = Substitute.For<IWalletGateway>();
        var drivers = Substitute.For<IDriverGateway>();
        drivers.GetByUserId("d1", Arg.Any<CancellationToken>()).Returns(new DriverInfo
        {
            Id = "drv",
            UserId = "d1",
            TaxiType = TaxiType.Economy,
            Status = DriverStatus.Available
        });
        var service = new OrderAppService(store, new NoopEventProducer(), wallets, drivers);
        var created = await service.Create("u1", A, B, TaxiType.Economy, CancellationToken.None);
        created.Status.Should().Be(OrderStatus.Created);

        var accepted = await service.Accept("d1", [Role.Driver], created.Id, CancellationToken.None);
        accepted.Status.Should().Be(OrderStatus.DriverAssigned);
        accepted.DriverId.Should().Be("d1");

        var started = await service.Start("d1", [Role.Driver], created.Id, CancellationToken.None);
        started.Status.Should().Be(OrderStatus.InProgress);

        var done = await service.Complete("d1", [Role.Driver], created.Id, CancellationToken.None);
        done.Status.Should().Be(OrderStatus.Completed);

        await wallets.Received(1).Debit("u1", created.Id, Arg.Any<decimal>(), Arg.Any<CancellationToken>());
        await drivers.Received(1).AcceptTrip("d1", created.Id, Arg.Any<CancellationToken>());
        await drivers.Received(1).CompleteTrip("d1", created.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancel_after_debit_refunds()
    {
        var store = new MemoryOrders();
        var wallets = Substitute.For<IWalletGateway>();
        var service = new OrderAppService(store, new NoopEventProducer(), wallets, Substitute.For<IDriverGateway>());
        var created = await service.Create("u1", A, B, TaxiType.Economy, CancellationToken.None);
        var cancelled = await service.Cancel("u1", [Role.User], created.Id, CancellationToken.None);
        cancelled.Status.Should().Be(OrderStatus.Cancelled);
        await wallets.Received(1).Refund("u1", created.Id, Arg.Any<decimal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Decline_returns_order_to_created()
    {
        var store = new MemoryOrders();
        var drivers = Substitute.For<IDriverGateway>();
        drivers.GetByUserId("d1", Arg.Any<CancellationToken>()).Returns(new DriverInfo
        {
            Id = "drv",
            UserId = "d1",
            TaxiType = TaxiType.Economy,
            Status = DriverStatus.Available
        });
        var service = new OrderAppService(store, new NoopEventProducer(), Substitute.For<IWalletGateway>(), drivers);
        var created = await service.Create("u1", A, B, TaxiType.Economy, CancellationToken.None);
        await service.Accept("d1", [Role.Driver], created.Id, CancellationToken.None);
        var declined = await service.Decline("d1", [Role.Driver], created.Id, CancellationToken.None);
        declined.Status.Should().Be(OrderStatus.Created);
        declined.DriverId.Should().BeNull();
        await drivers.Received(1).DeclineTrip("d1", created.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Illegal_complete_from_created_is_conflict()
    {
        var store = new MemoryOrders();
        var service = new OrderAppService(store, new NoopEventProducer(), Substitute.For<IWalletGateway>(), Substitute.For<IDriverGateway>());
        var created = await service.Create("u1", A, B, TaxiType.Economy, CancellationToken.None);
        var act = () => service.Complete("d1", [Role.Driver], created.Id, CancellationToken.None);
        await act.Should().ThrowAsync<AppException>().Where(e => e.Code == ErrorCodes.Conflict);
    }

    [Fact]
    public async Task Rate_before_completed_is_conflict()
    {
        var store = new MemoryOrders();
        var service = new OrderAppService(store, new NoopEventProducer(), Substitute.For<IWalletGateway>(), Substitute.For<IDriverGateway>());
        var created = await service.Create("u1", A, B, TaxiType.Economy, CancellationToken.None);
        var act = () => service.Rate("u1", [Role.User], created.Id, 5, null, CancellationToken.None);
        await act.Should().ThrowAsync<AppException>().Where(e => e.Code == ErrorCodes.Conflict);
    }

    private sealed class MemoryOrders : IOrderRepository
    {
        private readonly Dictionary<string, OrderEntity> _items = new();

        public Task<OrderEntity> Index(OrderEntity order, CancellationToken cancellationToken)
        {
            var stored = order.Id == string.Empty
                ? Clone(order, Guid.NewGuid().ToString("N"))
                : order;
            _items[stored.Id] = stored;
            return Task.FromResult(stored);
        }

        public Task<OrderEntity> GetById(string id, CancellationToken cancellationToken)
        {
            if (!_items.TryGetValue(id, out var order))
            {
                throw AppException.NotFound("order not found");
            }

            return Task.FromResult(order);
        }

        public Task<IReadOnlyList<OrderEntity>> Search(OrderSearch query, CancellationToken cancellationToken)
        {
            IEnumerable<OrderEntity> q = _items.Values;
            if (query.UserId is not null)
            {
                q = q.Where(o => o.UserId == query.UserId);
            }

            if (query.DriverId is not null)
            {
                q = q.Where(o => o.DriverId == query.DriverId);
            }

            if (query.Status is { } status)
            {
                q = q.Where(o => o.Status == status);
            }

            return Task.FromResult<IReadOnlyList<OrderEntity>>(q.Take(query.PageSize <= 0 ? 20 : query.PageSize).ToList());
        }

        public Task<OrderEntity> Update(OrderEntity order, CancellationToken cancellationToken)
        {
            _items[order.Id] = order;
            return Task.FromResult(order);
        }

        private static OrderEntity Clone(OrderEntity order, string id) => new()
        {
            Id = id,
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
            CreatedAt = order.CreatedAt
        };
    }
}
