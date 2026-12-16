(function () {
    'use strict';
    document.querySelectorAll('[data-review-copy-link]').forEach(function (button) {
        button.addEventListener('click', async function () {
            try {
                await navigator.clipboard.writeText(window.location.href);
                button.textContent = 'Link copied';
            } catch (_) {
                button.textContent = 'Copy the address from your browser';
            }
        });
    });
}());
