using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PolesTaxi.AnalyticService.App.Db.ClickHouse;
using PolesTaxi.AnalyticService.Config;
using PolesTaxi.AnalyticService.Handler.Grpc;
using PolesTaxi.AnalyticService.Handler.Kafka;
using PolesTaxi.AnalyticService.Repository.ClickHouse;
using PolesTaxi.AnalyticService.Service;
using PolesTaxi.Shared.Hosting;

namespace PolesTaxi.AnalyticService.App;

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
            var store = await ClickHouseStore.New(config.ClickHouseConnection, cts.Token);
            var repo = new AnalyticClickHouseRepository(store.ConnectionString);
            Console.WriteLine("clickhouse ready");
            var service = new AnalyticAppService(repo);
            Task? consumer = null;
            if (config.KafkaBrokers is not null)
            {
                var kafka = new KafkaHandler(service, config.KafkaBrokers);
                consumer = Task.Run(async () =>
                {
                    try
                    {
                        await kafka.RunAsync(cts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"kafka consumer died: {ex}");
                    }
                }, cts.Token);
            }

            var builder = WebApplication.CreateBuilder(args);
            builder.WebHost.ConfigureKestrel(o => Listen.DualPorts(o, Listen.Port(config.HttpAddr, 8086), Listen.Port(config.GrpcAddr, 9086)));
            using var app = BuildApp(builder, service);
            Console.WriteLine($"analytic-service ready http={config.HttpAddr} grpc={config.GrpcAddr}");
            await app.RunAsync(cts.Token);
            if (consumer is not null)
            {
                try
                {
                    await consumer;
                }
                catch (OperationCanceledException)
                {
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"clickhouse init failed: {ex.Message}");
            return 1;
        }

        Console.WriteLine("shutdown");
        return 0;
    }

    public static WebApplication BuildApp(WebApplicationBuilder builder, IAnalyticAppService service)
    {
        builder.Services.AddPolesTaxiGrpc();
        builder.Services.AddSingleton(service);
        builder.Services.AddSingleton<AnalyticGrpcHandler>();
        var app = builder.Build();
        app.MapGrpcService<AnalyticGrpcHandler>();
        app.MapHealth();
        return app;
    }
}
