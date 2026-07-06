using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BankWebMvc.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;

namespace BankWebMvc.Controllers
{
    public class AdminController : Controller
    {
        private readonly IConfiguration _cfg;
        private readonly IWebHostEnvironment _env;

        public AdminController(IConfiguration cfg, IWebHostEnvironment env)
        {
            _cfg = cfg;
            _env = env;
        }

        private bool EnsureAdmin()
        {
            var role = HttpContext.Session.GetString("Role");
            return string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);
        }

        private HttpClient CreateClient()
        {
            var baseUrl = _cfg["Api:BaseUrl"] ?? throw new InvalidOperationException("Api:BaseUrl missing.");
            var baseUri = new Uri(baseUrl);

            var cookieJar = new CookieContainer();
            var handler = new HttpClientHandler
            {
                CookieContainer = cookieJar,
                UseCookies = true,
#if DEBUG
                ServerCertificateCustomValidationCallback = (msg, cert, chain, errs) =>
                    msg?.RequestUri?.Host == "localhost" ? true : errs == System.Net.Security.SslPolicyErrors.None
#endif
            };

            var cookieName = _cfg["Auth:CookieName"] ?? "bb_auth";
            if (Request.Cookies.TryGetValue(cookieName, out var cookieVal) && !string.IsNullOrEmpty(cookieVal))
            {
                cookieJar.Add(baseUri, new Cookie(cookieName, cookieVal)
                {
                    Path = "/",
                    Secure = true,
                    HttpOnly = true
                });
            }

            var client = new HttpClient(handler) { BaseAddress = baseUri };

            // Identity headers (auditing on the Data tier)
            var uid = HttpContext.Session.GetInt32("UserId");
            var role = HttpContext.Session.GetString("Role") ?? "";
            client.DefaultRequestHeaders.Remove("X-UserId");
            client.DefaultRequestHeaders.Remove("X-Role");
            if (uid.HasValue) client.DefaultRequestHeaders.Add("X-UserId", uid.Value.ToString());
            if (!string.IsNullOrEmpty(role)) client.DefaultRequestHeaders.Add("X-Role", role);

            return client;
        }

        // ---------------- helpers ----------------

        // Only for on-screen avatar preview; don't persist this value to the API.
        private string NormalizeAvatarUrlForDisplay(string? url)
        {
            var baseUrl = string.IsNullOrWhiteSpace(url)
                ? Url.Content("~/images/default-user.png")
                : url.Trim();

            if (baseUrl.StartsWith("~/"))
                baseUrl = Url.Content(baseUrl);
            if (baseUrl.StartsWith("/"))
                baseUrl = $"{Request.Scheme}://{Request.Host}{baseUrl}";

            var ver = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            baseUrl += (baseUrl.Contains('?') ? "&" : "?") + "v=" + ver;

            return baseUrl;
        }

        // Strip absolute origin + any query (?v=...) before persisting
        private string? CleanPictureForPersist(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            var s = input.Trim();

            // If absolute URL pointing to this host, reduce to path
            if (Uri.TryCreate(s, UriKind.Absolute, out var u))
            {
                if (string.Equals(u.Host, Request.Host.Host, StringComparison.OrdinalIgnoreCase))
                {
                    s = u.AbsolutePath; // drop origin and query
                }
            }

            // Drop any querystring (cache-busters etc.)
            var q = s.IndexOf('?');
            if (q >= 0) s = s[..q];

            return s;
        }

        private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient http, string path, object payload)
        {
            var json = JsonSerializer.Serialize(payload);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            return await http.PostAsync(path, content);
        }

        private async Task<string> ReadErrorAsync(HttpResponseMessage res)
        {
            try
            {
                var txt = await res.Content.ReadAsStringAsync();
                if (string.IsNullOrWhiteSpace(txt)) return $"{(int)res.StatusCode} {res.ReasonPhrase}";
                return txt;
            }
            catch { return $"{(int)res.StatusCode} {res.ReasonPhrase}"; }
        }

        private async Task<AdminUserDto?> TryGetUserAsync(HttpClient http, int id)
        {
            var u = await http.GetFromJsonAsync<AdminUserDto>($"/api/admin/users/{id}")
                              .CatchDefault<AdminUserDto?>(null);
            if (u != null) return u;

            u = await http.GetFromJsonAsync<AdminUserDto>($"/api/users/{id}")
                          .CatchDefault<AdminUserDto?>(null);
            return u;
        }

        private async Task<List<AdminUserDto>> LoadUsersWithStatusAsync(HttpClient http, string? q)
        {
            List<AdminUserDto>? rows = null;

            if (!string.IsNullOrWhiteSpace(q))
            {
                rows = await http.GetFromJsonAsync<List<AdminUserDto>>(
                           $"/api/admin/users/search?q={Uri.EscapeDataString(q)}")
                       .CatchDefault<List<AdminUserDto>?>(null);
            }
            else
            {
                rows = await http.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users")
                       .CatchDefault<List<AdminUserDto>?>(null);
            }

            rows ??= new List<AdminUserDto>();

            if (rows.Count == 0)
            {
                if (string.IsNullOrWhiteSpace(q))
                {
                    rows = await http.GetFromJsonAsync<List<AdminUserDto>>("/api/users")
                           .CatchDefault<List<AdminUserDto>?>(new());
                }
                else
                {
                    rows = await http.GetFromJsonAsync<List<AdminUserDto>>(
                               $"/api/users/search?q={Uri.EscapeDataString(q!)}")
                           .CatchDefault<List<AdminUserDto>?>(null)
                           ?? await http.GetFromJsonAsync<List<AdminUserDto>>("/api/users")
                                        .CatchDefault<List<AdminUserDto>?>(new());
                }

                rows ??= new List<AdminUserDto>();

                if (rows.Count > 0)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var u = rows[i];
                        if (u.IsActive.HasValue || !string.IsNullOrWhiteSpace(u.Status)) continue;

                        var detailed = await TryGetUserAsync(http, u.Id);
                        if (detailed != null)
                        {
                            u.Status = detailed.Status;
                            u.IsActive = detailed.IsActive;
                        }
                    }
                }
            }

            return rows;
        }

        private static async Task<List<AccountDto>> FindAccountsByNumberAsync(HttpClient http, string accountNumber)
        {
            var one = await SafeGet<AccountDto>(http, $"/api/accounts/by-number/{Uri.EscapeDataString(accountNumber)}");
            if (one != null) return new List<AccountDto> { one };

            one = await SafeGet<AccountDto>(http, $"/api/accounts/{Uri.EscapeDataString(accountNumber)}");
            if (one != null) return new List<AccountDto> { one };

            var many = await SafeGet<List<AccountDto>>(http, $"/api/accounts/search?accountNumber={Uri.EscapeDataString(accountNumber)}");
            if (many != null && many.Count > 0) return many;

            many = await SafeGet<List<AccountDto>>(http, $"/api/accounts?number={Uri.EscapeDataString(accountNumber)}");
            if (many != null && many.Count > 0) return many;

            return new List<AccountDto>();
        }

        private static async Task<T?> SafeGet<T>(HttpClient http, string path)
        {
            try
            {
                var res = await http.GetAsync(path);
                if (!res.IsSuccessStatusCode) return default;
                return await res.Content.ReadFromJsonAsync<T>();
            }
            catch { return default; }
        }

        // ---------------- 1) Admin profile ----------------
        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");

            var userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            using var http = CreateClient();
            var me = await http.GetFromJsonAsync<AdminUserDto>($"/api/users/{userId}");
            return View(me ?? new AdminUserDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(AdminUserDto dto)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();

            var payload = new
            {
                dto.Name,
                dto.Email,
                dto.Address,
                dto.Phone,
                PictureUrl = CleanPictureForPersist(dto.PictureUrl),
                dto.PasswordHash,
                dto.Role
            };

            var res = await http.PutAsJsonAsync($"/api/users/{dto.Id}", payload);
            if (!res.IsSuccessStatusCode)
            {
                ViewBag.Error = "Update failed: " + await ReadErrorAsync(res);
                return View(dto);
            }

            HttpContext.Session.SetString("UserName", dto.Name ?? dto.Email);
            return RedirectToAction(nameof(Profile));
        }

        // ---------------- 2) User management ----------------
        [HttpGet]
        public async Task<IActionResult> Index(string? q, string? acct)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");

            using var http = CreateClient();
            var users = new List<AdminUserDto>();

            if (!string.IsNullOrWhiteSpace(acct))
            {
                var accounts = await FindAccountsByNumberAsync(http, acct.Trim());
                if (accounts.Count > 0)
                {
                    var userIds = accounts.Select(a => a.UserId).Distinct().ToList();
                    foreach (var uid in userIds)
                    {
                        var u = await TryGetUserAsync(http, uid);
                        if (u != null) users.Add(u);
                    }

                    if (!string.IsNullOrWhiteSpace(q))
                    {
                        var needle = q.Trim();
                        users = users.Where(u =>
                            (!string.IsNullOrWhiteSpace(u.Name) && u.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)) ||
                            (!string.IsNullOrWhiteSpace(u.Email) && u.Email.Contains(needle, StringComparison.OrdinalIgnoreCase)) ||
                            (!string.IsNullOrWhiteSpace(u.Phone) && u.Phone.Contains(needle, StringComparison.OrdinalIgnoreCase))
                        ).ToList();
                    }
                }
                else
                {
                    TempData["Msg"] = $"No account found for “{acct}”.";
                }
            }
            else
            {
                users = await LoadUsersWithStatusAsync(http, q);
            }

            ViewBag.Query = q;
            ViewBag.Acct = acct;
            return View(users);
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");

            using var http = CreateClient();
            try
            {
                var resp = await http.GetAsync("/api/accounts/suggest-number");
                if (resp.IsSuccessStatusCode)
                {
                    var obj = await resp.Content.ReadFromJsonAsync<SuggestDto>();
                    ViewBag.SuggestAcctNo = obj?.accountNumber;
                }
            }
            catch { }

            return View(new AdminUserDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(AdminUserDto dto)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();

            // 1) Optional: validate proposed account number isn’t taken
            try
            {
                var form = Request?.Form;
                var acctNo = form?["NewAccountNumber"].ToString()?.Trim();

                if (!string.IsNullOrWhiteSpace(acctNo))
                {
                    var probe = await http.GetAsync($"/api/accounts/{Uri.EscapeDataString(acctNo)}");
                    if (probe.IsSuccessStatusCode)
                    {
                        ViewBag.Error = $"Account number “{acctNo}” is already in use. Please choose another.";
                        return View(dto);
                    }
                    if ((int)probe.StatusCode >= 500)
                    {
                        ViewBag.Error = "Cannot verify account number right now. Please try again.";
                        return View(dto);
                    }
                }
            }
            catch
            {
                ViewBag.Error = "Could not verify the account number. Please try again.";
                return View(dto);
            }

            // 2) Persist user (do NOT send versioned/absolute UI URL)
            var pictureToPersist = CleanPictureForPersist(dto.PictureUrl);

            var payload = new
            {
                dto.Name,
                dto.Email,
                dto.Address,
                dto.Phone,
                PictureUrl = pictureToPersist,
                PasswordHash = string.IsNullOrWhiteSpace(dto.PasswordHash) ? "Pass@123" : dto.PasswordHash,
                dto.Role
            };

            var res = await PostJsonAsync(http, "/api/users", payload);
            if (!res.IsSuccessStatusCode)
            {
                ViewBag.Error = "Create failed: " + await ReadErrorAsync(res);
                return View(dto);
            }

            // 3) Optionally create first account
            try
            {
                var created = await res.Content.ReadFromJsonAsync<AdminUserDto>();
                var form = Request?.Form;
                var acctNo = form?["NewAccountNumber"].ToString();
                var amtStr = form?["InitialAmount"].ToString();

                decimal initial = 0m;
                if (!string.IsNullOrWhiteSpace(amtStr))
                    decimal.TryParse(amtStr, out initial);

                if (created != null && (!string.IsNullOrWhiteSpace(acctNo) || initial > 0m))
                {
                    var acctPayload = new
                    {
                        UserId = created.Id,
                        Currency = "AUD",
                        Status = "Active",
                        AccountNumber = string.IsNullOrWhiteSpace(acctNo) ? null : acctNo.Trim(),
                        InitialBalance = initial > 0m ? initial : (decimal?)null
                    };
                    await PostJsonAsync(http, "/api/accounts", acctPayload);
                }
            }
            catch { /* non-blocking */ }

            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");

            using var http = CreateClient();
            var user = await TryGetUserAsync(http, id) ?? new AdminUserDto { Id = id };

            try
            {
                var resp = await http.GetAsync("/api/accounts/suggest-number");
                if (resp.IsSuccessStatusCode)
                {
                    var obj = await resp.Content.ReadFromJsonAsync<SuggestDto>();
                    ViewBag.SuggestAcctNo = obj?.accountNumber;
                }
            }
            catch { }

            // Provide preview URL but keep model.PictureUrl RAW for the input
            ViewBag.PreviewAvatarUrl = NormalizeAvatarUrlForDisplay(user.PictureUrl);
            return View(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(AdminUserDto dto)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();

            var payload = new
            {
                dto.Name,
                dto.Email,
                dto.Address,
                dto.Phone,
                PictureUrl = CleanPictureForPersist(dto.PictureUrl),
                dto.PasswordHash,
                dto.Role
            };

            var res = await http.PutAsJsonAsync($"/api/users/{dto.Id}", payload);
            if (!res.IsSuccessStatusCode)
            {
                ViewBag.Error = "Update failed: " + await ReadErrorAsync(res);
                return View(dto);
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddAccount(int userId, string? newAccountNumber, decimal? initialAmount)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();

            try
            {
                var acctNo = newAccountNumber?.Trim();
                if (!string.IsNullOrWhiteSpace(acctNo))
                {
                    var probe = await http.GetAsync($"/api/accounts/{Uri.EscapeDataString(acctNo)}");
                    if (probe.IsSuccessStatusCode)
                    {
                        TempData["Msg"] = $"Account number “{acctNo}” is already in use.";
                        return RedirectToAction(nameof(Edit), new { id = userId });
                    }
                    if ((int)probe.StatusCode >= 500)
                    {
                        TempData["Msg"] = "Cannot verify account number right now.";
                        return RedirectToAction(nameof(Edit), new { id = userId });
                    }
                }

                var payload = new
                {
                    UserId = userId,
                    Currency = "AUD",
                    Status = "Active",
                    AccountNumber = string.IsNullOrWhiteSpace(newAccountNumber) ? null : newAccountNumber.Trim(),
                    InitialBalance = (initialAmount.HasValue && initialAmount.Value > 0m) ? initialAmount : null
                };

                var res = await PostJsonAsync(http, "/api/accounts", payload);
                TempData["Msg"] = res.IsSuccessStatusCode ? "Bank account created." : ("Failed: " + await ReadErrorAsync(res));
            }
            catch
            {
                TempData["Msg"] = "Error creating bank account.";
            }

            return RedirectToAction(nameof(Edit), new { id = userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(int id, string newPasswordHash)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();
            var adminId = HttpContext.Session.GetInt32("UserId");

            var res = await PostJsonAsync(http, $"/api/admin/users/{id}/reset-password",
                new { NewPasswordHash = newPasswordHash, PerformedByUserId = adminId });

            TempData["Msg"] = res.IsSuccessStatusCode ? "Password reset." : ("Password reset failed: " + await ReadErrorAsync(res));
            return RedirectToAction(nameof(Edit), new { id });
        }

        private async Task<bool> TrySetUserActiveAsync(HttpClient http, int id, bool active)
        {
            var adminId = HttpContext.Session.GetInt32("UserId");
            var res = await PostJsonAsync(http, $"/api/admin/users/{id}/status",
                new { IsActive = active, PerformedByUserId = adminId });

            return res.IsSuccessStatusCode;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deactivate(int id)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();
            var ok = await TrySetUserActiveAsync(http, id, active: false);
            TempData["Msg"] = ok ? "User deactivated." : "Deactivate failed.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Activate(int id)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();
            var ok = await TrySetUserActiveAsync(http, id, active: true);
            TempData["Msg"] = ok ? "User activated." : "Activate failed.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();
            var res = await http.DeleteAsync($"/api/users/{id}");

            TempData["Msg"] = res.IsSuccessStatusCode
                ? "User deleted."
                : $"Delete failed: {await ReadErrorAsync(res)}";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Transactions(int? userId, string? accountNumber, string? type, DateTime? from, DateTime? to, int page = 1, int pageSize = 50, string? sort = "date_desc")
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");

            using var http = CreateClient();

            var users = await LoadUsersWithStatusAsync(http, null);
            ViewBag.Users = users ?? new List<AdminUserDto>();

            string qs = $"?userId={userId}&accountNumber={Uri.EscapeDataString(accountNumber ?? "")}&type={type}&from={from:o}&to={to:o}&page={page}&pageSize={pageSize}&sort={sort}";
            var rows = await http.GetFromJsonAsync<List<TxRowDto>>($"/api/transactions{qs}");
            ViewBag.Filters = new { userId, accountNumber, type, from, to, page, pageSize, sort };
            return View(rows ?? new List<TxRowDto>());
        }

        // ---------- 4) Audit logs ----------
        [HttpGet]
        public async Task<IActionResult> Logs(DateTime? from, DateTime? to, string? who)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");
            using var http = CreateClient();

            // keep existing filter echo
            ViewBag.Filters = new { from, to, who };

            // Build a safe query string with UTC ISO-8601 values
            var parts = new List<string>();
            if (from.HasValue)
            {
                var f = DateTime.SpecifyKind(from.Value, DateTimeKind.Local).ToUniversalTime();
                parts.Add("from=" + Uri.EscapeDataString(f.ToString("o")));
            }
            if (to.HasValue)
            {
                var t = DateTime.SpecifyKind(to.Value, DateTimeKind.Local).ToUniversalTime();
                parts.Add("to=" + Uri.EscapeDataString(t.ToString("o")));
            }
            if (!string.IsNullOrWhiteSpace(who))
            {
                parts.Add("who=" + Uri.EscapeDataString(who.Trim()));
            }
            var qs = parts.Count > 0 ? "?" + string.Join("&", parts) : string.Empty;

            try
            {
                var logs = await http.GetFromJsonAsync<List<AuditDto>>($"/api/audit{qs}");
                return View(logs ?? new List<AuditDto>());
            }
            catch (HttpRequestException ex)
            {
                TempData["Msg"] = "Audit service error: " + ex.Message;
                return View(new List<AuditDto>());
            }
            catch (NotSupportedException ex)
            {
                TempData["Msg"] = "Audit response format error: " + ex.Message;
                return View(new List<AuditDto>());
            }
            catch (JsonException ex)
            {
                TempData["Msg"] = "Audit parse error: " + ex.Message;
                return View(new List<AuditDto>());
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetAccountStatus(string accountNumber, string status)
        {
            if (!EnsureAdmin()) return RedirectToAction("Login", "Auth");

            using var http = CreateClient();
            var adminId = HttpContext.Session.GetInt32("UserId");
            var res = await PostJsonAsync(http, $"/api/admin/accounts/{accountNumber}/status",
                new { Status = status, PerformedByUserId = adminId });
            TempData["Msg"] = res.IsSuccessStatusCode ? "Account status updated." : ("Update failed: " + await ReadErrorAsync(res));
            return RedirectToAction(nameof(Index));
        }

        private sealed class SuggestDto
        {
            public string? accountNumber { get; set; }
        }

        // ---------------- File Upload endpoints (stay in this controller) ----------------

        // POST /api/admin/users/{id}/photo
        [HttpPost("/api/admin/users/{id:int}/photo")]
        [RequestFormLimits(MultipartBodyLengthLimit = 20_000_000)]
        [RequestSizeLimit(20_000_000)]
        public async Task<IActionResult> UploadPhoto([FromRoute] int id, IFormFile? file)
        {
            // Admins can upload photos for users; users can also upload via Settings using this same endpoint if you want to relax this check.
            var isAdmin = EnsureAdmin();
            var isSelf = HttpContext.Session.GetInt32("UserId") == id;
            if (!isAdmin && !isSelf) return Unauthorized(new { title = "Not allowed." });

            if (file == null || file.Length == 0) return BadRequest(new { title = "No file selected." });

            var ext = System.IO.Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext is not ".jpg" and not ".jpeg" and not ".png" and not ".webp")
                return BadRequest(new { title = "Only JPG, PNG or WEBP allowed." });

            var uploadsRoot = System.IO.Path.Combine(_env.WebRootPath, "uploads", "profile");
            System.IO.Directory.CreateDirectory(uploadsRoot);

            var safeName = $"{id}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}{ext}";
            var fullPath = System.IO.Path.Combine(uploadsRoot, safeName);

            await using (var fs = System.IO.File.Create(fullPath))
            {
                await file.CopyToAsync(fs);
            }

            var relativeUrl = $"/uploads/profile/{safeName}";
            return Ok(new { relativeUrl, pictureUrl = relativeUrl });
        }

        // DELETE /api/admin/users/{id}/photo  -> client uses returned default; persists on Save
        [HttpDelete("/api/admin/users/{id:int}/photo")]
        public IActionResult ResetPhoto([FromRoute] int id)
        {
            var isAdmin = EnsureAdmin();
            var isSelf = HttpContext.Session.GetInt32("UserId") == id;
            if (!isAdmin && !isSelf) return Unauthorized(new { title = "Not allowed." });

            var relativeUrl = "/images/default-user.png";
            return Ok(new { relativeUrl, pictureUrl = relativeUrl });
        }

        // ---------------- Save photo & refresh Session (Admin OR current user) ----------------
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetPhoto(int id, string pictureUrl)
        {
            var sessionUserId = HttpContext.Session.GetInt32("UserId");
            var isAdmin = EnsureAdmin();
            var sameUser = sessionUserId.HasValue && sessionUserId.Value == id;
            if (!isAdmin && !sameUser) return Unauthorized(new { title = "Not allowed" });

            using var http = CreateClient();

            var u = await TryGetUserAsync(http, id);
            if (u == null) return NotFound(new { title = "User not found" });

            var cleaned = CleanPictureForPersist(pictureUrl);
            var payload = new
            {
                u.Name,
                u.Email,
                u.Address,
                u.Phone,
                PictureUrl = cleaned,
                u.PasswordHash,
                u.Role
            };

            var res = await http.PutAsJsonAsync($"/api/users/{id}", payload);
            if (!res.IsSuccessStatusCode)
                return StatusCode((int)res.StatusCode, new { title = "Failed to save picture", detail = await ReadErrorAsync(res) });

            // Refresh Session if the logged-in user updated their own photo
            if (sameUser)
            {
                HttpContext.Session.SetString("UserPhotoUrl", cleaned ?? "");
                HttpContext.Session.SetString("UserName", u.Name ?? u.Email ?? "User");
            }

            return Ok(new { ok = true, pictureUrl = cleaned });
        }

        // ---------------- Lightweight profile endpoints for navbar/settings ----------------
        [HttpGet("/me/header")]
        public async Task<IActionResult> MeHeader()
        {
            var uid = HttpContext.Session.GetInt32("UserId");
            if (!uid.HasValue) return Unauthorized();

            using var http = CreateClient();
            var u = await TryGetUserAsync(http, uid.Value);
            var rel = u?.PictureUrl;
            if (string.IsNullOrWhiteSpace(rel)) rel = "/images/default-user.png";

            HttpContext.Session.SetString("UserPhotoUrl", rel);
            HttpContext.Session.SetString("UserName", u?.Name ?? u?.Email ?? "User");

            return Ok(new { name = u?.Name ?? u?.Email ?? "User", photoUrl = rel, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        }

        [HttpGet("/me")]
        public async Task<IActionResult> Me()
        {
            var uid = HttpContext.Session.GetInt32("UserId");
            if (!uid.HasValue) return Unauthorized();

            using var http = CreateClient();
            var u = await TryGetUserAsync(http, uid.Value) ?? new AdminUserDto { Id = uid.Value };
            var rel = string.IsNullOrWhiteSpace(u.PictureUrl) ? "/images/default-user.png" : u.PictureUrl;
            return Ok(new
            {
                u.Id,
                u.Name,
                u.Email,
                u.Phone,
                u.Address,
                pictureUrl = rel
            });
        }
    }

    internal static class TaskExt
    {
        public static async Task<T> CatchDefault<T>(this Task<T> task, T fallback)
        {
            try { return await task; } catch { return fallback; }
        }
    }
}
