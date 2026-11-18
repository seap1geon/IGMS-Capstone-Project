(() => {
    document.querySelectorAll('[data-farm-assistant]').forEach(panel => {
        const form = panel.querySelector('form');
        const parcel = form.elements.namedItem('parcel');
        const alert = form.elements.namedItem('alert');
        const input = form.elements.namedItem('question');
        const token = form.elements.namedItem('__RequestVerificationToken');
        const status = panel.querySelector('[data-answer]');
        const context = panel.querySelector('[data-context]');
        const conversation = panel.querySelector('[data-conversation]');
        const suggestions = [...form.querySelectorAll('[data-question]')];
        const send = form.querySelector('button[type="submit"]');
        let busy = false;
        let loaded = false;
        let pendingAlert = null;

        async function json(url, options) {
            const response = await fetch(url, { cache: 'no-store', ...options });
            const data = await response.json().catch(() => null);
            if (response.ok && data !== null) return data;
            const messages = {
                401: 'Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.',
                403: 'Bạn không có quyền sử dụng trợ lý.',
                404: 'Lô hoặc cảnh báo hiện không còn trong phạm vi của bạn.',
                429: 'Bạn đã gửi quá nhiều câu hỏi. Hãy thử lại sau.'
            };
            throw new Error(messages[response.status] || data?.message || 'Trợ lý tạm thời không truy cập được.');
        }

        function update() {
            const unavailable = busy || !parcel.value;
            parcel.disabled = unavailable;
            alert.disabled = unavailable || alert.options.length < 2;
            input.disabled = unavailable;
            send.disabled = unavailable || !input.value.trim();
            for (const button of suggestions) {
                button.disabled = unavailable || (button.dataset.question !== 'summary' && !alert.value);
            }
            const selectedParcel = parcel.selectedOptions[0]?.text;
            context.textContent = selectedParcel
                ? 'Lô ' + selectedParcel + (alert.value ? ' · Cảnh báo #' + alert.value : '') : '';
        }

        function resetConversation() {
            conversation.replaceChildren();
            input.value = '';
        }

        async function loadAlerts(preferredAlert) {
            alert.replaceChildren(new Option('Chọn cảnh báo', ''));
            if (!parcel.value) return;
            const url = new URL(panel.dataset.alertsUrl, document.baseURI);
            url.searchParams.set('parcelId', parcel.value);
            if (preferredAlert) url.searchParams.set('alertId', preferredAlert);
            const alerts = await json(url);
            for (const item of alerts) {
                const type = item.alertType === 'AirTemperatureHigh' ? 'Nhiệt độ cao' : 'Độ ẩm thấp';
                alert.add(new Option('#' + item.id + ' · ' + type + ' · ' + item.time, item.id));
            }
            if (preferredAlert) {
                alert.value = preferredAlert;
                if (!alert.value) throw new Error('Cảnh báo hiện không còn trong phạm vi của bạn.');
            }
        }

        async function run(action, loading = 'Đang tải dữ liệu…') {
            busy = true;
            status.textContent = loading;
            update();
            try {
                await action();
                status.textContent = '';
            } catch (error) {
                status.textContent = error.message;
            } finally {
                busy = false;
                update();
                if (pendingAlert) {
                    const next = pendingAlert;
                    pendingAlert = null;
                    openAlert(next);
                }
            }
        }

        async function loadParcels() {
            if (loaded) return;
            const parcels = await json(panel.dataset.parcelsUrl);
            parcel.replaceChildren(...parcels.map(item => new Option('#' + item.id + ' · ' + item.name, item.id)));
            if (parcels.some(item => String(item.id) === panel.dataset.parcel)) parcel.value = panel.dataset.parcel;
            loaded = true;
        }

        function openAlert(selection) {
            if (busy) {
                pendingAlert = selection;
                return;
            }
            panel.open = true;
            panel.scrollIntoView({ block: 'nearest' });
            run(async () => {
                await loadParcels();
                if (![...parcel.options].some(option => option.value === selection.parcelId))
                    throw new Error('Lô hiện không còn trong phạm vi của bạn.');
                if (parcel.value !== selection.parcelId || alert.value !== selection.alertId) {
                    resetConversation();
                    parcel.value = selection.parcelId;
                    await loadAlerts(selection.alertId);
                }
            }).then(() => {
                if (!input.disabled) input.focus({ preventScroll: true });
            });
        }

        function appendTurn(text, fromUser) {
            const turn = document.createElement('div');
            turn.className = fromUser
                ? 'align-self-end bg-primary text-white rounded-3 px-3 py-2 text-break mw-100'
                : 'bg-body-tertiary border rounded-3 px-3 py-2 text-break';
            const line = document.createElement('p');
            line.className = 'mb-0';
            line.textContent = text;
            turn.append(line);
            conversation.append(turn);
            conversation.scrollTop = conversation.scrollHeight;
            return turn;
        }

        async function ask(question, label) {
            if (busy || !parcel.value || !question) return;
            const body = { parcelId: Number(parcel.value), question, alertId: alert.value || null };
            appendTurn(label, true);
            await run(async () => {
                const result = await json(panel.dataset.chatUrl, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', RequestVerificationToken: token.value },
                    body: JSON.stringify(body)
                });
                const turn = appendTurn(result.message, false);
                const list = document.createElement('ul');
                list.className = 'mb-2 mt-2';
                for (const evidence of result.evidence) {
                    const item = document.createElement('li');
                    item.textContent = evidence;
                    list.append(item);
                }
                turn.append(list);
                if (result.nextCheck) {
                    const next = document.createElement('p');
                    next.className = 'mb-2 fw-semibold';
                    next.textContent = 'Nên kiểm tra trước · ' + result.nextCheck;
                    turn.append(next);
                }
                if (result.mode === 'fallback') {
                    const note = document.createElement('small');
                    note.className = 'text-muted';
                    note.textContent = 'AI tạm gián đoạn. Dữ liệu được lấy từ IGMS.';
                    turn.append(note);
                }
                conversation.scrollTop = conversation.scrollHeight;
            }, 'Đang đọc dữ liệu của lô…');
        }

        panel.addEventListener('toggle', () => {
            if (!panel.open || loaded || busy) return;
            run(async () => {
                await loadParcels();
                if (!parcel.value) throw new Error('Bạn hiện không có lô được cấp quyền.');
                await loadAlerts();
            });
        });

        document.addEventListener('farm-assistant:open-alert', event => openAlert(event.detail));
        parcel.addEventListener('change', () => {
            resetConversation();
            run(loadAlerts);
        });
        alert.addEventListener('change', () => {
            resetConversation();
            status.textContent = '';
            update();
        });
        input.addEventListener('input', update);
        for (const button of suggestions) {
            button.addEventListener('click', () => ask(button.dataset.question, button.textContent.trim()));
        }
        form.addEventListener('submit', async event => {
            event.preventDefault();
            if (send.disabled) return;
            const question = input.value.trim();
            input.value = '';
            await ask(question, question);
            if (!input.disabled) input.focus({ preventScroll: true });
        });
    });
})();
