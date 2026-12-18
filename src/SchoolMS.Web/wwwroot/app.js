// Downloads a file generated on the server (PDF / Excel) without leaving the page.
window.schoolms = {
    downloadFile: function (fileName, contentType, base64) {
        const link = document.createElement('a');
        link.href = 'data:' + contentType + ';base64,' + base64;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
    },
    copyText: function (text) {
        if (navigator.clipboard && window.isSecureContext) return navigator.clipboard.writeText(text).then(() => true);
        // LAN over plain http: the async clipboard API is unavailable, fall back to a hidden textarea.
        const area = document.createElement('textarea');
        area.value = text; area.style.position = 'fixed'; area.style.opacity = '0';
        document.body.appendChild(area); area.select();
        const ok = document.execCommand('copy');
        area.remove();
        return ok;
    },
    // Opens a PDF in a new tab for printing.
    openPdf: function (base64) {
        const bytes = Uint8Array.from(atob(base64), c => c.charCodeAt(0));
        const url = URL.createObjectURL(new Blob([bytes], { type: 'application/pdf' }));
        window.open(url, '_blank');
        setTimeout(() => URL.revokeObjectURL(url), 60000);
    }
};

// Any element with data-print opens the browser's print dialog (used by report pages).
document.addEventListener('click', e => {
    if (e.target instanceof Element && e.target.closest('[data-print]')) window.print();
});

// Marks entry: Enter (or arrow down/up) moves to the next/previous student's box.
document.addEventListener('keydown', e => {
    const input = e.target;
    if (!(input instanceof HTMLInputElement) || !input.classList.contains('mark-input')) return;
    let target = null;
    if (e.key === 'Enter' || e.key === 'ArrowDown') {
        target = document.getElementById(input.dataset.next);
    } else if (e.key === 'ArrowUp') {
        const n = parseInt(input.id.substring(3), 10);
        target = document.getElementById('mk-' + (n - 1));
    }
    if (!target && e.key === 'Enter') { input.blur(); }
    if (target) {
        e.preventDefault();
        input.dispatchEvent(new Event('change', { bubbles: true }));
        target.focus();
        target.select();
    }
});

// "/" focuses the global search (unless typing in a field already).
document.addEventListener('keydown', e => {
    if (e.key !== '/' || e.ctrlKey || e.metaKey || e.altKey) return;
    const t = e.target;
    if (t instanceof HTMLElement && (t.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(t.tagName))) return;
    const box = document.getElementById('global-search');
    if (box) { e.preventDefault(); box.focus(); }
});
