using Confluent.Kafka;
using PolesTaxi.AnalyticService.Entity.Service;
using PolesTaxi.AnalyticService.Service;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.Contracts.Order.V1;
using PolesTaxi.Shared.Consts;
using PolesTaxi.Shared.Types;

namespace PolesTaxi.AnalyticService.Handler.Kafka;

public sealed class KafkaHandler
{
    private readonly IAnalyticAppService _service;
    private readonly string _brokers;

    public KafkaHandler(IAnalyticAppService service, string brokers)
    {
        _service = service;
        _brokers = brokers;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _brokers,
            GroupId = "analytic-service",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = true
        };
        using var consumer = new ConsumerBuilder<string, byte[]>(config).Build();
        consumer.Subscribe([
            KafkaTopics.UserRegistered,
            KafkaTopics.OrderStatusChanged,
            KafkaTopics.TripRated
        ]);
        Console.WriteLine("kafka consumer subscribed");
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                ConsumeResult<string, byte[]> cr;
                try
                {
                    cr = consumer.Consume(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (cr?.Message?.Value is null)
                {
                    continue;
                }

                try
                {
                    await Handle(cr.Topic, cr.Message.Value, cancellationToken);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"kafka handle failed topic={cr.Topic}: {ex.Message}");
                }
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private Task Handle(string topic, byte[] payload, CancellationToken cancellationToken) => topic switch
    {
        KafkaTopics.UserRegistered => UserRegistered(payload, cancellationToken),
        KafkaTopics.OrderStatusChanged => HandleOrderChanged(payload, cancellationToken),
        KafkaTopics.TripRated => TripRated(payload, cancellationToken),
        _ => Task.CompletedTask
    };

    private Task UserRegistered(byte[] payload, CancellationToken cancellationToken)
    {
        var ev = UserRegisteredEvent.Parser.ParseFrom(payload);
        return _service.OnUserRegistered(new UserRegisteredFact
        {
            UserId = ev.UserId,
            Role = (Role)(int)ev.Role,
            EventTime = ev.OccurredAt?.ToDateTime() ?? DateTime.UtcNow
        }, cancellationToken);
    }

    private Task HandleOrderChanged(byte[] payload, CancellationToken cancellationToken)
    {
        var ev = OrderStatusChangedEvent.Parser.ParseFrom(payload);
        if (ev.ToStatus != Contracts.Order.V1.OrderStatus.Completed)
        {
            return Task.CompletedTask;
        }

        return _service.OnOrderCompleted(new OrderCompletedFact
        {
            OrderId = ev.OrderId,
            UserId = ev.UserId,
            DriverId = string.IsNullOrEmpty(ev.DriverId) ? null : ev.DriverId,
            TaxiType = TaxiType.Economy,
            Price = 0,
            DistanceMeters = 0,
            EventTime = ev.OccurredAt?.ToDateTime() ?? DateTime.UtcNow
        }, cancellationToken);
    }

    private Task TripRated(byte[] payload, CancellationToken cancellationToken)
    {
        var ev = TripRatedEvent.Parser.ParseFrom(payload);
        return _service.OnTripRated(new TripRatedFact
        {
            OrderId = ev.OrderId,
            FromRole = ((Role)(int)ev.FromRole).ToWire(),
            Score = ev.Score,
            EventTime = ev.OccurredAt?.ToDateTime() ?? DateTime.UtcNow
        }, cancellationToken);
    }
}
