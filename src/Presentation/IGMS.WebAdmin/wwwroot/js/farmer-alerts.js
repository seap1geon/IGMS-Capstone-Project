(() => {
    const root = document.getElementById('farmer-alerts');
    const list = document.getElementById('alerts-container');
    const status = document.getElementById('alerts-status');
    const pagination = document.getElementById('alerts-pagination');
    const previous = document.getElementById('alerts-prev');
    const next = document.getElementById('alerts-next');
    const refresh = document.getElementById('reload-alerts');
    const detail = document.getElementById('alert-detail');
    const acknowledge = document.getElementById('acknowledge-alert');
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    let page = 1;
    let selected;
    let loading = false;

    function metadata(alert) {
        return [alert.severity, alert.deviceId, new Date(alert.triggeredAt).toLocaleString('vi-VN')].filter(Boolean).join(' · ');
    }
    function renderAlert(alert) {
        const card = document.createElement('article');
        card.className = 'rounded-4 border p-3 d-flex flex-wrap gap-3 justify-content-between align-items-start';
        const info = document.createElement('div');
        info.className = 'flex-grow-1 text-break';
        const heading = document.createElement('h2');
        heading.className = 'h6 fw-bold mb-1';
        heading.textContent = alert.alertType;
        const meta = document.createElement('p');
        meta.className = 'text-muted small mb-2';
        meta.textContent = metadata(alert);
        const message = document.createElement('p');
        message.className = 'mb-0';
        message.textContent = alert.message;
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn igms-btn-secondary';
        button.textContent = 'Xem chi tiết';
        button.addEventListener('click', () => {
            selected = alert;
            document.getElementById('alert-detail-title').textContent = alert.alertType;
            document.getElementById('alert-detail-meta').textContent = metadata(alert);
            document.getElementById('alert-detail-text').textContent = alert.message;
            detail.showModal();
        });
        info.append(heading, meta, message);
        card.append(info, button);
        return card;
    }
    async function load(requestedPage) {
        if (loading) return;
        loading = true;
        refresh.disabled = previous.disabled = next.disabled = true;
        status.textContent = 'Đang tải cảnh báo…';
        list.replaceChildren();
        pagination.hidden = true;
        try {
            const url = new URL(root.dataset.alertsUrl, location.href);
            url.searchParams.set('acknowledged', 'false');
            async function fetchPage(pageNumber) {
                url.searchParams.set('page', pageNumber);
                const response = await fetch(url);
                if (response.redirected || !response.ok) throw new Error();
                return response.json();
            }
            let result = await fetchPage(requestedPage);
            const lastPage = Math.max(1, Math.ceil(result.totalCount / result.pageSize));
            if (!result.items.length && requestedPage > lastPage) {
                requestedPage = lastPage;
                result = await fetchPage(requestedPage);
            }
            page = requestedPage;
            for (const alert of result.items) list.append(renderAlert(alert));
            status.textContent = result.totalCount
                ? result.totalCount + ' cảnh báo chưa xử lý · Trang ' + page
                : 'Hiện không có cảnh báo nào cần xử lý.';
            document.querySelectorAll('#alert-counter, .alert-counter-mobile').forEach(counter => {
                counter.textContent = result.totalCount;
                counter.style.display = result.totalCount ? '' : 'none';
            });
            pagination.hidden = result.totalCount <= result.pageSize;
            previous.disabled = page <= 1;
            next.disabled = page * result.pageSize >= result.totalCount;
        } catch {
            status.textContent = 'Không thể tải cảnh báo. Chọn Làm mới để thử lại.';
        } finally {
            refresh.disabled = false;
            loading = false;
        }
    }
    acknowledge.addEventListener('click', async () => {
        if (!selected || acknowledge.disabled) return;
        acknowledge.disabled = true;
        acknowledge.textContent = 'Đang lưu…';
        try {
            const url = new URL(root.dataset.acknowledgeUrl, location.href);
            url.searchParams.set('id', selected.id);
            const response = await fetch(url, { method: 'POST', headers: { RequestVerificationToken: token } });
            if (response.redirected || !response.ok) throw new Error();
            detail.close();
            window.igmsNotify('Đã đánh dấu cảnh báo là đã xử lý.');
            await load(page);
        } catch {
            window.igmsNotify('Không thể xác nhận cảnh báo. Vui lòng thử lại.', true);
        } finally {
            acknowledge.disabled = false;
            acknowledge.textContent = 'Đánh dấu đã xử lý';
        }
    });
    detail.addEventListener('cancel', event => { if (acknowledge.disabled) event.preventDefault(); });
    refresh.addEventListener('click', () => load(page));
    previous.addEventListener('click', () => load(page - 1));
    next.addEventListener('click', () => load(page + 1));
    void load(1);
})();
