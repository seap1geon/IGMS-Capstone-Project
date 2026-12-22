/**
 * IGMS · Alerts tab of the FarmManager parcel climate page.
 * Lists the alerts of one parcel and its devices (same look as the farmer alert inbox),
 * with status filter, search, paging and "mark handled / reopen".
 */
(() => {
    'use strict';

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
    const SEVERITY = { Critical: 'Nguy cấp', Warning: 'Cảnh báo', Info: 'Thông tin' };

    const pad = n => String(n).padStart(2, '0');
    const parseUtc = value => {
        if (!value) return null;
        let s = String(value);
        if (s.includes('T') && !/Z$|[+-]\d{2}:?\d{2}$/.test(s)) s += 'Z';
        const d = new Date(s);
        return Number.isNaN(d.getTime()) ? null : d;
    };
    const formatTime = value => {
        const d = parseUtc(value);
        return d ? `${pad(d.getHours())}:${pad(d.getMinutes())} · ${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()}` : '--';
    };
    const escapeHtml = text => String(text ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

    function init(root) {
        const q = name => root.querySelector(`[data-pa="${name}"]`);
        const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
        const badge = document.querySelector('[data-pa-badge]');
        const state = { filter: '', search: '', page: 1, pageSize: 10, total: 0, busy: false, loading: false, pendingLive: false };
        let searchTimer = null;
        let liveTimer = null;

        function scheduleLiveReload() {
            clearTimeout(liveTimer);
            liveTimer = setTimeout(() => {
                if (state.busy || state.loading) {
                    state.pendingLive = true;
                    return;
                }
                void load();
            }, 300);
        }

        root.querySelectorAll('[data-pa-filter]').forEach(btn => btn.addEventListener('click', () => {
            root.querySelectorAll('[data-pa-filter]').forEach(b => b.classList.toggle('is-active', b === btn));
            state.filter = btn.dataset.paFilter;
            state.page = 1;
            load();
        }));
        q('search')?.addEventListener('input', e => {
            clearTimeout(searchTimer);
            searchTimer = setTimeout(() => { state.search = e.target.value.trim(); state.page = 1; load(); }, 300);
        });
        q('refresh')?.addEventListener('click', () => load());
        q('prev')?.addEventListener('click', () => { if (state.page > 1) { state.page--; load(); } });
        q('next')?.addEventListener('click', () => { if (state.page * state.pageSize < state.total) { state.page++; load(); } });

        async function load() {
            if (state.loading) {
                state.pendingLive = true;
                return;
            }
            state.loading = true;
            const params = new URLSearchParams({ page: state.page, pageSize: state.pageSize });
            if (state.filter) params.set('acknowledged', state.filter);
            if (state.search) params.set('q', state.search);
            const url = `${root.dataset.url}${root.dataset.url.includes('?') ? '&' : '?'}${params}`;
            try {
                const res = await fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' }, cache: 'no-store' });
                if (!res.ok) throw new Error();
                render(await res.json());
            } catch {
                q('list').innerHTML = '<div class="ig-list-empty"><i class="bi bi-exclamation-triangle text-warning"></i>Không tải được danh sách cảnh báo. Thử lại sau.</div>';
            } finally {
                state.loading = false;
                if (state.pendingLive) {
                    state.pendingLive = false;
                    scheduleLiveReload();
                }
            }
        }

        function render(data) {
            state.total = data.totalCount;
            q('count-all').textContent = data.allCount;
            q('count-open').textContent = data.openCount;
            q('count-ack').textContent = data.acknowledgedCount;
            if (badge) {
                badge.textContent = data.openCount > 99 ? '99+' : data.openCount;
                badge.classList.toggle('d-none', data.openCount === 0);
            }

            const list = q('list');
            if (!data.items.length) {
                const message = state.search ? 'Không có cảnh báo khớp với từ khóa.'
                    : state.filter === 'false' ? 'Không còn cảnh báo chưa xử lý.'
                    : 'Lô này chưa phát sinh cảnh báo nào.';
                list.innerHTML = `<div class="ig-list-empty"><i class="bi bi-shield-check"></i>${message}</div>`;
            } else {
                list.innerHTML = data.items.map(item).join('');
                list.querySelectorAll('[data-pa-ack]').forEach(btn => btn.addEventListener('click', () => acknowledge(btn)));
            }

            const start = data.totalCount ? (data.page - 1) * data.pageSize + 1 : 0;
            const end = Math.min(data.page * data.pageSize, data.totalCount);
            q('range-text').textContent = data.totalCount ? `Hiển thị ${start}–${end} trên ${data.totalCount} cảnh báo` : '';
            q('prev').disabled = data.page <= 1;
            q('next').disabled = end >= data.totalCount;
        }

        function item(a) {
            const meta = ALERT_META[a.alertType] || { title: a.alertType || 'Cảnh báo', icon: 'bi-exclamation-triangle' };
            const done = a.isAcknowledged;
            const sev = (a.severity || '').toLowerCase();
            const sevChip = a.severity === 'Critical' ? 'ig-chip-red' : a.severity === 'Warning' ? 'ig-chip-amber' : 'ig-chip-blue';
            let detail = '';
            if (a.recoveredAt) detail = `<small>Phục hồi ${formatTime(a.recoveredAt)}</small>`;
            else if (done && a.acknowledgedAt) detail = `<small>Xử lý ${formatTime(a.acknowledgedAt)}</small>`;
            return `
                <div class="ig-list-row ${done ? 'is-done' : ''}" role="row">
                    <div class="ig-row-main" role="cell">
                        <span class="ig-row-icon sev-${escapeHtml(sev)}"><i class="bi ${meta.icon}" aria-hidden="true"></i></span>
                        <div class="ig-row-text">
                            <div class="ig-row-line">
                                <span class="ig-row-title">${escapeHtml(meta.title)}</span>
                                ${a.deviceId ? `<span class="ig-code">${escapeHtml(a.deviceId)}</span>` : ''}
                                <span class="ig-chip ${sevChip}" style="font-size:11px">${SEVERITY[a.severity] || escapeHtml(a.severity)}</span>
                            </div>
                            <span class="ig-row-desc" title="${escapeHtml(a.message)}">${escapeHtml(a.message)}</span>
                        </div>
                    </div>
                    <div class="ig-row-time" role="cell">${formatTime(a.triggeredAt)}${detail}</div>
                    <div role="cell"><span class="ig-chip ${done ? 'ig-chip-green' : 'ig-chip-red'}">${done ? 'Đã xử lý' : 'Chưa xử lý'}</span></div>
                    <div class="ig-row-actions" role="cell">
                        <button type="button" class="ig-btn ig-btn-sm ${done ? '' : 'ig-btn-primary'}" data-pa-ack="${a.id}" data-resolved="${done ? 'false' : 'true'}">
                            <i class="bi ${done ? 'bi-arrow-counterclockwise' : 'bi-check2'}"></i>${done ? 'Mở lại' : 'Đã xử lý'}
                        </button>
                    </div>
                </div>`;
        }

        async function acknowledge(btn) {
            if (state.busy) return;
            state.busy = true;
            btn.disabled = true;
            const body = new URLSearchParams({ parcelId: root.dataset.parcelId, id: btn.dataset.paAck, resolved: btn.dataset.resolved });
            try {
                const res = await fetch(root.dataset.ackUrl, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: { 'Content-Type': 'application/x-www-form-urlencoded', RequestVerificationToken: token },
                    body
                });
                if (!res.ok) throw new Error();
                await load();
            } catch {
                btn.disabled = false;
                alertFallback('Không cập nhật được trạng thái cảnh báo.');
            } finally {
                state.busy = false;
            }
        }

        function alertFallback(message) {
            if (typeof window.igmsToast === 'function') window.igmsToast(message, 'danger');
            else console.warn('IGMS:', message);
        }

        window.addEventListener('igms:alerts-updated', scheduleLiveReload);
        load();
    }

    document.addEventListener('DOMContentLoaded', () => document.querySelectorAll('[data-parcel-alerts]').forEach(init));
})();
