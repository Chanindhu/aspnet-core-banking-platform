using Microsoft.AspNetCore.Authorization;

namespace BankBusinessApi.Security;

public static class Policies
{
    public const string Admin = "Admin";

    public static void Configure(AuthorizationOptions opts)
    {
        opts.AddPolicy(Admin, p => p.RequireRole("Admin"));
    }
}
