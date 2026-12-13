using FluentAssertions;
using PolesTaxi.AuthService.App.Db.Redis;
using PolesTaxi.AuthService.Gateway;
using PolesTaxi.AuthService.Repository.Redis;
using PolesTaxi.AuthService.Service;
using PolesTaxi.Shared.Types;
using Xunit;

namespace PolesTaxi.AuthService.Tests;

public sealed class AuthAppServiceTests : IClassFixture<RedisFixture>
{
    private readonly RedisFixture _fx;

    public AuthAppServiceTests(RedisFixture fx) => _fx = fx;

    [Fact]
    public async Task Login_refresh_validate_logout()
    {
        var client = await RedisClient.New(_fx.Container.GetConnectionString(), CancellationToken.None);
        var tokens = new AuthRedisRepository(client.Database);
        var users = new StubUsers();
        var svc = new AuthAppService(
            tokens,
            users,
            "dev-polestaxi-jwt-secret-key-32bytes!",
            TimeSpan.FromMinutes(20),
            TimeSpan.FromDays(14));

        var pair = await svc.Login("a@t.local", "password1", CancellationToken.None);
        pair.AccessToken.Should().NotBeNullOrEmpty();
        pair.RefreshToken.Should().NotBeNullOrEmpty();

        var principal = await svc.ValidateAccess(pair.AccessToken, CancellationToken.None);
        principal.UserId.Should().Be("u1");
        principal.Roles.Should().Contain(Role.User);

        var rotated = await svc.Refresh(pair.RefreshToken, CancellationToken.None);
        rotated.AccessToken.Should().NotBe(pair.AccessToken);

        var act = () => svc.ValidateAccess(pair.AccessToken, CancellationToken.None);
        await act.Should().ThrowAsync<PolesTaxi.Shared.Errors.AppException>();

        await svc.Logout(rotated.AccessToken, rotated.RefreshToken, CancellationToken.None);
        var afterLogout = () => svc.ValidateAccess(rotated.AccessToken, CancellationToken.None);
        await afterLogout.Should().ThrowAsync<PolesTaxi.Shared.Errors.AppException>();
    }

    private sealed class StubUsers : IUserGateway
    {
        public Task<UserPrincipal> VerifyCredentials(string login, string password, CancellationToken cancellationToken)
        {
            login.Should().Be("a@t.local");
            password.Should().Be("password1");
            return Task.FromResult(new UserPrincipal("u1", [Role.User]));
        }
    }
}
