(() => {
    const notice = document.getElementById('igms-notice');
    const confirmation = document.getElementById('igms-confirm');
    const editor = document.getElementById('igms-editor');
    if (!notice?.showModal || !confirmation || !editor) return;

    // Toast Notification System (Modern Non-blocking UX)
    window.igmsToast = (message, type = 'success', duration) => {
        if (!message) return;
        // Lỗi và cảnh báo hiện lâu hơn để người dùng kịp đọc.
        if (duration === undefined) duration = type === 'danger' || type === 'warning' ? 6000 : 3500;
        const container = document.getElementById('igms-toast-container') || document.body;
        
        const toast = document.createElement('div');
        toast.className = `toast igms-toast igms-toast-${type} show align-items-center border-0 shadow-lg`;
        toast.setAttribute('role', type === 'danger' ? 'alert' : 'status');
        toast.setAttribute('aria-live', type === 'danger' ? 'assertive' : 'polite');
        toast.setAttribute('aria-atomic', 'true');

        const icons = {
            success: 'bi-check-circle-fill text-success',
            danger: 'bi-exclamation-triangle-fill text-danger',
            warning: 'bi-exclamation-circle-fill text-warning',
            info: 'bi-info-circle-fill text-info'
        };
        const iconClass = icons[type] || icons.info;

        toast.innerHTML = `
            <div class="d-flex p-3 align-items-center">
                <i class="bi ${iconClass} fs-5 me-3 flex-shrink-0" aria-hidden="true"></i>
                <div class="toast-body p-0 flex-grow-1 text-break lh-sm"></div>
                <button type="button" class="btn-close ms-2 me-0 p-1 flex-shrink-0" aria-label="Đóng"></button>
            </div>
            <div class="igms-toast-progress"><div class="igms-toast-progress-bar"></div></div>
        `;

        // Nội dung có thể chứa dữ liệu người dùng nhập (mã thiết bị, tên vườn): luôn gán dạng chữ, không dạng HTML.
        toast.querySelector('.toast-body').textContent = String(message);

        const progressBar = toast.querySelector('.igms-toast-progress-bar');
        if (progressBar && duration > 0) {
            progressBar.style.animationDuration = `${duration}ms`;
        }

        let timeoutId = null;
        let remainingTime = duration;
        let startTime = Date.now();

        const closeToast = () => {
            if (toast.classList.contains('igms-toast-hiding')) return;
            toast.classList.add('igms-toast-hiding');
            toast.addEventListener('animationend', () => {
                toast.remove();
            }, { once: true });
            setTimeout(() => toast.remove(), 400);
        };

        const startTimer = (ms) => {
            if (ms <= 0) return;
            startTime = Date.now();
            if (progressBar) progressBar.style.animationPlayState = 'running';
            timeoutId = setTimeout(closeToast, ms);
        };

        const pauseTimer = () => {
            if (timeoutId) {
                clearTimeout(timeoutId);
                timeoutId = null;
                remainingTime -= (Date.now() - startTime);
                if (progressBar) progressBar.style.animationPlayState = 'paused';
            }
        };

        toast.addEventListener('mouseenter', pauseTimer);
        toast.addEventListener('mouseleave', () => startTimer(remainingTime));
        toast.addEventListener('focusin', pauseTimer);
        toast.addEventListener('focusout', () => startTimer(remainingTime));

        toast.querySelector('.btn-close').addEventListener('click', closeToast);

        container.appendChild(toast);
        startTimer(duration);
    };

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
    window.igmsModalNotice = (message, error = false) => {
        if (!message) return;
        pendingNotices.push({ message, error });
        showNextNotice();
    };
    window.igmsNotify = (message, error = false) => {
        if (!message) return;
        // Non-blocking toast default
        window.igmsToast(message, error ? 'danger' : 'success');
    };
    notice.addEventListener('close', showNextNotice);
    const flash = document.getElementById('igms-flash');
    if (flash) {
        if (flash.dataset.error) window.igmsNotify(flash.dataset.error, true);
        if (flash.dataset.warning) window.igmsToast(flash.dataset.warning, 'warning');
        if (flash.dataset.success) window.igmsNotify(flash.dataset.success);
    }

    const confirmSymbol = confirmation.querySelector('.igms-dialog-symbol');
    const confirmCancel = confirmation.querySelector('button[value="cancel"]');
    function setConfirmTone(tone) {
        if (!confirmSymbol) return;
        confirmSymbol.className = 'igms-dialog-symbol ' + (tone === 'danger' ? 'igms-dialog-danger' : tone === 'info' ? 'igms-dialog-info' : 'igms-dialog-warning');
        confirmSymbol.textContent = tone === 'info' ? 'i' : '!';
    }

    /**
     * Hộp xác nhận của IGMS thay cho window.confirm của trình duyệt.
     * Trả về Promise<boolean>: true khi người dùng bấm nút xác nhận.
     * tone: 'warning' (mặc định), 'danger' (thao tác mất dữ liệu, nút đỏ), 'info'.
     * Đặt confirmText rỗng ('') để hiện dạng thông báo một nút.
     */
    window.igmsConfirm = ({ title, message, confirmText = 'Xác nhận', cancelText = 'Hủy', tone = 'warning' } = {}) =>
        new Promise(resolve => {
            if (confirmation.open) { resolve(false); return; }
            confirmation.querySelector('h2').textContent = title || 'Xác nhận thao tác';
            confirmation.querySelector('p').textContent = message || '';
            const button = document.getElementById('igms-confirm-submit');
            const singleButton = confirmText === '';
            button.hidden = singleButton;
            button.textContent = confirmText || 'Xác nhận';
            button.className = 'btn ' + (tone === 'danger' ? 'igms-btn-danger' : 'igms-btn-primary');
            if (confirmCancel) {
                confirmCancel.textContent = singleButton ? 'Đã hiểu' : cancelText;
                confirmCancel.className = 'btn ' + (singleButton ? 'igms-btn-primary' : 'igms-btn-secondary');
            }
            setConfirmTone(tone);
            // Khi mở trên một modal Bootstrap, tạm tắt bẫy focus của modal để bấm được nút trong hộp xác nhận.
            const traps = [...document.querySelectorAll('.modal.show')]
                .map(el => window.bootstrap?.Modal?.getInstance(el)?._focustrap)
                .filter(trap => trap?.deactivate);
            traps.forEach(trap => trap.deactivate());
            confirmation.returnValue = '';
            confirmation.addEventListener('close', () => {
                const accepted = confirmation.returnValue === 'confirm';
                confirmation.returnValue = '';
                traps.forEach(trap => trap.activate());
                button.hidden = false;
                if (confirmCancel) { confirmCancel.textContent = 'Hủy'; confirmCancel.className = 'btn igms-btn-secondary'; }
                resolve(accepted);
            }, { once: true });
            confirmation.showModal();
        });
    /** Thông báo một nút của IGMS thay cho window.alert. */
    window.igmsAlert = ({ title = 'Cần kiểm tra lại', message, tone = 'warning' } = {}) =>
        window.igmsConfirm({ title, message, confirmText: '', tone }).then(() => undefined);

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
        setConfirmTone(form.dataset.confirmDanger === 'true' ? 'danger' : 'warning');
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
        window.initChoices?.();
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
