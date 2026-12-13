using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using PolesTaxi.AuthService.Service;
using PolesTaxi.Contracts.Auth.V1;
using PolesTaxi.Contracts.User.V1;

namespace PolesTaxi.AuthService.Handler.Grpc;

public sealed class AuthGrpcHandler : global::PolesTaxi.Contracts.Auth.V1.AuthService.AuthServiceBase
{
    private readonly IAuthAppService _service;

    public AuthGrpcHandler(IAuthAppService service)
    {
        _service = service;
    }

    public override async Task<TokenPairResponse> Login(LoginRequest request, ServerCallContext context)
    {
        var pair = await _service.Login(request.Login, request.Password, context.CancellationToken);
        return ToResponse(pair);
    }

    public override async Task<TokenPairResponse> Refresh(RefreshRequest request, ServerCallContext context)
    {
        var pair = await _service.Refresh(request.RefreshToken, context.CancellationToken);
        return ToResponse(pair);
    }

    public override async Task<Empty> Logout(LogoutRequest request, ServerCallContext context)
    {
        await _service.Logout(request.AccessToken, request.RefreshToken, context.CancellationToken);
        return new Empty();
    }

    public override async Task<ValidateTokenResponse> ValidateToken(ValidateTokenRequest request, ServerCallContext context)
    {
        var principal = await _service.ValidateAccess(request.AccessToken, context.CancellationToken);
        var response = new ValidateTokenResponse { UserId = principal.UserId };
        response.Roles.AddRange(principal.Roles.Select(r => (Role)(int)r));
        return response;
    }

    private static TokenPairResponse ToResponse(TokenPair pair) => new()
    {
        AccessToken = pair.AccessToken,
        RefreshToken = pair.RefreshToken,
        AccessExpiresInSeconds = pair.AccessExpiresInSeconds,
        RefreshExpiresInSeconds = pair.RefreshExpiresInSeconds
    };
}
