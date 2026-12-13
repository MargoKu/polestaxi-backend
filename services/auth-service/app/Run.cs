using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using PolesTaxi.AuthService.App.Db.Redis;
using PolesTaxi.AuthService.Config;
using PolesTaxi.AuthService.Gateway;
using PolesTaxi.AuthService.Gateway.Grpc;
using PolesTaxi.AuthService.Handler.Grpc;
using PolesTaxi.AuthService.Repository.Redis;
using PolesTaxi.AuthService.Service;
using PolesTaxi.Contracts.User.V1;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Types;

namespace PolesTaxi.AuthService.App;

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

        RedisClient redis;
        try
        {
            redis = await RedisClient.New(config.RedisConnection, cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"redis init failed: {ex.Message}");
            return 1;
        }

        using (redis)
        {
            var tokens = new AuthRedisRepository(redis.Database);
            Console.WriteLine("redis ready");

            global::Grpc.Net.Client.GrpcChannel? userChannel = null;
            IUserGateway users = new MissingUserGateway();
            if (config.UserGrpcAddr is not null)
            {
                userChannel = GrpcChannels.Insecure(config.UserGrpcAddr);
                users = new UserGrpcGateway(new UserService.UserServiceClient(userChannel));
            }

            var service = new AuthAppService(tokens, users, config.JwtSecret, config.AccessTtl, config.RefreshTtl);
            var builder = WebApplication.CreateBuilder(args);
            builder.WebHost.ConfigureKestrel(o => Listen.DualPorts(o, Listen.Port(config.HttpAddr, 8082), Listen.Port(config.GrpcAddr, 9082)));
            using var app = BuildApp(builder, service);
            Console.WriteLine($"auth-service ready http={config.HttpAddr} grpc={config.GrpcAddr}");
            try
            {
                await app.RunAsync(cts.Token);
            }
            finally
            {
                userChannel?.Dispose();
            }
        }

        Console.WriteLine("shutdown");
        return 0;
    }

    public static WebApplication BuildApp(WebApplicationBuilder builder, IAuthAppService service)
    {
        builder.Services.AddPolesTaxiGrpc();
        builder.Services.AddSingleton(service);
        builder.Services.AddSingleton<AuthGrpcHandler>();
        var app = builder.Build();
        app.MapGrpcService<AuthGrpcHandler>();
        app.MapHealth();
        return app;
    }

    private sealed class MissingUserGateway : IUserGateway
    {
        public Task<UserPrincipal> VerifyCredentials(string login, string password, CancellationToken cancellationToken) =>
            throw AppException.Internal("USER_GRPC_ADDR is not set");
    }
}
