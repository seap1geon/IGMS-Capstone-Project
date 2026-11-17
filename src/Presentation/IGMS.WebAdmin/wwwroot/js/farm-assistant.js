(() => {
    document.querySelectorAll('[data-farm-assistant]').forEach(panel => {
        const form = panel.querySelector('form');
        const parcel = form.elements.namedItem('parcel');
        const alert = form.elements.namedItem('alert');
        const token = form.elements.namedItem('__RequestVerificationToken');
        const answer = panel.querySelector('[data-answer]');
        const buttons = Array.from(form.querySelectorAll('button'));
        let busy = false;

        async function json(url, options) {
            const response = await fetch(url, { cache: 'no-store', ...options });
            const data = await response.json().catch(() => null);
            if (response.ok && data) return data;
            const messages = {
                401: 'Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.',
                403: 'Bạn không có quyền sử dụng trợ lý.',
                404: 'Lô hoặc cảnh báo hiện không còn trong phạm vi của bạn.',
                429: 'Bạn đã gửi quá nhiều câu hỏi. Hãy thử lại sau.'
            };
            throw new Error(messages[response.status] || data?.message || 'Trợ lý tạm thời không truy cập được.');
        }

        function update() {
            for (const button of buttons) {
                button.disabled = busy || !parcel.value || (button.value !== 'summary' && !alert.value);
            }
        }

        async function loadAlerts() {
            alert.replaceChildren(new Option('Chọn cảnh báo', ''));
            alert.disabled = true;
            if (!parcel.value) return;
            const url = new URL(panel.dataset.alertsUrl, document.baseURI);
            url.searchParams.set('parcelId', parcel.value);
            const alerts = await json(url);
            for (const item of alerts) {
                const type = item.alertType === 'AirTemperatureHigh' ? 'Nhiệt độ cao' : 'Độ ẩm thấp';
                alert.add(new Option('#' + item.id + ' · ' + type + ' · ' + item.time, item.id));
            }
            alert.disabled = alerts.length === 0;
        }

        async function run(action) {
            busy = true;
            parcel.disabled = true;
            answer.textContent = 'Đang tải dữ liệu…';
            update();
            try {
                answer.textContent = '';
                await action();
            } catch (error) {
                answer.textContent = error.message;
            } finally {
                busy = false;
                parcel.disabled = !parcel.value;
                update();
            }
        }

        panel.addEventListener('toggle', () => {
            if (!panel.open || panel.dataset.loaded || busy) return;
            run(async () => {
                const parcels = await json(panel.dataset.parcelsUrl);
                parcel.replaceChildren(...parcels.map(item => new Option('#' + item.id + ' · ' + item.name, item.id)));
                if (panel.dataset.parcel && parcels.some(item => String(item.id) === panel.dataset.parcel))
                    parcel.value = panel.dataset.parcel;
                panel.dataset.loaded = 'true';
                if (parcels.length === 0) answer.textContent = 'Bạn hiện không có lô được cấp quyền.';
                await loadAlerts();
            });
        });
        parcel.addEventListener('change', () => run(loadAlerts));
        alert.addEventListener('change', update);
        form.addEventListener('submit', event => {
            event.preventDefault();
            if (busy || !event.submitter || event.submitter.disabled) return;
            const question = event.submitter.value;
            const body = { parcelId: Number(parcel.value), question, alertId: question === 'summary' ? null : alert.value };
            run(async () => {
                const result = await json(panel.dataset.askUrl, {
                    method: 'POST', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token.value },
                    body: JSON.stringify(body)
                });
                const title = document.createElement('strong');
                title.textContent = 'Lô #' + result.parcelId + ' · ' + result.parcelName;
                const list = document.createElement('ul');
                for (const evidence of result.evidence) {
                    const item = document.createElement('li');
                    item.textContent = evidence;
                    list.append(item);
                }
                const mode = document.createElement('p');
                mode.className = 'small text-muted mb-0';
                mode.textContent = {
                    ai: 'AI sắp xếp nhận định từ dữ liệu hệ thống.',
                    mock: 'Phản hồi AI giả lập trong môi trường QA.',
                    fallback: 'AI tạm thời gián đoạn. Đang hiển thị nhận định từ hệ thống.',
                    backend: 'Nhận định từ hệ thống.'
                }[result.mode] || '';
                answer.replaceChildren(title, list, mode);
            });
        });
    });
})();
