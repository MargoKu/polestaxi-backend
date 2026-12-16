using PolesTaxi.Shared.Types;

namespace PolesTaxi.GatewayService.App;

public static class Rbac
{
    public static bool Allowed(string method, PathString path, IReadOnlyList<Role> roles)
    {
        var value = path.Value ?? string.Empty;
        var isPost = method.Equals("POST", StringComparison.OrdinalIgnoreCase);

        if (value.StartsWith("/v1/analytics", StringComparison.OrdinalIgnoreCase))
        {
            return Has(roles, Role.Analyst, Role.Admin);
        }

        if (value.StartsWith("/v1/drivers", StringComparison.OrdinalIgnoreCase))
        {
            return Has(roles, Role.Driver, Role.Admin);
        }

        if (value.StartsWith("/v1/wallets", StringComparison.OrdinalIgnoreCase))
        {
            return Has(roles, Role.User, Role.Driver, Role.Admin);
        }

        if (isPost && value.Contains("/roles", StringComparison.OrdinalIgnoreCase)
            && value.StartsWith("/v1/users/", StringComparison.OrdinalIgnoreCase))
        {
            return Has(roles, Role.Admin);
        }

        if (value.StartsWith("/v1/orders", StringComparison.OrdinalIgnoreCase))
        {
            if (EndsWith(value, "/accept") || EndsWith(value, "/decline")
                || EndsWith(value, "/start") || EndsWith(value, "/complete"))
            {
                return Has(roles, Role.Driver, Role.Admin);
            }

            if (isPost && value.Equals("/v1/orders", StringComparison.OrdinalIgnoreCase))
            {
                return Has(roles, Role.User, Role.Admin);
            }

            return Has(roles, Role.User, Role.Driver, Role.Analyst, Role.Admin);
        }

        if (value.StartsWith("/graphql", StringComparison.OrdinalIgnoreCase))
        {
            return Has(roles, Role.User, Role.Driver, Role.Analyst, Role.Admin);
        }

        return roles.Count > 0;
    }

    private static bool EndsWith(string path, string suffix) =>
        path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);

    private static bool Has(IReadOnlyList<Role> roles, params Role[] allowed) =>
        allowed.Any(roles.Contains);
}
