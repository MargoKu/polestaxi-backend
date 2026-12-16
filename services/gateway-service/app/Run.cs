using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PolesTaxi.Contracts.Auth.V1;
using PolesTaxi.GatewayService.Config;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.Shared.Types;
using Yarp.ReverseProxy.Configuration;

namespace PolesTaxi.GatewayService.App;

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

        global::Grpc.Net.Client.GrpcChannel? authChannel = null;
        AuthService.AuthServiceClient? auth = null;
        if (config.AuthGrpcAddr is not null)
        {
            authChannel = GrpcChannels.Insecure(config.AuthGrpcAddr);
            auth = new AuthService.AuthServiceClient(authChannel);
        }

        var builder = WebApplication.CreateBuilder(args);
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.ListenAnyIP(Listen.Port(config.HttpAddr, 8080));
        });
        builder.Services.AddReverseProxy().LoadFromMemory(Routes(config), Clusters(config));
        var app = builder.Build();
        app.MapHealth();
        app.Use(async (ctx, next) =>
        {
            if (!IsAnonymous(ctx.Request.Path))
            {
                var header = ctx.Request.Headers.Authorization.ToString();
                if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || auth is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await ctx.Response.WriteAsync("unauthorized");
                    return;
                }

                var token = header["Bearer ".Length..].Trim();
                try
                {
                    var res = await auth.ValidateTokenAsync(new ValidateTokenRequest { AccessToken = token }, cancellationToken: ctx.RequestAborted);
                    ctx.Request.Headers[CallContext.UserIdHeader] = res.UserId;
                    ctx.Request.Headers[CallContext.UserRolesHeader] = string.Join(',', res.Roles.Select(r => ((Role)(int)r).ToWire()));
                    var roles = res.Roles.Select(r => (Role)(int)r).ToList();
                    if (!Rbac.Allowed(ctx.Request.Method, ctx.Request.Path, roles))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await ctx.Response.WriteAsJsonAsync(new PolesTaxi.Shared.Errors.ErrorBody("FORBIDDEN", "role not allowed"));
                        return;
                    }
                }
                catch
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await ctx.Response.WriteAsync("unauthorized");
                    return;
                }
            }

            await next();
        });
        app.MapReverseProxy();
        Console.WriteLine($"gateway ready http={config.HttpAddr}");
        try
        {
            await app.RunAsync(cts.Token);
        }
        finally
        {
            authChannel?.Dispose();
        }

        Console.WriteLine("shutdown");
        return 0;
    }

    private static bool IsAnonymous(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.StartsWith("/v1/auth/login", StringComparison.OrdinalIgnoreCase)
               || value.StartsWith("/v1/auth/refresh", StringComparison.OrdinalIgnoreCase)
               || value.StartsWith("/v1/users/register", StringComparison.OrdinalIgnoreCase)
               || value.Equals("/healthz", StringComparison.OrdinalIgnoreCase);
    }

    private static RouteConfig[] Routes(AppConfig config) =>
    [
        Route("auth", "/v1/auth/{**catch-all}", "auth"),
        Route("users", "/v1/users/{**catch-all}", "user"),
        Route("drivers", "/v1/drivers/{**catch-all}", "driver"),
        Route("orders", "/v1/orders/{**catch-all}", "order"),
        Route("graphql", "/graphql/{**catch-all}", "order"),
        Route("wallets", "/v1/wallets/{**catch-all}", "wallet"),
        Route("analytics", "/v1/analytics/{**catch-all}", "analytic")
    ];

    private static RouteConfig Route(string id, string path, string cluster) => new()
    {
        RouteId = id,
        ClusterId = cluster,
        Match = new RouteMatch { Path = path }
    };

    private static ClusterConfig[] Clusters(AppConfig config) =>
    [
        Cluster("auth", config.AuthHttp),
        Cluster("user", config.UserHttp),
        Cluster("driver", config.DriverHttp),
        Cluster("order", config.OrderHttp),
        Cluster("wallet", config.WalletHttp),
        Cluster("analytic", config.AnalyticHttp)
    ];

    private static ClusterConfig Cluster(string id, string address) => new()
    {
        ClusterId = id,
        Destinations = new Dictionary<string, DestinationConfig>(StringComparer.OrdinalIgnoreCase)
        {
            ["d1"] = new() { Address = address }
        }
    };
}
