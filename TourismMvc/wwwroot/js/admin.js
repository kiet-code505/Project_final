// Dùng chung cho mọi trang admin
(function () {
    if (window.lucide) lucide.createIcons();

    // Toast tự ẩn
    document.querySelectorAll('#toastStack .toast').forEach((t, i) => {
        setTimeout(() => { t.classList.add('hide'); setTimeout(() => t.remove(), 400); }, 4500 + i * 600);
        t.addEventListener('click', () => t.remove());
    });

    // Sidebar mobile
    document.getElementById('sidebarToggle')?.addEventListener('click', () => document.body.classList.toggle('sidebar-open'));

    // Toast phía client
    window.adminToast = (msg, type = 'success') => {
        const el = document.createElement('div');
        el.className = `toast toast-${type}`;
        el.innerHTML = `<i data-lucide="${type === 'success' ? 'check-circle-2' : 'alert-triangle'}"></i><span></span>`;
        el.querySelector('span').textContent = msg;
        document.getElementById('toastStack').appendChild(el);
        lucide.createIcons();
        setTimeout(() => { el.classList.add('hide'); setTimeout(() => el.remove(), 400); }, 3500);
    };
})();

// Automatic GET search for admin lists, after 450 ms without typing.
(() => {
    const routes = new Set(['/admin/tours', '/admin/locations', '/admin/branches',
        '/admin/policies', '/admin/departures', '/admin/bookings', '/admin/users']);
    const form = [...document.querySelectorAll('main form')].find(form =>
        form.method.toLowerCase() === 'get' && routes.has(new URL(form.action).pathname));
    if (!form) return;
    const fields = [...form.querySelectorAll('input[name]')].filter(input =>
        ['text', 'search', 'email', 'tel'].includes(input.type));
    let timer;
    const focusKey = `admin-search-focus:${location.pathname}`;
    try {
        const saved = JSON.parse(sessionStorage.getItem(focusKey) || 'null');
        sessionStorage.removeItem(focusKey);
        const field = saved && fields.find(field => field.name === saved.name && field.value === saved.value);
        if (field) {
            field.focus({ preventScroll: true });
            if (field.type !== 'email') field.setSelectionRange(saved.start, saved.end);
        }
    } catch { /* Storage or selection can be unavailable. */ }
    function schedule(field) {
        clearTimeout(timer);
        timer = setTimeout(() => {
            if (!form.reportValidity()) return;
            try {
                sessionStorage.setItem(focusKey, JSON.stringify({ name: field.name,
                    value: field.value, start: field.selectionStart, end: field.selectionEnd }));
            } catch { /* Search works without session storage. */ }
            const page = form.querySelector('[name="page"]');
            if (page) page.value = '1';
            form.requestSubmit();
        }, 450);
    }
    fields.forEach(field => {
        field.addEventListener('compositionstart', () => clearTimeout(timer));
        field.addEventListener('input', event => {
            clearTimeout(timer);
            if (!event.isComposing) schedule(field);
        });
        field.addEventListener('compositionend', () => schedule(field));
    });
    form.addEventListener('submit', () => clearTimeout(timer));
    window.addEventListener('pagehide', () => clearTimeout(timer));
})();
