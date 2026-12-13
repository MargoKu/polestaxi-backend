namespace PolesTaxi.UserService.Config;

public sealed class AppConfig
{
    public string MongoConnection { get; init; } = "mongodb://127.0.0.1:27018";
    public string MongoDatabase { get; init; } = "polestaxi_users";
    public bool Seed { get; init; }
    public string HttpAddr { get; init; } = "http://0.0.0.0:8081";
    public string GrpcAddr { get; init; } = "http://0.0.0.0:9081";
    public string? DriverGrpcAddr { get; init; } = "http://127.0.0.1:9083";
    public string? WalletGrpcAddr { get; init; } = "http://127.0.0.1:9085";
    public string? KafkaBrokers { get; init; }

    public static AppConfig FromEnvironment()
    {
        return new AppConfig
        {
            MongoConnection = Environment.GetEnvironmentVariable("MONGO_CONNECTION") ?? "mongodb://127.0.0.1:27018",
            MongoDatabase = Environment.GetEnvironmentVariable("MONGO_USER_DATABASE") ?? "polestaxi_users",
            Seed = string.Equals(Environment.GetEnvironmentVariable("SEED"), "true", StringComparison.OrdinalIgnoreCase),
            HttpAddr = Environment.GetEnvironmentVariable("HTTP_ADDR") ?? "http://0.0.0.0:8081",
            GrpcAddr = Environment.GetEnvironmentVariable("GRPC_ADDR") ?? "http://0.0.0.0:9081",
            DriverGrpcAddr = EmptyToNull(Environment.GetEnvironmentVariable("DRIVER_GRPC_ADDR")) ?? "http://127.0.0.1:9083",
            WalletGrpcAddr = EmptyToNull(Environment.GetEnvironmentVariable("WALLET_GRPC_ADDR")) ?? "http://127.0.0.1:9085",
            KafkaBrokers = EmptyToNull(Environment.GetEnvironmentVariable("KAFKA_BROKERS"))
        };
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
