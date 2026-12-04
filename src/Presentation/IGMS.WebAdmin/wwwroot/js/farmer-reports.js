/**
 * IGMS Farmer Reports & Agronomy Analytics
 * Pure Vanilla JS (ES6+) with Chart.js & Choices.js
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
        devices: [],
        scopeChoicesInstance: null,
        timeChoicesInstance: null
    };

    // DOM Elements
    const elements = {
        scopeFilter: document.getElementById('reportScopeFilter'),
        timeRangeFilter: document.getElementById('reportTimeRangeFilter'),
        customDateRangeContainer: document.getElementById('customDateRangeContainer'),
        fromDateInput: document.getElementById('reportFromDate'),
        toDateInput: document.getElementById('reportToDate'),
        seriesToggleButtons: document.querySelectorAll('.series-toggle-btn'),
        btnExportCsv: document.getElementById('btnExportCsv'),

        // Chart & Empty State
        chartCanvas: document.getElementById('reportClimateChart'),
        chartCanvasWrapper: document.getElementById('chartCanvasWrapper'),
        chartEmptyState: document.getElementById('chartEmptyState'),

        // KPIs (Bento IoT Micro-visualizations)
        kpiOptimalClimate: document.getElementById('kpiOptimalClimate'),
        kpiOptimalProgressBar: document.getElementById('kpiOptimalProgressBar'),
        kpiCard1Container: document.getElementById('kpiCard1Container'),
        kpiCard1IconBox: document.getElementById('kpiCard1IconBox'),
        kpiCard1Icon: document.getElementById('kpiCard1Icon'),
        kpiOptimalTrack: document.getElementById('kpiOptimalTrack'),
        kpiOptimalStatusHint: document.getElementById('kpiOptimalStatusHint'),

        kpiAvgSoilVal: document.getElementById('kpiAvgSoilVal'),
        kpiAvgTempVal: document.getElementById('kpiAvgTempVal'),
        kpiAvgSoilTemp: document.getElementById('kpiAvgSoilTemp'),
        kpiSoilZoneBadge: document.getElementById('kpiSoilZoneBadge'),
        kpiMinMaxSoilTemp: document.getElementById('kpiMinMaxSoilTemp'),

        kpiIrrigationTotalCount: document.getElementById('kpiIrrigationTotalCount'),
        kpiIrrigationTotalMinutes: document.getElementById('kpiIrrigationTotalMinutes'),
        kpiIrrigationTotal: document.getElementById('kpiIrrigationTotal'),
        kpiIrrigAutoBar: document.getElementById('kpiIrrigAutoBar'),
        kpiIrrigManualBar: document.getElementById('kpiIrrigManualBar'),
        kpiAutoCountText: document.getElementById('kpiAutoCountText'),
        kpiManualCountText: document.getElementById('kpiManualCountText'),
        kpiIrrigationRatio: document.getElementById('kpiIrrigationRatio'),

        kpiAlertCountOnly: document.getElementById('kpiAlertCountOnly'),
        kpiReliabilityQuality: document.getElementById('kpiReliabilityQuality'),
        kpiAlertReliability: document.getElementById('kpiAlertReliability'),
        kpiAlertDetail: document.getElementById('kpiAlertDetail'),

        // Insights & Tables
        smartInsightsContainer: document.getElementById('smartInsightsContainer'),
        parcelComparisonBody: document.getElementById('parcelComparisonBody'),
        recentIrrigationBody: document.getElementById('recentIrrigationBody'),

        // Print & Titles
        reportGardenName: document.getElementById('reportGardenName'),
        printGardenName: document.getElementById('printGardenName'),
        printScopeName: document.getElementById('printScopeName'),
        printPeriod: document.getElementById('printPeriod')
    };

    // Clean Garden Name (Remove static '(Lô ...)' tags)
    const cleanGardenName = (name) => {
        if (!name) return 'Vườn Sâm Ngọc Linh';
        return name.replace(/\s*\([^)]*Lô[^)]*\)/gi, '').trim();
    };

    // Format Helpers
    const formatNumber = (num, decimals = 1) => {
        if (num == null || isNaN(num)) return '--';
        return Number(num).toLocaleString('vi-VN', {
            minimumFractionDigits: 0,
            maximumFractionDigits: decimals
        });
    };

    const formatIrrigationDuration = (minutes) => {
        if (!minutes || minutes <= 0) return '0 phút';
        if (minutes < 2) {
            const totalSec = Math.round(minutes * 60);
            if (totalSec < 60) return `${totalSec} giây`;
            const m = Math.floor(totalSec / 60);
            const s = totalSec % 60;
            return s > 0 ? `${m}p ${s}s` : `${m} phút`;
        }
        return `${formatNumber(minutes)} phút`;
    };

    // Helper: Parse Date guaranteeing UTC interpretation if ISO string lacks timezone offset
    const parseUtcDate = (dateStr) => {
        if (!dateStr) return null;
        if (dateStr instanceof Date) return dateStr;
        let s = String(dateStr).trim();
        if (s.includes('T') && !s.endsWith('Z') && !/[+-]\d{2}:?\d{2}$/.test(s)) {
            s += 'Z';
        }
        const d = new Date(s);
        return isNaN(d.getTime()) ? null : d;
    };

    const formatDateForInput = (date) => {
        const d = new Date(date);
        const month = String(d.getMonth() + 1).padStart(2, '0');
        const day = String(d.getDate()).padStart(2, '0');
        return `${d.getFullYear()}-${month}-${day}`;
    };

    const formatDateTimeVi = (dateStr, includeTime = true) => {
        if (!dateStr) return '--';
        const d = parseUtcDate(dateStr);
        if (!d || isNaN(d.getTime())) return '--';
        const day = String(d.getDate()).padStart(2, '0');
        const month = String(d.getMonth() + 1).padStart(2, '0');
        const year = d.getFullYear();
        if (!includeTime) return `${day}/${month}/${year}`;
        const hours = String(d.getHours()).padStart(2, '0');
        const minutes = String(d.getMinutes()).padStart(2, '0');
        return `${hours}:${minutes} • ${day}/${month}`;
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

        updatePrintHeader();
    }

    function updatePrintHeader() {
        if (elements.printPeriod && state.fromDate && state.toDate) {
            elements.printPeriod.textContent = `${formatDateTimeVi(state.fromDate, false)} – ${formatDateTimeVi(state.toDate, false)}`;
        }
        if (elements.printScopeName && elements.scopeFilter) {
            const selectedText = elements.scopeFilter.options[elements.scopeFilter.selectedIndex]?.text || 'Toàn bộ vườn';
            elements.printScopeName.textContent = selectedText.replace(/^[^\w\s]+/, '').trim();
        }
    }

    // Initialize Professional Choices.js for Time Range Dropdown (No search bar)
    function initTimeChoices() {
        const select = elements.timeRangeFilter;
        if (!select) return;

        if (state.timeChoicesInstance) {
            try { state.timeChoicesInstance.destroy(); } catch (e) {}
            state.timeChoicesInstance = null;
        }
        if (select.choicesInstance || select._choices) {
            try { (select.choicesInstance || select._choices).destroy(); } catch (e) {}
            select.choicesInstance = null;
            select._choices = null;
        }
        select.classList.remove('choices-initialized');

        if (typeof Choices !== 'undefined') {
            state.timeChoicesInstance = new Choices(select, {
                searchEnabled: false,
                itemSelectText: '',
                shouldSort: false,
                allowHTML: false
            });
            select.choicesInstance = state.timeChoicesInstance;
            select._choices = state.timeChoicesInstance;
            select.classList.add('choices-initialized');
        }
    }

    // Populate Professional Choices.js for Scope Dropdown (With search bar, grouped by Lô and Trạm)
    function populateScopeChoices(parcels, devices) {
        const select = elements.scopeFilter;
        if (!select) return;

        if (state.scopeChoicesInstance) {
            try { state.scopeChoicesInstance.destroy(); } catch (e) {}
            state.scopeChoicesInstance = null;
        }
        if (select.choicesInstance || select._choices) {
            try { (select.choicesInstance || select._choices).destroy(); } catch (e) {}
            select.choicesInstance = null;
            select._choices = null;
        }
        select.classList.remove('choices-initialized');

        // Re-populate native select options with optgroups
        select.innerHTML = '';

        // Option 1: Toàn bộ vườn
        const optAll = document.createElement('option');
        optAll.value = 'all';
        optAll.textContent = 'Toàn bộ vườn (Tổng hợp)';
        if (state.scope === 'all') optAll.selected = true;
        select.appendChild(optAll);

        // Group 1: Theo Lô Canh Tác
        if (Array.isArray(parcels) && parcels.length > 0) {
            const grpParcels = document.createElement('optgroup');
            grpParcels.label = 'Theo Lô Canh Tác';
            parcels.forEach(p => {
                const pId = p.id ?? p.Id;
                const pName = p.name ?? p.Name;
                const devCount = p.totalDevices ?? p.deviceCount ?? (devices ? devices.filter(d => String(d.parcelId ?? d.ParcelId ?? '') === String(pId)).length : 0);
                const opt = document.createElement('option');
                opt.value = `parcel:${pId}`;
                opt.textContent = `${pName} (${devCount} trạm)`;
                if (state.scope === `parcel:${pId}`) opt.selected = true;
                grpParcels.appendChild(opt);
            });
            select.appendChild(grpParcels);
        }

        // Group 2: Theo Trạm IoT
        if (Array.isArray(devices) && devices.length > 0) {
            const grpDevices = document.createElement('optgroup');
            grpDevices.label = 'Theo Trạm IoT';
            devices.forEach(d => {
                const code = d.deviceCode ?? d.DeviceCode;
                const pName = d.parcelName ?? d.ParcelName;
                const opt = document.createElement('option');
                opt.value = `device:${code}`;
                opt.textContent = pName ? `${code} - ${pName}` : code;
                if (state.scope === `device:${code}`) opt.selected = true;
                grpDevices.appendChild(opt);
            });
            select.appendChild(grpDevices);
        }

        // Initialize Choices.js
        if (typeof Choices !== 'undefined') {
            state.scopeChoicesInstance = new Choices(select, {
                searchEnabled: true,
                searchPlaceholderValue: 'Tìm lô hoặc trạm...',
                noResultsText: 'Không tìm thấy kết quả phù hợp',
                itemSelectText: '',
                shouldSort: false,
                allowHTML: false
            });
            select.choicesInstance = state.scopeChoicesInstance;
            select._choices = state.scopeChoicesInstance;
            select.classList.add('choices-initialized');
        }
    }

    // Chart.js Optimal Zone Plugin for 60% - 75% Soil Moisture (Top-Left Badge with Soft Background)
    const optimalSoilZonePlugin = {
        id: 'optimalSoilZone',
        beforeDraw(chart) {
            const { ctx, chartArea, scales } = chart;
            const yScale = scales.y;
            if (!yScale || !chartArea) return;

            const top = yScale.getPixelForValue(75);
            const bottom = yScale.getPixelForValue(60);

            ctx.save();
            // Subtle green band
            ctx.fillStyle = 'rgba(16, 185, 129, 0.08)';
            ctx.fillRect(chartArea.left, top, chartArea.right - chartArea.left, bottom - top);

            // Dashed boundary lines
            ctx.strokeStyle = 'rgba(16, 185, 129, 0.35)';
            ctx.lineWidth = 1;
            ctx.setLineDash([4, 4]);
            ctx.beginPath();
            ctx.moveTo(chartArea.left, top);
            ctx.lineTo(chartArea.right, top);
            ctx.moveTo(chartArea.left, bottom);
            ctx.lineTo(chartArea.right, bottom);
            ctx.stroke();

            // Text pill at TOP-LEFT of band with translucent white badge background
            const labelText = 'Ngưỡng tối ưu sâm Ngọc Linh (60% – 75%)';
            ctx.font = '600 11px Inter, system-ui, -apple-system, sans-serif';
            const textMetrics = ctx.measureText(labelText);
            const badgeW = textMetrics.width + 16;
            const badgeH = 20;
            const badgeX = chartArea.left + 12;
            const badgeY = top + 6;

            ctx.setLineDash([]);
            ctx.fillStyle = 'rgba(255, 255, 255, 0.92)';
            ctx.strokeStyle = 'rgba(16, 185, 129, 0.4)';
            ctx.lineWidth = 1;

            if (typeof ctx.roundRect === 'function') {
                ctx.beginPath();
                ctx.roundRect(badgeX, badgeY, badgeW, badgeH, 4);
                ctx.fill();
                ctx.stroke();
            } else {
                ctx.fillRect(badgeX, badgeY, badgeW, badgeH);
                ctx.strokeRect(badgeX, badgeY, badgeW, badgeH);
            }

            ctx.fillStyle = '#047857';
            ctx.textAlign = 'left';
            ctx.textBaseline = 'middle';
            ctx.fillText(labelText, badgeX + 8, badgeY + badgeH / 2);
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
                        backgroundColor: 'rgba(59, 130, 246, 0.65)',
                        borderColor: '#2563eb',
                        borderWidth: 1,
                        borderRadius: 4,
                        barThickness: 12,
                        maxBarThickness: 24,
                        yAxisID: 'yIrrigation',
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
                    yIrrigation: {
                        type: 'linear',
                        display: false, // Dedicated hidden scale for irrigation bars at the bottom
                        min: 0,
                        max: 30,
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

    // Load Scope Dropdown Options (Parcels & Devices)
    async function loadScopeOptions() {
        try {
            const res = await fetch('/Farmer/DashboardData', { credentials: 'same-origin' });
            if (!res.ok) return;
            const data = await res.json();

            if (data.gardenName) {
                state.gardenName = cleanGardenName(data.gardenName);
                if (elements.reportGardenName) elements.reportGardenName.textContent = state.gardenName;
                if (elements.printGardenName) elements.printGardenName.textContent = state.gardenName;
            }

            state.parcels = data.parcels || [];
            state.devices = data.devices || [];

            populateScopeChoices(state.parcels, state.devices);
        } catch (err) {
            console.warn('Unable to load scope list:', err);
        }
    }

    // Parse Scope into query params
    function getScopeParams() {
        const val = elements.scopeFilter ? elements.scopeFilter.value : state.scope;
        let parcelId = null;
        let deviceId = null;

        if (val && val.startsWith('parcel:')) {
            parcelId = parseInt(val.split(':')[1], 10);
        } else if (val && val.startsWith('device:')) {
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

    // Render Chart or Empty State
    function renderChart(points) {
        if (!elements.chartCanvasWrapper || !elements.chartEmptyState) return;

        // Empty State Handling: 0 data points
        if (!points || points.length === 0) {
            elements.chartCanvasWrapper.classList.add('d-none');
            elements.chartEmptyState.classList.remove('d-none');
            elements.chartEmptyState.classList.add('d-flex');
            return;
        }

        elements.chartEmptyState.classList.add('d-none');
        elements.chartEmptyState.classList.remove('d-flex');
        elements.chartCanvasWrapper.classList.remove('d-none');

        if (!state.chart) return;

        const isShort = state.range === '24h';
        state.chart.data.labels = points.map(p => {
            const d = parseUtcDate(p.date) || new Date(p.date);
            if (isShort) {
                return `${String(d.getHours()).padStart(2, '0')}:00`;
            }
            return `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}`;
        });

        state.chart.data.datasets[0].data = points.map(p => p.soilMoisture);
        state.chart.data.datasets[1].data = points.map(p => p.airTemperature);
        state.chart.data.datasets[2].data = points.map(p => p.airHumidity);
        state.chart.data.datasets[3].data = points.map(p => p.irrigationMinutes || 0);

        // Dynamically configure yIrrigation scale so bars sit nicely at the bottom
        const maxIrrigation = Math.max(...points.map(p => p.irrigationMinutes || 0), 0);
        if (state.chart.options.scales.yIrrigation) {
            state.chart.options.scales.yIrrigation.max = Math.max(10, Math.ceil(maxIrrigation * 3));
        }

        state.chart.update();
    }

    // Render KPIs (Bento IoT Micro-visualizations)
    function renderKPIs(summary) {
        if (!summary) return;

        // KPI 1: Vi Khí Hậu Đạt Chuẩn (Dynamic color & progress bar)
        const optimalPct = summary.optimalClimatePercentage != null ? Math.round(summary.optimalClimatePercentage) : 0;
        if (elements.kpiOptimalClimate) {
            const pctStr = summary.optimalClimatePercentage != null
                ? `${formatNumber(summary.optimalClimatePercentage)}%`
                : '--%';
            elements.kpiOptimalClimate.textContent = pctStr;
            elements.kpiOptimalClimate.title = `Tỷ lệ % thời gian môi trường đạt đồng thời cả nhiệt độ (15–25°C) và độ ẩm đất (60–75%) tối ưu cho Sâm Ngọc Linh: ${pctStr}`;
        }
        if (elements.kpiOptimalProgressBar) {
            elements.kpiOptimalProgressBar.style.width = `${Math.min(100, Math.max(0, optimalPct))}%`;
        }

        // Card 1 Dynamic State: Warning if < 50%, Optimal if >= 50%
        if (optimalPct >= 50) {
            if (elements.kpiCard1IconBox) {
                elements.kpiCard1IconBox.style.backgroundColor = '#ecfdf5';
                elements.kpiCard1IconBox.style.color = '#059669';
            }
            if (elements.kpiCard1Icon) {
                elements.kpiCard1Icon.className = 'bi bi-patch-check-fill fs-5';
            }
            if (elements.kpiOptimalTrack) {
                elements.kpiOptimalTrack.style.backgroundColor = '#ecfdf5';
            }
            if (elements.kpiOptimalStatusHint) {
                elements.kpiOptimalStatusHint.textContent = 'Rất tốt';
                elements.kpiOptimalStatusHint.className = 'badge bg-success-subtle text-success border border-success-subtle rounded-pill py-0.5 px-2 flex-shrink-0';
            }
        } else {
            if (elements.kpiCard1IconBox) {
                elements.kpiCard1IconBox.style.backgroundColor = '#fef3c7';
                elements.kpiCard1IconBox.style.color = '#d97706';
            }
            if (elements.kpiCard1Icon) {
                elements.kpiCard1Icon.className = 'bi bi-shield-exclamation fs-5';
            }
            if (elements.kpiOptimalTrack) {
                elements.kpiOptimalTrack.style.backgroundColor = '#fef3c7';
            }
            if (elements.kpiOptimalStatusHint) {
                elements.kpiOptimalStatusHint.textContent = summary.optimalClimatePercentage == null ? 'Chưa đủ dữ liệu' : 'Cần chú ý';
                elements.kpiOptimalStatusHint.className = 'badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill py-0.5 px-2 flex-shrink-0';
            }
        }

        // KPI 2: Độ Ẩm Đất & Nhiệt Độ TB (2 mini symmetrical columns)
        const soilVal = summary.averageSoilMoisture;
        const tempVal = summary.averageAirTemperature;
        const soilStr = soilVal != null ? `${formatNumber(soilVal)}%` : '--%';
        const tempStr = tempVal != null ? `${formatNumber(tempVal)}°C` : '--°C';

        if (elements.kpiAvgSoilVal) elements.kpiAvgSoilVal.textContent = soilStr;
        if (elements.kpiAvgTempVal) elements.kpiAvgTempVal.textContent = tempStr;
        if (elements.kpiAvgSoilTemp) elements.kpiAvgSoilTemp.textContent = `${soilStr} • ${tempStr}`;

        // Threshold indicator badge
        if (elements.kpiSoilZoneBadge) {
            if (soilVal == null) {
                elements.kpiSoilZoneBadge.textContent = 'Chưa có DL';
                elements.kpiSoilZoneBadge.className = 'badge bg-secondary-subtle text-secondary border border-secondary-subtle rounded-pill py-0.5 px-1.5 ms-1';
            } else if (soilVal < 60) {
                elements.kpiSoilZoneBadge.textContent = 'Vùng ẩm thấp';
                elements.kpiSoilZoneBadge.className = 'badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill py-0.5 px-1.5 ms-1';
            } else if (soilVal <= 75) {
                elements.kpiSoilZoneBadge.textContent = 'Vùng tối ưu';
                elements.kpiSoilZoneBadge.className = 'badge bg-success-subtle text-success border border-success-subtle rounded-pill py-0.5 px-1.5 ms-1';
            } else {
                elements.kpiSoilZoneBadge.textContent = 'Vùng ẩm cao';
                elements.kpiSoilZoneBadge.className = 'badge bg-info-subtle text-info-emphasis border border-info-subtle rounded-pill py-0.5 px-1.5 ms-1';
            }
        }

        if (elements.kpiMinMaxSoilTemp) {
            const minSoil = formatNumber(summary.minSoilMoisture);
            const maxSoil = formatNumber(summary.maxSoilMoisture);
            const minTemp = formatNumber(summary.minAirTemperature);
            const maxTemp = formatNumber(summary.maxAirTemperature);

            if (minSoil === maxSoil && minTemp === maxTemp) {
                elements.kpiMinMaxSoilTemp.textContent = `Ẩm: ${minSoil}% • Nhiệt: ${minTemp}°C`;
            } else {
                elements.kpiMinMaxSoilTemp.textContent = `Ẩm: ${minSoil}%–${maxSoil}% • Nhiệt: ${minTemp}°C–${maxTemp}°C`;
            }
        }

        // KPI 3: Hoạt Động Tưới Tiêu (Prominent + Segmented Bar)
        const count = summary.totalIrrigationCount || 0;
        const mins = summary.totalIrrigationMinutes || 0;
        const durText = formatIrrigationDuration(mins);
        if (elements.kpiIrrigationTotalCount) elements.kpiIrrigationTotalCount.textContent = `${count} lần`;
        if (elements.kpiIrrigationTotalMinutes) elements.kpiIrrigationTotalMinutes.textContent = durText;
        if (elements.kpiIrrigationTotal) elements.kpiIrrigationTotal.textContent = `${count} lần • ${durText}`;

        const autoC = summary.autoIrrigationCount || 0;
        const manC = summary.manualIrrigationCount || 0;
        const totalCycles = autoC + manC;

        if (elements.kpiAutoCountText) elements.kpiAutoCountText.textContent = `Tự động: ${autoC} lần`;
        if (elements.kpiManualCountText) elements.kpiManualCountText.textContent = `Thủ công: ${manC} lần`;
        if (elements.kpiIrrigationRatio) elements.kpiIrrigationRatio.textContent = `Tự động: ${autoC} lần • Thủ công: ${manC} lần`;

        if (elements.kpiIrrigAutoBar && elements.kpiIrrigManualBar) {
            if (totalCycles > 0) {
                const autoPercent = Math.round((autoC / totalCycles) * 100);
                const manualPercent = 100 - autoPercent;
                elements.kpiIrrigAutoBar.style.width = `${autoPercent}%`;
                elements.kpiIrrigManualBar.style.width = `${manualPercent}%`;
            } else {
                elements.kpiIrrigAutoBar.style.width = '0%';
                elements.kpiIrrigManualBar.style.width = '0%';
            }
        }

        // KPI 4: Cảnh Báo & Độ Tin Cậy
        const alerts = summary.alertCount || 0;
        const quality = summary.sensorDataQuality != null ? `${formatNumber(summary.sensorDataQuality)}%` : '100%';
        if (elements.kpiAlertCountOnly) elements.kpiAlertCountOnly.textContent = `${alerts} cảnh báo`;
        if (elements.kpiReliabilityQuality) elements.kpiReliabilityQuality.textContent = `${quality} Đã xử lý`;
        if (elements.kpiAlertReliability) elements.kpiAlertReliability.textContent = `${alerts} cảnh báo • ${quality}`;

        if (elements.kpiAlertDetail) {
            const ack = summary.acknowledgedAlertCount || 0;
            const total = summary.alertCount || 0;
            const telemetry = summary.telemetryCount ? summary.telemetryCount.toLocaleString('vi-VN') : '0';
            elements.kpiAlertDetail.textContent = `Đã xử lý: ${ack}/${total} • ${telemetry} bản ghi`;
        }
    }

    // Render Smart Insights into Horizontal 3-Column Banner
    function renderSmartInsights(insights) {
        if (!elements.smartInsightsContainer) return;

        if (!insights || insights.length === 0) {
            elements.smartInsightsContainer.innerHTML = '<div class="col-12"><div class="p-3 rounded-3 bg-light text-muted small text-center">Chưa có nhận xét nào trong khoảng thời gian này.</div></div>';
            return;
        }

        const icons = [
            { icon: 'bi-patch-check-fill', bg: '#ecfdf5', color: '#059669' },
            { icon: 'bi-droplet-half', bg: '#eff6ff', color: '#2563eb' },
            { icon: 'bi-lightbulb-fill', bg: '#fef3c7', color: '#d97706' }
        ];

        elements.smartInsightsContainer.innerHTML = insights.map((text, idx) => {
            const style = icons[idx % icons.length];
            return `
                <div class="col">
                    <div class="p-3 rounded-3 bg-light border border-light-subtle h-100 d-flex align-items-start" style="gap: 10px;">
                        <div class="rounded-circle p-1.5 flex-shrink-0 d-flex align-items-center justify-content-center" style="background-color: ${style.bg}; color: ${style.color}; width: 28px; height: 28px;">
                            <i class="bi ${style.icon} fs-6"></i>
                        </div>
                        <span class="text-secondary fw-medium" style="font-size: 0.82rem; line-height: 1.45;">${text}</span>
                    </div>
                </div>
            `;
        }).join('');
    }

    // Render Parcel Comparisons Table (No horizontal scroll, clean active indicator)
    function renderParcelComparisons(comparisons) {
        if (!elements.parcelComparisonBody) return;

        if (!comparisons || comparisons.length === 0) {
            elements.parcelComparisonBody.innerHTML = `
                <tr><td colspan="7" class="text-center text-muted py-4">Chưa có thông tin so sánh các lô canh tác.</td></tr>
            `;
            return;
        }

        const currentScope = elements.scopeFilter ? elements.scopeFilter.value : state.scope;

        elements.parcelComparisonBody.innerHTML = comparisons.map(p => {
            const isLowest = p.isLowestSoil;
            const isActive = currentScope === `parcel:${p.parcelId}`;
            const rowClass = `parcel-table-row ${isActive ? 'active-parcel' : ''}`;

            let statusBadge = '<span class="badge bg-success-subtle text-success border border-success-subtle rounded-pill text-nowrap" style="font-size: 0.68rem; padding: 2px 6px;">Tối ưu</span>';
            if (p.status === 'Độ ẩm thấp') {
                statusBadge = '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill text-nowrap" style="font-size: 0.68rem; padding: 2px 6px;">Ẩm thấp</span>';
            } else if (p.status === 'Độ ẩm cao') {
                statusBadge = '<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle rounded-pill text-nowrap" style="font-size: 0.68rem; padding: 2px 6px;">Ẩm cao</span>';
            } else if (p.status === 'Nhiệt độ cao') {
                statusBadge = '<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill text-nowrap" style="font-size: 0.68rem; padding: 2px 6px;">Nhiệt cao</span>';
            } else if (p.status === 'Chưa có dữ liệu') {
                statusBadge = '<span class="badge bg-secondary-subtle text-secondary border border-secondary-subtle rounded-pill text-nowrap" style="font-size: 0.68rem; padding: 2px 6px;">Chưa có DL</span>';
            }

            const lowestBadge = isLowest 
                ? '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill align-self-start mt-0.5" style="font-size: 0.62rem; padding: 1px 6px;">Ẩm thấp nhất</span>' 
                : '';

            return `
                <tr class="${rowClass}" data-parcel-id="${p.parcelId}" title="Nhấp để lọc phân tích theo ${p.parcelName}" style="cursor: pointer;">
                    <td class="ps-2 pe-1">
                        <div class="d-flex flex-column" style="line-height: 1.25;">
                            <div class="d-flex align-items-center gap-1 text-truncate">
                                <i class="bi bi-geo-alt-fill text-success flex-shrink-0" style="font-size: 0.75rem;"></i>
                                <span class="fw-semibold text-dark text-truncate" title="${p.parcelName}">${p.parcelName}</span>
                            </div>
                            ${lowestBadge}
                        </div>
                    </td>
                    <td class="text-center text-muted px-1 text-nowrap font-tabular" style="font-size: 0.78rem;">${p.deviceCount}</td>
                    <td class="text-end fw-semibold font-tabular text-dark px-1 text-nowrap" style="font-size: 0.8rem;">${p.averageSoilMoisture != null ? `${formatNumber(p.averageSoilMoisture)}%` : '--'}</td>
                    <td class="text-end font-tabular text-secondary px-1 text-nowrap" style="font-size: 0.8rem;">${p.averageAirTemperature != null ? `${formatNumber(p.averageAirTemperature)}°C` : '--'}</td>
                    <td class="text-center font-tabular text-secondary px-1 text-nowrap" style="font-size: 0.78rem;">${p.irrigationCount} lần <span class="text-muted small">(${formatNumber(p.irrigationMinutes)}p)</span></td>
                    <td class="text-center font-tabular px-1">${p.alertCount > 0 ? `<span class="badge bg-danger-subtle text-danger rounded-pill px-1.5" style="font-size: 0.7rem;">${p.alertCount}</span>` : '<span class="text-muted small">0</span>'}</td>
                    <td class="text-center ps-1 pe-2">${statusBadge}</td>
                </tr>
            `;
        }).join('');

        // Attach click listeners to rows for instant scope filtering
        elements.parcelComparisonBody.querySelectorAll('.parcel-table-row').forEach(row => {
            row.addEventListener('click', () => {
                const parcelId = row.dataset.parcelId;
                if (!parcelId) return;
                const targetVal = `parcel:${parcelId}`;
                state.scope = targetVal;
                if (state.scopeChoicesInstance && typeof state.scopeChoicesInstance.setChoiceByValue === 'function') {
                    state.scopeChoicesInstance.setChoiceByValue(targetVal);
                } else if (elements.scopeFilter) {
                    elements.scopeFilter.value = targetVal;
                }
                loadReportData();
            });
        });
    }

    // Render Recent 5 Irrigations (Compact 4-column table, NO horizontal scroll)
    function renderRecentIrrigations(recent) {
        if (!elements.recentIrrigationBody) return;

        if (!recent || recent.length === 0) {
            elements.recentIrrigationBody.innerHTML = '<tr><td colspan="4" class="text-center text-muted py-3">Không có chu kỳ tưới nào trong kỳ.</td></tr>';
            return;
        }

        elements.recentIrrigationBody.innerHTML = recent.map(cmd => {
            const timeStr = formatDateTimeVi(cmd.commandSentAt);
            const location = cmd.parcelName || cmd.deviceId || 'Toàn vườn';
            const duration = cmd.durationSec >= 60 ? `${Math.round(cmd.durationSec / 60)} phút` : `${cmd.durationSec} giây`;

            const sourceBadge = cmd.commandSource === 'Automatic'
                ? '<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle rounded-pill text-nowrap px-2 py-0.5" style="font-size: 0.68rem;">Tự động</span>'
                : '<span class="badge bg-secondary-subtle text-secondary border border-secondary-subtle rounded-pill text-nowrap px-2 py-0.5" style="font-size: 0.68rem;">Thủ công</span>';

            let statusBadge = '<span class="badge bg-success-subtle text-success border border-success-subtle rounded-pill text-nowrap px-2 py-0.5" style="font-size: 0.68rem;"><i class="bi bi-check2 me-1"></i>Thành công</span>';
            if (cmd.status === 'TIMEOUT' || cmd.status === 'FAILED') {
                statusBadge = '<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill text-nowrap px-2 py-0.5" style="font-size: 0.68rem;"><i class="bi bi-exclamation-triangle me-1"></i>Quá hạn</span>';
            } else if (cmd.status === 'Pending') {
                statusBadge = '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill text-nowrap px-2 py-0.5" style="font-size: 0.68rem;">Đang chạy</span>';
            }

            return `
                <tr class="border-bottom">
                    <td class="ps-2 pe-1" style="overflow: hidden;">
                        <div class="fw-semibold text-dark text-truncate" style="max-width: 140px;" title="${location}">${location}</div>
                        <div class="text-muted font-tabular text-nowrap" style="font-size: 0.72rem;">${timeStr}</div>
                    </td>
                    <td class="text-center font-tabular text-dark text-nowrap fw-medium px-1" style="font-size: 0.78rem;">${duration}</td>
                    <td class="text-center text-nowrap px-1">${sourceBadge}</td>
                    <td class="text-end text-nowrap ps-1 pe-2">${statusBadge}</td>
                </tr>
            `;
        }).join('');
    }

    // Export CSV with UTF-8 BOM
    function exportCsv() {
        if (!state.rawPoints || state.rawPoints.length === 0) {
            if (typeof window.igmsToast === 'function') {
                window.igmsToast('Không có dữ liệu vi khí hậu để xuất CSV.', 'warning');
            } else if (typeof window.igmsAlert === 'function') {
                window.igmsAlert({ title: 'Không có dữ liệu', message: 'Không có dữ liệu vi khí hậu để xuất CSV.', tone: 'warning' });
            }
            return;
        }

        const bom = '\uFEFF';
        let csv = bom + 'Thời Gian,Độ Ẩm Đất (%),Nhiệt Độ (°C),Độ Ẩm Không Khí (%),Cường Độ Sáng (Lux),Thời Lượng Tưới (Phút)\n';

        state.rawPoints.forEach(p => {
            const d = parseUtcDate(p.date) || new Date(p.date);
            const dateStr = state.range === '24h'
                ? `${String(d.getHours()).padStart(2, '0')}:00 ${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}`
                : `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}`;

            csv += `"${dateStr}",${p.soilMoisture},${p.airTemperature},${p.airHumidity},${p.lightLux},${p.irrigationMinutes || 0}\n`;
        });

        const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        const scopeClean = (elements.scopeFilter?.value || 'toan_vuon').replace(/[:*?"<>|]/g, '_');
        a.href = url;
        a.download = `BaoCao_ViKhiHau_${scopeClean}_${formatDateForInput(state.fromDate)}_${formatDateForInput(state.toDate)}.csv`;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    }

    // Setup Event Listeners
    function setupEvents() {
        // Scope Filter Change (Choices.js dispatches 'change')
        if (elements.scopeFilter) {
            elements.scopeFilter.addEventListener('change', (e) => {
                state.scope = e.target.value;
                loadReportData();
            });
        }

        // Time Range Dropdown Filter (Choices.js dispatches 'change')
        if (elements.timeRangeFilter) {
            elements.timeRangeFilter.addEventListener('change', (e) => {
                const val = e.target.value;
                if (val === 'custom') {
                    // Show custom date range container
                    if (elements.customDateRangeContainer) {
                        elements.customDateRangeContainer.classList.remove('d-none');
                        elements.customDateRangeContainer.classList.add('d-flex');
                    }
                } else {
                    // Hide custom date range container
                    if (elements.customDateRangeContainer) {
                        elements.customDateRangeContainer.classList.add('d-none');
                        elements.customDateRangeContainer.classList.remove('d-flex');
                    }
                    setDateRange(val);
                    loadReportData();
                }
            });
        }

        // Custom Date Inputs Change
        const onCustomDateChange = () => {
            if (!elements.fromDateInput || !elements.toDateInput) return;
            const fromVal = elements.fromDateInput.value;
            const toVal = elements.toDateInput.value;
            if (fromVal && toVal) {
                state.fromDate = new Date(fromVal + 'T00:00:00');
                state.toDate = new Date(toVal + 'T23:59:59');
                state.range = 'custom';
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
        initTimeChoices();
        setupEvents();
        setDateRange('7d');
        await loadScopeOptions();
        await loadReportData();
    });

})();
