/**
 * IGMS · FarmManager analytics block (Views/FarmManager/_AnalyticsPanel.cshtml).
 * Adapted from the farmer report (farmer-reports.js) for the manager scope:
 * every managed garden, one garden, one parcel. Needs Chart.js (loaded by the page).
 */
(() => {
    'use strict';

    const RANGE_DAYS = { '24h': 1, '7d': 7, '30d': 30 };
    const MAX_DAYS = 92;
    const SERIES = [
        { key: 'soilMoisture', label: 'Độ ẩm đất (%)', unit: '%' },
        { key: 'airTemperature', label: 'Nhiệt độ (°C)', unit: '°C' },
        { key: 'airHumidity', label: 'Ẩm không khí (%)', unit: '%' },
        { key: 'irrigationMinutes', label: 'Tưới tiêu (phút)', unit: ' phút' }
    ];

    const fmt = (value, digits = 1) => value == null || Number.isNaN(Number(value))
        ? '--'
        : Number(value).toLocaleString('vi-VN', { maximumFractionDigits: digits });

    const pad = n => String(n).padStart(2, '0');
    const toInputDate = d => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
    const toViDate = d => `${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()}`;
    const isDark = () => document.documentElement.getAttribute('data-theme') === 'dark';

    // Soft green band for the optimal soil moisture zone (60–75 %), same as the farmer report.
    const optimalZonePlugin = {
        id: 'maOptimalZone',
        beforeDraw(chart) {
            const { ctx, chartArea, scales } = chart;
            const y = scales.y;
            if (!y || !chartArea || !chart.isDatasetVisible(0)) return;
            const top = y.getPixelForValue(75);
            const bottom = y.getPixelForValue(60);
            ctx.save();
            ctx.fillStyle = 'rgba(16, 185, 129, 0.08)';
            ctx.fillRect(chartArea.left, top, chartArea.right - chartArea.left, bottom - top);
            ctx.strokeStyle = 'rgba(16, 185, 129, 0.35)';
            ctx.setLineDash([4, 4]);
            ctx.beginPath();
            ctx.moveTo(chartArea.left, top); ctx.lineTo(chartArea.right, top);
            ctx.moveTo(chartArea.left, bottom); ctx.lineTo(chartArea.right, bottom);
            ctx.stroke();
            ctx.setLineDash([]);
            ctx.font = '600 11px Inter, system-ui, sans-serif';
            ctx.fillStyle = isDark() ? '#6ee7b7' : '#047857';
            ctx.textBaseline = 'bottom';
            ctx.fillText('Tối ưu 60–75%', chartArea.left + 8, top - 3);
            ctx.restore();
        }
    };

    class AnalyticsPanel {
        constructor(root) {
            this.root = root;
            this.urls = {
                scope: root.dataset.scopeUrl,
                summary: root.dataset.summaryUrl,
                series: root.dataset.seriesUrl
            };
            this.lockedParcelId = root.dataset.parcelId ? Number(root.dataset.parcelId) : null;
            this.defaultScopeName = root.dataset.scopeName || 'Tất cả vườn quản lý';
            this.gardens = [];
            this.range = root.dataset.defaultRange || '7d';
            this.from = null;
            this.to = null;
            this.summary = null;
            this.series = null;
            this.chart = null;
            this.requestId = 0;
        }

        el(name) { return this.root.querySelector(`[data-ma="${name}"]`); }
        set(name, text) { this.root.querySelectorAll(`[data-ma="${name}"]`).forEach(node => { node.textContent = text; }); }

        async init() {
            this.bindEvents();
            this.setRange(this.range, false);
            this.initChart();
            if (!this.lockedParcelId) await this.loadScope();
            await this.load();
        }

        bindEvents() {
            this.root.querySelectorAll('[data-ma-range]').forEach(btn =>
                btn.addEventListener('click', () => this.setRange(btn.dataset.maRange, true)));

            const onCustom = () => {
                const from = this.el('from')?.value;
                const to = this.el('to')?.value;
                if (!from || !to) return;
                const start = new Date(`${from}T00:00:00`);
                const end = new Date(`${to}T23:59:59`);
                if (end <= start) { this.showError('Ngày kết thúc phải sau ngày bắt đầu.'); return; }
                if ((end - start) / 86400000 > MAX_DAYS) { this.showError(`Khoảng báo cáo tối đa ${MAX_DAYS} ngày.`); return; }
                this.from = start;
                this.to = end;
                this.load();
            };
            this.el('from')?.addEventListener('change', onCustom);
            this.el('to')?.addEventListener('change', onCustom);

            this.el('garden')?.addEventListener('change', () => { this.fillParcels(); this.load(); });
            this.el('parcel')?.addEventListener('change', () => this.load());
            this.el('export')?.addEventListener('click', () => this.exportCsv());
            this.el('print')?.addEventListener('click', () => window.print());

            this.root.querySelectorAll('[data-ma-series]').forEach(btn => btn.addEventListener('click', () => {
                if (!this.chart) return;
                const index = Number(btn.dataset.maSeries);
                const visible = this.chart.isDatasetVisible(index);
                this.chart.setDatasetVisibility(index, !visible);
                btn.classList.toggle('is-on', !visible);
                btn.setAttribute('aria-pressed', String(!visible));
                this.chart.update();
            }));

            // Re-colour the chart when the user switches light/dark mode.
            new MutationObserver(() => this.applyChartTheme())
                .observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
        }

        setRange(range, reload) {
            this.range = range;
            this.root.querySelectorAll('[data-ma-range]').forEach(btn => {
                btn.classList.toggle('is-active', btn.dataset.maRange === range);
                btn.setAttribute('aria-pressed', String(btn.dataset.maRange === range));
            });
            const custom = this.el('custom');
            custom?.classList.toggle('d-none', range !== 'custom');

            if (range !== 'custom') {
                const end = new Date();
                const start = new Date(end.getTime() - RANGE_DAYS[range] * 86400000);
                this.from = start;
                this.to = end;
            }
            if (this.el('from') && this.from) this.el('from').value = toInputDate(this.from);
            if (this.el('to') && this.to) this.el('to').value = toInputDate(this.to);
            if (reload && range !== 'custom') this.load();
        }

        async loadScope() {
            try {
                const res = await fetch(this.urls.scope, { credentials: 'same-origin', headers: { Accept: 'application/json' } });
                if (!res.ok) throw new Error(res.status);
                const data = await res.json();
                this.gardens = data.gardens || [];
                const select = this.el('garden');
                if (!select) return;
                select.innerHTML = '<option value="">Tất cả vườn</option>' + this.gardens
                    .map(g => `<option value="${g.id}">${escapeHtml(g.name)}</option>`).join('');
                this.fillParcels();
            } catch (err) {
                console.warn('Không tải được danh sách vườn/lô', err);
            }
        }

        fillParcels() {
            const parcelSelect = this.el('parcel');
            if (!parcelSelect) return;
            const gardenId = Number(this.el('garden')?.value || 0);
            const garden = this.gardens.find(g => g.id === gardenId);
            parcelSelect.innerHTML = '<option value="">Tất cả lô</option>' + (garden?.parcels || [])
                .map(p => `<option value="${p.id}">${escapeHtml(p.name)}</option>`).join('');
            parcelSelect.disabled = !garden || garden.parcels.length === 0;
        }

        query() {
            const params = new URLSearchParams({ from: this.from.toISOString(), to: this.to.toISOString() });
            if (this.lockedParcelId) {
                params.set('parcelId', this.lockedParcelId);
            } else {
                const gardenId = this.el('garden')?.value;
                const parcelId = this.el('parcel')?.value;
                if (gardenId) params.set('gardenId', gardenId);
                if (gardenId && parcelId) params.set('parcelId', parcelId);
            }
            return params.toString();
        }

        async load() {
            if (!this.from || !this.to) return;
            const id = ++this.requestId;
            const qs = this.query();
            this.showError(null);
            this.root.classList.add('is-loading');
            this.updatePeriodLabels();
            try {
                const [sumRes, serRes] = await Promise.all([
                    fetch(`${this.urls.summary}?${qs}`, { credentials: 'same-origin', headers: { Accept: 'application/json' } }),
                    fetch(`${this.urls.series}?${qs}`, { credentials: 'same-origin', headers: { Accept: 'application/json' } })
                ]);
                if (id !== this.requestId) return; // a newer filter change won
                if (!sumRes.ok || !serRes.ok) {
                    const body = await (sumRes.ok ? serRes : sumRes).json().catch(() => ({}));
                    throw new Error(body.message || 'Không tải được dữ liệu báo cáo.');
                }
                this.summary = await sumRes.json();
                this.series = await serRes.json();
                this.renderKpis(this.summary);
                this.renderChart(this.series);
                this.updatePeriodLabels();
            } catch (err) {
                if (id === this.requestId) this.showError(err.message || 'Không tải được dữ liệu báo cáo.');
            } finally {
                if (id === this.requestId) this.root.classList.remove('is-loading');
            }
        }

        showError(message) {
            const box = this.el('error');
            if (!box) return;
            box.textContent = message || '';
            box.classList.toggle('d-none', !message);
        }

        scopeName() {
            if (this.summary?.scopeName) return this.summary.scopeName;
            return this.defaultScopeName;
        }

        periodText() {
            if (!this.from || !this.to) return '--';
            if (this.range === '24h') return '24 giờ qua';
            return `${toViDate(this.from)} – ${toViDate(this.to)}`;
        }

        updatePeriodLabels() {
            this.set('period', this.periodText());
            this.set('print-period', this.periodText());
            this.set('scope-label', this.scopeName());
            this.set('print-scope', this.scopeName());
        }

        setTone(name, tone) { const card = this.el(name); if (card) card.dataset.tone = tone; }
        setChip(name, text, state) { const chip = this.el(name); if (!chip) return; chip.textContent = text; chip.dataset.state = state; }
        setWidth(name, pct) { const bar = this.el(name); if (bar) bar.style.width = `${Math.max(0, Math.min(100, pct))}%`; }

        renderKpis(s) {
            const hasData = s.telemetryCount > 0;

            // 1. Microclimate within the ginseng standard
            const optimal = s.optimalClimatePercentage;
            this.set('optimal', fmt(optimal));
            this.setWidth('optimal-bar', optimal ?? 0);
            this.set('samples', `${(s.telemetryCount || 0).toLocaleString('vi-VN')} bản ghi`);
            if (!hasData || optimal == null) { this.setTone('kpi-climate', 'neutral'); this.setChip('optimal-chip', 'Chưa đủ DL', 'muted'); }
            else if (optimal >= 70) { this.setTone('kpi-climate', 'good'); this.setChip('optimal-chip', 'Rất tốt', 'good'); }
            else if (optimal >= 40) { this.setTone('kpi-climate', 'warn'); this.setChip('optimal-chip', 'Cần theo dõi', 'warn'); }
            else { this.setTone('kpi-climate', 'bad'); this.setChip('optimal-chip', 'Cần chú ý', 'bad'); }

            // 2. Soil moisture & temperature
            this.set('soil', s.averageSoilMoisture != null ? `${fmt(s.averageSoilMoisture)}%` : '--');
            this.set('temp', s.averageAirTemperature != null ? `${fmt(s.averageAirTemperature)}°C` : '--');
            this.set('hum', s.averageAirHumidity != null ? `${fmt(s.averageAirHumidity)}%` : '--');
            const soil = s.averageSoilMoisture;
            if (soil == null) this.setChip('soil-zone', 'Chưa có DL', 'muted');
            else if (soil < 60) this.setChip('soil-zone', 'Ẩm thấp', 'warn');
            else if (soil <= 75) this.setChip('soil-zone', 'Tối ưu', 'good');
            else this.setChip('soil-zone', 'Ẩm cao', 'info');
            this.set('range-soil', hasData ? `Ẩm ${fmt(s.minSoilMoisture)}–${fmt(s.maxSoilMoisture)}%` : 'Ẩm --');
            this.set('range-temp', hasData ? `Nhiệt ${fmt(s.minAirTemperature)}–${fmt(s.maxAirTemperature)}°C` : 'Nhiệt --');

            // 3. Irrigation
            const auto = s.autoIrrigationCount || 0;
            const manual = s.manualIrrigationCount || 0;
            const cycles = auto + manual;
            this.set('irr-count', (s.totalIrrigationCount || 0).toLocaleString('vi-VN'));
            this.set('irr-minutes', `${fmt(s.totalIrrigationMinutes || 0)} phút`);
            this.set('irr-auto', `Tự động: ${auto}`);
            this.set('irr-manual', `Thủ công: ${manual}`);
            this.setWidth('irr-auto-bar', cycles ? auto * 100 / cycles : 0);
            this.setWidth('irr-manual-bar', cycles ? manual * 100 / cycles : 0);

            // 4. Alerts & data reliability
            const total = s.alertCount || 0;
            const ack = s.acknowledgedAlertCount || 0;
            const open = total - ack;
            this.set('alerts', total.toLocaleString('vi-VN'));
            this.set('alerts-ack', `Đã xử lý ${ack}/${total}`);
            this.set('quality', `Dữ liệu hợp lệ ${s.sensorDataQuality != null ? fmt(s.sensorDataQuality) : '--'}%`);
            this.setWidth('alerts-bar', total ? ack * 100 / total : 100);
            if (total === 0) { this.setTone('kpi-alerts', 'good'); this.setChip('alerts-open', 'Ổn định', 'good'); }
            else if (open === 0) { this.setTone('kpi-alerts', 'good'); this.setChip('alerts-open', 'Đã xử lý hết', 'good'); }
            else { this.setTone('kpi-alerts', s.criticalAlertCount > 0 ? 'bad' : 'warn'); this.setChip('alerts-open', `${open} chưa xử lý`, s.criticalAlertCount > 0 ? 'bad' : 'warn'); }
        }

        initChart() {
            const canvas = this.el('canvas');
            if (!canvas || !window.Chart) return;
            this.chart = new Chart(canvas.getContext('2d'), {
                type: 'line',
                plugins: [optimalZonePlugin],
                data: {
                    labels: [],
                    datasets: [
                        { type: 'line', label: SERIES[0].label, data: [], borderColor: '#10b981', backgroundColor: 'rgba(16,185,129,.08)', borderWidth: 2.5, fill: true, tension: .35, pointRadius: 2, pointHoverRadius: 5, yAxisID: 'y', order: 1, spanGaps: false },
                        { type: 'line', label: SERIES[1].label, data: [], borderColor: '#f59e0b', backgroundColor: 'transparent', borderWidth: 2.5, tension: .35, pointRadius: 2, pointHoverRadius: 5, yAxisID: 'y1', order: 2, spanGaps: false },
                        { type: 'line', label: SERIES[2].label, data: [], borderColor: '#38bdf8', backgroundColor: 'transparent', borderWidth: 2, borderDash: [5, 4], tension: .35, pointRadius: 1.5, pointHoverRadius: 4, yAxisID: 'y', order: 3, spanGaps: false },
                        { type: 'bar', label: SERIES[3].label, data: [], backgroundColor: 'rgba(59,130,246,.55)', borderColor: '#2563eb', borderWidth: 1, borderRadius: 4, maxBarThickness: 18, yAxisID: 'yIrr', order: 4 }
                    ]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    interaction: { mode: 'index', intersect: false },
                    plugins: {
                        legend: { display: false },
                        tooltip: {
                            backgroundColor: '#0f172a', padding: 10, cornerRadius: 8,
                            callbacks: {
                                label(ctx) {
                                    const v = ctx.parsed.y;
                                    if (v == null || Number.isNaN(v)) return ` ${ctx.dataset.label}: không có dữ liệu`;
                                    return ` ${ctx.dataset.label}: ${fmt(v)}${SERIES[ctx.datasetIndex].unit}`;
                                }
                            }
                        }
                    },
                    scales: {
                        x: { grid: { display: false }, ticks: { maxTicksLimit: 12, autoSkip: true, maxRotation: 0 } },
                        y: { position: 'left', min: 0, max: 100, title: { display: true, text: 'Độ ẩm (%)' }, ticks: { callback: v => `${v}%` } },
                        y1: { position: 'right', suggestedMin: 10, suggestedMax: 35, grid: { drawOnChartArea: false }, title: { display: true, text: 'Nhiệt độ (°C)' }, ticks: { callback: v => `${v}°` } },
                        yIrr: { display: false, min: 0, max: 30, grid: { drawOnChartArea: false } }
                    }
                }
            });
            this.applyChartTheme();
        }

        applyChartTheme() {
            if (!this.chart) return;
            const dark = isDark();
            const text = dark ? '#94a3b8' : '#64748b';
            const grid = dark ? 'rgba(148,163,184,.12)' : 'rgba(226,232,240,.7)';
            const { scales } = this.chart.options;
            ['x', 'y', 'y1'].forEach(key => {
                scales[key].ticks.color = key === 'y1' ? '#f59e0b' : text;
                if (scales[key].title) scales[key].title.color = key === 'y1' ? '#f59e0b' : text;
                if (key !== 'x' && key !== 'y1') scales[key].grid = { color: grid };
            });
            this.chart.update('none');
        }

        renderChart(series) {
            const points = series?.points || [];
            const hasData = points.some(p => p.samples > 0) || points.some(p => p.irrigationMinutes > 0);
            this.set('granularity', series?.granularity === 'hour' ? 'giờ' : 'ngày');
            this.el('canvas-wrap')?.classList.toggle('d-none', !hasData);
            this.el('empty')?.classList.toggle('d-none', hasData);
            if (!this.chart || !hasData) return;

            this.chart.data.labels = points.map(p => p.label);
            SERIES.forEach((serie, index) => {
                this.chart.data.datasets[index].data = points.map(p => p[serie.key] ?? null);
            });
            const maxIrr = Math.max(0, ...points.map(p => p.irrigationMinutes || 0));
            this.chart.options.scales.yIrr.max = Math.max(10, Math.ceil(maxIrr * 3));
            this.chart.update();
        }

        exportCsv() {
            if (!this.summary || !this.series) { this.showError('Chưa có dữ liệu để xuất.'); return; }
            const s = this.summary;
            const csvCell = v => {
                const text = v == null ? '' : String(v);
                return /[",\n;]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
            };
            const num = v => (v == null ? '' : String(v));
            const rows = [
                ['BÁO CÁO VI KHÍ HẬU VÀ VẬN HÀNH TƯỚI - IGMS'],
                ['Phạm vi', s.scopeName],
                ['Thời gian', this.periodText()],
                ['Số vườn', s.gardenCount, 'Số lô', s.parcelCount, 'Số thiết bị', s.deviceCount],
                [],
                ['Chỉ số tổng hợp', 'Giá trị'],
                ['Vi khí hậu đạt chuẩn (%)', num(s.optimalClimatePercentage)],
                ['Độ ẩm đất TB (%)', num(s.averageSoilMoisture)],
                ['Độ ẩm đất thấp nhất / cao nhất (%)', `${num(s.minSoilMoisture)} / ${num(s.maxSoilMoisture)}`],
                ['Nhiệt độ TB (°C)', num(s.averageAirTemperature)],
                ['Nhiệt độ thấp nhất / cao nhất (°C)', `${num(s.minAirTemperature)} / ${num(s.maxAirTemperature)}`],
                ['Độ ẩm không khí TB (%)', num(s.averageAirHumidity)],
                ['Số lần tưới (tự động / thủ công)', `${s.totalIrrigationCount} (${s.autoIrrigationCount} / ${s.manualIrrigationCount})`],
                ['Tổng thời lượng tưới yêu cầu (phút)', num(s.totalIrrigationMinutes)],
                ['Cảnh báo (đã xử lý / tổng)', `${s.acknowledgedAlertCount} / ${s.alertCount}`],
                ['Dữ liệu cảm biến hợp lệ (%)', num(s.sensorDataQuality)],
                ['Số bản ghi cảm biến', s.telemetryCount],
                [],
                ['Thời điểm', 'Độ ẩm đất (%)', 'Nhiệt độ (°C)', 'Độ ẩm không khí (%)', 'Ánh sáng (lux)', 'Tưới (phút)', 'Số mẫu'],
                ...this.series.points.map(p => [p.label, num(p.soilMoisture), num(p.airTemperature), num(p.airHumidity), num(p.lightLux), num(p.irrigationMinutes), p.samples])
            ];
            const csv = '﻿' + rows.map(r => r.map(csvCell).join(',')).join('\r\n');
            const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a');
            const slug = (s.scopeName || 'bao-cao').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D')
                .replace(/[^a-zA-Z0-9]+/g, '_').replace(/^_|_$/g, '');
            a.href = url;
            a.download = `BaoCao_ViKhiHau_${slug}_${toInputDate(this.from)}_${toInputDate(this.to)}.csv`;
            document.body.appendChild(a);
            a.click();
            a.remove();
            URL.revokeObjectURL(url);
        }
    }

    function escapeHtml(text) {
        return String(text ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    }

    document.addEventListener('DOMContentLoaded', () => {
        document.querySelectorAll('[data-manager-analytics]').forEach(root => {
            const panel = new AnalyticsPanel(root);
            root.igmsAnalytics = panel;
            panel.init();
        });
    });
})();
