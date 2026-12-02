/**
 * IGMS · FarmManager · Điều khiển thiết bị thủ công trên trang Thiết bị IoT (FarmManager/Nodes).
 * Dùng chung giao diện modal với Farmer: Views/Shared/_ManualIrrigationModal.cshtml.
 * Lệnh gửi qua IrrigationController.Send (WebAPI api/irrigation/trigger) và ngưỡng sáng qua IrrigationController.UpdateLightThreshold.
 */
(() => {
    "use strict";

    const root = document.getElementById("manager-nodes");
    const modalEl = document.getElementById("manualControlModal");
    if (!root || !modalEl || !window.bootstrap) return;

    const sendUrl = root.dataset.irrigationSendUrl;
    const lightThresholdUrl = root.dataset.lightThresholdUrl || "/Irrigation/UpdateLightThreshold";
    const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value
        || document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    const maxDurationSec = Math.max(1, parseInt(root.dataset.irrigationMaxSeconds || "2700", 10) || 2700);
    const STORAGE_KEY = "igms.manager.irrigation";

    const $ = id => document.getElementById(id);
    const DOM = {
        subtitle: $("modal-device-subtitle"),
        safetyAlert: $("modal-safety-alert"),
        refTime: $("modal-ref-time"),
        refSoil: $("modal-ref-soil"),
        refSoilBadge: $("modal-ref-soil-badge"),
        refTemp: $("modal-ref-temp"),
        refTempBadge: $("modal-ref-temp-badge"),
        refLight: $("modal-ref-light"),
        refLightBadge: $("modal-ref-light-badge"),
        lightStatusBadge: $("modal-light-status-badge"),
        lightActiveAlert: $("modal-light-active-alert"),
        lightActiveAlertText: $("modal-light-active-alert-text"),
        tabIrrigation: $("tab-irrigation"),
        tabLight: $("tab-light"),
        irrigationStatusBadge: $("modal-irrigation-status-badge"),
        presets: modalEl.querySelectorAll(".duration-preset-btn"),
        customInput: $("modal-custom-duration-input"),
        unitLabel: $("modal-unit-label"),
        unitMenu: $("modal-unit-menu"),
        lightPresets: modalEl.querySelectorAll(".light-preset-btn"),
        customLightInput: $("modal-custom-light-input"),
        lightUnitLabel: $("modal-light-unit-label"),
        lightUnitMenu: $("modal-light-unit-menu"),
        inputLuxLow: $("input-cfg-lux-low"),
        inputLuxHigh: $("input-cfg-lux-high"),
        btnSaveLightThreshold: $("btn-save-light-threshold"),
        lightRuleNote: $("modal-light-rule-note"),
        switchCardManual: $("switch-mode-manual-card"),
        switchCardOff: $("switch-mode-off-card"),
        switchCardAuto: $("switch-mode-auto-card"),
        switchModeAlert: $("modal-switch-mode-alert"),
        switchModeAlertIcon: $("modal-switch-mode-alert-icon"),
        switchModeAlertText: $("modal-switch-mode-alert-text"),
        progress: $("modal-irrigating-progress"),
        countdown: $("modal-countdown-val"),
        progressBar: $("modal-progress-bar"),
        btnStart: $("modal-btn-start-irrigation"),
        btnStop: $("modal-btn-stop-irrigation"),
        holdAlert: $("modal-hold-alert"),
        holdText: $("modal-hold-text"),
        holdConfirm: $("modal-hold-confirm")
    };

    const state = {
        active: null,          // { nodeId, deviceCode, gardenId, parcelName, holdReason }
        relay: 1,              // 1 = Hệ thống tưới, 3 = Đèn quang hợp
        duration: 600,
        unit: "min",
        lightDuration: 30,
        lightUnit: "sec",
        busy: false,
        sessions: loadSessions() // deviceKey -> { deadline, total }
    };

    // ---------- Helpers ----------
    const deviceKey = (gardenId, deviceCode) => `${gardenId}|${deviceCode}`;
    const getCard = nodeId => root.querySelector(`[data-node-card="${nodeId}"]`);

    function loadSessions() {
        try {
            const raw = JSON.parse(sessionStorage.getItem(STORAGE_KEY) || "{}");
            const now = Date.now();
            return Object.fromEntries(Object.entries(raw).filter(([, s]) => s && s.deadline > now));
        } catch {
            return {};
        }
    }

    function saveSessions() {
        try { sessionStorage.setItem(STORAGE_KEY, JSON.stringify(state.sessions)); } catch { /* storage unavailable */ }
    }

    function remaining(key) {
        const session = state.sessions[key];
        return session ? Math.max(0, Math.ceil((session.deadline - Date.now()) / 1000)) : 0;
    }

    function formatShortDuration(seconds) {
        if (!seconds || seconds <= 0) return "10p";
        if (seconds < 60) return `${seconds}s`;
        const min = Math.floor(seconds / 60);
        const sec = seconds % 60;
        return sec === 0 ? `${min}p` : `${min}p${sec}s`;
    }

    function formatDurationLabel(seconds) {
        if (seconds < 60) return `${seconds} giây`;
        const min = Math.floor(seconds / 60);
        const sec = seconds % 60;
        return sec === 0 ? `${min} phút` : `${min} phút ${sec} giây`;
    }

    function formatClock(seconds) {
        const m = String(Math.floor(seconds / 60)).padStart(2, "0");
        const s = String(seconds % 60).padStart(2, "0");
        return `${m}:${s}`;
    }

    function readNumber(id) {
        const el = $(id);
        if (!el) return null;
        if (el.dataset.raw) {
            const rawVal = Number(el.dataset.raw);
            if (Number.isFinite(rawVal)) return rawVal;
        }
        const text = el.textContent?.trim().replace(",", ".");
        const value = Number(text);
        return text && Number.isFinite(value) ? value : null;
    }

    function readInteger(id) {
        const el = $(id);
        if (!el) return null;
        if (el.dataset.raw) {
            const rawVal = Number(el.dataset.raw);
            if (Number.isFinite(rawVal)) return Math.round(rawVal);
        }
        const rawText = el.textContent?.trim();
        if (!rawText || rawText.includes("--")) return null;
        const normalized = rawText.replace(/[.,\s]/g, "");
        const value = Number(normalized);
        return normalized && Number.isFinite(value) ? value : null;
    }

    function soilAssessment(val) {
        if (val == null) return { text: "Chưa có dữ liệu", cls: "bg-secondary-subtle text-secondary" };
        if (val < 50) return { text: "Cực thấp (< 50%)", cls: "bg-danger-subtle text-danger" };
        if (val < 65) return { text: "Hơi khô (50-65%)", cls: "bg-warning-subtle text-warning-emphasis" };
        if (val <= 85) return { text: "Lý tưởng (65-85%)", cls: "bg-success-subtle text-success" };
        return { text: "Quá ẩm (> 85%)", cls: "bg-info-subtle text-info-emphasis" };
    }

    function tempAssessment(val) {
        if (val == null) return { text: "Chưa có dữ liệu", cls: "bg-secondary-subtle text-secondary" };
        if (val < 15) return { text: "Lạnh (< 15°C)", cls: "bg-info-subtle text-info-emphasis" };
        if (val <= 28) return { text: "Lý tưởng (15-28°C)", cls: "bg-success-subtle text-success" };
        if (val <= 32) return { text: "Hơi cao (28-32°C)", cls: "bg-warning-subtle text-warning-emphasis" };
        return { text: "Cực nóng (> 32°C)", cls: "bg-danger-subtle text-danger" };
    }

    function getLightThresholds(node, card) {
        const activeCard = card || (node ? getCard(node.nodeId) : null);
        const rawLow = Number(activeCard?.dataset.lightLow);
        const rawHigh = Number(activeCard?.dataset.lightHigh);
        const low = Number.isFinite(rawLow) && rawLow >= 10 && rawLow <= 100000 ? rawLow : 200;
        const high = Number.isFinite(rawHigh) && rawHigh > low && rawHigh <= 100000 ? rawHigh : Math.max(500, low + 100);
        const autoLight = activeCard?.dataset.autoLight !== "0";
        return { low, high, autoLight };
    }

    function lightAssessment(val, low = 200, high = 500) {
        if (val == null) return { text: "Chưa có dữ liệu", cls: "bg-secondary-subtle text-secondary" };
        const hot = Math.max(4000, high);
        if (val < low) return { text: `Thiếu sáng (< ${low} lx)`, cls: "bg-warning-subtle text-warning-emphasis" };
        if (val < high) return { text: `Ánh sáng dịu (${low}-${high} lx)`, cls: "bg-info-subtle text-info-emphasis" };
        if (val <= hot) return { text: `Quang hợp tốt (> ${high} lx)`, cls: "bg-success-subtle text-success" };
        return { text: `Nắng gắt (> ${hot} lx)`, cls: "bg-danger-subtle text-danger" };
    }

    function syncLightThresholdUi(node, card, overwriteInputs = false) {
        const { low, high } = getLightThresholds(node, card);
        if (overwriteInputs) {
            if (DOM.inputLuxLow) DOM.inputLuxLow.value = String(low);
            if (DOM.inputLuxHigh) DOM.inputLuxHigh.value = String(high);
        }
        if (DOM.lightRuleNote) {
            DOM.lightRuleNote.innerHTML = `<i class="bi bi-magic text-success" aria-hidden="true"></i><span>Tự động: Bật khi &lt; ${low} lx, Tắt khi &ge; ${high} lx</span>`;
        }
    }

    function toast(message, type) {
        if (window.igmsToast) window.igmsToast(message, type, type === "danger" ? 5500 : 3500);
    }

    function getActiveSwitchMode(node, card) {
        const activeCard = card || (node ? getCard(node.nodeId) : null);
        return (activeCard?.dataset.switchMode || "AUTO").toUpperCase();
    }

    function switchBlocksRemoteStart(node, card) {
        const mode = getActiveSwitchMode(node, card);
        return mode === "OFF" || mode === "MANUAL";
    }

    function isNodePumpActive(node, card) {
        if (!node) return false;
        const left = remaining(deviceKey(node.gardenId, node.deviceCode));
        const activeCard = card || getCard(node.nodeId);
        return left > 0 || activeCard?.dataset.pumpStatus === "ON";
    }

    function isNodeLedOn(node, card) {
        if (!node) return false;
        const activeCard = card || getCard(node.nodeId);
        return activeCard?.dataset.lightStatus === "ON";
    }

    // ---------- Switch Mode, Light & Valve UI ----------
    function updateSwitchMode(mode) {
        const normalized = (mode || "AUTO").toUpperCase();
        const map = {
            MANUAL: DOM.switchCardManual,
            OFF: DOM.switchCardOff,
            AUTO: DOM.switchCardAuto
        };
        [DOM.switchCardManual, DOM.switchCardOff, DOM.switchCardAuto].forEach(pill => {
            if (pill) pill.className = "badge switch-seg-pill";
        });
        const target = map[normalized] || DOM.switchCardAuto;
        if (target) target.className = "badge switch-seg-pill active";

        if (DOM.switchModeAlert) {
            if (normalized === "OFF") {
                DOM.switchModeAlert.className = "alert alert-danger border-danger-subtle align-items-center gap-2 rounded-3 mb-3 p-2 small";
                if (DOM.switchModeAlertIcon) DOM.switchModeAlertIcon.className = "bi bi-shield-lock-fill fs-5 text-danger flex-shrink-0";
                if (DOM.switchModeAlertText) DOM.switchModeAlertText.innerHTML = "<strong>Công tắc tủ điện đang ở nấc TẮT</strong> — hãy chuyển sang <strong>TỰ ĐỘNG</strong> để điều khiển từ xa.";
            } else if (normalized === "MANUAL") {
                DOM.switchModeAlert.className = "alert alert-warning border-warning-subtle align-items-center gap-2 rounded-3 mb-3 p-2 small";
                if (DOM.switchModeAlertIcon) DOM.switchModeAlertIcon.className = "bi bi-exclamation-triangle-fill fs-5 text-warning flex-shrink-0";
                if (DOM.switchModeAlertText) DOM.switchModeAlertText.innerHTML = "<strong>Công tắc tủ điện đang ở nấc THỦ CÔNG</strong> — hãy chuyển sang <strong>TỰ ĐỘNG</strong> để điều khiển từ xa.";
            } else {
                DOM.switchModeAlert.className = "alert alert-danger border-danger-subtle align-items-center gap-2 rounded-3 mb-3 p-2 small d-none";
            }
        }
    }

    function updateLightUi(isLedOn, lux = null, card = null) {
        if (DOM.lightStatusBadge) {
            if (isLedOn) {
                DOM.lightStatusBadge.className = "badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2 py-0.5 small fw-bold d-block text-truncate";
                DOM.lightStatusBadge.innerHTML = `<i class="bi bi-lightbulb-fill text-warning me-1"></i>Đèn: ĐANG BẬT (D25)`;
            } else {
                DOM.lightStatusBadge.className = "badge bg-light text-secondary border rounded-pill px-2 py-0.5 small d-block text-truncate";
                DOM.lightStatusBadge.innerHTML = `<i class="bi bi-lightbulb text-muted me-1"></i>Đèn: TẮT (D25)`;
            }
        }
        if (DOM.lightActiveAlert) {
            const node = state.active;
            const activeCard = card || (node ? getCard(node.nodeId) : null);
            const { low, autoLight } = getLightThresholds(node, activeCard);
            const swMode = getActiveSwitchMode(node, activeCard);
            const isAutoBelowThreshold = autoLight && swMode === "AUTO" && lux != null && Number(lux) < low;
            DOM.lightActiveAlert.classList.toggle("d-none", !isLedOn);
            if (isLedOn && DOM.lightActiveAlertText) {
                DOM.lightActiveAlertText.innerHTML = isAutoBelowThreshold
                    ? `<strong>Đèn LED đang BẬT tự động</strong> vì ánh sáng thực tế (${Math.round(Number(lux))} lx) đang dưới ngưỡng bật (&lt; ${low} lx). Không cần bật thủ công; hãy bấm <strong>Tắt Đèn</strong> nếu muốn ngắt.`
                    : `<strong>Đèn LED đang BẬT</strong> (Chân D25) — không cần gửi lệnh bật lại, hãy bấm <strong>Tắt Đèn</strong> nếu muốn ngắt.`;
            }
        }
        if (state.relay === 3) renderFooterButtons();
    }

    function updateIrrigationBadge(isPumpOn, remainingSeconds = 0) {
        if (!DOM.irrigationStatusBadge) return;
        if (isPumpOn) {
            DOM.irrigationStatusBadge.className = "badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1 small";
            const timerSuffix = remainingSeconds > 0 ? ` · ${formatClock(remainingSeconds)}` : "";
            DOM.irrigationStatusBadge.innerHTML = `<span class="pulse-badge-dot bg-success me-1"></span>Đang tưới${timerSuffix}`;
        } else {
            DOM.irrigationStatusBadge.className = "badge bg-secondary-subtle text-secondary rounded-pill px-2.5 py-1 small";
            DOM.irrigationStatusBadge.textContent = "Van: Tắt";
        }
    }

    // ---------- Modal content ----------
    function fillReferences() {
        const node = state.active;
        if (!node) return;
        const soil = readNumber(`live-soil-${node.nodeId}`);
        const temp = readNumber(`live-temp-${node.nodeId}`);
        const light = readInteger(`live-light-${node.nodeId}`);
        const card = getCard(node.nodeId);
        const { low: lightLow, high: lightHigh } = getLightThresholds(node, card);
        const soilState = soilAssessment(soil);
        const tempState = tempAssessment(temp);
        const lightState = lightAssessment(light, lightLow, lightHigh);
        const seen = card?.dataset.lastSeen;

        if (DOM.refSoil) DOM.refSoil.textContent = soil != null ? `${soil.toFixed(1)}%` : "—%";
        if (DOM.refTemp) DOM.refTemp.textContent = temp != null ? `${temp.toFixed(1)}°C` : "—°C";
        if (DOM.refLight) DOM.refLight.textContent = light != null ? `${Math.round(light).toLocaleString("vi-VN")} lx` : "— lx";

        if (DOM.refSoilBadge) {
            DOM.refSoilBadge.className = `badge rounded-pill small px-2 py-1 text-truncate d-block ${soilState.cls}`;
            DOM.refSoilBadge.textContent = soilState.text;
        }
        if (DOM.refTempBadge) {
            DOM.refTempBadge.className = `badge rounded-pill small px-2 py-1 text-truncate d-block ${tempState.cls}`;
            DOM.refTempBadge.textContent = tempState.text;
        }
        if (DOM.refLightBadge) {
            DOM.refLightBadge.className = `badge rounded-pill small px-2 py-1 text-truncate d-block ${lightState.cls}`;
            DOM.refLightBadge.textContent = lightState.text;
        }
        if (DOM.refTime) {
            const date = seen ? new Date(seen) : null;
            DOM.refTime.textContent = date && !Number.isNaN(date.getTime())
                ? `Đo lúc ${date.toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit", second: "2-digit" })}`
                : "Đo lúc Chưa có số đo";
        }

        updateSwitchMode(card?.dataset.switchMode || "AUTO");
        updateLightUi(isNodeLedOn(node, card), light, card);
    }

    function syncDuration(rawValue, rawUnit) {
        const unit = rawUnit === "sec" ? "sec" : "min";
        let num = parseInt(rawValue, 10);
        if (unit === "min") {
            num = Math.min(Math.max(Number.isNaN(num) ? 1 : num, 1), Math.max(1, Math.floor(maxDurationSec / 60)));
            state.duration = num * 60;
        } else {
            num = Math.min(Math.max(Number.isNaN(num) ? 5 : num, 5), maxDurationSec);
            state.duration = num;
        }
        state.unit = unit;

        if (DOM.customInput) DOM.customInput.value = num;
        if (DOM.unitLabel) DOM.unitLabel.textContent = unit === "sec" ? "Giây" : "Phút";
        modalEl.querySelectorAll(".btn-unit-choice").forEach(btn => {
            const match = btn.dataset.unit === unit;
            btn.classList.toggle("active", match);
            btn.querySelector(".unit-check-icon")?.classList.toggle("d-none", !match);
        });
        DOM.presets.forEach(btn => {
            const value = parseInt(btn.dataset.val, 10);
            const seconds = btn.dataset.unit === "min" ? value * 60 : value;
            btn.classList.toggle("active", seconds === state.duration);
        });
        renderFooterButtons();
    }

    function syncLightDuration(rawValue, rawUnit) {
        const unit = rawUnit === "min" ? "min" : "sec";
        const maxMin = Math.max(1, Math.floor(maxDurationSec / 60));
        let num = parseInt(rawValue, 10);
        if (unit === "min") {
            num = Math.min(Math.max(Number.isNaN(num) ? 15 : num, 1), maxMin);
            state.lightDuration = num * 60;
        } else {
            num = Math.min(Math.max(Number.isNaN(num) ? 30 : num, 1), maxDurationSec);
            state.lightDuration = num;
        }
        state.lightUnit = unit;

        if (DOM.customLightInput) DOM.customLightInput.value = num;
        if (DOM.lightUnitLabel) DOM.lightUnitLabel.textContent = unit === "min" ? "Phút" : "Giây";
        DOM.lightUnitMenu?.querySelectorAll(".btn-light-unit-choice").forEach(btn => {
            const match = btn.dataset.unit === unit;
            btn.classList.toggle("active", match);
            btn.querySelector(".light-unit-check-icon")?.classList.toggle("d-none", !match);
        });
        DOM.lightPresets.forEach(btn => {
            const value = parseInt(btn.dataset.val, 10);
            const seconds = btn.dataset.unit === "min" ? value * 60 : value;
            btn.classList.toggle("active", seconds === state.lightDuration);
        });
        renderFooterButtons();
    }

    /** Lô đang tạm dừng tưới để phòng bệnh: hiện thông báo, phải tích xác nhận mới bật được nút tưới. */
    function renderHold() {
        const reason = state.active?.holdReason || "";
        DOM.holdAlert?.classList.toggle("d-none", !reason);
        if (DOM.holdText) DOM.holdText.textContent = reason;
        if (!reason && DOM.holdConfirm) DOM.holdConfirm.checked = false;
    }

    function holdBlocksStart() {
        return state.relay === 1 && Boolean(state.active?.holdReason) && !(DOM.holdConfirm?.checked);
    }

    function renderFooterButtons() {
        const node = state.active;
        const card = node ? getCard(node.nodeId) : null;
        const switchBlocked = switchBlocksRemoteStart(node, card);
        const ledBlocked = state.relay === 3 && isNodeLedOn(node, card);
        if (DOM.btnStart) {
            DOM.btnStart.disabled = state.busy || holdBlocksStart() || switchBlocked || ledBlocked;
            if (ledBlocked) {
                DOM.btnStart.setAttribute("title", "Đèn LED hiện đang BẬT trên thiết bị, không thể bật thủ công thêm.");
            } else {
                DOM.btnStart.removeAttribute("title");
            }
            if (state.relay === 3) {
                DOM.btnStart.innerHTML = `<i class="bi bi-lightbulb-fill me-1"></i>Bật Đèn LED (${formatShortDuration(state.lightDuration)})`;
            } else {
                DOM.btnStart.innerHTML = `<i class="bi bi-droplet-fill me-1"></i>Bắt đầu tưới (${formatShortDuration(state.duration)})`;
            }
        }
        if (DOM.btnStop) {
            DOM.btnStop.style.display = "";
            if (state.relay === 3) {
                const ledOn = isNodeLedOn(node, card);
                DOM.btnStop.disabled = state.busy || !ledOn;
                DOM.btnStop.innerHTML = `<i class="bi bi-power me-1"></i>Tắt Đèn`;
            } else {
                const pumpOn = isNodePumpActive(node, card);
                DOM.btnStop.disabled = state.busy || !pumpOn;
                DOM.btnStop.innerHTML = `<i class="bi bi-x-octagon-fill me-1"></i>Tắt Tưới`;
            }
        }
    }

    function renderModalSession() {
        const node = state.active;
        if (!node) return;
        const card = getCard(node.nodeId);
        const key = deviceKey(node.gardenId, node.deviceCode);
        const left = remaining(key);
        const hasTimer = left > 0;
        const pumpActive = isNodePumpActive(node, card);

        updateIrrigationBadge(pumpActive, left);
        if (DOM.progress) DOM.progress.style.display = hasTimer ? "" : "none";
        if (hasTimer) {
            if (DOM.countdown) DOM.countdown.textContent = formatClock(left);
            const total = state.sessions[key]?.total || left;
            if (DOM.progressBar) DOM.progressBar.style.width = `${Math.max(0, Math.min(100, (left / total) * 100))}%`;
        }
        renderFooterButtons();
    }

    function openModal(button) {
        state.active = {
            nodeId: button.dataset.nodeId,
            deviceCode: button.dataset.deviceCode,
            gardenId: Number(button.dataset.gardenId),
            parcelName: button.dataset.parcelName || "Chưa gắn lô",
            holdReason: button.dataset.holdReason || ""
        };
        state.busy = false;
        state.relay = 1;
        if (DOM.tabIrrigation) bootstrap.Tab.getOrCreateInstance(DOM.tabIrrigation)?.show();
        if (DOM.holdConfirm) DOM.holdConfirm.checked = false;
        renderHold();

        if (DOM.subtitle) DOM.subtitle.textContent = `Mã thiết bị: ${state.active.deviceCode} • ${state.active.parcelName}`;
        // FarmManager không có công tắc "Cho phép bật tưới thủ công" như Farmer, nên không hiện khóa an toàn.
        DOM.safetyAlert?.classList.add("d-none");

        fillReferences();
        syncLightThresholdUi(state.active, getCard(state.active.nodeId), true);
        syncDuration(10, "min");
        syncLightDuration(30, "sec");
        renderModalSession();
        bootstrap.Modal.getOrCreateInstance(modalEl).show();
    }

    // ---------- Card state ----------
    function renderCards() {
        root.querySelectorAll("[data-node-card]").forEach(card => {
            const key = deviceKey(card.dataset.gardenId, card.dataset.deviceCode);
            const left = remaining(key);
            const isActive = left > 0 || card.dataset.pumpStatus === "ON";
            const chip = card.querySelector("[data-irrigation-chip]");
            const button = card.querySelector("[data-irrigation-open]");
            card.classList.toggle("is-irrigating", isActive);
            if (chip) {
                chip.classList.toggle("d-none", !isActive);
                const label = chip.querySelector("span");
                if (label) label.textContent = left > 0 ? `Đang tưới ${formatClock(left)}` : (isActive ? "Đang tưới" : "");
            }
            if (button) {
                const label = button.querySelector("span");
                if (label) label.textContent = isActive ? "Đang tưới" : "Điều khiển thiết bị";
            }
        });
    }

    function tick() {
        let changed = false;
        for (const key of Object.keys(state.sessions)) {
            if (remaining(key) <= 0) {
                delete state.sessions[key];
                changed = true;
            }
        }
        if (changed) saveSessions();
        renderCards();
        if (modalEl.classList.contains("show")) renderModalSession();
    }

    // ---------- Commands ----------
    async function sendCommand(action, durationSec, relayId = state.relay) {
        const node = state.active;
        const headers = { "Content-Type": "application/json" };
        if (token) headers.RequestVerificationToken = token;
        if (globalThis.crypto?.randomUUID) headers["Idempotency-Key"] = crypto.randomUUID();

        const confirmHold = relayId === 1 && action === "ON" && Boolean(node.holdReason) && Boolean(DOM.holdConfirm?.checked);
        let response;
        try {
            response = await fetch(confirmHold ? `${sendUrl}?confirmHold=true` : sendUrl, {
                method: "POST",
                credentials: "same-origin",
                headers,
                body: JSON.stringify({
                    gardenId: node.gardenId,
                    deviceId: node.deviceCode,
                    relayId,
                    action,
                    durationSec: action === "ON" ? durationSec : 1
                })
            });
        } catch {
            throw new Error("Chưa rõ kết quả gửi lệnh. Không tự gửi lại; hãy kiểm tra trạng thái thiết bị.");
        }

        let body = null;
        try { body = await response.json(); } catch { /* empty body */ }
        if (response.redirected || !response.ok) {
            if (response.status === 401 || response.status === 403) {
                throw new Error(body?.message || "Bạn không có quyền điều khiển thiết bị trong vườn này.");
            }
            if (response.status === 409 && body?.requiresHoldConfirmation) {
                // Lô vừa bị khóa sau khi trang được tải: hiện thông báo để quản lý xác nhận.
                node.holdReason = body.message || "Lô đang tạm dừng tưới để phòng bệnh.";
                renderHold();
                throw new Error(node.holdReason);
            }
            if (response.status === 409) {
                throw new Error(body?.message || "Thiết bị đang có lệnh chờ xử lý hoặc phiên tưới trước chưa kết thúc.");
            }
            throw new Error(body?.message || "Không thể gửi lệnh điều khiển.");
        }
        return body;
    }

    async function start() {
        const node = state.active;
        if (!node || state.busy) return;
        const card = getCard(node.nodeId);
        const swMode = getActiveSwitchMode(node, card);
        if (swMode === "OFF" || swMode === "MANUAL") {
            toast(`Công tắc tủ điện đang ở nấc ${swMode === "OFF" ? "TẮT" : "THỦ CÔNG"} — hãy chuyển sang TỰ ĐỘNG để điều khiển từ xa.`, "warning");
            return;
        }
        const relayId = state.relay;
        if (relayId === 3 && isNodeLedOn(node, card)) {
            toast("Đèn LED hiện đang BẬT trên thiết bị — không thể bật thủ công thêm.", "warning");
            renderFooterButtons();
            return;
        }
        const duration = relayId === 3 ? state.lightDuration : state.duration;
        state.busy = true;
        if (DOM.btnStart) {
            DOM.btnStart.disabled = true;
            DOM.btnStart.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Đang phát lệnh...';
        }
        try {
            await sendCommand("ON", duration, relayId);
            const activeCard = getCard(node.nodeId);
            if (relayId === 3) {
                if (activeCard) activeCard.dataset.lightStatus = "ON";
                updateLightUi(true, readInteger(`live-light-${node.nodeId}`), activeCard);
                toast(`Đã gửi lệnh bật đèn LED cho ${node.deviceCode} (${formatDurationLabel(duration)}).`, "success");
            } else {
                state.sessions[deviceKey(node.gardenId, node.deviceCode)] = { deadline: Date.now() + duration * 1000, total: duration };
                saveSessions();
                if (activeCard) activeCard.dataset.pumpStatus = "ON";
                tick();
                toast(`Đã gửi lệnh bật tưới cho ${node.deviceCode} (${formatDurationLabel(duration)}).`, "success");
            }
            bootstrap.Modal.getInstance(modalEl)?.hide();
        } catch (error) {
            toast(error.message, "danger");
        } finally {
            state.busy = false;
            renderFooterButtons();
        }
    }

    async function stop() {
        const node = state.active;
        if (!node || !DOM.btnStop || state.busy) return;
        const relayId = state.relay;
        state.busy = true;
        DOM.btnStop.disabled = true;
        DOM.btnStop.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Đang ngắt...';
        try {
            await sendCommand("OFF", 1, relayId);
            const card = getCard(node.nodeId);
            if (relayId === 3) {
                if (card) card.dataset.lightStatus = "OFF";
                updateLightUi(false, readInteger(`live-light-${node.nodeId}`), card);
                toast(`Đã gửi lệnh tắt đèn LED cho ${node.deviceCode}.`, "info");
            } else {
                delete state.sessions[deviceKey(node.gardenId, node.deviceCode)];
                saveSessions();
                if (card) card.dataset.pumpStatus = "OFF";
                tick();
                toast(`Đã gửi lệnh tắt tưới cho ${node.deviceCode}.`, "info");
            }
            bootstrap.Modal.getInstance(modalEl)?.hide();
        } catch (error) {
            toast(error.message, "danger");
        } finally {
            state.busy = false;
            renderFooterButtons();
        }
    }

    async function saveLightThreshold() {
        const node = state.active;
        if (!node || !DOM.btnSaveLightThreshold || state.busy) return;

        const low = parseFloat(DOM.inputLuxLow?.value);
        const high = parseFloat(DOM.inputLuxHigh?.value);
        if (!Number.isFinite(low) || !Number.isFinite(high) || low < 10 || high > 100000 || low >= high) {
            toast("Ngưỡng không hợp lệ (Ngưỡng bật phải nhỏ hơn ngưỡng tắt, từ 10 - 100.000 lx)!", "warning");
            return;
        }

        state.busy = true;
        DOM.btnSaveLightThreshold.disabled = true;
        DOM.btnSaveLightThreshold.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Đang đồng bộ...';

        try {
            const headers = { "Content-Type": "application/json" };
            if (token) headers.RequestVerificationToken = token;
            const response = await fetch(lightThresholdUrl, {
                method: "POST",
                credentials: "same-origin",
                headers,
                body: JSON.stringify({
                    gardenId: node.gardenId,
                    deviceId: node.deviceCode,
                    lowThreshold: low,
                    highThreshold: high,
                    isAutoLightEnabled: true
                })
            });

            let body = null;
            try { body = await response.json(); } catch { /* empty body */ }
            if (response.redirected || !response.ok) {
                throw new Error(body?.message || "Không thể đồng bộ cấu hình ngưỡng ánh sáng.");
            }

            const card = getCard(node.nodeId);
            if (card) {
                card.dataset.lightLow = String(low);
                card.dataset.lightHigh = String(high);
                card.dataset.autoLight = "1";
            }
            syncLightThresholdUi(node, card, true);
            fillReferences();
            toast(body?.message || `Đã lưu và đồng bộ ngưỡng ánh sáng (< ${low} lx, >= ${high} lx) xuống ESP32!`, "success");
        } catch (error) {
            toast(error.message, "danger");
        } finally {
            state.busy = false;
            DOM.btnSaveLightThreshold.disabled = false;
            DOM.btnSaveLightThreshold.innerHTML = '<i class="bi bi-cloud-arrow-up-fill" aria-hidden="true"></i><span>Lưu &amp; Đồng bộ xuống ESP32</span>';
        }
    }

    // ---------- Events ----------
    root.addEventListener("click", event => {
        const button = event.target.closest("[data-irrigation-open]");
        if (!button) return;
        event.preventDefault();
        event.stopPropagation();
        openModal(button);
    });

    DOM.tabIrrigation?.addEventListener("shown.bs.tab", () => {
        state.relay = 1;
        renderModalSession();
    });
    DOM.tabLight?.addEventListener("shown.bs.tab", () => {
        state.relay = 3;
        renderFooterButtons();
    });

    DOM.presets.forEach(btn => btn.addEventListener("click", () => syncDuration(btn.dataset.val, btn.dataset.unit)));
    DOM.holdConfirm?.addEventListener("change", renderFooterButtons);
    DOM.customInput?.addEventListener("input", () => syncDuration(DOM.customInput.value, state.unit));
    DOM.unitMenu?.addEventListener("click", event => {
        const btn = event.target.closest(".btn-unit-choice");
        if (btn) syncDuration(DOM.customInput?.value || 10, btn.dataset.unit);
    });

    DOM.lightPresets.forEach(btn => btn.addEventListener("click", () => syncLightDuration(btn.dataset.val, btn.dataset.unit)));
    DOM.customLightInput?.addEventListener("input", () => syncLightDuration(DOM.customLightInput.value, state.lightUnit));
    DOM.lightUnitMenu?.addEventListener("click", event => {
        const btn = event.target.closest(".btn-light-unit-choice");
        if (btn) syncLightDuration(DOM.customLightInput?.value || 30, btn.dataset.unit);
    });
    DOM.btnSaveLightThreshold?.addEventListener("click", () => void saveLightThreshold());

    DOM.btnStart?.addEventListener("click", () => void start());
    DOM.btnStop?.addEventListener("click", () => void stop());
    modalEl.addEventListener("hidden.bs.modal", () => { state.active = null; });

    root.addEventListener("igms:telemetry", event => {
        const detail = event.detail || {};
        const key = deviceKey(detail.gardenId, detail.deviceCode);
        const pumpUpper = detail.pumpStatus != null ? String(detail.pumpStatus).toUpperCase() : null;
        if (pumpUpper === "ON" || pumpUpper === "BẬT" || pumpUpper === "ĐANG TƯỚI") {
            const card = getCard(detail.nodeId);
            if (card) card.dataset.pumpStatus = "ON";
            if (remaining(key) <= 0 && Number(detail.durationSec) > 0) {
                const dur = Number(detail.durationSec);
                state.sessions[key] = { deadline: Date.now() + dur * 1000, total: dur };
                saveSessions();
            }
        } else if (pumpUpper === "OFF" || pumpUpper === "TẮT") {
            const card = getCard(detail.nodeId);
            if (card) card.dataset.pumpStatus = "OFF";
            if (state.sessions[key]) {
                delete state.sessions[key];
                saveSessions();
            }
        }

        renderCards();
        if (state.active && String(state.active.nodeId) === String(detail.nodeId) && modalEl.classList.contains("show")) {
            fillReferences();
            renderModalSession();
        }
    });

    // Cập nhật số tham chiếu trong modal khi telemetry trực tiếp đổi giá trị trên thẻ.
    const observer = new MutationObserver(() => {
        if (state.active && modalEl.classList.contains("show")) fillReferences();
    });
    root.querySelectorAll("[id^='live-soil-'], [id^='live-temp-'], [id^='live-light-']").forEach(el =>
        observer.observe(el, { childList: true, characterData: true, subtree: true }));

    tick();
    setInterval(tick, 1000);
})();
