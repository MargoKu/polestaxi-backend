using PolesTaxi.Shared.Types;

namespace PolesTaxi.AuthService.Gateway;

public sealed record UserPrincipal(string UserId, IReadOnlyList<Role> Roles);

public interface IUserGateway
{
    Task<UserPrincipal> VerifyCredentials(string login, string password, CancellationToken cancellationToken);
}

public interface IGateway
{
}

public sealed class Gateway : IGateway
{
}
