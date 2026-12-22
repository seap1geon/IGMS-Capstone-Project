/**
 * IGMS · Trang Tổng quan của FarmManager (Views/FarmManager/Index.cshtml).
 * - KPI 24 giờ: FarmManager/AnalyticsSummary + FarmManager/MonitoringOverview
 * - Ma trận thiết bị theo vườn/lô (partial _DeviceMonitorMatrix): mục "Cần chú ý" và "Hoạt động bình thường"
 * - Cảnh báo & bệnh hại mới nhất: FarmManager/RecentIncidents, xử lý tại chỗ bằng FarmManager/AcknowledgeAlert
 * Làm mới mỗi 30 giây và ngay khi SignalR báo có dữ liệu cảm biến mới; đồng hồ 1 giây cập nhật "x phút trước" và đếm ngược tưới.
 */
(() => {
    'use strict';

    const REFRESH_MS = 30000;
    const ALERT_META = {
        DeviceOffline: { title: 'Thiết bị mất kết nối', icon: 'bi-wifi-off' },
        SoilMoistureLow: { title: 'Độ ẩm đất thấp', icon: 'bi-droplet-half' },
        SoilMoistureHigh: { title: 'Độ ẩm đất quá cao', icon: 'bi-water' },
        AirTemperatureLow: { title: 'Nhiệt độ không khí thấp', icon: 'bi-thermometer-snow' },
        AirTemperatureHigh: { title: 'Nhiệt độ không khí quá cao', icon: 'bi-thermometer-sun' },
        AirHumidityLow: { title: 'Độ ẩm không khí thấp', icon: 'bi-moisture' },
        AirHumidityHigh: { title: 'Độ ẩm không khí quá cao', icon: 'bi-cloud-rain' },
        LightLow: { title: 'Cường độ ánh sáng thấp', icon: 'bi-brightness-low' },
        LightHigh: { title: 'Cường độ ánh sáng quá cao', icon: 'bi-sun-fill' },
        BatteryLow: { title: 'Pin thiết bị yếu', icon: 'bi-battery' },
        RssiWeak: { title: 'Tín hiệu sóng yếu', icon: 'bi-broadcast-pin' }
    };
    const CULTIVATION = { Growing: 'Đang sinh trưởng', Harvested: 'Đã thu hoạch', Dormant: 'Nghỉ sinh trưởng' };
    const LEVEL_CHIP = { ok: 'ig-chip-green', warning: 'ig-chip-amber', critical: 'ig-chip-red', nodata: 'ig-chip-gray' };
    const RANK = { critical: 0, warning: 1, nodata: 2, ok: 3 };

    const pad = n => String(n).padStart(2, '0');
    const esc = text => String(text ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const parseUtc = value => {
        if (!value) return null;
        let s = String(value);
        if (s.includes('T') && !/Z$|[+-]\d{2}:?\d{2}$/.test(s)) s += 'Z';
        const d = new Date(s);
        return Number.isNaN(d.getTime()) ? null : d;
    };
    const fullTime = d => d ? `${pad(d.getHours())}:${pad(d.getMinutes())} · ${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()}` : '--';
    const shortTime = d => d ? `${pad(d.getHours())}:${pad(d.getMinutes())} · ${pad(d.getDate())}/${pad(d.getMonth() + 1)}` : '--';
    const clock = d => `${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`;
    const num = (value, digits = 1) => value == null ? null : Number(value).toLocaleString('vi-VN', { minimumFractionDigits: digits, maximumFractionDigits: digits });
    const ago = d => {
        if (!d) return '';
        const sec = Math.max(0, Math.round((Date.now() - d.getTime()) / 1000));
        if (sec < 60) return 'vừa xong';
        const min = Math.floor(sec / 60);
        if (min < 60) return `${min} phút trước`;
        const hours = Math.floor(min / 60);
        if (hours < 24) return `${hours} giờ trước`;
        return `${Math.floor(hours / 24)} ngày trước`;
    };
    const countdown = sec => `${pad(Math.floor(sec / 60))}:${pad(sec % 60)}`;
    /** So khớp không phân biệt hoa thường và dấu tiếng Việt: "tu mo rong" khớp "Tu Mơ Rông". */
    const fold = text => String(text ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase().trim();

    const PAGE_SIZE = 5;

    function init(root) {
        const q = name => root.querySelector(`[data-ov="${name}"]`);
        const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
        const initialParams = new URLSearchParams(window.location.search);
        const requestedIncidentFilter = initialParams.get('incidents');
        const validIncidentFilters = new Set(['open', 'disease', 'all']);
        const initialIncidentFilter = validIncidentFilters.has(requestedIncidentFilter) ? requestedIncidentFilter : 'open';
        const state = {
            data: null,
            view: null,
            page: 1,
            garden: '',
            parcel: '',
            search: '',
            incidentFilter: initialIncidentFilter,
            incidentTake: requestedIncidentFilter ? 20 : 5,
            loading: false,
            deadlines: new Map()
        };

        const syncIncidentFilterButtons = () => {
            root.querySelectorAll('[data-ov-incident-filter]').forEach(b =>
                b.classList.toggle('is-active', b.dataset.ovIncidentFilter === state.incidentFilter));
        };
        syncIncidentFilterButtons();

        const focusIncidentsSection = () => {
            const section = document.getElementById('ov-incidents');
            if (section) section.scrollIntoView({ behavior: 'smooth', block: 'start' });
        };

        const setText = (name, text) => { const el = q(name); if (el) el.textContent = text; };
        const setWidth = (name, pct) => { const el = q(name); if (el) el.style.width = `${Math.max(0, Math.min(100, pct || 0))}%`; };
        const setTone = (name, tone) => { const el = q(name); if (el) el.dataset.tone = tone; };
        const setChip = (name, text, chipState) => {
            const el = q(name);
            if (!el) return;
            el.textContent = text;
            if (chipState) el.dataset.state = chipState; else delete el.dataset.state;
        };
        const showError = message => {
            const el = q('error');
            if (!el) return;
            el.textContent = message || '';
            el.classList.toggle('d-none', !message);
        };
        const climateUrl = (parcelId, tab) => {
            const params = new URLSearchParams({ parcelId });
            if (tab) params.set('tab', tab);
            return `${root.dataset.climateUrl}?${params}`;
        };
        const nodesUrl = deviceId => `${root.dataset.nodesUrl}?deviceId=${encodeURIComponent(deviceId)}`;
        const parcelsUrl = gardenId => {
            const base = root.dataset.parcelsUrl || '/FarmManager/Parcels';
            return gardenId ? `${base}?gardenId=${encodeURIComponent(gardenId)}` : base;
        };

        async function getJson(url) {
            const res = await fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' } });
            if (!res.ok) throw new Error(String(res.status));
            return res.json();
        }

        // ---------------- Data loading ----------------
        async function load() {
            if (state.loading) return;
            state.loading = true;
            root.classList.add('is-refreshing');
            const to = new Date();
            const from = new Date(to.getTime() - 24 * 3600 * 1000);
            const summaryUrl = `${root.dataset.summaryUrl}?${new URLSearchParams({ from: from.toISOString(), to: to.toISOString() })}`;
            const [overview, summary] = await Promise.allSettled([getJson(root.dataset.overviewUrl), getJson(summaryUrl)]);
            state.loading = false;
            root.classList.remove('is-refreshing');

            if (overview.status === 'fulfilled') {
                state.data = overview.value;
                showError('');
                refreshCombos();
                renderTotals(overview.value.totals);
                renderMatrix();
                const now = new Date();
                setText('updated', `Cập nhật ${clock(now)}`);
                setText('refreshed', `Làm mới lúc ${clock(now)}`);
                setText('print-time', fullTime(now));
            } else {
                showError('Chưa tải được dữ liệu giám sát thiết bị. Trang sẽ tự thử lại sau 30 giây.');
                if (!state.data) q('matrix').innerHTML = emptyState('bi-cloud-slash', 'Chưa tải được dữ liệu', 'Máy chủ dữ liệu chưa phản hồi, vui lòng thử lại sau ít phút.');
            }
            if (summary.status === 'fulfilled') renderSummary(summary.value);
            loadIncidents();
        }

        // ---------------- KPI cards ----------------
        function renderSummary(s) {
            const hasData = (s.telemetryCount || 0) > 0;
            const optimal = s.optimalClimatePercentage;
            setText('optimal', optimal == null ? '--' : num(optimal, optimal % 1 === 0 ? 0 : 1));
            setWidth('optimal-bar', optimal ?? 0);
            setText('samples', `${(s.telemetryCount || 0).toLocaleString('vi-VN')} bản ghi`);
            if (!hasData) { setTone('kpi-climate', 'neutral'); setChip('optimal-chip', 'Chưa có DL'); }
            else if (optimal >= 70) { setTone('kpi-climate', 'good'); setChip('optimal-chip', 'Rất tốt', 'good'); }
            else if (optimal >= 40) { setTone('kpi-climate', 'warn'); setChip('optimal-chip', 'Cần theo dõi', 'warn'); }
            else { setTone('kpi-climate', 'bad'); setChip('optimal-chip', 'Cần chú ý', 'bad'); }

            const irrigations = s.totalIrrigationCount || 0;
            setText('irr-count', `24 giờ: ${irrigations} lượt tưới (${s.autoIrrigationCount || 0} tự động · ${s.manualIrrigationCount || 0} thủ công)`);

            const alertTotal = s.alertCount || 0;
            const acknowledged = s.acknowledgedAlertCount || 0;
            setText('ack', `Đã xử lý ${acknowledged}/${alertTotal} trong 24 giờ`);
            setWidth('ack-bar', alertTotal ? acknowledged * 100 / alertTotal : 0);
            setWidth('open-bar', alertTotal ? (alertTotal - acknowledged) * 100 / alertTotal : 0);
        }

        function renderTotals(t) {
            const parcels = t.parcelCount || 0;
            setText('out-range', t.parcelsOutOfRange);
            setText('out-range-of', `/ ${parcels} lô`);
            const warnOnly = t.parcelsOutOfRange - t.parcelsCritical;
            if (t.parcelsCritical > 0) { setTone('kpi-range', 'bad'); setChip('out-range-chip', `${t.parcelsCritical} nguy cấp`, 'bad'); }
            else if (t.parcelsOutOfRange > 0) { setTone('kpi-range', 'warn'); setChip('out-range-chip', 'Cần theo dõi', 'warn'); }
            else { setTone('kpi-range', 'good'); setChip('out-range-chip', 'Trong ngưỡng', 'good'); }
            setWidth('range-bad-bar', parcels ? t.parcelsCritical * 100 / parcels : 0);
            setWidth('range-warn-bar', parcels ? warnOnly * 100 / parcels : 0);
            setWidth('range-ok-bar', parcels ? (parcels - t.parcelsOutOfRange) * 100 / parcels : 0);
            const reasons = [];
            if (t.dryParcels) reasons.push(`${t.dryParcels} đất khô`);
            if (t.hotParcels) reasons.push(`${t.hotParcels} nhiệt độ`);
            if (t.humidityParcels) reasons.push(`${t.humidityParcels} ẩm không khí`);
            setText('range-reasons', reasons.length ? reasons.join(' · ') : 'Không có lô vượt ngưỡng');
            setText('range-ok', `${parcels - t.parcelsOutOfRange} lô trong ngưỡng`);

            setText('device-total', t.deviceCount);
            setText('device-online-text', `${t.onlineCount} trực tuyến · ${t.offlineCount} mất kết nối`);
            setText('online', t.onlineCount);
            setText('online-of', `/ ${t.deviceCount} trực tuyến`);
            setWidth('online-bar', t.deviceCount ? t.onlineCount * 100 / t.deviceCount : 0);
            setText('offline', t.offlineCount ? `${t.offlineCount} mất kết nối` : 'Tất cả đang kết nối');
            setTone('kpi-devices', t.offlineCount ? 'warn' : 'sky');
            setChip('irrigating-chip', `${t.irrigatingCount} đang tưới`, t.irrigatingCount ? 'info' : null);

            setText('open-alerts', t.openAlertCount);
            setTone('kpi-alerts', t.criticalOpenAlertCount || t.diseasedParcelCount ? 'bad' : (t.openAlertCount ? 'warn' : 'good'));
            if (t.diseasedParcelCount) setChip('disease-chip', `${t.diseasedParcelCount} lô có bệnh`, 'bad');
            else setChip('disease-chip', 'Không có bệnh hại', 'good');
            setText('held', t.heldParcelCount ? `${t.heldParcelCount} lô đang khóa tưới` : 'Không lô nào khóa tưới');

            const pill = q('live-pill');
            if (pill) pill.classList.toggle('is-warn', t.offlineCount > 0 && t.offlineCount === t.deviceCount);
            setText('live-text', t.deviceCount && t.offlineCount === t.deviceCount ? 'Chưa nhận được dữ liệu từ thiết bị' : 'Hệ thống trạm IoT & EMQX trực tuyến');
        }

        // ---------------- Matrix (1 bảng thống nhất + tab lọc trạng thái + phân trang 5 lô/trang) ----------------
        function filterDevicesForSearch(parcel) {
            const term = state.search;
            if (!term) return parcel.devices;
            if ([parcel.parcelName, parcel.gardenName].some(v => fold(v).includes(term))) return parcel.devices;
            return parcel.devices.filter(d => fold(d.deviceCode).includes(term));
        }

        function parcelCategory(parcel) {
            const flagged = parcel.diseases.length > 0 || parcel.holdReasons.length > 0;
            if (!parcel.devices.length) return flagged ? 'attention' : 'unassigned';
            return flagged || parcel.devices.some(d => d.level !== 'ok') ? 'attention' : 'normal';
        }

        function parcelSeverityRank(parcel) {
            // Thứ tự ưu tiên: critical / offline (0) -> warning (1) -> nodata (2) -> ok (3)
            if (!parcel.devices.length) {
                if (parcel.diseases.length) return RANK.critical;
                if (parcel.holdReasons.length) return RANK.warning;
                return RANK.nodata;
            }
            let worst = Math.min(...parcel.devices.map(d => RANK[d.isOnline ? d.level : 'critical']));
            if (parcel.diseases.length) worst = Math.min(worst, RANK.critical);
            if (parcel.holdReasons.length) worst = Math.min(worst, RANK.warning);
            return worst;
        }

        function syncTabs() {
            const tabs = [...root.querySelectorAll('[data-ov-view]')];
            const panel = q('matrix');
            let activeTab = null;
            for (const tab of tabs) {
                const selected = tab.dataset.ovView === state.view;
                tab.classList.toggle('is-active', selected);
                tab.setAttribute('aria-selected', selected ? 'true' : 'false');
                tab.toggleAttribute('focusgroupstart', selected);
                if (selected) activeTab = tab;
            }
            if (panel && activeTab?.id) panel.setAttribute('aria-labelledby', activeTab.id);
        }

        function buildPageItems(totalPages, activePage) {
            if (totalPages <= 7) return Array.from({ length: totalPages }, (_, idx) => idx + 1);
            if (activePage <= 4) return [1, 2, 3, 4, 5, '...', totalPages];
            if (activePage >= totalPages - 3) return [1, '...', totalPages - 4, totalPages - 3, totalPages - 2, totalPages - 1, totalPages];
            return [1, '...', activePage - 1, activePage, activePage + 1, '...', totalPages];
        }

        function renderPagination(totalParcels, totalPages, startIdx, shownCount) {
            const bar = q('pagination');
            const info = q('page-info');
            const list = q('page-list');
            if (!bar || !info || !list) return;
            if (totalParcels <= PAGE_SIZE) {
                bar.hidden = true;
                info.textContent = '';
                list.innerHTML = '';
                return;
            }
            bar.hidden = false;
            info.textContent = `Hiển thị ${startIdx + 1}–${startIdx + shownCount} / ${totalParcels} lô`;

            const prevDisabled = state.page <= 1;
            const nextDisabled = state.page >= totalPages;
            const parts = [
                `<li class="page-item${prevDisabled ? ' disabled' : ''}">`
                + `<button type="button" class="page-link" data-ov-page="${state.page - 1}"${prevDisabled ? ' disabled tabindex="-1"' : ''} aria-label="Trang trước">&lsaquo;</button></li>`
            ];
            for (const item of buildPageItems(totalPages, state.page)) {
                if (item === '...') {
                    parts.push('<li class="page-item disabled"><span class="page-link">&hellip;</span></li>');
                } else {
                    const active = item === state.page;
                    parts.push(`<li class="page-item${active ? ' active' : ''}">`
                        + `<button type="button" class="page-link" data-ov-page="${item}"${active ? ' aria-current="page"' : ''}>${item}</button></li>`);
                }
            }
            parts.push(
                `<li class="page-item${nextDisabled ? ' disabled' : ''}">`
                + `<button type="button" class="page-link" data-ov-page="${state.page + 1}"${nextDisabled ? ' disabled tabindex="-1"' : ''} aria-label="Trang sau">&rsaquo;</button></li>`
            );
            list.innerHTML = parts.join('');
        }

        function renderMatrix() {
            const data = state.data;
            if (!data) return;
            const scopedParcels = data.parcels.filter(p => (!state.garden || String(p.gardenId) === state.garden)
                && (!state.parcel || String(p.parcelId) === state.parcel));

            const buckets = { attention: [], normal: [], unassigned: [], all: [] };
            for (const parcel of scopedParcels) {
                const devices = filterDevicesForSearch(parcel);
                const nameHit = !state.search || [parcel.parcelName, parcel.gardenName].some(v => fold(v).includes(state.search));
                if (state.search && !devices.length && !nameHit) continue;

                const category = parcelCategory(parcel);
                const item = {
                    parcel,
                    devices,
                    category,
                    normalCount: parcel.devices.filter(d => d.level === 'ok').length,
                    severity: parcelSeverityRank(parcel)
                };
                buckets[category].push(item);
                buckets.all.push(item);
            }

            // Mặc định khi tải trang: chọn "Cần chú ý" nếu có >= 1 lô cần chú ý, ngược lại "Tất cả".
            if (state.view === null) {
                state.view = buckets.attention.length > 0 ? 'attention' : 'all';
            }
            syncTabs();

            setText('count-attention', buckets.attention.length);
            setText('count-normal', buckets.normal.length);
            setText('count-unassigned', buckets.unassigned.length);
            setText('count-all', buckets.all.length);

            const byName = (a, b) => String(a).localeCompare(String(b), 'vi', { numeric: true, sensitivity: 'base' });
            const activeList = [...(buckets[state.view] || buckets.all)].sort((a, b) => {
                if (state.view === 'all') {
                    const pinDiff = (a.category === 'attention' ? 0 : 1) - (b.category === 'attention' ? 0 : 1);
                    if (pinDiff) return pinDiff;
                }
                return a.severity - b.severity
                    || byName(a.parcel.gardenName, b.parcel.gardenName)
                    || (a.parcel.parcelId == null) - (b.parcel.parcelId == null)
                    || byName(a.parcel.parcelName, b.parcel.parcelName);
            });

            const totalParcels = activeList.length;
            const totalPages = Math.max(1, Math.ceil(totalParcels / PAGE_SIZE));
            state.page = Math.min(Math.max(1, state.page), totalPages);
            const startIdx = (state.page - 1) * PAGE_SIZE;
            const pageItems = activeList.slice(startIdx, startIdx + PAGE_SIZE);

            if (!pageItems.length) {
                const empty = state.view === 'attention'
                    ? emptyState('bi-check2-circle', 'Không có lô cần chú ý', 'Mọi lô trong phạm vi lọc đang hoạt động ổn định.', 'is-good')
                    : state.view === 'normal'
                        ? emptyState('bi-cpu', 'Chưa có lô hoạt động bình thường', 'Không có lô nào đạt toàn bộ ngưỡng tối ưu ở phạm vi lọc hiện tại.')
                        : state.view === 'unassigned'
                            ? emptyState('bi-plug', 'Không có lô chưa gắn thiết bị', 'Tất cả lô trong phạm vi lọc đã được gắn thiết bị giám sát.', 'is-good')
                            : emptyState('bi-search', 'Không tìm thấy lô phù hợp', 'Thử đổi bộ lọc vườn, lô hoặc từ khóa tìm kiếm.');
                q('matrix').innerHTML = empty;
            } else {
                q('matrix').innerHTML = renderUnifiedTable(pageItems);
            }
            renderPagination(totalParcels, totalPages, startIdx, pageItems.length);
            rebuildDeadlines();
        }

        // Cột chung cho bảng thống nhất: table-layout fixed giữ các cột thẳng hàng.
        const COLS = `<colgroup><col class="c-parcel"><col class="c-device"><col class="c-val"><col class="c-val"><col class="c-val">
            <col class="c-issue"><col class="c-conn"><col class="c-water"><col class="c-act"></colgroup>`;

        function renderUnifiedTable(items) {
            const runs = [];
            for (const item of items) {
                const last = runs[runs.length - 1];
                if (!last || last.gardenId !== item.parcel.gardenId) {
                    runs.push({ gardenId: item.parcel.gardenId, gardenName: item.parcel.gardenName, items: [item] });
                } else {
                    last.items.push(item);
                }
            }
            const rows = runs.map(run => gardenHeaderRow(run.gardenName, run.items)
                + run.items.map(parcelBlock).join('')).join('');
            return `<div class="ov-table-wrap"><div class="ov-table-inner">
                <table class="ov-table ov-unified-table">${COLS}
                    <thead><tr><th>Lô</th><th>Thiết bị</th><th>Độ ẩm đất</th><th>Nhiệt độ</th><th>Ẩm KK</th>
                        <th>Cảnh báo</th><th>Kết nối</th><th>Tưới tiêu</th><th aria-label="Thao tác"></th></tr></thead>
                    <tbody>${rows}</tbody>
                </table>
            </div></div>`;
        }

        function gardenHeaderRow(gardenName, items) {
            const parcels = items.filter(i => i.parcel.parcelId != null).length;
            const totalDevs = items.reduce((n, i) => n + i.parcel.devices.length, 0);
            const badDevs = items.reduce((n, i) => n + i.parcel.devices.filter(d => d.level !== 'ok').length, 0);
            const meta = !totalDevs
                ? `${parcels} lô · chưa gắn thiết bị`
                : badDevs
                    ? `${parcels} lô · ${totalDevs} thiết bị (${badDevs} cần chú ý)`
                    : `${parcels} lô · ${totalDevs} thiết bị bình thường`;
            return `<tr class="ov-garden-row"><td colspan="9" class="ov-garden-cell">
                <div class="ov-garden-head">
                    <div class="ov-garden-title"><span class="ov-garden-icon"><i class="bi bi-tree-fill"></i></span>
                        <strong class="ov-garden-name ov-trunc" title="${esc(gardenName)}">${esc(gardenName)}</strong></div>
                    <span class="ov-garden-meta">${meta}</span>
                </div>
            </td></tr>`;
        }

        /** Ô "Lô" bên trái, gộp hàng (rowspan) theo số thiết bị của lô. */
        function parcelBlock(item) {
            const { parcel, devices } = item;
            const hasParcel = parcel.parcelId != null;
            const total = parcel.devices.length;
            const chips = [];
            if (parcel.cultivationStatus) chips.push(`<span class="ig-chip ig-chip-green">${esc(CULTIVATION[parcel.cultivationStatus] || parcel.cultivationStatus)}</span>`);
            parcel.diseases.forEach(name => chips.push(`<span class="ig-chip ig-chip-red" title="Bệnh đang điều trị"><i class="bi bi-bug"></i>${esc(name)}</span>`));
            if (parcel.holdReasons.length) chips.push(`<span class="ig-chip ig-chip-amber" title="${esc(parcel.holdReasons.join('\n'))}"><i class="bi bi-lock"></i>Khóa tưới</span>`);
            const countText = !total ? ''
                : item.category === 'attention'
                    ? `${total} thiết bị · ${item.normalCount} bình thường`
                    : `${devices.length} thiết bị`;
            const rows = Math.max(1, devices.length);
            const cell = `<td class="ov-lo" rowspan="${rows}"><div class="ov-lo-name"><span class="ov-parcel-icon"><i class="bi ${hasParcel ? 'bi-bounding-box' : 'bi-question-square'}"></i></span>
                    <strong class="ov-trunc" title="${esc(parcel.parcelName)}">${esc(parcel.parcelName)}</strong></div>
                ${chips.length ? `<div class="ov-lo-chips">${chips.join('')}</div>` : ''}
                ${countText ? `<div class="ov-lo-meta">${countText}</div>` : ''}
                ${hasParcel ? `<a class="ov-link ov-lo-link d-print-none" href="${climateUrl(parcel.parcelId)}">Khí hậu lô <i class="bi bi-arrow-right"></i></a>` : ''}</td>`;

            if (!devices.length) {
                const label = !total ? 'Chưa gắn' : 'Thiết bị bình thường';
                const tone = !total ? 'ig-chip-gray' : 'ig-chip-green';
                const quickAction = !total
                    ? `<td colspan="2" class="text-end"><a class="ig-btn ig-btn-sm ig-btn-primary d-print-none" href="${parcelsUrl(parcel.gardenId)}">Gắn thiết bị <i class="bi bi-arrow-right"></i></a></td>`
                    : '<td></td><td></td>';
                return `<tr class="ov-lo-start ov-lo-only">${cell}<td><span class="ig-chip ${tone}" title="${!total ? 'Lô chưa gắn thiết bị giám sát' : 'Các thiết bị của lô đều hoạt động bình thường'}">${label}</span></td>
                    <td><span class="ov-na">—</span></td><td><span class="ov-na">—</span></td><td><span class="ov-na">—</span></td><td></td><td></td>${quickAction}</tr>`;
            }
            return devices.map((device, index) => deviceRow(parcel, device, index === 0 ? cell : '')).join('');
        }

        function valueChip(value, level, unit, digits = 1, isOffline = false) {
            if (value == null) return '<span class="ov-na">—</span>';
            if (isOffline) return `<span class="ov-val is-stale text-body-tertiary opacity-50" title="Số đo cuối trước khi mất kết nối">${num(value, digits)}${unit}</span>`;
            return `<span class="ov-val is-${level}"><i></i>${num(value, digits)}${unit}</span>`;
        }

        function deviceRow(parcel, d, loCell = '') {
            const lastSeen = parcelLastSeen(d);
            const isOfflineReading = !!d.lastSeenAtUtc && !d.isOnline;
            const iconTone = d.level === 'ok' ? 'is-ok' : d.level === 'nodata' ? 'is-nodata' : `is-${d.level}`;
            const icon = !d.lastSeenAtUtc || !d.isOnline ? 'bi-wifi-off' : 'bi-cpu';
            const issue = d.issue
                ? `<span class="ig-chip ${LEVEL_CHIP[d.issueLevel] || 'ig-chip-gray'}">${esc(d.issue)}</span>${d.openAlertCount ? ` <span class="ig-seg-count is-red" title="${d.openAlertCount} cảnh báo chưa xử lý">${d.openAlertCount}</span>` : ''}`
                : '<span class="ov-muted">Không có</span>';

            let connection;
            if (!d.lastSeenAtUtc) connection = '<span class="ig-chip ig-chip-red"><i class="ov-dot"></i>Chưa kết nối</span>';
            else connection = `<span class="ig-chip ${d.isOnline ? 'ig-chip-green' : 'ig-chip-red'}" title="Lần cuối gửi dữ liệu ${fullTime(lastSeen)}"
                data-ov-seen="${lastSeen.toISOString()}" data-ov-online="${d.isOnline ? 1 : 0}"><i class="ov-dot"></i>${d.isOnline ? 'Online' : 'Offline'} · ${ago(lastSeen)}</span>`;

            const pumpStatus = String(d.pumpStatus || '').toUpperCase();
            const switchMode = String(d.switchMode || '').toUpperCase();
            let water;
            if (!d.isOnline && !d.isIrrigating) {
                water = '<span class="ov-na" title="Thiết bị đang mất kết nối">— Mất kết nối</span>';
            } else if (!d.hasValve) {
                water = '<span class="ov-na" title="Thiết bị không có van tưới">— không có van</span>';
            } else if (d.isIrrigating) {
                if (pumpStatus === 'PENDING') {
                    water = `<span class="ig-chip ig-chip-amber" data-ov-water="${d.id}" data-ov-water-pending="1" title="Đã gửi lệnh tưới, đang chờ thiết bị phản hồi"><i class="bi bi-hourglass-split"></i>Chờ bật · ${countdown(d.irrigationRemainingSec)}</span>`;
                } else if (d.irrigationRemainingSec > 0) {
                    water = `<span class="ig-chip ig-chip-blue" data-ov-water="${d.id}" title="Bơm/van đang tưới${switchMode ? ` (chế độ ${switchMode})` : ''}"><i class="bi bi-droplet-fill"></i>Đang tưới · ${countdown(d.irrigationRemainingSec)}</span>`;
                } else {
                    const modeSuffix = switchMode === 'MANUAL' ? ' · Thủ công' : '';
                    water = `<span class="ig-chip ig-chip-blue" title="Bơm đang bật theo trạng thái phần cứng${switchMode ? ` (chế độ ${switchMode})` : ''}"><i class="bi bi-droplet-fill"></i>Đang tưới${modeSuffix}</span>`;
                }
            } else if (pumpStatus === 'OFF') {
                const offSuffix = switchMode === 'OFF' ? ' · Công tắc' : '';
                const offTitle = switchMode === 'OFF'
                    ? 'Công tắc vật lý đang ở vị trí TẮT (OFF)'
                    : `Trạng thái bơm từ thiết bị: Tắt${switchMode ? ` (chế độ ${switchMode})` : ''}`;
                water = `<span class="ig-chip ig-chip-gray" title="${esc(offTitle)}">Tắt${offSuffix}</span>`;
            } else {
                water = '<span class="ig-chip ig-chip-gray" title="Chưa ghi nhận lệnh tưới hoặc bơm đang tắt">Tắt</span>';
            }

            const rowLink = parcel.parcelId != null ? climateUrl(parcel.parcelId) : nodesUrl(d.id);
            return `<tr class="ov-device${loCell ? ' ov-lo-start' : ''}" data-ov-row="${esc(rowLink)}" tabindex="0">${loCell}
                <td><div class="ov-dev"><span class="ov-dev-icon ${iconTone}"><i class="bi ${icon}"></i></span>
                    <div class="min-w-0"><div class="ov-code">${esc(d.deviceCode)}</div><div class="ov-dev-type">${esc(d.deviceTypeLabel)}</div></div></div></td>
                <td>${valueChip(d.soilMoisture, d.soilLevel, '%', 0, isOfflineReading)}</td>
                <td>${valueChip(d.airTemperature, d.temperatureLevel, '°', 1, isOfflineReading)}</td>
                <td>${valueChip(d.airHumidity, d.humidityLevel, '%', 0, isOfflineReading)}</td>
                <td>${issue}</td>
                <td>${connection}</td>
                <td>${water}</td>
                <td class="text-end">${actionMenu(parcel, d)}</td>
            </tr>`;
        }

        const parcelLastSeen = d => parseUtc(d.lastSeenAtUtc);

        function actionMenu(parcel, d) {
            const items = [];
            if (parcel.parcelId != null) {
                items.push(`<a class="ov-menu-item" href="${climateUrl(parcel.parcelId)}"><i class="bi bi-graph-up"></i><span>Chi tiết thông số<small>Mở Khí hậu &amp; phân tích ${esc(parcel.parcelName)}</small></span></a>`);
            }
            items.push(`<a class="ov-menu-item" href="${nodesUrl(d.id)}"><i class="bi bi-sliders"></i><span>Điều khiển thiết bị<small>Mở trang quản lý ${esc(d.deviceCode)}</small></span></a>`);
            if (parcel.parcelId != null && d.openAlertCount) {
                items.push(`<a class="ov-menu-item" href="${climateUrl(parcel.parcelId, 'alerts')}"><i class="bi bi-bell"></i><span>Xem cảnh báo (${d.openAlertCount})<small>Tab cảnh báo của lô</small></span></a>`);
            }
            if (d.openAlertIds && d.openAlertIds.length) {
                items.push('<hr>');
                items.push(`<button type="button" class="ov-menu-item is-good" data-ov-ack-device="${d.openAlertIds.join(',')}"><i class="bi bi-check2-circle"></i><span>Đánh dấu đã xử lý<small>${d.openAlertIds.length} cảnh báo của thiết bị</small></span></button>`);
            }
            return `<div class="ov-kebab d-print-none"><button type="button" class="ov-kebab-btn" aria-haspopup="true" aria-expanded="false" aria-label="Thao tác cho ${esc(d.deviceCode)}" data-ov-kebab>
                <i class="bi bi-three-dots-vertical"></i></button><div class="ov-menu" role="menu">${items.join('')}</div></div>`;
        }

        function emptyState(icon, title, text, tone = '') {
            return `<div class="ov-empty ${tone}"><span class="ov-empty-icon"><i class="bi ${icon}"></i></span>
                <div class="ov-empty-title">${esc(title)}</div><div class="ov-muted">${esc(text)}</div></div>`;
        }

        // ---------------- Live clock: relative time and irrigation countdown ----------------
        function rebuildDeadlines() {
            state.deadlines.clear();
            const now = Date.now();
            for (const parcel of state.data?.parcels || []) {
                for (const d of parcel.devices) {
                    if (d.isIrrigating && d.irrigationRemainingSec > 0) {
                        state.deadlines.set(String(d.id), now + d.irrigationRemainingSec * 1000);
                    }
                }
            }
        }

        let refreshSoon = null;
        function scheduleRefresh(delay) {
            clearTimeout(refreshSoon);
            refreshSoon = setTimeout(load, delay);
        }

        function tick() {
            let becameOffline = false;
            root.querySelectorAll('[data-ov-seen]').forEach(el => {
                const seen = parseUtc(el.dataset.ovSeen);
                let online = el.dataset.ovOnline === '1';
                if (online && seen && (Date.now() - seen.getTime() > 20000)) {
                    online = false;
                    el.dataset.ovOnline = '0';
                    el.className = 'ig-chip ig-chip-red';
                    becameOffline = true;
                }
                el.lastChild.textContent = `${online ? 'Online' : 'Offline'} · ${ago(seen)}`;
            });
            if (becameOffline) scheduleRefresh(200);
            let ended = false;
            root.querySelectorAll('[data-ov-water]').forEach(el => {
                const deadline = state.deadlines.get(el.dataset.ovWater);
                if (!deadline) return;
                const left = Math.max(0, Math.round((deadline - Date.now()) / 1000));
                if (left === 0) {
                    el.className = 'ig-chip ig-chip-gray';
                    el.removeAttribute('data-ov-water');
                    el.textContent = 'Tắt';
                    ended = true;
                } else {
                    const label = el.dataset.ovWaterPending === '1' ? 'Chờ bật' : 'Đang tưới';
                    el.lastChild.textContent = `${label} · ${countdown(left)}`;
                }
            });
            if (ended) scheduleRefresh(3000);
        }

        // ---------------- Incidents ----------------
        async function loadIncidents() {
            const params = new URLSearchParams({ filter: state.incidentFilter, take: state.incidentTake });
            try {
                const page = await getJson(`${root.dataset.incidentsUrl}?${params}`);
                renderIncidents(page);
            } catch {
                q('inc-list').innerHTML = '<div class="ig-list-empty">Chưa tải được danh sách cảnh báo.</div>';
            }
        }

        function renderIncidents(page) {
            setText('inc-open', page.openCount);
            setText('inc-disease', page.diseaseCount);
            setText('inc-all', page.allCount);
            const list = q('inc-list');
            if (!page.items.length) {
                const text = state.incidentFilter === 'disease' ? 'Không có lô nào đang điều trị bệnh.' : state.incidentFilter === 'open' ? 'Không có cảnh báo hay bệnh hại cần xử lý.' : 'Không có sự cố trong 30 ngày qua.';
                list.innerHTML = `<div class="ig-list-empty"><i class="bi bi-check2-circle"></i>${text}</div>`;
            } else {
                list.innerHTML = page.items.map(incidentRow).join('');
            }
            const shown = page.items.length;
            const total = page.totalForFilter;
            const label = state.incidentFilter === 'disease' ? 'ca bệnh đang điều trị' : state.incidentFilter === 'open' ? 'sự cố chưa xử lý' : 'sự cố trong 30 ngày';
            setText('inc-foot', total ? `Hiển thị 1–${shown} trên ${total} ${label}` : '');
            const more = q('inc-more');
            if (more) {
                const expanded = state.incidentTake > 5;
                more.classList.toggle('d-none', total <= 5);
                more.innerHTML = expanded ? 'Thu gọn <i class="bi bi-chevron-up"></i>' : 'Xem thêm <i class="bi bi-chevron-down"></i>';
            }
        }

        function incidentRow(i) {
            const occurred = parseUtc(i.occurredAtUtc);
            const handled = parseUtc(i.handledAtUtc);
            const where = i.parcelName
                ? `<span class="ov-muted">${esc(i.gardenName)} /</span> <strong>${esc(i.parcelName)}</strong>`
                : `<span class="ov-muted">${esc(i.gardenName)}</span>`;
            let icon, sevClass, title, sevChip, status, action;
            if (i.kind === 'disease') {
                icon = 'bi-bug';
                sevClass = i.isHandled ? 'sev-ok' : 'sev-critical';
                title = esc(i.title);
                sevChip = `<span class="ig-chip ${i.severity === 'Severe' ? 'ig-chip-red' : i.severity === 'Light' ? 'ig-chip-gray' : 'ig-chip-amber'}">${esc(i.severityLabel)}</span>`;
                status = i.isHandled ? '<span class="ig-chip ig-chip-green">Đã khỏi</span>' : '<span class="ig-chip ig-chip-amber">Đang điều trị</span>';
                action = i.parcelId ? `<a class="ig-btn ig-btn-sm" href="${climateUrl(i.parcelId, 'disease')}">Xem sổ bệnh</a>` : '';
            } else {
                const meta = ALERT_META[i.type] || { title: i.type, icon: 'bi-exclamation-triangle' };
                icon = meta.icon;
                sevClass = i.isHandled ? 'sev-ok' : i.severity === 'Critical' ? 'sev-critical' : i.severity === 'Info' ? 'sev-info' : 'sev-warning';
                title = `${esc(meta.title)}${i.deviceCode ? ` <span class="ig-code">${esc(i.deviceCode)}</span>` : ''}`;
                sevChip = `<span class="ig-chip ${i.severity === 'Critical' ? 'ig-chip-red' : i.severity === 'Info' ? 'ig-chip-blue' : 'ig-chip-amber'}">${esc(i.severityLabel)}</span>`;
                status = i.isHandled ? '<span class="ig-chip ig-chip-green">Đã xử lý</span>' : '<span class="ig-chip ig-chip-red">Chưa xử lý</span>';
                action = i.isHandled
                    ? `<button type="button" class="ig-btn ig-btn-sm" data-ov-ack="${i.id}" data-resolved="false"><i class="bi bi-arrow-counterclockwise"></i>Mở lại</button>`
                    : `<button type="button" class="ig-btn ig-btn-sm ig-btn-primary" data-ov-ack="${i.id}" data-resolved="true"><i class="bi bi-check2"></i>Đã xử lý</button>`;
            }
            return `<div class="ig-list-row ov-inc-cols ${i.isHandled ? 'is-done' : ''}">
                <div class="ig-row-main"><span class="ig-row-icon ${sevClass}"><i class="bi ${icon}"></i></span>
                    <div class="ig-row-text"><div class="ig-row-line"><span class="ig-row-title">${title}</span>${sevChip}</div>
                    <div class="ig-row-desc" title="${esc(i.message)}">${esc(i.message)}</div></div></div>
                <div class="ov-inc-where">${where}</div>
                <div class="ig-row-time">${shortTime(occurred)}${handled ? `<small>Xử lý ${shortTime(handled)}</small>` : ''}</div>
                <div>${status}</div>
                <div class="ig-row-actions d-print-none">${action}</div>
            </div>`;
        }

        async function acknowledge(ids, resolved) {
            for (const id of ids) {
                const body = new URLSearchParams({ id, resolved, __RequestVerificationToken: token });
                const res = await fetch(root.dataset.ackUrl, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: { 'Content-Type': 'application/x-www-form-urlencoded', RequestVerificationToken: token },
                    body
                });
                if (!res.ok) throw new Error(String(res.status));
            }
        }

        // ---------------- Events ----------------
        function closeMenus(except) {
            root.querySelectorAll('.ov-kebab.is-open').forEach(menu => {
                if (menu === except) return;
                menu.classList.remove('is-open');
                menu.querySelector('[data-ov-kebab]')?.setAttribute('aria-expanded', 'false');
            });
        }

        root.addEventListener('click', async event => {
            const kebab = event.target.closest('[data-ov-kebab]');
            if (kebab) {
                event.stopPropagation();
                const wrap = kebab.parentElement;
                const open = !wrap.classList.contains('is-open');
                closeMenus(wrap);
                wrap.classList.toggle('is-open', open);
                kebab.setAttribute('aria-expanded', open ? 'true' : 'false');
                if (open) {
                    // Gần đáy bảng hoặc đáy màn hình thì mở menu lên trên để không bị che.
                    const menu = wrap.querySelector('.ov-menu');
                    wrap.classList.remove('is-up');
                    const rect = menu.getBoundingClientRect();
                    const box = wrap.closest('.ov-table-wrap')?.getBoundingClientRect();
                    const limit = Math.min(window.innerHeight, box && getComputedStyle(wrap.closest('.ov-table-wrap')).overflowX !== 'visible' ? box.bottom : Infinity);
                    if (rect.bottom > limit - 8) wrap.classList.add('is-up');
                }
                return;
            }
            const trunc = event.target.closest('.ov-trunc');
            if (trunc && (trunc.classList.contains('is-expanded') || trunc.scrollWidth > trunc.clientWidth + 1)) {
                // Tên dài bị cắt "…": bấm vào để xem đủ tên, bấm lần nữa để thu lại.
                event.stopPropagation();
                trunc.classList.toggle('is-expanded');
                return;
            }
            const ackDevice = event.target.closest('[data-ov-ack-device]');
            if (ackDevice) {
                event.stopPropagation();
                ackDevice.disabled = true;
                try {
                    await acknowledge(ackDevice.dataset.ovAckDevice.split(','), true);
                    closeMenus();
                    await load();
                } catch {
                    ackDevice.disabled = false;
                    showError('Không cập nhật được trạng thái cảnh báo. Vui lòng thử lại.');
                }
                return;
            }
            const ack = event.target.closest('[data-ov-ack]');
            if (ack) {
                ack.disabled = true;
                try {
                    await acknowledge([ack.dataset.ovAck], ack.dataset.resolved);
                    await load();
                } catch {
                    ack.disabled = false;
                    showError('Không cập nhật được trạng thái cảnh báo. Vui lòng thử lại.');
                }
                return;
            }
            if (event.target.closest('.ov-menu')) return;
            closeMenus();

            const viewButton = event.target.closest('[data-ov-view]');
            if (viewButton) { selectView(viewButton); return; }
            const pageButton = event.target.closest('[data-ov-page]');
            if (pageButton && !pageButton.disabled) {
                state.page = Number(pageButton.dataset.ovPage) || 1;
                renderMatrix();
                return;
            }
            const filterButton = event.target.closest('[data-ov-incident-filter]');
            if (filterButton) {
                state.incidentFilter = filterButton.dataset.ovIncidentFilter;
                root.querySelectorAll('[data-ov-incident-filter]').forEach(b => b.classList.toggle('is-active', b === filterButton));
                loadIncidents();
                return;
            }
            if (event.target.closest('[data-ov="inc-more"]')) {
                state.incidentTake = state.incidentTake > 5 ? 5 : 20;
                loadIncidents();
                return;
            }
            if (event.target.closest('[data-ov="refresh"]')) {
                load();
                return;
            }
            const row = event.target.closest('[data-ov-row]');
            if (row && !event.target.closest('a, button')) window.location.href = row.dataset.ovRow;
        });

        function selectView(viewButton) {
            state.view = viewButton.dataset.ovView;
            state.page = 1;
            viewButton.scrollIntoView({ block: 'nearest', inline: 'nearest' });
            renderMatrix();
        }

        root.addEventListener('keydown', event => {
            if (event.key === 'Escape') closeMenus();
            const activeTab = event.target.closest('[role="tab"][data-ov-view]');
            if (activeTab && ['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) {
                const tabs = [...root.querySelectorAll('[role="tab"][data-ov-view]')];
                const idx = tabs.indexOf(activeTab);
                if (idx >= 0 && tabs.length) {
                    event.preventDefault();
                    const nextIdx = event.key === 'Home' ? 0
                        : event.key === 'End' ? tabs.length - 1
                            : (idx + (event.key === 'ArrowRight' ? 1 : -1) + tabs.length) % tabs.length;
                    tabs[nextIdx].focus();
                    selectView(tabs[nextIdx]);
                }
                return;
            }
            if (event.key !== 'Enter' && event.key !== ' ') return;
            const row = event.target.closest('[data-ov-row]');
            if (row && event.target === row) { event.preventDefault(); window.location.href = row.dataset.ovRow; }
        });
        document.addEventListener('click', event => { if (!root.contains(event.target)) closeMenus(); });

        let searchTimer = null;
        q('search')?.addEventListener('input', event => {
            clearTimeout(searchTimer);
            searchTimer = setTimeout(() => { state.search = fold(event.target.value); state.page = 1; renderMatrix(); }, 200);
        });

        // ---------------- Ô chọn vườn / lô có tìm kiếm ----------------
        const gardenList = () => (state.data?.gardens || []).map(g => {
            const parcels = (state.data?.parcels || []).filter(p => p.gardenId === g.id && p.parcelId != null);
            return { id: String(g.id), name: g.name, parcelCount: parcels.length };
        });
        const parcelList = () => (state.data?.parcels || [])
            .filter(p => p.parcelId != null)
            .map(p => ({ id: String(p.parcelId), name: p.parcelName, gardenId: String(p.gardenId), gardenName: p.gardenName, deviceCount: p.devices.length }))
            .sort((a, b) => a.gardenName.localeCompare(b.gardenName, 'vi') || a.name.localeCompare(b.name, 'vi', { numeric: true }));
        const gardenName = id => gardenList().find(g => g.id === id)?.name || '';
        const parcelName = id => parcelList().find(p => p.id === id)?.name || '';
        const option = (value, label, sub, selected) => `<button type="button" class="ov-combo-option${selected ? ' is-selected' : ''}" role="option"
            aria-selected="${selected}" data-ov-option="${esc(value)}"><span class="ov-combo-label">${label}</span>${sub ? `<span class="ov-combo-sub">${sub}</span>` : ''}${selected ? '<i class="bi bi-check2"></i>' : ''}</button>`;
        const mark = (text, query) => {
            if (!query) return esc(text);
            const folded = fold(text);
            const at = folded.indexOf(query);
            if (at < 0) return esc(text);
            return `${esc(text.slice(0, at))}<mark>${esc(text.slice(at, at + query.length))}</mark>${esc(text.slice(at + query.length))}`;
        };

        function comboMenu(kind, query) {
            if (kind === 'garden') {
                const gardens = gardenList().filter(g => !query || fold(g.name).includes(query));
                const items = [];
                if (!query) items.push(option('', 'Tất cả vườn', `${gardenList().length} vườn`, !state.garden));
                gardens.forEach(g => items.push(option(g.id, mark(g.name, query), `${g.parcelCount} lô`, state.garden === g.id)));
                if (!gardens.length) items.push(`<div class="ov-combo-empty"><i class="bi bi-search"></i>Không tìm thấy vườn “${esc(query)}”.</div>`);
                return items.join('');
            }
            const all = parcelList();
            const scope = state.garden ? all.filter(p => p.gardenId === state.garden) : all;
            const matches = scope.filter(p => !query || fold(p.name).includes(query) || (!state.garden && fold(p.gardenName).includes(query)));
            const items = [];
            if (!query) items.push(option('', 'Tất cả lô', state.garden ? `${scope.length} lô của ${esc(gardenName(state.garden))}` : `${all.length} lô`, !state.parcel));
            matches.forEach(p => items.push(option(p.id, mark(p.name, query),
                `${state.garden ? '' : `${esc(p.gardenName)} · `}${p.deviceCount ? `${p.deviceCount} thiết bị` : 'chưa gắn thiết bị'}`, state.parcel === p.id)));
            if (!matches.length) {
                if (!scope.length && !query) {
                    items.push('<div class="ov-combo-empty"><i class="bi bi-bounding-box"></i>Vườn này chưa có lô nào.</div>');
                } else if (state.garden) {
                    // Lô gõ vào thuộc vườn khác: báo rõ lô đó ở vườn nào và cho chuyển nhanh.
                    const elsewhere = all.filter(p => p.gardenId !== state.garden && fold(p.name).includes(query)).slice(0, 5);
                    if (elsewhere.length) {
                        items.push(`<div class="ov-combo-note"><i class="bi bi-info-circle"></i><span>Vườn <strong>${esc(gardenName(state.garden))}</strong> không có lô “${esc(query)}”.
                            ${elsewhere.length === 1 ? `Lô <strong>${esc(elsewhere[0].name)}</strong> thuộc vườn <strong>${esc(elsewhere[0].gardenName)}</strong>.` : 'Lô có tên này thuộc vườn khác:'}</span></div>`);
                        elsewhere.forEach(p => items.push(`<button type="button" class="ov-combo-option is-switch" data-ov-switch="${p.id}" data-ov-switch-garden="${p.gardenId}">
                            <span class="ov-combo-label">${mark(p.name, query)}</span><span class="ov-combo-sub">Chuyển sang vườn ${esc(p.gardenName)}</span><i class="bi bi-arrow-right"></i></button>`));
                    } else {
                        items.push(`<div class="ov-combo-empty"><i class="bi bi-search"></i>Không tìm thấy lô “${esc(query)}” ở vườn nào.</div>`);
                    }
                } else {
                    items.push(`<div class="ov-combo-empty"><i class="bi bi-search"></i>Không tìm thấy lô “${esc(query)}”.</div>`);
                }
            }
            return items.join('');
        }

        const combos = {};
        root.querySelectorAll('[data-ov-combo]').forEach(box => {
            const kind = box.dataset.ovCombo;
            const input = box.querySelector('.ov-combo-input');
            const menu = box.querySelector('.ov-combo-menu');
            const clear = box.querySelector('[data-ov-combo-clear]');
            const selectedLabel = () => kind === 'garden' ? gardenName(state.garden) : parcelName(state.parcel);
            const placeholder = () => kind === 'garden' ? 'Tất cả vườn' : (state.garden ? `Tất cả lô của ${gardenName(state.garden)}` : 'Tất cả lô');
            let active = -1;

            const sync = () => {
                const label = selectedLabel();
                if (document.activeElement !== input) input.value = label;
                input.placeholder = placeholder();
                box.classList.toggle('has-value', !!label);
                clear.classList.toggle('d-none', !label);
            };
            const render = () => {
                menu.innerHTML = comboMenu(kind, fold(input.value === selectedLabel() ? '' : input.value));
                active = -1;
            };
            const open = () => {
                if (box.classList.contains('is-open')) return;
                Object.values(combos).forEach(c => c !== api && c.close());
                box.classList.add('is-open');
                input.setAttribute('aria-expanded', 'true');
                input.select();
                render();
                menu.querySelector('.is-selected')?.scrollIntoView({ block: 'nearest' });
            };
            const close = () => {
                box.classList.remove('is-open');
                input.setAttribute('aria-expanded', 'false');
                input.value = selectedLabel();
            };
            const choose = value => {
                if (kind === 'garden') {
                    state.garden = value;
                    // Lô đang chọn không thuộc vườn mới thì bỏ chọn lô.
                    if (state.parcel && value && parcelList().find(p => p.id === state.parcel)?.gardenId !== value) state.parcel = '';
                } else {
                    state.parcel = value;
                    // Chọn lô khi chưa chọn vườn: tự điền vườn của lô đó.
                    if (value) state.garden = parcelList().find(p => p.id === value)?.gardenId || state.garden;
                }
                state.page = 1;
                close();
                input.blur();
                Object.values(combos).forEach(c => c.sync());
                renderMatrix();
            };
            const move = step => {
                const options = [...menu.querySelectorAll('.ov-combo-option')];
                if (!options.length) return;
                active = (active + step + options.length) % options.length;
                options.forEach((o, i) => o.classList.toggle('is-active', i === active));
                options[active].scrollIntoView({ block: 'nearest' });
            };

            input.addEventListener('focus', open);
            input.addEventListener('click', open);
            input.addEventListener('input', () => { open(); render(); });
            input.addEventListener('keydown', event => {
                if (event.key === 'ArrowDown') { event.preventDefault(); open(); move(1); }
                else if (event.key === 'ArrowUp') { event.preventDefault(); move(-1); }
                else if (event.key === 'Enter') {
                    event.preventDefault();
                    const options = [...menu.querySelectorAll('.ov-combo-option')];
                    // Enter khi đang gõ: chọn kết quả khớp đầu tiên.
                    (options[active] || (input.value ? options.find(o => o.dataset.ovOption !== '') : null) || options[0])?.click();
                } else if (event.key === 'Escape') { close(); input.blur(); }
            });
            menu.addEventListener('mousedown', event => event.preventDefault());
            menu.addEventListener('click', event => {
                event.stopPropagation();
                const sw = event.target.closest('[data-ov-switch]');
                if (sw) {
                    state.garden = sw.dataset.ovSwitchGarden;
                    choose(sw.dataset.ovSwitch);
                    return;
                }
                const opt = event.target.closest('[data-ov-option]');
                if (opt) choose(opt.dataset.ovOption);
            });
            clear.addEventListener('click', event => { event.stopPropagation(); choose(''); });
            box.querySelector('.ov-combo-caret').addEventListener('click', () => input.focus());
            input.addEventListener('blur', () => setTimeout(() => { if (!box.contains(document.activeElement)) close(); }, 120));

            const api = { sync, close, render, isOpen: () => box.classList.contains('is-open') };
            combos[kind] = api;
        });

        function refreshCombos() {
            // Vườn hoặc lô đã chọn bị xóa khỏi phạm vi: bỏ chọn.
            if (state.garden && !gardenList().some(g => g.id === state.garden)) state.garden = '';
            if (state.parcel && !parcelList().some(p => p.id === state.parcel)) state.parcel = '';
            Object.values(combos).forEach(c => { c.sync(); if (c.isOpen()) c.render(); });
        }

        // ---------------- Realtime: refresh shortly after any telemetry from the managed gardens ----------------
        async function connectLive() {
            if (!window.signalR || !root.dataset.hubBaseUrl || !root.dataset.tokenUrl) return;
            try {
                const tokenResponse = await fetch(root.dataset.tokenUrl, { credentials: 'same-origin' });
                if (!tokenResponse.ok) return;
                const accessToken = (await tokenResponse.json()).accessToken;
                if (!accessToken) return;
                const connection = new signalR.HubConnectionBuilder()
                    .withUrl(`${root.dataset.hubBaseUrl.replace(/\/$/, '')}/hubs/telemetry`, { accessTokenFactory: () => accessToken })
                    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
                    .build();
                const joinGardens = async () => {
                    for (const garden of state.data?.gardens || []) await connection.invoke('JoinGardenGroup', String(garden.id));
                };
                connection.on('ReceiveTelemetry', () => scheduleRefresh(1500));
                connection.onreconnected(() => joinGardens().catch(() => { }));
                await connection.start();
                await joinGardens();
            } catch (error) {
                console.warn('Tổng quan: không kết nối được luồng dữ liệu trực tiếp, dùng làm mới định kỳ.', error);
            }
        }

        window.addEventListener('hashchange', () => {
            if (window.location.hash !== '#ov-incidents') return;
            const params = new URLSearchParams(window.location.search);
            const filter = params.get('incidents');
            if (validIncidentFilters.has(filter)) {
                state.incidentFilter = filter;
                state.incidentTake = 20;
                syncIncidentFilterButtons();
                loadIncidents();
            }
            focusIncidentsSection();
        });

        window.addEventListener('igms:alerts-updated', () => {
            scheduleRefresh(600);
            loadIncidents();
        });

        load().then(() => {
            if (window.location.hash === '#ov-incidents') focusIncidentsSection();
            return connectLive();
        });
        setInterval(() => { if (!document.hidden) load(); }, REFRESH_MS);
        setInterval(tick, 1000);
    }

    document.addEventListener('DOMContentLoaded', () => document.querySelectorAll('[data-overview]').forEach(init));
})();
