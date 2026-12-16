using Confluent.Kafka;

namespace PolesTaxi.Shared.Kafka;

public interface IEventProducer : IDisposable
{
    Task Publish(string topic, string key, byte[] payload, CancellationToken cancellationToken);
}

public sealed class NoopEventProducer : IEventProducer
{
    public Task Publish(string topic, string key, byte[] payload, CancellationToken cancellationToken)
    {
        Console.WriteLine($"kafka skipped topic={topic} key={key} bytes={payload.Length}");
        return Task.CompletedTask;
    }

    public void Dispose()
    {
    }
}

public sealed class KafkaEventProducer : IEventProducer
{
    private readonly IProducer<string, byte[]> _producer;

    public KafkaEventProducer(string brokers)
    {
        _producer = new ProducerBuilder<string, byte[]>(new ProducerConfig
        {
            BootstrapServers = brokers,
            Acks = Acks.Leader,
            MessageTimeoutMs = 15_000,
            SocketKeepaliveEnable = true
        }).Build();
    }

    public async Task Publish(string topic, string key, byte[] payload, CancellationToken cancellationToken)
    {
        try
        {
            await _producer.ProduceAsync(topic, new Message<string, byte[]> { Key = key, Value = payload }, cancellationToken);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"kafka produce failed topic={topic}: {ex.Message}");
        }
    }

    public void Dispose() => _producer.Dispose();
}

public static class EventProducers
{
    public static IEventProducer FromBrokers(string? brokers)
    {
        return string.IsNullOrWhiteSpace(brokers)
            ? new NoopEventProducer()
            : new KafkaEventProducer(brokers);
    }
}
