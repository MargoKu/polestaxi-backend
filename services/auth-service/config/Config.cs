namespace PolesTaxi.AuthService.Config;

public sealed class AppConfig
{
    public string RedisConnection { get; init; } = "127.0.0.1:16379";
    public TimeSpan AccessTtl { get; init; } = TimeSpan.FromMinutes(20);
    public TimeSpan RefreshTtl { get; init; } = TimeSpan.FromDays(14);
    public string JwtSecret { get; init; } = "dev-polestaxi-jwt-secret-key-32bytes!";
    public string HttpAddr { get; init; } = "http://0.0.0.0:8082";
    public string GrpcAddr { get; init; } = "http://0.0.0.0:9082";
    public string? UserGrpcAddr { get; init; } = "http://127.0.0.1:9081";

    public static AppConfig FromEnvironment()
    {
        return new AppConfig
        {
            RedisConnection = Environment.GetEnvironmentVariable("REDIS_CONNECTION") ?? "127.0.0.1:16379",
            AccessTtl = TimeSpan.FromSeconds(ParseInt("ACCESS_TTL_SECONDS", 1200)),
            RefreshTtl = TimeSpan.FromSeconds(ParseInt("REFRESH_TTL_SECONDS", 1_209_600)),
            JwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET") ?? "dev-polestaxi-jwt-secret-key-32bytes!",
            HttpAddr = Environment.GetEnvironmentVariable("HTTP_ADDR") ?? "http://0.0.0.0:8082",
            GrpcAddr = Environment.GetEnvironmentVariable("GRPC_ADDR") ?? "http://0.0.0.0:9082",
            UserGrpcAddr = EmptyToNull(Environment.GetEnvironmentVariable("USER_GRPC_ADDR")) ?? "http://127.0.0.1:9081"
        };
    }

    private static int ParseInt(string key, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(key), out var value) ? value : fallback;

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
