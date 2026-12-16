using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using PolesTaxi.UserService.Entity.Service;
using PolesTaxi.UserService.Gateway;
using PolesTaxi.UserService.Repository;
using PolesTaxi.UserService.Service;
using Xunit;

namespace PolesTaxi.UserService.Tests;

public sealed class UserRegisterTests
{
    [Fact]
    public async Task Register_fails_when_wallet_unavailable()
    {
        var users = Substitute.For<IUserRepository>();
        users.Create(Arg.Any<User>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var u = ci.Arg<User>();
            return new User
            {
                Id = "u1",
                Name = u.Name,
                Phone = u.Phone,
                Email = u.Email,
                PasswordHash = u.PasswordHash,
                Roles = u.Roles,
                Rating = 0,
                RecentRatings = [],
                CreatedAt = u.CreatedAt,
                UpdatedAt = u.UpdatedAt
            };
        });
        var wallets = Substitute.For<IWalletGateway>();
        wallets.CreateWallet("u1", Arg.Any<CancellationToken>()).ThrowsAsync(AppException.Internal("down"));
        var service = new UserAppService(users, Substitute.For<IDriverGateway>(), wallets, new NoopEventProducer());

        var act = () => service.Register("Ann", "+79990001122", "ann@t.local", "password1", Role.User, CancellationToken.None);
        await act.Should().ThrowAsync<AppException>();
        await users.Received(1).SoftDelete("u1", Arg.Any<CancellationToken>());
    }
}
