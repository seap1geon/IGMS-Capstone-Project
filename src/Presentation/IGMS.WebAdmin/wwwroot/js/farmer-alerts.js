(() => {
    const root = document.getElementById('farmer-alerts');
    const list = document.getElementById('alerts-container');
    const status = document.getElementById('alerts-status');
    const pagination = document.getElementById('alerts-pagination');
    const previous = document.getElementById('alerts-prev');
    const next = document.getElementById('alerts-next');
    const refresh = document.getElementById('reload-alerts');
    const filter = document.getElementById('alerts-filter');
    const detail = document.getElementById('alert-detail');
    const acknowledge = document.getElementById('acknowledge-alert');
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    let page = 1;
    let lastPage = 1;
    let selected;
    let loading = false;
    let saving = false;

    function actionLabel(alert) {
        return alert.isAcknowledged ? 'Mở lại cảnh báo' : 'Đánh dấu đã xử lý';
    }

    function metadata(alert) {
        const time = new Date(alert.triggeredAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' });
        return [alert.severity, alert.deviceId, time, alert.recoveredAt ? 'Chỉ số đã hồi phục' : '', alert.isAcknowledged ? 'Đã xử lý' : 'Chưa xử lý'].filter(Boolean).join(' · ');
    }
    function formatAlertMessage(alert) {
        if (!alert.message) return '';
        let msg = alert.message;
        msg = msg.replace('Soil moisture is below the irrigation threshold:', 'Độ ẩm đất thấp hơn ngưỡng tưới:');
        msg = msg.replace('Soil moisture is above the safe range:', 'Độ ẩm đất vượt ngưỡng an toàn:');
        msg = msg.replace('Air temperature is above the safe range:', 'Nhiệt độ không khí cao hơn ngưỡng an toàn:');
        msg = msg.replace('Air temperature is below the safe range:', 'Nhiệt độ không khí thấp hơn ngưỡng an toàn:');
        msg = msg.replace('Relative humidity is below the safe range:', 'Độ ẩm không khí thấp hơn ngưỡng an toàn:');
        msg = msg.replace('Relative humidity is above the safe range:', 'Độ ẩm không khí cao hơn ngưỡng an toàn:');
        msg = msg.replace('Canopy light is below the safe range:', 'Cường độ ánh sáng thấp hơn ngưỡng an toàn:');
        msg = msg.replace('Canopy light is above the safe range:', 'Cường độ ánh sáng cao hơn ngưỡng an toàn:');
        msg = msg.replace('Device battery is low:', 'Dung lượng pin thiết bị thấp:');
        msg = msg.replace('Device radio signal is weak:', 'Tín hiệu sóng vô tuyến yếu:');
        msg = msg.replace('Device has not sent any telemetry for more than 15 minutes.', 'Thiết bị không gửi tín hiệu quan trắc trong hơn 15 phút qua.');
        msg = msg.replace('Warning threshold:', 'Ngưỡng cảnh báo:');
        msg = msg.replace('critical threshold:', 'Ngưỡng nguy cấp:');
        return msg;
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
        message.textContent = formatAlertMessage(alert);
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn igms-btn-secondary';
        button.textContent = 'Xem chi tiết';
        button.addEventListener('click', () => {
            selected = alert;
            document.getElementById('alert-detail-title').textContent = alert.alertType;
            document.getElementById('alert-detail-meta').textContent = metadata(alert);
            document.getElementById('alert-detail-text').textContent = message.textContent;
            acknowledge.textContent = actionLabel(alert);
            detail.showModal();
        });
        const update = document.createElement('button');
        update.type = 'button';
        update.className = 'btn igms-btn-secondary';
        update.textContent = actionLabel(alert);
        update.addEventListener('click', () => changeStatus(alert, update));
        const actions = document.createElement('div');
        actions.className = 'd-flex flex-wrap gap-2';
        actions.append(button, update);
        info.append(heading, meta, message);
        card.append(info, actions);
        return card;
    }
    async function load(requestedPage) {
        if (loading) return;
        loading = true;
        filter.disabled = refresh.disabled = previous.disabled = next.disabled = true;
        status.textContent = 'Đang tải cảnh báo…';
        list.replaceChildren();
        pagination.hidden = true;
        try {
            const url = new URL(root.dataset.alertsUrl, location.href);
            if (filter.value) url.searchParams.set('acknowledged', filter.value);
            url.searchParams.set('pageSize', '10');
            async function fetchPage(pageNumber) {
                url.searchParams.set('page', pageNumber);
                const response = await fetch(url);
                if (response.redirected || !response.ok) throw new Error();
                return response.json();
            }
            let result = await fetchPage(requestedPage);
            lastPage = Math.max(1, Math.ceil(result.totalCount / result.pageSize));
            if (!result.items.length && requestedPage > lastPage) {
                requestedPage = lastPage;
                result = await fetchPage(requestedPage);
            }
            page = requestedPage;
            for (const alert of result.items) list.append(renderAlert(alert));
            status.textContent = result.totalCount
                ? result.totalCount + ' cảnh báo · Trang ' + page
                : 'Hiện không có cảnh báo nào trong bộ lọc này.';
            const unread = filter.value === 'false' ? result.totalCount : await unreadCount().catch(() => null);
            if (unread != null) {
                document.querySelectorAll('#alert-counter, .alert-counter-mobile').forEach(counter => {
                    counter.textContent = unread;
                    counter.style.display = unread ? '' : 'none';
                });
            }
            pagination.hidden = result.totalCount <= result.pageSize;
            previous.disabled = page <= 1;
            next.disabled = page * result.pageSize >= result.totalCount;
        } catch {
            status.textContent = 'Không thể tải cảnh báo. Chọn Làm mới để thử lại.';
        } finally {
            filter.disabled = refresh.disabled = false;
            loading = false;
        }
    }
    async function unreadCount() {
        const url = new URL(root.dataset.alertsUrl, location.href);
        url.searchParams.set('acknowledged', 'false');
        url.searchParams.set('pageSize', '1');
        const response = await fetch(url);
        return response.ok && !response.redirected ? (await response.json()).totalCount : null;
    }
    async function changeStatus(alert, button) {
        if (!alert || loading || saving) return;
        saving = true;
        filter.disabled = refresh.disabled = previous.disabled = next.disabled = true;
        button.disabled = true;
        button.textContent = 'Đang lưu…';
        try {
            const url = new URL(root.dataset.acknowledgeUrl, location.href);
            url.searchParams.set('id', alert.id);
            url.searchParams.set('unresolve', String(alert.isAcknowledged));
            const response = await fetch(url, { method: 'POST', headers: { RequestVerificationToken: token } });
            if (response.redirected || !response.ok) throw new Error();
            if (detail.open) detail.close();
            window.igmsNotify(alert.isAcknowledged ? 'Đã mở lại cảnh báo.' : 'Đã đánh dấu cảnh báo là đã xử lý.');
            await load(page);
        } catch {
            window.igmsNotify('Không thể xác nhận cảnh báo. Vui lòng thử lại.', true);
        } finally {
            saving = false;
            button.disabled = false;
            button.textContent = actionLabel(alert);
            filter.disabled = refresh.disabled = false;
            if (!pagination.hidden) {
                previous.disabled = page <= 1;
                next.disabled = page >= lastPage;
            }
        }
    }
    acknowledge.addEventListener('click', () => changeStatus(selected, acknowledge));
    detail.addEventListener('cancel', event => { if (acknowledge.disabled) event.preventDefault(); });
    filter.addEventListener('change', () => load(1));
    refresh.addEventListener('click', () => load(page));
    previous.addEventListener('click', () => load(page - 1));
    next.addEventListener('click', () => load(page + 1));
    void load(1);
})();
