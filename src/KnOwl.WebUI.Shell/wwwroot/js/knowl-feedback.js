// Composes shared dialog behavior with native form submission and antiforgery fields.
(() => {
    const dialog = document.getElementById('knowl-status-confirm');
    const title = document.getElementById('knowl-status-confirm-title');
    const message = dialog?.querySelector('[data-knowl-confirm-message]');
    const confirm = dialog?.querySelector('[data-knowl-confirm-submit]');
    let pending = null;

    dialog?.addEventListener('zoorce:dialog:close', () => { pending = null; });
    confirm?.addEventListener('click', () => {
        if (!pending) return;
        const { form, submitter } = pending;
        pending = null;
        dialog.close();
        form.dataset.statusConfirmed = 'true';
        if (form.requestSubmit) form.requestSubmit(submitter || undefined);
        else form.submit();
    });

    document.querySelectorAll('[data-status-transition-form]').forEach(form => {
        form.addEventListener('submit', event => {
            if (form.dataset.statusConfirmed === 'true') {
                delete form.dataset.statusConfirmed;
                return;
            }
            const copy = form.getAttribute('data-confirm-message') || 'Apply this status change?';
            if (typeof dialog?.open !== 'function' || !title || !message || !confirm) {
                if (!window.confirm(copy)) event.preventDefault();
                return;
            }
            event.preventDefault();
            title.textContent = form.getAttribute('data-confirm-title') || 'Confirm status change';
            message.textContent = copy;
            const label = form.getAttribute('data-confirm-label') || 'Confirm';
            confirm.textContent = label;
            confirm.className = /abandon|archive|deprecat|delete|deactivat/i.test(label)
                ? 'z-button z-button-danger' : 'z-button z-button-primary';
            pending = { form, submitter: event.submitter };
            const menu = event.submitter?.closest?.('[data-z-dropdown-menu],[data-knowl-menu]');
            const opener = menu?.querySelector('[data-z-menu-trigger],[data-knowl-menu-trigger]') || event.submitter || document.activeElement;
            dialog.open(opener);
        });
    });
})();
