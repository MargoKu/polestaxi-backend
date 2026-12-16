using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.UserService.App;
using PolesTaxi.UserService.App.Db.Mongo;
using PolesTaxi.UserService.Gateway;
using PolesTaxi.UserService.Repository.Mongo;
using PolesTaxi.UserService.Service;
using Xunit;

namespace PolesTaxi.UserService.Tests;

public sealed class UserHttpTests : IClassFixture<MongoFixture>
{
    private readonly MongoFixture _fx;

    public UserHttpTests(MongoFixture fx) => _fx = fx;

    [Fact]
    public async Task Register_then_get_me()
    {
        var mongo = await MongoClient.New(_fx.ConnectionString, "users_http", CancellationToken.None);
        var repo = new UserMongoRepository(mongo.Users);
        var service = new UserAppService(repo, new NoopDriverGateway(), new NoopWalletGateway(), new NoopEventProducer());
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        await using var app = Run.BuildApp(builder, service);
        await app.StartAsync();
        var client = app.GetTestClient();

        var register = await client.PostAsJsonAsync("/v1/users/register", new
        {
            name = "Ann",
            phone = "+79990001122",
            email = "ann@t.local",
            password = "password1",
            role = "ROLE_USER"
        });
        register.StatusCode.Should().Be(HttpStatusCode.OK);
        await using var body = await register.Content.ReadAsStreamAsync();
        var json = await JsonDocument.ParseAsync(body);
        var id = json.RootElement.GetProperty("id").GetString();
        id.Should().NotBeNullOrEmpty();

        var me = new HttpRequestMessage(HttpMethod.Get, "/v1/users/me");
        me.Headers.TryAddWithoutValidation("x-user-id", id);
        var meRes = await client.SendAsync(me);
        meRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var meJson = JsonDocument.Parse(await meRes.Content.ReadAsStringAsync());
        meJson.RootElement.GetProperty("email").GetString().Should().Be("ann@t.local");
    }
}
