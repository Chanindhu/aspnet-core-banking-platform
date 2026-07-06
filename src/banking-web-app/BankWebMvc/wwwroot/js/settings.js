// BankWebMvc/wwwroot/js/settings.js
(function () {
    'use strict';

    const userId = parseInt(document.getElementById('currentUserId').value, 10);

    // Resolve API base (Business origin, e.g. https://localhost:5290)
    var meta = document.querySelector('meta[name="api-base"]');
    var apiBase = meta ? (meta.getAttribute('content') || '').trim() : '';

    // Elements
    const nameI = document.getElementById('prof-name');
    const emailI = document.getElementById('prof-email');
    const phoneI = document.getElementById('prof-phone');
    const addrI = document.getElementById('prof-address');
    const picI = document.getElementById('prof-pic');

    const avatarImg = document.getElementById('avatarPreview');
    const btnSaveContact = document.getElementById('btn-save-contact');
    const btnChangePass = document.getElementById('btn-change-pass');
    const btnSavePhoto = document.getElementById('btn-save-photo');

    const fileInput = document.getElementById('photoFile');
    const btnUploadPhoto = document.getElementById('btnUploadPhoto');
    const btnResetPhoto = document.getElementById('btnResetPhoto');

    const profStatus = document.getElementById('profile-status');
    const passStatus = document.getElementById('pass-status');
    const photoStatus = document.getElementById('photo-status');

    const oldPassI = document.getElementById('prof-oldpass');
    const newPassI = document.getElementById('prof-newpass');
    const confPassI = document.getElementById('prof-confpass');

    // Header elements (for live updates without reload)
    const headerAvatar = document.getElementById('headerAvatar');
    const headerName = document.getElementById('headerName');

    let originalUser = null; // cache the full user to build complete PUT payloads

    const ensureAbsolute = (url) => {
        if (!url) return "";
        const u = url.trim();
        if (/^https?:\/\//i.test(u)) return u; // already absolute
        if (!apiBase) return u; // fallback (will work only if same-origin proxies)
        return apiBase.replace(/\/+$/, '') + '/' + u.replace(/^\/+/, '');
    };

    function setHeaderGreeting(name, email) {
        if (!headerName) return;
        const display = (name && name.trim()) ? name.trim() : (email || 'User');
        headerName.textContent = 'Hello, ' + display;
    }

    function setAvatar(url) {
        // Normalize to Business absolute URL when the path is Business-local (/uploads/...)
        let u = window.avatarUrlOrDefault(url);
        if (/^\/uploads\//i.test(u)) u = ensureAbsolute(u);
        const final = window.bust(u);
        if (avatarImg) avatarImg.src = final;
        if (headerAvatar) headerAvatar.src = final; // live update in header
    }

    async function loadProfile() {
        originalUser = await api.getUser(userId);
        // Fill inputs
        nameI.value = (originalUser?.name) ? originalUser.name : "";
        emailI.value = (originalUser?.email) ? originalUser.email : "";
        phoneI.value = (originalUser?.phone) ? originalUser.phone : "";
        addrI.value = (originalUser?.address) ? originalUser.address : "";
        picI.value = (originalUser?.pictureUrl) ? originalUser.pictureUrl : "default";

        setAvatar(originalUser?.pictureUrl);
        setHeaderGreeting(originalUser?.name || "", originalUser?.email || "");
    }

    // Build a FULL payload for PUT by merging overrides with the original user
    function buildFullUser(overrides) {
        overrides = overrides || {};
        const u = originalUser || {};
        return {
            id: u.id || userId,
            name: overrides.name ?? (u.name || ""),
            email: overrides.email ?? (u.email || ""),
            phone: overrides.phone ?? (u.phone || ""),
            address: overrides.address ?? (u.address || ""),
            pictureUrl: overrides.pictureUrl ?? (u.pictureUrl || ""),
            role: overrides.role ?? (u.role || "User"),
            passwordHash: overrides.passwordHash ?? (u.passwordHash || ""),
            createdAt: u.createdAt ?? null
        };
    }

    // Save contact (name/phone/address/pictureUrl) with FULL PUT payload
    btnSaveContact.addEventListener('click', async () => {
        profStatus.style.color = '#0a7a2a';
        profStatus.textContent = 'Saving…';
        btnSaveContact.disabled = true;
        try {
            const payload = buildFullUser({
                name: nameI.value,
                phone: phoneI.value,
                address: addrI.value,
                pictureUrl: picI.value
            });
            await api.updateUser(userId, payload);

            // Update local cache and UI
            originalUser = payload;
            setAvatar(picI.value);
            setHeaderGreeting(nameI.value, emailI.value);

            // Keep session avatar + name in sync (server-side)
            try {
                const form = new FormData();
                form.append('url', ensureAbsolute(window.avatarUrlOrDefault(picI.value)) || '');
                form.append('name', nameI.value || '');
                await fetch('/Settings/RefreshAvatar', { method: 'POST', body: form });
            } catch { /* non-blocking */ }

            profStatus.textContent = 'Saved';
            setTimeout(() => profStatus.textContent = '', 1500);
        } catch (e) {
            profStatus.style.color = '#b00';
            profStatus.textContent = (e && e.message) ? e.message : 'Save failed';
            setTimeout(() => { profStatus.textContent = ''; profStatus.style.color = '#0a7a2a'; }, 2000);
        } finally {
            btnSaveContact.disabled = false;
        }
    });

    // Change password via /api/users/{id}/change-password
    btnChangePass.addEventListener('click', async () => {
        passStatus.className = '';
        passStatus.style.color = '#0a7a2a';
        passStatus.textContent = '';

        const oldPw = (oldPassI.value || '').trim();
        const p1 = (newPassI.value || '').trim();
        const p2 = (confPassI.value || '').trim();

        if (!oldPw || !p1 || !p2) { passStatus.style.color = '#b00'; passStatus.textContent = 'All fields are required.'; return; }
        if (p1.length < 6) { passStatus.style.color = '#b00'; passStatus.textContent = 'New password must be at least 6 characters.'; return; }
        if (p1 !== p2) { passStatus.style.color = '#b00'; passStatus.textContent = 'New password and confirm do not match.'; return; }

        if (!apiBase) { passStatus.style.color = '#b00'; passStatus.textContent = 'API base URL missing.'; return; }
        passStatus.textContent = 'Updating…';
        btnChangePass.disabled = true;

        try {
            const res = await fetch(apiBase + '/api/users/' + userId + '/change-password', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                credentials: 'include', // cookie auth
                body: JSON.stringify({ oldPassword: oldPw, newPassword: p1 })
            });

            const text = await res.text();

            if (res.ok) {
                passStatus.textContent = 'Password updated.';
                oldPassI.value = ''; newPassI.value = ''; confPassI.value = '';
                setTimeout(() => passStatus.textContent = '', 1500);
            } else {
                passStatus.style.color = '#b00';
                passStatus.textContent = text || 'Failed to update password.';
            }
        } catch (e) {
            passStatus.style.color = '#b00';
            passStatus.textContent = (e && e.message) ? e.message : 'Network error.';
        } finally {
            btnChangePass.disabled = false;
        }
    });

    // Use URL button
    btnSavePhoto.addEventListener('click', async () => {
        photoStatus.style.color = '#0a7a2a';
        photoStatus.textContent = 'Saving…';
        btnSavePhoto.disabled = true;
        try {
            const payload = buildFullUser({ pictureUrl: picI.value });
            await api.updateUser(userId, payload);
            originalUser = payload;
            setAvatar(picI.value);

            try {
                const form = new FormData();
                form.append('url', ensureAbsolute(window.avatarUrlOrDefault(picI.value)) || '');
                form.append('name', nameI.value || '');
                await fetch('/Settings/RefreshAvatar', { method: 'POST', body: form });
            } catch { }

            photoStatus.textContent = 'Saved';
            setTimeout(() => photoStatus.textContent = '', 1200);
        } catch (e) {
            photoStatus.style.color = '#b00';
            photoStatus.textContent = (e && e.message) ? e.message : 'Save failed';
            setTimeout(() => { photoStatus.textContent = ''; photoStatus.style.color = '#0a7a2a'; }, 2000);
        } finally {
            btnSavePhoto.disabled = false;
        }
    });

    // Upload from device → POST /api/users/{id}/photo
    btnUploadPhoto.addEventListener('click', async () => {
        if (!fileInput.files || !fileInput.files[0]) {
            photoStatus.style.color = '#b00';
            photoStatus.textContent = 'Pick a file first.';
            return;
        }
        if (!apiBase) { photoStatus.style.color = '#b00'; photoStatus.textContent = 'API base URL missing.'; return; }

        photoStatus.style.color = '#0a7a2a';
        photoStatus.textContent = 'Uploading…';
        btnUploadPhoto.disabled = true;

        try {
            const fd = new FormData();
            fd.append('file', fileInput.files[0]);
            const res = await fetch(`${apiBase}/api/users/${userId}/photo`, {
                method: 'POST',
                body: fd,
                credentials: 'include' // cookie auth
            });

            let json = null;
            try { json = await res.json(); } catch { json = null; }
            if (!res.ok) throw new Error(json?.detail || json?.title || 'Upload failed');

            // Store relative to DB (preferred), but preview via Business
            const u = (json && (json.relativeUrl || json.pictureUrl)) || picI.value;

            // --- persist to DB so the change sticks ---
            const payload = buildFullUser({ pictureUrl: u });
            await api.updateUser(userId, payload);
            originalUser = payload;

            // Update UI
            setAvatar(u);
            picI.value = u;

            // sync header avatar on MVC
            try {
                const form = new FormData();
                form.append('url', ensureAbsolute(window.avatarUrlOrDefault(u)) || '');
                form.append('name', nameI.value || '');
                await fetch('/Settings/RefreshAvatar', { method: 'POST', body: form });
            } catch { }

            photoStatus.textContent = 'Photo updated.';
            setTimeout(() => photoStatus.textContent = '', 1500);
        } catch (e) {
            photoStatus.style.color = '#b00';
            photoStatus.textContent = (e && e.message) ? e.message : 'Upload failed';
        } finally {
            btnUploadPhoto.disabled = false;
        }
    });

    // Reset to default → DELETE /api/users/{id}/photo
    btnResetPhoto.addEventListener('click', async () => {
        if (!apiBase) { photoStatus.style.color = '#b00'; photoStatus.textContent = 'API base URL missing.'; return; }
        photoStatus.style.color = '#0a7a2a';
        photoStatus.textContent = 'Resetting…';
        btnResetPhoto.disabled = true;

        try {
            const res = await fetch(`${apiBase}/api/users/${userId}/photo`, {
                method: 'DELETE',
                credentials: 'include' // cookie auth
            });
            let json = null;
            try { json = await res.json(); } catch { json = null; }
            if (!res.ok) throw new Error(json?.detail || json?.title || 'Reset failed');

            const u = (json && (json.relativeUrl || json.pictureUrl)) || "default";

            // --- persist reset to DB ---
            const payload = buildFullUser({ pictureUrl: u });
            await api.updateUser(userId, payload);
            originalUser = payload;

            // Update UI
            setAvatar(u);
            picI.value = u;

            photoStatus.textContent = 'Reset to default.';
            setTimeout(() => photoStatus.textContent = '', 1500);
        } catch (e) {
            photoStatus.style.color = '#b00';
            photoStatus.textContent = (e && e.message) ? e.message : 'Reset failed';
        } finally {
            btnResetPhoto.disabled = false;
        }
    });

    picI.addEventListener('input', () => setAvatar(picI.value));

    // init
    loadProfile();
})();
