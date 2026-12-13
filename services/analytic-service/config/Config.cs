namespace PolesTaxi.AnalyticService.Config;

public sealed class AppConfig
{
    public string ClickHouseConnection { get; init; } = "Host=127.0.0.1;Port=8123;Database=default";
    public string HttpAddr { get; init; } = "http://0.0.0.0:8086";
    public string GrpcAddr { get; init; } = "http://0.0.0.0:9086";
    public string? KafkaBrokers { get; init; }

    public static AppConfig FromEnvironment() => new()
    {
        ClickHouseConnection = Environment.GetEnvironmentVariable("CLICKHOUSE_CONNECTION")
            ?? "Host=127.0.0.1;Port=8123;Database=default",
        HttpAddr = Environment.GetEnvironmentVariable("HTTP_ADDR") ?? "http://0.0.0.0:8086",
        GrpcAddr = Environment.GetEnvironmentVariable("GRPC_ADDR") ?? "http://0.0.0.0:9086",
        KafkaBrokers = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("KAFKA_BROKERS"))
            ? null
            : Environment.GetEnvironmentVariable("KAFKA_BROKERS")
    };
}
