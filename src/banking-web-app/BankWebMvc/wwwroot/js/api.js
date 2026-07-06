// BankWebMvc/wwwroot/js/api.js
(function () {
    // Resolve the Business API base:
    // 1) <meta name="api-base" content="https://localhost:5290"> (preferred)
    // 2) window.apiBase (if your view sets it)
    // 3) empty => same-origin (only works if MVC is reverse-proxying /api)
    const meta = document.querySelector('meta[name="api-base"]');
    const API_BASE = (meta?.content || (window.apiBase || "")).trim();

    function joinUrl(base, path) {
        const b = (base || "").replace(/\/+$/, "");
        const p = (path || "").replace(/^\/+/, "");
        return `${b}/${p}`;
    }

    function toUrl(path) {
        if (!path) return "/";
        if (/^https?:\/\//i.test(path)) return path;      // absolute
        return joinUrl(API_BASE, path);                   // relative to Business
    }

    async function request(method, path, body, extraHeaders) {
        const url = toUrl(path);
        const headers = { "Accept": "application/json", ...(body ? { "Content-Type": "application/json" } : {}), ...(extraHeaders || {}) };

        const res = await fetch(url, {
            method,
            headers,
            body: body ? JSON.stringify(body) : undefined,
            // IMPORTANT: send auth cookie cross-origin (7212 -> 5290)
            credentials: "include"
        });

        if (!res.ok) {
            // Try to pull a helpful message from problem+json or fall back to text
            let msg = res.statusText;
            try {
                const j = await res.json();
                msg = j.title || j.message || JSON.stringify(j);
            } catch {
                try { msg = await res.text(); } catch { /* ignore */ }
            }
            const err = new Error(msg);
            err.status = res.status;
            throw err;
        }
        const ct = res.headers.get("content-type") || "";
        return ct.includes("application/json") ? res.json() : null;
    }

    // Try a list of paths until one returns 2xx; rethrow on non-404 errors
    async function getFirstOk(paths) {
        let lastErr = null;
        for (const p of paths) {
            try { return await request("GET", p); }
            catch (e) {
                if (e && typeof e === "object" && e.status === 404) { lastErr = e; continue; }
                throw e; // 401/403/500 should bubble up
            }
        }
        if (lastErr) throw lastErr;
        return null;
    }

    // ---- Avatar helpers (global) ----
    window.avatarUrlOrDefault = function (url) {
        if (!url || url === "default") return "/uploads/profile/default-user.png";
        const u = String(url).trim();
        if (u.startsWith("/uploads/")) return u;                   // Business static path
        if (/^https?:\/\//i.test(u)) return u;                     // absolute
        if (u.startsWith("/images/")) return "/uploads/profile/default-user.png"; // prefer Business path
        return u; // allow other relative paths if present
    };

    // Simple cache-buster to avoid stale avatars after change/reset
    window.bust = function (u) {
        if (!u) return u;
        return u + (u.includes("?") ? "&" : "?") + "v=" + Date.now();
    };

    // ---- Exported API helpers ----
    window.api = {
        // Users
        getUser: (id) => request("GET", `/api/users/${id}`),
        getUserByEmail: (email) => request("GET", `/api/users/by-email/${encodeURIComponent(email)}`),

        // Try the most common Business routes in order: '/api/users' then '/api/admin/users'
        listUsers: () => getFirstOk(["/api/users", "/api/admin/users"]),

        updateUser: (id, dto) => request("PUT", `/api/users/${id}`, dto),

        // Accounts
        getAccountsByUser: (userId) => request("GET", `/api/accounts/by-user/${userId}`),
        getAccount: (acctNo) => request("GET", `/api/accounts/${acctNo}`),
        updateAccount: (acctNo, dto) => request("PUT", `/api/accounts/${acctNo}`, dto),
        deleteAccount: (acctNo) => request("DELETE", `/api/accounts/${acctNo}`),

        // Transactions
        deposit: (acctNo, dto) => request("POST", `/api/accounts/${acctNo}/deposit`, dto),
        withdraw: (acctNo, dto) => request("POST", `/api/accounts/${acctNo}/withdraw`, dto),
        transactions: (acctNo, from, to) => {
            const q = new URLSearchParams();
            if (from) q.set("from", from);
            if (to) q.set("to", to);
            const qs = q.toString();
            return request("GET", `/api/accounts/${acctNo}/transactions${qs ? "?" + qs : ""}`);
        },
        balance: (acctNo) => request("GET", `/api/accounts/${acctNo}/balance`),

        // Cross-account query
        transactionsForUser: (userId, from, to, page = 1, pageSize = 200, sort = "desc") => {
            const q = new URLSearchParams();
            q.set("userId", String(userId));
            if (from) q.set("from", from);
            if (to) q.set("to", to);
            q.set("page", String(page));
            q.set("pageSize", String(pageSize));
            q.set("sort", sort);
            return request("GET", `/api/transactions?${q.toString()}`);
        }
    };
})();
