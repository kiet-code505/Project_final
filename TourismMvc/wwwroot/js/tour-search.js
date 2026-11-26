(() => {
    'use strict';
    document.addEventListener('click', event => {
        const toggle = event.target.closest('#filter-toggle');
        if (toggle) {
            const panel = document.getElementById('tour-filter-panel');
            if (!panel) return;
            panel.hidden = !panel.hidden;
            toggle.setAttribute('aria-expanded', String(!panel.hidden));
            toggle.classList.toggle('filterToggleActive', !panel.hidden);
        }
        const card = event.target.closest('[data-tour-url]');
        if (card && !event.target.closest('button, a')) window.location.assign(card.dataset.tourUrl);
    });
})();
