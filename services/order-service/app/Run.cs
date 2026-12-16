using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PolesTaxi.Contracts.Driver.V1;
using PolesTaxi.Contracts.Wallet.V1;
using PolesTaxi.OrderService.App.Db.Elastic;
using PolesTaxi.OrderService.App.Db.Redis;
using PolesTaxi.OrderService.Config;
using PolesTaxi.OrderService.Gateway;
using PolesTaxi.OrderService.Gateway.Grpc;
using PolesTaxi.OrderService.Handler.Graphql;
using PolesTaxi.OrderService.Handler.Grpc;
using PolesTaxi.OrderService.Repository.Elastic;
using PolesTaxi.OrderService.Repository.Redis;
using PolesTaxi.OrderService.Service;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Kafka;

namespace PolesTaxi.OrderService.App;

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

        global::Grpc.Net.Client.GrpcChannel? driverChannel = null;
        global::Grpc.Net.Client.GrpcChannel? walletChannel = null;
        try
        {
            var elastic = await ElasticStore.New(config.ElasticsearchUri, config.IndexName, cts.Token);
            Console.WriteLine("elasticsearch ready");
            using var redis = await RedisClient.New(config.RedisConnection, cts.Token);
            var cache = new OrderRedisCache(redis.Database, TimeSpan.FromMinutes(10));
            var repo = new OrderElasticRepository(elastic.Client, elastic.IndexName, cache);
            Console.WriteLine("redis ready");
            using var events = EventProducers.FromBrokers(config.KafkaBrokers);
            IDriverGateway? drivers = null;
            IWalletGateway? wallets = null;
            if (!string.IsNullOrWhiteSpace(config.DriverGrpcAddr))
            {
                driverChannel = GrpcChannels.Insecure(config.DriverGrpcAddr);
                drivers = new DriverGrpcGateway(new DriverService.DriverServiceClient(driverChannel));
            }

            if (!string.IsNullOrWhiteSpace(config.WalletGrpcAddr))
            {
                walletChannel = GrpcChannels.Insecure(config.WalletGrpcAddr);
                wallets = new WalletGrpcGateway(new WalletService.WalletServiceClient(walletChannel));
            }

            var service = new OrderAppService(repo, events, wallets, drivers, PricingConfig.FromEnvironment());
            var builder = WebApplication.CreateBuilder(args);
            builder.WebHost.ConfigureKestrel(o => Listen.DualPorts(o, Listen.Port(config.HttpAddr, 8084), Listen.Port(config.GrpcAddr, 9084)));
            using var app = BuildApp(builder, service);
            Console.WriteLine($"order-service ready http={config.HttpAddr} grpc={config.GrpcAddr} graphql=/graphql");
            await app.RunAsync(cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"order store init failed: {ex.Message}");
            return 1;
        }
        finally
        {
            driverChannel?.Dispose();
            walletChannel?.Dispose();
        }

        Console.WriteLine("shutdown");
        return 0;
    }

    public static WebApplication BuildApp(WebApplicationBuilder builder, IOrderAppService service)
    {
        builder.Services.AddPolesTaxiGrpc();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(service);
        builder.Services.AddSingleton<OrderGrpcHandler>();
        builder.Services
            .AddGraphQLServer()
            .AddQueryType<OrderQueries>()
            .AddMutationType<OrderMutations>();
        var app = builder.Build();
        app.MapGrpcService<OrderGrpcHandler>();
        app.MapGraphQL("/graphql");
        app.MapHealth();
        return app;
    }
}
