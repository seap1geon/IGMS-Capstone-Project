(() => {
    const form = document.getElementById('login-form');
    const button = document.getElementById('btn-login');
    const feedback = document.getElementById('login-feedback');
    let submitting = false;

    function setSubmitting(value) {
        submitting = value;
        button.disabled = value;
        button.classList.toggle('loading', value);
        form.setAttribute('aria-busy', String(value));
    }

    function showError(message) {
        feedback.textContent = message;
        feedback.hidden = false;
    }

    // Unobtrusive validation attaches its submit listener before this one.
    form.addEventListener('submit', async event => {
        if (submitting) {
            event.preventDefault();
            return;
        }
        if (event.defaultPrevented || !form.checkValidity()) return;

        event.preventDefault();
        feedback.hidden = true;
        feedback.textContent = '';
        form.querySelector('.validation-summary-errors')?.setAttribute('hidden', '');
        setSubmitting(true);
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 20000);
        let navigating = false;

        try {
            const response = await fetch(form.action, {
                method: 'POST',
                headers: { Accept: 'application/json' },
                body: new FormData(form),
                redirect: 'error',
                signal: controller.signal
            });
            if (response.status === 429) {
                showError('Bạn đã thử đăng nhập quá nhiều lần. Vui lòng đợi một phút rồi thử lại.');
                return;
            }

            const data = response.headers.get('Content-Type')?.includes('application/json')
                ? await response.json()
                : null;
            if (response.ok && data?.redirectUrl) {
                location.assign(data.redirectUrl);
                navigating = true;
                return;
            }
            showError(data?.message || (response.status === 400
                ? 'Phiên đăng nhập đã hết hạn. Vui lòng tải lại trang rồi thử lại.'
                : 'Không thể hoàn tất đăng nhập. Vui lòng thử lại.'));
        } catch {
            showError('Không nhận được phản hồi đăng nhập. Vui lòng kiểm tra kết nối rồi thử lại.');
        } finally {
            clearTimeout(timeout);
            if (!navigating) setSubmitting(false);
        }
    });

    window.addEventListener('pageshow', event => {
        if (event.persisted) setSubmitting(false);
    });
})();
