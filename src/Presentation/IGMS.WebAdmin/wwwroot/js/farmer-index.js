/**
 * IGMS Farmer Dashboard (Overview) - Vanilla JS ES6+ Real-time Controller
 * Tech Stack: Vanilla JavaScript, Bootstrap 5.3.3, Microsoft SignalR Client
 * Không sử dụng jQuery, React, Vue hoặc Tailwind CSS.
 */
(function () {
    "use strict";

    // Global dashboard state
    const state = {
        gardenId: null,
        gardenName: "",
        parcels: [],
        devices: [],
        hasLiveTelemetry: false,
        selectedZoneFilter: "all"
    };

    // DOM Elements Cache
    const DOM = {
        // Stream indicator
        streamBadge: document.getElementById("farmer-stream-badge"),
        streamText: document.getElementById("farmer-stream-text"),

        // KPI 1-4 Values & Ranges
        kpiAvgSoil: document.getElementById("kpi-avg-soil"),
        kpiSoilRange: document.getElementById("kpi-soil-range"),
        kpiCardSoil: document.getElementById("kpi-card-soil"),

        kpiAvgTemp: document.getElementById("kpi-avg-temp"),
        kpiTempRange: document.getElementById("kpi-temp-range"),
        kpiCardTemp: document.getElementById("kpi-card-temp"),

        kpiAvgHumidity: document.getElementById("kpi-avg-humidity"),
        kpiHumidityRange: document.getElementById("kpi-humidity-range"),
        kpiCardHumidity: document.getElementById("kpi-card-humidity"),

        kpiAvgLight: document.getElementById("kpi-avg-light"),
        kpiLightRange: document.getElementById("kpi-light-range"),
        kpiCardLight: document.getElementById("kpi-card-light"),

        // KPI 5: Health & Pump Summary
        kpiStationRatio: document.getElementById("kpi-station-ratio"),
        kpiPumpSummary: document.getElementById("kpi-pump-summary"),
        kpiCardHealth: document.getElementById("kpi-card-health"),

        // Block A: Zones Overview
        zonesCountBadge: document.getElementById("zones-count-badge"),
        zonesListContainer: document.getElementById("zones-list-container"),

        // Block B: Devices Quick Nav
        filterDeviceZone: document.getElementById("filter-device-zone"),
        devicesListContainer: document.getElementById("devices-list-container"),
        devicesEmptyState: document.getElementById("devices-empty-state"),

        // Zone Detail Modal
        zoneModal: document.getElementById("zoneDetailModal"),
        modalInfoName: document.getElementById("modal-info-name"),
        modalInfoId: document.getElementById("modal-info-id"),
        modalInfoArea: document.getElementById("modal-info-area"),
        modalInfoPlants: document.getElementById("modal-info-plants"),
        modalInfoAge: document.getElementById("modal-info-age"),
        modalInfoCanopy: document.getElementById("modal-info-canopy"),
        modalInfoSoil: document.getElementById("modal-info-soil"),
        modalInfoDesc: document.getElementById("modal-info-desc"),
        modalInfoThreshold: document.getElementById("modal-info-threshold"),
        modalInfoDuration: document.getElementById("modal-info-duration"),
        modalInfoDevicesList: document.getElementById("modal-info-devices-list"),
        modalBtnToDevices: document.getElementById("modal-btn-to-devices")
    };

    /**
     * Flash card visual feedback on live data arrival
     */
    function triggerCardFlash(cardEl) {
        if (!cardEl) return;
        cardEl.classList.remove("kpi-card-flash");
        void cardEl.offsetWidth; // Trigger CSS reflow
        cardEl.classList.add("kpi-card-flash");
    }

    /**
     * Update connection stream badge
     */
    function updateStreamBadge(text, badgeClass) {
        if (!DOM.streamBadge || !DOM.streamText) return;
        DOM.streamBadge.className = `badge rounded-pill ${badgeClass} border px-3 py-2 fw-medium d-inline-flex align-items-center gap-2 shadow-sm`;
        DOM.streamText.textContent = text;
    }

    // Helper: Parse Date guaranteeing UTC interpretation if string lacks timezone
    function parseUtcDate(dateStr) {
        if (!dateStr) return null;
        if (dateStr instanceof Date) return dateStr;
        let s = String(dateStr).trim();
        if (s.includes('T') && !s.endsWith('Z') && !/[+-]\d{2}:?\d{2}$/.test(s)) {
            s += 'Z';
        }
        const d = new Date(s);
        return isNaN(d.getTime()) ? null : d;
    }

    /**
     * Check if a device is considered Online (received data within 15 minutes)
     */
    function isDeviceOnline(device) {
        if (!device) return false;
        if (device.isOnline === true) return true;
        if (!device.lastReadingAt) return false;
        const d = parseUtcDate(device.lastReadingAt);
        if (!d) return false;
        const diffMinutes = (Date.now() - d.getTime()) / (1000 * 60);
        return diffMinutes < 15;
    }

    /**
     * Helper to compute average of a numeric property across array of objects
     */
    function calculateAvg(arr, prop) {
        const valid = arr.map(x => x[prop]).filter(v => v !== null && v !== undefined && !isNaN(v));
        if (valid.length === 0) return null;
        const sum = valid.reduce((acc, cur) => acc + Number(cur), 0);
        return sum / valid.length;
    }

    /**
     * Helper to find Min and Max with associated parcel name
     */
    function calculateMinMaxRange(devices, prop, unit, decimals = 1) {
        const validItems = devices
            .filter(d => d[prop] !== null && d[prop] !== undefined && !isNaN(d[prop]))
            .map(d => ({
                val: Number(d[prop]),
                parcelName: d.parcelName || "Lô canh tác",
                code: d.deviceCode
            }));

        if (validItems.length === 0) {
            return "Chưa có dữ liệu đo đạc";
        }

        if (validItems.length === 1) {
            const item = validItems[0];
            return `${item.val.toFixed(decimals)}${unit} (${item.parcelName})`;
        }

        let minItem = validItems[0];
        let maxItem = validItems[0];

        for (let i = 1; i < validItems.length; i++) {
            if (validItems[i].val < minItem.val) minItem = validItems[i];
            if (validItems[i].val > maxItem.val) maxItem = validItems[i];
        }

        if (minItem.val === maxItem.val) {
            return `Đồng đều ${minItem.val.toFixed(decimals)}${unit} (${minItem.parcelName})`;
        }

        return `Thấp nhất: ${minItem.val.toFixed(decimals)}${unit} (${minItem.parcelName}) • Cao nhất: ${maxItem.val.toFixed(decimals)}${unit} (${maxItem.parcelName})`;
    }

    /**
     * Render Zones in Block A (Quản lý Lô Canh Tác)
     */
    function renderZonesList() {
        if (!DOM.zonesListContainer) return;

        if (DOM.zonesCountBadge) {
            DOM.zonesCountBadge.textContent = `${state.parcels.length} Lô`;
        }

        if (state.parcels.length === 0) {
            DOM.zonesListContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-layers fs-1 d-block mb-2 text-secondary opacity-50"></i>
                    <p class="mb-0 fw-medium">Chưa có phân khu canh tác nào trong vườn.</p>
                </div>
            `;
            return;
        }

        const fragment = document.createDocumentFragment();

        state.parcels.forEach(p => {
            const parcelDevs = state.devices.filter(d => d.parcelId === p.id);
            const totalDevs = parcelDevs.length;
            const onlineDevs = parcelDevs.filter(d => isDeviceOnline(d)).length;

            const avgSoil = p.avgSoilMoisture !== null && p.avgSoilMoisture !== undefined
                ? p.avgSoilMoisture.toFixed(1)
                : (calculateAvg(parcelDevs, "soilMoisture") !== null ? calculateAvg(parcelDevs, "soilMoisture").toFixed(1) : "--");

            const avgTemp = p.avgAirTemp !== null && p.avgAirTemp !== undefined
                ? p.avgAirTemp.toFixed(1)
                : (calculateAvg(parcelDevs, "airTemperature") !== null ? calculateAvg(parcelDevs, "airTemperature").toFixed(1) : "--");

            const isIrrigating = parcelDevs.some(d => d.isIrrigating);

            // Agronomic status badge
            let statusBadgeHtml = '<span class="badge bg-success-subtle text-success border border-success-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-check-circle-fill me-1"></i>Đạt chuẩn</span>';
            if (isIrrigating) {
                statusBadgeHtml = '<span class="badge bg-primary-subtle text-primary border border-primary-subtle rounded-pill px-3 py-1.5 fw-semibold d-inline-flex align-items-center gap-1.5"><span class="pulse-badge-dot bg-primary"></span>Đang tưới</span>';
            } else if (avgSoil !== "--" && Number(avgSoil) < (p.irrigationThreshold || 50)) {
                statusBadgeHtml = '<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-exclamation-circle-fill me-1"></i>Cần tưới</span>';
            } else if (avgSoil !== "--" && Number(avgSoil) > 85) {
                statusBadgeHtml = '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-droplet-half me-1"></i>Đất quá ẩm</span>';
            }

            const areaText = p.areaSquareMeters ? `${p.areaSquareMeters.toLocaleString("vi-VN")} m²` : "Quy mô chuẩn";

            const div = document.createElement("div");
            div.className = "zone-item card border rounded-3 p-3 transition-all";
            div.id = `zone-card-${p.id}`;
            div.setAttribute("data-parcel-id", p.id);

            div.innerHTML = `
                <div class="zone-item-layout">
                    <!-- 1. Tên lô & trạm -->
                    <div class="zone-item-identity">
                        <div class="zone-icon-box rounded-3 d-flex align-items-center justify-content-center bg-success-subtle text-success flex-shrink-0" style="width: 38px; height: 38px;">
                            <i class="bi bi-bounding-box-circles fs-5"></i>
                        </div>
                        <div class="min-w-0 flex-grow-1">
                            <h6 class="mb-0 fw-bold text-dark zone-item-title" style="font-size: 0.92rem;">${p.name}</h6>
                            <small class="text-muted d-block zone-item-meta" style="font-size: 0.75rem;">
                                <span id="zone-station-stat-${p.id}">${onlineDevs}/${totalDevs} trạm</span> • <span>${areaText}</span>
                            </small>
                        </div>
                    </div>

                    <!-- 2. Mini-metrics pill -->
                    <div class="zone-item-metrics d-inline-flex flex-wrap align-items-center gap-2 bg-light rounded-pill px-3 py-1 border" style="font-size: 0.8rem;">
                        <span class="d-inline-flex align-items-center text-muted text-nowrap">
                            <i class="bi bi-moisture text-success me-1"></i>Ẩm: <strong class="font-monospace text-dark ms-1" id="zone-soil-${p.id}">${avgSoil !== "--" ? avgSoil + "%" : "--%"}</strong>
                        </span>
                        <span class="text-muted opacity-50 zone-metric-sep">|</span>
                        <span class="d-inline-flex align-items-center text-muted text-nowrap">
                            <i class="bi bi-thermometer-half text-warning me-1"></i>Nhiệt: <strong class="font-monospace text-dark ms-1" id="zone-temp-${p.id}">${avgTemp !== "--" ? avgTemp + "°C" : "--°C"}</strong>
                        </span>
                    </div>

                    <!-- 3. Badge & Chi tiết -->
                    <div class="zone-item-actions d-flex flex-wrap align-items-center gap-2">
                        <div id="zone-status-badge-${p.id}">${statusBadgeHtml}</div>
                        <button type="button" class="btn btn-sm btn-outline-success rounded-pill px-3 py-1 fw-semibold btn-zone-detail" data-parcel-id="${p.id}" style="font-size: 0.78rem;">
                            <i class="bi bi-info-circle me-1"></i>Chi tiết
                        </button>
                    </div>
                </div>
            `;

            fragment.appendChild(div);
        });

        DOM.zonesListContainer.innerHTML = "";
        DOM.zonesListContainer.appendChild(fragment);
    }

    /**
     * Render Devices list in Block B (Thiết Bị Hoạt Động & Điều Hướng Nhanh)
     */
    function renderDevicesList() {
        if (!DOM.devicesListContainer) return;

        if (state.devices.length === 0) {
            DOM.devicesListContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-cpu fs-1 d-block mb-2 text-secondary opacity-50"></i>
                    <p class="mb-0 fw-medium">Chưa có thiết bị nào được gán cho vườn.</p>
                </div>
            `;
            return;
        }

        const fragment = document.createDocumentFragment();

        state.devices.forEach(d => {
            const online = isDeviceOnline(d);
            const soil = d.soilMoisture !== null && d.soilMoisture !== undefined ? Number(d.soilMoisture).toFixed(1) : null;
            const isIrrigating = d.isIrrigating;
            const isDemo = d.deviceCode.toUpperCase().startsWith("SIM-");

            let soilBadgeClass = "bg-success-subtle text-success border border-success-subtle";
            if (soil !== null) {
                if (Number(soil) < 50) soilBadgeClass = "bg-danger text-white";
                else if (Number(soil) > 85) soilBadgeClass = "bg-warning-subtle text-warning-emphasis border border-warning-subtle";
            }

            const valveBadgeClass = isIrrigating
                ? "bg-primary text-white"
                : "bg-light text-secondary border";

            const parcelName = d.parcelName || "Lô canh tác";
            const rssiVal = d.rssiDbm || -54;

            const div = document.createElement("div");
            div.className = "device-mini-card p-3 mb-2 transition-all";
            div.id = `dev-card-${d.deviceCode}`;
            div.setAttribute("data-device-id", d.deviceCode);
            div.setAttribute("data-parcel-id", d.parcelId || "");

            div.innerHTML = `
                <div class="device-mini-layout">
                    <div class="device-mini-info">
                        <span class="device-status-dot ${online ? "online" : "offline"}" id="dev-dot-${d.deviceCode}"></span>
                        <div class="min-w-0 flex-grow-1">
                            <div class="d-flex flex-wrap align-items-center gap-2">
                                <strong class="font-monospace text-dark fs-6 text-break">${d.deviceCode}</strong>
                                ${isDemo ? '<span class="badge bg-info-subtle text-info-emphasis">Giả lập</span>' : ''}
                            </div>
                            <small class="text-muted d-block" style="font-size: 0.78rem;">
                                <span>${parcelName}</span> • 
                                <span class="text-secondary text-nowrap"><i class="bi bi-wifi me-1"></i><span id="dev-rssi-${d.deviceCode}">${rssiVal}</span> dBm</span>
                            </small>
                        </div>
                    </div>
                    <div class="device-mini-status">
                        <div class="d-flex flex-wrap align-items-center gap-1.5">
                            <span class="badge ${soilBadgeClass} font-monospace px-2 py-1" id="dev-soil-badge-${d.deviceCode}">
                                ${soil !== null ? soil + "%" : "--%"}
                            </span>
                            <span class="badge ${valveBadgeClass} rounded-pill px-2 py-1" id="dev-valve-badge-${d.deviceCode}">
                                ${isDemo ? "Chỉ giám sát" : isIrrigating ? "Đang tưới (ước tính)" : d.pumpStatus === "OFF" ? "Van: Tắt (ACK)" : d.pumpStatus === "PENDING" ? "Chờ phản hồi" : "Van: Chưa xác định"}
                            </span>
                        </div>
                        <i class="bi bi-arrow-right text-muted device-arrow-icon fs-5 flex-shrink-0" aria-hidden="true"></i>
                    </div>
                </div>
            `;

            fragment.appendChild(div);
        });

        DOM.devicesListContainer.innerHTML = "";
        DOM.devicesListContainer.appendChild(fragment);

        // Apply existing zone filter
        applyDeviceZoneFilter();
    }

    // Choices instance for Zone filter
    let zoneChoices = null;

    /**
     * Populate filter dropdown for zones with Choices.js integration
     */
    function populateZoneFilter() {
        const select = DOM.filterDeviceZone;
        if (!select) return;

        const choicesList = [
            { value: "all", label: "Tất cả lô", selected: state.selectedZoneFilter === "all" }
        ];

        state.parcels.forEach(p => {
            choicesList.push({
                value: String(p.id),
                label: p.name,
                selected: String(state.selectedZoneFilter) === String(p.id)
            });
        });

        if (typeof Choices !== "undefined") {
            // Destroy any previous instance
            if (zoneChoices) {
                try { zoneChoices.destroy(); } catch (e) { /* ignore */ }
                zoneChoices = null;
            }
            if (select._choices || select.choicesInstance) {
                try { (select._choices || select.choicesInstance).destroy(); } catch (e) { /* ignore */ }
                select._choices = null;
                select.choicesInstance = null;
            }
            select.classList.remove("choices-initialized");

            // Re-populate native options
            select.innerHTML = "";
            choicesList.forEach(c => {
                const opt = document.createElement("option");
                opt.value = c.value;
                opt.textContent = c.label;
                if (c.selected) opt.selected = true;
                select.appendChild(opt);
            });

            // Initialize professional Choices.js
            zoneChoices = new Choices(select, {
                searchEnabled: true,
                searchPlaceholderValue: "Tìm nhanh tên lô...",
                noResultsText: "Không tìm thấy kết quả phù hợp",
                itemSelectText: "",
                shouldSort: false,
                allowHTML: false
            });

            select._choices = zoneChoices;
            select.choicesInstance = zoneChoices;
            select.classList.add("choices-initialized");

            // Bind change listener
            select.addEventListener("change", function () {
                state.selectedZoneFilter = this.value;
                applyDeviceZoneFilter();
            });
        } else {
            // Fallback native select if Choices is unavailable
            select.innerHTML = "";
            choicesList.forEach(c => {
                const opt = document.createElement("option");
                opt.value = c.value;
                opt.textContent = c.label;
                if (c.selected) opt.selected = true;
                select.appendChild(opt);
            });

            select.addEventListener("change", function () {
                state.selectedZoneFilter = this.value;
                applyDeviceZoneFilter();
            });
        }
    }

    /**
     * Filter devices by selected Zone with smooth show/hide
     */
    function applyDeviceZoneFilter() {
        if (!DOM.devicesListContainer) return;
        const cards = DOM.devicesListContainer.querySelectorAll(".device-mini-card");
        let visibleCount = 0;

        cards.forEach(card => {
            const cardParcelId = card.getAttribute("data-parcel-id");
            if (state.selectedZoneFilter === "all" || cardParcelId === String(state.selectedZoneFilter)) {
                card.style.display = "";
                visibleCount++;
            } else {
                card.style.display = "none";
            }
        });

        let emptyMsg = DOM.devicesListContainer.querySelector(".filter-empty-msg");
        if (visibleCount === 0 && cards.length > 0) {
            if (!emptyMsg) {
                emptyMsg = document.createElement("div");
                emptyMsg.className = "filter-empty-msg text-center py-4 text-muted small";
                emptyMsg.innerHTML = '<i class="bi bi-funnel me-1"></i>Không có thiết bị nào thuộc lô này.';
                DOM.devicesListContainer.appendChild(emptyMsg);
            }
            emptyMsg.style.display = "";
        } else if (emptyMsg) {
            emptyMsg.style.display = "none";
        }
    }

    /**
     * Recalculate and update the 5 Farm-Centric Metric Cards (Row 1)
     */
    function updateKPIMetrics() {
        if (state.devices.length === 0) return;

        // Use devices with recent readings
        const activeDevices = state.devices.filter(d => isDeviceOnline(d));
        const effectiveDevices = activeDevices.length > 0 ? activeDevices : state.devices;

        // 1. Soil Moisture Avg & Range
        const avgSoil = calculateAvg(effectiveDevices, "soilMoisture");
        if (DOM.kpiAvgSoil && avgSoil !== null) {
            DOM.kpiAvgSoil.textContent = avgSoil.toFixed(1);
        }
        if (DOM.kpiSoilRange) {
            DOM.kpiSoilRange.textContent = calculateMinMaxRange(effectiveDevices, "soilMoisture", "%", 1);
        }
        if (DOM.kpiCardSoil) {
            if (avgSoil !== null && avgSoil < 50) {
                DOM.kpiCardSoil.style.setProperty("border-left", "4px solid #ef4444", "important");
            } else if (avgSoil !== null && avgSoil > 85) {
                DOM.kpiCardSoil.style.setProperty("border-left", "4px solid #f59e0b", "important");
            } else {
                DOM.kpiCardSoil.style.setProperty("border-left", "4px solid #059669", "important");
            }
        }

        // 2. Air Temperature Avg & Range
        const avgTemp = calculateAvg(effectiveDevices, "airTemperature");
        if (DOM.kpiAvgTemp && avgTemp !== null) {
            DOM.kpiAvgTemp.textContent = avgTemp.toFixed(1);
        }
        if (DOM.kpiTempRange) {
            DOM.kpiTempRange.textContent = calculateMinMaxRange(effectiveDevices, "airTemperature", "°C", 1);
        }

        // 3. Air Humidity Avg & Range
        const avgHumidity = calculateAvg(effectiveDevices, "airHumidity");
        if (DOM.kpiAvgHumidity && avgHumidity !== null) {
            DOM.kpiAvgHumidity.textContent = Math.round(avgHumidity);
        }
        if (DOM.kpiHumidityRange) {
            DOM.kpiHumidityRange.textContent = calculateMinMaxRange(effectiveDevices, "airHumidity", "%", 0);
        }

        // 4. Light Intensity Avg & Range
        const avgLight = calculateAvg(effectiveDevices, "lightLux");
        if (DOM.kpiAvgLight && avgLight !== null) {
            DOM.kpiAvgLight.textContent = Math.round(avgLight).toLocaleString("vi-VN");
        }
        if (DOM.kpiLightRange) {
            DOM.kpiLightRange.textContent = calculateMinMaxRange(effectiveDevices, "lightLux", " Lux", 0);
        }

        // 5. System Health & Pump Summary
        const onlineCount = state.devices.filter(d => isDeviceOnline(d)).length;
        const totalCount = state.devices.length;
        if (DOM.kpiStationRatio) {
            DOM.kpiStationRatio.textContent = `${onlineCount} / ${totalCount}`;
        }

        const irrigatingCount = state.devices.filter(d => d.isIrrigating).length;
        if (DOM.kpiPumpSummary) {
            if (irrigatingCount > 0) {
                DOM.kpiPumpSummary.innerHTML = `
                    <span class="badge bg-primary-subtle text-primary border border-primary-subtle rounded-pill px-2.5 py-1 small fw-semibold d-inline-flex align-items-center gap-1.5">
                        <span class="pulse-badge-dot bg-primary"></span>Đang tưới: ${irrigatingCount} van
                    </span>
                `;
            } else {
                DOM.kpiPumpSummary.innerHTML = `
                    <span class="badge bg-secondary-subtle text-secondary border rounded-pill px-2.5 py-1 small d-inline-flex align-items-center gap-1.5">
                        <i class="bi bi-circle-fill text-muted" style="font-size: 6px;"></i>Tất cả van đang tắt
                    </span>
                `;
            }
        }
    }

    /**
     * Dispatch incoming telemetry message directly into the state and targeted DOM nodes
     */
    function handleIncomingTelemetry(payload) {
        if (!payload) return;

        const deviceId = payload.device_id || payload.deviceId || payload.DeviceId;
        if (!deviceId) return;

        // 1. Locate device in state
        let device = state.devices.find(d => d.deviceCode === deviceId);
        if (!device) {
            device = {
                id: 0,
                deviceCode: deviceId,
                deviceType: "SensorNode",
                status: "Active",
                lastReadingAt: new Date().toISOString(),
                soilMoisture: null,
                airTemperature: null,
                airHumidity: null,
                lightLux: null,
                batteryPct: null,
                rssiDbm: null,
                isIrrigating: false,
                pumpStatus: "OFF",
                isOnline: true,
                parcelId: payload.parcel_id || payload.parcelId || (state.parcels[0]?.id || null),
                parcelName: state.parcels[0]?.name || "Lô A1"
            };
            state.devices.push(device);
            renderDevicesList();
        }

        // 2. Update device telemetry fields
        const soil = payload.soil_moisture ?? payload.soilMoisture;
        if (soil !== undefined && soil !== null) device.soilMoisture = Number(soil);

        const temp = payload.air_temp ?? payload.airTemp ?? payload.temperature;
        if (temp !== undefined && temp !== null) device.airTemperature = Number(temp);

        const hum = payload.air_humidity ?? payload.airHumidity ?? payload.humidity;
        if (hum !== undefined && hum !== null) device.airHumidity = Number(hum);

        const lux = payload.light_lux ?? payload.lightLux;
        if (lux !== undefined && lux !== null) device.lightLux = Number(lux);

        const rssi = payload.rssi_dbm ?? payload.rssiDbm;
        if (rssi !== undefined && rssi !== null) device.rssiDbm = Number(rssi);

        const rawPump = payload.pump_status ?? payload.pumpStatus;
        if (rawPump !== undefined && rawPump !== null) {
            const isWatering = (rawPump === "ĐANG TƯỚI" || rawPump === "BẬT" || rawPump === "ON" || rawPump === "Đang Bật");
            device.isIrrigating = isWatering;
            device.pumpStatus = isWatering ? "ON" : "OFF";
        }

        device.lastReadingAt = new Date().toISOString();
        device.isOnline = true;

        // 3. Update Device Mini-Card in Block B directly without full HTML re-render
        const dotEl = document.getElementById(`dev-dot-${deviceId}`);
        if (dotEl) {
            dotEl.className = "device-status-dot online";
        }

        const soilBadge = document.getElementById(`dev-soil-badge-${deviceId}`);
        if (soilBadge && device.soilMoisture !== null) {
            soilBadge.textContent = device.soilMoisture.toFixed(1) + "%";
            if (device.soilMoisture < 50) {
                soilBadge.className = "badge bg-danger text-white font-monospace px-2 py-1";
            } else if (device.soilMoisture > 85) {
                soilBadge.className = "badge bg-warning-subtle text-warning-emphasis border border-warning-subtle font-monospace px-2 py-1";
            } else {
                soilBadge.className = "badge bg-success-subtle text-success border border-success-subtle font-monospace px-2 py-1";
            }
        }

        const valveBadge = document.getElementById(`dev-valve-badge-${deviceId}`);
        if (valveBadge) {
            valveBadge.textContent = device.isIrrigating ? "Đang tưới" : device.pumpStatus === "OFF" ? "Van: Tắt" : device.pumpStatus === "PENDING" ? "Chờ phản hồi" : "Van: Chưa xác định";
            valveBadge.className = device.isIrrigating
                ? "badge bg-primary text-white rounded-pill px-2 py-1"
                : "badge bg-light text-secondary border rounded-pill px-2 py-1";
        }

        const rssiSpan = document.getElementById(`dev-rssi-${deviceId}`);
        if (rssiSpan && device.rssiDbm !== null) {
            rssiSpan.textContent = device.rssiDbm;
        }

        // 4. Update the corresponding Zone in Block A directly
        if (device.parcelId) {
            const parcelDevs = state.devices.filter(d => d.parcelId === device.parcelId);
            const avgZoneSoil = calculateAvg(parcelDevs, "soilMoisture");
            const avgZoneTemp = calculateAvg(parcelDevs, "airTemperature");
            const onlineCount = parcelDevs.filter(d => isDeviceOnline(d)).length;
            const hasIrrigation = parcelDevs.some(d => d.isIrrigating);

            const zoneSoilSpan = document.getElementById(`zone-soil-${device.parcelId}`);
            if (zoneSoilSpan && avgZoneSoil !== null) {
                zoneSoilSpan.textContent = avgZoneSoil.toFixed(1) + "%";
            }

            const zoneTempSpan = document.getElementById(`zone-temp-${device.parcelId}`);
            if (zoneTempSpan && avgZoneTemp !== null) {
                zoneTempSpan.textContent = avgZoneTemp.toFixed(1) + "°C";
            }

            const zoneStationStat = document.getElementById(`zone-station-stat-${device.parcelId}`);
            if (zoneStationStat) {
                zoneStationStat.textContent = `${onlineCount}/${parcelDevs.length} trạm`;
            }

            const zoneStatusBadge = document.getElementById(`zone-status-badge-${device.parcelId}`);
            if (zoneStatusBadge) {
                const parcel = state.parcels.find(p => p.id === device.parcelId);
                const threshold = parcel?.irrigationThreshold || 50;
                if (hasIrrigation) {
                    zoneStatusBadge.innerHTML = '<span class="badge bg-primary-subtle text-primary border border-primary-subtle rounded-pill px-3 py-1.5 fw-semibold d-inline-flex align-items-center gap-1.5"><span class="pulse-badge-dot bg-primary"></span>Đang tưới</span>';
                } else if (avgZoneSoil !== null && avgZoneSoil < threshold) {
                    zoneStatusBadge.innerHTML = '<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-exclamation-circle-fill me-1"></i>Cần tưới</span>';
                } else if (avgZoneSoil !== null && avgZoneSoil > 85) {
                    zoneStatusBadge.innerHTML = '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-droplet-half me-1"></i>Đất quá ẩm</span>';
                } else {
                    zoneStatusBadge.innerHTML = '<span class="badge bg-success-subtle text-success border border-success-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-check-circle-fill me-1"></i>Đạt chuẩn</span>';
                }
            }
        }

        // 5. Update KPI Cards (Row 1)
        updateKPIMetrics();

        // 6. Visual feedback triggers
        triggerCardFlash(DOM.kpiCardSoil);
        triggerCardFlash(DOM.kpiCardTemp);
        triggerCardFlash(DOM.kpiCardHumidity);
        triggerCardFlash(DOM.kpiCardLight);
        triggerCardFlash(DOM.kpiCardHealth);
    }

    /**
     * Show Zone Profile Modal
     */
    function showZoneDetailModal(parcelId) {
        const parcel = state.parcels.find(p => p.id === parcelId);
        if (!parcel || !DOM.zoneModal) return;

        if (DOM.modalInfoName) DOM.modalInfoName.textContent = parcel.name;
        if (DOM.modalInfoId) DOM.modalInfoId.textContent = `LÔ-${parcel.id}`;
        if (DOM.modalInfoArea) DOM.modalInfoArea.textContent = parcel.areaSquareMeters ? `${parcel.areaSquareMeters.toLocaleString("vi-VN")} m²` : "1.200 m²";
        if (DOM.modalInfoPlants) DOM.modalInfoPlants.textContent = parcel.plantCount ? `${parcel.plantCount.toLocaleString("vi-VN")} cây sâm Ngọc Linh` : "3.500 cây sâm Ngọc Linh";
        if (DOM.modalInfoAge) DOM.modalInfoAge.textContent = "Sâm 3 năm tuổi • Xuống giống năm 2023";
        if (DOM.modalInfoCanopy) DOM.modalInfoCanopy.textContent = "75% - 85% (Tán rừng tự nhiên)";
        if (DOM.modalInfoSoil) DOM.modalInfoSoil.textContent = parcel.soilType || "Đất mùn hữu cơ thảm mục rừng sương mù trên núi cao";
        if (DOM.modalInfoDesc) DOM.modalInfoDesc.textContent = parcel.description || "Khu vực thử nghiệm canh tác sâm Ngọc Linh chuẩn hữu cơ dưới tán rừng nguyên sinh Kon Tum.";

        if (DOM.modalInfoThreshold) DOM.modalInfoThreshold.textContent = `< ${parcel.irrigationThreshold || 50}%`;
        if (DOM.modalInfoDuration) DOM.modalInfoDuration.textContent = "10 phút (600s)";

        // Devices inside parcel
        if (DOM.modalInfoDevicesList) {
            const parcelDevs = state.devices.filter(d => d.parcelId === parcel.id);
            if (parcelDevs.length === 0) {
                DOM.modalInfoDevicesList.innerHTML = '<span class="text-muted small">Chưa có thiết bị nào gắn tại lô này.</span>';
            } else {
                DOM.modalInfoDevicesList.innerHTML = parcelDevs.map(d => {
                    const online = isDeviceOnline(d);
                    return `
                        <div class="d-flex align-items-center justify-content-between p-2 rounded-2 border bg-light">
                            <div class="d-flex align-items-center gap-2">
                                <span class="device-status-dot ${online ? "online" : "offline"}"></span>
                                <strong class="font-monospace text-dark small">${d.deviceCode}</strong>
                            </div>
                            <a href="/Farmer/Devices?deviceId=${encodeURIComponent(d.deviceCode)}" class="btn btn-sm btn-outline-primary rounded-pill px-2.5 py-0.5" style="font-size: 0.75rem;">
                                Điều khiển <i class="bi bi-arrow-right ms-1"></i>
                            </a>
                        </div>
                    `;
                }).join("");
            }
        }

        // Link button to Devices page
        if (DOM.modalBtnToDevices) {
            const firstDev = state.devices.find(d => d.parcelId === parcel.id);
            DOM.modalBtnToDevices.href = firstDev
                ? `/Farmer/Devices?deviceId=${encodeURIComponent(firstDev.deviceCode)}`
                : `/Farmer/Devices`;
        }

        const modalInstance = bootstrap.Modal.getOrCreateInstance(DOM.zoneModal);
        modalInstance.show();
    }

    /**
     * Set up interactions: Event delegation for buttons and mini cards
     */
    function setupInteractions() {
        // 1. Detail button in Zones list
        if (DOM.zonesListContainer) {
            DOM.zonesListContainer.addEventListener("click", function (e) {
                const btn = e.target.closest(".btn-zone-detail");
                if (btn) {
                    const parcelId = Number(btn.getAttribute("data-parcel-id"));
                    showZoneDetailModal(parcelId);
                }
            });
        }

        // 2. Click Device Mini Card -> Deep Link to /Farmer/Devices?deviceId={Code}
        if (DOM.devicesListContainer) {
            DOM.devicesListContainer.addEventListener("click", function (e) {
                const card = e.target.closest(".device-mini-card");
                if (card) {
                    const deviceId = card.getAttribute("data-device-id");
                    if (deviceId) {
                        window.location.href = `/Farmer/Devices?deviceId=${encodeURIComponent(deviceId)}`;
                    }
                }
            });
        }
    }

    /**
     * Load initial snapshot from /Farmer/DashboardData
     */
    async function loadDashboardData() {
        try {
            const response = await fetch("/Farmer/DashboardData", { credentials: "same-origin", cache: "no-store" });
            if (response.status === 401 || response.status === 403 || response.redirected) {
                window.location.href = "/Account/Login";
                return;
            }
            if (!response.ok) throw new Error("Không thể tải dữ liệu bảng điều khiển.");
            const data = await response.json();

            const prevGardenId = state.gardenId;
            state.gardenId = data.gardenId;
            state.gardenName = data.gardenName || "";
            if (prevGardenId && state.gardenId && prevGardenId !== state.gardenId) {
                window.location.reload();
                return;
            }

            // Parcels list
            state.parcels = Array.isArray(data.parcels) && data.parcels.length > 0 ? data.parcels : [];
            if (state.selectedZoneFilter !== "all" && !state.parcels.some(p => String(p.id) === String(state.selectedZoneFilter))) {
                state.selectedZoneFilter = "all";
            }

            // Devices list
            state.devices = Array.isArray(data.devices) ? data.devices.map(d => ({
                ...d,
                isOnline: d.lastReadingAt ? ((Date.now() - (parseUtcDate(d.lastReadingAt)?.getTime() || 0)) / (1000 * 60) < 15) : false
            })) : [];

            // Fallback if parcels is empty but devices has parcelId
            if (state.parcels.length === 0 && state.devices.length > 0) {
                const map = new Map();
                state.devices.forEach(d => {
                    const pid = d.parcelId || 1;
                    const pname = d.parcelName || `Lô ${pid}`;
                    if (!map.has(pid)) {
                        map.set(pid, {
                            id: pid,
                            name: pname,
                            areaSquareMeters: 1200,
                            plantCount: 3500,
                            soilType: "Đất mùn hữu cơ thảm mục",
                            description: "Vườn sâm Ngọc Linh chuẩn thực địa",
                            irrigationThreshold: 50,
                            cultivationStatus: "Growing",
                            deviceCodes: [d.deviceCode],
                            avgSoilMoisture: d.soilMoisture,
                            avgAirTemp: d.airTemperature,
                            totalDevices: 1,
                            onlineDevices: 1
                        });
                    }
                });
                state.parcels = Array.from(map.values());
            }

            // Populate and render UI
            populateZoneFilter();
            renderZonesList();
            renderDevicesList();
            updateKPIMetrics();

            // Initial badge
            if (!state.hasLiveTelemetry) {
                updateStreamBadge("Dữ liệu mới nhất", "bg-success-subtle text-success border-success-subtle");
            }

            // Sync alert counters in layout
            if (data.unacknowledgedAlertCount !== undefined) {
                document.querySelectorAll("#alert-counter, .alert-counter-mobile").forEach(counter => {
                    counter.textContent = data.unacknowledgedAlertCount;
                    counter.style.display = data.unacknowledgedAlertCount ? "" : "none";
                });
            }
        } catch (err) {
            console.warn("[FarmerIndex] Lỗi tải dữ liệu dashboard:", err);
            if (!state.hasLiveTelemetry) {
                updateStreamBadge("Không thể kết nối API", "bg-danger-subtle text-danger border-danger-subtle");
            }
        }
    }

    /**
     * Start SignalR Telemetry Connection
     */
    async function startSignalR() {
        if (typeof signalR === "undefined") {
            console.warn("[FarmerIndex] SignalR library is not loaded.");
            return;
        }

        const config = window.IGMS_INDEX_CONFIG || {};
        const HUB_ENDPOINT = config.hubEndpoint || "/hubs/telemetry";
        const TOKEN_ENDPOINT = config.tokenEndpoint || "/Telemetry/Token";
        const GARDEN_ID = config.gardenId;

        async function getAccessToken() {
            const resp = await fetch(TOKEN_ENDPOINT, { credentials: "same-origin", cache: "no-store" });
            if (!resp.ok) throw new Error("Không lấy được token kết nối Hub.");
            return (await resp.json()).accessToken;
        }

        const connection = new signalR.HubConnectionBuilder()
            .withUrl(HUB_ENDPOINT, { withCredentials: true, accessTokenFactory: getAccessToken })
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        connection.on("ReceiveDashboardTelemetry", function (data) {
            state.hasLiveTelemetry = true;
            updateStreamBadge("Trực tiếp từ thiết bị", "bg-success-subtle text-success border-success-subtle");
            handleIncomingTelemetry(data);
        });

        connection.on("ReceiveTelemetry", function (data) {
            state.hasLiveTelemetry = true;
            updateStreamBadge("Trực tiếp từ thiết bị", "bg-success-subtle text-success border-success-subtle");
            handleIncomingTelemetry(data);
        });

        connection.onreconnecting(function () {
            updateStreamBadge("Đang kết nối lại...", "bg-warning-subtle text-warning border-warning-subtle");
        });

        connection.onreconnected(function () {
            updateStreamBadge("Trực tiếp từ thiết bị", "bg-success-subtle text-success border-success-subtle");
            if (GARDEN_ID) connection.invoke("JoinGardenGroup", GARDEN_ID).catch(console.error);
        });

        connection.onclose(function () {
            state.hasLiveTelemetry = false;
            updateStreamBadge("Mất kết nối", "bg-danger-subtle text-danger border-danger-subtle");
        });

        try {
            await connection.start();
            console.log("[FarmerIndex] Connected to Telemetry Hub.");
            updateStreamBadge("Trực tiếp từ thiết bị", "bg-success-subtle text-success border-success-subtle");
            if (GARDEN_ID) await connection.invoke("JoinGardenGroup", GARDEN_ID);
        } catch (err) {
            console.warn("[FarmerIndex] SignalR connection failed, retrying in 5s:", err);
            updateStreamBadge("Đang thử lại kết nối...", "bg-danger-subtle text-danger border-danger-subtle");
            setTimeout(startSignalR, 5000);
        }
    }

    // Initialize on DOMContentLoaded
    window.__igmsHandlesScopeChanged = true;
    window.addEventListener("igms:scope-changed", function (event) {
        if (event.detail?.forceLogout) return;
        void loadDashboardData();
    });

    document.addEventListener("DOMContentLoaded", function () {
        setupInteractions();
        loadDashboardData();
        startSignalR();

        // 15-second background refresh for alerts and fallback
        setInterval(async () => {
            try {
                const resp = await fetch("/Farmer/DashboardData", { credentials: "same-origin", cache: "no-store" });
                if (resp.ok) {
                    const d = await resp.json();
                    if (d.unacknowledgedAlertCount !== undefined) {
                        document.querySelectorAll("#alert-counter, .alert-counter-mobile").forEach(counter => {
                            counter.textContent = d.unacknowledgedAlertCount;
                            counter.style.display = d.unacknowledgedAlertCount ? "" : "none";
                        });
                    }
                    // If no live telemetry was ever received, sync metrics
                    if (!state.hasLiveTelemetry && d.devices) {
                        state.devices = d.devices;
                        updateKPIMetrics();
                    }
                }
            } catch (e) {
                // Ignore transient background errors
            }
        }, 15000);
    });
})();
