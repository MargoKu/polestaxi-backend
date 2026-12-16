using Confluent.Kafka;
using Confluent.Kafka.Admin;
using PolesTaxi.Shared.Consts;

namespace PolesTaxi.Shared.Kafka;

public static class KafkaAdmin
{
    public static async Task EnsureTopics(string brokers, IEnumerable<string>? topics, CancellationToken cancellationToken)
    {
        var names = (topics ?? KafkaTopics.All).Distinct(StringComparer.Ordinal).ToArray();
        if (names.Length == 0)
        {
            return;
        }

        using var admin = new AdminClientBuilder(new AdminClientConfig
        {
            BootstrapServers = brokers,
            SocketTimeoutMs = 10_000
        }).Build();

        var meta = admin.GetMetadata(TimeSpan.FromSeconds(10));
        var existing = meta.Topics.Select(t => t.Topic).ToHashSet(StringComparer.Ordinal);
        var missing = names.Where(t => !existing.Contains(t)).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await admin.CreateTopicsAsync(missing.Select(name => new TopicSpecification
            {
                Name = name,
                NumPartitions = 1,
                ReplicationFactor = 1
            }));
        }
        catch (CreateTopicsException ex) when (ex.Results.All(r =>
            r.Error.Code is ErrorCode.TopicAlreadyExists || !r.Error.IsError))
        {
        }
    }
}
