using System.Text.RegularExpressions;

namespace BankBusinessApi.Services;

public class OwnershipService
{
    private readonly DataApiClient _data;

    public OwnershipService(DataApiClient data) => _data = data;

    // Minimal DTO to check account ownership
    private sealed record AccountDto(int Id, int UserId, string? AccountNumber);

    public async Task<bool> ViolatesUserIsolationAsync(HttpContext ctx, string slug)
    {
        if (AuthCookie.IsAdmin(ctx)) return false;
        var uid = AuthCookie.CurrentUserId(ctx);
        if (uid is null) return true;

        slug ??= string.Empty;

        // 1) /api/users/{id} or /api/user/{id}
        var mUser = Regex.Match(slug, @"^(user|users)/(\d+)(/|$)", RegexOptions.IgnoreCase);
        if (mUser.Success)
        {
            var targetId = int.Parse(mUser.Groups[2].Value);
            return targetId != uid.Value;
        }

        // 2) /api/accounts/by-user/{userId}
        var mByUser = Regex.Match(slug, @"^accounts/by-user/(\d+)(/|$)", RegexOptions.IgnoreCase);
        if (mByUser.Success)
        {
            var targetId = int.Parse(mByUser.Groups[1].Value);
            return targetId != uid.Value;
        }

        // 3) /api/accounts/{accountNumber}[/...]
        var mAcct = Regex.Match(slug, @"^accounts/([^/]+)", RegexOptions.IgnoreCase);
        if (mAcct.Success)
        {
            var number = Uri.UnescapeDataString(mAcct.Groups[1].Value);

            // ⚠️ Use safe getter: 404 => null (no exception → user-friendly)
            var acct = await _data.GetJsonOrNullAsync<AccountDto>($"/api/Accounts/{number}");
            if (acct is null) return false; // let downstream return a clean 404 Problem

            return acct.UserId != uid.Value;
        }

        // 4) /api/transactions...
        return false;
    }

    public static bool IsUnsafeMethod(HttpMethod m)
        => m == HttpMethod.Post || m == HttpMethod.Put || m == HttpMethod.Patch || m == HttpMethod.Delete;

    public static bool SameOrigin(HttpRequest req)
    {
        var origin = req.Headers["Origin"].ToString();
        if (string.IsNullOrWhiteSpace(origin)) return true; // non-browser or same-origin GET
        var expected = $"{req.Scheme}://{req.Host}";
        return origin.StartsWith(expected, StringComparison.OrdinalIgnoreCase);
    }
}
