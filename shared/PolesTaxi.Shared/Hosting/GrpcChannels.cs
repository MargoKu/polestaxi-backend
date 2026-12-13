using System.Net;
using Grpc.Net.Client;

namespace PolesTaxi.Shared.Hosting;

public static class GrpcChannels
{
    public static GrpcChannel Insecure(string address)
    {
        var handler = new SocketsHttpHandler { EnableMultipleHttp2Connections = true };
        var http = new HttpClient(handler)
        {
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        return GrpcChannel.ForAddress(Listen.ToHttpUrl(address), new GrpcChannelOptions
        {
            HttpClient = http,
            DisposeHttpClient = true
        });
    }
}
