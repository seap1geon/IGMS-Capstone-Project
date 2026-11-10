(() => {
    const notice = document.getElementById('igms-notice');
    const confirmation = document.getElementById('igms-confirm');
    const editor = document.getElementById('igms-editor');
    if (!notice?.showModal || !confirmation || !editor) return;

    const pendingNotices = [];
    function showNextNotice() {
        if (notice.open || !pendingNotices.length) return;
        const { message, error } = pendingNotices.shift();
        notice.querySelector('h2').textContent = error ? 'Cần kiểm tra lại' : 'Thông báo';
        notice.querySelector('p').textContent = message;
        const symbol = notice.querySelector('[data-notice-symbol]');
        symbol.textContent = error ? '!' : '✓';
        symbol.classList.toggle('igms-dialog-error', error);
        notice.showModal();
    }
    window.igmsNotify = (message, error = false) => {
        if (!message) return;
        pendingNotices.push({ message, error });
        showNextNotice();
    };
    notice.addEventListener('close', showNextNotice);
    const flash = document.getElementById('igms-flash');
    if (flash) {
        window.igmsNotify(flash.dataset.error, true);
        window.igmsNotify(flash.dataset.success);
    }

    const confirmed = new WeakSet();
    document.addEventListener('submit', event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-igms-confirm') || confirmed.has(form)) return;
        if (event.defaultPrevented) return;
        event.preventDefault();
        if (confirmation.open) return;
        confirmation.querySelector('h2').textContent = form.dataset.confirmTitle || 'Xác nhận thao tác';
        confirmation.querySelector('p').textContent = form.dataset.igmsConfirm;
        const button = document.getElementById('igms-confirm-submit');
        button.textContent = form.dataset.confirmAction || 'Xác nhận';
        button.className = 'btn ' + (form.dataset.confirmDanger === 'true' ? 'igms-btn-danger' : 'igms-btn-primary');
        confirmation.returnValue = '';
        const submitter = event.submitter;
        confirmation.addEventListener('close', () => {
            if (confirmation.returnValue !== 'confirm' || !form.isConnected) return;
            confirmed.add(form);
            try { form.requestSubmit(submitter || undefined); }
            finally { confirmed.delete(form); }
        }, { once: true });
        confirmation.showModal();
    });

    const title = document.getElementById('igms-editor-title');
    const status = document.getElementById('igms-editor-status');
    const content = document.getElementById('igms-editor-form');
    const closeButton = editor.querySelector('[data-close-dialog]');
    const headers = { 'X-IGMS-Editor': '1' };
    let request;
    let saving = false;

    function setStatus(message) {
        status.textContent = message;
        status.hidden = !message;
    }
    function renderForm(html) {
        const form = new DOMParser().parseFromString(html, 'text/html').querySelector('form[data-igms-editor]');
        if (!form) throw new Error('Không đọc được biểu mẫu.');
        title.textContent = form.dataset.igmsEditor;
        content.replaceChildren(form);
        window.jQuery?.validator?.unobtrusive?.parse(form);
        setStatus('');
        const invalid = form.querySelector('.input-validation-error, .validation-summary-errors');
        if (invalid?.matches('.validation-summary-errors')) invalid.tabIndex = -1;
        (invalid || form.querySelector('input:not([type="hidden"]):not([readonly]), select, textarea'))?.focus();
    }
    function responseMessage(response) {
        if (response.redirected || response.status === 401 || response.status === 403) {
            return 'Phiên đăng nhập đã hết hạn hoặc bạn không có quyền. Tải lại trang để tiếp tục.';
        }
        if (response.status === 429) return 'Bạn thao tác quá nhanh. Vui lòng thử lại sau.';
        if (response.status === 404) return 'Không tìm thấy thông tin này. Vui lòng tải lại danh sách.';
        return 'Không thể hoàn tất thao tác. Vui lòng thử lại.';
    }
    async function loadEditor(link) {
        request?.abort();
        const currentRequest = new AbortController();
        request = currentRequest;
        title.textContent = link.textContent.trim() || link.getAttribute('aria-label') || 'Thông tin';
        content.replaceChildren();
        setStatus('Đang tải biểu mẫu…');
        editor.showModal();
        try {
            const response = await fetch(link.href, { headers, signal: currentRequest.signal });
            if (response.redirected || !response.ok) throw new Error(responseMessage(response));
            const html = await response.text();
            if (!currentRequest.signal.aborted && editor.open) renderForm(html);
        } catch (error) {
            if (currentRequest.signal.aborted) return;
            setStatus(error.message || 'Không thể tải biểu mẫu.');
            const fallback = document.createElement('a');
            fallback.href = link.href;
            fallback.className = 'btn igms-btn-secondary mt-3';
            fallback.textContent = 'Mở trang biểu mẫu';
            content.append(fallback);
        }
    }
    document.addEventListener('click', event => {
        const link = event.target.closest('a[data-igms-editor-link]');
        if (link && !event.defaultPrevented && event.button === 0 && !event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey &&
            new URL(link.href).origin === location.origin) {
            event.preventDefault();
            if (!editor.open) void loadEditor(link);
        }
        const opener = event.target.closest('[data-open-dialog]');
        if (opener) document.getElementById(opener.dataset.openDialog)?.showModal();
        const closer = event.target.closest('[data-close-dialog]');
        if (closer) closer.closest('dialog')?.close();
    });
    editor.addEventListener('click', event => {
        if (!event.target.closest('[data-editor-cancel]')) return;
        event.preventDefault();
        if (!saving) editor.close();
    });
    editor.addEventListener('cancel', event => { if (saving) event.preventDefault(); });
    editor.addEventListener('close', () => {
        request?.abort();
        content.replaceChildren();
    });
    editor.addEventListener('submit', async event => {
        const form = event.target;
        if (!form.matches('form[data-igms-editor]') || event.defaultPrevented) return;
        event.preventDefault();
        if (saving) return;
        saving = true;
        const button = event.submitter || form.querySelector('button[type="submit"]');
        closeButton.disabled = true;
        if (button) button.disabled = true;
        form.setAttribute('aria-busy', 'true');
        setStatus('Đang lưu…');
        try {
            const response = await fetch(form.action, { method: 'POST', headers, body: new FormData(form) });
            if (response.redirected || !response.ok) throw new Error(responseMessage(response));
            if (response.status === 204) {
                location.reload();
                return;
            }
            renderForm(await response.text());
        } catch (error) {
            setStatus(error.message || 'Không thể lưu biểu mẫu.');
        } finally {
            saving = false;
            closeButton.disabled = false;
            if (button) button.disabled = false;
            form.removeAttribute('aria-busy');
        }
    });
})();
