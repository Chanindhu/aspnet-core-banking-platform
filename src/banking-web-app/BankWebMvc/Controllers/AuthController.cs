using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using BankWebMvc.Models;
using Microsoft.AspNetCore.Mvc;

namespace BankWebMvc.Controllers
{
    public class AuthController : Controller
    {
        public const string SessionUserId = "UserId";
        public const string SessionRole = "Role";
        public const string SessionUserName = "UserName";
        public const string SessionExpectedRole = "ExpectedRole";
        public const string SessionUserPhotoUrl = "UserPhotoUrl";

        private readonly IHttpClientFactory _factory;
        private readonly ILogger<AuthController> _logger;
        private readonly IConfiguration _config;

        public AuthController(IHttpClientFactory factory, ILogger<AuthController> logger, IConfiguration config)
        {
            _factory = factory;
            _logger = logger;
            _config = config;
        }

        [HttpGet]
        public IActionResult Login(string? role)
        {
            if (!string.IsNullOrWhiteSpace(role))
            {
                var normalized = role.Equals("admin", StringComparison.OrdinalIgnoreCase) ? "Admin" : "User";
                HttpContext.Session.SetString(SessionExpectedRole, normalized);
            }
            ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
            return View();
        }

        public class LoginDto
        {
            public string Email { get; set; } = "";
            public string Password { get; set; } = "";
        }

        [HttpPost]
        public async Task<IActionResult> Login(LoginDto dto)
        {
            // Prefer the named HttpClient configured in Program.cs
            var client = _factory.CreateClient("BankApi");
            var apiBase = client.BaseAddress;

            // Fallback if the named client wasn't registered
            if (apiBase is null)
            {
                var fromConfig = _config["Api:BaseUrl"];
                if (string.IsNullOrWhiteSpace(fromConfig))
                {
                    ViewBag.Error = "Api:BaseUrl missing in appsettings.json.";
                    ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                    return View();
                }
                try { apiBase = new Uri(fromConfig); }
                catch
                {
                    ViewBag.Error = $"Api:BaseUrl is invalid: {fromConfig}";
                    ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                    return View();
                }
                client.BaseAddress = apiBase;
            }

            try
            {
                // 1) POST to Business login (anonymous)
                var loginPayload = new { email = dto.Email, password = dto.Password };
                using var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
                {
                    Content = JsonContent.Create(loginPayload)
                };
                var loginResp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);

                if (!loginResp.IsSuccessStatusCode)
                {
                    var body = await SafeReadAsync(loginResp);
                    _logger.LogWarning("Business login failed. Status={Status} Body={Body} Url={Url}",
                        (int)loginResp.StatusCode, body, new Uri(apiBase!, "/api/auth/login"));

                    if (loginResp.StatusCode == HttpStatusCode.Unauthorized)
                        ViewBag.Error = $"Invalid email or password. {TrimJsonForUi(body)}";
                    else
                        ViewBag.Error = $"Business returned {(int)loginResp.StatusCode} {loginResp.ReasonPhrase}. {TrimJsonForUi(body)}";

                    ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                    return View();
                }

                // 2) Forward Business Set-Cookie headers to the browser so it holds bb_auth
                ForwardSetCookieHeadersToBrowser(loginResp);

                // 3) Try to get user info
                //    Prefer: Business returns user in the login body (e.g., { ok:true, user:{...} })
                UserDto? user = await TryReadUserFromLoginBody(loginResp);

                //    Fallback: call /api/users/me with the auth cookie we just received
                if (user is null)
                {
                    var cookiePairs = ExtractCookiePairs(loginResp);
                    if (cookiePairs.Count == 0)
                    {
                        // Shouldn't happen if Business set the auth cookie, but handle gracefully
                        _logger.LogWarning("Login succeeded but no Set-Cookie was found from Business.");
                        ViewBag.Error = "Login succeeded but no auth cookie was returned from Business.";
                        ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                        return View();
                    }

                    // Use a fresh client that explicitly sends the Cookie header (name=value; name2=value2)
                    var meClient = _factory.CreateClient("BankApi");
                    meClient.DefaultRequestHeaders.Remove("Cookie");
                    meClient.DefaultRequestHeaders.Add("Cookie", string.Join("; ", cookiePairs));

                    var meResp = await meClient.GetAsync("/api/users/me");
                    if (!meResp.IsSuccessStatusCode)
                    {
                        var body = await SafeReadAsync(meResp);
                        _logger.LogWarning("Fetching /api/users/me failed. Status={Status} Body={Body}", (int)meResp.StatusCode, body);
                        ViewBag.Error = "Login succeeded, but failed to load user profile.";
                        ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                        return View();
                    }

                    user = await meResp.Content.ReadFromJsonAsync<UserDto>();
                }

                if (user is null)
                {
                    ViewBag.Error = "Login succeeded, but user data was not available.";
                    ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                    return View();
                }

                // 4) Optional: block deactivated accounts (when Status exists and isn't Active)
                if (!string.IsNullOrWhiteSpace(user.Status) &&
                    !user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
                {
                    ViewBag.Error = "This account is deactivated. Please contact support.";
                    ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                    return View();
                }

                // 5) Role gate if caller pre-selected a role
                var expectedRole = HttpContext.Session.GetString(SessionExpectedRole)
                                   ?? (string?)Request.Query["role"];
                var actualRole = string.IsNullOrWhiteSpace(user.Role) ? "User" : user.Role;

                if (!string.IsNullOrWhiteSpace(expectedRole) &&
                    !string.Equals(actualRole, expectedRole, StringComparison.OrdinalIgnoreCase))
                {
                    ViewBag.Error = $"This account is '{actualRole}'. Please pick the {actualRole} role or log in with a {expectedRole} account.";
                    ViewBag.ExpectedRole = expectedRole;
                    return View();
                }

                // 6) Save minimal session for MVC UI
                HttpContext.Session.SetInt32(SessionUserId, user.Id);
                HttpContext.Session.SetString(SessionRole, actualRole);
                HttpContext.Session.SetString(SessionUserName, string.IsNullOrWhiteSpace(user.Name) ? user.Email : user.Name);
                HttpContext.Session.SetString(SessionUserPhotoUrl, user.PictureUrl ?? "");

                return RedirectToAction("Index", "Dashboard");
            }
            catch (HttpRequestException ex)
            {
                var hint = BuildConnectivityHint(apiBase);
                _logger.LogError(ex, "MVC→Business login call failed. Base={Base}. Hint={Hint}", apiBase, hint);

                ViewBag.Error = $"Cannot reach Business at {apiBase}. {hint} Details: {ex.Message}";
                ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                return View();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error during login. Base={Base}", apiBase);
                ViewBag.Error = $"Unexpected error. {ex.Message}";
                ViewBag.ExpectedRole = HttpContext.Session.GetString(SessionExpectedRole);
                return View();
            }
        }

        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Role", "Onboarding");
        }

        // ---------------- helpers ----------------

        private static async Task<string> SafeReadAsync(HttpResponseMessage resp)
        {
            try
            {
                var text = await resp.Content.ReadAsStringAsync();
                if (string.IsNullOrWhiteSpace(text)) return "(empty body)";
                return text.Length > 1200 ? text[..1200] + " ..." : text;
            }
            catch
            {
                return "(failed to read response body)";
            }
        }

        private static string TrimJsonForUi(string s)
        {
            s ??= "";
            s = s.Trim();
            if (s.StartsWith("{") || s.StartsWith("[")) return s.Length > 400 ? s[..400] + " ..." : s;
            return s.Length > 200 ? s[..200] + " ..." : s;
        }

        private static string BuildConnectivityHint(Uri? apiBase)
        {
            if (apiBase is null) return "Check Api:BaseUrl in appsettings.Development.json.";

            if (apiBase.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) && apiBase.Port == 5290)
                return "Port 5290 is HTTPS. Change to https://localhost:5290 or use http://localhost:5289.";

            if (apiBase.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && apiBase.Port == 5289)
                return "Port 5289 is HTTP. Change to http://localhost:5289 or keep HTTPS on 5290 and trust the dev certificate.";

            if (apiBase.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && apiBase.Host == "localhost")
                return "If this is a dev certificate issue, trust the ASP.NET Core HTTPS dev cert (dotnet dev-certs https --trust) or switch to the HTTP endpoint.";

            return "Verify the Business service is running and the port/scheme matches its listening addresses.";
        }

        private void ForwardSetCookieHeadersToBrowser(HttpResponseMessage loginResp)
        {
            if (loginResp.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var val in setCookies)
                {
                    // Mirror Business cookies to the browser; this sets bb_auth client-side.
                    Response.Headers.Append("Set-Cookie", val);
                }
            }
        }

        private static List<string> ExtractCookiePairs(HttpResponseMessage resp)
        {
            // Convert each Set-Cookie header into a "name=value" pair for a Cookie request header
            var pairs = new List<string>();
            if (resp.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var sc in setCookies)
                {
                    var firstPart = sc.Split(';', 2)[0].Trim(); // name=value
                    if (!string.IsNullOrWhiteSpace(firstPart) && firstPart.Contains('='))
                        pairs.Add(firstPart);
                }
            }
            return pairs;
        }

        private static async Task<UserDto?> TryReadUserFromLoginBody(HttpResponseMessage loginResp)
        {
            try
            {
                var json = await loginResp.Content.ReadAsStringAsync();
                if (string.IsNullOrWhiteSpace(json)) return null;

                // Accept a few possible shapes:
                // { ok:true, user:{...} }
                // { id:..., email:..., role:... }  (direct user)
                // or anything deserializable as UserDto

                // 1) Try { user: {...} }
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    if (doc.RootElement.TryGetProperty("user", out var userElem) &&
                        userElem.ValueKind == JsonValueKind.Object)
                    {
                        return userElem.Deserialize<UserDto>(new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });
                    }

                    // 2) Try direct user
                    if (doc.RootElement.TryGetProperty("email", out _))
                    {
                        return doc.RootElement.Deserialize<UserDto>(new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });
                    }
                }

                // 3) Fallback deserialize
                return JsonSerializer.Deserialize<UserDto>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch
            {
                return null;
            }
        }
    }
}
