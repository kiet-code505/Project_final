(() => {
    'use strict';
    const selected = () => [...document.querySelectorAll('[data-departure-id]')];
    const updateSelection = () => {
        const inputs = selected();
        const count = inputs.filter(input => input.checked).length;
        const label = document.querySelector('[data-selected-count]');
        if (label) label.textContent = UserI18n.t("Đã chọn {0} lịch", count);
        const button = document.querySelector('[data-delete-selected]');
        if (button) button.disabled = count === 0;
        const all = document.querySelector('[data-select-departures]');
        if (all) {
            all.checked = count > 0 && count === inputs.length;
            all.indeterminate = count > 0 && count < inputs.length;
        }
    };
    document.addEventListener('click', event => {
        const button = event.target.closest('[data-expand-departures]');
        if (button) document.querySelectorAll('.departure-group').forEach(group => {
            group.open = button.dataset.expandDepartures === 'true';
        });
    });
    document.addEventListener('change', event => {
        if (event.target.matches('[data-select-departures]')) {
            selected().forEach(input => { input.checked = event.target.checked; });
            updateSelection();
        } else if (event.target.matches('[data-departure-id]')) updateSelection();
    });
    document.addEventListener('search:updated', updateSelection);
    updateSelection();

    const dialog = document.querySelector('#departure-delete-dialog');
    let pending = null;
    document.addEventListener('submit', event => {
        const form = event.target;
        if (!form.matches('[data-departure-delete]')) return;
        const count = form.id === 'departure-bulk-delete' ? selected().filter(input => input.checked).length : 1;
        if (!count) { event.preventDefault(); return; }
        if (!dialog?.showModal) {
            if (!window.confirm(UserI18n.t("Xóa {0} lịch khởi hành?", count))) event.preventDefault();
            return;
        }
        event.preventDefault();
        pending = form;
        dialog.querySelector('[data-delete-description]').textContent = UserI18n.t("Bạn sắp xóa {0} lịch cùng bảng giá và thông tin vận chuyển. Thao tác này không thể hoàn tác.", count);
        dialog.returnValue = '';
        dialog.showModal();
    });
    dialog?.addEventListener('close', () => {
        if (dialog.returnValue === 'confirm' && pending?.isConnected) {
            const form = pending;
            pending = null;
            HTMLFormElement.prototype.submit.call(form);
        } else pending = null;
    });

    document.querySelectorAll('[data-transport-toggle]').forEach(toggle => {
        const fields = toggle.closest('.departure-transport-editor').querySelector('.departure-transport-fields');
        const sync = () => { fields.hidden = !toggle.checked; };
        toggle.addEventListener('change', sync);
        sync();
    });
    document.addEventListener('change', event => {
        if (!event.target.matches('[data-date-range]')) return;
        const value = event.target.value;
        if (!value) return;
        const form = event.target.form, today = new Date();
        today.setHours(0, 0, 0, 0);
        let start = new Date(today), end = new Date(today);
        if (value === 'week') { start.setDate(today.getDate() - today.getDay()); end = new Date(start); end.setDate(start.getDate() + 6); }
        if (value === 'month') { start = new Date(today.getFullYear(), today.getMonth(), 1); end = new Date(today.getFullYear(), today.getMonth() + 1, 0); }
        if (value === 'next-month') { start = new Date(today.getFullYear(), today.getMonth() + 1, 1); end = new Date(today.getFullYear(), today.getMonth() + 2, 0); }
        const format = date => `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
        form.elements.startDate.value = value === 'all' ? '' : format(start);
        form.elements.endDate.value = value === 'all' ? '' : format(end);
        form.requestSubmit();
    });
})();
