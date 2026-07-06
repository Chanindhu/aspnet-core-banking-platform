// BankWebMvc/wwwroot/js/dashboard.js
(async function () {
    'use strict';

    const userId = parseInt(document.getElementById('currentUserId').value, 10);

    // ---- API base ----
    const metaApi = document.querySelector('meta[name="api-base"]');
    let apiBase = (metaApi?.content || window.API_BASE || '').trim();
    if (location.protocol === 'https:' && apiBase.startsWith('http://')) {
        apiBase = apiBase.replace('http://', 'https://');
    }
    function apiJoin(path) { return (apiBase.replace(/\/+$/, '') + '/' + path.replace(/^\/+/, '')); }
    const isMixedScheme = () => location.protocol === 'https:' && /^http:\/\//i.test(apiBase);

    // ===== DEBUG HELPERS =======================================================
    const __DEBUG_NET = /(?:^|[?&])debug=1(?:&|$)/.test(location.search) || true;

    function __dbgCollectHeaders(hdrs) { const o = {}; try { for (const [k, v] of (hdrs?.entries?.() || [])) o[k] = v; } catch { } return o; }
    async function __dbgReadResponse(res) { const ct = (res.headers.get('content-type') || '').toLowerCase(); const raw = await res.text().catch(() => ''); let data = null; if (raw && ct.includes('json')) { try { data = JSON.parse(raw); } catch { } } return { ok: res.ok, status: res.status, statusText: res.statusText, url: res.url, headers: __dbgCollectHeaders(res.headers), raw, data }; }
    function __dbgPane() { if (!__DEBUG_NET) return null; let el = document.getElementById('__netdebug'); if (el) return el; el = document.createElement('div'); el.id = '__netdebug'; el.style.cssText = `position:fixed; right:12px; bottom:12px; width:min(740px,94vw); z-index:999999; background:#111a; backdrop-filter:blur(8px) saturate(140%); color:#fff; border-radius:10px; box-shadow:0 12px 26px rgba(0,0,0,.35); border:1px solid #fff3; overflow:hidden;`; el.innerHTML = `<div style="display:flex;align-items:center;gap:8px;padding:8px 10px;background:#222a;"><strong>Network Debug</strong><span id="__netdebug_status" style="opacity:.9"></span><button id="__netdebug_copy" style="margin-left:auto;padding:.35rem .6rem;border-radius:8px;border:1px solid #fff4;background:#fff;color:#111;">Copy</button><button id="__netdebug_close" style="margin-left:6px;padding:.35rem .6rem;border-radius:8px;border:1px solid #fff4;background:#fff;color:#111;">Close</button></div><textarea id="__netdebug_txt" spellcheck="false" style="width:100%;height:260px;padding:10px;background:#000c;color:#0f0;border:0;resize:vertical;box-sizing:border-box;font:12px/1.4 ui-monospace,SFMono-Regular,Menlo,Consolas,monospace;"></textarea>`; document.body.appendChild(el); el.querySelector('#__netdebug_close').onclick = () => el.remove(); el.querySelector('#__netdebug_copy').onclick = async () => { try { await navigator.clipboard.writeText(el.querySelector('#__netdebug_txt').value); el.querySelector('#__netdebug_status').textContent = 'Copied'; setTimeout(() => el.querySelector('#__netdebug_status').textContent = '', 1200); } catch { } }; return el; }
    function __dbgShow(label, req, resInfo, extraHint) { if (!__DEBUG_NET) return; const pane = __dbgPane(); if (!pane) return; const txt = pane.querySelector('#__netdebug_txt'); const payload = (typeof req.body === 'string') ? req.body : JSON.stringify(req.body, null, 2); const respBody = resInfo?.data ? JSON.stringify(resInfo.data, null, 2) : (resInfo?.raw || ''); const schemeHint = (location.protocol === 'https:' && /^http:\/\//i.test(apiBase)) ? '\n(HINT: Page is HTTPS but Api:BaseUrl is HTTP → cookies not sent → 401/403 likely)\n' : ''; txt.value = `[${label}] ${new Date().toISOString()}${schemeHint || ''}${extraHint ? ('\n' + extraHint + '\n') : ''}\n[REQUEST]\n  method : ${req.method}\n  url    : ${req.url}\n  headers: ${JSON.stringify(req.headers || {}, null, 2)}\n  body   : ${payload}\n\n[RESPONSE]\n  status : ${resInfo?.status} ${resInfo?.statusText || ''}\n  url    : ${resInfo?.url || ''}\n  headers: ${JSON.stringify(resInfo?.headers || {}, null, 2)}\n  body   :\n${respBody}\n`; pane.querySelector('#__netdebug_status').textContent = 'Ready to copy'; pane.querySelector('#__netdebug_copy').click(); }

    // ---- Elements ----
    const accTbody = document.querySelector('#accounts tbody');
    const fromSel = document.getElementById('fromAccount');
    const histSel = document.getElementById('historyAccount');
    const txTbody = document.querySelector('#txTable tbody');
    const btnLoadTx = document.getElementById('btnLoadTx');
    const btnTx = document.getElementById('btnTransfer');
    const toInput = document.getElementById('toAccount');
    const amountInp = document.getElementById('amount');
    const noteInp = document.getElementById('note');
    const errorsDiv = document.getElementById('transferErrors');

    // Profile + header
    const avatarImg = document.getElementById('profileAvatar');
    const nameView = document.getElementById('prof-name-view');
    const emailView = document.getElementById('prof-email-view');
    const phoneView = document.getElementById('prof-phone-view');
    const headerAvatar = document.getElementById('headerAvatar');
    const headerName = document.getElementById('headerName');

    // Dates
    const fromDateI = document.getElementById('fromDate');
    const toDateI = document.getElementById('toDate');

    // Modal
    const modal = document.getElementById('historyModal');
    const hmAcct = document.getElementById('hm-acct');
    const hmFrom = document.getElementById('hm-from');
    const hmTo = document.getElementById('hm-to');
    const hmLoad = document.getElementById('hm-load');
    const hmClose = document.getElementById('hm-close');
    const hmBody = document.getElementById('hm-body');
    const hmStatus = document.getElementById('hm-status');

    // ---- Helpers ----
    const pad = n => String(n).padStart(2, '0');
    function toLocalInput(dt) { return `${dt.getFullYear()}-${pad(dt.getMonth() + 1)}-${pad(dt.getDate())}T${pad(dt.getHours())}:${pad(dt.getMinutes())}`; }
    function startOfDay(d = new Date()) { const x = new Date(d); x.setHours(0, 0, 0, 0); return x; }
    function daysAgo(n) { const d = startOfDay(); d.setDate(d.getDate() - n); return d; }
    function safeFixed(val) { const num = Number(val); return Number.isFinite(num) ? num.toFixed(2) : (val ?? ""); }
    function setDefaultRangeInputs(fromEl, toEl, days = 30) { const from = daysAgo(days), to = new Date(); fromEl.value = toLocalInput(from); toEl.value = toLocalInput(to); return { fromISO: new Date(fromEl.value).toISOString(), toISO: new Date(toEl.value).toISOString() }; }

    function setImg(el, url) { if (!el) return; const final = window.bust(window.avatarUrlOrDefault(url)); el.onerror = function () { el.onerror = null; el.src = window.bust("/uploads/profile/default-user.png"); }; el.src = final; }
    function setHeaderGreeting(name, email) { if (!headerName) return; const display = (name && name.trim()) ? name.trim() : (email || 'User'); headerName.textContent = 'Hello, ' + display; }
    function showUserError(msg) { if (!errorsDiv) return; errorsDiv.textContent = msg || 'Request failed.'; try { errorsDiv.scrollIntoView({ behavior: 'smooth', block: 'nearest' }); } catch { } }

    function identityHeaders() { return { 'X-UserId': (typeof window.sessionUserId !== 'undefined' ? String(window.sessionUserId || '') : ''), 'X-Role': (typeof window.sessionRole !== 'undefined' ? (window.sessionRole || '') : '') }; }
    async function readResponse(res) { const ct = (res.headers.get('content-type') || '').toLowerCase(); const text = await res.text().catch(() => ''); let data = null; if (text) { if (ct.includes('application/json') || ct.includes('application/problem+json')) { try { data = JSON.parse(text); } catch { } } } return { ok: res.ok, status: res.status, statusText: res.statusText, headers: res.headers, data, text, res }; }
    function problemToMessage(r) { if (r?.data) { const d = r.data; const bag = (d.errors && typeof d.errors === 'object') ? Object.values(d.errors).flat().join(' ') : ''; const main = d.title || d.message || r.statusText || 'Request failed'; const detail = d.detail ? ` — ${d.detail}` : ''; const errs = bag ? ` — ${bag}` : ''; return `${main}${detail}${errs}`; } if (r?.text) return r.text; return r?.statusText || 'Request failed'; }
    async function postJson(url, body, extraHeaders) { const res = await fetch(url, { method: 'POST', credentials: 'include', headers: Object.assign({ 'Content-Type': 'application/json' }, extraHeaders || {}), body: JSON.stringify(body) }); return await readResponse(res); }

    // ---- Data loaders ----
    let myAccountsSet = new Set();

    async function loadProfile() {
        if (!window.api || typeof window.api.getUser !== 'function') { console.error('[dashboard] api.js not loaded or getUser missing'); return; }
        const u = await api.getUser(userId);
        if (nameView) nameView.textContent = (u?.name && u.name.trim()) ? u.name.trim() : (u?.email ?? 'User');
        if (emailView) emailView.textContent = u?.email ?? '';
        if (phoneView) phoneView.textContent = u?.phone ?? '';
        setImg(avatarImg, u?.pictureUrl);
        setImg(headerAvatar, u?.pictureUrl);
        setHeaderGreeting(u?.name ?? '', u?.email ?? '');
    }

    async function loadAccounts() {
        const list = await api.getAccountsByUser(userId);
        myAccountsSet = new Set((list || []).map(a => a.accountNumber));
        accTbody.innerHTML = ""; fromSel.innerHTML = ""; histSel.innerHTML = "";
        for (const a of list) {
            const tr = document.createElement('tr');
            tr.innerHTML = `
                <td>${a.accountNumber}</td>
                <td>${a.currency}</td>
                <td>${a.status}</td>
                <td data-balance-for="${a.accountNumber}">--</td>
                <td><button type="button" class="btn btn-sm" data-view="${a.accountNumber}">View History</button></td>`;
            accTbody.appendChild(tr);
            fromSel.add(new Option(a.accountNumber, a.accountNumber));
            histSel.add(new Option(a.accountNumber, a.accountNumber));
            api.balance(a.accountNumber)
                .then(b => { const cell = accTbody.querySelector(`[data-balance-for="${a.accountNumber}"]`); if (cell) cell.textContent = safeFixed(b?.balance); })
                .catch(() => { });
        }
        return list;
    }

    async function loadHistoryByAccount(acct, fromISO, toISO) {
        const rows = await api.transactions(acct, fromISO, toISO);
        return Array.isArray(rows) ? rows : (Array.isArray(rows?.items) ? rows.items : []);
    }

    async function loadHistoryAcrossUser(fromISO, toISO) {
        try {
            const r = await api.transactionsForUser(userId, fromISO, toISO, 1, 500, 'desc');
            const rows = Array.isArray(r?.items) ? r.items : (Array.isArray(r) ? r : []);
            if (rows.length) { renderMainTransactions(rows); return true; }
        } catch { }
        return false;
    }

    function rowToHtml(t) {
        const when = t.occurredAt || t.occurred || t.timestamp || t.date;
        const dtStr = when ? new Date(when).toLocaleString() : "";
        return `
            <tr>
              <td>${dtStr}</td>
              <td>${t.type ?? ""}</td>
              <td>${safeFixed(t.amount)}</td>
              <td>${safeFixed(t.balanceAfter)}</td>
              <td>${t.note ?? ""}</td>
            </tr>`;
    }
    function renderMainTransactions(rows) { txTbody.innerHTML = rows.map(rowToHtml).join(""); }
    function renderModalTransactions(rows) { hmBody.innerHTML = rows.map(rowToHtml).join(""); }

    function prependRecentRow(t) {
        const frag = document.createElement('tbody');
        frag.innerHTML = rowToHtml(t);
        const newTr = frag.firstElementChild;
        if (txTbody.firstChild) txTbody.insertBefore(newTr, txTbody.firstChild);
        else txTbody.appendChild(newTr);
    }
    const isUserWideView = () => !histSel.value;

    // ---- History modal ----
    document.getElementById('accounts').addEventListener('click', (e) => {
        const btn = e.target.closest('button[data-view]'); if (!btn) return; openHistoryModal(btn.getAttribute('data-view'));
    });
    function openHistoryModal(acct) {
        hmAcct.textContent = acct;
        setDefaultRangeInputs(hmFrom, hmTo, 30);
        hmStatus.textContent = "Loading…";
        modal.style.display = 'block';
        document.body.style.overflow = 'hidden';
        const fromISO = new Date(hmFrom.value).toISOString();
        const toISO = new Date(hmTo.value).toISOString();
        loadHistoryByAccount(acct, fromISO, toISO)
            .then(rows => { renderModalTransactions(rows); hmStatus.textContent = rows.length ? `Loaded ${rows.length} transactions` : "No transactions"; })
            .catch(() => { hmStatus.textContent = "Failed to load transactions"; });
    }
    function closeHistoryModal() { modal.style.display = 'none'; document.body.style.overflow = ''; hmBody.innerHTML = ""; hmStatus.textContent = ""; }
    hmClose.addEventListener('click', closeHistoryModal);
    modal.addEventListener('click', (e) => { if (e.target === modal) closeHistoryModal(); });
    document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && modal.style.display === 'block') closeHistoryModal(); });
    hmLoad.addEventListener('click', async () => {
        const acct = hmAcct.textContent;
        const fromISO = hmFrom.value ? new Date(hmFrom.value).toISOString() : null;
        const toISO = hmTo.value ? new Date(hmTo.value).toISOString() : null;
        hmStatus.textContent = "Loading…";
        try { const rows = await loadHistoryByAccount(acct, fromISO, toISO); renderModalTransactions(rows); hmStatus.textContent = rows.length ? `Loaded ${rows.length} transactions` : "No transactions"; }
        catch { hmStatus.textContent = "Failed to load transactions"; }
    });

    btnLoadTx.addEventListener('click', async () => {
        const acct = histSel.value;
        const fromISO = fromDateI.value ? new Date(fromDateI.value).toISOString() : null;
        const toISO = toDateI.value ? new Date(toDateI.value).toISOString() : null;
        if (acct) { const rows = await loadHistoryByAccount(acct, fromISO, toISO); renderMainTransactions(rows); }
        else { await loadHistoryAcrossUser(fromISO, toISO); }
    });

    // ---- Instant + reconcile helpers (already implemented in your last drop) ----
    function optimisticAddRecentTransfer(serverTxs, fromAcct, toAcct, amount, note, balances) {
        const nowISO = new Date().toISOString();
        const txOut = (serverTxs?.find?.(t => t.type === 'TransferOut')) || { occurredAt: nowISO, type: 'Withdraw', amount, balanceAfter: balances?.fromAfter, note };
        const txIn = (serverTxs?.find?.(t => t.type === 'TransferIn')) || { occurredAt: nowISO, type: 'Deposit', amount, balanceAfter: balances?.toAfter, note };
        if (isUserWideView()) { prependRecentRow(txOut); prependRecentRow(txIn); }
        else { const target = histSel.value; if (target === fromAcct) prependRecentRow(txOut); if (target === toAcct) prependRecentRow(txIn); }
    }
    async function reconcileRecentAfterTransfer(prefAcct) {
        toDateI.value = toLocalInput(new Date());
        const fromISO = fromDateI.value ? new Date(fromDateI.value).toISOString() : null;
        const toISO = new Date(toDateI.value).toISOString();
        const ok = await loadHistoryAcrossUser(fromISO, toISO);
        if (!ok) { const acct = histSel.value || prefAcct; const rows = await loadHistoryByAccount(acct, fromISO, toISO); renderMainTransactions(rows); }
    }

    // ===== Transfer with robust error reporting & friendly 404s =====
    btnTx.addEventListener('click', async () => {
        errorsDiv.textContent = "";
        const fromAcct = fromSel.value;
        const toAcct = toInput.value.trim();
        const amount = parseFloat(amountInp.value);
        const note = noteInp.value;

        if (!fromAcct || !toAcct || !amount || amount <= 0) { showUserError("Fill all fields; amount must be > 0."); return; }
        if (fromAcct === toAcct) { showUserError("From and To accounts must be different."); return; }

        const btnOld = btnTx.textContent;
        btnTx.disabled = true; btnTx.textContent = 'Sending…';

        try {
            const url = apiJoin('/api/transactions/transfer');
            const body = { fromAccountNumber: fromAcct, toAccountNumber: toAcct, amount, note: note || null };
            const hdrs = identityHeaders();

            const resInfo = await postJson(url, body, hdrs);

            if (!resInfo.ok) {
                __dbgShow('TRANSFER', { method: 'POST', url, headers: Object.assign({ baseUrl: apiBase }, hdrs), body }, await __dbgReadResponse(resInfo.res));

                // Mixed scheme => cookie likely dropped
                if ((resInfo.status === 401 || resInfo.status === 403) && isMixedScheme()) {
                    throw new Error(problemToMessage(resInfo) + " (Hint: page is HTTPS but Api:BaseUrl is HTTP, so cookies weren't sent)");
                }

                // 🔹 FRIENDLY 404: wrong account number(s)
                if (resInfo.status === 404) {
                    const serverMsg = (resInfo?.data?.title || resInfo?.data?.message || resInfo?.text || '').trim();
                    const friendly = `We couldn't find one or both account numbers.\nFrom: ${fromAcct}\nTo: ${toAcct}\nPlease double-check the numbers and try again.`;
                    throw new Error(serverMsg ? `${serverMsg}\n\n${friendly}` : friendly);
                }

                // Legacy fallback only for endpoint-not-found (rare) where server returned *no* JSON/text
                const bodyEmpty = !resInfo.data && (!resInfo.raw || !resInfo.raw.trim());
                if (resInfo.status === 404 && bodyEmpty && window.api?.withdraw && window.api?.deposit) {
                    const wd = await api.withdraw(fromAcct, { amount, note });
                    const dp = await api.deposit(toAcct, { amount, note });
                    optimisticAddRecentTransfer(null, fromAcct, toAcct, amount, note, { fromAfter: wd?.balance, toAfter: dp?.balance });
                } else {
                    throw new Error(problemToMessage(resInfo));
                }
            } else {
                // ✅ New endpoint returned both transactions: update instantly with exact data
                const payload = resInfo.data || {};
                optimisticAddRecentTransfer(payload.transactions, fromAcct, toAcct, amount, note, {
                    fromAfter: payload.fromBalance, toAfter: payload.toBalance
                });
            }

            await loadAccounts();
            await reconcileRecentAfterTransfer(fromAcct);

            amountInp.value = ""; noteInp.value = ""; toInput.value = "";
            alert("Transfer complete.");
        } catch (err) {
            showUserError(err?.message || "Transfer failed.");
            console.error('[transfer]', err);
        } finally {
            btnTx.disabled = false; btnTx.textContent = btnOld;
        }
    });

    // ---- Initial load ----
    await loadProfile();
    const accounts = await loadAccounts();

    const { fromISO, toISO } = setDefaultRangeInputs(fromDateI, toDateI, 30);
    const usedUserWide = await loadHistoryAcrossUser(fromISO, toISO);
    if (!usedUserWide) {
        const firstAcct = accounts?.[0]?.accountNumber || (histSel.options[0]?.value || "");
        if (firstAcct) {
            const rows = await loadHistoryByAccount(firstAcct, fromISO, toISO);
            renderMainTransactions(rows);
        } else {
            txTbody.innerHTML = "";
        }
    }
})();
