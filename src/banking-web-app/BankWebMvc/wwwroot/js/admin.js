// wwwroot/js/admin.js
(function () {
    const $ = (s, r = document) => r.querySelector(s);

    const tblBody = $('#usersTable tbody');
    const qInput = $('#searchBox');
    const acctInput = $('#accountBox');
    const btnSearch = $('#btnSearch');
    const btnClear = $('#btnClear');
    const statusLbl = $('#admStatus');

    let allUsers = [];

    const fmt = (d) => d ? new Date(d).toLocaleString() : '';
    const safe = (x) => (x ?? '').toString();
    const includes = (hay, needle) => hay.toLowerCase().includes(needle.toLowerCase());

    function isActive(u) {
        if (typeof u.isActive === 'boolean') return u.isActive;
        if (typeof u.IsActive === 'boolean') return u.IsActive;
        if (u.status) return u.status.toLowerCase() !== 'inactive';
        if (u.Status) return u.Status.toLowerCase() !== 'inactive';
        return !(safe(u.role || u.Role) === 'Deactivated'); // fallback sentinel
    }

    function withFullUser(u, overrides = {}) {
        return {
            id: u.id ?? u.Id,
            name: overrides.name ?? (u.name ?? u.Name ?? ''),
            email: overrides.email ?? (u.email ?? u.Email ?? ''),
            phone: overrides.phone ?? (u.phone ?? u.Phone ?? ''),
            address: overrides.address ?? (u.address ?? u.Address ?? ''),
            pictureUrl: overrides.pictureUrl ?? (u.pictureUrl ?? u.PictureUrl ?? ''),
            role: overrides.role ?? (u.role ?? u.Role ?? 'User'),
            // support either IsActive/Status or role sentinel
            isActive: ('isActive' in overrides) ? overrides.isActive :
                (typeof u.isActive === 'boolean' ? u.isActive :
                    (typeof u.IsActive === 'boolean' ? u.IsActive : undefined)),
            status: overrides.status ?? (u.status ?? u.Status ?? undefined),
            passwordHash: overrides.passwordHash ?? (u.passwordHash ?? u.PasswordHash ?? ''),
            createdAt: u.createdAt ?? u.CreatedAt ?? null
        };
    }

    function renderRows(list) {
        tblBody.innerHTML = '';
        list.forEach((u, i) => {
            const active = isActive(u);
            const tr = document.createElement('tr');
            tr.dataset.id = (u.id ?? u.Id);
            tr.innerHTML = `
        <td>${i + 1}</td>
        <td>
          <div style="font-weight:600">${safe(u.name ?? u.Name)}</div>
          <div style="color:#555">${safe(u.email ?? u.Email)}</div>
        </td>
        <td>${safe(u.role ?? u.Role)}</td>
        <td>
          <span class="badge" style="background:${active ? '#16a34a' : '#dc2626'};color:#fff;padding:2px 8px;border-radius:12px">
            ${active ? 'Active' : 'Inactive'}
          </span>
        </td>
        <td>${safe(u.phone ?? u.Phone)}</td>
        <td>${fmt(u.createdAt ?? u.CreatedAt)}</td>
        <td>
          <button class="btn btn-sm btn-outline-warning" data-act="reset">Reset Password</button>
          <button class="btn btn-sm ${active ? 'btn-outline-danger' : 'btn-outline-success'}" data-act="toggle">
            ${active ? 'Deactivate' : 'Activate'}
          </button>
        </td>
      `;
            tblBody.appendChild(tr);
        });
        statusLbl.textContent = `${list.length} user(s)`;
    }

    async function loadUsers() {
        statusLbl.textContent = "Loading…";
        allUsers = await api.listUsers(); // GET /api/users
        renderRows(allUsers);
    }

    // Row actions
    tblBody.addEventListener('click', async (e) => {
        const btn = e.target.closest('button[data-act]');
        if (!btn) return;
        const tr = btn.closest('tr');
        const id = Number(tr.dataset.id);
        const act = btn.dataset.act;

        const u = allUsers.find(x => (x.id ?? x.Id) === id);
        if (!u) return;

        try {
            if (act === 'reset') {
                // Choose default by role
                const role = safe(u.role ?? u.Role).toLowerCase();
                const pw = (role === 'admin') ? 'Admin@123' : 'Pass@123';

                if (!confirm(`Reset password for ${safe(u.name ?? u.Name)} to default (${pw})?`)) return;

                const payload = withFullUser(u, { passwordHash: pw });
                await api.updateUser(id, payload); // PUT /api/users/{id}
                alert('Password reset to default.');
            } else if (act === 'toggle') {
                const active = isActive(u);
                const overrides = {};

                if ('isActive' in u || 'IsActive' in u) {
                    overrides.isActive = !active;
                } else if ('status' in u || 'Status' in u) {
                    overrides.status = active ? 'Inactive' : 'Active';
                } else {
                    overrides.role = active ? 'Deactivated' : (u.role ?? u.Role ?? 'User');
                }

                const payload = withFullUser(u, overrides);
                await api.updateUser(id, payload);

                Object.assign(u, overrides);
                renderRows(allUsers);
            }
        } catch (err) {
            alert((err && err.message) ? err.message : 'Operation failed.');
        }
    });

    // Search
    async function runSearch() {
        const q = qInput.value.trim();
        const acct = acctInput.value.trim();

        let filtered = allUsers;

        if (q) {
            filtered = filtered.filter(u =>
                includes(safe(u.name ?? u.Name), q) ||
                includes(safe(u.email ?? u.Email), q) ||
                includes(safe(u.phone ?? u.Phone), q)
            );
        }

        if (acct) {
            try {
                const a = await api.getAccount(acct); // GET /api/accounts/{acctNo}
                const uid = (a && (a.userId != null ? a.userId : a.UserId));
                filtered = uid != null ? filtered.filter(u => (u.id ?? u.Id) === uid) : [];
            } catch {
                filtered = [];
            }
        }

        renderRows(filtered);
    }

    btnSearch.addEventListener('click', runSearch);
    btnClear.addEventListener('click', () => { qInput.value = ''; acctInput.value = ''; renderRows(allUsers); });
    qInput.addEventListener('keydown', (e) => { if (e.key === 'Enter') runSearch(); });
    acctInput.addEventListener('keydown', (e) => { if (e.key === 'Enter') runSearch(); });

    // init
    loadUsers();
})();
