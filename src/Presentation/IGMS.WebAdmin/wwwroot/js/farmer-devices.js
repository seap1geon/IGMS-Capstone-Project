(() => {
    const root = document.getElementById('farmer-devices');
    const grid = document.getElementById('devices-grid');
    const status = document.getElementById('devices-status');
    const refresh = document.getElementById('reload-devices');
    const manual = document.getElementById('manual-irrigation');
    const emergency = document.getElementById('emergency-irrigation');
    const confirmation = document.getElementById('emergency-irrigation-dialog');
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    let controls = [];
    let busy = false;

    function remaining(control) {
        return Math.max(0, Math.ceil((control.deadline - Date.now()) / 1000));
    }

    function updateControls() {
        refresh.disabled = busy;
        manual.disabled = busy;
        emergency.disabled = busy || !controls.some(control => control.active && remaining(control) > 0);
        for (const control of controls) {
            const seconds = remaining(control);
            control.on.disabled = busy || !control.active || !manual.checked || seconds > 0;
            control.off.disabled = busy || !control.active;

            if (control.active) {
                if (seconds > 0) {
                    const min = Math.floor(seconds / 60);
                    const sec = String(seconds % 60).padStart(2, '0');
                    control.availability.textContent = `Đang tưới sương · Còn ${min}:${sec}`;
                    if (control.progressContainer) {
                        control.progressContainer.style.display = '';
                        control.countdownVal.textContent = `${min}:${sec}`;
                        const pct = Math.min(100, Math.max(2, Math.round((seconds / 900) * 100)));
                        control.progressBar.style.width = `${pct}%`;
                    }
                    if (control.irrigationBadge) {
                        control.irrigationBadge.style.display = '';
                    }
                } else {
                    control.availability.textContent = 'Van tưới · Relay 1';
                    if (control.progressContainer) {
                        control.progressContainer.style.display = 'none';
                    }
                    if (control.irrigationBadge) {
                        control.irrigationBadge.style.display = 'none';
                    }
                }
            }
        }
    }

    async function sendCommand(deviceCode, action) {
        const response = await fetch(root.dataset.commandUrl, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', RequestVerificationToken: token },
            body: JSON.stringify({ deviceId: deviceCode, relayId: 1, action, durationSec: action === 'ON' ? 900 : 1 })
        });
        if (response.redirected || !response.ok) {
            throw new Error(response.status === 409 ? 'Thiết bị đang có lệnh chờ xử lý.' : 'Không thể gửi lệnh điều khiển.');
        }
    }

    function renderSkeleton() {
        grid.replaceChildren();
        for (let i = 0; i < 3; i++) {
            const col = document.createElement('div');
            col.className = 'col-md-6 col-xl-4';
            col.innerHTML = `
                <div class="farmer-device-card card rounded-4 border h-100 p-3 p-md-4 skeleton-card shadow-sm">
                    <div class="d-flex justify-content-between align-items-start mb-2">
                        <div class="skeleton skeleton-title" style="width: 50%;"></div>
                        <div class="skeleton" style="width: 4rem; height: 1.35rem; border-radius: 1rem;"></div>
                    </div>
                    <div class="skeleton skeleton-text" style="width: 70%;"></div>
                    <div class="row g-2 my-3">
                        <div class="col-6"><div class="skeleton" style="height: 4rem; width: 100%; border-radius: 0.75rem;"></div></div>
                        <div class="col-6"><div class="skeleton" style="height: 4rem; width: 100%; border-radius: 0.75rem;"></div></div>
                    </div>
                    <div class="skeleton skeleton-text mb-3" style="width: 40%;"></div>
                    <div class="d-flex gap-2 mt-auto">
                        <div class="skeleton skeleton-btn flex-fill"></div>
                        <div class="skeleton skeleton-btn flex-fill"></div>
                    </div>
                </div>
            `;
            grid.append(col);
        }
    }

    function renderDevice(device) {
        const column = document.createElement('div');
        column.className = 'col-md-6 col-xl-4';
        const card = document.createElement('article');
        card.className = 'farmer-device-card card rounded-4 border h-100 p-3 p-md-4 shadow-sm transition-all';
        
        const isCurrentlyIrrigating = device.isIrrigating && device.remainingDurationSec > 0;
        const active = device.status === 'Active';

        // Header: Title & Badges
        const header = document.createElement('div');
        header.className = 'd-flex justify-content-between align-items-start gap-2 mb-1';
        
        const title = document.createElement('h2');
        title.className = 'h6 fw-bold text-break mb-0 d-flex align-items-center gap-2';
        title.innerHTML = `<i class="bi bi-cpu text-success" aria-hidden="true"></i><span>${device.deviceCode}</span>`;

        const badgesContainer = document.createElement('div');
        badgesContainer.className = 'd-flex gap-1 align-items-center flex-wrap justify-content-end';

        const irrigationBadge = document.createElement('span');
        irrigationBadge.className = 'badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2 py-1 pulse';
        irrigationBadge.innerHTML = `<i class="bi bi-droplet-fill me-1" aria-hidden="true"></i>Đang tưới`;
        irrigationBadge.style.display = isCurrentlyIrrigating ? '' : 'none';

        const statusBadge = document.createElement('span');
        statusBadge.className = 'badge rounded-pill px-2 py-1 small ' + (active ? 'bg-light text-secondary border' : 'bg-danger-subtle text-danger border border-danger-subtle');
        statusBadge.textContent = active ? (device.deviceType || 'ESP32 Node') : 'Không hoạt động';

        badgesContainer.append(irrigationBadge, statusBadge);
        header.append(title, badgesContainer);

        // Meta info
        const meta = document.createElement('p');
        meta.className = 'text-muted small mb-3';
        meta.innerHTML = `<i class="bi bi-clock-history me-1" aria-hidden="true"></i>` +
            (device.lastReadingAt ? 'Đo lúc ' + new Date(device.lastReadingAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' }) : 'Chưa có số đo mới');

        // Telemetry Readings Grid
        const reading = document.createElement('div');
        reading.className = 'row g-2 mb-3';
        const metrics = [
            { label: 'Độ ẩm đất', value: device.soilMoisture, unit: '%', icon: 'bi-moisture', color: 'text-success' },
            { label: 'Nhiệt độ', value: device.airTemperature, unit: '°C', icon: 'bi-thermometer-half', color: 'text-warning' }
        ];
        for (const m of metrics) {
            const col = document.createElement('div');
            col.className = 'col-6';
            col.innerHTML = `
                <div class="p-2 px-3 rounded-3 bg-light border text-center">
                    <small class="text-muted d-block" style="font-size: 0.75rem;">
                        <i class="bi ${m.icon} ${m.color} me-1" aria-hidden="true"></i>${m.label}
                    </small>
                    <span class="fs-5 fw-bold text-dark">${m.value == null ? '—' : m.value.toFixed(1)}</span>
                    <small class="text-secondary fw-semibold">${m.unit}</small>
                </div>
            `;
            reading.append(col);
        }

        // Irrigation Progress Countdown
        const progressContainer = document.createElement('div');
        progressContainer.className = 'irrigation-progress-container mb-3';
        progressContainer.style.display = isCurrentlyIrrigating ? '' : 'none';
        progressContainer.innerHTML = `
            <div class="d-flex justify-content-between small text-muted mb-1">
                <span><i class="bi bi-stopwatch text-success me-1" aria-hidden="true"></i>Thời gian tưới còn lại</span>
                <span class="countdown-val fw-bold text-success font-monospace">--:--</span>
            </div>
            <div class="progress rounded-pill bg-success-subtle overflow-hidden" style="height: 6px;">
                <div class="progress-bar progress-bar-striped progress-bar-animated bg-success" role="progressbar" style="width: 100%;"></div>
            </div>
        `;
        const countdownVal = progressContainer.querySelector('.countdown-val');
        const progressBar = progressContainer.querySelector('.progress-bar');

        // Status text
        const availability = document.createElement('p');
        availability.className = 'text-muted small mb-2';
        availability.textContent = active ? 'Van tưới · Relay 1' : device.status === 'Disabled' ? 'Thiết bị đã ngừng sử dụng' : 'Thiết bị chưa sẵn sàng nhận lệnh';

        // Actions
        const actions = document.createElement('div');
        actions.className = 'd-flex gap-2 flex-wrap mt-auto pt-2 border-top';

        const control = {
            code: device.deviceCode, availability, active,
            deadline: device.isIrrigating ? Date.now() + device.remainingDurationSec * 1000 : 0,
            progressContainer, countdownVal, progressBar, irrigationBadge
        };

        const buttonsConfig = [
            { action: 'ON', label: 'Bật tưới', icon: 'bi-droplet-fill', style: 'igms-btn-primary' },
            { action: 'OFF', label: 'Tắt tưới', icon: 'bi-x-circle-fill', style: 'igms-btn-secondary' }
        ];

        for (const cfg of buttonsConfig) {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = `btn ${cfg.style} flex-fill py-2 d-inline-flex align-items-center justify-content-center gap-1`;
            button.innerHTML = `<i class="bi ${cfg.icon}" aria-hidden="true"></i><span>${cfg.label}</span>`;
            
            if (cfg.action === 'ON') control.on = button;
            else control.off = button;

            button.addEventListener('click', async () => {
                if (busy || button.disabled) return;
                busy = true;
                updateControls();
                button.innerHTML = `<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span><span>Đang gửi…</span>`;
                try {
                    await sendCommand(device.deviceCode, cfg.action);
                    window.igmsToast(`Đã gửi lệnh ${cfg.label.toLowerCase()} đến ${device.deviceCode}. Đang chờ thiết bị phản hồi.`, 'success');
                    await load();
                } catch (error) {
                    window.igmsToast(error.message || 'Không thể gửi lệnh điều khiển.', 'danger');
                } finally {
                    button.innerHTML = `<i class="bi ${cfg.icon}" aria-hidden="true"></i><span>${cfg.label}</span>`;
                    busy = false;
                    updateControls();
                }
            });
            actions.append(button);
        }

        card.append(header, meta, reading, progressContainer, availability, actions);
        column.append(card);
        controls.push(control);
        return column;
    }

    async function load() {
        controls = [];
        updateControls();
        status.innerHTML = `<i class="bi bi-arrow-repeat me-1" aria-hidden="true"></i>Đang tải dữ liệu thiết bị…`;
        renderSkeleton();

        try {
            const response = await fetch(root.dataset.devicesUrl);
            if (response.redirected || !response.ok) throw new Error();
            const data = await response.json();
            
            grid.replaceChildren();
            if (data.devices.length === 0) {
                const empty = document.createElement('div');
                empty.className = 'col-12';
                empty.innerHTML = `
                    <div class="igms-empty-state shadow-sm">
                        <i class="bi bi-cpu igms-empty-icon d-block" aria-hidden="true"></i>
                        <h3 class="h5 fw-bold text-dark mb-1">Vườn này chưa có thiết bị IoT nào</h3>
                        <p class="text-muted small mb-0">Các node cảm biến ESP32 sau khi đăng ký và kích hoạt sẽ xuất hiện tại đây.</p>
                    </div>
                `;
                grid.append(empty);
                status.textContent = 'Vườn này chưa có thiết bị.';
            } else {
                for (const device of data.devices) grid.append(renderDevice(device));
                status.innerHTML = `<i class="bi bi-check2-circle text-success me-1" aria-hidden="true"></i><span>Đã tải ${data.devices.length} thiết bị trong vườn.</span>`;
            }
        } catch {
            grid.replaceChildren();
            const errorBox = document.createElement('div');
            errorBox.className = 'col-12';
            errorBox.innerHTML = `
                <div class="igms-empty-state shadow-sm border-danger-subtle">
                    <i class="bi bi-wifi-off igms-empty-icon text-danger d-block" aria-hidden="true"></i>
                    <h3 class="h5 fw-bold text-danger mb-1">Không thể tải danh sách thiết bị</h3>
                    <p class="text-muted small mb-3">Kết nối đến WebApi gián đoạn. Vui lòng kiểm tra lại dịch vụ hoặc thử lại.</p>
                    <button type="button" class="btn igms-btn-primary" id="retry-load-devices">
                        <i class="bi bi-arrow-clockwise me-1" aria-hidden="true"></i>Thử lại ngay
                    </button>
                </div>
            `;
            errorBox.querySelector('#retry-load-devices')?.addEventListener('click', refreshDevices);
            grid.append(errorBox);
            status.textContent = 'Lỗi kết nối. Không thể tải thiết bị.';
        }
    }

    async function refreshDevices() {
        if (busy) return;
        busy = true;
        await load();
        busy = false;
        updateControls();
    }

    manual.addEventListener('change', updateControls);
    emergency.addEventListener('click', () => confirmation.showModal());
    document.getElementById('confirm-emergency-irrigation').addEventListener('click', async () => {
        if (busy) return;
        const targets = controls.filter(control => control.active && remaining(control) > 0);
        confirmation.close();
        if (!targets.length) return;
        busy = true;
        updateControls();
        const results = await Promise.allSettled(targets.map(control => sendCommand(control.code, 'OFF')));
        const failed = targets.filter((_, index) => results[index].status === 'rejected').map(control => control.code);
        const sent = targets.length - failed.length;
        
        const message = `Đã gửi lệnh tắt tới ${sent}/${targets.length} thiết bị.` +
            (sent ? ' Đang chờ thiết bị phản hồi.' : '') +
            (failed.length ? ' Gửi thất bại: ' + failed.join(', ') + '.' : '');
        window.igmsToast(message, failed.length > 0 ? 'danger' : 'success');
        
        await load();
        busy = false;
        updateControls();
    });

    refresh.addEventListener('click', refreshDevices);
    setInterval(updateControls, 1000);
    void refreshDevices();
})();

