/**
 * IGMS · FarmManager · Điều khiển tưới thủ công trên trang Thiết bị IoT (FarmManager/Nodes).
 * Dùng chung giao diện modal với Farmer: Views/Shared/_ManualIrrigationModal.cshtml.
 * Lệnh gửi qua IrrigationController.Send (WebAPI api/irrigation/trigger, kiểm tra quyền theo vườn).
 */
(() => {
    "use strict";

    const root = document.getElementById("manager-nodes");
    const modalEl = document.getElementById("manualControlModal");
    if (!root || !modalEl || !window.bootstrap) return;

    const sendUrl = root.dataset.irrigationSendUrl;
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
        switchBadge: $("modal-switch-mode-badge"),
        presets: modalEl.querySelectorAll(".duration-preset-btn"),
        customInput: $("modal-custom-duration-input"),
        unitLabel: $("modal-unit-label"),
        unitMenu: $("modal-unit-menu"),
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
        active: null,          // { nodeId, deviceCode, gardenId, parcelName }
        duration: 600,
        unit: "min",
        busy: false,
        sessions: loadSessions() // deviceKey -> { deadline, total }
    };

    // ---------- Helpers ----------
    const deviceKey = (gardenId, deviceCode) => `${gardenId}|${deviceCode}`;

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
        const text = $(id)?.textContent?.trim().replace(",", ".");
        const value = Number(text);
        return text && Number.isFinite(value) ? value : null;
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

    function toast(message, type) {
        if (window.igmsToast) window.igmsToast(message, type, type === "danger" ? 4500 : 3500);
    }

    // ---------- Modal content ----------
    function fillReferences() {
        const node = state.active;
        if (!node) return;
        const soil = readNumber(`live-soil-${node.nodeId}`);
        const temp = readNumber(`live-temp-${node.nodeId}`);
        const soilState = soilAssessment(soil);
        const tempState = tempAssessment(temp);
        const card = root.querySelector(`[data-node-card="${node.nodeId}"]`);
        const seen = card?.dataset.lastSeen;

        if (DOM.refSoil) DOM.refSoil.textContent = soil != null ? `${soil.toFixed(1)}%` : "—%";
        if (DOM.refTemp) DOM.refTemp.textContent = temp != null ? `${temp.toFixed(1)}°C` : "—°C";
        if (DOM.refSoilBadge) {
            DOM.refSoilBadge.className = `badge rounded-pill d-block mt-1 small ${soilState.cls}`;
            DOM.refSoilBadge.textContent = soilState.text;
        }
        if (DOM.refTempBadge) {
            DOM.refTempBadge.className = `badge rounded-pill d-block mt-1 small ${tempState.cls}`;
            DOM.refTempBadge.textContent = tempState.text;
        }
        if (DOM.refTime) {
            const date = seen ? new Date(seen) : null;
            DOM.refTime.textContent = date && !Number.isNaN(date.getTime())
                ? `Đo lúc ${date.toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit", second: "2-digit" })}`
                : "Đo lúc Chưa có số đo";
        }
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
        renderStartButton();
    }

    /** Lô đang tạm dừng tưới để phòng bệnh: hiện thông báo, phải tích xác nhận mới bật được nút tưới. */
    function renderHold() {
        const reason = state.active?.holdReason || "";
        DOM.holdAlert?.classList.toggle("d-none", !reason);
        if (DOM.holdText) DOM.holdText.textContent = reason;
        if (!reason && DOM.holdConfirm) DOM.holdConfirm.checked = false;
    }

    function holdBlocksStart() {
        return Boolean(state.active?.holdReason) && !(DOM.holdConfirm?.checked);
    }

    function renderStartButton() {
        if (!DOM.btnStart) return;
        DOM.btnStart.disabled = state.busy || holdBlocksStart();
        DOM.btnStart.innerHTML = `<i class="bi bi-droplet-fill me-1"></i>Bắt đầu tưới (${formatShortDuration(state.duration)})`;
    }

    function renderModalSession() {
        const node = state.active;
        if (!node) return;
        const key = deviceKey(node.gardenId, node.deviceCode);
        const left = remaining(key);
        const running = left > 0;
        if (DOM.progress) DOM.progress.style.display = running ? "" : "none";
        if (DOM.btnStop) DOM.btnStop.style.display = running ? "" : "none";
        if (running) {
            if (DOM.countdown) DOM.countdown.textContent = formatClock(left);
            const total = state.sessions[key]?.total || left;
            if (DOM.progressBar) DOM.progressBar.style.width = `${Math.max(0, Math.min(100, (left / total) * 100))}%`;
        }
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
        if (DOM.holdConfirm) DOM.holdConfirm.checked = false;
        renderHold();

        if (DOM.subtitle) DOM.subtitle.textContent = `Mã thiết bị: ${state.active.deviceCode} • ${state.active.parcelName}`;
        // FarmManager không có công tắc "Cho phép bật tưới thủ công" như Farmer, nên không hiện khóa an toàn.
        DOM.safetyAlert?.classList.add("d-none");
        if (DOM.switchBadge) {
            DOM.switchBadge.className = "badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1 small";
            DOM.switchBadge.innerHTML = '<i class="bi bi-broadcast me-1"></i>Nấc AUTO (Cho phép từ xa)';
        }

        fillReferences();
        syncDuration(10, "min");
        renderModalSession();
        bootstrap.Modal.getOrCreateInstance(modalEl).show();
    }

    // ---------- Card state ----------
    function renderCards() {
        root.querySelectorAll("[data-node-card]").forEach(card => {
            const key = deviceKey(card.dataset.gardenId, card.dataset.deviceCode);
            const left = remaining(key);
            const chip = card.querySelector("[data-irrigation-chip]");
            const button = card.querySelector("[data-irrigation-open]");
            card.classList.toggle("is-irrigating", left > 0);
            if (chip) {
                chip.classList.toggle("d-none", left <= 0);
                const label = chip.querySelector("span");
                if (label) label.textContent = left > 0 ? `Đang tưới ${formatClock(left)}` : "";
            }
            if (button) {
                const label = button.querySelector("span");
                if (label) label.textContent = left > 0 ? "Đang tưới" : "Điều khiển tưới";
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
    async function sendCommand(action, durationSec) {
        const node = state.active;
        const headers = { "Content-Type": "application/json" };
        if (token) headers.RequestVerificationToken = token;
        if (globalThis.crypto?.randomUUID) headers["Idempotency-Key"] = crypto.randomUUID();

        const confirmHold = action === "ON" && Boolean(node.holdReason) && Boolean(DOM.holdConfirm?.checked);
        let response;
        try {
            response = await fetch(confirmHold ? `${sendUrl}?confirmHold=true` : sendUrl, {
                method: "POST",
                credentials: "same-origin",
                headers,
                body: JSON.stringify({
                    gardenId: node.gardenId,
                    deviceId: node.deviceCode,
                    relayId: 1,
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
        const duration = state.duration;
        state.busy = true;
        DOM.btnStart.disabled = true;
        DOM.btnStart.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Đang phát lệnh...';
        try {
            await sendCommand("ON", duration);
            state.sessions[deviceKey(node.gardenId, node.deviceCode)] = { deadline: Date.now() + duration * 1000, total: duration };
            saveSessions();
            tick();
            toast(`Đã gửi lệnh bật tưới cho ${node.deviceCode} (${formatDurationLabel(duration)}).`, "success");
            bootstrap.Modal.getInstance(modalEl)?.hide();
        } catch (error) {
            toast(error.message, "danger");
        } finally {
            state.busy = false;
            renderStartButton();
        }
    }

    async function stop() {
        const node = state.active;
        if (!node || !DOM.btnStop) return;
        DOM.btnStop.disabled = true;
        DOM.btnStop.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Đang ngắt...';
        try {
            await sendCommand("OFF", 1);
            delete state.sessions[deviceKey(node.gardenId, node.deviceCode)];
            saveSessions();
            tick();
            toast(`Đã gửi lệnh tắt tưới cho ${node.deviceCode}.`, "info");
            bootstrap.Modal.getInstance(modalEl)?.hide();
        } catch (error) {
            toast(error.message, "danger");
        } finally {
            DOM.btnStop.disabled = false;
            DOM.btnStop.innerHTML = '<i class="bi bi-x-octagon-fill me-1"></i>Dừng tưới';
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

    DOM.presets.forEach(btn => btn.addEventListener("click", () => syncDuration(btn.dataset.val, btn.dataset.unit)));
    DOM.holdConfirm?.addEventListener("change", renderStartButton);
    DOM.customInput?.addEventListener("input", () => syncDuration(DOM.customInput.value, state.unit));
    DOM.unitMenu?.addEventListener("click", event => {
        const btn = event.target.closest(".btn-unit-choice");
        if (btn) syncDuration(DOM.customInput?.value || 10, btn.dataset.unit);
    });
    DOM.btnStart?.addEventListener("click", () => void start());
    DOM.btnStop?.addEventListener("click", () => void stop());
    modalEl.addEventListener("hidden.bs.modal", () => { state.active = null; });

    // Cập nhật số tham chiếu trong modal khi telemetry trực tiếp đổi giá trị trên thẻ.
    const observer = new MutationObserver(() => {
        if (state.active && modalEl.classList.contains("show")) fillReferences();
    });
    root.querySelectorAll("[id^='live-soil-'], [id^='live-temp-']").forEach(el =>
        observer.observe(el, { childList: true, characterData: true, subtree: true }));

    tick();
    setInterval(tick, 1000);
})();
