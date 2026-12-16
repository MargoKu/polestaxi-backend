using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.WalletService.App.Db.Pg;
using PolesTaxi.WalletService.App.Db.Redis;
using PolesTaxi.WalletService.Config;
using PolesTaxi.WalletService.Handler.Grpc;
using PolesTaxi.WalletService.Repository.Pg;
using PolesTaxi.WalletService.Repository.Redis;
using PolesTaxi.WalletService.Service;

namespace PolesTaxi.WalletService.App;

public static class Run
{
    public static async Task<int> ExecuteAsync(string[] args)
    {
        var config = AppConfig.FromEnvironment();
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        try
        {
            using var pg = PgClient.New(config.PostgresConnection);
            Console.WriteLine("postgres ready");
            using var redis = await RedisClient.New(config.RedisConnection, cts.Token);
            var cache = new TransactionRedisCache(redis.Database);
            var repo = new WalletPgRepository(pg.DataSource, cache);
            Console.WriteLine("redis ready");
            using var events = EventProducers.FromBrokers(config.KafkaBrokers);
            var service = new WalletAppService(repo, events, ParseBonus());
            var builder = WebApplication.CreateBuilder(args);
            builder.WebHost.ConfigureKestrel(o => Listen.DualPorts(o, Listen.Port(config.HttpAddr, 8085), Listen.Port(config.GrpcAddr, 9085)));
            using var app = BuildApp(builder, service);
            Console.WriteLine($"wallet-service ready http={config.HttpAddr} grpc={config.GrpcAddr}");
            await app.RunAsync(cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"wallet store init failed: {ex.Message}");
            return 1;
        }

        Console.WriteLine("shutdown");
        return 0;
    }

    public static WebApplication BuildApp(WebApplicationBuilder builder, IWalletAppService service)
    {
        builder.Services.AddPolesTaxiGrpc();
        builder.Services.AddSingleton(service);
        builder.Services.AddSingleton<WalletGrpcHandler>();
        var app = builder.Build();
        app.MapGrpcService<WalletGrpcHandler>();
        app.MapHealth();
        return app;
    }

    private static decimal ParseBonus() =>
        decimal.TryParse(Environment.GetEnvironmentVariable("WALLET_INITIAL_BALANCE"), out var bonus) ? bonus : 5000m;
}
