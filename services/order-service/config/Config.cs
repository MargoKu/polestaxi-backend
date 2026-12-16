using PolesTaxi.Shared.Consts;

namespace PolesTaxi.OrderService.Config;

public sealed class AppConfig
{
    public string ElasticsearchUri { get; init; } = "http://127.0.0.1:9200";
    public string IndexName { get; init; } = "orders";
    public string RedisConnection { get; init; } = "127.0.0.1:16379";
    public string HttpAddr { get; init; } = "http://0.0.0.0:8084";
    public string GrpcAddr { get; init; } = "http://0.0.0.0:9084";
    public string? KafkaBrokers { get; init; }
    public string? DriverGrpcAddr { get; init; } = "http://127.0.0.1:9083";
    public string? WalletGrpcAddr { get; init; } = "http://127.0.0.1:9085";

    public static AppConfig FromEnvironment() => new()
    {
        ElasticsearchUri = Environment.GetEnvironmentVariable("ELASTICSEARCH_URI") ?? "http://127.0.0.1:9200",
        IndexName = Environment.GetEnvironmentVariable("ELASTICSEARCH_INDEX") ?? "orders",
        RedisConnection = Environment.GetEnvironmentVariable("REDIS_CONNECTION") ?? "127.0.0.1:16379",
        HttpAddr = Environment.GetEnvironmentVariable("HTTP_ADDR") ?? "http://0.0.0.0:8084",
        GrpcAddr = Environment.GetEnvironmentVariable("GRPC_ADDR") ?? "http://0.0.0.0:9084",
        KafkaBrokers = KafkaTopics.BrokersFromEnv(),
        DriverGrpcAddr = EmptyToNull(Environment.GetEnvironmentVariable("DRIVER_GRPC_ADDR")) ?? "http://127.0.0.1:9083",
        WalletGrpcAddr = EmptyToNull(Environment.GetEnvironmentVariable("WALLET_GRPC_ADDR")) ?? "http://127.0.0.1:9085"
    };

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
