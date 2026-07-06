using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

// Alias ONLY the HeaderNames type from Microsoft.Net.Http.Headers,
// so we don't bring in their MediaTypeHeaderValue and clash.
using HeaderNames = Microsoft.Net.Http.Headers.HeaderNames;
// Alias the *System.Net* MediaTypeHeaderValue explicitly to avoid ambiguity.
using HttpMediaTypeHeaderValue = System.Net.Http.Headers.MediaTypeHeaderValue;

namespace BankBusinessApi.Services
{
    /// <summary>
    /// Typed HttpClient wrapper for calling the Data tier.
    /// Ensures the internal API-key header is included on all requests.
    /// Provides convenience helpers and a pass-through forwarder.
    /// </summary>
    public sealed class DataApiClient
    {
        private readonly HttpClient _http;
        private readonly string _header;
        private readonly string _key;

        public DataApiClient(HttpClient http, IOptions<DataApiOptions> opts)
        {
            _http = http;

            var o = opts.Value;
            _header = string.IsNullOrWhiteSpace(o.Header) ? "X-Internal-Api-Key" : o.Header;
            _key = o.ApiKey ?? string.Empty;

            // Always advertise JSON
            if (!_http.DefaultRequestHeaders.Contains(HeaderNames.Accept))
                _http.DefaultRequestHeaders.TryAddWithoutValidation(HeaderNames.Accept, "application/json");

            // Defense-in-depth: set the internal key header at the client level, too
            if (!string.IsNullOrWhiteSpace(_key))
            {
                _http.DefaultRequestHeaders.Remove(_header);
                _http.DefaultRequestHeaders.Add(_header, _key);
            }
        }

        // ----------------- Common, safe helpers -----------------

        public async Task<T?> GetJsonAsync<T>(string path, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, Norm(path));
            EnsureInternalKey(req);
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
        }

        /// <summary>
        /// Same as GetJsonAsync but returns default(T) on 404 instead of throwing.
        /// Useful for ownership checks where a missing resource is not exceptional.
        /// </summary>
        public async Task<T?> GetJsonOrNullAsync<T>(string path, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, Norm(path));
            EnsureInternalKey(req);
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

            if (res.StatusCode == HttpStatusCode.NotFound)
                return default;

            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
        }

        public async Task<HttpResponseMessage> GetRawAsync(string path, CancellationToken ct = default)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, Norm(path));
            EnsureInternalKey(req);
            return await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        public async Task<TResponse?> PostJsonAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Norm(path))
            {
                Content = JsonContent.Create(body)
            };
            EnsureInternalKey(req);
            using var res = await _http.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync<TResponse>(cancellationToken: ct);
        }

        public async Task<TResponse?> PutJsonAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Put, Norm(path))
            {
                Content = JsonContent.Create(body)
            };
            EnsureInternalKey(req);
            using var res = await _http.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync<TResponse>(cancellationToken: ct);
        }

        public async Task<HttpResponseMessage> DeleteAsync(string path, CancellationToken ct = default)
        {
            var req = new HttpRequestMessage(HttpMethod.Delete, Norm(path));
            EnsureInternalKey(req);
            return await _http.SendAsync(req, ct);
        }

        // ----------------- Purpose-built helpers your Business controllers can call -----------------

        public async Task<HttpResponseMessage> GetUserByEmailRawAsync(string email, CancellationToken ct = default)
        {
            var req = new HttpRequestMessage(
                HttpMethod.Get,
                Norm($"/api/users/by-email/{Uri.EscapeDataString(email)}"));
            EnsureInternalKey(req);
            return await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        public async Task<T?> GetUserByEmailAsync<T>(string email, CancellationToken ct = default)
        {
            using var res = await GetUserByEmailRawAsync(email, ct);
            if (!res.IsSuccessStatusCode) return default;
            return await res.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
        }

        /// <summary>
        /// Forwards the incoming browser request (method/body/headers) to the Data tier.
        /// Useful for multipart uploads and other pass-through endpoints.
        /// Returns the raw HttpResponseMessage (caller should copy status/headers/body back).
        /// </summary>
        public async Task<HttpResponseMessage> ForwardAsync(HttpRequest source, string path, CancellationToken ct = default)
        {
            var targetPath = Norm(path);
            if (source.QueryString.HasValue && targetPath.IndexOf('?', StringComparison.Ordinal) < 0)
                targetPath += source.QueryString.Value;

            var req = new HttpRequestMessage(new HttpMethod(source.Method), targetPath);

            CopyHeaders(source.Headers, req.Headers);

            // Ensure internal key is always present
            EnsureInternalKey(req);

            // Copy body if present
            if (source.ContentLength.GetValueOrDefault() > 0)
            {
                var streamContent = new StreamContent(source.Body);

                if (!string.IsNullOrWhiteSpace(source.ContentType))
                    streamContent.Headers.ContentType = HttpMediaTypeHeaderValue.Parse(source.ContentType);

                // Copy *content* headers except Content-Type (already set) to avoid duplicates
                foreach (var h in source.Headers)
                {
                    if (!h.Key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase)) continue;
                    if (h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) continue;
                    streamContent.Headers.TryAddWithoutValidation(h.Key, (IEnumerable<string>)h.Value);
                }

                req.Content = streamContent;
            }

            return await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        // Convenience shim if some code calls this overload
        public Task<HttpResponseMessage> ForwardAsync(HttpContext ctx, string path, HttpMethod _unused, CancellationToken ct = default)
            => ForwardAsync(ctx.Request, path, ct);

        // ----------------- helpers -----------------
        private static string Norm(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return "/";
            return p[0] == '/' ? p : "/" + p;
        }

        private void EnsureInternalKey(HttpRequestMessage req)
        {
            if (!string.IsNullOrWhiteSpace(_key))
            {
                req.Headers.Remove(_header);
                req.Headers.Add(_header, _key);
            }
        }

        private static void CopyHeaders(IHeaderDictionary src, HttpRequestHeaders dest)
        {
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Host", "Content-Length", "Transfer-Encoding", "Expect", "Connection"
            };

            foreach (var kv in src)
            {
                if (skip.Contains(kv.Key)) continue;
                dest.TryAddWithoutValidation(kv.Key, (IEnumerable<string>)kv.Value);
            }
        }
    }
}
