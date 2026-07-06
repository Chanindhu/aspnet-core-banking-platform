// wwwroot/js/transfer-guard.js
(function () {
    function getApiBase() {
        var meta = document.querySelector('meta[name="api-base"]');
        var b = meta ? (meta.getAttribute('content') || '').trim() : '';
        if (location.protocol === 'https:' && b.startsWith('http://')) b = b.replace('http://', 'https://');
        return b;
    }

    async function fetchAccount(acctNumber) {
        var base = getApiBase();
        if (!base || !acctNumber) return null;
        try {
            // Primary route in your API
            let r = await fetch(base + '/api/accounts/' + encodeURIComponent(acctNumber), { credentials: 'include' });
            if (!r.ok) {
                // Fallback route some parts of your app used earlier
                r = await fetch(base + '/api/accounts/by-number/' + encodeURIComponent(acctNumber), { credentials: 'include' });
                if (!r.ok) return null;
            }
            return await r.json();
        } catch { return null; }
    }

    function findFromSelect() {
        var picks = [
            '#fromAccount', '#from-account',
            "select[name='fromAccount']", "select[name='FromAccount']",
            "select[id*='from'][id*='Account']", "select[id*='From']",
            "select[data-from-account]"
        ];
        for (var i = 0; i < picks.length; i++) {
            var el = document.querySelector(picks[i]);
            if (el) return el;
        }
        // last-resort guess: first select in a form whose id/name mentions account
        var guess = Array.from(document.querySelectorAll('form select'))
            .find(s => /acct|account/i.test((s.name || '') + ' ' + (s.id || '')));
        return guess || null;
    }

    function findTransferButton(fromSelect) {
        var picks = ['#btn-transfer', '[data-transfer]', "button[name='transfer']", "button[id*='transfer']"];
        for (var i = 0; i < picks.length; i++) {
            var btn = document.querySelector(picks[i]);
            if (btn) return btn;
        }
        // prefer a button in the same form as the select
        if (fromSelect && fromSelect.form) {
            var formBtn = fromSelect.form.querySelector("button[type='submit']");
            if (formBtn) return formBtn;
        }
        // fallback: first submit button on page
        return document.querySelector("button[type='submit']");
    }

    function statusBox() {
        return document.getElementById('transfer-status'); // optional helper if you have one
    }

    function say(msg, isErr) {
        var b = statusBox();
        if (b) {
            b.style.color = isErr ? '#b00' : '#0a7a2a';
            b.textContent = msg;
            setTimeout(function () { if (b.textContent === msg) b.textContent = ''; }, 2000);
        } else {
            alert(msg);
        }
    }

    async function guard() {
        var fromSel = findFromSelect();
        if (!fromSel) return; // nothing to do
        var btn = findTransferButton(fromSel);
        if (!btn) return;

        async function checkAndToggle() {
            var acct = (fromSel.value || '').trim();
            if (!acct) { btn.disabled = true; return; }
            var acc = await fetchAccount(acct);
            var active = acc && (String(acc.status || '').toLowerCase() === 'active');
            btn.disabled = !active;
            btn.dataset.frozen = active ? '0' : '1';
            if (!active) say('This account is frozen and cannot transfer.', true);
        }

        // Live guard on click (works whether your transfer is form-submit or JS)
        btn.addEventListener('click', async function (e) {
            var acct = (fromSel.value || '').trim();
            if (!acct) return; // let normal validation handle
            var acc = await fetchAccount(acct);
            var active = acc && (String(acc.status || '').toLowerCase() === 'active');
            if (!active) {
                e.preventDefault();
                e.stopPropagation();
                say('This account is frozen and cannot transfer.', true);
            }
        }, true);

        fromSel.addEventListener('change', checkAndToggle);
        await checkAndToggle();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', guard);
    } else {
        guard();
    }
})();
