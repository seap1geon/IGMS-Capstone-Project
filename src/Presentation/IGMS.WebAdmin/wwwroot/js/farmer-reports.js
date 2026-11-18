/**
 * IGMS Farmer Reports & Agronomy Analytics
 * Pure Vanilla JS (ES6+) with Chart.js
 */
(() => {
    'use strict';

    // State management
    const state = {
        gardenId: null,
        gardenName: '',
        scope: 'all', // 'all', 'parcel:{id}', 'device:{code}'
        range: '7d', // '24h', '7d', '30d', 'custom'
        fromDate: null,
        toDate: null,
        chart: null,
        rawPoints: [],
        summary: null,
        parcels: [],
        devices: []
    };

    // DOM Elements
    const elements = {
        scopeSelect: document.getElementById('reportScopeSelect'),
        scopeParcelsGroup: document.getElementById('scopeParcelsGroup'),
        scopeDevicesGroup: document.getElementById('scopeDevicesGroup'),
        fromDateInput: document.getElementById('reportFromDate'),
        toDateInput: document.getElementById('reportToDate'),
        timeRangeButtons: document.querySelectorAll('.time-range-btn'),
        seriesToggleButtons: document.querySelectorAll('.series-toggle-btn'),
        btnExportCsv: document.getElementById('btnExportCsv'),
        chartCanvas: document.getElementById('reportClimateChart'),

        // KPIs
        kpiOptimalClimate: document.getElementById('kpiOptimalClimate'),
        kpiAvgSoilTemp: document.getElementById('kpiAvgSoilTemp'),
        kpiMinMaxSoilTemp: document.getElementById('kpiMinMaxSoilTemp'),
        kpiIrrigationTotal: document.getElementById('kpiIrrigationTotal'),
        kpiIrrigationRatio: document.getElementById('kpiIrrigationRatio'),
        kpiAlertReliability: document.getElementById('kpiAlertReliability'),
        kpiAlertDetail: document.getElementById('kpiAlertDetail'),

        // Tables & Insights
        parcelComparisonBody: document.getElementById('parcelComparisonBody'),
        smartInsightsList: document.getElementById('smartInsightsList'),
        recentIrrigationBody: document.getElementById('recentIrrigationBody'),

        // Print & Titles
        reportGardenName: document.getElementById('reportGardenName'),
        printGardenName: document.getElementById('printGardenName'),
        printScopeName: document.getElementById('printScopeName'),
        printPeriod: document.getElementById('printPeriod')
    };

    // Format Helpers
    const formatNumber = (num, decimals = 1) => {
        if (num == null || isNaN(num)) return '--';
        return Number(num).toLocaleString('vi-VN', {
            minimumFractionDigits: 0,
            maximumFractionDigits: decimals
        });
    };

    const formatDateForInput = (date) => {
        const d = new Date(date);
        const month = String(d.getMonth() + 1).padStart(2, '0');
        const day = String(d.getDate()).padStart(2, '0');
        return `${d.getFullYear()}-${month}-${day}`;
    };

    const formatDateTimeVi = (dateStr, includeTime = true) => {
        if (!dateStr) return '--';
        const d = new Date(dateStr);
        if (isNaN(d.getTime())) return '--';
        const day = String(d.getDate()).padStart(2, '0');
        const month = String(d.getMonth() + 1).padStart(2, '0');
        const year = d.getFullYear();
        if (!includeTime) return `${day}/${month}/${year}`;
        const hours = String(d.getHours()).padStart(2, '0');
        const minutes = String(d.getMinutes()).padStart(2, '0');
        return `${hours}:${minutes} ${day}/${month}`;
    };

    // Set time range helper
    function setDateRange(range) {
        state.range = range;
        const now = new Date();
        const end = new Date(now);
        const start = new Date(now);

        if (range === '24h') {
            start.setHours(start.getHours() - 24);
        } else if (range === '7d') {
            start.setDate(start.getDate() - 7);
        } else if (range === '30d') {
            start.setDate(start.getDate() - 30);
        }

        state.fromDate = start;
        state.toDate = end;

        if (elements.fromDateInput && elements.toDateInput) {
            elements.fromDateInput.value = formatDateForInput(start);
            elements.toDateInput.value = formatDateForInput(end);
        }

        elements.timeRangeButtons.forEach(btn => {
            if (btn.dataset.range === range) {
                btn.classList.add('active');
            } else {
                btn.classList.remove('active');
            }
        });

        updatePrintHeader();
    }

    function updatePrintHeader() {
        if (elements.printPeriod && state.fromDate && state.toDate) {
            elements.printPeriod.textContent = `${formatDateTimeVi(state.fromDate, false)} – ${formatDateTimeVi(state.toDate, false)}`;
        }
        if (elements.printScopeName && elements.scopeSelect) {
            const selectedText = elements.scopeSelect.options[elements.scopeSelect.selectedIndex]?.text || 'Toàn bộ vườn';
            elements.printScopeName.textContent = selectedText.replace(/^[^\w\s]+/, '').trim();
        }
    }

    // Chart.js Optimal Zone Plugin for 60% - 75% Soil Moisture
    const optimalSoilZonePlugin = {
        id: 'optimalSoilZone',
        beforeDraw(chart) {
            const { ctx, chartArea, scales } = chart;
            const yScale = scales.y;
            if (!yScale || !chartArea) return;

            const top = yScale.getPixelForValue(75);
            const bottom = yScale.getPixelForValue(60);

            ctx.save();
            // Light green highlight background for 60% - 75%
            ctx.fillStyle = 'rgba(16, 185, 129, 0.08)';
            ctx.fillRect(chartArea.left, top, chartArea.right - chartArea.left, bottom - top);

            // Subtle dashed borders
            ctx.strokeStyle = 'rgba(16, 185, 129, 0.35)';
            ctx.lineWidth = 1;
            ctx.setLineDash([4, 4]);
            ctx.beginPath();
            ctx.moveTo(chartArea.left, top);
            ctx.lineTo(chartArea.right, top);
            ctx.moveTo(chartArea.left, bottom);
            ctx.lineTo(chartArea.right, bottom);
            ctx.stroke();

            // Watermark text in upper right corner of band
            ctx.fillStyle = 'rgba(5, 150, 105, 0.65)';
            ctx.font = '600 11px Inter, system-ui, sans-serif';
            ctx.textAlign = 'right';
            ctx.fillText('Ngưỡng tối ưu sâm Ngọc Linh (60% – 75%)', chartArea.right - 8, top + 14);
            ctx.restore();
        }
    };

    // Initialize Multiaxis Chart
    function initChart() {
        if (!elements.chartCanvas || !window.Chart) return;

        const ctx = elements.chartCanvas.getContext('2d');
        state.chart = new Chart(ctx, {
            type: 'line',
            plugins: [optimalSoilZonePlugin],
            data: {
                labels: [],
                datasets: [
                    {
                        type: 'line',
                        label: 'Độ ẩm đất (%)',
                        data: [],
                        borderColor: '#10b981',
                        backgroundColor: 'rgba(16, 185, 129, 0.08)',
                        borderWidth: 2.5,
                        fill: true,
                        tension: 0.35,
                        pointRadius: 2.5,
                        pointHoverRadius: 6,
                        pointBackgroundColor: '#10b981',
                        yAxisID: 'y',
                        order: 1
                    },
                    {
                        type: 'line',
                        label: 'Nhiệt độ (°C)',
                        data: [],
                        borderColor: '#f59e0b',
                        backgroundColor: 'rgba(245, 158, 11, 0.05)',
                        borderWidth: 2.5,
                        fill: false,
                        tension: 0.35,
                        pointRadius: 2.5,
                        pointHoverRadius: 6,
                        pointBackgroundColor: '#f59e0b',
                        yAxisID: 'y1',
                        order: 2
                    },
                    {
                        type: 'line',
                        label: 'Ẩm không khí (%)',
                        data: [],
                        borderColor: '#38bdf8',
                        backgroundColor: 'transparent',
                        borderWidth: 2,
                        borderDash: [5, 4],
                        fill: false,
                        tension: 0.35,
                        pointRadius: 2,
                        pointHoverRadius: 5,
                        pointBackgroundColor: '#38bdf8',
                        yAxisID: 'y',
                        order: 3
                    },
                    {
                        type: 'bar',
                        label: 'Tưới tiêu (Phút)',
                        data: [],
                        backgroundColor: 'rgba(59, 130, 246, 0.55)',
                        borderColor: '#2563eb',
                        borderWidth: 1,
                        borderRadius: 4,
                        barThickness: 12,
                        maxBarThickness: 24,
                        yAxisID: 'y2',
                        order: 4
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: {
                    mode: 'index',
                    intersect: false
                },
                plugins: {
                    legend: {
                        display: false // Use custom pill buttons in card header
                    },
                    tooltip: {
                        backgroundColor: '#0f172a',
                        titleFont: { family: 'Inter', size: 12, weight: 'bold' },
                        bodyFont: { family: 'Inter', size: 12 },
                        padding: 12,
                        cornerRadius: 10,
                        callbacks: {
                            label(context) {
                                const label = context.dataset.label || '';
                                const val = Number(context.parsed.y);
                                if (isNaN(val)) return '';
                                if (context.datasetIndex === 0 || context.datasetIndex === 2) {
                                    return ` ${label}: ${val.toFixed(1)}%`;
                                } else if (context.datasetIndex === 1) {
                                    return ` ${label}: ${val.toFixed(1)}°C`;
                                } else if (context.datasetIndex === 3) {
                                    return ` ${label}: ${val.toFixed(1)} phút`;
                                }
                                return ` ${label}: ${val}`;
                            }
                        }
                    }
                },
                scales: {
                    x: {
                        grid: {
                            display: false
                        },
                        ticks: {
                            font: { family: 'Inter', size: 11 },
                            color: '#64748b',
                            maxTicksLimit: 12
                        }
                    },
                    y: {
                        type: 'linear',
                        display: true,
                        position: 'left',
                        min: 20,
                        max: 100,
                        title: {
                            display: true,
                            text: 'Độ ẩm (%)',
                            font: { family: 'Inter', size: 11, weight: '500' },
                            color: '#64748b'
                        },
                        grid: {
                            color: 'rgba(226, 232, 240, 0.6)'
                        },
                        ticks: {
                            font: { family: 'Inter', size: 11 },
                            color: '#64748b',
                            callback: value => value + '%'
                        }
                    },
                    y1: {
                        type: 'linear',
                        display: true,
                        position: 'right',
                        min: 10,
                        max: 40,
                        title: {
                            display: true,
                            text: 'Nhiệt độ (°C)',
                            font: { family: 'Inter', size: 11, weight: '500' },
                            color: '#f59e0b'
                        },
                        grid: {
                            drawOnChartArea: false
                        },
                        ticks: {
                            font: { family: 'Inter', size: 11 },
                            color: '#f59e0b',
                            callback: value => value + '°C'
                        }
                    },
                    y2: {
                        type: 'linear',
                        display: false, // Hidden axis scale to keep layout neat; tooltips show minutes
                        min: 0,
                        max: 60,
                        grid: {
                            drawOnChartArea: false
                        }
                    }
                }
            }
        });
    }

    // Toggle series visibility
    function setupSeriesToggles() {
        elements.seriesToggleButtons.forEach(btn => {
            btn.addEventListener('click', () => {
                const datasetIndex = parseInt(btn.dataset.dataset, 10);
                if (!state.chart || isNaN(datasetIndex)) return;

                const isVisible = state.chart.isDatasetVisible(datasetIndex);
                state.chart.setDatasetVisibility(datasetIndex, !isVisible);
                state.chart.update();

                if (!isVisible) {
                    btn.classList.add('active');
                } else {
                    btn.classList.remove('active');
                }
            });
        });
    }

    // Load Scope Dropdown Options (Parcels & Devices) from DashboardData
    async function loadScopeOptions() {
        try {
            const res = await fetch('/Farmer/DashboardData', { credentials: 'same-origin' });
            if (!res.ok) return;
            const data = await res.json();

            if (data.gardenName) {
                state.gardenName = data.gardenName;
                if (elements.reportGardenName) elements.reportGardenName.textContent = data.gardenName;
                if (elements.printGardenName) elements.printGardenName.textContent = data.gardenName;
            }

            state.parcels = data.parcels || [];
            state.devices = data.devices || [];

            // Populate Parcels
            if (elements.scopeParcelsGroup) {
                elements.scopeParcelsGroup.innerHTML = '';
                state.parcels.forEach(p => {
                    const opt = document.createElement('option');
                    opt.value = `parcel:${p.id}`;
                    opt.textContent = `🌱 ${p.name} (${p.totalDevices || 0} trạm)`;
                    elements.scopeParcelsGroup.appendChild(opt);
                });
            }

            // Populate Devices
            if (elements.scopeDevicesGroup) {
                elements.scopeDevicesGroup.innerHTML = '';
                state.devices.forEach(d => {
                    const opt = document.createElement('option');
                    opt.value = `device:${d.deviceCode}`;
                    const parcelTag = d.parcelName ? ` - ${d.parcelName}` : '';
                    opt.textContent = `📟 ${d.deviceCode}${parcelTag}`;
                    elements.scopeDevicesGroup.appendChild(opt);
                });
            }
        } catch (err) {
            console.warn('Unable to load scope list:', err);
        }
    }

    // Parse Scope into query params
    function getScopeParams() {
        const val = elements.scopeSelect ? elements.scopeSelect.value : state.scope;
        let parcelId = null;
        let deviceId = null;

        if (val.startsWith('parcel:')) {
            parcelId = parseInt(val.split(':')[1], 10);
        } else if (val.startsWith('device:')) {
            deviceId = val.split(':')[1];
        }
        return { parcelId, deviceId };
    }

    // Fetch and render report data
    async function loadReportData() {
        const { parcelId, deviceId } = getScopeParams();
        const fromIso = state.fromDate ? state.fromDate.toISOString() : '';
        const toIso = state.toDate ? state.toDate.toISOString() : '';

        let envUrl = `/Farmer/EnvironmentReport?from=${encodeURIComponent(fromIso)}&to=${encodeURIComponent(toIso)}`;
        let sumUrl = `/Farmer/ReportSummary?from=${encodeURIComponent(fromIso)}&to=${encodeURIComponent(toIso)}`;

        if (parcelId) {
            envUrl += `&parcelId=${parcelId}`;
            sumUrl += `&parcelId=${parcelId}`;
        }
        if (deviceId) {
            envUrl += `&deviceId=${encodeURIComponent(deviceId)}`;
            sumUrl += `&deviceId=${encodeURIComponent(deviceId)}`;
        }

        updatePrintHeader();

        try {
            // Concurrent fetch
            const [envRes, sumRes] = await Promise.all([
                fetch(envUrl, { credentials: 'same-origin' }),
                fetch(sumUrl, { credentials: 'same-origin' })
            ]);

            if (envRes.ok) {
                state.rawPoints = await envRes.json();
                renderChart(state.rawPoints);
            }

            if (sumRes.ok) {
                state.summary = await sumRes.json();
                renderKPIs(state.summary);
                renderParcelComparisons(state.summary.parcelComparisons);
                renderRecentIrrigations(state.summary.recentIrrigations);
                renderSmartInsights(state.summary.smartInsights);
            }
        } catch (err) {
            console.error('Lỗi khi tải dữ liệu báo cáo:', err);
        }
    }

    // Render Chart
    function renderChart(points) {
        if (!state.chart || !points) return;

        const isShort = state.range === '24h';
        state.chart.data.labels = points.map(p => {
            const d = new Date(p.date);
            if (isShort) {
                return `${String(d.getHours()).padStart(2, '0')}:00`;
            }
            return `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}`;
        });

        state.chart.data.datasets[0].data = points.map(p => p.soilMoisture);
        state.chart.data.datasets[1].data = points.map(p => p.airTemperature);
        state.chart.data.datasets[2].data = points.map(p => p.airHumidity);
        state.chart.data.datasets[3].data = points.map(p => p.irrigationMinutes || 0);

        state.chart.update();
    }

    // Render KPIs
    function renderKPIs(summary) {
        if (!summary) return;

        // KPI 1: Optimal Climate
        if (elements.kpiOptimalClimate) {
            elements.kpiOptimalClimate.textContent = summary.optimalClimatePercentage != null
                ? `${formatNumber(summary.optimalClimatePercentage)}%`
                : '--%';
        }

        // KPI 2: Soil & Temp Avg
        if (elements.kpiAvgSoilTemp) {
            const soilStr = summary.averageSoilMoisture != null ? `${formatNumber(summary.averageSoilMoisture)}%` : '--%';
            const tempStr = summary.averageAirTemperature != null ? `${formatNumber(summary.averageAirTemperature)}°C` : '--°C';
            elements.kpiAvgSoilTemp.textContent = `${soilStr} • ${tempStr}`;
        }
        if (elements.kpiMinMaxSoilTemp) {
            elements.kpiMinMaxSoilTemp.textContent = `Ẩm: ${formatNumber(summary.minSoilMoisture)}% – ${formatNumber(summary.maxSoilMoisture)}% | Nhiệt: ${formatNumber(summary.minAirTemperature)}°C – ${formatNumber(summary.maxAirTemperature)}°C`;
        }

        // KPI 3: Irrigation
        if (elements.kpiIrrigationTotal) {
            const count = summary.totalIrrigationCount || 0;
            const mins = summary.totalIrrigationMinutes || 0;
            elements.kpiIrrigationTotal.textContent = `${count} lần • ${formatNumber(mins)} phút`;
        }
        if (elements.kpiIrrigationRatio) {
            const autoC = summary.autoIrrigationCount || 0;
            const manC = summary.manualIrrigationCount || 0;
            elements.kpiIrrigationRatio.textContent = `Tự động: ${autoC} lần | Thủ công: ${manC} lần`;
        }

        // KPI 4: Alerts & Reliability
        if (elements.kpiAlertReliability) {
            const alerts = summary.alertCount || 0;
            const quality = summary.sensorDataQuality != null ? `${formatNumber(summary.sensorDataQuality)}%` : '--%';
            elements.kpiAlertReliability.textContent = `${alerts} cảnh báo • ${quality}`;
        }
        if (elements.kpiAlertDetail) {
            const ack = summary.acknowledgedAlertCount || 0;
            const total = summary.alertCount || 0;
            const telemetry = summary.telemetryCount ? summary.telemetryCount.toLocaleString('vi-VN') : '0';
            elements.kpiAlertDetail.textContent = `Đã xử lý: ${ack}/${total} | ${telemetry} bản ghi`;
        }
    }

    // Render Parcel Comparisons Table
    function renderParcelComparisons(comparisons) {
        if (!elements.parcelComparisonBody) return;

        if (!comparisons || comparisons.length === 0) {
            elements.parcelComparisonBody.innerHTML = `
                <tr><td colspan="7" class="text-center text-muted py-4">Chưa có thông tin so sánh các lô canh tác.</td></tr>
            `;
            return;
        }

        const currentScope = elements.scopeSelect ? elements.scopeSelect.value : 'all';

        elements.parcelComparisonBody.innerHTML = comparisons.map(p => {
            const isLowest = p.isLowestSoil;
            const isActive = currentScope === `parcel:${p.parcelId}`;
            const rowClass = `parcel-table-row ${isActive ? 'active-parcel' : ''} ${isLowest ? 'border-start border-3 border-warning' : ''}`;

            let statusBadge = '<span class="badge bg-success-subtle text-success border border-success-subtle rounded-pill">Tối ưu</span>';
            if (p.status === 'Độ ẩm thấp') {
                statusBadge = '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill">Độ ẩm thấp</span>';
            } else if (p.status === 'Độ ẩm cao') {
                statusBadge = '<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle rounded-pill">Độ ẩm cao</span>';
            } else if (p.status === 'Nhiệt độ cao') {
                statusBadge = '<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill">Nhiệt độ cao</span>';
            } else if (p.status === 'Chưa có dữ liệu') {
                statusBadge = '<span class="badge bg-secondary-subtle text-secondary border border-secondary-subtle rounded-pill">Chưa có dữ liệu</span>';
            }

            const lowestBadge = isLowest ? '<span class="badge bg-warning text-dark rounded-pill ms-1.5" style="font-size: 0.68rem;">Ẩm thấp nhất</span>' : '';

            return `
                <tr class="${rowClass}" data-parcel-id="${p.parcelId}" title="Nhấp để lọc phân tích theo ${p.parcelName}">
                    <td class="fw-semibold text-dark">
                        <i class="bi bi-geo-alt-fill text-success me-1"></i>
                        <span>${p.parcelName}</span>
                        ${lowestBadge}
                    </td>
                    <td class="text-center text-muted">${p.deviceCount} trạm</td>
                    <td class="text-end fw-semibold font-tabular text-dark">${p.averageSoilMoisture != null ? `${formatNumber(p.averageSoilMoisture)}%` : '--'}</td>
                    <td class="text-end font-tabular text-secondary">${p.averageAirTemperature != null ? `${formatNumber(p.averageAirTemperature)}°C` : '--'}</td>
                    <td class="text-center font-tabular text-secondary">${p.irrigationCount} lần (${formatNumber(p.irrigationMinutes)}p)</td>
                    <td class="text-center font-tabular">${p.alertCount > 0 ? `<span class="badge bg-danger-subtle text-danger rounded-pill">${p.alertCount}</span>` : '<span class="text-muted">0</span>'}</td>
                    <td class="text-center">${statusBadge}</td>
                </tr>
            `;
        }).join('');

        // Attach click listeners to rows for instant scope filtering
        elements.parcelComparisonBody.querySelectorAll('.parcel-table-row').forEach(row => {
            row.addEventListener('click', () => {
                const parcelId = row.dataset.parcelId;
                if (!parcelId || !elements.scopeSelect) return;
                elements.scopeSelect.value = `parcel:${parcelId}`;
                loadReportData();
            });
        });
    }

    // Render Smart Insights
    function renderSmartInsights(insights) {
        if (!elements.smartInsightsList) return;

        if (!insights || insights.length === 0) {
            elements.smartInsightsList.innerHTML = '<li class="text-muted">Chưa có nhận xét nào trong khoảng thời gian này.</li>';
            return;
        }

        const icons = [
            'bi-patch-check-fill text-success',
            'bi-droplet-half text-primary',
            'bi-lightbulb-fill text-warning'
        ];

        elements.smartInsightsList.innerHTML = insights.map((text, idx) => {
            const iconClass = icons[idx % icons.length];
            return `
                <li class="d-flex align-items-start gap-2.5 p-2 rounded-3 bg-light/60">
                    <i class="bi ${iconClass} fs-6 mt-0.5 flex-shrink-0"></i>
                    <span class="text-secondary" style="font-size: 0.82rem;">${text}</span>
                </li>
            `;
        }).join('');
    }

    // Render Recent 5 Irrigations
    function renderRecentIrrigations(recent) {
        if (!elements.recentIrrigationBody) return;

        if (!recent || recent.length === 0) {
            elements.recentIrrigationBody.innerHTML = '<tr><td colspan="5" class="text-center text-muted py-3">Không có chu kỳ tưới nào trong kỳ.</td></tr>';
            return;
        }

        elements.recentIrrigationBody.innerHTML = recent.map(cmd => {
            const timeStr = formatDateTimeVi(cmd.commandSentAt);
            const location = cmd.parcelName || cmd.deviceId || 'Toàn vườn';
            const duration = cmd.durationSec >= 60 ? `${Math.round(cmd.durationSec / 60)} phút` : `${cmd.durationSec} giây`;
            const sourceBadge = cmd.commandSource === 'Automatic'
                ? '<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle rounded-pill">Tự động</span>'
                : '<span class="badge bg-secondary-subtle text-secondary border border-secondary-subtle rounded-pill">Thủ công</span>';

            const statusBadge = cmd.status === 'SUCCESS' || cmd.status === 'Acknowledged'
                ? '<span class="text-success fw-semibold"><i class="bi bi-check2-circle me-1"></i>Thành công</span>'
                : `<span class="text-muted">${cmd.status}</span>`;

            return `
                <tr class="border-bottom">
                    <td class="text-nowrap font-tabular text-secondary">${timeStr}</td>
                    <td class="fw-medium text-dark text-truncate" style="max-width: 120px;" title="${location}">${location}</td>
                    <td class="text-center font-tabular text-dark">${duration}</td>
                    <td class="text-center">${sourceBadge}</td>
                    <td class="text-end small">${statusBadge}</td>
                </tr>
            `;
        }).join('');
    }

    // Export CSV with UTF-8 BOM
    function exportCsv() {
        if (!state.rawPoints || state.rawPoints.length === 0) {
            alert('Không có dữ liệu vi khí hậu để xuất CSV.');
            return;
        }

        const bom = '\uFEFF';
        let csv = bom + 'Thời Gian,Độ Ẩm Đất (%),Nhiệt Độ (°C),Độ Ẩm Không Khí (%),Cường Độ Sáng (Lux),Thời Lượng Tưới (Phút)\n';

        state.rawPoints.forEach(p => {
            const d = new Date(p.date);
            const dateStr = state.range === '24h'
                ? `${String(d.getHours()).padStart(2, '0')}:00 ${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}`
                : `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}`;

            csv += `"${dateStr}",${p.soilMoisture},${p.airTemperature},${p.airHumidity},${p.lightLux},${p.irrigationMinutes || 0}\n`;
        });

        const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        const scopeClean = (elements.scopeSelect?.value || 'toan_vuon').replace(/[:*?"<>|]/g, '_');
        a.href = url;
        a.download = `BaoCao_ViKhiHau_${scopeClean}_${formatDateForInput(state.fromDate)}_${formatDateForInput(state.toDate)}.csv`;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    }

    // Event Listeners Initialization
    function setupEvents() {
        // Scope Select Change
        if (elements.scopeSelect) {
            elements.scopeSelect.addEventListener('change', () => {
                loadReportData();
            });
        }

        // Time Range Pills
        elements.timeRangeButtons.forEach(btn => {
            btn.addEventListener('click', () => {
                const range = btn.dataset.range;
                if (!range) return;
                setDateRange(range);
                loadReportData();
            });
        });

        // Date Inputs Change
        const onCustomDateChange = () => {
            if (!elements.fromDateInput || !elements.toDateInput) return;
            const fromVal = elements.fromDateInput.value;
            const toVal = elements.toDateInput.value;
            if (fromVal && toVal) {
                state.fromDate = new Date(fromVal + 'T00:00:00');
                state.toDate = new Date(toVal + 'T23:59:59');
                state.range = 'custom';
                elements.timeRangeButtons.forEach(b => b.classList.remove('active'));
                loadReportData();
            }
        };

        if (elements.fromDateInput) elements.fromDateInput.addEventListener('change', onCustomDateChange);
        if (elements.toDateInput) elements.toDateInput.addEventListener('change', onCustomDateChange);

        // Export CSV Button
        if (elements.btnExportCsv) {
            elements.btnExportCsv.addEventListener('click', exportCsv);
        }
    }

    // Lifecycle Boot
    document.addEventListener('DOMContentLoaded', async () => {
        initChart();
        setupSeriesToggles();
        setupEvents();
        setDateRange('7d'); // Default to 7 days for balanced insights
        await loadScopeOptions();
        await loadReportData();
    });

})();
