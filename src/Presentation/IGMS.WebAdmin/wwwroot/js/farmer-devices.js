(() => {
    const root = document.getElementById('farmer-devices');
    const grid = document.getElementById('devices-grid');
    const status = document.getElementById('devices-status');
    const refresh = document.getElementById('reload-devices');
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    let pendingCommands = 0;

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
            (device.lastReadingAt ? 'Lần đo cuối ' + new Date(device.lastReadingAt).toLocaleString('vi-VN') : 'Chưa có số đo');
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
        for (const [action, label, style] of [['ON', 'Bật tưới', 'igms-btn-primary'], ['OFF', 'Tắt tưới', 'igms-btn-secondary']]) {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn ' + style;
            button.textContent = label;
            button.disabled = !active;
            button.addEventListener('click', async () => {
                if (button.disabled) return;
                pendingCommands++;
                refresh.disabled = true;
                button.disabled = true;
                button.textContent = 'Đang gửi…';
                try {
                    const response = await fetch(root.dataset.commandUrl, {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json', RequestVerificationToken: token },
                        body: JSON.stringify({ deviceId: device.deviceCode, relayId: 1, action, durationSec: action === 'ON' ? 900 : 1 })
                    });
                    if (response.redirected || !response.ok) {
                        throw new Error(response.status === 409 ? 'Thiết bị đang có lệnh chờ xử lý.' : 'Không thể gửi lệnh điều khiển.');
                    }
                    window.igmsNotify('Đã gửi lệnh ' + label.toLowerCase() + ' đến ' + device.deviceCode + '. Đang chờ thiết bị phản hồi.');
                } catch (error) {
                    window.igmsNotify(error.message || 'Không thể gửi lệnh điều khiển.', true);
                } finally {
                    pendingCommands--;
                    refresh.disabled = pendingCommands > 0;
                    button.disabled = false;
                    button.textContent = label;
                }
            });
            actions.append(button);
        }
        card.append(title, meta, reading, availability, actions);
        column.append(card);
        return column;
    }
    async function load() {
        refresh.disabled = true;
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
        } finally {
            refresh.disabled = false;
        }
    }
    refresh.addEventListener('click', load);
    void load();
})();
