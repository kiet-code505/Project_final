// Shared automatic GET search for admin lists and public tour pages.
(() => {
    'use strict';
    const formSelector = 'form[data-auto-search]';
    const results = document.querySelector('[data-search-results]');
    if (!results || !document.querySelector(formSelector)) return;
    const loading = document.querySelector('[data-search-loading]');
    const error = document.querySelector('[data-search-error]');
    let timer;
    let controller;
    let version = 0;
    let lastUrl;
    let lastRestoreControls = false;

    function invalidate() {
        clearTimeout(timer);
        controller?.abort();
        version++;
        results.removeAttribute('aria-busy');
        if (loading) loading.hidden = true;
    }

    function formUrl(form) {
        const url = new URL(form.action);
        const params = new URLSearchParams(new FormData(form));
        // Tour search, sorting and filters are separate forms sharing one query.
        document.querySelectorAll(formSelector).forEach(other => {
            const visibleNames = new Set([...other.elements]
                .filter(field => field.name && field.type !== 'hidden' && !field.disabled)
                .map(field => field.name));
            const values = new FormData(other);
            visibleNames.forEach(name => {
                params.delete(name);
                values.getAll(name).forEach(value => params.append(name, value));
            });
        });
        params.delete('page');
        for (const [key, value] of [...params]) {
            if (!value.trim()) params.delete(key);
        }
        url.search = params.toString();
        return url;
    }

    function syncForm(current, next, restoreControls) {
        // Keep input nodes (and focus/caret) while refreshing hidden values and filter links.
        const controls = [...current.querySelectorAll('input:not([type="hidden"]), select, textarea')];
        [...next.querySelectorAll('input:not([type="hidden"]), select, textarea')].forEach(field => {
            const old = controls.find(control => control.tagName === field.tagName
                && control.name === field.name && control.id === field.id
                && (field.type !== 'radio' && field.type !== 'checkbox' || control.value === field.value));
            if (old) {
                if (restoreControls) {
                    if (old.type === 'radio' || old.type === 'checkbox') old.checked = field.checked;
                    else old.value = field.value;
                }
                field.replaceWith(old);
            }
        });
        current.replaceChildren(...next.childNodes);
    }

    async function load(url, restoreControls = false) {
        invalidate();
        const requestVersion = version;
        lastUrl = url;
        lastRestoreControls = restoreControls;
        controller = new AbortController();
        if (error) error.hidden = true;
        if (loading) loading.hidden = false;
        results.setAttribute('aria-busy', 'true');
        try {
            const response = await fetch(url, {
                signal: controller.signal,
                headers: { 'X-Requested-With': 'XMLHttpRequest' },
                credentials: 'same-origin',
                cache: 'no-store'
            });
            if (requestVersion !== version) return;
            if (response.redirected) {
                window.location.assign(response.url);
                return;
            }
            if (!response.ok) throw new Error('Search request failed');
            const nextDocument = new DOMParser().parseFromString(await response.text(), 'text/html');
            if (requestVersion !== version) return;
            const nextResults = nextDocument.querySelector('[data-search-results]');
            if (!nextResults) throw new Error('Missing search results');

            const forms = [...document.querySelectorAll(formSelector)];
            const nextForms = [...nextDocument.querySelectorAll(formSelector)];
            const focused = document.activeElement;
            const selection = focused?.matches('input[type="search"], input:not([type]), input[type="text"], textarea')
                ? [focused.selectionStart, focused.selectionEnd] : null;
            forms.forEach((form, index) => {
                if (!results.contains(form) && nextForms[index]) syncForm(form, nextForms[index], restoreControls);
            });
            const panelOpen = document.getElementById('tour-filter-panel')?.hidden === false;
            results.replaceChildren(...nextResults.childNodes);
            document.querySelectorAll('[data-search-summary]').forEach((summary, index) => {
                const next = nextDocument.querySelectorAll('[data-search-summary]')[index];
                if (next) summary.replaceChildren(...next.childNodes);
            });
            if (panelOpen) {
                const panel = document.getElementById('tour-filter-panel');
                const toggle = document.getElementById('filter-toggle');
                if (panel) panel.hidden = false;
                toggle?.setAttribute('aria-expanded', 'true');
            }
            if (focused?.isConnected) {
                focused.focus({ preventScroll: true });
                if (selection) focused.setSelectionRange(...selection);
            }
            const returnUrl = url.pathname + url.search;
            document.querySelectorAll('input[name="returnUrl"]').forEach(input => { input.value = returnUrl; });
            history.replaceState(null, '', returnUrl + url.hash);
            document.dispatchEvent(new CustomEvent('search:updated'));
            window.lucide?.createIcons();
        } catch (failure) {
            if (failure.name !== 'AbortError' && requestVersion === version && error) error.hidden = false;
        } finally {
            if (requestVersion === version) {
                results.removeAttribute('aria-busy');
                if (loading) loading.hidden = true;
            }
        }
    }

    function schedule(form) {
        invalidate();
        if (error) error.hidden = true;
        timer = setTimeout(() => {
            if (form.reportValidity()) load(formUrl(form));
        }, 400);
    }

    document.addEventListener('input', event => {
        const form = event.target.closest(formSelector);
        if (form && event.target.matches('input:not([type="hidden"]):not([type="date"]):not([type="radio"]):not([type="checkbox"]), textarea')) schedule(form);
    });
    document.addEventListener('compositionend', event => {
        const form = event.target.closest(formSelector);
        if (form) schedule(form);
    });
    document.addEventListener('change', event => {
        const form = event.target.closest(formSelector);
        // The date shortcut first fills both dates, then submits once.
        if (form && event.target.matches('select[name], input[type="date"], input[type="radio"], input[type="checkbox"]')) {
            invalidate();
            if (form.reportValidity()) load(formUrl(form));
        }
    });
    document.addEventListener('submit', event => {
        if (!event.target.matches(formSelector)) return;
        event.preventDefault();
        invalidate();
        if (event.target.reportValidity()) load(formUrl(event.target));
    });
    document.addEventListener('click', event => {
        if (event.target.closest('[data-search-retry]')) {
            if (lastUrl) load(lastUrl, lastRestoreControls);
            return;
        }
        const link = event.target.closest('a[href]');
        if (!link || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey
            || link.target || link.hasAttribute('download')) return;
        if (!link.closest('[data-search-results], [data-auto-search]')) return;
        const url = new URL(link.href);
        const path = new URL(document.querySelector(formSelector).action).pathname;
        if (url.origin !== location.origin || url.pathname !== path) return;
        event.preventDefault();
        if (!link.classList.contains('disabled') && link.getAttribute('aria-disabled') !== 'true') load(url, true);
    });
})();
