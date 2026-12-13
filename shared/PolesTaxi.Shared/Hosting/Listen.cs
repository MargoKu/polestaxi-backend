using System.Net;

namespace PolesTaxi.Shared.Hosting;

public static class Listen
{
    public static int Port(string? addr, int fallback)
    {
        if (string.IsNullOrWhiteSpace(addr))
        {
            return fallback;
        }

        var text = addr.Contains("://", StringComparison.Ordinal) ? addr : "http://" + addr;
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Port > 0 ? uri.Port : fallback;
    }

    public static string ToHttpUrl(string addr)
    {
        if (addr.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || addr.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return addr;
        }

        return "http://" + addr;
    }

    public static void DualPorts(Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions options, int httpPort, int grpcPort)
    {
        options.Listen(IPAddress.Any, httpPort, lo => lo.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1);
        options.Listen(IPAddress.Any, grpcPort, lo => lo.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2);
    }
}
