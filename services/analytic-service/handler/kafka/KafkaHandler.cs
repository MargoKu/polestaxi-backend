using Confluent.Kafka;
using PolesTaxi.AnalyticService.Entity.Service;
using PolesTaxi.AnalyticService.Service;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.Shared.Consts;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using ProtoOrderStatus = PolesTaxi.Contracts.Order.V1.OrderStatus;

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
        try
        {
            await KafkaAdmin.EnsureTopics(_brokers, KafkaTopics.All, cancellationToken);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"kafka ensure topics failed: {ex.Message}");
        }

        var config = new ConsumerConfig
        {
            BootstrapServers = _brokers,
            GroupId = "analytic-service",
            ClientId = "analytic-service",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = true,
            AllowAutoCreateTopics = true,
            TopicMetadataRefreshIntervalMs = 5_000,
            SocketKeepaliveEnable = true,
            SessionTimeoutMs = 45_000
        };
        using var consumer = new ConsumerBuilder<string, byte[]>(config)
            .SetErrorHandler((_, e) => Console.Error.WriteLine($"kafka consumer error: {e.Reason}"))
            .SetPartitionsAssignedHandler((_, parts) =>
                Console.WriteLine($"kafka partitions assigned: {string.Join(",", parts.Select(p => $"{p.Topic}:{p.Partition}"))}"))
            .Build();
        consumer.Subscribe([
            KafkaTopics.UserRegistered,
            KafkaTopics.OrderStatusChanged,
            KafkaTopics.TripRated
        ]);
        Console.WriteLine($"kafka consumer subscribed brokers={_brokers}");
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                ConsumeResult<string, byte[]>? cr;
                try
                {
                    // Consume(CancellationToken) on Windows + librdkafka can wait on the
                    // token and never poll, so the group never joins. Timed poll does.
                    cr = consumer.Consume(TimeSpan.FromMilliseconds(250));
                }
                catch (ConsumeException ex)
                {
                    Console.Error.WriteLine($"kafka consume failed: {ex.Error.Reason}");
                    continue;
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
                    await Dispatch(_service, cr.Topic, cr.Message.Value, cancellationToken);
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

    public static Task Dispatch(IAnalyticAppService service, string topic, byte[] payload, CancellationToken cancellationToken) => topic switch
    {
        KafkaTopics.UserRegistered => UserRegistered(service, payload, cancellationToken),
        KafkaTopics.OrderStatusChanged => HandleOrderChanged(service, payload, cancellationToken),
        KafkaTopics.TripRated => TripRated(service, payload, cancellationToken),
        _ => Task.CompletedTask
    };

    private static Task UserRegistered(IAnalyticAppService service, byte[] payload, CancellationToken cancellationToken)
    {
        var ev = UserRegisteredEvent.Parser.ParseFrom(payload);
        return service.OnUserRegistered(new UserRegisteredFact
        {
            UserId = ev.UserId,
            Role = (Role)(int)ev.Role,
            EventTime = ev.OccurredAt?.ToDateTime() ?? DateTime.UtcNow
        }, cancellationToken);
    }

    private static Task HandleOrderChanged(IAnalyticAppService service, byte[] payload, CancellationToken cancellationToken)
    {
        var ev = OrderStatusChangedEvent.Parser.ParseFrom(payload);
        if (ev.ToStatus != ProtoOrderStatus.Completed)
        {
            return Task.CompletedTask;
        }

        return service.OnOrderCompleted(new OrderCompletedFact
        {
            OrderId = ev.OrderId,
            UserId = ev.UserId,
            DriverId = string.IsNullOrEmpty(ev.DriverId) ? null : ev.DriverId,
            TaxiType = (TaxiType)(int)ev.TaxiType,
            Price = (decimal)ev.Price,
            DistanceMeters = ev.DistanceMeters,
            EventTime = ev.OccurredAt?.ToDateTime() ?? DateTime.UtcNow
        }, cancellationToken);
    }

    private static Task TripRated(IAnalyticAppService service, byte[] payload, CancellationToken cancellationToken)
    {
        var ev = TripRatedEvent.Parser.ParseFrom(payload);
        return service.OnTripRated(new TripRatedFact
        {
            OrderId = ev.OrderId,
            FromRole = ((Role)(int)ev.FromRole).ToWire(),
            Score = ev.Score,
            EventTime = ev.OccurredAt?.ToDateTime() ?? DateTime.UtcNow
        }, cancellationToken);
    }
}
