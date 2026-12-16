using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using PolesTaxi.AuthService.Entity.Service;
using PolesTaxi.AuthService.Gateway;
using PolesTaxi.AuthService.Repository;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Types;
using PolesTaxi.Shared.Validation;

namespace PolesTaxi.AuthService.Service;

public sealed record TokenPair(string AccessToken, string RefreshToken, int AccessExpiresInSeconds, int RefreshExpiresInSeconds);

public sealed record Principal(string UserId, IReadOnlyList<Role> Roles);

public interface IAuthAppService
{
    Task<TokenPair> Login(string login, string password, CancellationToken cancellationToken);
    Task<TokenPair> Refresh(string refreshToken, CancellationToken cancellationToken);
    Task Logout(string accessToken, string refreshToken, CancellationToken cancellationToken);
    Task<Principal> ValidateAccess(string accessToken, CancellationToken cancellationToken);
}

public sealed class AuthAppService : IAuthAppService
{
    public const string Issuer = "polestaxi-auth";
    public const string Audience = "polestaxi";
    private const string TokenUse = "token_use";

    private readonly IAuthRepository _tokens;
    private readonly IUserGateway _users;
    private readonly string _secret;
    private readonly TimeSpan _accessTtl;
    private readonly TimeSpan _refreshTtl;
    private readonly JwtSecurityTokenHandler _jwt = new();

    public AuthAppService(IAuthRepository tokens, IUserGateway users, string secret, TimeSpan accessTtl, TimeSpan refreshTtl)
    {
        _tokens = tokens;
        _users = users;
        _secret = secret;
        _accessTtl = accessTtl;
        _refreshTtl = refreshTtl;
    }

    public async Task<TokenPair> Login(string login, string password, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(login, "login");
        Fields.NotEmpty(password, "password");
        var principal = await _users.VerifyCredentials(login, password, cancellationToken);
        return await Issue(principal.UserId, principal.Roles, cancellationToken);
    }

    public async Task<TokenPair> Refresh(string refreshToken, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(refreshToken, "refresh_token");
        var principal = ReadToken(refreshToken, "refresh");
        var stored = await _tokens.GetRefresh(principal.Jti, cancellationToken);
        if (stored is null)
        {
            throw AppException.Unauthorized("refresh token revoked");
        }

        await _tokens.DeleteRefresh(principal.Jti, cancellationToken);
        if (!string.IsNullOrEmpty(stored.Family))
        {
            await _tokens.DeleteAccess(stored.Family, cancellationToken);
        }

        return await Issue(stored.UserId, stored.Roles, cancellationToken);
    }

    public async Task Logout(string accessToken, string refreshToken, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            try
            {
                var access = ReadToken(accessToken, "access");
                await _tokens.DeleteAccess(access.Jti, cancellationToken);
            }
            catch (AppException)
            {
            }
        }

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            try
            {
                var refresh = ReadToken(refreshToken, "refresh");
                await _tokens.DeleteRefresh(refresh.Jti, cancellationToken);
            }
            catch (AppException)
            {
            }
        }
    }

    public async Task<Principal> ValidateAccess(string accessToken, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(accessToken, "access_token");
        var parsed = ReadToken(accessToken, "access");
        var stored = await _tokens.GetAccess(parsed.Jti, cancellationToken);
        if (stored is null)
        {
            throw AppException.Unauthorized("access token revoked");
        }

        return new Principal(stored.UserId, stored.Roles);
    }

    private async Task<TokenPair> Issue(string userId, IReadOnlyList<Role> roles, CancellationToken cancellationToken)
    {
        var accessJti = Guid.NewGuid().ToString("N");
        var refreshJti = Guid.NewGuid().ToString("N");
        var access = WriteToken(userId, roles, accessJti, "access", _accessTtl);
        var refresh = WriteToken(userId, roles, refreshJti, "refresh", _refreshTtl);
        var record = new TokenRecord { Jti = accessJti, UserId = userId, Roles = roles, Family = refreshJti };
        var refreshRecord = new TokenRecord { Jti = refreshJti, UserId = userId, Roles = roles, Family = accessJti };
        await _tokens.SetAccess(record, _accessTtl, cancellationToken);
        await _tokens.SetRefresh(refreshRecord, _refreshTtl, cancellationToken);
        return new TokenPair(access, refresh, (int)_accessTtl.TotalSeconds, (int)_refreshTtl.TotalSeconds);
    }

    private string WriteToken(string userId, IReadOnlyList<Role> roles, string jti, string use, TimeSpan ttl)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId),
            new(JwtRegisteredClaimNames.Jti, jti),
            new(TokenUse, use)
        };
        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role.ToWire()));
        }

        var creds = new SigningCredentials(Key(), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(Issuer, Audience, claims, expires: DateTime.UtcNow.Add(ttl), signingCredentials: creds);
        return _jwt.WriteToken(token);
    }

    private (string Jti, string UserId, IReadOnlyList<Role> Roles) ReadToken(string token, string expectedUse)
    {
        try
        {
            var principal = _jwt.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = Issuer,
                ValidateAudience = true,
                ValidAudience = Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = Key(),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            }, out _);

            var use = principal.FindFirst(TokenUse)?.Value;
            if (use != expectedUse)
            {
                throw AppException.Unauthorized("wrong token type");
            }

            var jti = principal.FindFirst(JwtRegisteredClaimNames.Jti)?.Value
                      ?? principal.FindFirst("jti")?.Value;
            var userId = principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
                         ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(jti) || string.IsNullOrEmpty(userId))
            {
                throw AppException.Unauthorized("invalid token");
            }

            var roles = principal.FindAll(ClaimTypes.Role)
                .Select(c => EnumMaps.RoleFromWire(c.Value))
                .Where(r => r != Role.Unspecified)
                .ToList();
            return (jti, userId, roles);
        }
        catch (AppException)
        {
            throw;
        }
        catch
        {
            throw AppException.Unauthorized("invalid or expired token");
        }
    }

    private SymmetricSecurityKey Key() => new(Encoding.UTF8.GetBytes(_secret));
}
