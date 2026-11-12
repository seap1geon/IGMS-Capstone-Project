(() => {
    const inbox = document.getElementById('notification-inbox');
    if (!inbox) return;

    const toggle = inbox.querySelector('#notification-toggle');
    const badge = inbox.querySelector('[data-notification-count]');
    const list = inbox.querySelector('[data-notification-list]');
    const status = inbox.querySelector('[data-notification-status]');
    const readAll = inbox.querySelector('[data-notification-read-all]');
    const pagination = inbox.querySelector('[data-notification-pages]');
    const previous = inbox.querySelector('[data-notification-prev]');
    const next = inbox.querySelector('[data-notification-next]');
    const pageLabel = inbox.querySelector('[data-notification-page]');
    const critical = document.getElementById('critical-notification');
    const criticalTitle = critical.querySelector('h2');
    const criticalContext = critical.querySelector('[data-critical-context]');
    const criticalExtra = critical.querySelector('[data-critical-extra]');
    const criticalAnnouncement = document.querySelector('[data-critical-announcement]');
    const details = document.getElementById('notification-details');
    const detailsLink = details.querySelector('[data-details-link]');
    const antiforgery = inbox.querySelector('input[name="__RequestVerificationToken"]').value;
    const titles = {
        DeviceOffline: 'Thiết bị ngừng gửi dữ liệu',
        SoilMoistureLow: 'Độ ẩm đất thấp',
        SoilMoistureHigh: 'Độ ẩm đất cao',
        AirTemperatureLow: 'Nhiệt độ không khí thấp',
        AirTemperatureHigh: 'Nhiệt độ không khí cao',
        AirHumidityLow: 'Độ ẩm không khí thấp',
        AirHumidityHigh: 'Độ ẩm không khí cao',
        LightLow: 'Cường độ ánh sáng thấp',
        LightHigh: 'Cường độ ánh sáng cao',
        BatteryLow: 'Pin thiết bị yếu',
        RssiWeak: 'Tín hiệu thiết bị yếu'
    };

    const cursorKey = 'igms:critical-notifications:' + inbox.dataset.userId;
    let criticalCursor = null;
    try {
        const savedCursor = sessionStorage.getItem(cursorKey);
        if (savedCursor && /^\d+$/.test(savedCursor)) criticalCursor = savedCursor;
    } catch {
        // The page still deduplicates when browser storage is unavailable.
    }

    let page = 1;
    let requestedPage = 1;
    let pendingCritical = false;
    let queuedCritical = false;
    let visibleCritical = null;
    let criticalTotal = 0;
    let listRequest = 0;
    let renderedItems;
    let countRequest = 0;
    let writing = false;
    let open = false;
    let unreadCount;
    let connection;

    async function request(url, options) {
        const response = await fetch(url, {
            redirect: 'error',
            signal: AbortSignal.timeout(8000),
            headers: { Accept: 'application/json' },
            ...options
        });
        if (!response.ok) throw new Error('Notification request failed');
        return response;
    }

    async function refreshCount(forceList = false) {
        const sequence = ++countRequest;
        try {
            const { count } = await (await request(inbox.dataset.countUrl)).json();
            if (sequence !== countRequest) return;
            const changed = unreadCount !== count;
            unreadCount = count;
            badge.textContent = count > 99 ? '99+' : String(count);
            badge.hidden = count === 0;
            toggle.setAttribute('aria-label', count ? `Thông báo, ${count} chưa đọc` : 'Thông báo');
            readAll.disabled = writing || count === 0;
            if (open && (changed || forceList)) void refreshList();
        } catch {
            if (sequence !== countRequest) return;
            toggle.setAttribute('aria-label', 'Thông báo, chưa lấy được số chưa đọc');
            readAll.disabled = true;
        }
    }

    function element(tag, className, text) {
        const node = document.createElement(tag);
        node.className = className;
        node.textContent = text;
        return node;
    }

    function relatedUrl(item) {
        const url = new URL(inbox.dataset.relatedUrl, location.href);
        if (inbox.dataset.role === 'admin' && item.deviceCode) url.searchParams.set('q', item.deviceCode);
        if (inbox.dataset.role === 'manager') {
            url.searchParams.set('gardenId', item.gardenId);
            if (item.deviceRecordId != null) url.searchParams.set('deviceId', item.deviceRecordId);
        }
        return url;
    }

    function alertTitle(item) {
        return titles[item.type] || 'Cảnh báo';
    }

    function alertContext(item) {
        const date = new Date(item.triggeredAt).toLocaleString('vi-VN');
        return [item.gardenName, item.deviceCode, date].filter(Boolean).join(' · ');
    }

    function relatedLabel() {
        return inbox.dataset.role === 'farmer' ? 'Mở trang cảnh báo' : 'Xem thiết bị';
    }

    function readUrlFor(item) {
        const url = new URL(inbox.dataset.readUrl, location.href);
        url.searchParams.set('id', item.id);
        return url;
    }

    function postRead(url, keepalive = false) {
        return request(url, {
            method: 'POST',
            keepalive,
            body: new URLSearchParams({ __RequestVerificationToken: antiforgery })
        });
    }

    function dismissCritical() {
        if (critical.contains(document.activeElement)) toggle.focus();
        critical.hidden = true;
        criticalAnnouncement.textContent = '';
        visibleCritical = null;
        criticalTotal = 0;
    }

    async function refreshCritical() {
        if (pendingCritical) {
            queuedCritical = true;
            return;
        }

        pendingCritical = true;
        const previousCursor = criticalCursor;
        try {
            const url = new URL(inbox.dataset.criticalUrl, location.href);
            if (previousCursor !== null) url.searchParams.set('afterId', previousCursor);
            const { items, totalCount } = await (await request(url)).json();
            const latest = items[0];
            if (!latest && previousCursor !== null) return;

            criticalCursor = latest?.id ?? '0';
            try {
                sessionStorage.setItem(cursorKey, criticalCursor);
            } catch {
                // The cursor remains available in memory until navigation.
            }

            if (previousCursor === null || !latest) return;
            visibleCritical = latest;
            criticalTotal += totalCount;
            criticalTitle.textContent = alertTitle(latest);
            criticalContext.textContent = alertContext(latest);
            criticalExtra.hidden = criticalTotal <= 1;
            criticalExtra.textContent = criticalTotal > 1
                ? `Còn ${criticalTotal - 1} cảnh báo nghiêm trọng mới trong hộp thông báo.`
                : '';
            critical.hidden = false;
            criticalAnnouncement.textContent = `Nghiêm trọng. ${criticalTitle.textContent}. ${criticalContext.textContent}`;
        } catch {
            // Keep the current alert and retry on the next refresh.
        } finally {
            pendingCritical = false;
            if (queuedCritical) {
                queuedCritical = false;
                if (!document.hidden && !writing) void refreshCritical();
            }
        }
    }

    function renderItem(item) {
        const row = element('li', 'notification-item border-bottom px-3 py-2', '');
        const title = element('h3', 'h6 mb-1', alertTitle(item));
        if (!item.readAt) {
            title.append(element('span', 'badge text-bg-primary ms-2', 'Chưa đọc'));
        }
        const context = alertContext(item);
        const severity = item.severity === 'Critical' ? 'Nghiêm trọng' : item.severity === 'Warning' ? 'Cảnh báo' : '';
        const detail = [severity, item.message].filter(Boolean).join(' · ');
        const actions = element('div', 'd-flex flex-wrap gap-2', '');
        const link = element('a', 'btn btn-sm btn-link px-0', relatedLabel());
        link.href = relatedUrl(item).href;
        actions.append(link);
        if (!item.readAt) {
            const readUrl = readUrlFor(item);
            link.addEventListener('click', () => {
                // Let the destination open even when the read receipt fails.
                void postRead(readUrl, true).catch(() => {});
            });
            const button = element('button', 'btn btn-sm btn-link', 'Đánh dấu đã đọc');
            button.type = 'button';
            button.addEventListener('click', async () => {
                if (await markRead(readUrl) && visibleCritical?.id === item.id) dismissCritical();
            });
            actions.append(button);
        }
        row.append(title, element('p', 'small text-body-secondary mb-1', context),
            element('p', 'small mb-1', detail), actions);
        return row;
    }

    async function refreshList(targetPage = requestedPage) {
        requestedPage = targetPage;
        const sequence = ++listRequest;
        const url = new URL(inbox.dataset.listUrl, location.href);
        url.searchParams.set('page', targetPage);
        list.setAttribute('aria-busy', 'true');
        if (!list.children.length) status.textContent = 'Đang tải thông báo…';
        try {
            const data = await (await request(url)).json();
            if (sequence !== listRequest) return;
            page = data.page;
            requestedPage = page;
            const pages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));
            const itemsKey = JSON.stringify(data.items);
            if (renderedItems !== itemsKey) {
                list.replaceChildren(...data.items.map(renderItem));
                renderedItems = itemsKey;
            }
            status.textContent = data.items.length ? '' : 'Bạn chưa có thông báo.';
            pagination.hidden = pages === 1;
            previous.disabled = page <= 1;
            next.disabled = page >= pages;
            pageLabel.textContent = `${page} / ${pages}`;
        } catch {
            if (sequence !== listRequest) return;
            requestedPage = page;
            status.textContent = 'Chưa tải được thông báo. Vui lòng thử lại.';
        } finally {
            if (sequence === listRequest) list.removeAttribute('aria-busy');
        }
    }

    async function markRead(url) {
        if (writing) return false;
        writing = true;
        readAll.disabled = true;
        try {
            await postRead(url);
            if (open) void refreshList();
            return true;
        } catch {
            status.textContent = 'Chưa cập nhật được trạng thái đã đọc. Vui lòng thử lại.';
            return false;
        } finally {
            writing = false;
            refresh();
        }
    }

    function refresh(forceList = false) {
        if (document.hidden || writing) return;
        void refreshCount(forceList);
        void refreshCritical();
    }

    async function connectRealtime() {
        const signalR = window.signalR;
        if (!signalR || document.hidden) return;

        if (!connection) {
            connection = new signalR.HubConnectionBuilder()
                .withUrl(inbox.dataset.hubUrl, {
                    accessTokenFactory: async () => {
                        const response = await request(inbox.dataset.tokenUrl, { cache: 'no-store' });
                        return (await response.json()).accessToken;
                    }
                })
                .withAutomaticReconnect()
                .build();
            connection.on('NotificationsChanged', () => refresh(true));
            connection.onreconnected(() => refresh(true));
        }

        if (connection.state !== signalR.HubConnectionState.Disconnected) return;
        try {
            await connection.start();
            refresh(true);
        } catch {
            // Polling keeps the inbox usable and retries the connection.
        }
    }

    toggle.addEventListener('shown.bs.dropdown', () => {
        open = true;
        void refreshList();
        refresh();
    });
    toggle.addEventListener('hidden.bs.dropdown', () => { open = false; });
    readAll.addEventListener('click', async () => {
        if (await markRead(inbox.dataset.readAllUrl)) dismissCritical();
    });
    critical.querySelector('[data-critical-dismiss]').addEventListener('click', dismissCritical);
    critical.querySelector('[data-critical-details]').addEventListener('click', () => {
        const item = visibleCritical;
        if (!item) return;
        details.querySelector('h2').textContent = alertTitle(item);
        details.querySelector('[data-details-context]').textContent = alertContext(item);
        details.querySelector('[data-details-message]').textContent = item.message;
        detailsLink.href = relatedUrl(item).href;
        detailsLink.textContent = relatedLabel();
        details.showModal();
        dismissCritical();
        void markRead(readUrlFor(item));
    });
    details.addEventListener('close', () => toggle.focus());
    previous.addEventListener('click', () => void refreshList(page - 1));
    next.addEventListener('click', () => void refreshList(page + 1));
    document.addEventListener('visibilitychange', () => {
        if (!document.hidden && open && !writing) void refreshList();
        refresh();
    });
    window.setInterval(() => {
        refresh(true);
        void connectRealtime();
    }, 15000);
    refresh();

    if (window.signalR) {
        void connectRealtime();
    } else {
        const script = document.createElement('script');
        script.src = 'https://cdnjs.cloudflare.com/ajax/libs/microsoft-signalr/8.0.0/signalr.min.js';
        script.addEventListener('load', () => void connectRealtime(), { once: true });
        document.head.append(script);
    }
})();
