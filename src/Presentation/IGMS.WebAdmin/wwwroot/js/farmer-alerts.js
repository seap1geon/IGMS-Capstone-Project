(() => {
    const root = document.getElementById('farmer-alerts');
    if (!root) return;

    // DOM Elements - Action Bar & Filter Controls
    const list = document.getElementById('alerts-container');
    const status = document.getElementById('alerts-status');
    const statusText = document.getElementById('alerts-status-text');
    const refreshBtn = document.getElementById('reload-alerts');
    const filterInput = document.getElementById('alerts-filter');
    const toggleGroupSwitch = document.getElementById('toggle-group-alerts');
    const quickSearchInput = document.getElementById('alerts-quick-search');
    const resolveAllBtn = document.getElementById('btn-resolve-all-alerts');
    const cleanupBtn = document.getElementById('btn-cleanup-resolved-alerts');

    // DOM Elements - Stream Buffer Pill
    const streamBufferContainer = document.getElementById('alerts-stream-buffer');
    const streamBufferPill = document.getElementById('alerts-stream-buffer-pill');
    const streamBufferText = document.getElementById('stream-buffer-text');

    // DOM Elements - Client-side Fast Pagination
    const paginationContainer = document.getElementById('alerts-client-pagination');
    const paginationSummary = document.getElementById('pagination-summary');
    const paginationPages = document.getElementById('pagination-pages');

    // DOM Elements - Detail Dialog
    const detailDialog = document.getElementById('alertDetailDialog');
    const dialogIconBox = document.getElementById('alert-dialog-icon-box');
    const dialogIcon = document.getElementById('alert-dialog-icon');
    const dialogTitle = document.getElementById('alert-dialog-title');
    const dialogDevice = document.getElementById('alert-dialog-device');
    const dialogSub = document.getElementById('alert-dialog-sub');
    const dialogSeverity = document.getElementById('alert-dialog-severity');
    const dialogStatus = document.getElementById('alert-dialog-status');
    const dialogTime = document.getElementById('alert-dialog-time');
    const dialogLastReading = document.getElementById('alert-dialog-last-reading');
    const dialogMessage = document.getElementById('alert-dialog-message');
    const dialogHint = document.getElementById('alert-dialog-hint');
    const dialogTimelineBox = document.getElementById('alert-dialog-timeline-box');
    const dialogTimelineHeading = document.getElementById('alert-timeline-heading');
    const dialogTimelineCount = document.getElementById('alert-timeline-count');
    const dialogTimelineList = document.getElementById('alert-timeline-list');
    const dialogSnoozeBtn = document.getElementById('alert-dialog-snooze-btn');
    const dialogAssistantBtn = document.getElementById('alert-dialog-assistant');
    const dialogSnoozeText = document.getElementById('alert-dialog-snooze-text');
    const dialogResolvedNotice = document.getElementById('alert-dialog-resolved-notice');
    const confirmBtn = document.getElementById('alert-dialog-confirm-btn');
    const confirmBtnText = document.getElementById('alert-dialog-confirm-text') || confirmBtn;

    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value || '';

    // Constants & Application State
    const PAGE_SIZE = 8;
    const SNOOZE_DURATION_MS = 15 * 60 * 1000; // 15 phút
    const SNOOZE_STORAGE_KEY = 'igms_snoozed_alerts';
    const GROUPING_STORAGE_KEY = 'igms_alert_grouping';
    const CLEANUP_STORAGE_KEY = 'igms_alerts_cleaned_at';

    let rawAlerts = [];
    let streamBuffer = [];
    let isGroupingEnabled = localStorage.getItem(GROUPING_STORAGE_KEY) !== 'false';
    let currentPage = 1;
    let currentSelectedIncident = null;
    let loading = false;
    let saving = false;
    let deepLinkHandled = false;

    // Set initial toggle switch state
    if (toggleGroupSwitch) {
        toggleGroupSwitch.checked = isGroupingEnabled;
    }

    // Metadata dictionary for alert types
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
        }
    };

    // ==========================================
    // Date & Time Utility Functions
    // ==========================================
    function parseUtcDate(dateStr) {
        if (!dateStr) return null;
        if (dateStr instanceof Date) return dateStr;
        let s = String(dateStr).trim();
        if (s.includes('T') && !s.endsWith('Z') && !/[+-]\d{2}:?\d{2}$/.test(s)) {
            s += 'Z';
        }
        const d = new Date(s);
        return isNaN(d.getTime()) ? null : d;
    }

    function formatDateTimeClean(dateStr) {
        if (!dateStr) return null;
        try {
            const d = parseUtcDate(dateStr);
            if (!d || isNaN(d.getTime())) return String(dateStr).replace(/\.0000000.*/, '');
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

    function formatTimeShort(dateStr) {
        if (!dateStr) return '';
        try {
            const d = parseUtcDate(dateStr);
            if (!d || isNaN(d.getTime())) return '';
            const pad = n => String(n).padStart(2, '0');
            return `${pad(d.getHours())}:${pad(d.getMinutes())}`;
        } catch {
            return '';
        }
    }

    // ==========================================
    // Auto-Resolve Detection
    // ==========================================
    function isAutoResolved(alert) {
        if (!alert) return false;
        if (alert.acknowledgedByUserId === 'System:AutoResolve' || String(alert.acknowledgedByUserId || '').includes('AutoResolve')) {
            return true;
        }
        const msg = alert.message || '';
        return msg.includes('[Tự động đóng') || msg.includes('Tự động đóng khi') || msg.includes('[Tự động giải tỏa');
    }

    function getAutoResolveBadge(incident) {
        if (!incident.isAcknowledged) return '';
        const alert = incident.latestAlert;
        if (!isAutoResolved(alert)) return '';

        if (incident.alertType === 'DeviceOffline') {
            return `
                <span class="incident-autoresolved-badge" title="Hệ thống tự động giải tỏa khi thiết bị gửi telemetry trở lại">
                    <i class="bi bi-magic"></i>
                    <span>Tự động đóng khi kết nối lại</span>
                </span>
            `;
        }
        return `
            <span class="incident-autoresolved-badge" title="Hệ thống tự động giải tỏa khi chỉ số môi trường trở lại ngưỡng an toàn">
                <i class="bi bi-magic"></i>
                <span>Tự động đóng khi chỉ số bình thường</span>
            </span>
        `;
    }

    // ==========================================
    // Snooze Storage Management
    // ==========================================
    function getSnoozedMap() {
        try {
            return JSON.parse(localStorage.getItem(SNOOZE_STORAGE_KEY) || '{}');
        } catch {
            return {};
        }
    }

    function saveSnoozedMap(map) {
        try {
            localStorage.setItem(SNOOZE_STORAGE_KEY, JSON.stringify(map));
        } catch {
            // ignore
        }
    }

    function cleanExpiredSnoozes() {
        const map = getSnoozedMap();
        const now = Date.now();
        let changed = false;
        for (const [key, exp] of Object.entries(map)) {
            if (exp <= now) {
                delete map[key];
                changed = true;
            }
        }
        if (changed) saveSnoozedMap(map);
    }

    function getIncidentSnoozeKey(deviceId, alertType) {
        return `${deviceId || 'ESP32'}__${alertType || 'General'}`;
    }

    function getSnoozeRemainingMinutes(deviceId, alertType) {
        const map = getSnoozedMap();
        const key = getIncidentSnoozeKey(deviceId, alertType);
        const exp = map[key] || map[deviceId || 'ESP32'];
        if (!exp) return 0;
        const remaining = Math.max(0, Math.ceil((exp - Date.now()) / (60 * 1000)));
        return remaining;
    }

    function toggleSnooze(deviceId, alertType) {
        const map = getSnoozedMap();
        const key = getIncidentSnoozeKey(deviceId, alertType);
        const currentRemaining = getSnoozeRemainingMinutes(deviceId, alertType);
        if (currentRemaining > 0) {
            delete map[key];
            delete map[deviceId || 'ESP32'];
            saveSnoozedMap(map);
            return 0;
        } else {
            map[key] = Date.now() + SNOOZE_DURATION_MS;
            saveSnoozedMap(map);
            return 15;
        }
    }

    // ==========================================
    // Parsing & Details Extraction
    // ==========================================
    function parseAlertDetails(alert) {
        const meta = ALERT_META[alert.alertType] || {
            title: alert.alertType || 'Cảnh báo hệ thống',
            icon: 'bi-exclamation-triangle-fill',
            sub: 'Cảnh báo giám sát nông nghiệp',
            hint: 'Kiểm tra hiện trạng thiết bị và môi trường xung quanh vị trí đo.'
        };

        let rawMessage = alert.message || '';
        let lastReadingText = null;

        const lastReadingMatch = rawMessage.match(/Last reading:\s*([0-9T:\-\.]+Z?)/i);
        const vnLastReadingMatch = rawMessage.match(/Ghi nhận cuối:\s*([0-9]{2}:[0-9]{2}\s*·\s*[0-9]{2}\/[0-9]{2}\/[0-9]{4})/i);
        if (lastReadingMatch && lastReadingMatch[1]) {
            const rawDate = lastReadingMatch[1].replace(/Z?\.?$/, '');
            lastReadingText = formatDateTimeClean(rawDate);
        } else if (vnLastReadingMatch && vnLastReadingMatch[1]) {
            lastReadingText = vnLastReadingMatch[1];
        }

        let cleanSummary = rawMessage
            .replace(/Last reading:\s*[0-9T:\-\.]+Z?\.?/gi, '')
            .replace(/\[Tự động đóng.*?\]/gi, '')
            .replace(/\[Tự động giải tỏa.*?\]/gi, '')
            .trim();

        cleanSummary = cleanSummary
            .replace('Device has not sent any telemetry for more than 15 minutes.', 'Thiết bị không gửi tín hiệu quan trắc trong hơn 15 phút qua.')
            .replace(/Device has not sent telemetry for more than (\d+) minutes\.?/gi, 'Thiết bị không gửi tín hiệu đo trong hơn $1 phút.')
            .replace(/Device has not sent any telemetry for more than (\d+) minutes\.?/gi, 'Thiết bị không gửi tín hiệu đo trong hơn $1 phút.')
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

        if (!cleanSummary) {
            cleanSummary = meta.sub;
        }

        return {
            meta,
            lastReadingText,
            cleanSummary
        };
    }

    function getSeverityInfo(severity) {
        const s = (severity || '').toLowerCase();
        if (s === 'critical' || s === 'danger' || s === 'high') {
            return {
                badge: '<span class="badge bg-danger-subtle text-danger border border-danger-subtle px-2 py-1"><i class="bi bi-exclamation-octagon-fill me-1"></i>Nguy cấp</span>',
                iconClass: 'alert-icon-critical',
                levelText: 'Nguy cấp',
                rank: 3
            };
        }
        if (s === 'warning' || s === 'medium') {
            return {
                badge: '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle px-2 py-1"><i class="bi bi-exclamation-triangle-fill me-1"></i>Cảnh báo</span>',
                iconClass: 'alert-icon-warning',
                levelText: 'Cảnh báo',
                rank: 2
            };
        }
        return {
            badge: '<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle px-2 py-1"><i class="bi bi-info-circle-fill me-1"></i>Thông tin</span>',
            iconClass: 'alert-icon-info',
            levelText: 'Thông tin',
            rank: 1
        };
    }

    function getRecoveryBadge(items) {
        return items.some(item => item.recoveredAt)
            ? '<span class="badge bg-success-subtle text-success ms-1">Chỉ số đã hồi phục</span>'
            : '';
    }

    function getStatusBadge(isAcknowledged) {
        if (isAcknowledged) {
            return '<span class="badge bg-success-subtle text-success border border-success-subtle px-2 py-1 d-inline-flex align-items-center"><i class="bi bi-check2 me-1"></i>Đã xử lý</span>';
        }
        return '<span class="badge bg-danger-subtle text-danger border border-danger-subtle px-2 py-1 d-inline-flex align-items-center gap-1"><span class="alert-pulse-dot" aria-hidden="true"></span>Chưa xử lý</span>';
    }

    // ==========================================
    // Smart Incident Grouping Logic
    // ==========================================
    function groupAlerts(alertsList) {
        cleanExpiredSnoozes();
        if (!isGroupingEnabled) {
            const listSingle = alertsList.map(a => {
                const remainingMinutes = getSnoozeRemainingMinutes(a.deviceId, a.alertType);
                return {
                    key: `single_${a.id}`,
                    id: a.id,
                    deviceId: a.deviceId,
                    alertType: a.alertType,
                    severity: a.severity,
                    isAcknowledged: Boolean(a.isAcknowledged),
                    latestAlert: a,
                    triggeredAt: a.triggeredAt,
                    firstTriggeredAt: a.triggeredAt,
                    count: 1,
                    items: [a],
                    snoozeRemainingMinutes: remainingMinutes
                };
            });
            // Ưu tiên hiển thị: Chưa xử lý lên đầu, sau đó theo thời gian mới nhất giảm dần
            listSingle.sort((a, b) => (a.isAcknowledged === b.isAcknowledged ? 0 : a.isAcknowledged ? 1 : -1) || new Date(b.triggeredAt) - new Date(a.triggeredAt));
            return listSingle;
        }

        const groupMap = new Map();

        for (const alert of alertsList) {
            const dev = alert.deviceId || 'ESP32';
            const type = alert.alertType || 'General';
            const statusKey = alert.isAcknowledged ? 'resolved' : 'unresolved';
            const key = `${dev}__${type}__${statusKey}`;

            if (!groupMap.has(key)) {
                groupMap.set(key, {
                    key,
                    id: alert.id,
                    deviceId: dev,
                    alertType: type,
                    severity: alert.severity,
                    isAcknowledged: Boolean(alert.isAcknowledged),
                    latestAlert: alert,
                    triggeredAt: alert.triggeredAt,
                    firstTriggeredAt: alert.triggeredAt,
                    count: 0,
                    items: [],
                    snoozeRemainingMinutes: getSnoozeRemainingMinutes(dev, type)
                });
            }

            const incident = groupMap.get(key);
            incident.count++;
            incident.items.push(alert);

            if (new Date(alert.triggeredAt) > new Date(incident.triggeredAt)) {
                incident.triggeredAt = alert.triggeredAt;
                incident.latestAlert = alert;
                incident.id = alert.id;
            }
            if (new Date(alert.triggeredAt) < new Date(incident.firstTriggeredAt)) {
                incident.firstTriggeredAt = alert.triggeredAt;
            }

            const currentRank = getSeverityInfo(incident.severity).rank;
            const newRank = getSeverityInfo(alert.severity).rank;
            if (newRank > currentRank) {
                incident.severity = alert.severity;
            }
        }

        const incidents = Array.from(groupMap.values());
        for (const inc of incidents) {
            inc.items.sort((a, b) => new Date(b.triggeredAt) - new Date(a.triggeredAt));
        }

        // Ưu tiên hiển thị: Sự cố Chưa xử lý lên đầu, sau đó theo thời gian phát sinh mới nhất giảm dần
        incidents.sort((a, b) => (a.isAcknowledged === b.isAcknowledged ? 0 : a.isAcknowledged ? 1 : -1) || new Date(b.triggeredAt) - new Date(a.triggeredAt));
        return incidents;
    }

    // ==========================================
    // UI Rendering Functions
    // ==========================================
    function renderSkeleton() {
        list.replaceChildren();
        for (let i = 0; i < 4; i++) {
            const card = document.createElement('article');
            card.className = 'igms-alert-card border p-3 d-flex align-items-center gap-3';
            card.innerHTML = `
                <div class="skeleton" style="width: 44px; height: 44px; border-radius: 0.75rem; flex-shrink: 0;"></div>
                <div class="flex-grow-1">
                    <div class="d-flex align-items-center gap-2 mb-2">
                        <div class="skeleton skeleton-title" style="width: 25%; margin-bottom: 0;"></div>
                        <div class="skeleton" style="width: 4rem; height: 1.25rem; border-radius: 1rem;"></div>
                        <div class="skeleton" style="width: 5rem; height: 1.25rem; border-radius: 1rem;"></div>
                    </div>
                    <div class="skeleton skeleton-text" style="width: 60%; margin-bottom: 0;"></div>
                </div>
                <div class="d-none d-sm-flex flex-column align-items-end gap-1">
                    <div class="skeleton" style="width: 7rem; height: 1rem; border-radius: 4px;"></div>
                    <div class="skeleton" style="width: 5rem; height: 1.25rem; border-radius: 1rem;"></div>
                </div>
                <div class="skeleton" style="width: 1.5rem; height: 1.5rem; border-radius: 50%;"></div>
            `;
            list.append(card);
        }
    }

    function renderEmptyState(message = 'Không có cảnh báo nào') {
        list.replaceChildren();
        const empty = document.createElement('div');
        empty.className = 'igms-empty-state card rounded-4 border p-5 text-center';
        empty.innerHTML = `
            <div class="igms-empty-icon mb-3">
                <i class="bi bi-bell-slash text-muted" style="font-size: 3rem;"></i>
            </div>
            <h3 class="h5 fw-bold mb-2">${message}</h3>
            <p class="text-muted mb-0">Hệ thống đang hoạt động an toàn và không ghi nhận sự cố bất thường.</p>
        `;
        list.append(empty);
        if (paginationContainer) paginationContainer.style.display = 'none';
    }

    function renderIncidentCard(incident) {
        const { meta, cleanSummary } = parseAlertDetails(incident.latestAlert);
        const sev = getSeverityInfo(incident.severity);

        const card = document.createElement('article');
        card.className = `igms-alert-card ${incident.isAcknowledged ? 'is-resolved' : 'is-unresolved'}`;
        card.setAttribute('role', 'button');
        card.setAttribute('tabindex', '0');
        card.setAttribute('data-incident-key', incident.key);
        card.setAttribute('data-alert-id', incident.id);
        card.setAttribute('aria-label', `${meta.title} - ${incident.deviceId || 'ESP32'} - ${incident.isAcknowledged ? 'Đã xử lý' : 'Chưa xử lý'}`);

        let repeatBadgeHtml = '';
        if (incident.count > 1) {
            const timeSinceFirst = formatTimeShort(incident.firstTriggeredAt);
            repeatBadgeHtml = `
                <span class="incident-repeat-badge ${incident.isAcknowledged ? 'is-resolved' : ''}">
                    <i class="bi bi-arrow-repeat"></i>
                    <span>Lặp lại ${incident.count} lần${timeSinceFirst ? ` (Từ ${timeSinceFirst})` : ''}</span>
                </span>
            `;
        }

        let snoozeBadgeHtml = '';
        if (incident.snoozeRemainingMinutes > 0) {
            snoozeBadgeHtml = `
                <span class="incident-snooze-badge" title="Tạm ẩn chuông/thông báo lặp trong ${incident.snoozeRemainingMinutes} phút">
                    <i class="bi bi-bell-slash"></i>
                    <span>Đang tạm ẩn (${incident.snoozeRemainingMinutes}p)</span>
                </span>
            `;
        }

        // Badge Auto-Resolved
        const autoResolvedBadgeHtml = getAutoResolveBadge(incident);

        card.innerHTML = `
            <div class="alert-icon-box ${sev.iconClass}">
                <i class="bi ${meta.icon}" aria-hidden="true"></i>
            </div>
            <div class="flex-grow-1 min-w-0">
                <div class="d-flex align-items-center gap-2 flex-wrap mb-1">
                    <span class="fw-bold text-dark text-truncate alert-title-text">${meta.title}</span>
                    <span class="badge bg-secondary-subtle text-secondary font-monospace" style="font-size: 0.72rem;">${incident.deviceId || 'ESP32'}</span>
                    ${sev.badge}
                    ${repeatBadgeHtml}
                    ${snoozeBadgeHtml}
                    ${autoResolvedBadgeHtml}
                </div>
                <p class="mb-0 text-muted small text-truncate alert-summary-text">${cleanSummary}</p>
            </div>
            <div class="d-flex align-items-center gap-3 flex-shrink-0 ms-auto ms-sm-0">
                <div class="text-end d-none d-sm-block">
                    <div class="small fw-semibold text-nowrap text-secondary">${formatDateTimeClean(incident.triggeredAt)}</div>
                    <div class="mt-1 alert-status-slot">${getStatusBadge(incident.isAcknowledged)}${getRecoveryBadge(incident.items)}</div>
                </div>
                <div class="d-sm-none text-end">
                    <div class="small fw-semibold text-nowrap mb-1 text-secondary">${formatTimeShort(incident.triggeredAt)}</div>
                    <div class="alert-status-slot">${getStatusBadge(incident.isAcknowledged)}${getRecoveryBadge(incident.items)}</div>
                </div>
                <i class="bi bi-chevron-right alert-chevron" aria-hidden="true"></i>
            </div>
        `;

        card.addEventListener('click', () => openAlertDetail(incident, card));
        card.addEventListener('keydown', (e) => {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                openAlertDetail(incident, card);
            }
        });

        return card;
    }

    // ==========================================
    // Client-side Filter, Archive & Fast Pagination
    // ==========================================
    function getFilteredIncidents() {
        const incidents = groupAlerts(rawAlerts);
        const filterVal = filterInput ? filterInput.value : '';
        const searchVal = quickSearchInput ? quickSearchInput.value.trim().toLowerCase() : '';
        const cleanedAt = Number(localStorage.getItem(CLEANUP_STORAGE_KEY) || 0);

        return incidents.filter(inc => {
            // Lọc theo tab
            if (filterVal === 'true' && !inc.isAcknowledged) return false;
            if (filterVal === 'false' && inc.isAcknowledged) return false;

            // Nếu người dùng đang ở tab "Tất cả" (view mặc định):
            // Tự động ẩn các cảnh báo đã xử lý cũ (phát sinh trước mốc Dọn dẹp) để màn hình chính luôn thoáng sạch.
            // Người dùng vẫn có thể xem lại 100% bằng cách chọn tab "Đã xử lý"!
            if (filterVal === '' && cleanedAt > 0 && inc.isAcknowledged) {
                const trigTime = new Date(inc.triggeredAt).getTime();
                const ackTime = inc.latestAlert.acknowledgedAt ? new Date(inc.latestAlert.acknowledgedAt).getTime() : trigTime;
                if (trigTime <= cleanedAt || ackTime <= cleanedAt) {
                    return false;
                }
            }

            // Lọc nhanh theo search input
            if (searchVal) {
                const title = (ALERT_META[inc.alertType]?.title || inc.alertType || '').toLowerCase();
                const device = (inc.deviceId || '').toLowerCase();
                const message = (inc.latestAlert.message || '').toLowerCase();
                if (!title.includes(searchVal) && !device.includes(searchVal) && !message.includes(searchVal)) {
                    return false;
                }
            }

            return true;
        });
    }

    function renderView() {
        const filtered = getFilteredIncidents();
        const totalItems = filtered.length;

        updateResolveAllButton();
        updateCleanupButton();

        if (totalItems === 0) {
            renderEmptyState(quickSearchInput?.value ? 'Không tìm thấy sự cố phù hợp' : 'Không có cảnh báo nào cần xử lý');
            setAlertsStatus('0 cảnh báo');
            return;
        }

        const totalPages = Math.max(1, Math.ceil(totalItems / PAGE_SIZE));
        if (currentPage > totalPages) currentPage = totalPages;
        if (currentPage < 1) currentPage = 1;

        const startIndex = (currentPage - 1) * PAGE_SIZE;
        const endIndex = Math.min(startIndex + PAGE_SIZE, totalItems);
        const pageItems = filtered.slice(startIndex, endIndex);

        list.replaceChildren();
        for (const incident of pageItems) {
            list.append(renderIncidentCard(incident));
        }

        renderPagination(totalItems, totalPages, startIndex, endIndex);

        setAlertsStatus(isGroupingEnabled
            ? `${totalItems} nhóm sự cố (${rawAlerts.length} cảnh báo)`
            : `${totalItems} cảnh báo`);
    }

    function renderPagination(totalItems, totalPages, startIndex, endIndex) {
        if (!paginationContainer || !paginationPages) return;

        if (totalItems <= PAGE_SIZE) {
            paginationContainer.style.display = 'none';
            return;
        }

        paginationContainer.style.display = 'flex';

        if (paginationSummary) {
            paginationSummary.textContent = `Hiển thị ${startIndex + 1} - ${endIndex} trên ${totalItems} ${isGroupingEnabled ? 'sự cố' : 'cảnh báo'}`;
        }

        paginationPages.replaceChildren();

        const prevLi = document.createElement('li');
        prevLi.className = `page-item ${currentPage === 1 ? 'disabled' : ''}`;
        prevLi.innerHTML = `<button type="button" class="page-link" aria-label="Trang trước"><i class="bi bi-chevron-left"></i></button>`;
        if (currentPage > 1) {
            prevLi.addEventListener('click', () => {
                currentPage--;
                renderView();
                window.scrollTo({ top: root.offsetTop - 80, behavior: 'smooth' });
            });
        }
        paginationPages.append(prevLi);

        for (let p = 1; p <= totalPages; p++) {
            if (totalPages > 7) {
                if (p > 1 && p < currentPage - 1 && p !== 2) continue;
                if (p < totalPages && p > currentPage + 1 && p !== totalPages - 1) continue;
            }

            const pageLi = document.createElement('li');
            pageLi.className = `page-item ${p === currentPage ? 'active' : ''}`;
            pageLi.innerHTML = `<button type="button" class="page-link">${p}</button>`;
            const targetPage = p;
            pageLi.addEventListener('click', () => {
                if (currentPage !== targetPage) {
                    currentPage = targetPage;
                    renderView();
                    window.scrollTo({ top: root.offsetTop - 80, behavior: 'smooth' });
                }
            });
            paginationPages.append(pageLi);
        }

        const nextLi = document.createElement('li');
        nextLi.className = `page-item ${currentPage === totalPages ? 'disabled' : ''}`;
        nextLi.innerHTML = `<button type="button" class="page-link" aria-label="Trang sau"><i class="bi bi-chevron-right"></i></button>`;
        if (currentPage < totalPages) {
            nextLi.addEventListener('click', () => {
                currentPage++;
                renderView();
                window.scrollTo({ top: root.offsetTop - 80, behavior: 'smooth' });
            });
        }
        paginationPages.append(nextLi);
    }

    // ==========================================
    // Dialog Detail & Timeline
    // ==========================================
    function openAlertDetail(incident, cardElement) {
        currentSelectedIncident = incident;

        const alert = incident.latestAlert;
        if (dialogAssistantBtn) {
            dialogAssistantBtn.hidden = !alert.parcelId || !alert.climateProfileId ||
                !['AirTemperatureHigh', 'AirHumidityLow'].includes(alert.alertType);
        }
        const { meta, lastReadingText, cleanSummary } = parseAlertDetails(alert);
        const sev = getSeverityInfo(incident.severity);

        dialogIconBox.className = `topbar-page-badge ${sev.iconClass} d-flex align-items-center justify-content-center rounded-3 flex-shrink-0`;
        dialogIcon.className = `bi ${meta.icon} fs-5`;
        dialogTitle.textContent = meta.title;
        dialogDevice.textContent = incident.deviceId || 'ESP32';
        dialogSub.textContent = meta.sub;

        dialogSeverity.innerHTML = sev.badge;
        dialogStatus.innerHTML = getStatusBadge(incident.isAcknowledged) + getRecoveryBadge(incident.items);
        dialogTime.textContent = formatDateTimeClean(incident.triggeredAt) || '—';
        dialogLastReading.textContent = lastReadingText || (alert.alertType === 'DeviceOffline' ? 'Không có dữ liệu' : formatDateTimeClean(alert.triggeredAt));

        dialogMessage.textContent = cleanSummary;
        dialogHint.textContent = meta.hint;

        if (dialogTimelineBox && dialogTimelineList && incident.items && incident.items.length > 0) {
            dialogTimelineBox.style.display = 'block';
            if (dialogTimelineHeading) {
                dialogTimelineHeading.textContent = incident.count > 1
                    ? `Chuỗi sự cố lặp lại (${incident.count} cảnh báo)`
                    : 'Lịch sử sự cố (1 lần)';
            }
            if (dialogTimelineCount) {
                dialogTimelineCount.textContent = `${incident.count} lần`;
            }

            dialogTimelineList.replaceChildren();
            for (const item of incident.items) {
                const itemDetails = parseAlertDetails(item);
                const autoTag = isAutoResolved(item) ? '<span class="badge bg-success-subtle text-success py-0.5 px-1.5 ms-1" style="font-size: 0.65rem;"><i class="bi bi-magic me-0.5"></i>Tự động đóng</span>' : '';
                const row = document.createElement('div');
                row.className = 'incident-timeline-item';
                row.innerHTML = `
                    <div class="d-flex align-items-center gap-2">
                        <span class="incident-timeline-time">${formatDateTimeClean(item.triggeredAt)}</span>
                        ${item.isAcknowledged ? '<span class="badge bg-success-subtle text-success py-0.5 px-1.5" style="font-size: 0.65rem;">Đã xử lý</span>' : '<span class="badge bg-danger-subtle text-danger py-0.5 px-1.5" style="font-size: 0.65rem;">Chưa xử lý</span>'}
                        ${autoTag}
                    </div>
                    <div class="incident-timeline-reading text-truncate ms-2" style="max-width: 250px;">
                        ${itemDetails.lastReadingText ? `Đo lúc ${itemDetails.lastReadingText}` : (item.message || 'Ghi nhận sự cố')}
                    </div>
                `;
                dialogTimelineList.append(row);
            }
        } else if (dialogTimelineBox) {
            dialogTimelineBox.style.display = 'none';
        }

        updateSnoozeButtonState(incident);

        if (incident.isAcknowledged) {
            dialogResolvedNotice.classList.remove('d-none');
            dialogResolvedNotice.style.display = 'inline-flex';
            if (isAutoResolved(incident.latestAlert)) {
                dialogResolvedNotice.innerHTML = '<i class="bi bi-magic me-1"></i> Sự cố này đã được hệ thống tự động giải tỏa';
            } else {
                dialogResolvedNotice.innerHTML = '<i class="bi bi-check-circle-fill me-1"></i> Sự cố này đã được xác nhận xử lý';
            }
            confirmBtn.classList.add('d-none');
            confirmBtn.style.display = 'none';
        } else {
            dialogResolvedNotice.classList.add('d-none');
            dialogResolvedNotice.style.display = 'none';
            confirmBtn.classList.remove('d-none');
            confirmBtn.style.display = 'inline-flex';
            confirmBtn.disabled = false;

            const unresolvedCount = incident.items.filter(i => !i.isAcknowledged).length;
            if (unresolvedCount > 1) {
                confirmBtnText.innerHTML = `<i class="bi bi-check2-all fs-6"></i> <span>Xác nhận xử lý toàn bộ chuỗi (${unresolvedCount} cảnh báo)</span>`;
            } else {
                confirmBtnText.innerHTML = `<i class="bi bi-check2-circle fs-6"></i> <span>Xác nhận đã xử lý</span>`;
            }
        }

        if (typeof detailDialog.showModal === 'function') {
            detailDialog.showModal();
        }
    }

    function updateSnoozeButtonState(incident) {
        if (!dialogSnoozeBtn) return;
        const remaining = getSnoozeRemainingMinutes(incident.deviceId, incident.alertType);
        if (remaining > 0) {
            dialogSnoozeBtn.className = 'btn btn-warning btn-sm rounded-pill fw-semibold d-inline-flex align-items-center gap-1 px-3 py-2';
            dialogSnoozeBtn.innerHTML = `<i class="bi bi-bell"></i> <span>Bỏ tạm ẩn (còn ${remaining}p)</span>`;
        } else {
            dialogSnoozeBtn.className = 'btn btn-outline-secondary btn-sm rounded-pill fw-semibold d-inline-flex align-items-center gap-1 px-3 py-2';
            dialogSnoozeBtn.innerHTML = `<i class="bi bi-bell-slash"></i> <span>Tạm ẩn 15 phút</span>`;
        }
    }

    dialogAssistantBtn?.addEventListener('click', () => {
        const alert = currentSelectedIncident?.latestAlert;
        if (!alert || dialogAssistantBtn.hidden) return;
        detailDialog.close();
        document.dispatchEvent(new CustomEvent('farm-assistant:open-alert', {
            detail: { parcelId: String(alert.parcelId), alertId: String(alert.id) }
        }));
    });

    // ==========================================
    // Batch Acknowledge Functions
    // ==========================================
    async function acknowledgeAlertIds(idList) {
        if (!idList || !idList.length) return;
        const rootUrl = root.dataset.acknowledgeUrl;

        const CHUNK_SIZE = 5;
        for (let i = 0; i < idList.length; i += CHUNK_SIZE) {
            const chunk = idList.slice(i, i + CHUNK_SIZE);
            await Promise.all(chunk.map(id => {
                const url = new URL(rootUrl, location.href);
                url.searchParams.set('id', id);
                url.searchParams.set('unresolve', 'false');
                return fetch(url, {
                    method: 'POST',
                    headers: { RequestVerificationToken: token }
                });
            }));
        }
    }

    if (confirmBtn) {
        confirmBtn.addEventListener('click', async () => {
            if (!currentSelectedIncident || saving) return;
            saving = true;
            confirmBtn.disabled = true;
            confirmBtn.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span> <span>Đang xử lý…</span>';

            try {
                const unackItems = currentSelectedIncident.items.filter(i => !i.isAcknowledged);
                const idsToAck = unackItems.map(i => i.id);

                await acknowledgeAlertIds(idsToAck);

                for (const item of currentSelectedIncident.items) {
                    item.isAcknowledged = true;
                }
                currentSelectedIncident.isAcknowledged = true;

                for (const raw of rawAlerts) {
                    if (idsToAck.includes(raw.id)) {
                        raw.isAcknowledged = true;
                    }
                }

                if (typeof detailDialog.close === 'function') {
                    detailDialog.close();
                }

                if (window.igmsToast) {
                    window.igmsToast(`Đã xử lý chuỗi sự cố (${idsToAck.length} cảnh báo).`, 'success');
                } else if (window.igmsNotify) {
                    window.igmsNotify(`Đã xử lý chuỗi sự cố (${idsToAck.length} cảnh báo).`);
                }

                renderView();
                updateAlertCounters();
            } catch (err) {
                console.error('Lỗi khi xác nhận chuỗi sự cố:', err);
                if (window.igmsToast) {
                    window.igmsToast('Không thể xác nhận cảnh báo. Vui lòng thử lại.', 'danger');
                }
                confirmBtn.disabled = false;
                confirmBtn.innerHTML = '<i class="bi bi-check2-circle fs-6"></i> <span>Thử lại</span>';
            } finally {
                saving = false;
            }
        });
    }

    if (dialogSnoozeBtn) {
        dialogSnoozeBtn.addEventListener('click', () => {
            if (!currentSelectedIncident) return;
            const newMinutes = toggleSnooze(currentSelectedIncident.deviceId, currentSelectedIncident.alertType);
            currentSelectedIncident.snoozeRemainingMinutes = newMinutes;

            updateSnoozeButtonState(currentSelectedIncident);
            renderView();

            if (newMinutes > 0) {
                if (window.igmsToast) {
                    window.igmsToast(`Đã tạm ẩn cảnh báo lặp từ ${currentSelectedIncident.deviceId} trong 15 phút.`, 'warning');
                }
            } else {
                if (window.igmsToast) {
                    window.igmsToast(`Đã bỏ tạm ẩn cho ${currentSelectedIncident.deviceId}.`, 'info');
                }
            }
        });
    }

    function updateResolveAllButton() {
        if (!resolveAllBtn) return;
        const unackCount = rawAlerts.filter(a => !a.isAcknowledged).length;
        resolveAllBtn.style.display = 'inline-flex';
        if (unackCount > 0) {
            resolveAllBtn.disabled = false;
            resolveAllBtn.classList.remove('opacity-50');
            resolveAllBtn.innerHTML = `<i class="bi bi-check-all fs-6"></i> <span>Xử lý tất cả (${unackCount})</span>`;
            resolveAllBtn.title = `Xác nhận đã xử lý toàn bộ ${unackCount} cảnh báo`;
        } else {
            resolveAllBtn.disabled = true;
            resolveAllBtn.classList.add('opacity-50');
            resolveAllBtn.innerHTML = `<i class="bi bi-check-all fs-6 text-muted"></i> <span>Xử lý tất cả (0)</span>`;
            resolveAllBtn.title = 'Hiện không có cảnh báo chưa xử lý nào';
        }
    }

    function updateCleanupButton() {
        if (!cleanupBtn) return;
        const resolvedCount = rawAlerts.filter(a => a.isAcknowledged).length;
        cleanupBtn.style.display = 'inline-flex';
        if (resolvedCount > 0) {
            cleanupBtn.disabled = false;
            cleanupBtn.classList.remove('opacity-50');
            cleanupBtn.innerHTML = `<i class="bi bi-stars text-warning"></i> <span>Dọn dẹp đã xử lý (${resolvedCount})</span>`;
            cleanupBtn.title = `Dọn dẹp ${resolvedCount} cảnh báo đã xử lý khỏi màn hình chính`;
        } else {
            cleanupBtn.disabled = true;
            cleanupBtn.classList.add('opacity-50');
            cleanupBtn.innerHTML = `<i class="bi bi-stars text-muted"></i> <span>Dọn dẹp đã xử lý (0)</span>`;
            cleanupBtn.title = 'Hiện không có cảnh báo đã xử lý nào để dọn dẹp';
        }
    }

    // Xử lý nút Dọn dẹp đã xử lý
    if (cleanupBtn) {
        cleanupBtn.addEventListener('click', () => {
            const resolvedCount = rawAlerts.filter(a => a.isAcknowledged).length;
            if (resolvedCount === 0) return;

            localStorage.setItem(CLEANUP_STORAGE_KEY, String(Date.now()));
            currentPage = 1;
            renderView();

            if (window.igmsToast) {
                window.igmsToast(`Đã dọn dẹp gọn ${resolvedCount} cảnh báo đã xử lý khỏi màn hình chính. Dữ liệu lịch sử vẫn được bảo toàn cho Báo cáo.`, 'success');
            }
        });
    }

    if (resolveAllBtn) {
        resolveAllBtn.addEventListener('click', async () => {
            const unackAlerts = rawAlerts.filter(a => !a.isAcknowledged);
            if (!unackAlerts.length) return;

            const confirmed = typeof window.igmsConfirm === 'function'
                ? await window.igmsConfirm({
                    title: 'Xác nhận xử lý toàn bộ cảnh báo',
                    message: `Bạn có chắc chắn muốn đánh dấu đã xử lý toàn bộ ${unackAlerts.length} cảnh báo chưa xử lý không?`,
                    confirmText: `Xử lý tất cả (${unackAlerts.length})`,
                    cancelText: 'Hủy',
                    tone: 'info'
                })
                : false;
            if (!confirmed) return;

            resolveAllBtn.disabled = true;
            resolveAllBtn.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span> Đang xử lý...';

            try {
                const ids = unackAlerts.map(a => a.id);
                await acknowledgeAlertIds(ids);

                for (const a of rawAlerts) {
                    a.isAcknowledged = true;
                }

                if (window.igmsToast) {
                    window.igmsToast(`Đã xử lý toàn bộ ${ids.length} cảnh báo thành công!`, 'success');
                } else if (window.igmsNotify) {
                    window.igmsNotify(`Đã xử lý toàn bộ ${ids.length} cảnh báo thành công!`);
                }

                renderView();
                updateAlertCounters();
            } catch (err) {
                console.error('Lỗi xử lý tất cả cảnh báo:', err);
                if (window.igmsToast) {
                    window.igmsToast('Có lỗi xảy ra khi xử lý toàn bộ cảnh báo.', 'danger');
                }
            } finally {
                resolveAllBtn.disabled = false;
                updateResolveAllButton();
                updateCleanupButton();
            }
        });
    }

    // ==========================================
    // Live Stream Buffer & Zero-Jitter Realtime
    // ==========================================
    async function handleLiveStreamUpdate() {
        try {
            const url = new URL(root.dataset.alertsUrl, location.href);
            url.searchParams.set('pageSize', '100');
            url.searchParams.set('page', '1');

            const response = await fetch(url);
            if (response.redirected || !response.ok) return;
            const result = await response.json();
            const fetchedAlerts = result.items || [];

            const currentIds = new Set(rawAlerts.map(a => a.id));
            const newIncomingAlerts = fetchedAlerts.filter(a => !currentIds.has(a.id));

            if (!newIncomingAlerts.length) {
                rawAlerts = fetchedAlerts;
                renderView();
                updateAlertCounters();
                return;
            }

            let hasNewGroup = false;
            const existingKeys = new Set(groupAlerts(rawAlerts).map(i => i.key));

            for (const newAlert of newIncomingAlerts) {
                const dev = newAlert.deviceId || 'ESP32';
                const type = newAlert.alertType || 'General';
                const statusKey = newAlert.isAcknowledged ? 'resolved' : 'unresolved';
                const key = `${dev}__${type}__${statusKey}`;

                if (existingKeys.has(key)) {
                    const card = list.querySelector(`[data-incident-key="${key}"]`);
                    if (card) {
                        card.classList.remove('igms-alert-pulse');
                        void card.offsetWidth;
                        card.classList.add('igms-alert-pulse');
                        setTimeout(() => card.classList.remove('igms-alert-pulse'), 2500);
                    }
                } else {
                    hasNewGroup = true;
                }
            }

            rawAlerts = fetchedAlerts;

            const isUserReadingBelow = window.scrollY > 150;
            const isDialogOpen = detailDialog && detailDialog.open;

            if (hasNewGroup && (isUserReadingBelow || isDialogOpen)) {
                streamBuffer.push(...newIncomingAlerts);
                if (streamBufferContainer && streamBufferText) {
                    streamBufferContainer.style.display = 'flex';
                    streamBufferText.textContent = `↑ Có ${streamBuffer.length} cảnh báo mới — Nhấn để xem`;
                }
            } else {
                renderView();
            }

            updateAlertCounters();
        } catch (err) {
            console.warn('Lỗi khi cập nhật realtime:', err);
        }
    }

    if (streamBufferPill) {
        streamBufferPill.addEventListener('click', () => {
            window.scrollTo({ top: root.offsetTop - 80, behavior: 'smooth' });
            streamBuffer = [];
            if (streamBufferContainer) streamBufferContainer.style.display = 'none';
            currentPage = 1;
            renderView();
        });
    }

    // ==========================================
    // Fetch Initial Data
    // ==========================================
    function setAlertsStatus(text, iconClass = 'bi-bell-fill text-warning') {
        if (!status) return;
        if (statusText) {
            statusText.textContent = text;
        } else {
            status.innerHTML = `<i class="bi ${iconClass} me-1" aria-hidden="true"></i><span id="alerts-status-text">${text}</span>`;
        }
    }

    async function loadAlerts() {
        if (loading) return;
        loading = true;
        if (filterInput) filterInput.disabled = true;
        if (refreshBtn) refreshBtn.disabled = true;
        setAlertsStatus('Đang tải cảnh báo…', 'bi-arrow-clockwise text-muted');
        renderSkeleton();

        try {
            const url = new URL(root.dataset.alertsUrl, location.href);
            url.searchParams.set('pageSize', '100');
            url.searchParams.set('page', '1');

            const response = await fetch(url);
            if (response.status === 401 || (response.redirected && response.url.includes('/Account/Login'))) {
                window.location.href = '/Account/Login';
                return;
            }
            if (response.status === 403) {
                rawAlerts = [];
                currentPage = 1;
                renderView();
                renderEmptyState('Bạn hiện chưa được phân công vào vườn nào');
                setAlertsStatus('Chưa phân công vườn', 'bi-info-circle text-warning');
                updateAlertCounters();
                return;
            }
            if (response.redirected || !response.ok) throw new Error('Lỗi kết nối máy chủ');
            const result = await response.json();

            rawAlerts = result.items || [];
            currentPage = 1;
            renderView();
            handleDeepLink(rawAlerts);
            updateAlertCounters();
        } catch (err) {
            console.error('Lỗi tải cảnh báo:', err);
            setAlertsStatus('Lỗi tải dữ liệu', 'bi-exclamation-triangle text-danger');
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
            document.getElementById('btn-retry-alerts')?.addEventListener('click', loadAlerts);
        } finally {
            if (filterInput) filterInput.disabled = false;
            if (refreshBtn) refreshBtn.disabled = false;
            loading = false;
        }
    }

    async function updateAlertCounters() {
        try {
            const totalAll = rawAlerts.length;
            const totalUnresolved = rawAlerts.filter(a => !a.isAcknowledged).length;
            const totalResolved = Math.max(0, totalAll - totalUnresolved);

            const badgeAll = document.getElementById('badge-count-all');
            const badgeUnresolved = document.getElementById('badge-count-unresolved');
            const badgeResolved = document.getElementById('badge-count-resolved');

            if (badgeAll) badgeAll.textContent = totalAll > 99 ? '99+' : totalAll;
            if (badgeUnresolved) badgeUnresolved.textContent = totalUnresolved > 99 ? '99+' : totalUnresolved;
            if (badgeResolved) badgeResolved.textContent = totalResolved > 99 ? '99+' : totalResolved;

            document.querySelectorAll('#alert-counter, .alert-counter-mobile, .sidebar-alert-count, [data-notification-unread-badge]').forEach(counter => {
                counter.textContent = totalUnresolved > 99 ? '99+' : totalUnresolved;
                counter.style.display = totalUnresolved > 0 ? '' : 'none';
            });
        } catch {
            // ignore
        }
    }

    // ==========================================
    // Deep Link & Global Handlers
    // ==========================================
    function handleDeepLink(items) {
        if (deepLinkHandled) return;
        const urlParams = new URLSearchParams(window.location.search);
        const targetAlertId = urlParams.get('openAlertId') || urlParams.get('alertId') || urlParams.get('id');
        if (!targetAlertId) return;

        const targetAlert = items?.find(a => String(a.id) === String(targetAlertId));
        if (targetAlert) {
            deepLinkHandled = true;

            const cleanUrl = new URL(window.location.href);
            cleanUrl.searchParams.delete('openAlertId');
            cleanUrl.searchParams.delete('alertId');
            cleanUrl.searchParams.delete('id');
            window.history.replaceState({}, document.title, cleanUrl.toString());

            const incidents = groupAlerts(rawAlerts);
            const targetIncident = incidents.find(inc => inc.items.some(i => String(i.id) === String(targetAlertId)));

            if (targetIncident) {
                setTimeout(() => {
                    openAlertDetail(targetIncident);
                }, 200);
            }
        }
    }

    window.igmsOpenAlertDetail = (alertId) => {
        const incidents = groupAlerts(rawAlerts);
        const targetIncident = incidents.find(inc => inc.items.some(i => String(i.id) === String(alertId)));
        if (targetIncident) {
            openAlertDetail(targetIncident);
        }
    };

    // ==========================================
    // Event Listeners
    // ==========================================
    if (toggleGroupSwitch) {
        toggleGroupSwitch.addEventListener('change', (e) => {
            isGroupingEnabled = e.target.checked;
            localStorage.setItem(GROUPING_STORAGE_KEY, String(isGroupingEnabled));
            currentPage = 1;
            renderView();
            if (window.igmsToast) {
                window.igmsToast(isGroupingEnabled ? 'Đã bật gom nhóm cảnh báo trùng lặp.' : 'Đã tắt gom nhóm (hiển thị từng bản ghi riêng lẻ).', 'info');
            }
        });
    }

    document.querySelectorAll('input[name="alerts-filter-tab"]').forEach(radio => {
        radio.addEventListener('change', (e) => {
            if (filterInput) filterInput.value = e.target.value;
            currentPage = 1;
            renderView();
        });
    });

    if (quickSearchInput) {
        quickSearchInput.addEventListener('input', () => {
            currentPage = 1;
            renderView();
        });
    }

    if (refreshBtn) {
        refreshBtn.addEventListener('click', loadAlerts);
    }

    if (detailDialog) {
        detailDialog.querySelectorAll('[data-close-dialog]').forEach(btn => {
            btn.addEventListener('click', () => detailDialog.close());
        });

        detailDialog.addEventListener('click', (event) => {
            const rect = detailDialog.getBoundingClientRect();
            const isInDialog = (
                rect.top <= event.clientY &&
                event.clientY <= rect.top + rect.height &&
                rect.left <= event.clientX &&
                event.clientX <= rect.left + rect.width
            );
            if (!isInDialog) {
                detailDialog.close();
            }
        });

        detailDialog.addEventListener('cancel', event => {
            if (saving) event.preventDefault();
        });
    }

    window.__igmsHandlesScopeChanged = true;
    window.addEventListener('igms:scope-changed', event => {
        if (event.detail?.forceLogout) return;
        void loadAlerts();
    });

    window.addEventListener('igms:alerts-updated', () => {
        handleLiveStreamUpdate();
    });

    setInterval(() => {
        if (!document.hidden && !loading && !saving) {
            handleLiveStreamUpdate();
        }
    }, 15000);

    void loadAlerts();
})();
