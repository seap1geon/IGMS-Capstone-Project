(() => {
    const root = document.querySelector('[data-farm-assistant]');
    if (!root) return;

    const find = selector => root.querySelector(selector);
    const launcher = find('[data-launcher]');
    const panel = find('#farm-assistant-panel');
    const form = find('form');
    const parcel = form.elements.namedItem('parcel');
    const alert = form.elements.namedItem('alert');
    const question = form.elements.namedItem('question');
    const token = form.elements.namedItem('__RequestVerificationToken');
    const submit = find('button[type="submit"]');
    const thread = find('[data-conversation]');
    const status = find('[data-answer]');
    const retry = find('[data-retry]');
    const chartView = find('[data-chart]');
    const canvas = find('[data-chart-canvas]');
    const expand = find('[data-expand]');
    const expandIcon = find('[data-expand-icon]');
    const prompts = [...root.querySelectorAll('[data-question]')];
    const storageKey = 'igms.farm-assistant.v2';
    const idleMs = 30 * 60 * 1000;
    const time = new Intl.DateTimeFormat('vi-VN', {
        timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short', timeStyle: 'short'
    });
    const shortTime = new Intl.DateTimeFormat('vi-VN', {
        timeZone: 'Asia/Ho_Chi_Minh', hour: '2-digit', minute: '2-digit'
    });
    const number = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 });
    const emptyState = () => ({
        session: root.dataset.session, touched: Date.now(), opened: false, expanded: false,
        parcelId: '', alertId: '', irrigationDeviceId: null, context: null, draft: '', turns: []
    });

    let state = readState();
    let timer;
    let active;
    let verified = false;
    let chart;
    let chartTrigger;
    let parcelChoices = null;
    let alertChoices = null;
    let parcelCount = 0;
    let alertCount = 0;
    let syncingSelect = false;

    function foldText(value) {
        return String(value ?? '')
            .normalize('NFD')
            .replace(/[\u0300-\u036f]/g, '')
            .replace(/đ/g, 'd')
            .replace(/Đ/g, 'd')
            .toLowerCase()
            .replace(/\s+/g, ' ')
            .trim();
    }

    function syncChoicesDisabled(selectEl, instance) {
        if (!instance) return;
        try {
            if (selectEl.disabled) instance.disable();
            else instance.enable();
        } catch { /* ignore */ }
    }

    function createChoicesInstance(selectEl, { searchEnabled, placeholder }) {
        if (typeof Choices === 'undefined') return null;
        const instance = new Choices(selectEl, {
            searchEnabled,
            searchPlaceholderValue: placeholder,
            noResultsText: 'Không tìm thấy kết quả phù hợp',
            noChoicesText: 'Chưa có lựa chọn',
            itemSelectText: '',
            shouldSort: false,
            allowHTML: false,
            position: 'bottom',
            searchResultLimit: 100,
            searchFloor: 1,
            searchFields: ['label', 'customProperties.search'],
            fuseOptions: {
                includeScore: false,
                ignoreLocation: true,
                threshold: 0.28,
                isCaseSensitive: false
            }
        });
        selectEl._choices = instance;
        selectEl.choicesInstance = instance;
        selectEl.classList.add('choices-initialized');
        return instance;
    }

    function setParcelOptions(items, selectedId) {
        parcelCount = items.length;
        const chosenId = items.some(item => String(item.id) === String(selectedId))
            ? String(selectedId)
            : (items[0] ? String(items[0].id) : '');

        syncingSelect = true;
        try {
            if (typeof Choices !== 'undefined') {
                if (!parcelChoices) {
                    parcelChoices = createChoicesInstance(parcel, {
                        searchEnabled: true,
                        placeholder: parcel.dataset.searchPlaceholder || 'Tìm tên lô, mã lô hoặc vườn...'
                    });
                }
                const distinctGardens = [...new Set(items.map(i => (i.gardenName || '').trim()).filter(Boolean))];
                const useGroups = distinctGardens.length > 1;
                const toChoice = item => {
                    const label = parcelLabel(item.name) + ' (#' + item.id + ')';
                    return {
                        value: String(item.id),
                        label,
                        selected: String(item.id) === chosenId,
                        customProperties: {
                            search: foldText(`${label} ${item.name || ''} ${item.gardenName || ''} ${item.id}`)
                        }
                    };
                };
                const payload = useGroups
                    ? distinctGardens.map((gardenName, idx) => ({
                        id: idx + 1,
                        label: gardenName,
                        disabled: false,
                        choices: items.filter(i => (i.gardenName || '').trim() === gardenName).map(toChoice)
                    }))
                    : items.map(toChoice);

                parcelChoices.clearStore();
                if (payload.length) {
                    parcelChoices.setChoices(payload, 'value', 'label', true);
                    if (chosenId) parcelChoices.setChoiceByValue(chosenId);
                }
            } else {
                parcel.replaceChildren(...items.map(item =>
                    new Option(parcelLabel(item.name) + ' (#' + item.id + ')', item.id)));
                if (chosenId) parcel.value = chosenId;
            }
        } finally {
            syncingSelect = false;
        }
        return chosenId;
    }

    function setAlertOptions(items, preferred) {
        alertCount = items.length + 1;
        const choiceItems = [
            {
                value: '',
                label: 'Không chọn cảnh báo',
                customProperties: { search: 'khong chon canh bao' }
            },
            ...items.map(item => {
                const labelText = item.alertType === 'AirTemperatureHigh' ? 'Nhiệt độ cao' : 'Độ ẩm thấp';
                const fullLabel = '#' + item.id + ' · ' + labelText + ' · ' + item.time;
                return {
                    value: String(item.id),
                    label: fullLabel,
                    customProperties: { search: foldText(fullLabel) }
                };
            })
        ];
        const chosenId = choiceItems.some(c => c.value === String(preferred || ''))
            ? String(preferred || '')
            : '';

        syncingSelect = true;
        try {
            if (typeof Choices !== 'undefined') {
                if (!alertChoices) {
                    alertChoices = createChoicesInstance(alert, {
                        searchEnabled: true,
                        placeholder: alert.dataset.searchPlaceholder || 'Tìm nhanh cảnh báo...'
                    });
                }
                alertChoices.clearStore();
                alertChoices.setChoices(
                    choiceItems.map(c => ({ ...c, selected: c.value === chosenId })),
                    'value',
                    'label',
                    true
                );
                alertChoices.setChoiceByValue(chosenId);
            } else {
                alert.replaceChildren(...choiceItems.map(c => new Option(c.label, c.value)));
                alert.value = chosenId;
            }
        } finally {
            syncingSelect = false;
        }
        return chosenId;
    }

    function readState() {
        try {
            const saved = JSON.parse(sessionStorage.getItem(storageKey));
            if (root.dataset.session && saved?.session === root.dataset.session &&
                Date.now() - saved.touched < idleMs && Array.isArray(saved.turns)) return saved;
            sessionStorage.removeItem(storageKey);
        } catch { /* Continue with a conversation in memory. */ }
        return emptyState();
    }

    function save(touch = false) {
        if (touch) state.touched = Date.now();
        clearTimeout(timer);
        timer = setTimeout(expire, Math.max(0, idleMs - (Date.now() - state.touched)));
        try {
            if (root.dataset.session) sessionStorage.setItem(storageKey, JSON.stringify(state));
        } catch { /* The conversation is still available on this page. */ }
    }

    function clearContent() {
        state.irrigationDeviceId = null;
        state.context = null;
        state.turns = [];
        state.draft = '';
        question.value = '';
        thread.replaceChildren();
        hideChart();
    }

    function expire() {
        active?.abort();
        active = null;
        verified = false;
        clearContent();
        state = emptyState();
        setPanel(false);
        status.textContent = '';
        try { sessionStorage.removeItem(storageKey); } catch { /* Storage may be disabled. */ }
        update();
    }

    function setPanel(open, focus = false) {
        state.opened = open;
        panel.hidden = !open;
        panel.toggleAttribute('data-expanded', state.expanded);
        launcher.setAttribute('aria-expanded', String(open));
        launcher.setAttribute('aria-label', open ? 'Thu gọn trợ lý IGMS' : 'Mở trợ lý IGMS');
        expand.setAttribute('aria-pressed', String(state.expanded));
        expand.setAttribute('aria-label', state.expanded ? 'Thu nhỏ cửa sổ' : 'Phóng rộng');
        expand.title = state.expanded ? 'Thu nhỏ cửa sổ' : 'Phóng rộng';
        expandIcon.classList.toggle('bi-arrows-angle-contract', state.expanded);
        expandIcon.classList.toggle('bi-arrows-angle-expand', !state.expanded);
        if (!open && focus) launcher.focus();
    }

    function describeWindow(context) {
        return context ? time.format(new Date(context.from)) + ' – ' + time.format(new Date(context.to)) + ' (UTC+7)' : '';
    }

    function update() {
        parcel.disabled = Boolean(active) || !verified || parcelCount === 0;
        const disabled = Boolean(active) || !verified || !parcel.value;
        alert.disabled = disabled || alertCount < 2;
        syncChoicesDisabled(parcel, parcelChoices);
        syncChoicesDisabled(alert, alertChoices);
        question.disabled = disabled;
        submit.disabled = disabled || !question.value.trim();
        for (const prompt of prompts) prompt.disabled = disabled;
        find('[data-prompts]').hidden = !verified || state.turns.some(turn => turn.reply);
        find('[data-clear]').hidden = !verified || !state.turns.length;
        find('[data-clear]').disabled = Boolean(active);
        find('[data-context]').textContent = verified
            ? [alert.value ? 'Cảnh báo #' + alert.value : '', describeWindow(state.context)].filter(Boolean).join(' · ')
            : '';
    }

    function urlFor(endpoint, parameters) {
        const url = new URL(endpoint, document.baseURI);
        for (const [key, value] of Object.entries(parameters)) {
            if (value) url.searchParams.set(key, value);
        }
        return url;
    }

    async function json(url, signal, options = {}) {
        const response = await fetch(url, { cache: 'no-store', redirect: 'manual', signal, ...options });
        const data = await response.json().catch(() => null);
        if (response.ok && data !== null) return data;
        const code = response.type === 'opaqueredirect' ? 401 : response.status;
        const messages = {
            401: 'Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.',
            403: 'Bạn không có quyền sử dụng trợ lý.',
            404: 'Lô hoặc cảnh báo hiện không còn trong phạm vi của bạn.',
            429: 'Bạn đã gửi quá nhiều câu hỏi. Hãy thử lại sau.'
        };
        const error = new Error(messages[code] || data?.message || 'Trợ lý tạm thời không truy cập được. Hãy thử lại.');
        error.status = code;
        error.code = data?.code;
        throw error;
    }

    async function run(action, loading, onError) {
        active?.abort();
        const operation = new AbortController();
        active = operation;
        retry.hidden = true;
        status.textContent = loading;
        update();
        try {
            await action(operation.signal);
            if (active === operation) status.textContent = '';
        } catch (error) {
            if (operation.signal.aborted) return;
            status.textContent = error.message;
            onError?.(error);
        } finally {
            if (active === operation) {
                active = null;
                update();
            }
        }
    }

    async function loadAlerts(parcelId, preferred, signal) {
        if (!parcelId) return;
        const items = await json(urlFor(root.dataset.alertsUrl, { parcelId, alertId: preferred }), signal);
        signal.throwIfAborted();
        setAlertOptions(items, preferred);
    }

    function invalidate() {
        verified = false;
        thread.replaceChildren();
        question.value = '';
        parcelCount = 0;
        alertCount = 0;
        syncingSelect = true;
        try {
            if (parcelChoices) parcelChoices.clearStore();
            else parcel.replaceChildren();
            if (alertChoices) alertChoices.clearStore();
            else alert.replaceChildren();
        } finally {
            syncingSelect = false;
        }
        hideChart();
        update();
    }

    function restore(selection) {
        invalidate();
        return run(async signal => {
            const options = await json(root.dataset.parcelsUrl, signal);
            signal.throwIfAborted();
            const wantedParcel = String(selection?.parcelId || state.parcelId || root.dataset.parcel || '');
            const wantedAlert = String(selection?.alertId || state.alertId || '');
            setParcelOptions(options, wantedParcel);
            if ((state.parcelId && state.parcelId !== parcel.value) || (selection && wantedParcel !== parcel.value)) {
                clearContent();
                state.parcelId = parcel.value;
                state.alertId = '';
                save();
                throw new Error('Lô hiện không còn trong phạm vi của bạn. Hãy thử lại để chọn lô khác.');
            }
            if (!parcel.value) {
                clearContent();
                state.parcelId = state.alertId = '';
                save();
                throw new Error('Bạn hiện chưa có lô được cấp quyền.');
            }
            if (selection && (parcel.value !== state.parcelId || wantedAlert !== state.alertId)) clearContent();
            await loadAlerts(parcel.value, wantedAlert, signal);
            state.parcelId = parcel.value;
            state.alertId = alert.value;
            if (wantedAlert && !alert.value) clearContent();
            verified = true;
            question.value = state.draft;
            renderThread();
            save();
        }, 'Đang kiểm tra quyền truy cập lô…', error => {
            if ([401, 403, 404].includes(error.status)) {
                clearContent();
                state.parcelId = state.alertId = '';
                save();
            }
            retry.hidden = false;
        });
    }

    function addText(parent, tag, value) {
        const child = document.createElement(tag);
        child.textContent = value;
        parent.append(child);
        return child;
    }

    function addMarkdownText(parent, value) {
        const lines = String(value ?? '').replace(/\\([\\`*_{}\[\]()#+\-.!>])/g, '$1').split(/\r?\n/);
        let list;
        const appendInline = (element, text) => {
            const bold = /\*\*([^*]+)\*\*/g;
            let offset = 0;
            for (const match of text.matchAll(bold)) {
                const index = match.index ?? 0;
                element.append(document.createTextNode(text.slice(offset, index)));
                const strong = document.createElement('strong');
                strong.textContent = match[1];
                element.append(strong);
                offset = index + match[0].length;
            }
            element.append(document.createTextNode(text.slice(offset)));
        };
        for (const line of lines) {
            const bullet = /^\s*[*-]\s+(.+)$/.exec(line);
            if (bullet) {
                if (!list) {
                    list = document.createElement('ul');
                    parent.append(list);
                }
                const item = document.createElement('li');
                appendInline(item, bullet[1]);
                list.append(item);
            } else {
                list = null;
                if (!line.trim()) continue;
                const paragraph = document.createElement('p');
                appendInline(paragraph, line);
                parent.append(paragraph);
            }
        }
    }

    function parcelLabel(name) {
        const label = name?.trim().replace(/^(?:lô\s+)+/iu, '');
        return label ? 'Lô ' + label : 'Lô';
    }

    function messageRow(fromUser) {
        const entry = document.createElement('div');
        entry.className = 'farm-assistant-message' + (fromUser ? ' is-user' : '');
        const avatar = addText(entry, 'span', fromUser ? root.dataset.userInitials || '' : '');
        avatar.className = 'farm-assistant-avatar';
        avatar.setAttribute('aria-hidden', 'true');
        if (!avatar.textContent) {
            const icon = document.createElement('i');
            icon.className = fromUser ? 'bi bi-person-fill' : 'bi bi-stars';
            avatar.append(icon);
        }
        const bubble = document.createElement('div');
        bubble.className = 'farm-assistant-turn';
        entry.append(bubble);
        addText(bubble, 'span', fromUser ? 'Bạn' : 'Trợ lý IGMS').className = 'visually-hidden';
        return { entry, bubble };
    }

    function showTyping() {
        const { entry, bubble } = messageRow(false);
        entry.dataset.typing = '';
        bubble.classList.add('farm-assistant-typing');
        const dots = document.createElement('span');
        dots.className = 'farm-assistant-dots';
        dots.setAttribute('aria-hidden', 'true');
        dots.append(...Array.from({ length: 3 }, () => document.createElement('span')));
        bubble.append(dots);
        addText(bubble, 'span', 'Trợ lý đang trả lời…');
        thread.append(entry);
        thread.scrollTop = thread.scrollHeight;
        return entry;
    }

    function renderThread() {
        thread.replaceChildren();
        for (const turn of state.turns) {
            const { entry, bubble } = messageRow(!turn.reply && !turn.error);
            if (turn.error) {
                bubble.classList.add('farm-assistant-error');
                addText(bubble, 'p', turn.error);
            } else if (!turn.reply) {
                addText(bubble, 'p', turn.text);
            } else {
                const reply = turn.reply;
                const windowLabel = describeWindow(reply.context);
                if (reply.source) {
                    addText(bubble, 'small', parcelLabel(reply.parcelName) + (windowLabel ? ' · ' + windowLabel : ''))
                        .className = 'farm-assistant-message-context';
                }
                addMarkdownText(bubble, reply.message);
                if (reply.evidence.length) {
                    const list = document.createElement('ul');
                    for (const evidence of reply.evidence) addText(list, 'li', evidence);
                    bubble.append(list);
                }
                if (reply.nextCheck) addMarkdownText(bubble, 'Nên kiểm tra trước · ' + reply.nextCheck);
                if (reply.source) addText(bubble, 'small', 'Nguồn · ' + reply.source);
                if (reply.mode === 'ai' || reply.mode === 'gemini')
                    addText(bubble, 'small', reply.mode === 'gemini' ? 'Gemini' : 'AI').className = 'farm-assistant-model';
                if (reply.mode === 'fallback') addText(bubble, 'small', 'Phản hồi dự phòng từ dữ liệu IGMS.');
                if (reply.chart) {
                    const button = addText(bubble, 'button', reply.chart.metric === 'humidity' ? 'Mở biểu đồ độ ẩm' : 'Mở biểu đồ nhiệt độ');
                    button.type = 'button';
                    button.className = 'btn btn-sm btn-outline-secondary mt-2';
                    button.addEventListener('click', () => loadChart(reply.chart, button, reply.nextCheck));
                }
            }
            thread.append(entry);
        }
        thread.scrollTop = thread.scrollHeight;
    }

    async function ask(text) {
        if (active || !verified || !parcel.value || !text) return;
        const history = state.turns.filter(turn => turn.text || turn.reply?.message).slice(-6).map(turn => ({
            role: turn.reply ? 'assistant' : 'user',
            text: (turn.reply?.message || turn.text).slice(0, 300)
        }));
        const body = { parcelId: Number(parcel.value), alertId: alert.value || null, irrigationDeviceId: state.irrigationDeviceId || null,
            question: text, context: state.context, history };
        question.value = state.draft = '';
        state.turns.push({ text });
        state.turns = state.turns.slice(-20);
        renderThread();
        const typing = showTyping();
        save(true);
        let receivedChart;
        await run(async signal => {
            const reply = await json(root.dataset.chatUrl, signal, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', RequestVerificationToken: token.value },
                body: JSON.stringify(body)
            });
            signal.throwIfAborted();
            if (reply.activeAlertId && reply.activeAlertId !== alert.value) {
                await loadAlerts(parcel.value, reply.activeAlertId, signal);
                if (!alert.value) throw Object.assign(new Error('Cảnh báo hiện không còn trong phạm vi của bạn.'), { status: 404 });
                state.alertId = alert.value;
            }
            state.context = reply.context;
            const turn = { reply };
            state.turns.push(turn);
            state.turns = state.turns.slice(-20);
            renderThread();
            if (reply.openChart) receivedChart = [reply.chart, thread.lastElementChild?.querySelector('button'), reply.nextCheck];
            save();
        }, '', error => {
            handleScopeError(error);
            if (error.status !== 503 || typeof error.code !== 'string' || !error.code.startsWith('provider_')) return;
            state.turns = [...state.turns, { error: error.message }].slice(-20);
            status.textContent = '';
            renderThread();
            save();
        });
        typing.remove();
        if (receivedChart?.[0] && !panel.hidden) await loadChart(...receivedChart);
        else if (verified && !question.disabled && !panel.hidden) question.focus({ preventScroll: true });
    }

    function handleScopeError(error) {
        if (![401, 403, 404].includes(error.status)) return;
        invalidate();
        clearContent();
        state.parcelId = state.alertId = '';
        retry.hidden = false;
        save();
    }

    async function loadChart(link, trigger, guidance) {
        if (active || !verified) return;
        save(true);
        await run(async signal => {
            chart = await json(urlFor(root.dataset.chartUrl, { parcelId: parcel.value, ...link }), signal);
            signal.throwIfAborted();
            chartTrigger = trigger;
            const humidity = chart.metric === 'humidity';
            const title = (humidity ? 'Độ ẩm không khí' : 'Nhiệt độ không khí') + ' · ' + parcelLabel(chart.parcelName);
            const unit = humidity ? '%RH' : '°C';
            const hasSamples = chart.points.some(point => point.value !== null);
            find('[data-chart-title]').textContent = title;
            const chartGuidance = find('[data-chart-guidance]');
            chartGuidance.textContent = guidance ? 'Nên kiểm tra trước · ' + guidance : '';
            chartGuidance.hidden = !guidance;
            find('[data-chart-info]').textContent = describeWindow(chart) + ' · Mẫu Device hợp lệ, trung bình mỗi ' +
                chart.intervalMinutes + ' phút.' + (chart.alertAt ? ' Cảnh báo #' + link.alertId + ' lúc ' +
                time.format(new Date(chart.alertAt)) + '.' : '') + (hasSamples ? ' Khoảng trống thể hiện thiếu mẫu.' : ' Không có mẫu hợp lệ.');
            canvas.setAttribute('aria-label', title + '. Số liệu theo mốc giờ có trong bảng bên dưới.');
            const table = find('[data-chart-data]');
            table.open = false;
            const rows = chart.points.map(point => {
                const row = document.createElement('tr');
                addText(row, 'td', time.format(new Date(point.at)));
                addText(row, 'td', point.value === null ? 'Thiếu mẫu' : number.format(point.value) + ' ' + unit);
                return row;
            });
            table.querySelector('tbody').replaceChildren(...rows);
            form.hidden = true;
            chartView.hidden = false;
            canvas.hidden = !hasSamples;
            drawChart();
            find('[data-chart-back]').focus();
        }, 'Đang lấy số liệu biểu đồ…', handleScopeError);
    }

    function hideChart(focus = false) {
        chartView.hidden = true;
        form.hidden = false;
        chart = null;
        find('[data-chart-data] tbody').replaceChildren();
        canvas.width = 0;
        if (focus) (chartTrigger?.isConnected ? chartTrigger : question).focus();
        chartTrigger = null;
    }

    function drawChart() {
        if (!chart || canvas.hidden || panel.hidden || chartView.hidden || !canvas.clientWidth) return;
        const width = canvas.clientWidth;
        const height = canvas.clientHeight;
        const scale = window.devicePixelRatio || 1;
        canvas.width = Math.round(width * scale);
        canvas.height = Math.round(height * scale);
        const ctx = canvas.getContext('2d');
        if (!ctx) return;
        ctx.scale(scale, scale);
        const values = chart.points.filter(point => point.value !== null).map(point => point.value);
        const min = Math.floor(Math.min(...values)) - 1;
        const max = Math.ceil(Math.max(...values)) + 1;
        const start = Date.parse(chart.from);
        const span = Date.parse(chart.to) - start;
        const x = at => 43 + (Date.parse(at) - start) / span * (width - 51);
        const y = value => 9 + (max - value) / (max - min) * (height - 35);
        ctx.font = '11px sans-serif';
        const palette = getComputedStyle(root);
        ctx.fillStyle = palette.color;
        for (const value of [min, (min + max) / 2, max]) {
            ctx.strokeStyle = palette.getPropertyValue('--assistant-chart-grid');
            ctx.beginPath();
            ctx.moveTo(43, y(value));
            ctx.lineTo(width - 8, y(value));
            ctx.stroke();
            ctx.fillText(number.format(value), 1, y(value) + 4);
        }
        ctx.fillText(shortTime.format(new Date(chart.from)), 43, height - 3);
        ctx.textAlign = 'right';
        ctx.fillText(shortTime.format(new Date(chart.to)), width - 8, height - 3);
        if (chart.alertAt) {
            ctx.strokeStyle = palette.getPropertyValue('--assistant-chart-alert');
            ctx.setLineDash([5, 3]);
            ctx.beginPath();
            ctx.moveTo(x(chart.alertAt), 8);
            ctx.lineTo(x(chart.alertAt), height - 26);
            ctx.stroke();
            ctx.setLineDash([]);
        }
        ctx.strokeStyle = palette.getPropertyValue('--assistant-accent');
        ctx.fillStyle = ctx.strokeStyle;
        ctx.lineWidth = 2;
        let previous = null;
        for (const point of chart.points) {
            if (point.value !== null) {
                if (previous) {
                    ctx.beginPath();
                    ctx.moveTo(x(previous.at), y(previous.value));
                    ctx.lineTo(x(point.at), y(point.value));
                    ctx.stroke();
                }
                ctx.beginPath();
                ctx.arc(x(point.at), y(point.value), 2, 0, Math.PI * 2);
                ctx.fill();
            }
            previous = point.value === null ? null : point;
        }
    }

    function toggleChat(open) {
        const revalidate = !verified && !active;
        setPanel(open, true);
        save(true);
        if (open && revalidate) restore().then(() => {
            if (!panel.hidden && verified) question.focus({ preventScroll: true });
        });
        else if (open && !question.disabled && !form.hidden) question.focus({ preventScroll: true });
        if (open) drawChart();
    }

    launcher.addEventListener('click', () => toggleChat(panel.hidden));
    find('[data-collapse]').addEventListener('click', () => toggleChat(false));
    panel.addEventListener('keydown', event => {
        if (event.key === 'Escape' && !event.defaultPrevented) {
            if (panel.querySelector('.choices.is-open')) return;
            toggleChat(false);
        }
    });
    expand.addEventListener('click', () => {
        state.expanded = !state.expanded;
        setPanel(true);
        drawChart();
        save(true);
    });
    retry.addEventListener('click', () => restore());
    find('[data-clear]').addEventListener('click', () => {
        clearContent();
        status.textContent = '';
        update();
        save(true);
    });
    find('[data-chart-back]').addEventListener('click', () => hideChart(true));
    parcel.addEventListener('change', () => {
        if (syncingSelect) return;
        clearContent();
        state.irrigationDeviceId = null;
        state.parcelId = parcel.value;
        state.alertId = '';
        save(true);
        restore();
    });
    alert.addEventListener('change', () => {
        if (syncingSelect) return;
        clearContent();
        state.irrigationDeviceId = null;
        state.alertId = alert.value;
        status.textContent = '';
        update();
        save(true);
    });
    question.addEventListener('input', () => {
        state.draft = question.value;
        update();
        save(true);
    });
    question.addEventListener('keydown', event => {
        if (event.key !== 'Enter' || event.shiftKey || event.isComposing || event.keyCode === 229) return;
        event.preventDefault();
        if (!submit.disabled) form.requestSubmit();
    });
    for (const prompt of prompts) prompt.addEventListener('click', () => ask(prompt.dataset.question));
    form.addEventListener('submit', event => {
        event.preventDefault();
        ask(question.value.trim());
    });
    document.addEventListener('farm-assistant:open-alert', event => {
        setPanel(true);
        save(true);
        restore(event.detail).then(() => {
            if (verified && !panel.hidden) question.focus({ preventScroll: true });
        });
    });
    document.addEventListener('farm-assistant:open-irrigation-advice', event => {
        const parcelId = String(event.detail?.parcelId || '');
        const deviceId = Number(event.detail?.deviceId);
        if (!parcelId || !Number.isInteger(deviceId) || deviceId <= 0) return;
        clearContent();
        state.parcelId = parcelId;
        state.alertId = '';
        setPanel(true);
        save(true);
        restore({ parcelId, alertId: '' }).then(() => {
            if (!verified || panel.hidden) return;
            state.irrigationDeviceId = deviceId;
            state.alertId = '';
            save(true);
            ask('Giải thích gợi ý tưới cho thiết bị này và nêu dữ liệu đang được đối chiếu.');
        });
    });
    document.addEventListener('click', event => {
        const button = event.target.closest?.('[data-ask-irrigation]');
        if (!button) return;
        document.dispatchEvent(new CustomEvent('farm-assistant:open-irrigation-advice', {
            detail: { parcelId: button.dataset.parcelId, deviceId: button.dataset.deviceId }
        }));
    });
    document.addEventListener('submit', event => {
        if (event.target.matches('[data-farm-assistant-logout]')) expire();
    });
    window.addEventListener('pagehide', () => {
        active?.abort();
        active = null;
        invalidate();
    });
    window.addEventListener('pageshow', event => {
        if (!event.persisted) return;
        state = readState();
        setPanel(state.opened);
        if (state.opened) restore();
    });
    window.addEventListener('resize', drawChart);
    new MutationObserver(drawChart).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    window.visualViewport?.addEventListener('resize', () => {
        const viewport = window.visualViewport;
        const offset = Math.max(0, window.innerHeight - viewport.height - viewport.offsetTop);
        root.toggleAttribute('data-keyboard', offset > 100);
        root.style.setProperty('--assistant-keyboard-offset', offset + 'px');
        root.style.setProperty('--assistant-available', Math.max(220, viewport.height - 18) + 'px');
    });
    setPanel(state.opened);
    if (state.opened) restore();
})();
