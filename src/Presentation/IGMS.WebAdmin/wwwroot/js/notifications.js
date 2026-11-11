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

    let page = 1;
    let listRequest = 0;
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
            badge.hidden = true;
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

    function renderItem(item) {
        const row = element('li', 'notification-item border-bottom px-3 py-2', '');
        const title = element('h3', 'h6 mb-1', titles[item.type] || 'Cảnh báo');
        if (!item.readAt) {
            title.append(element('span', 'badge text-bg-primary ms-2', 'Chưa đọc'));
        }
        const date = new Date(item.triggeredAt).toLocaleString('vi-VN');
        const context = [item.gardenName, item.deviceCode, date].filter(Boolean).join(' · ');
        const severity = item.severity === 'Critical' ? 'Nghiêm trọng' : item.severity === 'Warning' ? 'Cảnh báo' : '';
        const detail = [severity, item.message].filter(Boolean).join(' · ');
        const actions = element('div', 'd-flex flex-wrap gap-2', '');
        const link = element('a', 'btn btn-sm btn-link px-0',
            inbox.dataset.role === 'farmer' ? 'Mở trang cảnh báo' : 'Xem thiết bị');
        link.href = relatedUrl(item).href;
        actions.append(link);
        if (!item.readAt) {
            const readUrl = new URL(inbox.dataset.readUrl, location.href);
            readUrl.searchParams.set('id', item.id);
            link.addEventListener('click', async event => {
                if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
                event.preventDefault();
                if (await markRead(readUrl)) location.assign(link.href);
            });
            const button = element('button', 'btn btn-sm btn-link', 'Đánh dấu đã đọc');
            button.type = 'button';
            button.addEventListener('click', () => void markRead(readUrl));
            actions.append(button);
        }
        row.append(title, element('p', 'small text-body-secondary mb-1', context),
            element('p', 'small mb-1', detail), actions);
        return row;
    }

    async function refreshList(requestedPage = page) {
        const sequence = ++listRequest;
        const url = new URL(inbox.dataset.listUrl, location.href);
        url.searchParams.set('page', requestedPage);
        list.setAttribute('aria-busy', 'true');
        if (!list.children.length) status.textContent = 'Đang tải thông báo…';
        try {
            const data = await (await request(url)).json();
            if (sequence !== listRequest) return;
            page = data.page;
            const pages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));
            list.replaceChildren(...data.items.map(renderItem));
            status.textContent = data.items.length ? '' : 'Bạn chưa có thông báo.';
            pagination.hidden = pages === 1;
            previous.disabled = page <= 1;
            next.disabled = page >= pages;
            pageLabel.textContent = `${page} / ${pages}`;
        } catch {
            if (sequence !== listRequest) return;
            list.replaceChildren();
            pagination.hidden = true;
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
            await request(url, {
                method: 'POST',
                body: new URLSearchParams({ __RequestVerificationToken: antiforgery })
            });
            await refreshList();
            return true;
        } catch {
            status.textContent = 'Chưa cập nhật được trạng thái đã đọc. Vui lòng thử lại.';
            return false;
        } finally {
            writing = false;
            void refreshCount();
        }
    }

    function refresh(forceList = false) {
        if (document.hidden || writing) return;
        void refreshCount(forceList);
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
    readAll.addEventListener('click', () => void markRead(inbox.dataset.readAllUrl));
    previous.addEventListener('click', () => void refreshList(page - 1));
    next.addEventListener('click', () => void refreshList(page + 1));
    document.addEventListener('visibilitychange', () => {
        if (!document.hidden && open && !writing) void refreshList();
        refresh();
    });
    window.setInterval(() => {
        refresh();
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
