using FluentAssertions;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using PolesTaxi.AnalyticService.Entity.Service;
using PolesTaxi.AnalyticService.Handler.Kafka;
using PolesTaxi.AnalyticService.Service;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.Shared.Consts;
using Xunit;
using ProtoOrderStatus = PolesTaxi.Contracts.Order.V1.OrderStatus;
using ProtoRole = PolesTaxi.Contracts.User.V1.Role;
using ProtoTaxi = PolesTaxi.Contracts.Driver.V1.TaxiType;

namespace PolesTaxi.AnalyticService.Tests;

public sealed class KafkaHandlerTests
{
    [Fact]
    public async Task Dispatch_completed_order_inserts_fact()
    {
        var sink = new Sink();
        var payload = new OrderStatusChangedEvent
        {
            OrderId = "o1",
            UserId = "u1",
            DriverId = "d1",
            ToStatus = ProtoOrderStatus.Completed,
            Price = 125.5,
            DistanceMeters = 1600,
            TaxiType = ProtoTaxi.Economy,
            OccurredAt = Timestamp.FromDateTime(DateTime.UtcNow)
        }.ToByteArray();

        await KafkaHandler.Dispatch(sink, KafkaTopics.OrderStatusChanged, payload, CancellationToken.None);

        sink.Orders.Should().ContainSingle();
        sink.Orders[0].OrderId.Should().Be("o1");
        sink.Orders[0].Price.Should().Be(125.5m);
    }

    [Fact]
    public async Task Dispatch_created_order_is_ignored()
    {
        var sink = new Sink();
        var payload = new OrderStatusChangedEvent
        {
            OrderId = "o1",
            ToStatus = ProtoOrderStatus.Created
        }.ToByteArray();

        await KafkaHandler.Dispatch(sink, KafkaTopics.OrderStatusChanged, payload, CancellationToken.None);

        sink.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Dispatch_user_and_rating_insert()
    {
        var sink = new Sink();
        await KafkaHandler.Dispatch(sink, KafkaTopics.UserRegistered, new UserRegisteredEvent
        {
            UserId = "u1",
            Role = ProtoRole.User,
            OccurredAt = Timestamp.FromDateTime(DateTime.UtcNow)
        }.ToByteArray(), CancellationToken.None);
        await KafkaHandler.Dispatch(sink, KafkaTopics.TripRated, new TripRatedEvent
        {
            OrderId = "o1",
            FromRole = ProtoRole.User,
            Score = 5,
            OccurredAt = Timestamp.FromDateTime(DateTime.UtcNow)
        }.ToByteArray(), CancellationToken.None);

        sink.Users.Should().ContainSingle(u => u.UserId == "u1");
        sink.Ratings.Should().ContainSingle(r => r.Score == 5 && r.FromRole == "User");
    }

    private sealed class Sink : IAnalyticAppService
    {
        public List<OrderCompletedFact> Orders { get; } = [];
        public List<UserRegisteredFact> Users { get; } = [];
        public List<TripRatedFact> Ratings { get; } = [];

        public Task<OrderStats> GetOrderStats(DateTime from, DateTime to, CancellationToken cancellationToken) =>
            Task.FromResult(new OrderStats());

        public Task<RatingStats> GetRatingStats(DateTime from, DateTime to, CancellationToken cancellationToken) =>
            Task.FromResult(new RatingStats());

        public Task<(OrderStats Orders, RatingStats Ratings)> GetDashboard(DateTime from, DateTime to, CancellationToken cancellationToken) =>
            Task.FromResult((new OrderStats(), new RatingStats()));

        public Task OnUserRegistered(UserRegisteredFact fact, CancellationToken cancellationToken)
        {
            Users.Add(fact);
            return Task.CompletedTask;
        }

        public Task OnOrderCompleted(OrderCompletedFact fact, CancellationToken cancellationToken)
        {
            Orders.Add(fact);
            return Task.CompletedTask;
        }

        public Task OnTripRated(TripRatedFact fact, CancellationToken cancellationToken)
        {
            Ratings.Add(fact);
            return Task.CompletedTask;
        }
    }
}
