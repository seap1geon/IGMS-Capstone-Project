(() => {
    let running = false;
    const text = (id, value) => { const el = document.getElementById(id); if (el) el.textContent = value; };
    function showBrokerStatus(state, message) {
        const header = document.getElementById('global-mqtt-badge');
        if (header) {
            header.dataset.state = state;
            header.title = message;
            header.setAttribute('aria-label', message);
            header.querySelector('.topbar-mqtt-text').textContent = message;
        }
        const badge = document.getElementById('mqtt-status-badge');
        if (badge) {
            const tone = state === 'online' ? 'success' : state === 'offline' ? 'danger' : 'secondary';
            badge.className = 'badge rounded-pill border fw-medium px-3 py-2 bg-' + tone + '-subtle text-' + tone;
            badge.textContent = message;
        }
    }
    async function refresh() {
        if (running || document.hidden) return;
        running = true;
        try {
            const response = await fetch('/Dashboard/CheckMqttStatus', { signal: AbortSignal.timeout(5000), headers: { Accept: 'application/json' } });
            if (!response.ok) throw new Error('Không lấy được trạng thái MQTT');
            const data = await response.json();
            const online = data.status === 'Online';
            showBrokerStatus(online ? 'online' : 'offline', online ? 'MQTT: Truy cập được' : 'MQTT: Không kết nối');
            text('mqtt-host', data.host); text('mqtt-port', data.port);
            text('mqtt-latency', online ? `${data.latency} ms` : '—');
            text('mqtt-checked', `Kiểm tra lúc ${new Date().toLocaleTimeString('vi-VN')}`);
        } catch {
            showBrokerStatus('unknown', 'MQTT: Chưa xác định');
            text('mqtt-latency', '—'); text('mqtt-checked', 'Không lấy được trạng thái. Sẽ thử lại.');
        } finally { running = false; }
    }
    refresh(); setInterval(refresh, 15000); document.addEventListener('visibilitychange', refresh);
})();
