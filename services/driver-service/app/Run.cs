using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PolesTaxi.DriverService.App.Db.Mongo;
using PolesTaxi.DriverService.Config;
using PolesTaxi.DriverService.Handler.Grpc;
using PolesTaxi.DriverService.Repository.Mongo;
using PolesTaxi.DriverService.Service;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Kafka;

namespace PolesTaxi.DriverService.App;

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
            var mongo = await MongoClient.New(config.MongoConnection, config.MongoDatabase, cts.Token);
            var repo = new DriverMongoRepository(mongo.Drivers);
            Console.WriteLine("mongodb ready");
            using var events = EventProducers.FromBrokers(config.KafkaBrokers);
            var service = new DriverAppService(repo, events);
            var builder = WebApplication.CreateBuilder(args);
            builder.WebHost.ConfigureKestrel(o => Listen.DualPorts(o, Listen.Port(config.HttpAddr, 8083), Listen.Port(config.GrpcAddr, 9083)));
            using var app = BuildApp(builder, service);
            Console.WriteLine($"driver-service ready http={config.HttpAddr} grpc={config.GrpcAddr}");
            await app.RunAsync(cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"driver init failed: {ex.Message}");
            return 1;
        }

        Console.WriteLine("shutdown");
        return 0;
    }

    public static WebApplication BuildApp(WebApplicationBuilder builder, IDriverAppService service)
    {
        builder.Services.AddPolesTaxiGrpc();
        builder.Services.AddSingleton(service);
        builder.Services.AddSingleton<DriverGrpcHandler>();
        var app = builder.Build();
        app.MapGrpcService<DriverGrpcHandler>();
        app.MapHealth();
        return app;
    }
}
