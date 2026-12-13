using Grpc.Core;
using PolesTaxi.Contracts.User.V1;
using PolesTaxi.Shared.Errors;

namespace PolesTaxi.AuthService.Gateway.Grpc;

public sealed class UserGrpcGateway : IUserGateway
{
    private readonly UserService.UserServiceClient _client;

    public UserGrpcGateway(UserService.UserServiceClient client)
    {
        _client = client;
    }

    public async Task<UserPrincipal> VerifyCredentials(string login, string password, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.VerifyCredentialsAsync(new VerifyCredentialsRequest
            {
                Login = login,
                Password = password
            }, cancellationToken: cancellationToken);
            return new UserPrincipal(
                response.UserId,
                response.Roles.Select(r => (Shared.Types.Role)(int)r).Where(r => r != Shared.Types.Role.Unspecified).ToList());
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.Unauthenticated or StatusCode.NotFound)
        {
            throw AppException.Unauthorized("invalid credentials");
        }
    }
}
