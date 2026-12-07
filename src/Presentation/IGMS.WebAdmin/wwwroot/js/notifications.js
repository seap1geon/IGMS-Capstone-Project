(() => {
    const inbox = document.getElementById('notification-inbox');
    if (!inbox) return;

    const toggle = inbox.querySelector('#notification-toggle');
    const badge = inbox.querySelector('[data-notification-count]');
    const unreadBadge = inbox.querySelector('[data-notification-unread-badge]');
    const tabAllCount = inbox.querySelector('[data-notif-count-all]');
    const tabUnreadCount = inbox.querySelector('[data-notif-count-unread]');
    const filterTabs = inbox.querySelectorAll('input[name="notif-filter-tab"]');
    const list = inbox.querySelector('[data-notification-list]');
    const status = inbox.querySelector('[data-notification-status]');
    const readAll = inbox.querySelector('[data-notification-read-all]');
    const pagination = inbox.querySelector('[data-notification-pages]');
    const previous = inbox.querySelector('[data-notification-prev]');
    const next = inbox.querySelector('[data-notification-next]');
    const pageLabel = inbox.querySelector('[data-notification-page]');
    const critical = document.getElementById('critical-notification');
    const criticalTitle = critical ? critical.querySelector('h2') : null;
    const criticalContext = critical ? critical.querySelector('[data-critical-context]') : null;
    const criticalExtra = critical ? critical.querySelector('[data-critical-extra]') : null;
    const criticalAnnouncement = document.querySelector('[data-critical-announcement]');
    const details = document.getElementById('notification-details');
    const getAntiforgeryToken = () => {
        return inbox.querySelector('input[name="__RequestVerificationToken"]')?.value ||
               document.querySelector('input[name="__RequestVerificationToken"]')?.value ||
               '';
    };

    let currentDetailItem = null;
    let detailSaving = false;

    const ALERT_META = {
        DeviceOffline: {
            title: 'Thiết bị mất kết nối',
            icon: 'bi-wifi-off',
            sub: 'Trạm quan trắc mất liên lạc',
            hint: 'Kiểm tra nguồn pin năng lượng mặt trời, cáp kết nối và tầm phủ sóng LoRa/Wi-Fi của trạm Gateway ngoài vườn.'
        },
        SoilMoistureLow: {
            title: 'Độ ẩm đất thấp',
            icon: 'bi-droplet-half',
            sub: 'Độ ẩm đất dưới ngưỡng an toàn',
            hint: 'Kiểm tra máy bơm nước, van điện từ khu vực hoặc kiểm tra độ tiếp xúc đầu dò cảm biến độ ẩm đất.'
        },
        SoilMoistureHigh: {
            title: 'Độ ẩm đất quá cao',
            icon: 'bi-water',
            sub: 'Độ ẩm đất vượt ngưỡng an toàn',
            hint: 'Kiểm tra rò rỉ van tưới hoặc khả năng thoát nước của luống đất để tránh nguy cơ úng rễ cây.'
        },
        AirTemperatureLow: {
            title: 'Nhiệt độ không khí thấp',
            icon: 'bi-thermometer-snow',
            sub: 'Nhiệt độ dưới mức tối ưu',
            hint: 'Nhiệt độ môi trường hạ thấp. Kiểm tra hệ thống sưởi ấm hoặc đóng kín màng che nhà màng để giữ ấm.'
        },
        AirTemperatureHigh: {
            title: 'Nhiệt độ không khí quá cao',
            icon: 'bi-thermometer-sun',
            sub: 'Nhiệt độ vượt ngưỡng an toàn',
            hint: 'Kích hoạt quạt thông gió đối lưu, kéo lưới cắt nắng hoặc mở hệ thống phun sương làm mát.'
        },
        AirHumidityLow: {
            title: 'Độ ẩm không khí thấp',
            icon: 'bi-moisture',
            sub: 'Không khí quá khô',
            hint: 'Bật hệ thống phun sương để bổ sung ẩm cho tán lá, giảm thiểu thoát hơi nước và sốc nhiệt cho cây.'
        },
        AirHumidityHigh: {
            title: 'Độ ẩm không khí quá cao',
            icon: 'bi-cloud-rain',
            sub: 'Độ ẩm bão hòa kéo dài',
            hint: 'Bật quạt thông gió cưỡng bức và mở cửa thông gió đỉnh mái để giảm ẩm, ngăn ngừa nấm bệnh lây lan.'
        },
        LightLow: {
            title: 'Cường độ ánh sáng thấp',
            icon: 'bi-brightness-low',
            sub: 'Thiếu ánh sáng quang hợp',
            hint: 'Kiểm tra độ bám bụi trên mái kính/màng poly, vệ sinh bề mặt hoặc bật đèn LED quang hợp nhân tạo.'
        },
        LightHigh: {
            title: 'Cường độ ánh sáng quá cao',
            icon: 'bi-sun-fill',
            sub: 'Bức xạ ánh sáng gay gắt',
            hint: 'Kéo lưới chắn nắng tự động để giảm bớt bức xạ trực tiếp, tránh hiện tượng cháy lá non.'
        },
        BatteryLow: {
            title: 'Dung lượng pin thiết bị yếu',
            icon: 'bi-battery',
            sub: 'Nguồn năng lượng sắp cạn',
            hint: 'Vệ sinh tấm pin mặt trời và kiểm tra cáp sạc nguồn dự phòng của trạm quan trắc.'
        },
        RssiWeak: {
            title: 'Tín hiệu sóng vô tuyến yếu',
            icon: 'bi-broadcast-pin',
            sub: 'Sóng viễn thông suy giảm',
            hint: 'Kiểm tra góc nghiêng của ăng-ten LoRa/Wi-Fi và loại bỏ vật cản kim loại che chắn giữa trạm và bộ thu.'
        },
        GardenAssigned: {
            title: 'Phân công vườn mới',
            icon: 'bi-tree-fill',
            sub: 'Cập nhật phân công vườn',
            hint: 'Kiểm tra danh sách vườn và lô canh tác được giao cho bạn.'
        },
        GardenRemoved: {
            title: 'Thay đổi phân công vườn',
            icon: 'bi-person-dash-fill',
            sub: 'Thu hồi hoặc rời vườn',
            hint: 'Quyền truy cập vườn hoặc các lô liên quan đã được cập nhật.'
        },
        StaffAdded: {
            title: 'Nhân sự vườn mới',
            icon: 'bi-person-plus-fill',
            sub: 'Cập nhật thành viên trong vườn',
            hint: 'Mở trang Nhân sự vườn hoặc Lô canh tác để xem chi tiết.'
        },
        StaffRemoved: {
            title: 'Nhân sự rời vườn',
            icon: 'bi-person-x-fill',
            sub: 'Cập nhật thành viên trong vườn',
            hint: 'Các phân công lô liên quan đã được tự động kết thúc.'
        },
        DiseaseRecorded: {
            title: 'Ghi nhận bệnh hại mới',
            icon: 'bi-bug-fill',
            sub: 'Cập nhật sổ bệnh hại thực địa',
            hint: 'Mở trang Tổng quan hoặc Khí hậu & phân tích lô (tab Bệnh hại) để theo dõi và phối hợp xử lý.'
        },
        DiseaseResolved: {
            title: 'Đã xử lý bệnh hại',
            icon: 'bi-clipboard2-check-fill',
            sub: 'Cập nhật sổ bệnh hại thực địa',
            hint: 'Kiểm tra lại trạng thái tưới tự động và ghi chú xử lý của lô nếu cần.'
        }
    };

    function formatDateTimeClean(dateStr) {
        if (!dateStr) return null;
        try {
            const d = new Date(dateStr);
            if (isNaN(d.getTime())) return dateStr.replace(/\.0000000.*/, '');
            const pad = n => String(n).padStart(2, '0');
            const hh = pad(d.getHours());
            const mm = pad(d.getMinutes());
            const dd = pad(d.getDate());
            const MM = pad(d.getMonth() + 1);
            const yyyy = d.getFullYear();
            return `${hh}:${mm} • ${dd}/${MM}/${yyyy}`;
        } catch {
            return dateStr;
        }
    }

    function formatNotificationMessage(msg) {
        if (!msg) return '';
        let text = msg;

        // Check if offline message: "Device has not sent telemetry for more than 15 minutes. Last reading: 2026-10-30T12:45:25.0000000Z."
        const lastReadingMatch = text.match(/Last reading:\s*([0-9T:\-\.]+Z?)/i);
        let lastReadingFormatted = '';
        if (lastReadingMatch && lastReadingMatch[1]) {
            lastReadingFormatted = formatDateTimeClean(lastReadingMatch[1]);
        }

        if (/Device has not sent (any )?telemetry for more than (\d+) minutes/i.test(text)) {
            const minMatch = text.match(/for more than (\d+) minutes/i);
            const mins = minMatch ? minMatch[1] : '15';
            if (lastReadingFormatted) {
                return `Ngừng gửi dữ liệu quá ${mins} phút • Lần đo cuối: ${lastReadingFormatted}`;
            }
            return `Ngừng gửi dữ liệu quá ${mins} phút`;
        }

        // Clean threshold messages
        text = text
            .replace(/Last reading:\s*[0-9T:\-\.]+Z?\.?/gi, '')
            .replace('Soil moisture is below the irrigation threshold:', 'Độ ẩm đất thấp hơn ngưỡng tưới:')
            .replace('Soil moisture is above the safe range:', 'Độ ẩm đất vượt ngưỡng an toàn:')
            .replace('Air temperature is above the safe range:', 'Nhiệt độ không khí cao hơn ngưỡng an toàn:')
            .replace('Air temperature is below the safe range:', 'Nhiệt độ không khí thấp hơn ngưỡng an toàn:')
            .replace('Relative humidity is below the safe range:', 'Độ ẩm không khí thấp hơn ngưỡng an toàn:')
            .replace('Relative humidity is above the safe range:', 'Độ ẩm không khí cao hơn ngưỡng an toàn:')
            .replace('Canopy light is below the safe range:', 'Cường độ ánh sáng thấp hơn ngưỡng an toàn:')
            .replace('Canopy light is above the safe range:', 'Cường độ ánh sáng cao hơn ngưỡng an toàn:')
            .replace('Device battery is low:', 'Dung lượng pin thiết bị thấp:')
            .replace('Device radio signal is weak:', 'Tín hiệu sóng vô tuyến yếu:')
            .replace(/Warning threshold:/gi, 'Ngưỡng cảnh báo:')
            .replace(/critical threshold:/gi, 'ngưỡng nguy cấp:')
            .replace(/;\s*$/g, '')
            .trim();

        return text;
    }

    function getSeverityInfo(severity) {
        const s = (severity || '').toLowerCase();
        if (s === 'critical' || s === 'danger' || s === 'high') {
            return {
                badge: '<span class="badge bg-danger-subtle text-danger border border-danger-subtle px-2 py-1"><i class="bi bi-exclamation-octagon-fill me-1"></i>Nguy cấp</span>',
                iconClass: 'alert-icon-critical',
                iconName: 'bi-exclamation-octagon-fill'
            };
        }
        if (s === 'warning' || s === 'medium') {
            return {
                badge: '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle px-2 py-1"><i class="bi bi-exclamation-triangle-fill me-1"></i>Cảnh báo</span>',
                iconClass: 'alert-icon-warning',
                iconName: 'bi-exclamation-triangle-fill'
            };
        }
        return {
            badge: '<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle px-2 py-1"><i class="bi bi-info-circle-fill me-1"></i>Thông tin</span>',
            iconClass: 'alert-icon-info',
            iconName: 'bi-info-circle-fill'
        };
    }

    const cursorKey = 'igms:critical-notifications:' + (inbox.dataset.userId || 'guest');
    let criticalCursor = null;
    try {
        const savedCursor = sessionStorage.getItem(cursorKey);
        if (savedCursor && /^\d+$/.test(savedCursor)) criticalCursor = savedCursor;
    } catch {
        // deduplicates in memory when browser storage is unavailable.
    }

    let currentFilter = 'all'; // 'all' | 'unread'
    let rawItems = [];
    let page = 1;
    let totalPages = 1;
    let totalCount = 0;
    let requestedPage = 1;
    let pendingCritical = false;
    let queuedCritical = false;
    let visibleCritical = null;
    let criticalTotal = 0;
    let listRequest = 0;
    let countRequest = 0;
    let writing = false;
    let open = false;
    let unreadCount = 0;
    let connection = null;

    function formatRelativeTime(dateInput) {
        if (!dateInput) return '';
        const date = new Date(dateInput);
        if (isNaN(date.getTime())) return '';
        const now = new Date();
        const diffMs = now.getTime() - date.getTime();
        const diffSec = Math.floor(diffMs / 1000);

        if (diffSec < 45) return 'Vừa xong';
        const diffMin = Math.floor(diffSec / 60);
        if (diffMin < 60) return `${diffMin} phút trước`;

        const diffHours = Math.floor(diffMin / 60);
        const isToday = now.toDateString() === date.toDateString();

        const pad = (n) => String(n).padStart(2, '0');
        const timeStr = `${pad(date.getHours())}:${pad(date.getMinutes())}`;

        if (isToday) {
            if (diffHours < 12) return `${diffHours} giờ trước`;
            return `Hôm nay, ${timeStr}`;
        }

        const yesterday = new Date(now);
        yesterday.setDate(yesterday.getDate() - 1);
        if (yesterday.toDateString() === date.toDateString()) {
            return `Hôm qua, ${timeStr}`;
        }

        const dayStr = `${pad(date.getDate())}/${pad(date.getMonth() + 1)}`;
        if (now.getFullYear() === date.getFullYear()) {
            return `${timeStr} ${dayStr}`;
        }
        return `${timeStr} ${dayStr}/${date.getFullYear()}`;
    }

    async function request(url, options) {
        const response = await fetch(url, {
            signal: AbortSignal.timeout(8000),
            headers: { Accept: 'application/json' },
            ...options
        });
        if (!response.ok) throw new Error(`Notification request to ${url} failed with status ${response.status}`);
        return response;
    }

    function updateBadges(count) {
        unreadCount = count;
        if (badge) {
            badge.textContent = count > 99 ? '99+' : String(count);
            badge.hidden = count === 0;
        }
        if (toggle) {
            toggle.setAttribute('aria-label', count ? `Thông báo, ${count} chưa đọc` : 'Thông báo');
        }
        if (readAll) {
            readAll.disabled = writing || count === 0;
        }
        if (unreadBadge) {
            if (count > 0) {
                unreadBadge.textContent = `${count} chưa đọc`;
                unreadBadge.style.display = 'inline-block';
            } else {
                unreadBadge.style.display = 'none';
            }
        }
        if (tabUnreadCount) {
            tabUnreadCount.textContent = String(count);
        }
    }

    async function refreshCount(forceList = false) {
        const sequence = ++countRequest;
        try {
            const { count } = await (await request(inbox.dataset.countUrl)).json();
            if (sequence !== countRequest) return;
            const changed = unreadCount !== count;
            updateBadges(count);
            if (open && (changed || forceList)) void refreshList();
        } catch {
            if (sequence !== countRequest) return;
            if (toggle) toggle.setAttribute('aria-label', 'Thông báo, chưa lấy được số chưa đọc');
            if (readAll) readAll.disabled = true;
        }
    }

    function alertTitle(item) {
        return ALERT_META[item.type]?.title || item.type || 'Cảnh báo';
    }

    function alertContext(item) {
        const date = new Date(item.triggeredAt).toLocaleString('vi-VN');
        return [item.gardenName, item.deviceCode, date].filter(Boolean).join(' · ');
    }

    function isStaffNotification(item) {
        return ['GardenAssigned', 'GardenRemoved', 'StaffAdded', 'StaffRemoved'].includes(item?.type);
    }

    function relatedUrl(item) {
        if (isStaffNotification(item)) {
            if (inbox.dataset.role === 'farmer') return new URL('/', location.href);
            const staffUrl = new URL('/GardenStaff/Index', location.href);
            if (item?.gardenId) staffUrl.searchParams.set('gardenId', item.gardenId);
            return staffUrl;
        }
        const url = new URL(inbox.dataset.relatedUrl, location.href);
        if (item?.id) url.searchParams.set('openAlertId', item.id);
        if (inbox.dataset.role === 'admin' && item?.deviceCode) url.searchParams.set('q', item.deviceCode);
        if (inbox.dataset.role === 'manager') {
            if (item?.gardenId) url.searchParams.set('gardenId', item.gardenId);
            if (item?.deviceRecordId != null) url.searchParams.set('deviceId', item.deviceRecordId);
        }
        return url;
    }

    function relatedLabel(item) {
        if (isStaffNotification(item)) {
            return inbox.dataset.role === 'farmer' ? 'Về trang chủ' : 'Mở Nhân sự vườn';
        }
        return inbox.dataset.role === 'farmer' ? 'Mở trang cảnh báo' : 'Xem thiết bị';
    }

    function readUrlFor(item) {
        const url = new URL(inbox.dataset.readUrl, location.href);
        url.searchParams.set('id', item.id);
        return url;
    }

    function postRead(url, keepalive = false) {
        const token = getAntiforgeryToken();
        return request(url, {
            method: 'POST',
            keepalive,
            headers: {
                Accept: 'application/json',
                RequestVerificationToken: token
            },
            body: new URLSearchParams({ __RequestVerificationToken: token })
        });
    }

    function dismissCritical() {
        if (!critical) return;
        if (critical.contains(document.activeElement) && toggle) toggle.focus();
        critical.hidden = true;
        if (criticalAnnouncement) criticalAnnouncement.textContent = '';
        visibleCritical = null;
        criticalTotal = 0;
    }

    async function refreshCritical() {
        if (!critical) return;
        if (pendingCritical) {
            queuedCritical = true;
            return;
        }

        pendingCritical = true;
        const previousCursor = criticalCursor;
        try {
            const url = new URL(inbox.dataset.criticalUrl, location.href);
            if (previousCursor !== null) url.searchParams.set('afterId', previousCursor);
            const { items, totalCount: total } = await (await request(url)).json();
            const latest = items[0];
            if (!latest && previousCursor !== null) return;

            criticalCursor = latest?.id ?? '0';
            try {
                sessionStorage.setItem(cursorKey, criticalCursor);
            } catch {
                // Keep cursor in memory
            }

            if (previousCursor === null || !latest) return;

            // Kiểm tra nếu sự cố đang bị người dùng Tạm ẩn (Snooze 15m)
            try {
                const snoozedMap = JSON.parse(localStorage.getItem('igms_snoozed_alerts') || '{}');
                const dev = latest.deviceId || 'ESP32';
                const key = `${dev}__${latest.alertType || 'General'}`;
                const exp = snoozedMap[key] || snoozedMap[dev];
                if (exp && exp > Date.now()) {
                    // Đang trong thời gian tạm ẩn -> Không hiện banner critical làm phiền
                    return;
                }
            } catch {}

            visibleCritical = latest;
            criticalTotal += total;
            if (criticalTitle) criticalTitle.textContent = alertTitle(latest);
            if (criticalContext) criticalContext.textContent = alertContext(latest);
            if (criticalExtra) {
                criticalExtra.hidden = criticalTotal <= 1;
                criticalExtra.textContent = criticalTotal > 1
                    ? `Còn ${criticalTotal - 1} cảnh báo nghiêm trọng mới trong hộp thông báo.`
                    : '';
            }
            critical.hidden = false;
            if (criticalAnnouncement && criticalTitle && criticalContext) {
                criticalAnnouncement.textContent = `Nghiêm trọng. ${criticalTitle.textContent}. ${criticalContext.textContent}`;
            }
        } catch {
            // Keep current alert and retry
        } finally {
            pendingCritical = false;
            if (queuedCritical) {
                queuedCritical = false;
                if (!document.hidden && !writing) void refreshCritical();
            }
        }
    }

    function renderItem(item) {
        const isUnread = !item.readAt;
        const row = document.createElement('li');
        row.className = `notification-item ${isUnread ? 'is-unread' : 'is-read'}`;
        row.setAttribute('role', 'button');
        row.setAttribute('tabindex', '0');
        row.setAttribute('title', 'Nhấn để xem chi tiết cảnh báo');

        // 1. Icon Container
        const sev = (item.severity || '').toLowerCase();
        const isCritical = sev === 'critical';
        const isWarning = sev === 'warning';

        const iconDiv = document.createElement('div');
        iconDiv.className = `notification-item-icon ${isCritical ? 'icon-critical' : isWarning ? 'icon-warning' : 'icon-info'}`;
        const icon = document.createElement('i');
        icon.className = `bi ${isCritical ? 'bi-exclamation-octagon-fill' : isWarning ? 'bi-exclamation-triangle-fill' : 'bi-info-circle-fill'}`;
        iconDiv.appendChild(icon);

        // 2. Content Column
        const content = document.createElement('div');
        content.className = 'flex-grow-1 min-w-0';

        // Header Row: Title & Relative Time
        const topRow = document.createElement('div');
        topRow.className = 'd-flex align-items-center justify-content-between gap-2 mb-1';

        const titleDiv = document.createElement('div');
        titleDiv.className = 'fw-semibold text-truncate small text-body';
        titleDiv.textContent = alertTitle(item);

        const timeSpan = document.createElement('span');
        timeSpan.className = 'notification-meta-time';
        timeSpan.dataset.triggeredAt = item.triggeredAt;
        timeSpan.textContent = formatRelativeTime(item.triggeredAt);
        timeSpan.title = new Date(item.triggeredAt).toLocaleString('vi-VN');

        topRow.appendChild(titleDiv);
        topRow.appendChild(timeSpan);

        // Message Row: Clamped 2 lines with clean Vietnamese translation
        const msgP = document.createElement('p');
        msgP.className = 'notification-message-clamp mb-1';
        msgP.textContent = formatNotificationMessage(item.message) || alertTitle(item);

        // Meta Footer Row: Device/Garden context + Quick checkmark button
        const metaRow = document.createElement('div');
        metaRow.className = 'd-flex align-items-center justify-content-between gap-1 text-muted';
        metaRow.style.fontSize = '0.72rem';

        const contextDiv = document.createElement('div');
        contextDiv.className = 'text-truncate';
        const contextParts = [item.gardenName, item.deviceCode].filter(Boolean);
        contextDiv.textContent = contextParts.join(' · ');
        metaRow.appendChild(contextDiv);

        if (isUnread) {
            const checkBtn = document.createElement('button');
            checkBtn.type = 'button';
            checkBtn.className = 'btn-mark-read-quick';
            checkBtn.title = 'Đánh dấu đã đọc';
            checkBtn.setAttribute('aria-label', 'Đánh dấu đã đọc');
            checkBtn.innerHTML = '<i class="bi bi-check2"></i>';

            checkBtn.addEventListener('click', async (e) => {
                e.stopPropagation();
                const readUrl = readUrlFor(item);
                if (await markRead(readUrl)) {
                    if (visibleCritical?.id === item.id) dismissCritical();
                }
            });
            metaRow.appendChild(checkBtn);
        }

        content.appendChild(topRow);
        content.appendChild(msgP);
        content.appendChild(metaRow);

        row.appendChild(iconDiv);
        row.appendChild(content);

        // Direct Alert Detail & Mark Read on card click (Zero-Friction Incident Handling)
        const handleCardClick = () => {
            try {
                // 1. Close bootstrap dropdown popover
                if (toggle) {
                    const bsDropdown = window.bootstrap?.Dropdown?.getInstance(toggle) || window.bootstrap?.Dropdown?.getOrCreateInstance(toggle);
                    if (bsDropdown) bsDropdown.hide();
                }

                // 2. Open direct alert details dialog immediately!
                openDirectAlertDetails(item);

                // 3. Mark read in background if unread
                if (isUnread) {
                    item.readAt = new Date().toISOString();
                    if (unreadCount > 0) {
                        updateBadges(unreadCount - 1);
                    }
                    renderListFromState();
                    postRead(readUrlFor(item), true).catch(err => {
                        console.warn('[Notifications] Background postRead failed:', err);
                    });
                }
            } catch (err) {
                console.error('[Notifications] handleCardClick error:', err);
            }
        };

        row.addEventListener('click', handleCardClick);
        row.addEventListener('keydown', (e) => {
            if (e.key === 'Enter' || e.key === ' ') {
                if (e.target === row) {
                    e.preventDefault();
                    handleCardClick();
                }
            }
        });

        return row;
    }

    function renderListFromState() {
        try {
            const filtered = currentFilter === 'unread'
                ? rawItems.filter(item => !item.readAt)
                : rawItems;

            if (tabAllCount) tabAllCount.textContent = totalCount || rawItems.length;
            if (tabUnreadCount) tabUnreadCount.textContent = unreadCount;

            if (!filtered.length) {
                list.innerHTML = '';
                if (currentFilter === 'unread') {
                    status.innerHTML = `
                        <div class="text-center py-4 text-muted">
                            <i class="bi bi-check-circle text-success fs-2 d-block mb-1 opacity-75"></i>
                            <div class="fw-semibold small text-body">Không có thông báo chưa đọc</div>
                            <div class="small text-muted">Bạn đã xem hết các thông báo mới nhất</div>
                        </div>`;
                } else {
                    status.innerHTML = `
                        <div class="text-center py-4 text-muted">
                            <i class="bi bi-bell-slash text-secondary fs-2 d-block mb-1 opacity-50"></i>
                            <div class="fw-semibold small text-body">Chưa có thông báo nào</div>
                            <div class="small text-muted">Hệ thống sẽ thông báo khi có cảnh báo mới</div>
                        </div>`;
                }
                status.style.display = 'block';
                if (pagination) pagination.hidden = true;
                return;
            }

            status.style.display = 'none';
            const cards = [];
            for (const item of filtered) {
                try {
                    cards.push(renderItem(item));
                } catch (e) {
                    console.error('[Notifications] Failed to render notification item:', item, e);
                }
            }
            list.replaceChildren(...cards);

            if (pagination) {
                if (currentFilter === 'all') {
                    pagination.hidden = totalPages <= 1;
                    if (previous) previous.disabled = page <= 1;
                    if (next) next.disabled = page >= totalPages;
                    if (pageLabel) pageLabel.textContent = `${page} / ${totalPages}`;
                } else {
                    pagination.hidden = true;
                }
            }
        } catch (err) {
            console.error('[Notifications] renderListFromState error:', err);
        }
    }

    async function refreshList(targetPage = requestedPage) {
        requestedPage = targetPage;
        const sequence = ++listRequest;
        const url = new URL(inbox.dataset.listUrl, location.href);
        url.searchParams.set('page', targetPage);
        list.setAttribute('aria-busy', 'true');
        if (!rawItems.length) {
            status.textContent = 'Đang tải thông báo…';
            status.style.display = 'block';
        }

        try {
            const resp = await request(url);
            const data = await resp.json();
            if (sequence !== listRequest) return;
            page = data.page || targetPage;
            requestedPage = page;
            totalCount = typeof data.totalCount === 'number' ? data.totalCount : (data.items?.length || 0);
            const size = data.pageSize || 10;
            totalPages = Math.max(1, Math.ceil(totalCount / size));
            rawItems = Array.isArray(data.items) ? data.items : [];
            renderListFromState();
        } catch (err) {
            console.error('[Notifications] Error fetching notification list:', err);
            if (sequence !== listRequest) return;
            requestedPage = page;
            status.innerHTML = '<p class="small text-danger text-center py-3 mb-0">Chưa tải được thông báo. Vui lòng thử lại.</p>';
            status.style.display = 'block';
        } finally {
            if (sequence === listRequest) list.removeAttribute('aria-busy');
        }
    }

    async function markRead(url) {
        if (writing) return false;
        writing = true;
        if (readAll) readAll.disabled = true;
        try {
            await postRead(url);
            if (open) void refreshList();
            return true;
        } catch {
            status.innerHTML = '<p class="small text-danger text-center py-2 mb-0">Chưa cập nhật được trạng thái đã đọc.</p>';
            status.style.display = 'block';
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
            connection.on('NotificationsChanged', () => {
                refresh(true);
                window.dispatchEvent(new CustomEvent('igms:alerts-updated'));
            });
            connection.on('ScopeChanged', payload => {
                refresh(true);
                const detail = payload || {};
                window.dispatchEvent(new CustomEvent('igms:scope-changed', { detail }));
                if (detail.forceLogout) {
                    window.igmsToast?.(detail.message || 'Tài khoản của bạn đã bị khóa.', 'danger', 4000);
                    window.setTimeout(() => { window.location.href = '/Account/Login'; }, 1200);
                    return;
                }
                if (detail.message) {
                    const reason = String(detail.reason || '').toLowerCase();
                    const tone = (reason.includes('revok') || reason.includes('delet') || reason.includes('remov')) ? 'warning' : 'info';
                    window.igmsToast?.(detail.message, tone, 4500);
                }
                if (!window.__igmsHandlesScopeChanged) {
                    window.setTimeout(() => { window.location.reload(); }, 700);
                }
            });
            connection.onreconnected(() => {
                refresh(true);
                window.dispatchEvent(new CustomEvent('igms:alerts-updated'));
            });
        }

        if (connection.state !== signalR.HubConnectionState.Disconnected) return;
        try {
            await connection.start();
            refresh(true);
        } catch {
            // Polling keeps inbox functional
        }
    }

    // Event Listeners
    if (toggle) {
        toggle.addEventListener('shown.bs.dropdown', () => {
            open = true;
            void refreshList();
            refresh();
        });
        toggle.addEventListener('hidden.bs.dropdown', () => { open = false; });
    }

    if (readAll) {
        readAll.addEventListener('click', async () => {
            if (await markRead(inbox.dataset.readAllUrl)) dismissCritical();
        });
    }

    filterTabs.forEach(radio => {
        radio.addEventListener('change', (e) => {
            if (e.target.checked) {
                currentFilter = e.target.value;
                renderListFromState();
            }
        });
    });

    function openDirectAlertDetails(item) {
        if (!details) return;
        currentDetailItem = item;

        const meta = ALERT_META[item.type] || {
            title: alertTitle(item) || 'Cảnh báo hệ thống',
            icon: 'bi-exclamation-triangle-fill',
            sub: 'Cảnh báo giám sát nông nghiệp',
            hint: 'Kiểm tra hiện trạng thiết bị và môi trường xung quanh vị trí đo.'
        };
        const sev = getSeverityInfo(item.severity);

        // Header
        const iconBox = details.querySelector('#notif-detail-icon-box');
        const icon = details.querySelector('#notif-detail-icon');
        const titleEl = details.querySelector('#notification-details-title');
        const deviceEl = details.querySelector('#notif-detail-device');
        const contextEl = details.querySelector('#notif-detail-context');

        if (iconBox) iconBox.className = `alert-icon-box ${sev.iconClass} flex-shrink-0`;
        if (icon) icon.className = `bi ${meta.icon || sev.iconName} fs-5`;
        if (titleEl) titleEl.textContent = meta.title;
        if (deviceEl) deviceEl.textContent = item.deviceCode || 'ESP32';
        if (contextEl) {
            const parts = [item.gardenName, meta.sub].filter(Boolean);
            contextEl.textContent = parts.join(' · ');
        }

        // 2-column Bento Grid
        const sevEl = details.querySelector('#notif-detail-severity');
        const statusEl = details.querySelector('#notif-detail-status');
        const timeEl = details.querySelector('#notif-detail-time');
        const lastReadingEl = details.querySelector('#notif-detail-last-reading');

        if (sevEl) sevEl.innerHTML = sev.badge;
        if (statusEl) {
            statusEl.innerHTML = item.isAcknowledged
                ? '<span class="badge bg-success-subtle text-success border border-success-subtle px-2 py-1"><i class="bi bi-check2 me-1"></i>Đã xử lý</span>'
                : '<span class="badge bg-danger-subtle text-danger border border-danger-subtle px-2 py-1 d-inline-flex align-items-center gap-1"><span class="alert-pulse-dot"></span>Chưa xử lý</span>';
        }
        if (timeEl) timeEl.textContent = formatDateTimeClean(item.triggeredAt) || '—';

        // Extract last reading from message if present
        const lastReadingMatch = (item.message || '').match(/Last reading:\s*([0-9T:\-\.]+Z?)/i);
        let lastReadingText = 'Không có dữ liệu';
        if (lastReadingMatch && lastReadingMatch[1]) {
            lastReadingText = formatDateTimeClean(lastReadingMatch[1]) || 'Không có dữ liệu';
        } else if (item.type !== 'DeviceOffline') {
            lastReadingText = formatDateTimeClean(item.triggeredAt);
        }
        if (lastReadingEl) lastReadingEl.textContent = lastReadingText;

        // Message & Hint
        const msgEl = details.querySelector('#notif-detail-message');
        const hintEl = details.querySelector('#notif-detail-hint');
        if (msgEl) msgEl.textContent = formatNotificationMessage(item.message) || meta.sub;
        if (hintEl) hintEl.textContent = meta.hint;

        // Footer Action
        const gotoLink = details.querySelector('#notif-detail-goto-link');
        if (gotoLink) {
            const url = relatedUrl(item);
            if (item.id) url.searchParams.set('openAlertId', item.id);
            gotoLink.href = url.href;
            gotoLink.onclick = () => {
                if (typeof details.close === 'function') details.close();
            };
        }

        const resolvedNotice = details.querySelector('#notif-detail-resolved-notice');
        const ackBtn = details.querySelector('#notif-detail-acknowledge-btn');

        if (item.isAcknowledged) {
            if (resolvedNotice) {
                resolvedNotice.classList.remove('d-none');
                resolvedNotice.classList.add('d-inline-flex');
                resolvedNotice.style.display = 'inline-flex';
            }
            if (ackBtn) {
                ackBtn.classList.add('d-none');
                ackBtn.classList.remove('d-inline-flex');
                ackBtn.style.display = 'none';
            }
        } else {
            if (resolvedNotice) {
                resolvedNotice.classList.add('d-none');
                resolvedNotice.classList.remove('d-inline-flex');
                resolvedNotice.style.display = 'none';
            }
            if (ackBtn) {
                ackBtn.classList.remove('d-none');
                ackBtn.classList.add('d-inline-flex');
                ackBtn.style.display = 'inline-flex';
                ackBtn.disabled = false;
                ackBtn.innerHTML = '<i class="bi bi-check2-circle fs-6"></i> <span>Đánh dấu đã xử lý</span>';
            }
        }

        if (typeof details.showModal === 'function') {
            if (details.open) {
                details.close();
            }
            details.showModal();
        }

        // If already on /Farmer/Alerts, also highlight the card on the page!
        if (window.igmsOpenAlertDetail && item.id) {
            window.igmsOpenAlertDetail(item.id);
        }
    }

    // Acknowledge Action within Notification Details Dialog
    const detailAckBtn = details ? details.querySelector('#notif-detail-acknowledge-btn') : null;
    if (detailAckBtn) {
        detailAckBtn.addEventListener('click', async () => {
            if (!currentDetailItem || detailSaving) return;
            detailSaving = true;
            detailAckBtn.disabled = true;
            detailAckBtn.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span> <span>Đang xử lý…</span>';

            try {
                const token = getAntiforgeryToken();
                const url = new URL(inbox.dataset.acknowledgeUrl || '/Notifications/Acknowledge', location.href);
                url.searchParams.set('id', currentDetailItem.id);

                const response = await fetch(url, {
                    method: 'POST',
                    headers: {
                        RequestVerificationToken: token,
                        'Content-Type': 'application/x-www-form-urlencoded'
                    },
                    body: new URLSearchParams({ id: currentDetailItem.id, __RequestVerificationToken: token })
                });

                if (response.redirected || !response.ok) throw new Error('Không thể xác nhận cảnh báo');

                currentDetailItem.isAcknowledged = true;

                // Tự động đóng popup dialog!
                if (details && typeof details.close === 'function') {
                    details.close();
                }

                // Nếu thông báo chưa đọc, đồng thời đánh dấu đã đọc luôn
                if (!currentDetailItem.readAt) {
                    currentDetailItem.readAt = new Date().toISOString();
                    if (unreadCount > 0) {
                        updateBadges(unreadCount - 1);
                    }
                    void postRead(readUrlFor(currentDetailItem), true).catch(() => {});
                }

                // Cập nhật trạng thái modal
                const resolvedNotice = details.querySelector('#notif-detail-resolved-notice');
                const statusEl = details.querySelector('#notif-detail-status');
                if (resolvedNotice) {
                    resolvedNotice.classList.remove('d-none');
                    resolvedNotice.classList.add('d-inline-flex');
                    resolvedNotice.style.display = 'inline-flex';
                }
                detailAckBtn.classList.add('d-none');
                detailAckBtn.classList.remove('d-inline-flex');
                detailAckBtn.style.display = 'none';
                detailAckBtn.disabled = false;
                detailAckBtn.innerHTML = '<i class="bi bi-check2-circle fs-6"></i> <span>Đánh dấu đã xử lý</span>';
                if (statusEl) {
                    statusEl.innerHTML = '<span class="badge bg-success-subtle text-success border border-success-subtle px-2 py-1"><i class="bi bi-check2 me-1"></i>Đã xử lý</span>';
                }

                // If on /Farmer/Alerts, update the card on the page directly!
                const pageCard = document.querySelector(`[data-alert-id="${currentDetailItem.id}"]`);
                if (pageCard) {
                    pageCard.classList.remove('is-unresolved');
                    pageCard.classList.add('is-resolved');
                    pageCard.querySelectorAll('.alert-status-slot').forEach(slot => {
                        slot.innerHTML = '<span class="badge bg-success-subtle text-success border border-success-subtle px-2 py-1 d-inline-flex align-items-center"><i class="bi bi-check2 me-1"></i>Đã xử lý</span>';
                    });

                    const pageFilter = document.getElementById('alerts-filter');
                    if (pageFilter && pageFilter.value === 'false') {
                        pageCard.style.transition = 'opacity 0.3s ease, transform 0.3s ease';
                        pageCard.style.opacity = '0';
                        pageCard.style.transform = 'translateY(-10px)';
                        setTimeout(() => pageCard.remove(), 300);
                    }
                }

                // Show toast
                if (window.igmsToast) {
                    window.igmsToast('✓ Đã đánh dấu cảnh báo là đã xử lý.', 'success', 3500);
                } else if (window.igmsNotify) {
                    window.igmsNotify('Đã đánh dấu cảnh báo là đã xử lý.');
                }

                // Update counters
                refresh(true);
            } catch (err) {
                console.error('[Notifications] Failed to acknowledge alert:', err);
                if (window.igmsToast) {
                    window.igmsToast('Không thể xác nhận cảnh báo. Vui lòng thử lại.', 'danger', 4000);
                } else if (window.igmsNotify) {
                    window.igmsNotify('Không thể xác nhận cảnh báo. Vui lòng thử lại.', true);
                }
                detailAckBtn.disabled = false;
                detailAckBtn.classList.remove('d-none');
                detailAckBtn.classList.add('d-inline-flex');
                detailAckBtn.style.display = 'inline-flex';
                detailAckBtn.innerHTML = '<i class="bi bi-check2-circle fs-6"></i> <span>Đánh dấu đã xử lý</span>';
            } finally {
                detailSaving = false;
            }
        });
    }

    // Backdrop click & Close Buttons for Notification Details Dialog
    if (details) {
        details.querySelectorAll('[data-close-dialog]').forEach(btn => {
            btn.addEventListener('click', () => details.close());
        });

        details.addEventListener('click', (event) => {
            if (event.target !== details) return;
            const rect = details.getBoundingClientRect();
            const isInDialog = (
                rect.top <= event.clientY &&
                event.clientY <= rect.top + rect.height &&
                rect.left <= event.clientX &&
                event.clientX <= rect.left + rect.width
            );
            if (!isInDialog) {
                details.close();
            }
        });

        details.addEventListener('cancel', event => {
            if (detailSaving) event.preventDefault();
        });
    }

    if (critical) {
        const dismissBtn = critical.querySelector('[data-critical-dismiss]');
        if (dismissBtn) dismissBtn.addEventListener('click', dismissCritical);

        const detailsBtn = critical.querySelector('[data-critical-details]');
        if (detailsBtn && details) {
            detailsBtn.addEventListener('click', () => {
                const item = visibleCritical;
                if (!item) return;
                openDirectAlertDetails(item);
                dismissCritical();
                void markRead(readUrlFor(item));
            });
        }
    }

    if (details && toggle) {
        details.addEventListener('close', () => toggle.focus());
    }

    if (previous) previous.addEventListener('click', () => void refreshList(page - 1));
    if (next) next.addEventListener('click', () => void refreshList(page + 1));

    const viewAllLink = inbox.querySelector('[data-notification-view-all]');
    if (viewAllLink && toggle) {
        viewAllLink.addEventListener('click', () => {
            window.bootstrap?.Dropdown?.getInstance(toggle)?.hide();
        });
    }

    document.addEventListener('visibilitychange', () => {
        if (!document.hidden) {
            void connectRealtime();
            if (open && !writing) void refreshList();
        }
        refresh();
    });

    // Update relative timestamps periodically without full network reload
    window.setInterval(() => {
        const timeEls = list.querySelectorAll('[data-triggered-at]');
        timeEls.forEach(el => {
            el.textContent = formatRelativeTime(el.dataset.triggeredAt);
        });
    }, 60000);

    // Heartbeat polling every 15s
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
        script.crossOrigin = 'anonymous';
        script.referrerPolicy = 'no-referrer';
        script.addEventListener('load', () => void connectRealtime(), { once: true });
        document.head.append(script);
    }
})();
