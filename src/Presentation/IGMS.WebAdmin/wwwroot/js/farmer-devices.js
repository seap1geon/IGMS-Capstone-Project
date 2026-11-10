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
                control.availability.textContent = seconds > 0
                    ? 'Thời gian tưới ước tính còn ' + Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0')
                    : 'Van tưới · Relay 1';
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

    function renderDevice(device) {
        const column = document.createElement('div');
        column.className = 'col-md-6 col-xl-4';
        const card = document.createElement('article');
        card.className = 'farmer-device-card card rounded-4 border h-100 p-3 p-md-4';
        const title = document.createElement('h2');
        title.className = 'h6 fw-bold text-break mb-2';
        title.textContent = device.deviceCode;
        const meta = document.createElement('p');
        meta.className = 'text-muted small mb-2';
        meta.textContent = (device.deviceType || 'Thiết bị') + ' · ' +
            (device.lastReadingAt ? 'Lần đo cuối ' + new Date(device.lastReadingAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' }) : 'Chưa có số đo');
        const reading = document.createElement('dl');
        reading.className = 'farmer-device-readings';
        for (const [label, value, unit] of [
            ['Độ ẩm đất', device.soilMoisture, '%'],
            ['Nhiệt độ', device.airTemperature, ' °C']
        ]) {
            const metric = document.createElement('div');
            const term = document.createElement('dt');
            const detail = document.createElement('dd');
            term.textContent = label;
            detail.textContent = value == null ? '—' : value.toFixed(1) + unit;
            metric.append(term, detail);
            reading.append(metric);
        }
        const availability = document.createElement('p');
        availability.className = 'text-muted small';
        const active = device.status === 'Active';
        availability.textContent = active ? 'Van tưới · Relay 1' : device.status === 'Disabled' ? 'Thiết bị đã ngừng sử dụng' : 'Thiết bị chưa sẵn sàng nhận lệnh';
        const actions = document.createElement('div');
        actions.className = 'd-flex gap-2 flex-wrap mt-auto';
        const control = {
            code: device.deviceCode, availability, active,
            deadline: device.isIrrigating ? Date.now() + device.remainingDurationSec * 1000 : 0
        };
        for (const [action, label, style] of [['ON', 'Bật tưới', 'igms-btn-primary'], ['OFF', 'Tắt tưới', 'igms-btn-secondary']]) {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn ' + style;
            button.textContent = label;
            if (action === 'ON') control.on = button;
            else control.off = button;
            button.addEventListener('click', async () => {
                if (busy || button.disabled) return;
                busy = true;
                updateControls();
                button.textContent = 'Đang gửi…';
                try {
                    await sendCommand(device.deviceCode, action);
                    window.igmsNotify('Đã gửi lệnh ' + label.toLowerCase() + ' đến ' + device.deviceCode + '. Đang chờ thiết bị phản hồi.');
                    await load();
                } catch (error) {
                    window.igmsNotify(error.message || 'Không thể gửi lệnh điều khiển.', true);
                } finally {
                    button.textContent = label;
                    busy = false;
                    updateControls();
                }
            });
            actions.append(button);
        }
        card.append(title, meta, reading, availability, actions);
        column.append(card);
        controls.push(control);
        return column;
    }
    async function load() {
        controls = [];
        updateControls();
        status.textContent = 'Đang tải thiết bị…';
        grid.replaceChildren();
        try {
            const response = await fetch(root.dataset.devicesUrl);
            if (response.redirected || !response.ok) throw new Error();
            const data = await response.json();
            for (const device of data.devices) grid.append(renderDevice(device));
            status.textContent = data.devices.length ? data.devices.length + ' thiết bị trong vườn' : 'Vườn này chưa có thiết bị.';
        } catch {
            status.textContent = 'Không thể tải danh sách thiết bị. Chọn Làm mới để thử lại.';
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
        window.igmsNotify(
            'Đã gửi lệnh tắt tới ' + sent + '/' + targets.length + ' thiết bị.' +
            (sent ? ' Đang chờ thiết bị phản hồi.' : '') +
            (failed.length ? ' Gửi thất bại: ' + failed.join(', ') + '.' : ''),
            failed.length > 0
        );
        await load();
        busy = false;
        updateControls();
    });
    refresh.addEventListener('click', refreshDevices);
    setInterval(updateControls, 1000);
    void refreshDevices();
})();
