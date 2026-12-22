/**
 * IGMS Farmer Devices Control - Vanilla JS ES6+ Real-time Controller
 * Multi-device Responsive Bento Card Grid & Dynamic Manual Irrigation Modal
 * Tech Stack: Vanilla JavaScript, Bootstrap 5.3.3, Microsoft SignalR Client
 * Không sử dụng jQuery, React, Vue hoặc Tailwind CSS.
 */
(() => {
    "use strict";

    const root = document.getElementById("farmer-devices");
    if (!root) return;

    // Core State
    const state = {
        devices: [],
        parcels: [],
        manualEnabled: true,
        selectedZone: "all",
        selectedStatus: "all",
        searchQuery: "",
        activeModalDeviceCode: null,
        modalSelectedRelay: 1,
        modalSelectedLightDuration: 30,
        modalSelectedLightUnit: "sec",
        ledStates: {},
        modalSelectedDuration: 600, // 10 mins default
        modalSelectedUnit: "min",
        isBusy: false,
        deadlines: {}, // deviceCode -> timestamp ms
        totalDurations: {} // deviceCode -> total duration in seconds
    };

    const ONLINE_WINDOW_MS = 20 * 1000;
    const WATCHDOG_INTERVAL_MS = 2 * 1000;
    const OFFLINE_CONTROL_TITLE = "Thiết bị đang mất kết nối, không thể điều khiển từ xa";

    // DOM Elements Cache
    const DOM = {
        grid: document.getElementById("deviceGrid"),
        manualSwitch: document.getElementById("manual-irrigation"),
        emergencyBtn: document.getElementById("emergency-irrigation"),
        reloadBtn: document.getElementById("reload-devices"),
        onlineBadge: document.getElementById("devices-online-badge"),
        countText: document.getElementById("devices-count-text"),
        emergencyDialog: document.getElementById("emergency-irrigation-dialog"),
        confirmEmergencyBtn: document.getElementById("confirm-emergency-irrigation"),

        // Filter Toolbar
        zoneFilterSelect: document.getElementById("zone-filter-select"),
        statusFilterBtn: document.getElementById("status-filter-btn"),
        statusFilterLabel: document.getElementById("status-filter-label"),
        statusFilterMenu: document.getElementById("status-filter-menu"),
        deviceSearchInput: document.getElementById("device-search-input"),
        deviceSearchClearBtn: document.getElementById("device-search-clear-btn"),
        resetFilterBtn: document.getElementById("reset-filter-btn"),

        // Modal
        modalEl: document.getElementById("manualControlModal"),
        modalTitle: document.getElementById("manualControlModalLabel"),
        modalSubtitle: document.getElementById("modal-device-subtitle"),
        modalSafetyAlert: document.getElementById("modal-safety-alert"),
        tabIrrigation: document.getElementById("tab-irrigation"),
        tabLight: document.getElementById("tab-light"),
        modalRefLight: document.getElementById("modal-ref-light"),
        modalRefLightBadge: document.getElementById("modal-ref-light-badge"),
        modalIrrigationStatusBadge: document.getElementById("modal-irrigation-status-badge"),
        modalLightCard: document.getElementById("modal-light-card"),
        modalLightStatusText: document.getElementById("modal-light-status-text"),
        modalLightStatusBadge: document.getElementById("modal-light-status-badge"),
        modalLightActiveAlert: document.getElementById("modal-light-active-alert"),
        modalLightActiveAlertText: document.getElementById("modal-light-active-alert-text"),
        modalLightBulbIcon: document.getElementById("modal-light-bulb-icon"),
        modalLightLuxReading: document.getElementById("modal-light-lux-reading"),
        btnQuickLightOn: document.getElementById("btn-quick-light-on"),
        labelQuickLightOn: document.getElementById("label-quick-light-on"),
        btnQuickLightOff: document.getElementById("btn-quick-light-off"),
        inputLuxLow: document.getElementById("input-cfg-lux-low"),
        inputLuxHigh: document.getElementById("input-cfg-lux-high"),
        modalLightRuleNote: document.getElementById("modal-light-rule-note"),
        btnSaveLightThreshold: document.getElementById("btn-save-light-threshold"),
        modalLightDurationControls: document.getElementById("modal-light-duration-controls"),
        modalLightDurationSelect: document.getElementById("modal-light-duration-select"),
        modalLightCustomGroup: document.getElementById("modal-light-custom-group"),
        modalCustomLightInput: document.getElementById("modal-custom-light-input"),
        modalLightUnitSelect: document.getElementById("modal-custom-light-unit"),
        modalRefTime: document.getElementById("modal-ref-time"),
        modalRefSoil: document.getElementById("modal-ref-soil"),
        modalRefSoilBadge: document.getElementById("modal-ref-soil-badge"),
        modalRefTemp: document.getElementById("modal-ref-temp"),
        modalRefTempBadge: document.getElementById("modal-ref-temp-badge"),
        modalDurationLabel: document.getElementById("modal-duration-label"),
        modalDurationControls: document.getElementById("modal-irrigation-duration-controls"),
        modalDurationSelect: document.getElementById("modal-irrigation-duration-select"),
        modalCustomGroup: document.getElementById("modal-irrigation-custom-group"),
        modalCustomInput: document.getElementById("modal-custom-duration-input"),
        modalUnitSelect: document.getElementById("modal-custom-duration-unit"),
        modalSwitchBadge: document.getElementById("modal-switch-mode-badge"),
        switchCardManual: document.getElementById("switch-mode-manual-card"),
        switchCardOff: document.getElementById("switch-mode-off-card"),
        switchCardAuto: document.getElementById("switch-mode-auto-card"),
        modalIrrigatingProgress: document.getElementById("modal-irrigating-progress"),
        modalCountdownVal: document.getElementById("modal-countdown-val"),
        modalProgressBar: document.getElementById("modal-progress-bar"),
        modalBtnStart: document.getElementById("modal-btn-start-irrigation"),
        modalBtnStop: document.getElementById("modal-btn-stop-irrigation")
    };

    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;

    // Helper: Remaining countdown in seconds
    function remaining(code) {
        const deadline = state.deadlines[code];
        if (!deadline) return 0;
        return Math.max(0, Math.ceil((deadline - Date.now()) / 1000));
    }

    // Helper: Parse Date guaranteeing UTC interpretation if string lacks timezone
    function parseUtcDate(dateStr) {
        if (!dateStr) return null;
        if (dateStr instanceof Date) return isNaN(dateStr.getTime()) ? null : dateStr;
        let s = String(dateStr).trim();
        if (!s) return null;
        if (/^\d+$/.test(s)) {
            const msDate = new Date(Number(s));
            return isNaN(msDate.getTime()) ? null : msDate;
        }
        if (s.includes('T') && !s.endsWith('Z') && !/[+-]\d{2}:?\d{2}$/.test(s)) {
            s += 'Z';
        }
        const d = new Date(s);
        return isNaN(d.getTime()) ? null : d;
    }

    function getDeviceLastSeenIso(device) {
        if (!device) return "";
        const raw = device.lastTelemetryUtc || device.lastReadingAt;
        const parsed = parseUtcDate(raw);
        return parsed ? parsed.toISOString() : "";
    }

    function isTimestampWithinOnlineWindow(isoOrMs, nowMs = Date.now()) {
        const d = parseUtcDate(isoOrMs);
        if (!d) return false;
        const elapsed = nowMs - d.getTime();
        return elapsed <= ONLINE_WINDOW_MS;
    }

    function computeDeviceOnline(device, nowMs = Date.now(), domLastSeenUtc = null) {
        if (!device || String(device.status || "").toLowerCase() === "disabled") return false;
        const candidate = domLastSeenUtc || getDeviceLastSeenIso(device);
        if (!candidate) return false;
        // Prefer live SignalR / client window check; if server flagged offline on initial load, stay offline until fresher telemetry arrives.
        const withinWindow = isTimestampWithinOnlineWindow(candidate, nowMs);
        if (!withinWindow) return false;
        if (typeof device.isOnline === "boolean") return device.isOnline;
        return true;
    }

    // Helper: Format Time (same calendar day -> HH:mm:ss; older days -> HH:mm · dd/MM (X ngày trước))
    function formatTime(iso, nowMs = Date.now()) {
        if (!iso) return "Chưa có số đo";
        try {
            const d = parseUtcDate(iso);
            if (!d) return "Chưa có số đo";

            const now = new Date(nowMs);
            const pad2 = n => String(n).padStart(2, "0");
            const isSameDay = d.getFullYear() === now.getFullYear()
                && d.getMonth() === now.getMonth()
                && d.getDate() === now.getDate();

            if (isSameDay) {
                return `${pad2(d.getHours())}:${pad2(d.getMinutes())}:${pad2(d.getSeconds())}`;
            }

            const todayStart = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
            const readingDayStart = new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
            const diffDays = Math.max(1, Math.round((todayStart - readingDayStart) / 86400000));
            return `${pad2(d.getHours())}:${pad2(d.getMinutes())} · ${pad2(d.getDate())}/${pad2(d.getMonth() + 1)} (${diffDays} ngày trước)`;
        } catch {
            return "Chưa có số đo";
        }
    }

    // Helper: Format Duration Labels
    function formatDurationLabel(seconds) {
        if (!seconds || seconds <= 0) return "10 phút (600s)";
        if (seconds < 60) return `${seconds} giây`;
        const min = Math.floor(seconds / 60);
        const sec = seconds % 60;
        if (sec === 0) return `${min} phút (${seconds}s)`;
        return `${min}p ${sec}s (${seconds}s)`;
    }

    function formatShortDuration(seconds) {
        if (!seconds || seconds <= 0) return "10p";
        if (seconds < 60) return `${seconds}s`;
        const min = Math.floor(seconds / 60);
        const sec = seconds % 60;
        if (sec === 0) return `${min}p`;
        return `${min}p${sec}s`;
    }

    // Agronomic assessment helpers
    function getDeviceSoilThresholds(dev) {
        const rawDry = Number(dev?.soilDryThreshold);
        const rawWet = Number(dev?.soilWetThreshold);
        const dry = Number.isFinite(rawDry) && rawDry >= 0 && rawDry <= 100 ? rawDry : 65;
        const wet = Number.isFinite(rawWet) && rawWet > dry && rawWet <= 100 ? rawWet : Math.max(85, Math.min(100, dry + 10));
        return {
            dry,
            wet,
            criticalLow: Math.max(0, dry - 10),
            criticalHigh: Math.min(100, wet + 10)
        };
    }

    function getSoilAssessment(val, dev) {
        if (val == null) return { text: "Chưa có dữ liệu", cls: "bg-secondary-subtle text-secondary" };
        const { dry, wet, criticalLow, criticalHigh } = getDeviceSoilThresholds(dev);
        const fmt = n => Number.isInteger(n) ? String(n) : n.toFixed(1);
        if (val < criticalLow) return { text: `Cực thấp (< ${fmt(criticalLow)}%)`, cls: "bg-danger-subtle text-danger" };
        if (val < dry) return { text: `Hơi khô (${fmt(criticalLow)}-${fmt(dry)}%)`, cls: "bg-warning-subtle text-warning-emphasis" };
        if (val <= wet) return { text: `Lý tưởng (${fmt(dry)}-${fmt(wet)}%)`, cls: "bg-success-subtle text-success" };
        if (val <= criticalHigh) return { text: `Hơi ẩm (${fmt(wet)}-${fmt(criticalHigh)}%)`, cls: "bg-warning-subtle text-warning-emphasis" };
        return { text: `Quá ẩm (> ${fmt(criticalHigh)}%)`, cls: "bg-info-subtle text-info-emphasis" };
    }

    function getDeviceLightThresholds(dev) {
        const rawLow = Number(dev?.lightThresholdLow);
        const rawHigh = Number(dev?.lightThresholdHigh);
        const low = Number.isFinite(rawLow) && rawLow >= 10 && rawLow <= 100000 ? rawLow : 200;
        const high = Number.isFinite(rawHigh) && rawHigh > low && rawHigh <= 100000 ? rawHigh : Math.max(500, low + 100);
        return { low, high };
    }

    function isDeviceLedOn(dev) {
        if (!dev) return false;
        return dev.lightStatus === "ON" || state.ledStates[dev.deviceCode] === true;
    }

    function getLightAssessment(val, low = 200, high = 500) {
        if (val == null) return { text: "Chưa có dữ liệu", cls: "bg-secondary-subtle text-secondary" };
        const hot = Math.max(4000, high);
        if (val < low) return { text: `Thiếu sáng (< ${low} lx)`, cls: "bg-warning-subtle text-warning-emphasis" };
        if (val < high) return { text: `Ánh sáng dịu (${low}-${high} lx)`, cls: "bg-info-subtle text-info-emphasis" };
        if (val <= hot) return { text: `Quang hợp tốt (> ${high} lx)`, cls: "bg-success-subtle text-success" };
        return { text: `Nắng gắt (> ${hot} lx)`, cls: "bg-danger-subtle text-danger" };
    }

    function updateCardLedBadge(code, isLedOn) {
        const badgeLed = document.getElementById(`badge-led-${code}`);
        if (!badgeLed) return;
        if (isLedOn) {
            badgeLed.className = "badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1";
            badgeLed.innerHTML = `<i class="bi bi-lightbulb-fill text-warning me-0.5"></i>Đèn: BẬT`;
        } else {
            badgeLed.className = "badge bg-light text-secondary border rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1";
            badgeLed.innerHTML = `<i class="bi bi-lightbulb me-0.5 text-muted"></i>Đèn: Tắt`;
        }
    }

    function syncModalLightThresholdFields(dev, overwriteInputs = false) {
        const { low, high } = getDeviceLightThresholds(dev);
        if (overwriteInputs) {
            if (DOM.inputLuxLow) DOM.inputLuxLow.value = String(low);
            if (DOM.inputLuxHigh) DOM.inputLuxHigh.value = String(high);
        }
        if (DOM.modalLightRuleNote) {
            DOM.modalLightRuleNote.innerHTML = `<i class="bi bi-magic text-success" aria-hidden="true"></i><span>Tự động: Bật khi &lt; ${low} lx, Tắt khi &ge; ${high} lx</span>`;
        }
        if (DOM.modalRefLightBadge && dev) {
            const lightAssessment = getLightAssessment(dev.lightLux, low, high);
            DOM.modalRefLightBadge.className = `badge rounded-pill small px-2 py-0.5 text-truncate d-block ${lightAssessment.cls}`;
            DOM.modalRefLightBadge.textContent = lightAssessment.text;
        }
    }

    function getTempAssessment(val) {
        if (val == null) return { text: "Chưa có dữ liệu", cls: "bg-secondary-subtle text-secondary" };
        if (val < 15) return { text: "Lạnh (< 15°C)", cls: "bg-info-subtle text-info-emphasis" };
        if (val <= 28) return { text: "Lý tưởng (15-28°C)", cls: "bg-success-subtle text-success" };
        if (val <= 32) return { text: "Hơi cao (28-32°C)", cls: "bg-warning-subtle text-warning-emphasis" };
        return { text: "Cực nóng (> 32°C)", cls: "bg-danger-subtle text-danger" };
    }

    /**
     * Send Irrigation Command via AJAX
     */
    async function sendCommand(deviceCode, action, durationSec, relayId = 1) {
        const headers = { "Content-Type": "application/json" };
        if (token) headers["RequestVerificationToken"] = token;
        if (globalThis.crypto?.randomUUID) headers["Idempotency-Key"] = crypto.randomUUID();

        const response = await fetch(root.dataset.commandUrl, {
            method: "POST",
            headers,
            body: JSON.stringify({
                deviceId: deviceCode,
                relayId: relayId || 1,
                action,
                durationSec: action === "ON" ? (durationSec || 600) : 1
            })
        });

        if (response.redirected || !response.ok) {
            let msg = "Không thể gửi lệnh điều khiển.";
            let serverMsg = "";
            try {
                const errData = await response.json();
                if (errData?.message) serverMsg = errData.message;
            } catch { }
            if (serverMsg) {
                msg = serverMsg;
            } else if (response.status === 409) {
                msg = "Thiết bị đang có lệnh chờ xử lý hoặc chu kỳ tưới trước chưa kết thúc.";
            }
            throw new Error(msg);
        }
    }

    /**
     * Render Skeleton Loading Cards
     */
    function renderSkeleton() {
        if (!DOM.grid) return;
        DOM.grid.innerHTML = `
            <div class="col-12 col-md-6 col-xl-4">
                <div class="card farmer-device-bento-card p-3.5 h-100 shadow-sm">
                    <div class="d-flex justify-content-between mb-3">
                        <div class="skeleton" style="width: 50%; height: 1.5rem; border-radius: 0.5rem;"></div>
                        <div class="skeleton" style="width: 25%; height: 1.5rem; border-radius: 1rem;"></div>
                    </div>
                    <div class="row g-2 mb-3">
                        <div class="col-6"><div class="skeleton" style="height: 5rem; border-radius: 0.85rem;"></div></div>
                        <div class="col-6"><div class="skeleton" style="height: 5rem; border-radius: 0.85rem;"></div></div>
                    </div>
                    <div class="row g-2 mb-3">
                        <div class="col-4"><div class="skeleton" style="height: 3rem; border-radius: 0.5rem;"></div></div>
                        <div class="col-4"><div class="skeleton" style="height: 3rem; border-radius: 0.5rem;"></div></div>
                        <div class="col-4"><div class="skeleton" style="height: 3rem; border-radius: 0.5rem;"></div></div>
                    </div>
                    <div class="d-flex justify-content-between pt-2 border-top">
                        <div class="skeleton" style="width: 40%; height: 1.8rem; border-radius: 1rem;"></div>
                        <div class="skeleton" style="width: 35%; height: 1.8rem; border-radius: 1rem;"></div>
                    </div>
                </div>
            </div>
        `;
    }

    function syncCardOnlineUI(deviceCode, nowMs = Date.now()) {
        const dev = state.devices.find(d => d.deviceCode === deviceCode);
        const card = document.getElementById(`card-device-${deviceCode}`);
        if (!dev || !card) return false;

        const lastSeenIso = card.getAttribute("data-last-seen-utc") || getDeviceLastSeenIso(dev);
        const isOnline = computeDeviceOnline(dev, nowMs, lastSeenIso);
        dev.isOnline = isOnline;

        const isIrrigating = remaining(deviceCode) > 0;
        card.setAttribute("data-status", isIrrigating ? "irrigating" : (isOnline ? "online" : "offline"));

        const badgeOnline = document.getElementById(`badge-online-${deviceCode}`);
        if (badgeOnline) {
            badgeOnline.className = `badge ${isOnline ? "bg-success-subtle text-success border border-success-subtle" : "bg-danger-subtle text-danger border border-danger-subtle"} rounded-pill px-2.5 py-1 small fw-semibold`;
            badgeOnline.innerHTML = isOnline
                ? '<span class="pulse-badge-dot bg-success me-1"></span>Trực tuyến'
                : '<span aria-hidden="true" class="me-1">●</span>Mất kết nối';
        }

        const formattedTime = formatTime(lastSeenIso, nowMs);
        const timeEl = document.getElementById(`time-${deviceCode}`);
        if (timeEl) {
            timeEl.innerHTML = `<i class="bi bi-clock me-0.5"></i>${formattedTime}`;
        }

        const staleLabel = document.getElementById(`stale-label-${deviceCode}`);
        const staleTimeEl = document.getElementById(`stale-time-${deviceCode}`);
        if (staleLabel) {
            staleLabel.classList.toggle("d-none", isOnline);
        }
        if (staleTimeEl) {
            staleTimeEl.textContent = lastSeenIso ? formattedTime : "Chưa có dữ liệu";
        }

        const metricsBody = document.getElementById(`metrics-body-${deviceCode}`);
        if (metricsBody) {
            metricsBody.classList.toggle("opacity-75", !isOnline);
        }

        const controlBtn = card.querySelector(".btn-open-modal");
        if (controlBtn) {
            controlBtn.disabled = !isOnline;
            if (isOnline) {
                controlBtn.className = "btn btn-sm btn-primary-igms rounded-pill px-3 py-1 fw-semibold btn-open-modal";
                controlBtn.setAttribute("title", "Mở bảng điều khiển thiết bị");
            } else {
                controlBtn.className = "btn btn-sm btn-light border text-body-tertiary rounded-pill px-3 py-1 fw-semibold btn-open-modal";
                controlBtn.setAttribute("title", OFFLINE_CONTROL_TITLE);
            }
        }

        return isOnline;
    }

    function updateHeaderDeviceSummary(nowMs = Date.now()) {
        if (!DOM.countText) return;
        const total = state.devices.length;
        if (total === 0) {
            if (DOM.onlineBadge) {
                DOM.onlineBadge.className = "devices-status-pill is-empty badge rounded-pill small d-inline-flex align-items-center";
            }
            DOM.countText.textContent = "0 thiết bị";
            return;
        }

        const onlineCount = state.devices.filter(d => {
            const card = document.getElementById(`card-device-${d.deviceCode}`);
            const rawSeen = card?.getAttribute("data-last-seen-utc") || getDeviceLastSeenIso(d);
            return computeDeviceOnline(d, nowMs, rawSeen);
        }).length;
        const offlineCount = total - onlineCount;

        if (onlineCount === 0) {
            if (DOM.onlineBadge) {
                DOM.onlineBadge.className = "devices-status-pill is-offline badge rounded-pill small d-inline-flex align-items-center";
            }
            DOM.countText.textContent = `0 thiết bị trực tuyến · ${offlineCount} mất kết nối`;
        } else {
            if (DOM.onlineBadge) {
                DOM.onlineBadge.className = "devices-status-pill badge rounded-pill small d-inline-flex align-items-center";
            }
            DOM.countText.textContent = `${onlineCount} thiết bị trực tuyến`;
        }
    }

    /**
     * Render a Single Bento Device Card
     */
    function createDeviceCard(device) {
        const nowMs = Date.now();
        const lastSeenUtcIso = getDeviceLastSeenIso(device);
        const isOnline = computeDeviceOnline(device, nowMs, lastSeenUtcIso);
        device.isOnline = isOnline;
        const remSec = remaining(device.deviceCode);
        const isCurrentlyIrrigating = remSec > 0;
        const formattedTime = formatTime(lastSeenUtcIso, nowMs);

        const soilFormatted = device.soilMoisture == null ? "—" : Number(device.soilMoisture).toFixed(1);
        const tempFormatted = device.airTemperature == null ? "—" : Number(device.airTemperature).toFixed(1);
        const humFormatted = device.airHumidity == null ? "—" : `${Math.round(Number(device.airHumidity))}%`;
        const luxFormatted = device.lightLux == null ? "—" : `${Math.round(Number(device.lightLux)).toLocaleString("vi-VN")} lx`;
        const batteryFormatted = device.batteryPct == null ? "—" : `${device.batteryPct}%`;

        const soilAssessment = getSoilAssessment(device.soilMoisture, device);
        const tempAssessment = getTempAssessment(device.airTemperature);

        const parcelName = device.parcelName || (device.parcelId ? `Lô ${device.parcelId}` : "Chưa gán lô");
        const statusAttr = isCurrentlyIrrigating ? "irrigating" : (isOnline ? "online" : "offline");

        const col = document.createElement("div");
        col.className = "col";

        col.innerHTML = `
            <div class="card farmer-device-bento-card p-3 p-md-3.5 h-100 shadow-sm"
                 id="card-device-${device.deviceCode}"
                 data-device-code="${device.deviceCode}"
                 data-zone="${device.parcelId || ""}"
                 data-zone-name="${parcelName}"
                 data-status="${statusAttr}"
                 data-irrigating="${isCurrentlyIrrigating}"
                 data-last-seen-utc="${lastSeenUtcIso}">

                <!-- 1. Card Header -->
                <div class="d-flex align-items-center justify-content-between mb-3 pb-2 border-bottom">
                    <div class="d-flex align-items-center gap-2.5 text-truncate pe-2">
                        <div class="rounded-3 d-flex align-items-center justify-content-center bg-success-subtle text-success flex-shrink-0" style="width: 40px; height: 40px;">
                            <i class="bi bi-cpu-fill fs-5"></i>
                        </div>
                        <div class="text-truncate">
                            <h6 class="mb-0 fw-bold text-dark font-monospace text-truncate">${device.deviceCode}</h6>
                            <span class="badge bg-light text-secondary border rounded-pill px-2 py-0.5 small" style="font-size: 0.72rem;">
                                <i class="bi bi-geo-alt me-0.5 text-success"></i>${parcelName}
                            </span>
                        </div>
                    </div>
                    <div class="text-end flex-shrink-0">
                        <span class="badge ${isOnline ? "bg-success-subtle text-success border border-success-subtle" : "bg-danger-subtle text-danger border border-danger-subtle"} rounded-pill px-2.5 py-1 small fw-semibold" id="badge-online-${device.deviceCode}">
                            ${isOnline ? '<span class="pulse-badge-dot bg-success me-1"></span>Trực tuyến' : '<span aria-hidden="true" class="me-1">●</span>Mất kết nối'}
                        </span>
                        <div class="text-muted small mt-0.5" style="font-size: 0.72rem;" id="time-${device.deviceCode}">
                            <i class="bi bi-clock me-0.5"></i>${formattedTime}
                        </div>
                    </div>
                </div>

                <!-- 2. Card Body: Dữ liệu vi khí hậu thực địa -->
                <div class="card-body p-0 mb-3">
                    ${(() => {
                        const parcelInfo = state.parcels.find(p => String(p.id) === String(device.parcelId));
                        const activeDiseases = Array.isArray(parcelInfo?.activeDiseases) ? parcelInfo.activeDiseases : [];
                        const hasLock = Boolean(parcelInfo?.hasDiseaseLock);
                        if (!parcelInfo || (activeDiseases.length === 0 && !hasLock)) return "";
                        const escText = v => String(v ?? "").replace(/[&<>"']/g, ch => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;" }[ch]));
                        const label = activeDiseases.length > 0
                            ? `Bệnh đang điều trị: ${escText(activeDiseases.join(", "))}${hasLock ? " · Khóa tưới tự động" : ""}`
                            : "Tưới tự động đang tạm khóa do bệnh hại";
                        return `<a href="/Farmer/Diseases?parcelId=${parcelInfo.id}" class="d-flex align-items-center justify-content-between text-danger bg-danger-subtle border border-danger-subtle rounded-2 px-2.5 py-1 mb-2 small text-decoration-none" style="font-size: 0.72rem;" title="Mở sổ bệnh hại của lô">
                            <span class="fw-semibold text-truncate pe-2"><i class="bi bi-bug-fill me-1"></i>${label}</span>
                            <span class="fw-semibold text-nowrap">Sổ bệnh &rarr;</span>
                        </a>`;
                    })()}
                    <div class="d-flex align-items-center justify-content-between text-warning-emphasis bg-warning-subtle border border-warning-subtle rounded-2 px-2.5 py-1 mb-2 small ${isOnline ? "d-none" : ""}" id="stale-label-${device.deviceCode}" style="font-size: 0.72rem;">
                        <span class="fw-medium"><i class="bi bi-clock-history me-1"></i>Dữ liệu đo lần cuối</span>
                        <span class="fw-semibold" id="stale-time-${device.deviceCode}">${lastSeenUtcIso ? formattedTime : "Chưa có dữ liệu"}</span>
                    </div>
                    <div id="metrics-body-${device.deviceCode}" class="${!isOnline ? "opacity-75" : ""}">
                    <!-- 2 Ô lớn phía trên: Độ ẩm đất & Nhiệt độ -->
                    <div class="row g-2 mb-2">
                        <div class="col-6">
                            <div class="metric-primary-box h-100">
                                <span class="small text-muted d-block" style="font-size: 0.74rem;">
                                    <i class="bi bi-moisture text-primary me-1"></i>Độ ẩm đất
                                </span>
                                <div class="d-flex align-items-baseline gap-1 my-1">
                                    <h4 class="mb-0 fw-bold text-dark tabular-nums" id="soil-${device.deviceCode}">${soilFormatted}</h4>
                                    <span class="text-muted fw-semibold small">%</span>
                                </div>
                                <span class="badge ${soilAssessment.cls} rounded-pill px-2 py-0.5" style="font-size: 0.7rem;" id="soil-assessment-${device.deviceCode}">
                                    ${soilAssessment.text}
                                </span>
                            </div>
                        </div>
                        <div class="col-6">
                            <div class="metric-primary-box h-100">
                                <span class="small text-muted d-block" style="font-size: 0.74rem;">
                                    <i class="bi bi-thermometer-half text-warning me-1"></i>Nhiệt độ
                                </span>
                                <div class="d-flex align-items-baseline gap-1 my-1">
                                    <h4 class="mb-0 fw-bold text-dark tabular-nums" id="temp-${device.deviceCode}">${tempFormatted}</h4>
                                    <span class="text-muted fw-semibold small">°C</span>
                                </div>
                                <span class="badge ${tempAssessment.cls} rounded-pill px-2 py-0.5" style="font-size: 0.7rem;" id="temp-assessment-${device.deviceCode}">
                                    ${tempAssessment.text}
                                </span>
                            </div>
                        </div>
                    </div>

                    <!-- 3 Ô nhỏ phía dưới: Độ ẩm khí, Ánh sáng, Pin -->
                    <div class="row g-2">
                        <div class="col-4">
                            <div class="metric-sub-box">
                                <span class="small text-muted d-block" style="font-size: 0.7rem;">
                                    <i class="bi bi-droplet-half text-info me-1"></i>Ẩm khí
                                </span>
                                <strong class="text-dark d-block mt-0.5 font-monospace" style="font-size: 0.88rem;" id="hum-${device.deviceCode}">
                                    ${humFormatted}
                                </strong>
                            </div>
                        </div>
                        <div class="col-4">
                            <div class="metric-sub-box">
                                <span class="small text-muted d-block" style="font-size: 0.7rem;">
                                    <i class="bi bi-brightness-high text-warning me-1"></i>Ánh sáng
                                </span>
                                <strong class="text-dark d-block mt-0.5 font-monospace text-truncate" style="font-size: 0.88rem;" id="light-${device.deviceCode}">
                                    ${luxFormatted}
                                </strong>
                            </div>
                        </div>
                        <div class="col-4">
                            <div class="metric-sub-box">
                                <span class="small text-muted d-block" style="font-size: 0.7rem;">
                                    <i class="bi bi-battery-half text-success me-1"></i>Pin trạm
                                </span>
                                <strong class="text-dark d-block mt-0.5 font-monospace" style="font-size: 0.88rem;" id="bat-${device.deviceCode}">
                                    ${batteryFormatted}
                                </strong>
                            </div>
                        </div>
                    </div>
                    </div>
                </div>

                <!-- 3. Card Footer: Trạng thái Van & Đèn LED + Nút Điều khiển -->
                <div class="mt-auto pt-2.5 border-top d-flex flex-column flex-sm-row align-items-stretch align-items-sm-center justify-content-between gap-2">
                    <div class="d-flex flex-wrap align-items-center gap-1.5" id="actuators-status-${device.deviceCode}">
                        <!-- Van Tưới -->
                        <span class="badge ${isCurrentlyIrrigating ? "bg-success-subtle text-success border border-success-subtle" : "bg-light text-secondary border"} rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1" id="badge-valve-${device.deviceCode}">
                            ${isCurrentlyIrrigating ? `<span class="pulse-badge-dot bg-success me-1"></span>Tưới: BẬT (${Math.floor(remSec / 60)}:${String(remSec % 60).padStart(2, "0")})` : `<i class="bi bi-droplet me-0.5 text-muted"></i>Tưới: Tắt`}
                        </span>
                        <!-- Đèn LED -->
                        <span class="badge ${device.lightStatus === "ON" ? "bg-warning-subtle text-warning-emphasis border border-warning-subtle" : "bg-light text-secondary border"} rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1" id="badge-led-${device.deviceCode}">
                            ${device.lightStatus === "ON" ? `<i class="bi bi-lightbulb-fill text-warning me-0.5"></i>Đèn: BẬT` : `<i class="bi bi-lightbulb me-0.5 text-muted"></i>Đèn: Tắt`}
                        </span>
                    </div>
                    <div class="d-flex align-items-center gap-1.5 justify-content-end">
                        <button type="button" class="btn btn-sm btn-outline-danger rounded-pill px-2.5 py-1 fw-semibold btn-stop-inline"
                                data-device-code="${device.deviceCode}"
                                style="${isCurrentlyIrrigating ? "" : "display: none;"}">
                            <i class="bi bi-x-octagon me-0.5"></i>Tắt tưới
                        </button>
                        <button type="button" class="btn btn-sm ${isOnline ? "btn-primary-igms" : "btn-light border text-body-tertiary"} rounded-pill px-3 py-1 fw-semibold btn-open-modal"
                                data-device-code="${device.deviceCode}"
                                ${isOnline ? 'title="Mở bảng điều khiển thiết bị"' : `disabled title="${OFFLINE_CONTROL_TITLE}"`}>
                            <i class="bi bi-sliders me-1"></i>Điều khiển
                        </button>
                    </div>
                </div>
            </div>
        `;

        return col;
    }

    /**
     * Render Device Grid
     */
    function renderDeviceGrid() {
        if (!DOM.grid) return;
        DOM.grid.innerHTML = "";

        if (state.devices.length === 0) {
            const hasNoParcels = state.parcels.length === 0;
            const title = hasNoParcels
                ? "Bạn chưa được phân công quản lý lô nào"
                : "Vườn này chưa có thiết bị IoT nào";
            const subtitle = hasNoParcels
                ? "Khi Quản lý vườn giao lô cho bạn, các thiết bị IoT thuộc lô đó sẽ tự động hiển thị tại đây."
                : "Các trạm đo ESP32 sau khi liên kết sẽ tự động xuất hiện tại đây.";
            DOM.grid.innerHTML = `
                <div class="col-12">
                    <div class="text-center py-5 bg-white rounded-4 border shadow-sm">
                        <i class="bi bi-cpu fs-1 d-block mb-2 text-secondary opacity-50"></i>
                        <h5 class="fw-bold text-dark mb-1">${title}</h5>
                        <p class="text-muted small mb-0">${subtitle}</p>
                    </div>
                </div>
            `;
            updateHeaderDeviceSummary();
            return;
        }

        const fragment = document.createDocumentFragment();
        state.devices.forEach(d => {
            fragment.appendChild(createDeviceCard(d));
        });
        DOM.grid.appendChild(fragment);

        updateHeaderDeviceSummary();
        applyFilters();
    }

    /**
     * Populate Professional Choices.js Searchable Dropdown for Parcels
     */
    function populateZoneDropdown() {
        const select = DOM.zoneFilterSelect;
        if (!select) return;

        // 1. Thu thập danh sách Lô duy nhất từ cả parcels và devices
        const uniqueZones = [];

        // Từ state.parcels (Lô A1 Thực Địa: 5, Lô B Thực Địa: 1002...)
        if (Array.isArray(state.parcels)) {
            state.parcels.forEach(p => {
                const pId = p.id ?? p.Id;
                const pName = p.name ?? p.Name;
                if (pName && !uniqueZones.some(z => String(z.id) === String(pId) || z.name.toLowerCase() === pName.toLowerCase())) {
                    uniqueZones.push({ id: String(pId), name: pName });
                }
            });
        }

        // Từ state.devices (đảm bảo không bỏ sót nếu thiết bị có gắn lô)
        if (Array.isArray(state.devices)) {
            state.devices.forEach(d => {
                const pId = d.parcelId ?? d.ParcelId;
                const pName = d.parcelName ?? d.ParcelName ?? (pId ? `Lô ${pId}` : null);
                if (pName && !uniqueZones.some(z => String(z.id) === String(pId) || z.name.toLowerCase() === pName.toLowerCase())) {
                    uniqueZones.push({ id: pId != null ? String(pId) : pName, name: pName });
                }
            });
        }

        // 2. Tạo danh sách options
        const totalDevs = state.devices ? state.devices.length : 0;
        const choicesList = [
            {
                value: "all",
                label: `Tất cả lô (${totalDevs} thiết bị)`,
                selected: state.selectedZone === "all"
            }
        ];

        uniqueZones.forEach(z => {
            const count = state.devices ? state.devices.filter(d => {
                const dPid = String(d.parcelId ?? d.ParcelId ?? "");
                const dPname = (d.parcelName ?? d.ParcelName ?? "").toLowerCase();
                return dPid === String(z.id) || dPname === z.name.toLowerCase();
            }).length : 0;

            choicesList.push({
                value: String(z.id),
                label: `${z.name} (${count} thiết bị)`,
                selected: String(state.selectedZone) === String(z.id)
            });
        });

        // 3. Khởi tạo hoặc cập nhật Choices.js instance
        if (state.zoneChoicesInstance) {
            try { state.zoneChoicesInstance.destroy(); } catch (e) {}
            state.zoneChoicesInstance = null;
        }
        if (select.choicesInstance || select._choices) {
            try { (select.choicesInstance || select._choices).destroy(); } catch (e) {}
            select.choicesInstance = null;
            select._choices = null;
        }
        select.classList.remove("choices-initialized");

        // Re-populate native select options
        select.innerHTML = "";
        choicesList.forEach(c => {
            const opt = document.createElement("option");
            opt.value = c.value;
            opt.textContent = c.label;
            if (c.selected) opt.selected = true;
            select.appendChild(opt);
        });

        // Initialize Choices.js
        if (typeof Choices !== "undefined") {
            state.zoneChoicesInstance = new Choices(select, {
                searchEnabled: true,
                searchPlaceholderValue: "Tìm nhanh tên lô...",
                noResultsText: "Không tìm thấy kết quả phù hợp",
                itemSelectText: "",
                shouldSort: false,
                allowHTML: false
            });
            select.choicesInstance = state.zoneChoicesInstance;
            select._choices = state.zoneChoicesInstance;
            select.classList.add("choices-initialized");
        }
    }

    /**
     * Apply Multi-condition Filter on DOM Cards (Zone + Status + Search Text)
     */
    function applyFilters() {
        if (!DOM.grid) return;
        const cards = DOM.grid.querySelectorAll(".farmer-device-bento-card");
        let visibleCount = 0;
        const query = (state.searchQuery || "").trim().toLowerCase();

        cards.forEach(card => {
            const cardZone = card.getAttribute("data-zone");
            const cardZoneName = (card.getAttribute("data-zone-name") || "").toLowerCase();
            const cardStatus = card.getAttribute("data-status");
            const cardCode = (card.getAttribute("data-device-code") || "").toLowerCase();

            const matchZone = state.selectedZone === "all" ||
                cardZone === String(state.selectedZone) ||
                cardZoneName === String(state.selectedZone).toLowerCase();
            const matchStatus = state.selectedStatus === "all" ||
                (state.selectedStatus === "online" && cardStatus === "online") ||
                (state.selectedStatus === "offline" && cardStatus === "offline") ||
                (state.selectedStatus === "irrigating" && (cardStatus === "irrigating" || card.getAttribute("data-irrigating") === "true"));
            const matchSearch = !query || cardCode.includes(query) || cardZoneName.includes(query);

            const colWrapper = card.closest(".col");
            if (colWrapper) {
                if (matchZone && matchStatus && matchSearch) {
                    colWrapper.style.display = "";
                    visibleCount++;
                } else {
                    colWrapper.style.display = "none";
                }
            }
        });

        // Handle empty filter state
        let emptyFilterMsg = DOM.grid.querySelector(".filter-empty-alert");
        if (visibleCount === 0 && cards.length > 0) {
            if (!emptyFilterMsg) {
                emptyFilterMsg = document.createElement("div");
                emptyFilterMsg.className = "col-12 filter-empty-alert text-center py-5 bg-white rounded-4 border shadow-sm";
                emptyFilterMsg.innerHTML = `
                    <i class="bi bi-funnel fs-1 text-muted opacity-50 d-block mb-2"></i>
                    <h6 class="fw-bold text-dark mb-1">Không tìm thấy thiết bị phù hợp</h6>
                    <p class="text-muted small mb-0">Thử thay đổi bộ lọc Lô, Trạng thái hoặc từ khóa tìm kiếm.</p>
                `;
                DOM.grid.appendChild(emptyFilterMsg);
            }
            emptyFilterMsg.style.display = "";
        } else if (emptyFilterMsg) {
            emptyFilterMsg.style.display = "none";
        }
    }

    /**
     * Open & Populate Manual Control Modal
     */
    function openManualControlModal(deviceCode) {
        const device = state.devices.find(d => d.deviceCode === deviceCode);
        if (!device || !DOM.modalEl) return;
        const card = document.getElementById(`card-device-${deviceCode}`);
        const rawLastSeen = card?.getAttribute("data-last-seen-utc") || getDeviceLastSeenIso(device);
        if (!computeDeviceOnline(device, Date.now(), rawLastSeen)) {
            if (window.igmsToast) window.igmsToast(OFFLINE_CONTROL_TITLE, "warning", 3500);
            return;
        }

        state.activeModalDeviceCode = deviceCode;
        state.modalSelectedRelay = 1; // Mặc định: Hệ thống tưới (Relay 1 & 2)
        state.modalSelectedDuration = 600;
        state.modalSelectedLightDuration = 30;
        state.modalSelectedUnit = "min";

        // Reset Tab về Tab 1: Hệ thống tưới
        if (DOM.tabIrrigation) {
            bootstrap.Tab.getOrCreateInstance(DOM.tabIrrigation).show();
        }

        // Always synchronize manualEnabled with switch status
        state.manualEnabled = DOM.manualSwitch ? DOM.manualSwitch.checked : true;

        const parcelName = device.parcelName || (device.parcelId ? `Lô ${device.parcelId}` : "Lô thực địa");

        // Set Headers
        if (DOM.modalSubtitle) {
            DOM.modalSubtitle.textContent = `Mã thiết bị: ${device.deviceCode} • ${parcelName}`;
        }

        // Set Context Box Readings (Độ ẩm đất, Nhiệt độ, Ánh sáng)
        const { low: lightLow, high: lightHigh } = getDeviceLightThresholds(device);
        const soilAssessment = getSoilAssessment(device.soilMoisture, device);
        const tempAssessment = getTempAssessment(device.airTemperature);
        const lightAssessment = getLightAssessment(device.lightLux, lightLow, lightHigh);

        if (DOM.modalRefTime) DOM.modalRefTime.textContent = `Đo lúc ${formatTime(device.lastReadingAt)}`;
        if (DOM.modalRefSoil) DOM.modalRefSoil.textContent = device.soilMoisture != null ? `${Number(device.soilMoisture).toFixed(1)}%` : "—%";
        if (DOM.modalRefSoilBadge) {
            DOM.modalRefSoilBadge.className = `badge rounded-pill small px-2 py-0.5 text-truncate d-block ${soilAssessment.cls}`;
            DOM.modalRefSoilBadge.textContent = soilAssessment.text;
        }

        if (DOM.modalRefTemp) DOM.modalRefTemp.textContent = device.airTemperature != null ? `${Number(device.airTemperature).toFixed(1)}°C` : "—°C";
        if (DOM.modalRefTempBadge) {
            DOM.modalRefTempBadge.className = `badge rounded-pill small px-2 py-0.5 text-truncate d-block ${tempAssessment.cls}`;
            DOM.modalRefTempBadge.textContent = tempAssessment.text;
        }

        if (DOM.modalRefLight) DOM.modalRefLight.textContent = device.lightLux != null ? `${Math.round(device.lightLux)} lx` : "— lx";
        if (DOM.modalRefLightBadge) {
            DOM.modalRefLightBadge.className = `badge rounded-pill small px-2 py-0.5 text-truncate d-block ${lightAssessment.cls}`;
            DOM.modalRefLightBadge.textContent = lightAssessment.text;
        }

        // Update Tab 1 Irrigation Status
        const remSec = remaining(deviceCode);
        const isPumpOn = remSec > 0 || device.pumpStatus === "ON";
        if (DOM.modalIrrigationStatusBadge) {
            if (isPumpOn) {
                const badgeClock = remSec > 0
                    ? ` · ${String(Math.floor(remSec / 60)).padStart(2, "0")}:${String(remSec % 60).padStart(2, "0")}`
                    : "";
                DOM.modalIrrigationStatusBadge.className = "badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1 small";
                DOM.modalIrrigationStatusBadge.innerHTML = `<span class="pulse-badge-dot bg-success me-1"></span>Đang tưới${badgeClock}`;
            } else {
                DOM.modalIrrigationStatusBadge.className = "badge bg-secondary-subtle text-secondary rounded-pill px-2.5 py-1 small";
                DOM.modalIrrigationStatusBadge.textContent = "Van: Tắt";
            }
        }

        // Load saved Light Thresholds & Update Tab 2 Light Status UI
        syncModalLightThresholdFields(device, true);
        const isLedOn = isDeviceLedOn(device);
        updateModalLightUi(isLedOn, device.lightLux, device);

        // Safety Switch Warning (d-none toggle)
        if (DOM.modalSafetyAlert) {
            DOM.modalSafetyAlert.classList.toggle("d-none", state.manualEnabled);
        }

        // Duration dropdowns & custom inline reset
        syncModalDuration(10, "min", { isCustom: false, normalizeInput: true });
        syncModalLightDuration(30, "sec", { isCustom: false, normalizeInput: true });

        // Update 3-Way Hardware Switch status in Modal (also enforces remote start lock)
        updateModalSwitchMode(device.switchMode || "AUTO");

        // Irrigating countdown check & Footer Stop Button
        if (DOM.modalBtnStop) {
            DOM.modalBtnStop.style.display = "";
            DOM.modalBtnStop.disabled = !isPumpOn;
            DOM.modalBtnStop.innerHTML = `<i class="bi bi-x-octagon-fill me-1"></i>Tắt Tưới`;
        }
        if (DOM.modalIrrigatingProgress) {
            DOM.modalIrrigatingProgress.style.display = remSec > 0 ? "" : "none";
        }

        const modalInstance = bootstrap.Modal.getOrCreateInstance(DOM.modalEl);
        modalInstance.show();
    }

    function updateModalLightUi(isLedOn, lux, devOverride = null) {
        if (DOM.modalLightStatusText) DOM.modalLightStatusText.textContent = isLedOn ? "Đèn LED: Đang Bật" : "Đèn LED: Đang Tắt";
        if (DOM.modalLightStatusBadge) {
            if (isLedOn) {
                DOM.modalLightStatusBadge.className = "badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2 py-0.5 small fw-bold d-block text-truncate";
                DOM.modalLightStatusBadge.innerHTML = `<i class="bi bi-lightbulb-fill text-warning me-1"></i>Đèn: ĐANG BẬT (D25)`;
            } else {
                DOM.modalLightStatusBadge.className = "badge bg-light text-secondary border rounded-pill px-2 py-0.5 small d-block text-truncate";
                DOM.modalLightStatusBadge.innerHTML = `<i class="bi bi-lightbulb text-muted me-1"></i>Đèn: TẮT (D25)`;
            }
        }
        if (DOM.modalLightBulbIcon) {
            DOM.modalLightBulbIcon.className = `bi bi-lightbulb-fill fs-4 ${isLedOn ? "text-warning" : "text-secondary"}`;
        }
        if (DOM.modalLightLuxReading) {
            DOM.modalLightLuxReading.textContent = lux != null ? Math.round(lux) : "--";
        }
        if (DOM.modalLightActiveAlert) {
            const dev = devOverride || state.devices.find(d => d.deviceCode === state.activeModalDeviceCode);
            const { low } = getDeviceLightThresholds(dev);
            const swMode = (dev?.switchMode || state.activeSwitchMode || "AUTO").toUpperCase();
            const isAutoBelowThreshold = dev?.isAutoLightEnabled !== false && swMode === "AUTO" && lux != null && Number(lux) < low;
            DOM.modalLightActiveAlert.classList.toggle("d-none", !isLedOn);
            if (isLedOn && DOM.modalLightActiveAlertText) {
                DOM.modalLightActiveAlertText.innerHTML = isAutoBelowThreshold
                    ? `<strong>Đèn LED đang BẬT tự động</strong> vì ánh sáng thực tế (${Math.round(Number(lux))} lx) đang dưới ngưỡng bật (&lt; ${low} lx). Không cần bật thủ công; hãy bấm <strong>Tắt Đèn</strong> nếu muốn ngắt.`
                    : `<strong>Đèn LED đang BẬT</strong> (Chân D25) — không cần gửi lệnh bật lại, hãy bấm <strong>Tắt Đèn</strong> nếu muốn ngắt.`;
            }
        }
        // Update footer buttons state if currently on LED tab
        if (state.modalSelectedRelay === 3 && DOM.modalBtnStop) {
            DOM.modalBtnStop.style.display = "";
            DOM.modalBtnStop.disabled = !isLedOn;
            DOM.modalBtnStop.innerHTML = `<i class="bi bi-power me-1"></i>Tắt Đèn`;
        }
        syncModalStartButton();
    }

    function switchBlocksRemoteControl(mode = state.activeSwitchMode) {
        const normalized = (mode || "AUTO").toUpperCase();
        return normalized === "OFF" || normalized === "MANUAL";
    }

    function syncModalStartButton() {
        if (!DOM.modalBtnStart) return;
        const dev = state.devices.find(d => d.deviceCode === state.activeModalDeviceCode);
        const card = dev ? document.getElementById(`card-device-${dev.deviceCode}`) : null;
        const lastSeen = card?.getAttribute("data-last-seen-utc") || getDeviceLastSeenIso(dev);
        const isOnline = dev ? computeDeviceOnline(dev, Date.now(), lastSeen) : false;
        const switchBlocked = switchBlocksRemoteControl();
        const ledBlocked = state.modalSelectedRelay === 3 && isDeviceLedOn(dev);
        const isDisabled = !state.manualEnabled || !isOnline || switchBlocked || state.isBusy || ledBlocked;

        let title = "";
        if (!isOnline) {
            title = OFFLINE_CONTROL_TITLE;
        } else if (switchBlocked) {
            const label = state.activeSwitchMode === "MANUAL" ? "THỦ CÔNG" : "TẮT";
            title = `Đang ở nấc ${label} — chuyển sang TỰ ĐỘNG để điều khiển từ xa.`;
        } else if (!state.manualEnabled) {
            title = "Hãy bật 'Cho phép bật tưới thủ công' ở thanh điều khiển tổng.";
        } else if (ledBlocked) {
            title = "Đèn LED hiện đang BẬT trên thiết bị, không thể bật thủ công thêm.";
        }

        if (typeof window.igmsSyncModalStartButton === "function") {
            window.igmsSyncModalStartButton(DOM.modalBtnStart, { disabled: isDisabled, title });
        } else {
            DOM.modalBtnStart.disabled = isDisabled;
        }
    }

    /**
     * Update 3-Way Rotary Hardware Switch Mode in Modal (LA38 Switch)
     */
    function updateModalSwitchMode(mode) {
        mode = (mode || "AUTO").toUpperCase();
        state.activeSwitchMode = mode;

        if (DOM.modalSwitchBadge) {
            if (mode === "MANUAL") {
                DOM.modalSwitchBadge.className = "badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2.5 py-1 small";
                DOM.modalSwitchBadge.innerHTML = `<i class="bi bi-hand-index-thumb me-1"></i>Nấc Thủ công (Tưới tại chỗ)`;
            } else if (mode === "OFF") {
                DOM.modalSwitchBadge.className = "badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill px-2.5 py-1 small";
                DOM.modalSwitchBadge.innerHTML = `<i class="bi bi-slash-circle-fill me-1"></i>Nấc Tắt (Khóa an toàn)`;
            } else {
                DOM.modalSwitchBadge.className = "badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1 small";
                DOM.modalSwitchBadge.innerHTML = `<i class="bi bi-broadcast me-1"></i>Nấc Tự động (Cho phép từ xa)`;
            }
        }

        window.igmsRenderModalSwitchMode?.(mode);
        syncModalStartButton();
    }

    function renderModalStartButtonLabel() {
        if (!DOM.modalBtnStart) return;
        const isLed = state.modalSelectedRelay === 3;
        const durSec = isLed
            ? (state.modalSelectedLightDuration || 30)
            : (state.modalSelectedDuration || 600);
        const shortDur = formatShortDuration(durSec);
        if (isLed) {
            DOM.modalBtnStart.innerHTML = `<i class="bi bi-lightbulb-fill me-1"></i>Bật Đèn LED (${shortDur})`;
        } else {
            DOM.modalBtnStart.innerHTML = `<i class="bi bi-droplet-fill me-1"></i>Bắt đầu tưới (${shortDur})`;
        }
    }

    const irrigationDurationCtrl = window.igmsCreateDurationController?.({
        controlsEl: DOM.modalDurationControls,
        selectEl: DOM.modalDurationSelect,
        customGroupEl: DOM.modalCustomGroup,
        inputEl: DOM.modalCustomInput,
        unitEl: DOM.modalUnitSelect,
        minMin: 1,
        maxMin: 45,
        minSec: 5,
        maxSec: 2700,
        defaultMin: 10,
        defaultSec: 30,
        defaultUnit: "min",
        onApply: (seconds, unit) => {
            state.modalSelectedUnit = unit;
            state.modalSelectedDuration = seconds;
            if (DOM.modalDurationLabel) {
                DOM.modalDurationLabel.textContent = formatDurationLabel(seconds);
            }
            renderModalStartButtonLabel();
        }
    });

    const lightDurationCtrl = window.igmsCreateDurationController?.({
        controlsEl: DOM.modalLightDurationControls,
        selectEl: DOM.modalLightDurationSelect,
        customGroupEl: DOM.modalLightCustomGroup,
        inputEl: DOM.modalCustomLightInput,
        unitEl: DOM.modalLightUnitSelect,
        minMin: 1,
        maxMin: 60,
        minSec: 1,
        maxSec: 3600,
        defaultMin: 15,
        defaultSec: 30,
        defaultUnit: "sec",
        onApply: (seconds, unit) => {
            state.modalSelectedLightUnit = unit;
            state.modalSelectedLightDuration = seconds;
            if (DOM.labelQuickLightOn) {
                DOM.labelQuickLightOn.textContent = `Bật Đèn LED (${formatShortDuration(seconds)})`;
            }
            renderModalStartButtonLabel();
        }
    });

    function syncModalDuration(numVal, unitVal, opts = {}) {
        irrigationDurationCtrl?.sync(numVal, unitVal, opts);
    }

    function syncModalLightDuration(numVal, unitVal, opts = {}) {
        lightDurationCtrl?.sync(numVal, unitVal, opts);
    }

    /**
     * Setup Event Listeners
     */
    function setupEvents() {
        // 1. Manual switch
        if (DOM.manualSwitch) {
            DOM.manualSwitch.addEventListener("change", function () {
                state.manualEnabled = this.checked;
                if (DOM.modalSafetyAlert) {
                    DOM.modalSafetyAlert.classList.toggle("d-none", state.manualEnabled);
                }
                syncModalStartButton();
            });
        }

        // 2. Zone Filter Select Change (Choices.js)
        if (DOM.zoneFilterSelect) {
            DOM.zoneFilterSelect.addEventListener("change", function () {
                state.selectedZone = this.value;
                applyFilters();
            });
        }

        // 3. Status filter dropdown menu click (Bootstrap Custom Dropdown)
        if (DOM.statusFilterMenu) {
            DOM.statusFilterMenu.addEventListener("click", function (e) {
                const btn = e.target.closest(".btn-status-item");
                if (!btn) return;
                const status = btn.dataset.status;
                state.selectedStatus = status;

                // Update active states and checkmarks
                DOM.statusFilterMenu.querySelectorAll(".btn-status-item").forEach(b => {
                    const isSel = b === btn;
                    b.classList.toggle("active", isSel);
                    const chk = b.querySelector(".status-check-icon");
                    if (chk) chk.classList.toggle("d-none", !isSel);
                });

                // Update dropdown button label (khoảng cách me-2 chuẩn UI)
                if (DOM.statusFilterLabel) {
                    let iconHtml = '<i class="bi bi-funnel text-success me-2"></i>';
                    if (status === "online") iconHtml = '<span class="pulse-badge-dot bg-success me-2"></span>';
                    else if (status === "irrigating") iconHtml = '<span class="pulse-badge-dot bg-info me-2"></span>';
                    else if (status === "offline") iconHtml = '<i class="bi bi-circle-fill text-muted me-2" style="font-size: 6px;"></i>';

                    const spanText = btn.querySelector("span") ? btn.querySelector("span").textContent.trim() : btn.textContent.trim();
                    DOM.statusFilterLabel.innerHTML = `${iconHtml} <span>${spanText}</span>`;
                }

                applyFilters();
            });
        }

        // 4. Device search input (Hỗ trợ tìm theo cả mã thiết bị & tên lô)
        if (DOM.deviceSearchInput) {
            DOM.deviceSearchInput.addEventListener("input", function () {
                state.searchQuery = this.value.trim().toLowerCase();
                if (DOM.deviceSearchClearBtn) {
                    DOM.deviceSearchClearBtn.classList.toggle("d-none", !state.searchQuery);
                }
                applyFilters();
            });
        }

        if (DOM.deviceSearchClearBtn) {
            DOM.deviceSearchClearBtn.addEventListener("click", function () {
                if (DOM.deviceSearchInput) {
                    DOM.deviceSearchInput.value = "";
                    state.searchQuery = "";
                    DOM.deviceSearchClearBtn.classList.add("d-none");
                    DOM.deviceSearchInput.focus();
                    applyFilters();
                }
            });
        }

        // 5. Nút Đặt lại toàn bộ bộ lọc (Reset Filter Button)
        if (DOM.resetFilterBtn) {
            DOM.resetFilterBtn.addEventListener("click", function () {
                state.selectedZone = "all";
                state.selectedStatus = "all";
                state.searchQuery = "";

                // Reset Search Input
                if (DOM.deviceSearchInput) {
                    DOM.deviceSearchInput.value = "";
                }
                if (DOM.deviceSearchClearBtn) {
                    DOM.deviceSearchClearBtn.classList.add("d-none");
                }

                // Reset Zone Choices.js Select
                if (state.zoneChoicesInstance && typeof state.zoneChoicesInstance.setChoiceByValue === "function") {
                    state.zoneChoicesInstance.setChoiceByValue("all");
                } else if (DOM.zoneFilterSelect) {
                    DOM.zoneFilterSelect.value = "all";
                }

                // Reset Status Dropdown UI
                if (DOM.statusFilterLabel) {
                    DOM.statusFilterLabel.innerHTML = `<i class="bi bi-funnel text-success me-2"></i><span>Tất cả trạng thái</span>`;
                }
                if (DOM.statusFilterMenu) {
                    DOM.statusFilterMenu.querySelectorAll(".btn-status-item").forEach(b => {
                        const isAll = b.dataset.status === "all";
                        b.classList.toggle("active", isAll);
                        const chk = b.querySelector(".status-check-icon");
                        if (chk) chk.classList.toggle("d-none", !isAll);
                    });
                }

                applyFilters();
            });
        }

        // 5. Open Modal buttons (Event Delegation on Grid)
        if (DOM.grid) {
            DOM.grid.addEventListener("click", async function (e) {
                const btnOpen = e.target.closest(".btn-open-modal");
                if (btnOpen) {
                    const code = btnOpen.dataset.deviceCode;
                    openManualControlModal(code);
                    return;
                }

                // Stop Inline button
                const btnStop = e.target.closest(".btn-stop-inline");
                if (btnStop) {
                    const code = btnStop.dataset.deviceCode;
                    btnStop.disabled = true;
                    btnStop.innerHTML = `<span class="spinner-border spinner-border-sm me-1"></span>Tắt...`;
                    try {
                        await sendCommand(code, "OFF", 1);
                        delete state.deadlines[code];
                        updateCardIrrigatingState(code, false);
                        if (window.igmsToast) window.igmsToast(`Đã gửi lệnh tắt tưới cho ${code}.`, "info", 3500);
                    } catch (err) {
                        if (window.igmsToast) window.igmsToast(err.message, "danger", 4000);
                        btnStop.disabled = false;
                        btnStop.innerHTML = `<i class="bi bi-x-octagon me-0.5"></i>Tắt ngay`;
                    }
                }
            });
        }

        // 6–8. Chuyển đổi Tab (Tưới Nước vs Đèn LED; sự kiện chọn thời lượng đã gắn bởi window.igmsCreateDurationController)
        if (DOM.tabIrrigation) {
            DOM.tabIrrigation.addEventListener("click", function () {
                state.modalSelectedRelay = 1;
                renderModalStartButtonLabel();
                const dev = state.devices.find(d => d.deviceCode === state.activeModalDeviceCode);
                const remSec = remaining(state.activeModalDeviceCode);
                const isPumpOn = remSec > 0 || dev?.pumpStatus === "ON";
                if (DOM.modalBtnStop) {
                    DOM.modalBtnStop.style.display = "";
                    DOM.modalBtnStop.disabled = !isPumpOn;
                    DOM.modalBtnStop.innerHTML = `<i class="bi bi-x-octagon-fill me-1"></i>Tắt Tưới`;
                }
                syncModalStartButton();
            });
        }

        if (DOM.tabLight) {
            DOM.tabLight.addEventListener("click", function () {
                state.modalSelectedRelay = 3;
                renderModalStartButtonLabel();
                const dev = state.devices.find(d => d.deviceCode === state.activeModalDeviceCode);
                const isLedOn = isDeviceLedOn(dev);
                updateModalLightUi(isLedOn, dev?.lightLux, dev);
            });
        }

        // 8d. Quick Light On / Off inside Tab 2
        if (DOM.btnQuickLightOn) {
            DOM.btnQuickLightOn.addEventListener("click", async function () {
                const code = state.activeModalDeviceCode;
                if (!code || state.isBusy) return;
                state.isBusy = true;
                DOM.btnQuickLightOn.disabled = true;
                const dur = state.modalSelectedLightDuration || 30;
                try {
                    await sendCommand(code, "ON", dur, 3);
                    const dev = state.devices.find(d => d.deviceCode === code);
                    if (dev) dev.lightStatus = "ON";
                    state.ledStates[code] = true;
                    updateModalLightUi(true, dev?.lightLux);

                    const badgeLed = document.getElementById(`badge-led-${code}`);
                    if (badgeLed) {
                        badgeLed.className = "badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1";
                        badgeLed.innerHTML = `<i class="bi bi-lightbulb-fill text-warning me-0.5"></i>Đèn: BẬT`;
                    }

                    if (window.igmsToast) window.igmsToast(`Đã bật đèn LED cho ${code} (${formatDurationLabel(dur)}).`, "success", 3500);
                } catch (err) {
                    if (window.igmsToast) window.igmsToast(err.message, "danger", 4000);
                } finally {
                    state.isBusy = false;
                    DOM.btnQuickLightOn.disabled = false;
                }
            });
        }

                // 8e. Save Light Threshold & Sync to ESP32 via MQTT
        if (DOM.btnSaveLightThreshold) {
            DOM.btnSaveLightThreshold.addEventListener("click", async function () {
                const code = state.activeModalDeviceCode;
                if (!code || state.isBusy) return;

                const low = parseFloat(DOM.inputLuxLow?.value);
                const high = parseFloat(DOM.inputLuxHigh?.value);

                if (!Number.isFinite(low) || !Number.isFinite(high) || low < 10 || high > 100000 || low >= high) {
                    if (window.igmsToast) window.igmsToast("Ngưỡng không hợp lệ (Ngưỡng bật phải nhỏ hơn ngưỡng tắt, từ 10 - 100.000 lx)!", "warning", 3500);
                    return;
                }

                state.isBusy = true;
                DOM.btnSaveLightThreshold.disabled = true;
                DOM.btnSaveLightThreshold.innerHTML = `<span class="spinner-border spinner-border-sm me-1"></span>Đang đồng bộ...`;

                try {
                    const headers = { "Content-Type": "application/json" };
                    if (token) headers["RequestVerificationToken"] = token;

                    const url = root.dataset.thresholdUrl || "/Farmer/UpdateLightThreshold";
                    const res = await fetch(url, {
                        method: "POST",
                        headers,
                        body: JSON.stringify({
                            deviceId: code,
                            lowThreshold: low,
                            highThreshold: high,
                            isAutoLightEnabled: true
                        })
                    });

                    let body = null;
                    try { body = await res.json(); } catch {}
                    if (!res.ok) {
                        throw new Error(body?.message || "Không thể đồng bộ cấu hình.");
                    }

                    const dev = state.devices.find(d => d.deviceCode === code);
                    if (dev) {
                        dev.lightThresholdLow = low;
                        dev.lightThresholdHigh = high;
                        dev.isAutoLightEnabled = true;
                        syncModalLightThresholdFields(dev, true);
                        updateModalLightUi(isDeviceLedOn(dev), dev.lightLux, dev);
                    } else if (DOM.modalLightRuleNote) {
                        DOM.modalLightRuleNote.innerHTML = `<i class="bi bi-magic text-success" aria-hidden="true"></i><span>Tự động: Bật khi &lt; ${low} lx, Tắt khi &ge; ${high} lx</span>`;
                    }

                    if (window.igmsToast) {
                        window.igmsToast(body?.message || `Đã lưu và đồng bộ ngưỡng ánh sáng (< ${low} lx, >= ${high} lx) xuống ESP32!`, "success", 4000);
                    }
                } catch (err) {
                    if (window.igmsToast) window.igmsToast(err.message, "danger", 4000);
                } finally {
                    state.isBusy = false;
                    DOM.btnSaveLightThreshold.disabled = false;
                    DOM.btnSaveLightThreshold.innerHTML = `<i class="bi bi-cloud-arrow-up-fill" aria-hidden="true"></i><span>Lưu &amp; Đồng bộ</span>`;
                }
            });
        }

        if (DOM.btnQuickLightOff) {
            DOM.btnQuickLightOff.addEventListener("click", async function () {
                const code = state.activeModalDeviceCode;
                if (!code || state.isBusy) return;
                state.isBusy = true;
                DOM.btnQuickLightOff.disabled = true;
                try {
                    await sendCommand(code, "OFF", 1, 3);
                    const dev = state.devices.find(d => d.deviceCode === code);
                    if (dev) dev.lightStatus = "OFF";
                    state.ledStates[code] = false;
                    updateModalLightUi(false, dev?.lightLux);

                    const badgeLed = document.getElementById(`badge-led-${code}`);
                    if (badgeLed) {
                        badgeLed.className = "badge bg-light text-secondary border rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1";
                        badgeLed.innerHTML = `<i class="bi bi-lightbulb me-0.5 text-muted"></i>Đèn: Tắt`;
                    }

                    if (window.igmsToast) window.igmsToast(`Đã tắt đèn LED cho ${code}.`, "info", 3500);
                } catch (err) {
                    if (window.igmsToast) window.igmsToast(err.message, "danger", 4000);
                } finally {
                    state.isBusy = false;
                    DOM.btnQuickLightOff.disabled = false;
                }
            });
        }

        // 9. Modal Start Irrigation/LED button
        if (DOM.modalBtnStart) {
            DOM.modalBtnStart.addEventListener("click", async function () {
                if (!state.manualEnabled || state.isBusy) return;
                if (switchBlocksRemoteControl()) {
                    const swLabel = state.activeSwitchMode === "MANUAL" ? "THỦ CÔNG" : "TẮT";
                    window.igmsToast?.(`Công tắc tủ điện đang ở nấc ${swLabel} — hãy chuyển sang TỰ ĐỘNG để điều khiển từ xa.`, "warning", 4500);
                    return;
                }
                const code = state.activeModalDeviceCode;
                if (!code) return;

                const dev = state.devices.find(d => d.deviceCode === code);
                const isLed = (state.modalSelectedRelay === 3);
                if (isLed && isDeviceLedOn(dev)) {
                    window.igmsToast?.("Đèn LED hiện đang BẬT trên thiết bị — không thể bật thủ công thêm.", "warning", 4500);
                    syncModalStartButton();
                    return;
                }

                state.isBusy = true;
                DOM.modalBtnStart.disabled = true;
                DOM.modalBtnStart.innerHTML = `<span class="spinner-border spinner-border-sm me-1"></span>Đang phát lệnh...`;

                const targetText = isLed ? "bật đèn LED" : "bật tưới";

                try {
                    const dur = isLed ? (state.modalSelectedLightDuration || 30) : (state.modalSelectedDuration || 600);
                    await sendCommand(code, "ON", dur, state.modalSelectedRelay);

                    if (isLed) {
                        if (dev) dev.lightStatus = "ON";
                        state.ledStates[code] = true;
                        updateCardLedBadge(code, true);
                        updateModalLightUi(true, dev?.lightLux, dev);
                    } else {
                        state.deadlines[code] = Date.now() + dur * 1000;
                        state.totalDurations[code] = dur;
                        updateCardIrrigatingState(code, true, dur);
                    }

                    if (window.igmsToast) {
                        window.igmsToast(`Đã gửi lệnh ${targetText} cho ${code} (${formatDurationLabel(dur)}).`, "success", 3500);
                    }

                    // Close Modal
                    const modalInstance = bootstrap.Modal.getInstance(DOM.modalEl);
                    if (modalInstance) modalInstance.hide();
                } catch (err) {
                    if (window.igmsToast) window.igmsToast(err.message, "danger", 5500);
                } finally {
                    state.isBusy = false;
                    syncModalStartButton();
                    const durLabel = formatShortDuration(isLed ? (state.modalSelectedLightDuration || 30) : state.modalSelectedDuration);
                    if (isLed) {
                        DOM.modalBtnStart.innerHTML = `<i class="bi bi-lightbulb-fill me-1"></i>Bật Đèn LED (${durLabel})`;
                    } else {
                        DOM.modalBtnStart.innerHTML = `<i class="bi bi-droplet-fill me-1"></i>Bắt đầu tưới (${durLabel})`;
                    }
                }
            });
        }

        // 10. Modal Stop Irrigation/LED button
        if (DOM.modalBtnStop) {
            DOM.modalBtnStop.addEventListener("click", async function () {
                const code = state.activeModalDeviceCode;
                if (!code || state.isBusy) return;

                state.isBusy = true;
                DOM.modalBtnStop.disabled = true;
                DOM.modalBtnStop.innerHTML = `<span class="spinner-border spinner-border-sm me-1"></span>Đang ngắt...`;

                const isLed = (state.modalSelectedRelay === 3);
                const targetText = isLed ? "tắt đèn LED" : "tắt tưới";

                try {
                    await sendCommand(code, "OFF", 1, state.modalSelectedRelay);
                    if (isLed) {
                        const dev = state.devices.find(d => d.deviceCode === code);
                        if (dev) dev.lightStatus = "OFF";
                        state.ledStates[code] = false;
                        updateCardLedBadge(code, false);
                        updateModalLightUi(false, dev?.lightLux, dev);
                    } else {
                        delete state.deadlines[code];
                        updateCardIrrigatingState(code, false);
                    }

                    if (window.igmsToast) {
                        window.igmsToast(`Đã gửi lệnh ${targetText} cho ${code}.`, "info", 3500);
                    }

                    const modalInstance = bootstrap.Modal.getInstance(DOM.modalEl);
                    if (modalInstance) modalInstance.hide();
                } catch (err) {
                    if (window.igmsToast) window.igmsToast(err.message, "danger", 4000);
                } finally {
                    state.isBusy = false;
                    syncModalStartButton();
                    if (isLed) {
                        const dev = state.devices.find(d => d.deviceCode === code);
                        DOM.modalBtnStop.disabled = !isDeviceLedOn(dev);
                        DOM.modalBtnStop.innerHTML = `<i class="bi bi-power me-1"></i>Tắt Đèn`;
                    } else {
                        const dev = state.devices.find(d => d.deviceCode === code);
                        DOM.modalBtnStop.disabled = !(remaining(code) > 0 || dev?.pumpStatus === "ON");
                        DOM.modalBtnStop.innerHTML = `<i class="bi bi-x-octagon-fill me-1"></i>Tắt Tưới`;
                    }
                }
            });
        }

        // 11. Emergency dialog & button
        if (DOM.emergencyBtn) {
            DOM.emergencyBtn.addEventListener("click", () => {
                if (DOM.emergencyDialog) DOM.emergencyDialog.showModal();
            });
        }

        if (DOM.confirmEmergencyBtn) {
            DOM.confirmEmergencyBtn.addEventListener("click", async () => {
                if (DOM.emergencyDialog) DOM.emergencyDialog.close();
                const irrigatingCodes = Object.keys(state.deadlines).filter(c => remaining(c) > 0);
                if (irrigatingCodes.length === 0) return;

                if (DOM.emergencyBtn) DOM.emergencyBtn.disabled = true;
                const results = await Promise.allSettled(irrigatingCodes.map(code => sendCommand(code, "OFF", 1)));
                irrigatingCodes.forEach(code => {
                    delete state.deadlines[code];
                    updateCardIrrigatingState(code, false);
                });

                if (window.igmsToast) {
                    window.igmsToast(`Đã phát lệnh tắt khẩn cấp tới ${irrigatingCodes.length} trạm.`, "info", 4000);
                }
                updateEmergencyBtnState();
            });
        }

        // 12. Reload button
        if (DOM.reloadBtn) {
            DOM.reloadBtn.addEventListener("click", async () => {
                DOM.reloadBtn.disabled = true;
                DOM.reloadBtn.innerHTML = `<span class="spinner-border spinner-border-sm me-1"></span>Đang tải...`;
                await loadDashboardData();
                DOM.reloadBtn.disabled = false;
                DOM.reloadBtn.innerHTML = `<i class="bi bi-arrow-clockwise"></i> <span>Làm mới</span>`;
            });
        }
    }

    /**
     * Update Card DOM directly when Irrigating state changes
     */
    function updateCardIrrigatingState(deviceCode, isIrrigating, totalDuration = 600) {
        const card = document.getElementById(`card-device-${deviceCode}`);
        if (!card) return;

        const dev = state.devices.find(d => d.deviceCode === deviceCode);
        const nowMs = Date.now();
        const isOnline = computeDeviceOnline(dev, nowMs, card.getAttribute("data-last-seen-utc"));

        card.setAttribute("data-irrigating", isIrrigating ? "true" : "false");
        card.setAttribute("data-status", isIrrigating ? "irrigating" : (isOnline ? "online" : "offline"));

        const wrapper = document.getElementById(`valve-status-wrapper-${deviceCode}`);
        const btnStop = card.querySelector(".btn-stop-inline");

        if (isIrrigating) {
            const remSec = remaining(deviceCode);
            if (wrapper) {
                wrapper.innerHTML = `
                    <span class="badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1.5">
                        <span class="pulse-badge-dot bg-success"></span>
                        <span>Đang tưới (<span class="card-countdown font-monospace">${Math.floor(remSec / 60)}:${String(remSec % 60).padStart(2, "0")}</span>)</span>
                    </span>
                `;
            }
            if (btnStop) {
                btnStop.style.display = "";
                btnStop.disabled = false;
                btnStop.innerHTML = `<i class="bi bi-x-octagon me-0.5"></i>Tắt ngay`;
            }
        } else {
            if (wrapper) {
                wrapper.innerHTML = `
                    <span class="badge bg-secondary-subtle text-secondary border rounded-pill px-2.5 py-1 small d-inline-flex align-items-center gap-1">
                        <i class="bi bi-dash-circle text-muted"></i>Van: Tắt
                    </span>
                `;
            }
            if (btnStop) btnStop.style.display = "none";
        }

        updateEmergencyBtnState();
    }

    /**
     * Enable/Disable Emergency Button
     */
    function updateEmergencyBtnState() {
        if (!DOM.emergencyBtn) return;
        const hasActiveIrrigation = Object.keys(state.deadlines).some(code => remaining(code) > 0);
        DOM.emergencyBtn.disabled = !hasActiveIrrigation;
    }

    /**
     * Handle Deep-link (?deviceId=...)
     */
    function handleDeepLink() {
        const urlParams = new URLSearchParams(window.location.search);
        const targetDeviceId = urlParams.get("deviceId");
        if (!targetDeviceId) return;

        const targetCard = document.getElementById(`card-device-${targetDeviceId}`);
        if (targetCard) {
            targetCard.scrollIntoView({ behavior: "smooth", block: "center" });
            targetCard.classList.add("igms-card-highlight");
            setTimeout(() => targetCard.classList.remove("igms-card-highlight"), 3600);
        }
    }

    /**
     * Handle Incoming SignalR Telemetry
     */
    function handleIncomingTelemetry(payload) {
        if (!payload) return;
        const deviceId = payload.device_id || payload.deviceId || payload.DeviceId;
        if (!deviceId) return;

        let dev = state.devices.find(d => d.deviceCode === deviceId);
        if (!dev) return;

        // Update state
        const soil = payload.soil_moisture ?? payload.soilMoisture;
        if (soil != null) dev.soilMoisture = Number(soil);

        const temp = payload.air_temp ?? payload.airTemp ?? payload.temperature;
        if (temp != null) dev.airTemperature = Number(temp);

        const hum = payload.air_humidity ?? payload.airHumidity ?? payload.humidity;
        if (hum != null) dev.airHumidity = Number(hum);

        const lux = payload.light_lux ?? payload.lightLux;
        if (lux != null) dev.lightLux = Number(lux);

        const swMode = payload.switch_mode ?? payload.switchMode;
        if (swMode) dev.switchMode = swMode;

        const nowMs = Date.now();
        const nowIso = new Date(nowMs).toISOString();
        dev.lastReadingAt = nowIso;
        dev.lastTelemetryUtc = nowIso;
        dev.isOnline = true;
        dev.status = "Active";

        // Update Card DOM directly
        const card = document.getElementById(`card-device-${deviceId}`);
        if (card) {
            card.setAttribute("data-last-seen-utc", nowIso);
            const soilEl = document.getElementById(`soil-${deviceId}`);
            if (soilEl && dev.soilMoisture != null) soilEl.textContent = dev.soilMoisture.toFixed(1);

            const soilAssEl = document.getElementById(`soil-assessment-${deviceId}`);
            if (soilAssEl) {
                const ass = getSoilAssessment(dev.soilMoisture, dev);
                soilAssEl.className = `badge ${ass.cls} rounded-pill px-2 py-0.5`;
                soilAssEl.textContent = ass.text;
            }

            const tempEl = document.getElementById(`temp-${deviceId}`);
            if (tempEl && dev.airTemperature != null) tempEl.textContent = dev.airTemperature.toFixed(1);

            const tempAssEl = document.getElementById(`temp-assessment-${deviceId}`);
            if (tempAssEl) {
                const ass = getTempAssessment(dev.airTemperature);
                tempAssEl.className = `badge ${ass.cls} rounded-pill px-2 py-0.5`;
                tempAssEl.textContent = ass.text;
            }

            const humEl = document.getElementById(`hum-${deviceId}`);
            if (humEl && dev.airHumidity != null) humEl.textContent = `${Math.round(dev.airHumidity)}%`;

            const lightEl = document.getElementById(`light-${deviceId}`);
            if (lightEl && dev.lightLux != null) lightEl.textContent = `${Math.round(dev.lightLux).toLocaleString("vi-VN")} lx`;

            syncCardOnlineUI(deviceId, nowMs);

            // Visual feedback flash
            card.classList.remove("kpi-card-flash");
            void card.offsetWidth;
            card.classList.add("kpi-card-flash");
        }

        updateHeaderDeviceSummary(nowMs);
        applyFilters();

        // Real-time Actuator Status Sync from Telemetry
        const pumpStatus = payload.pump_status ?? payload.pumpStatus;
        if (pumpStatus) {
            dev.pumpStatus = pumpStatus;
            const isPumpOn = (pumpStatus === "ON" || pumpStatus === "BẬT" || pumpStatus === "ĐANG TƯỚI");
            if (isPumpOn) {
                const payloadDur = Number(payload.duration_sec ?? payload.durationSec);
                if (remaining(deviceId) <= 0) {
                    const dur = payloadDur > 0 ? payloadDur : 60;
                    state.deadlines[deviceId] = Date.now() + dur * 1000;
                    state.totalDurations[deviceId] = dur;
                }
                updateCardIrrigatingState(deviceId, true);
                if (state.activeModalDeviceCode === deviceId && DOM.modalEl && DOM.modalEl.classList.contains("show")) {
                    const remNow = remaining(deviceId);
                    const minStr = Math.floor(remNow / 60);
                    const secStr = String(remNow % 60).padStart(2, "0");
                    if (DOM.modalIrrigationStatusBadge) {
                        DOM.modalIrrigationStatusBadge.className = "badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1 small";
                        DOM.modalIrrigationStatusBadge.innerHTML = `<span class="pulse-badge-dot bg-success me-1"></span>Đang tưới${remNow > 0 ? ` · ${String(minStr).padStart(2, "0")}:${secStr}` : ""}`;
                    }
                    if (DOM.modalIrrigatingProgress) DOM.modalIrrigatingProgress.style.display = "";
                    if (DOM.modalCountdownVal && remNow > 0) DOM.modalCountdownVal.textContent = `${minStr}:${secStr}`;
                    if (DOM.modalProgressBar && remNow > 0) {
                        const total = state.totalDurations[deviceId] || remNow;
                        const pct = Math.min(100, Math.max(1, Math.round((remNow / total) * 100)));
                        DOM.modalProgressBar.style.width = `${pct}%`;
                    }
                    if (DOM.modalBtnStop && state.modalSelectedRelay === 1) {
                        DOM.modalBtnStop.disabled = false;
                        DOM.modalBtnStop.innerHTML = `<i class="bi bi-x-octagon-fill me-1"></i>Tắt Tưới`;
                    }
                }
            } else {
                if (state.deadlines[deviceId]) {
                    delete state.deadlines[deviceId];
                }
                if (state.totalDurations[deviceId]) {
                    delete state.totalDurations[deviceId];
                }
                updateCardIrrigatingState(deviceId, false);
                if (state.activeModalDeviceCode === deviceId && DOM.modalEl && DOM.modalEl.classList.contains("show")) {
                    if (DOM.modalIrrigationStatusBadge) {
                        DOM.modalIrrigationStatusBadge.className = "badge bg-secondary-subtle text-secondary rounded-pill px-2.5 py-1 small";
                        DOM.modalIrrigationStatusBadge.textContent = "Van: Tắt";
                    }
                    if (DOM.modalIrrigatingProgress) DOM.modalIrrigatingProgress.style.display = "none";
                    if (DOM.modalBtnStop && state.modalSelectedRelay === 1) {
                        DOM.modalBtnStop.disabled = true;
                        DOM.modalBtnStop.innerHTML = `<i class="bi bi-x-octagon-fill me-1"></i>Tắt Tưới`;
                    }
                }
            }
        }

        const lightStatus = payload.light_status ?? payload.lightStatus;
        if (lightStatus) {
            dev.lightStatus = String(lightStatus).toUpperCase();
            const isLedOn = (dev.lightStatus === "ON" || dev.lightStatus === "BẬT");
            state.ledStates[deviceId] = isLedOn;
            updateCardLedBadge(deviceId, isLedOn);
            if (state.activeModalDeviceCode === deviceId && DOM.modalEl && DOM.modalEl.classList.contains("show")) {
                updateModalLightUi(isLedOn, dev.lightLux, dev);
            }
        }

        // If Modal is open for this device, update its context box too!
        if (state.activeModalDeviceCode === deviceId && DOM.modalEl && DOM.modalEl.classList.contains("show")) {
            if (DOM.modalRefSoil && dev.soilMoisture != null) DOM.modalRefSoil.textContent = `${dev.soilMoisture.toFixed(1)}%`;
            if (DOM.modalRefSoilBadge) {
                const ass = getSoilAssessment(dev.soilMoisture, dev);
                DOM.modalRefSoilBadge.className = `badge rounded-pill d-block mt-1 small ${ass.cls}`;
                DOM.modalRefSoilBadge.textContent = ass.text;
            }

            if (DOM.modalRefTemp && dev.airTemperature != null) DOM.modalRefTemp.textContent = `${dev.airTemperature.toFixed(1)}°C`;
            if (DOM.modalRefTempBadge) {
                const ass = getTempAssessment(dev.airTemperature);
                DOM.modalRefTempBadge.className = `badge rounded-pill d-block mt-1 small ${ass.cls}`;
                DOM.modalRefTempBadge.textContent = ass.text;
            }

            const { low: lightLow, high: lightHigh } = getDeviceLightThresholds(dev);
            if (DOM.modalRefLight && dev.lightLux != null) DOM.modalRefLight.textContent = `${Math.round(dev.lightLux)} lx`;
            if (DOM.modalRefLightBadge) {
                const ass = getLightAssessment(dev.lightLux, lightLow, lightHigh);
                DOM.modalRefLightBadge.className = `badge rounded-pill small px-2 py-0.5 text-truncate d-block ${ass.cls}`;
                DOM.modalRefLightBadge.textContent = ass.text;
            }

            if (DOM.modalRefTime) DOM.modalRefTime.textContent = `Đo lúc ${formatTime(dev.lastReadingAt)}`;
            if (dev.switchMode) updateModalSwitchMode(dev.switchMode);
            updateModalLightUi(isDeviceLedOn(dev), dev.lightLux, dev);
        }
    }

    /**
     * Start SignalR Connection
     */
    async function startSignalR() {
        if (typeof signalR === "undefined") return;

        const config = window.IGMS_DEVICES_CONFIG || {};
        const HUB_ENDPOINT = config.hubEndpoint || "/hubs/telemetry";
        const TOKEN_ENDPOINT = config.tokenEndpoint || "/Telemetry/Token";
        const GARDEN_ID = config.gardenId;

        async function getAccessToken() {
            const resp = await fetch(TOKEN_ENDPOINT, { credentials: "same-origin", cache: "no-store" });
            if (!resp.ok) throw new Error("Không lấy được token kết nối Hub.");
            return (await resp.json()).accessToken;
        }

        const connection = new signalR.HubConnectionBuilder()
            .withUrl(HUB_ENDPOINT, { withCredentials: true, accessTokenFactory: getAccessToken })
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        connection.on("ReceiveDashboardTelemetry", handleIncomingTelemetry);
        connection.on("ReceiveTelemetry", handleIncomingTelemetry);

        try {
            await connection.start();
            console.log("[FarmerDevices] SignalR connected.");
            if (GARDEN_ID) await connection.invoke("JoinGardenGroup", GARDEN_ID);
        } catch (err) {
            console.warn("[FarmerDevices] SignalR connection retry in 5s:", err);
            setTimeout(startSignalR, 5000);
        }
    }

    /**
     * Global Countdown Ticker (1 second interval)
     */
    function startCountdownTicker() {
        setInterval(() => {
            const irrigatingCodes = Object.keys(state.deadlines);
            irrigatingCodes.forEach(code => {
                const sec = remaining(code);
                const card = document.getElementById(`card-device-${code}`);

                if (sec > 0) {
                    const minStr = Math.floor(sec / 60);
                    const secStr = String(sec % 60).padStart(2, "0");

                    // Update Card
                    if (card) {
                        const countdownEl = card.querySelector(".card-countdown");
                        if (countdownEl) countdownEl.textContent = `${minStr}:${secStr}`;
                    }

                    // Update Modal if active
                    if (state.activeModalDeviceCode === code) {
                        if (DOM.modalIrrigationStatusBadge) {
                            const clock = `${String(minStr).padStart(2, "0")}:${secStr}`;
                            DOM.modalIrrigationStatusBadge.className = "badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1 small";
                            DOM.modalIrrigationStatusBadge.innerHTML = `<span class="pulse-badge-dot bg-success me-1"></span>Đang tưới · ${clock}`;
                        }
                        if (DOM.modalCountdownVal) DOM.modalCountdownVal.textContent = `${minStr}:${secStr}`;
                        const total = state.totalDurations[code] || 600;
                        const pct = Math.min(100, Math.max(1, Math.round((sec / total) * 100)));
                        if (DOM.modalProgressBar) DOM.modalProgressBar.style.width = `${pct}%`;
                    }
                } else {
                    // Irrigation finished
                    delete state.deadlines[code];
                    delete state.totalDurations[code];
                    updateCardIrrigatingState(code, false);
                    if (state.activeModalDeviceCode === code) {
                        if (DOM.modalIrrigatingProgress) DOM.modalIrrigatingProgress.style.display = "none";
                        if (DOM.modalBtnStop && state.modalSelectedRelay === 1) {
                            DOM.modalBtnStop.disabled = true;
                            DOM.modalBtnStop.innerHTML = `<i class="bi bi-x-octagon-fill me-1"></i>Tắt Tưới`;
                        }
                    }
                }
            });
        }, 1000);
    }

    /**
     * Load Dashboard Data
     */
    async function loadDashboardData(showSkeleton = true) {
        if (showSkeleton) renderSkeleton();

        try {
            const resp = await fetch(root.dataset.devicesUrl, { credentials: "same-origin", cache: "no-store" });
            if (resp.status === 401 || (resp.redirected && resp.url.includes("/Account/Login"))) {
                window.location.href = "/Account/Login";
                return;
            }
            if (resp.status === 403) {
                state.devices = [];
                state.parcels = [];
                state.selectedZone = "all";
                if (state.activeModalDeviceCode && DOM.modalEl?.classList.contains("show")) {
                    bootstrap.Modal.getInstance(DOM.modalEl)?.hide();
                    state.activeModalDeviceCode = null;
                }
                populateZoneDropdown();
                updateEmergencyBtnState();
                if (DOM.grid) {
                    DOM.grid.innerHTML = `
                        <div class="col-12">
                            <div class="text-center py-5 bg-white rounded-4 border shadow-sm">
                                <i class="bi bi-house-slash fs-1 d-block mb-2 text-warning"></i>
                                <h5 class="fw-bold text-dark mb-1">Bạn hiện chưa được phân công vào vườn nào</h5>
                                <p class="text-muted small mb-0">Khi Quản lý vùng trồng phân công lại, danh sách thiết bị sẽ tự động hiển thị.</p>
                            </div>
                        </div>
                    `;
                }
                return;
            }
            if (!resp.ok) throw new Error("Không thể tải danh sách thiết bị.");
            const data = await resp.json();

            state.devices = Array.isArray(data.devices) ? data.devices : [];
            state.parcels = Array.isArray(data.parcels) ? data.parcels : [];

            if (state.selectedZone !== "all" && !state.parcels.some(p => String(p.id) === String(state.selectedZone))) {
                state.selectedZone = "all";
            }

            // Đóng modal điều khiển ngay nếu thiết bị/lô vừa bị thu hồi khỏi quyền của Farmer
            if (state.activeModalDeviceCode && DOM.modalEl?.classList.contains("show") &&
                !state.devices.some(d => d.deviceCode === state.activeModalDeviceCode)) {
                bootstrap.Modal.getInstance(DOM.modalEl)?.hide();
                state.activeModalDeviceCode = null;
            }

            // Initialize deadlines for devices currently irrigating
            state.devices.forEach(d => {
                if (d.isIrrigating && d.remainingDurationSec > 0) {
                    state.deadlines[d.deviceCode] = Date.now() + d.remainingDurationSec * 1000;
                    state.totalDurations[d.deviceCode] = Math.max(d.remainingDurationSec, state.totalDurations[d.deviceCode] || d.remainingDurationSec);
                }
            });

            populateZoneDropdown();
            renderDeviceGrid();
            handleDeepLink();
            updateEmergencyBtnState();
        } catch (err) {
            console.warn("[FarmerDevices] Lỗi tải dữ liệu:", err);
            if (DOM.grid) {
                DOM.grid.innerHTML = `
                    <div class="col-12">
                        <div class="text-center py-5 bg-white rounded-4 border shadow-sm border-danger-subtle">
                            <i class="bi bi-wifi-off fs-1 d-block mb-2 text-danger"></i>
                            <h5 class="fw-bold text-danger mb-1">Không thể kết nối đến máy chủ</h5>
                            <p class="text-muted small mb-3">Vui lòng kiểm tra lại dịch vụ WebApi hoặc thử lại sau.</p>
                            <button type="button" class="btn btn-outline-primary rounded-pill px-4" id="btn-retry-devices">
                                <i class="bi bi-arrow-clockwise me-1"></i>Thử lại
                            </button>
                        </div>
                    </div>
                `;
                document.getElementById("btn-retry-devices")?.addEventListener("click", loadDashboardData);
            }
        }
    }

    let onlineWatchdogTimer = null;

    function startOnlineWatchdog() {
        if (onlineWatchdogTimer) clearInterval(onlineWatchdogTimer);
        onlineWatchdogTimer = setInterval(() => {
            if (!state.devices || state.devices.length === 0) return;

            const nowMs = Date.now();
            let anyFlipped = false;

            state.devices.forEach((dev) => {
                const code = dev.deviceCode;
                if (!code) return;

                const card = document.getElementById(`card-device-${code}`);
                const domLastSeen = card ? card.getAttribute("data-last-seen-utc") : null;
                const effectiveLastSeen = domLastSeen || getDeviceLastSeenIso(dev);
                const parsedLastSeen = parseUtcDate(effectiveLastSeen);
                const lastSeenMs = parsedLastSeen ? parsedLastSeen.getTime() : NaN;
                const timedOut = !Number.isFinite(lastSeenMs) || (nowMs - lastSeenMs > ONLINE_WINDOW_MS);
                const isOnlineNow = !timedOut && computeDeviceOnline(dev, nowMs, domLastSeen);

                const badgeOnline = document.getElementById(`badge-online-${code}`);
                const domShowsOnline = badgeOnline
                    ? badgeOnline.textContent.includes("Trực tuyến")
                    : Boolean(dev.isOnline);

                if (domShowsOnline !== isOnlineNow || Boolean(dev.isOnline) !== isOnlineNow) {
                    dev.isOnline = isOnlineNow;
                    if (card) syncCardOnlineUI(code, nowMs);
                    anyFlipped = true;
                }
            });

            if (anyFlipped) {
                updateHeaderDeviceSummary(nowMs);
                applyFilters();
                if (state.activeModalDeviceCode && DOM.modalEl?.classList.contains("show")) {
                    syncModalStartButton();
                }
            }
        }, WATCHDOG_INTERVAL_MS);
    }

    // Initialize on DOMContentLoaded
    window.__igmsHandlesScopeChanged = true;
    window.addEventListener("igms:scope-changed", event => {
        if (event.detail?.forceLogout) return;
        void loadDashboardData(false);
    });

    document.addEventListener("DOMContentLoaded", () => {
        setupEvents();
        loadDashboardData(true);
        startSignalR();
        startCountdownTicker();
        startOnlineWatchdog();

        // Background sync every 25s if idle
        setInterval(() => {
            if (!state.isBusy && !Object.keys(state.deadlines).some(c => remaining(c) > 0)) {
                loadDashboardData(false);
            }
        }, 25000);
    });
})();
