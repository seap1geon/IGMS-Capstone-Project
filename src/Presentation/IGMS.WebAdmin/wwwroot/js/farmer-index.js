/**
 * IGMS Farmer Dashboard (Overview) - Vanilla JS ES6+ Real-time Controller
 * Tech Stack: Vanilla JavaScript, Bootstrap 5.3.3, Microsoft SignalR Client
 * Không sử dụng jQuery, React, Vue hoặc Tailwind CSS.
 */
(function () {
    "use strict";

    const ZONES_PAGE_SIZE = 5;
    const DEVICES_PAGE_SIZE = 5;

    // Global dashboard state
    const state = {
        gardenId: null,
        gardenName: "",
        parcels: [],
        devices: [],
        hasLiveTelemetry: false,
        selectedZoneFilter: "all",
        zoneSearchQuery: "",
        deviceSearchQuery: "",
        zonesPage: 1,
        devicesPage: 1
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
        zonesPagination: document.getElementById("zones-pagination"),
        searchZonesInput: document.getElementById("search-zones-input"),
        clearZonesSearch: document.getElementById("clear-zones-search"),

        // Block B: Devices Quick Nav
        filterDeviceZone: document.getElementById("filter-device-zone"),
        devicesListContainer: document.getElementById("devices-list-container"),
        devicesPagination: document.getElementById("devices-pagination"),
        searchDevicesInput: document.getElementById("search-devices-input"),
        clearDevicesSearch: document.getElementById("clear-devices-search"),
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
        modalInfoDiseaseBox: document.getElementById("modal-info-disease-box"),
        modalBtnToDiseases: document.getElementById("modal-btn-to-diseases"),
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
        if (String(device.status || "").trim().toLowerCase() === "disabled") return false;
        if (device.isOnline === true) return true;
        if (!device.lastReadingAt) return false;
        const d = parseUtcDate(device.lastReadingAt);
        if (!d) return false;
        const diffMinutes = (Date.now() - d.getTime()) / (1000 * 60);
        return diffMinutes < 15;
    }

    /**
     * Check if a device is a read-only demo simulator (SIM-*)
     */
    function isDemoDevice(device) {
        if (!device) return false;
        const code = String(device.deviceCode || "").trim().toUpperCase();
        const type = String(device.deviceType || "").trim().toLowerCase();
        return code.startsWith("SIM-") || type === "cảm biến giả lập";
    }

    /**
     * Check if a device is simulated or virtual (not physical ESP32 hardware)
     */
    function isSimulatedDevice(device) {
        if (!device) return false;
        const source = String(device.dataSource || "").trim().toLowerCase();
        if (source === "simulator") return true;
        if (isDemoDevice(device)) return true;
        const code = String(device.deviceCode || "").trim().toUpperCase();
        if (code.startsWith("VIRTUAL_") || code.startsWith("VIRTUAL-")) return true;
        const type = String(device.deviceType || "").trim().toLowerCase();
        return type.includes("giả lập") || type.includes("simulator") || type.includes("virtual");
    }

    /**
     * Hardware priority tier:
     * 2 = Verified physical hardware (dataSource === "Device", non-simulated)
     * 1 = Registered non-simulated hardware device (no telemetry source yet)
     * 0 = Simulated / virtual device
     */
    function getHardwarePriority(device) {
        if (!device || isSimulatedDevice(device)) return 0;
        const source = String(device.dataSource || "").trim().toLowerCase();
        return source === "device" ? 2 : 1;
    }

    /**
     * Sort devices prioritizing:
     * 1) Active/online devices first
     * 2) Real physical hardware devices above simulated/virtual devices
     * 3) Actively irrigating devices
     * 4) Most recent telemetry timestamp, then alphabetical device code
     */
    function compareDevicesPriority(a, b) {
        const onlineDiff = Number(isDeviceOnline(b)) - Number(isDeviceOnline(a));
        if (onlineDiff !== 0) return onlineDiff;

        const hwDiff = getHardwarePriority(b) - getHardwarePriority(a);
        if (hwDiff !== 0) return hwDiff;

        const irrDiff = Number(Boolean(b?.isIrrigating)) - Number(Boolean(a?.isIrrigating));
        if (irrDiff !== 0) return irrDiff;

        const timeA = parseUtcDate(a?.lastReadingAt)?.getTime() || 0;
        const timeB = parseUtcDate(b?.lastReadingAt)?.getTime() || 0;
        if (timeB !== timeA) return timeB - timeA;

        return String(a?.deviceCode || "").localeCompare(String(b?.deviceCode || ""), "vi", { numeric: true });
    }

    /**
     * Compute compact page number tokens with ellipsis for large page counts
     */
    function buildPageTokens(currentPage, totalPages) {
        if (totalPages <= 5) {
            return Array.from({ length: totalPages }, (_, idx) => idx + 1);
        }
        const pages = new Set([1, totalPages, currentPage - 1, currentPage, currentPage + 1]);
        const sorted = Array.from(pages).filter(p => p >= 1 && p <= totalPages).sort((x, y) => x - y);
        const tokens = [];
        for (let i = 0; i < sorted.length; i++) {
            if (i > 0 && sorted[i] - sorted[i - 1] > 1) {
                tokens.push("...");
            }
            tokens.push(sorted[i]);
        }
        return tokens;
    }

    /**
     * Render a shared accessible pagination footer for overview list cards
     */
    function renderPagination({ container, totalItems, pageSize, currentPage, unitLabel, ariaLabel, onPageChange }) {
        if (!container) return;

        if (!totalItems || totalItems <= 0) {
            container.classList.add("d-none");
            container.innerHTML = "";
            return;
        }

        const totalPages = Math.max(1, Math.ceil(totalItems / pageSize));
        const safePage = Math.min(Math.max(1, currentPage), totalPages);
        const startItem = (safePage - 1) * pageSize + 1;
        const endItem = Math.min(totalItems, safePage * pageSize);

        container.classList.remove("d-none");
        container.innerHTML = "";

        const meta = document.createElement("span");
        meta.className = "farmer-overview-pager-meta";
        meta.innerHTML = `Hiển thị <strong>${startItem}–${endItem}</strong> / ${totalItems} ${unitLabel}`;
        container.appendChild(meta);

        if (totalPages <= 1) return;

        const nav = document.createElement("nav");
        nav.setAttribute("aria-label", ariaLabel);

        const ul = document.createElement("ul");
        ul.className = "pagination pagination-sm contextual-pagination mb-0";

        const appendBtn = ({ label, html, page, disabled = false, active = false, ariaName = null }) => {
            const li = document.createElement("li");
            li.className = `page-item${active ? " active" : ""}${disabled ? " disabled" : ""}`;

            const btn = document.createElement("button");
            btn.type = "button";
            btn.className = "page-link";
            if (html) btn.innerHTML = html;
            else btn.textContent = label;
            if (ariaName) btn.setAttribute("aria-label", ariaName);
            if (active) btn.setAttribute("aria-current", "page");
            if (disabled) btn.disabled = true;

            btn.addEventListener("click", () => {
                if (!disabled && !active) onPageChange(page);
            });

            li.appendChild(btn);
            ul.appendChild(li);
        };

        appendBtn({
            html: '<i class="bi bi-chevron-left" aria-hidden="true"></i>',
            page: safePage - 1,
            disabled: safePage <= 1,
            ariaName: "Trang trước"
        });

        buildPageTokens(safePage, totalPages).forEach(token => {
            if (token === "...") {
                const li = document.createElement("li");
                li.className = "page-item is-ellipsis";
                li.setAttribute("aria-hidden", "true");
                const span = document.createElement("span");
                span.className = "page-link";
                span.textContent = "…";
                li.appendChild(span);
                ul.appendChild(li);
                return;
            }
            appendBtn({
                label: String(token),
                page: token,
                active: token === safePage,
                ariaName: `Trang ${token}`
            });
        });

        appendBtn({
            html: '<i class="bi bi-chevron-right" aria-hidden="true"></i>',
            page: safePage + 1,
            disabled: safePage >= totalPages,
            ariaName: "Trang sau"
        });

        nav.appendChild(ul);
        container.appendChild(nav);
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
     * Fold Vietnamese diacritics and whitespace for forgiving client-side search
     */
    function normalizeSearchText(value) {
        return String(value || "")
            .normalize("NFD")
            .replace(/[\u0300-\u036f]/g, "")
            .replace(/đ/g, "d")
            .replace(/Đ/g, "d")
            .toLowerCase()
            .replace(/\s+/g, " ")
            .trim();
    }

    function matchesZoneSearch(parcel, rawQuery) {
        const query = normalizeSearchText(rawQuery);
        if (!query) return true;

        const parcelDevs = state.devices.filter(d => d.parcelId === parcel.id);
        const avgSoil = parcel.avgSoilMoisture !== null && parcel.avgSoilMoisture !== undefined
            ? Number(parcel.avgSoilMoisture)
            : calculateAvg(parcelDevs, "soilMoisture");
        const isIrrigating = parcelDevs.some(d => d.isIrrigating);
        const dryThreshold = parcel.irrigationThreshold ?? 50;
        const wetThreshold = parcel.soilWetThreshold ?? 85;
        const statusText = isIrrigating
            ? "đang tưới"
            : (avgSoil !== null && avgSoil < dryThreshold)
                ? "cần tưới"
                : (avgSoil !== null && avgSoil > wetThreshold)
                    ? "đất quá ẩm"
                    : "đạt chuẩn";

        const deviceCodes = [
            ...(Array.isArray(parcel.deviceCodes) ? parcel.deviceCodes : []),
            ...parcelDevs.map(d => d.deviceCode)
        ].join(" ");

        const haystack = normalizeSearchText(
            `${parcel.name || ""} lo ${parcel.id || ""} ${parcel.soilType || ""} ${parcel.description || ""} ${statusText} ${deviceCodes}`
        );
        return haystack.includes(query);
    }

    function matchesDeviceSearch(device, rawQuery) {
        const query = normalizeSearchText(rawQuery);
        if (!query) return true;

        const onlineText = isDeviceOnline(device) ? "trực tuyến online hoạt động" : "mất kết nối offline";
        const sourceText = isSimulatedDevice(device) ? "giả lập ảo simulator" : "phần cứng thật hardware";
        const irrigationText = device.isIrrigating ? "đang tưới" : "";

        const haystack = normalizeSearchText(
            `${device.deviceCode || ""} ${device.parcelName || ""} ${device.deviceType || ""} ${onlineText} ${sourceText} ${irrigationText}`
        );
        return haystack.includes(query);
    }

    /**
     * Render Zones in Block A (Quản lý Lô Canh Tác)
     */
    function renderZonesList() {
        if (!DOM.zonesListContainer) return;

        const hasZoneQuery = Boolean(normalizeSearchText(state.zoneSearchQuery));
        const filteredParcels = hasZoneQuery
            ? state.parcels.filter(p => matchesZoneSearch(p, state.zoneSearchQuery))
            : state.parcels;

        if (DOM.zonesCountBadge) {
            DOM.zonesCountBadge.textContent = hasZoneQuery
                ? `${filteredParcels.length} / ${state.parcels.length} Lô`
                : `${state.parcels.length} Lô`;
        }

        if (state.parcels.length === 0) {
            DOM.zonesListContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-layers fs-1 d-block mb-2 text-secondary opacity-50"></i>
                    <p class="mb-1 fw-medium">Bạn chưa được phân công quản lý lô nào trong vườn.</p>
                    <p class="small mb-0">Vui lòng liên hệ Quản lý vườn để được giao lô.</p>
                </div>
            `;
            renderPagination({
                container: DOM.zonesPagination,
                totalItems: 0,
                pageSize: ZONES_PAGE_SIZE,
                currentPage: 1,
                unitLabel: "lô",
                ariaLabel: "Phân trang lô canh tác",
                onPageChange: () => {}
            });
            return;
        }

        if (filteredParcels.length === 0) {
            DOM.zonesListContainer.innerHTML = `
                <div class="text-center py-5 text-muted small">
                    <i class="bi bi-search d-block fs-3 mb-2 opacity-50" aria-hidden="true"></i>
                    <p class="mb-2">Không tìm thấy lô nào phù hợp với từ khóa đã nhập.</p>
                    <button type="button" class="btn btn-sm btn-outline-success rounded-pill px-3 btn-reset-zones-search">
                        Xóa tìm kiếm
                    </button>
                </div>
            `;
            renderPagination({
                container: DOM.zonesPagination,
                totalItems: 0,
                pageSize: ZONES_PAGE_SIZE,
                currentPage: 1,
                unitLabel: "lô",
                ariaLabel: "Phân trang lô canh tác",
                onPageChange: () => {}
            });
            return;
        }

        const totalPages = Math.max(1, Math.ceil(filteredParcels.length / ZONES_PAGE_SIZE));
        state.zonesPage = Math.min(Math.max(1, state.zonesPage), totalPages);
        const startIdx = (state.zonesPage - 1) * ZONES_PAGE_SIZE;
        const pageParcels = filteredParcels.slice(startIdx, startIdx + ZONES_PAGE_SIZE);

        const fragment = document.createDocumentFragment();

        pageParcels.forEach(p => {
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
            const dryThreshold = p.irrigationThreshold ?? 50;
            const wetThreshold = p.soilWetThreshold ?? 85;
            if (isIrrigating) {
                statusBadgeHtml = '<span class="badge bg-primary-subtle text-primary border border-primary-subtle rounded-pill px-3 py-1.5 fw-semibold d-inline-flex align-items-center gap-1.5"><span class="pulse-badge-dot bg-primary"></span>Đang tưới</span>';
            } else if (avgSoil !== "--" && Number(avgSoil) < dryThreshold) {
                statusBadgeHtml = '<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-exclamation-circle-fill me-1"></i>Cần tưới</span>';
            } else if (avgSoil !== "--" && Number(avgSoil) > wetThreshold) {
                statusBadgeHtml = '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-droplet-half me-1"></i>Đất quá ẩm</span>';
            }

            const areaText = p.areaSquareMeters ? `${p.areaSquareMeters.toLocaleString("vi-VN")} m²` : "Quy mô chuẩn";
            const activeDiseases = Array.isArray(p.activeDiseases) ? p.activeDiseases : [];
            const escInline = v => String(v ?? "").replace(/[&<>"']/g, ch => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;" }[ch]));
            const diseaseChips = [];
            if (activeDiseases.length > 0) {
                diseaseChips.push(
                    `<a href="/Farmer/Diseases?parcelId=${p.id}" class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill text-decoration-none px-2 py-0.5 fw-semibold" style="font-size: 0.7rem;" title="Mở sổ theo dõi bệnh hại của lô">`
                    + `<i class="bi bi-bug-fill me-1"></i>${escInline(activeDiseases.join(", "))}</a>`
                );
            }
            if (p.hasDiseaseLock) {
                diseaseChips.push(
                    `<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2 py-0.5 fw-semibold" style="font-size: 0.7rem;" title="Tưới tự động đang tạm dừng do bệnh hại">`
                    + `<i class="bi bi-lock-fill me-1"></i>Khóa tưới</span>`
                );
            }
            const diseaseRowHtml = diseaseChips.length > 0
                ? `<div class="d-flex flex-wrap align-items-center gap-1 mt-1">${diseaseChips.join("")}</div>`
                : "";

            const div = document.createElement("div");
            div.className = "zone-item card border rounded-3 p-3 transition-all";
            div.id = `zone-card-${p.id}`;
            div.setAttribute("data-parcel-id", p.id);

            div.innerHTML = `
                <div class="zone-item-layout">
                    <!-- 1. Tên lô & trạm -->
                    <div class="zone-item-identity">
                        <div class="zone-icon-box rounded-3 d-flex align-items-center justify-content-center ${activeDiseases.length > 0 ? "bg-danger-subtle text-danger" : "bg-success-subtle text-success"} flex-shrink-0" style="width: 38px; height: 38px;">
                            <i class="bi ${activeDiseases.length > 0 ? "bi-bug-fill" : "bi-bounding-box-circles"} fs-5"></i>
                        </div>
                        <div class="min-w-0 flex-grow-1">
                            <h6 class="mb-0 fw-bold text-dark zone-item-title" style="font-size: 0.92rem;">${escInline(p.name)}</h6>
                            <small class="text-muted d-block zone-item-meta" style="font-size: 0.75rem;">
                                <span id="zone-station-stat-${p.id}">${onlineDevs}/${totalDevs} trạm</span> • <span>${areaText}</span>
                            </small>
                            ${diseaseRowHtml}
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

        renderPagination({
            container: DOM.zonesPagination,
            totalItems: filteredParcels.length,
            pageSize: ZONES_PAGE_SIZE,
            currentPage: state.zonesPage,
            unitLabel: "lô",
            ariaLabel: "Phân trang lô canh tác",
            onPageChange: page => {
                state.zonesPage = page;
                renderZonesList();
            }
        });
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
            renderPagination({
                container: DOM.devicesPagination,
                totalItems: 0,
                pageSize: DEVICES_PAGE_SIZE,
                currentPage: 1,
                unitLabel: "thiết bị",
                ariaLabel: "Phân trang thiết bị",
                onPageChange: () => {}
            });
            return;
        }

        const hasDeviceQuery = Boolean(normalizeSearchText(state.deviceSearchQuery));
        const hasZoneFilter = state.selectedZoneFilter !== "all";

        const filteredDevices = state.devices.filter(d => {
            if (hasZoneFilter && String(d.parcelId || "") !== String(state.selectedZoneFilter)) {
                return false;
            }
            if (hasDeviceQuery && !matchesDeviceSearch(d, state.deviceSearchQuery)) {
                return false;
            }
            return true;
        });

        if (filteredDevices.length === 0) {
            const emptyMessage = hasDeviceQuery && hasZoneFilter
                ? "Không tìm thấy thiết bị nào phù hợp trong lô đã chọn."
                : hasDeviceQuery
                    ? "Không tìm thấy thiết bị nào phù hợp với từ khóa đã nhập."
                    : "Không có thiết bị nào thuộc lô này.";

            DOM.devicesListContainer.innerHTML = `
                <div class="filter-empty-msg text-center py-5 text-muted small">
                    <i class="bi ${hasDeviceQuery ? "bi-search" : "bi-funnel"} d-block fs-3 mb-2 opacity-50" aria-hidden="true"></i>
                    <p class="mb-2">${emptyMessage}</p>
                    <button type="button" class="btn btn-sm btn-outline-primary rounded-pill px-3 btn-reset-devices-filter">
                        ${hasDeviceQuery && !hasZoneFilter ? "Xóa tìm kiếm" : "Xóa bộ lọc"}
                    </button>
                </div>
            `;
            renderPagination({
                container: DOM.devicesPagination,
                totalItems: 0,
                pageSize: DEVICES_PAGE_SIZE,
                currentPage: 1,
                unitLabel: "thiết bị",
                ariaLabel: "Phân trang thiết bị",
                onPageChange: () => {}
            });
            return;
        }

        const sortedDevices = [...filteredDevices].sort(compareDevicesPriority);
        const totalPages = Math.max(1, Math.ceil(sortedDevices.length / DEVICES_PAGE_SIZE));
        state.devicesPage = Math.min(Math.max(1, state.devicesPage), totalPages);
        const startIdx = (state.devicesPage - 1) * DEVICES_PAGE_SIZE;
        const pageDevices = sortedDevices.slice(startIdx, startIdx + DEVICES_PAGE_SIZE);

        const fragment = document.createDocumentFragment();

        pageDevices.forEach(d => {
            const online = isDeviceOnline(d);
            const soil = d.soilMoisture !== null && d.soilMoisture !== undefined ? Number(d.soilMoisture).toFixed(1) : null;
            const isIrrigating = d.isIrrigating;
            const isDemo = isDemoDevice(d);
            const simulated = isSimulatedDevice(d);
            const isVerifiedHardware = getHardwarePriority(d) === 2;

            let soilBadgeClass = "bg-success-subtle text-success border border-success-subtle";
            if (soil !== null) {
                const devDry = d.soilDryThreshold ?? 50;
                const devWet = d.soilWetThreshold ?? 85;
                if (Number(soil) < devDry) soilBadgeClass = "bg-danger text-white";
                else if (Number(soil) > devWet) soilBadgeClass = "bg-warning-subtle text-warning-emphasis border border-warning-subtle";
            }

            const valveBadgeClass = isIrrigating
                ? "bg-primary text-white"
                : "bg-light text-secondary border";

            const parcelName = d.parcelName || "Lô canh tác";
            const rssiVal = d.rssiDbm || -54;
            const sourceBadgeHtml = simulated
                ? '<span class="badge bg-info-subtle text-info-emphasis">Giả lập</span>'
                : isVerifiedHardware
                    ? '<span class="badge bg-success-subtle text-success border border-success-subtle">Phần cứng</span>'
                    : "";

            const div = document.createElement("div");
            div.className = "device-mini-card p-3 transition-all";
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
                                ${sourceBadgeHtml}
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

        renderPagination({
            container: DOM.devicesPagination,
            totalItems: sortedDevices.length,
            pageSize: DEVICES_PAGE_SIZE,
            currentPage: state.devicesPage,
            unitLabel: "thiết bị",
            ariaLabel: "Phân trang thiết bị",
            onPageChange: page => {
                state.devicesPage = page;
                renderDevicesList();
            }
        });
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
        }

        if (!select.dataset.zoneFilterBound) {
            select.dataset.zoneFilterBound = "1";
            select.addEventListener("change", function () {
                state.selectedZoneFilter = this.value;
                applyDeviceZoneFilter();
            });
        }
    }

    /**
     * Filter devices by selected Zone and reset to page 1
     */
    function applyDeviceZoneFilter() {
        state.devicesPage = 1;
        renderDevicesList();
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
        let isNewDevice = false;
        const incomingSource = payload.data_source ?? payload.dataSource ?? null;
        if (!device) {
            isNewDevice = true;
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
                dataSource: incomingSource,
                parcelId: payload.parcel_id || payload.parcelId || (state.parcels[0]?.id || null),
                parcelName: state.parcels[0]?.name || "Lô A1"
            };
            state.devices.push(device);
        }

        const wasOnline = isDeviceOnline(device);
        const prevPriority = getHardwarePriority(device);
        const prevIrrigating = Boolean(device.isIrrigating);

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

        if (incomingSource) device.dataSource = incomingSource;

        const rawPump = payload.pump_status ?? payload.pumpStatus;
        if (rawPump !== undefined && rawPump !== null) {
            const isWatering = (rawPump === "ĐANG TƯỚI" || rawPump === "BẬT" || rawPump === "ON" || rawPump === "Đang Bật");
            device.isIrrigating = isWatering;
            device.pumpStatus = isWatering ? "ON" : "OFF";
        }

        device.lastReadingAt = new Date().toISOString();
        device.isOnline = true;

        const priorityChanged = isNewDevice
            || !wasOnline
            || prevPriority !== getHardwarePriority(device)
            || prevIrrigating !== Boolean(device.isIrrigating);

        if (priorityChanged) {
            renderDevicesList();
        } else {
            // 3. Update Device Mini-Card in Block B directly without full HTML re-render
            const dotEl = document.getElementById(`dev-dot-${deviceId}`);
            if (dotEl) {
                dotEl.className = "device-status-dot online";
            }

            const soilBadge = document.getElementById(`dev-soil-badge-${deviceId}`);
            if (soilBadge && device.soilMoisture !== null) {
                const devDry = device.soilDryThreshold ?? 50;
                const devWet = device.soilWetThreshold ?? 85;
                soilBadge.textContent = device.soilMoisture.toFixed(1) + "%";
                if (device.soilMoisture < devDry) {
                    soilBadge.className = "badge bg-danger text-white font-monospace px-2 py-1";
                } else if (device.soilMoisture > devWet) {
                    soilBadge.className = "badge bg-warning-subtle text-warning-emphasis border border-warning-subtle font-monospace px-2 py-1";
                } else {
                    soilBadge.className = "badge bg-success-subtle text-success border border-success-subtle font-monospace px-2 py-1";
                }
            }

            const valveBadge = document.getElementById(`dev-valve-badge-${deviceId}`);
            if (valveBadge) {
                const isDemo = isDemoDevice(device);
                valveBadge.textContent = isDemo
                    ? "Chỉ giám sát"
                    : device.isIrrigating
                        ? "Đang tưới (ước tính)"
                        : device.pumpStatus === "OFF"
                            ? "Van: Tắt (ACK)"
                            : device.pumpStatus === "PENDING"
                                ? "Chờ phản hồi"
                                : "Van: Chưa xác định";
                valveBadge.className = device.isIrrigating
                    ? "badge bg-primary text-white rounded-pill px-2 py-1"
                    : "badge bg-light text-secondary border rounded-pill px-2 py-1";
            }

            const rssiSpan = document.getElementById(`dev-rssi-${deviceId}`);
            if (rssiSpan && device.rssiDbm !== null) {
                rssiSpan.textContent = device.rssiDbm;
            }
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
                const threshold = parcel?.irrigationThreshold ?? 50;
                const wetThreshold = parcel?.soilWetThreshold ?? 85;
                if (hasIrrigation) {
                    zoneStatusBadge.innerHTML = '<span class="badge bg-primary-subtle text-primary border border-primary-subtle rounded-pill px-3 py-1.5 fw-semibold d-inline-flex align-items-center gap-1.5"><span class="pulse-badge-dot bg-primary"></span>Đang tưới</span>';
                } else if (avgZoneSoil !== null && avgZoneSoil < threshold) {
                    zoneStatusBadge.innerHTML = '<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill px-3 py-1.5 fw-semibold"><i class="bi bi-exclamation-circle-fill me-1"></i>Cần tưới</span>';
                } else if (avgZoneSoil !== null && avgZoneSoil > wetThreshold) {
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

        if (DOM.modalInfoThreshold) {
            const dry = parcel.irrigationThreshold ?? 50;
            const wet = parcel.soilWetThreshold;
            DOM.modalInfoThreshold.textContent = wet && wet > dry ? `< ${dry}% (Lý tưởng ${dry}–${wet}%)` : `< ${dry}%`;
        }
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

        // Disease status inside parcel modal
        if (DOM.modalInfoDiseaseBox) {
            const activeDiseases = Array.isArray(parcel.activeDiseases) ? parcel.activeDiseases : [];
            const escInline = v => String(v ?? "").replace(/[&<>"']/g, ch => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;" }[ch]));
            if (activeDiseases.length > 0 || parcel.hasDiseaseLock) {
                const badges = activeDiseases.map(name => `<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill me-1"><i class="bi bi-bug-fill me-1"></i>${escInline(name)}</span>`).join("");
                const lockNote = parcel.hasDiseaseLock
                    ? '<div class="text-warning-emphasis mt-1"><i class="bi bi-lock-fill me-1"></i>Tưới tự động của lô hiện đang tạm dừng để xử lý bệnh.</div>'
                    : "";
                DOM.modalInfoDiseaseBox.innerHTML = `<div>${badges || '<span class="text-warning-emphasis fw-semibold">Đang theo dõi sau xử lý</span>'}</div>${lockNote}`;
            } else {
                DOM.modalInfoDiseaseBox.innerHTML = '<span class="text-success"><i class="bi bi-check-circle-fill me-1"></i>Không có bệnh hại đang điều trị.</span>';
            }
        }
        if (DOM.modalBtnToDiseases) {
            DOM.modalBtnToDiseases.href = `/Farmer/Diseases?parcelId=${parcel.id}`;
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
     * Wire a search input + clear button with IME-safe Escape reset
     */
    function bindSearchControl(inputEl, clearBtnEl, onQueryChange) {
        if (!inputEl) return;

        const syncClearButton = () => {
            if (clearBtnEl) {
                clearBtnEl.hidden = inputEl.value.trim().length === 0;
            }
        };

        inputEl.addEventListener("input", () => {
            syncClearButton();
            onQueryChange(inputEl.value);
        });

        inputEl.addEventListener("keydown", e => {
            if (e.key === "Escape" && !e.isComposing && inputEl.value.length > 0) {
                e.preventDefault();
                inputEl.value = "";
                syncClearButton();
                onQueryChange("");
            }
        });

        if (clearBtnEl) {
            clearBtnEl.addEventListener("click", () => {
                inputEl.value = "";
                syncClearButton();
                onQueryChange("");
                inputEl.focus();
            });
        }

        syncClearButton();
    }

    /**
     * Set up interactions: Event delegation for buttons and mini cards
     */
    function setupInteractions() {
        // 1. Detail button & search reset in Zones list
        if (DOM.zonesListContainer) {
            DOM.zonesListContainer.addEventListener("click", function (e) {
                const resetBtn = e.target.closest(".btn-reset-zones-search");
                if (resetBtn) {
                    state.zoneSearchQuery = "";
                    state.zonesPage = 1;
                    if (DOM.searchZonesInput) DOM.searchZonesInput.value = "";
                    if (DOM.clearZonesSearch) DOM.clearZonesSearch.hidden = true;
                    renderZonesList();
                    DOM.searchZonesInput?.focus();
                    return;
                }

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
                const resetBtn = e.target.closest(".btn-reset-devices-filter");
                if (resetBtn) {
                    state.deviceSearchQuery = "";
                    state.selectedZoneFilter = "all";
                    state.devicesPage = 1;
                    if (DOM.searchDevicesInput) DOM.searchDevicesInput.value = "";
                    if (DOM.clearDevicesSearch) DOM.clearDevicesSearch.hidden = true;
                    if (zoneChoices) {
                        try { zoneChoices.setChoiceByValue("all"); } catch (_) { /* ignore */ }
                    } else if (DOM.filterDeviceZone) {
                        DOM.filterDeviceZone.value = "all";
                    }
                    renderDevicesList();
                    DOM.searchDevicesInput?.focus();
                    return;
                }

                const card = e.target.closest(".device-mini-card");
                if (card) {
                    const deviceId = card.getAttribute("data-device-id");
                    if (deviceId) {
                        window.location.href = `/Farmer/Devices?deviceId=${encodeURIComponent(deviceId)}`;
                    }
                }
            });
        }

        // 3. Search controls for Zones & Devices
        bindSearchControl(DOM.searchZonesInput, DOM.clearZonesSearch, query => {
            state.zoneSearchQuery = query;
            state.zonesPage = 1;
            renderZonesList();
        });

        bindSearchControl(DOM.searchDevicesInput, DOM.clearDevicesSearch, query => {
            state.deviceSearchQuery = query;
            state.devicesPage = 1;
            renderDevicesList();
        });
    }

    function renderUnassignedGardenState() {
        state.gardenId = null;
        state.gardenName = "";
        state.parcels = [];
        state.devices = [];
        state.selectedZoneFilter = "all";
        state.hasLiveTelemetry = false;
        state.wasUnassigned = true;

        if (DOM.kpiAvgSoil) DOM.kpiAvgSoil.textContent = "--";
        if (DOM.kpiSoilRange) DOM.kpiSoilRange.textContent = "Chưa được phân công vườn";
        if (DOM.kpiAvgTemp) DOM.kpiAvgTemp.textContent = "--";
        if (DOM.kpiTempRange) DOM.kpiTempRange.textContent = "Chưa được phân công vườn";
        if (DOM.kpiAvgHumidity) DOM.kpiAvgHumidity.textContent = "--";
        if (DOM.kpiHumidityRange) DOM.kpiHumidityRange.textContent = "Chưa được phân công vườn";
        if (DOM.kpiAvgLight) DOM.kpiAvgLight.textContent = "--";
        if (DOM.kpiLightRange) DOM.kpiLightRange.textContent = "Chưa được phân công vườn";
        if (DOM.kpiStationRatio) DOM.kpiStationRatio.textContent = "0 / 0";
        if (DOM.kpiPumpSummary) {
            DOM.kpiPumpSummary.innerHTML = `
                <span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2.5 py-1 small d-inline-flex align-items-center gap-1.5">
                    <i class="bi bi-info-circle-fill" style="font-size: 10px;"></i>Chưa được phân công vườn
                </span>
            `;
        }

        if (DOM.zonesCountBadge) DOM.zonesCountBadge.textContent = "0 Lô";
        if (DOM.zonesListContainer) {
            DOM.zonesListContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-house-slash fs-1 d-block mb-2 text-warning opacity-75"></i>
                    <p class="mb-1 fw-semibold text-dark">Bạn hiện chưa được phân công vào vườn nào</p>
                    <p class="mb-0 small">Khi Quản lý vùng trồng phân công lại, dữ liệu lô canh tác sẽ tự động hiển thị.</p>
                </div>
            `;
        }
        if (DOM.devicesListContainer) {
            DOM.devicesListContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-cpu fs-1 d-block mb-2 text-secondary opacity-50"></i>
                    <p class="mb-0 small">Chưa có thiết bị nào trong phạm vi được phân công.</p>
                </div>
            `;
        }

        renderPagination({ container: DOM.zonesPagination, totalItems: 0, pageSize: ZONES_PAGE_SIZE, currentPage: 1, unitLabel: "lô", ariaLabel: "Phân trang lô canh tác", onPageChange: () => {} });
        renderPagination({ container: DOM.devicesPagination, totalItems: 0, pageSize: DEVICES_PAGE_SIZE, currentPage: 1, unitLabel: "thiết bị", ariaLabel: "Phân trang thiết bị", onPageChange: () => {} });
        populateZoneFilter();
        updateStreamBadge("Chưa được phân công vườn", "bg-warning-subtle text-warning-emphasis border-warning-subtle");

        document.querySelectorAll("#alert-counter, .alert-counter-mobile").forEach(counter => {
            counter.textContent = "0";
            counter.style.display = "none";
        });
        document.querySelectorAll("#disease-counter, .disease-counter-mobile").forEach(counter => {
            counter.textContent = "0";
            counter.style.display = "none";
        });
    }

    /**
     * Load initial snapshot from /Farmer/DashboardData
     */
    async function loadDashboardData() {
        try {
            const response = await fetch("/Farmer/DashboardData", { credentials: "same-origin", cache: "no-store" });
            if (response.status === 401 || (response.redirected && response.url.includes("/Account/Login"))) {
                window.location.href = "/Account/Login";
                return;
            }
            if (response.status === 403) {
                renderUnassignedGardenState();
                return;
            }
            if (!response.ok) throw new Error("Không thể tải dữ liệu bảng điều khiển.");
            const data = await response.json();

            const prevGardenId = state.gardenId;
            const wasUnassigned = Boolean(state.wasUnassigned);
            state.gardenId = data.gardenId;
            state.gardenName = data.gardenName || "";
            state.wasUnassigned = false;
            if ((prevGardenId && state.gardenId && prevGardenId !== state.gardenId) || (wasUnassigned && state.gardenId)) {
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
                isOnline: d.isOnline !== undefined
                    ? Boolean(d.isOnline)
                    : (String(d.status || "").trim().toLowerCase() !== "disabled"
                        && Boolean(d.lastReadingAt)
                        && ((Date.now() - (parseUtcDate(d.lastReadingAt)?.getTime() || 0)) / (1000 * 60) < 15))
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
            if (data.treatingDiseaseCount !== undefined) {
                document.querySelectorAll("#disease-counter, .disease-counter-mobile").forEach(counter => {
                    counter.textContent = data.treatingDiseaseCount;
                    counter.style.display = data.treatingDiseaseCount > 0 ? "" : "none";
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
