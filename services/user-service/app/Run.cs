using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PolesTaxi.Contracts.Driver.V1;
using PolesTaxi.Contracts.Wallet.V1;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using PolesTaxi.UserService.App.Db.Mongo;
using PolesTaxi.UserService.Config;
using PolesTaxi.UserService.Entity.Service;
using PolesTaxi.UserService.Gateway;
using PolesTaxi.UserService.Gateway.Grpc;
using PolesTaxi.UserService.Handler.Grpc;
using PolesTaxi.UserService.Repository.Mongo;
using PolesTaxi.UserService.Service;

namespace PolesTaxi.UserService.App;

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

        MongoClient mongo;
        try
        {
            mongo = await MongoClient.New(config.MongoConnection, config.MongoDatabase, cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"mongo init failed: {ex.Message}");
            return 1;
        }

        var users = new UserMongoRepository(mongo.Users);
        Console.WriteLine("mongodb ready");

        if (config.Seed)
        {
            await SeedAdmin(users, cts.Token);
        }

        using var events = EventProducers.FromBrokers(config.KafkaBrokers);
        global::Grpc.Net.Client.GrpcChannel? driverChannel = null;
        global::Grpc.Net.Client.GrpcChannel? walletChannel = null;
        IDriverGateway drivers = new NoopDriverGateway();
        IWalletGateway wallets = new NoopWalletGateway();
        if (config.DriverGrpcAddr is not null)
        {
            driverChannel = GrpcChannels.Insecure(config.DriverGrpcAddr);
            drivers = new DriverGrpcGateway(new DriverService.DriverServiceClient(driverChannel));
        }

        if (config.WalletGrpcAddr is not null)
        {
            walletChannel = GrpcChannels.Insecure(config.WalletGrpcAddr);
            wallets = new WalletGrpcGateway(new WalletService.WalletServiceClient(walletChannel));
        }

        var service = new UserAppService(users, drivers, wallets, events);
        var builder = WebApplication.CreateBuilder(args);
        builder.WebHost.ConfigureKestrel(o => Listen.DualPorts(o, Listen.Port(config.HttpAddr, 8081), Listen.Port(config.GrpcAddr, 9081)));
        using var app = BuildApp(builder, service);
        Console.WriteLine($"user-service ready http={config.HttpAddr} grpc={config.GrpcAddr}");
        try
        {
            await app.RunAsync(cts.Token);
        }
        finally
        {
            driverChannel?.Dispose();
            walletChannel?.Dispose();
        }

        Console.WriteLine("shutdown");
        return 0;
    }

    public static WebApplication BuildApp(WebApplicationBuilder builder, IUserAppService service)
    {
        builder.Services.AddPolesTaxiGrpc();
        builder.Services.AddSingleton(service);
        builder.Services.AddSingleton<UserGrpcHandler>();
        var app = builder.Build();
        app.MapGrpcService<UserGrpcHandler>();
        app.MapHealth();
        return app;
    }

    private static async Task SeedAdmin(UserMongoRepository users, CancellationToken cancellationToken)
    {
        try
        {
            await users.GetByEmail("admin@polestaxi.local", cancellationToken);
            Console.WriteLine("seed: admin already exists");
        }
        catch (AppException ex) when (ex.Code == ErrorCodes.NotFound)
        {
            var now = DateTime.UtcNow;
            await users.Create(new User
            {
                Id = string.Empty,
                Name = "Admin",
                Phone = "+70000000000",
                Email = "admin@polestaxi.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!"),
                Roles = [Role.Admin],
                Rating = 0,
                RecentRatings = [],
                CreatedAt = now,
                UpdatedAt = now
            }, cancellationToken);
            Console.WriteLine("seed: admin created (admin@polestaxi.local / Admin123!)");
        }
    }
}
