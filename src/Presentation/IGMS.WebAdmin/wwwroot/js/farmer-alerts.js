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

    function actionIcon(alert) {
        return alert.isAcknowledged ? 'bi-arrow-counterclockwise' : 'bi-check2-circle';
    }

    function severityBadge(severity) {
        const s = (severity || '').toLowerCase();
        if (s === 'critical' || s === 'danger' || s === 'high') {
            return `<span class="badge bg-danger-subtle text-danger border border-danger-subtle"><i class="bi bi-exclamation-octagon me-1" aria-hidden="true"></i>${severity}</span>`;
        }
        if (s === 'warning' || s === 'medium') {
            return `<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle"><i class="bi bi-exclamation-triangle me-1" aria-hidden="true"></i>${severity}</span>`;
        }
        return `<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle"><i class="bi bi-info-circle me-1" aria-hidden="true"></i>${severity || 'Info'}</span>`;
    }

    function statusBadge(isAcknowledged) {
        if (isAcknowledged) {
            return '<span class="badge bg-success-subtle text-success border border-success-subtle"><i class="bi bi-check-circle me-1" aria-hidden="true"></i>Đã xử lý</span>';
        }
        return '<span class="badge bg-secondary-subtle text-secondary border border-secondary-subtle"><i class="bi bi-clock me-1" aria-hidden="true"></i>Chưa xử lý</span>';
    }

    function metadata(alert) {
        const time = new Date(alert.triggeredAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' });
        return [alert.deviceId, time].filter(Boolean).join(' · ');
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

    function renderSkeleton() {
        list.replaceChildren();
        for (let i = 0; i < 3; i++) {
            const card = document.createElement('article');
            card.className = 'rounded-4 border p-3 skeleton-card shadow-sm d-flex flex-wrap gap-3 justify-content-between align-items-start';
            card.innerHTML = `
                <div class="flex-grow-1" style="min-width: 250px;">
                    <div class="d-flex align-items-center gap-2 mb-2">
                        <div class="skeleton skeleton-title" style="width: 35%; margin-bottom: 0;"></div>
                        <div class="skeleton" style="width: 4.5rem; height: 1.25rem; border-radius: 1rem;"></div>
                        <div class="skeleton" style="width: 4.5rem; height: 1.25rem; border-radius: 1rem;"></div>
                    </div>
                    <div class="skeleton skeleton-text" style="width: 45%; margin-bottom: 0.5rem;"></div>
                    <div class="skeleton skeleton-text" style="width: 85%;"></div>
                    <div class="skeleton skeleton-text" style="width: 60%;"></div>
                </div>
                <div class="d-flex flex-wrap gap-2">
                    <div class="skeleton skeleton-btn" style="width: 110px;"></div>
                    <div class="skeleton skeleton-btn" style="width: 140px;"></div>
                </div>
            `;
            list.append(card);
        }
    }

    function renderAlert(alert) {
        const card = document.createElement('article');
        card.className = 'rounded-4 border p-3 d-flex flex-wrap gap-3 justify-content-between align-items-start shadow-sm transition-all';
        if (!alert.isAcknowledged) {
            card.style.borderLeft = '4px solid var(--igms-danger, #ef4444)';
        }

        const info = document.createElement('div');
        info.className = 'flex-grow-1 text-break';

        const headerDiv = document.createElement('div');
        headerDiv.className = 'd-flex flex-wrap align-items-center gap-2 mb-1';

        const heading = document.createElement('h2');
        heading.className = 'h6 fw-bold mb-0';
        heading.textContent = alert.alertType;

        headerDiv.append(heading);
        headerDiv.insertAdjacentHTML('beforeend', severityBadge(alert.severity));
        headerDiv.insertAdjacentHTML('beforeend', statusBadge(alert.isAcknowledged));

        const meta = document.createElement('p');
        meta.className = 'text-muted small mb-2';
        meta.innerHTML = `<i class="bi bi-clock me-1" aria-hidden="true"></i>${metadata(alert)}`;

        const message = document.createElement('p');
        message.className = 'mb-0';
        message.textContent = formatAlertMessage(alert);

        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn igms-btn-secondary';
        button.innerHTML = '<i class="bi bi-eye me-1" aria-hidden="true"></i>Xem chi tiết';
        button.addEventListener('click', () => {
            selected = alert;
            document.getElementById('alert-detail-title').textContent = alert.alertType;
            document.getElementById('alert-detail-meta').textContent = [alert.severity, metadata(alert), alert.isAcknowledged ? 'Đã xử lý' : 'Chưa xử lý'].filter(Boolean).join(' · ');
            document.getElementById('alert-detail-text').textContent = message.textContent;
            acknowledge.innerHTML = `<i class="bi ${actionIcon(alert)} me-1" aria-hidden="true"></i>${actionLabel(alert)}`;
            detail.showModal();
        });

        const update = document.createElement('button');
        update.type = 'button';
        update.className = alert.isAcknowledged ? 'btn igms-btn-secondary' : 'btn igms-btn-primary';
        update.innerHTML = `<i class="bi ${actionIcon(alert)} me-1" aria-hidden="true"></i>${actionLabel(alert)}`;
        update.addEventListener('click', () => changeStatus(alert, update));

        const actions = document.createElement('div');
        actions.className = 'd-flex flex-wrap gap-2';
        actions.append(button, update);

        info.append(headerDiv, meta, message);
        card.append(info, actions);
        return card;
    }

    async function load(requestedPage) {
        if (loading) return;
        loading = true;
        filter.disabled = refresh.disabled = previous.disabled = next.disabled = true;
        status.textContent = 'Đang tải cảnh báo…';
        renderSkeleton();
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
            list.replaceChildren();

            if (!result.items.length) {
                const empty = document.createElement('div');
                empty.className = 'igms-empty-state card rounded-4 border p-5 text-center';
                empty.innerHTML = `
                    <div class="igms-empty-icon mb-3">
                        <i class="bi bi-bell-slash text-muted" style="font-size: 3rem;"></i>
                    </div>
                    <h3 class="h5 fw-bold mb-2">Không có cảnh báo nào</h3>
                    <p class="text-muted mb-0">Hệ thống đang hoạt động an toàn và không ghi nhận sự cố bất thường.</p>
                `;
                list.append(empty);
            } else {
                for (const alert of result.items) list.append(renderAlert(alert));
            }

            status.textContent = result.totalCount
                ? `${result.totalCount} cảnh báo · Trang ${page} / ${lastPage}`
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
            list.replaceChildren();
            const errBox = document.createElement('div');
            errBox.className = 'card rounded-4 border border-danger-subtle p-4 text-center';
            errBox.innerHTML = `
                <i class="bi bi-exclamation-triangle text-danger mb-2" style="font-size: 2rem;"></i>
                <h3 class="h6 fw-bold text-danger mb-1">Mất kết nối máy chủ</h3>
                <p class="text-muted small mb-3">Không thể tải dữ liệu cảnh báo từ hệ thống.</p>
                <div>
                    <button type="button" class="btn igms-btn-primary btn-sm" id="btn-retry-alerts">
                        <i class="bi bi-arrow-clockwise me-1"></i>Thử lại ngay
                    </button>
                </div>
            `;
            list.append(errBox);
            document.getElementById('btn-retry-alerts')?.addEventListener('click', () => load(requestedPage));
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
        const originalHtml = button.innerHTML;
        button.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span> Đang lưu…';
        try {
            const url = new URL(root.dataset.acknowledgeUrl, location.href);
            url.searchParams.set('id', alert.id);
            url.searchParams.set('unresolve', String(alert.isAcknowledged));
            const response = await fetch(url, { method: 'POST', headers: { RequestVerificationToken: token } });
            if (response.redirected || !response.ok) throw new Error();
            if (detail.open) detail.close();
            const msg = alert.isAcknowledged ? 'Đã mở lại cảnh báo.' : 'Đã đánh dấu cảnh báo là đã xử lý.';
            if (window.igmsToast) {
                window.igmsToast(msg, 'success');
            } else if (window.igmsNotify) {
                window.igmsNotify(msg);
            }
            await load(page);
        } catch {
            const errMsg = 'Không thể xác nhận cảnh báo. Vui lòng thử lại.';
            if (window.igmsToast) {
                window.igmsToast(errMsg, 'danger');
            } else if (window.igmsNotify) {
                window.igmsNotify(errMsg, true);
            }
            button.innerHTML = originalHtml;
        } finally {
            saving = false;
            button.disabled = false;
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
