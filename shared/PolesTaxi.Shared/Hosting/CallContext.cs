using Grpc.Core;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Types;

namespace PolesTaxi.Shared.Hosting;

public static class CallContext
{
    public const string UserIdHeader = "x-user-id";
    public const string UserRolesHeader = "x-user-roles";

    public static string RequireUserId(ServerCallContext context)
    {
        var id = context.RequestHeaders.GetValue(UserIdHeader);
        if (string.IsNullOrWhiteSpace(id))
        {
            throw AppException.Unauthorized("missing x-user-id");
        }

        return id;
    }

    public static IReadOnlyList<Role> Roles(ServerCallContext context)
    {
        var raw = context.RequestHeaders.GetValue(UserRolesHeader) ?? string.Empty;
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(EnumMaps.RoleFromWire)
            .Where(r => r != Role.Unspecified)
            .ToList();
    }

    public static void RequireRole(ServerCallContext context, Role role)
    {
        if (!Roles(context).Contains(role))
        {
            throw AppException.Forbidden($"role {role.ToWire()} required");
        }
    }

    public static bool HasRole(ServerCallContext context, params Role[] roles)
    {
        var have = Roles(context);
        return roles.Any(have.Contains);
    }
}
