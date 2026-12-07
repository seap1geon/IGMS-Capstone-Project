(() => {
    "use strict";

    const root = document.getElementById("farmer-diseases-page");
    if (!root) return;

    const URLS = {
        data: root.dataset.diseasesUrl,
        create: root.dataset.createUrl,
        resolve: root.dataset.resolveUrl
    };

    const PAGE_SIZE = 5;

    const state = {
        parcels: [],
        records: [],
        diseases: [],
        severities: [],
        todayVietnam: "",
        selectedParcelId: root.dataset.initialParcel || "",
        statusFilter: "",
        searchQuery: "",
        page: 1,
        accessRevoked: false,
        loading: false
    };

    const DOM = {
        btnOpenRecord: document.getElementById("btn-open-record-disease"),
        btnReload: document.getElementById("btn-reload-diseases"),
        kpiTreating: document.getElementById("kpi-disease-treating"),
        kpiLocked: document.getElementById("kpi-disease-locked"),
        kpiResolved: document.getElementById("kpi-disease-resolved"),
        countAll: document.getElementById("disease-count-all"),
        countTreating: document.getElementById("disease-count-treating"),
        countResolved: document.getElementById("disease-count-resolved"),
        parcelFilter: document.getElementById("filter-disease-parcel"),
        quickSearch: document.getElementById("disease-quick-search"),
        listContainer: document.getElementById("farmer-diseases-list"),
        pagination: document.getElementById("farmer-diseases-pagination"),
        // Create modal
        createModalEl: document.getElementById("farmerDiseaseModal"),
        createForm: document.getElementById("farmer-disease-form"),
        fdParcel: document.getElementById("fd-parcel"),
        fdDisease: document.getElementById("fd-disease"),
        fdDetectedOn: document.getElementById("fd-detected-on"),
        fdAffectedPlants: document.getElementById("fd-affected-plants"),
        fdSeverity: document.getElementById("fd-severity"),
        fdMeasures: document.getElementById("fd-measures"),
        fdIrrigationSection: document.getElementById("fd-irrigation-section"),
        fdSubmitBtn: document.getElementById("fd-submit-btn"),
        // Resolve modal
        resolveModalEl: document.getElementById("farmerResolveDiseaseModal"),
        resolveForm: document.getElementById("farmer-resolve-form"),
        frParcelId: document.getElementById("fr-parcel-id"),
        frRecordId: document.getElementById("fr-record-id"),
        frSubtitle: document.getElementById("fr-subtitle"),
        frResumeSection: document.getElementById("fr-resume-section"),
        frResumePrompt: document.getElementById("fr-resume-prompt"),
        frResumeYes: document.getElementById("fr-resume-yes"),
        frRemainingNote: document.getElementById("fr-remaining-note"),
        frNote: document.getElementById("fr-note"),
        frSubmitBtn: document.getElementById("fr-submit-btn")
    };

    const createModal = DOM.createModalEl && window.bootstrap ? new bootstrap.Modal(DOM.createModalEl) : null;
    const resolveModal = DOM.resolveModalEl && window.bootstrap ? new bootstrap.Modal(DOM.resolveModalEl) : null;

    function getCsrfToken() {
        return document.querySelector('input[name="__RequestVerificationToken"]')?.value || "";
    }

    function esc(value) {
        return String(value ?? "").replace(/[&<>"']/g, ch => ({
            "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;"
        }[ch]));
    }

    function fold(value) {
        return String(value ?? "")
            .normalize("NFD")
            .replace(/[\u0300-\u036f]/g, "")
            .replace(/đ/g, "d")
            .replace(/Đ/g, "d")
            .toLowerCase()
            .trim();
    }

    function formatDate(dateStr) {
        if (!dateStr) return "--";
        const d = new Date(dateStr);
        if (Number.isNaN(d.getTime())) return String(dateStr).slice(0, 10);
        const pad = n => String(n).padStart(2, "0");
        return `${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()}`;
    }

    function formatDateTimeVn(utcStr) {
        if (!utcStr) return "";
        const d = new Date(utcStr);
        if (Number.isNaN(d.getTime())) return "";
        const pad = n => String(n).padStart(2, "0");
        return `${pad(d.getHours())}:${pad(d.getMinutes())} ${pad(d.getDate())}/${pad(d.getMonth() + 1)}`;
    }

    function formatShortDayVn(utcStr) {
        if (!utcStr) return "";
        const d = new Date(utcStr);
        if (Number.isNaN(d.getTime())) return "";
        const pad = n => String(n).padStart(2, "0");
        return `${pad(d.getDate())}/${pad(d.getMonth() + 1)}`;
    }

    function toast(message, tone = "success") {
        if (typeof window.igmsToast === "function") {
            window.igmsToast(message, tone, 4500);
        } else {
            alert(message);
        }
    }

    function updateSidebarDiseaseBadge(treatingCount) {
        document.querySelectorAll("#disease-counter, .disease-counter-mobile").forEach(el => {
            el.textContent = String(treatingCount);
            el.style.display = treatingCount > 0 ? "" : "none";
        });
    }

    function getParcelById(id) {
        return state.parcels.find(p => String(p.id) === String(id)) || null;
    }

    function getSelectValue(selectEl) {
        if (!selectEl) return "";
        const inst = selectEl._igmsChoices || selectEl._choices || selectEl.choicesInstance;
        if (inst && typeof inst.getValue === "function") {
            const val = inst.getValue(true);
            if (val !== undefined && val !== null) return String(val);
        }
        return String(selectEl.value ?? "");
    }

    function setChoicesOptions(selectEl, items, selectedValue) {
        if (!selectEl) return;
        const target = selectedValue !== undefined && selectedValue !== null ? String(selectedValue) : "";
        const inst = selectEl._igmsChoices || selectEl._choices || selectEl.choicesInstance;
        if (inst && typeof inst.setChoices === "function") {
            selectEl._igmsSyncing = true;
            try {
                if (typeof inst.clearStore === "function") inst.clearStore();
                inst.setChoices(
                    items.map(item => ({
                        value: String(item.value),
                        label: String(item.label),
                        selected: String(item.value) === target
                    })),
                    "value",
                    "label",
                    true
                );
                if (typeof inst.setChoiceByValue === "function" && items.some(item => String(item.value) === target)) {
                    inst.setChoiceByValue(target);
                }
            } finally {
                selectEl._igmsSyncing = false;
            }
            return;
        }

        selectEl.innerHTML = items
            .map(item => `<option value="${esc(item.value)}"${String(item.value) === target ? " selected" : ""}>${esc(item.label)}</option>`)
            .join("");
        selectEl.value = target;
    }

    function syncParcelFilterOptions() {
        if (!DOM.parcelFilter) return;

        // If selectedParcelId is no longer visible to farmer, clear it.
        if (state.selectedParcelId && !getParcelById(state.selectedParcelId)) {
            state.selectedParcelId = "";
        }

        const options = [
            { value: "", label: "Tất cả lô phụ trách" }
        ];
        state.parcels.forEach(p => {
            const suffix = p.treatingCount > 0 ? ` (${p.treatingCount} đang điều trị)` : "";
            options.push({
                value: String(p.id),
                label: `${p.name}${suffix}`
            });
        });

        setChoicesOptions(DOM.parcelFilter, options, state.selectedParcelId);
    }

    function populateCreateModalCatalog() {
        const defaultParcelId = (state.selectedParcelId && getParcelById(state.selectedParcelId))
            ? String(state.selectedParcelId)
            : (state.parcels[0] ? String(state.parcels[0].id) : "");

        if (DOM.fdParcel) {
            setChoicesOptions(
                DOM.fdParcel,
                state.parcels.map(p => ({ value: String(p.id), label: p.name })),
                defaultParcelId
            );
        }
        if (DOM.fdDisease && state.diseases.length) {
            setChoicesOptions(
                DOM.fdDisease,
                state.diseases.map(d => ({ value: d.code, label: d.name + (d.affectsRoot ? " (rễ, củ)" : "") })),
                state.diseases[0].code
            );
        }
        if (DOM.fdSeverity && state.severities.length) {
            setChoicesOptions(
                DOM.fdSeverity,
                state.severities.map(s => ({ value: s.code, label: s.name })),
                "Medium"
            );
        }
        if (DOM.fdDetectedOn && state.todayVietnam) {
            DOM.fdDetectedOn.value = state.todayVietnam;
            DOM.fdDetectedOn.max = state.todayVietnam;
        }
        renderIrrigationOptions();
    }

    function renderIrrigationOptions() {
        if (!DOM.fdIrrigationSection) return;
        const parcel = getParcelById(getSelectValue(DOM.fdParcel));
        if (!parcel || !parcel.hasActiveAutoIrrigation) {
            DOM.fdIrrigationSection.innerHTML = `
                <div class="alert alert-light border small text-secondary py-2 px-3 mb-0">
                    <i class="bi bi-info-circle me-1"></i>
                    Lô hiện chưa có thiết bị nào đang bật tưới tự động.
                </div>`;
            return;
        }

        const isAutoMode = parcel.irrigationMode === "Auto";
        const selectedDiseaseCode = getSelectValue(DOM.fdDisease);
        const selectedDisease = state.diseases.find(d => d.code === selectedDiseaseCode);
        const isRootDisease = Boolean(selectedDisease?.affectsRoot);

        let defaultAction = "keep";
        if (isRootDisease) {
            defaultAction = isAutoMode ? "diseased_rule" : "disable";
        } else {
            defaultAction = "keep";
        }

        const autoRuleHtml = isAutoMode ? `
            <label class="border rounded-3 p-2.5 d-flex align-items-start gap-2 mb-0" style="cursor:pointer;">
                <input type="radio" class="form-check-input mt-1" name="irrigationAction" value="diseased_rule"${defaultAction === "diseased_rule" ? " checked" : ""} />
                <span class="small">
                    <strong class="d-block text-dark">Chuyển sang chế độ hạn chế nước ("Lô có bệnh" 40%–50%)</strong>
                    <span class="text-muted">Giảm ngưỡng tưới của thiết bị tự động theo giai đoạn để tránh úng lan bệnh.</span>
                </span>
            </label>` : "";

        DOM.fdIrrigationSection.innerHTML = `
            <label class="form-label small fw-semibold mb-1.5">Tưới tự động của lô khi ghi nhận bệnh</label>
            <div class="d-flex flex-column gap-2">
                <label class="border rounded-3 p-2.5 d-flex align-items-start gap-2 mb-0" style="cursor:pointer;">
                    <input type="radio" class="form-check-input mt-1" name="irrigationAction" value="disable"${defaultAction === "disable" ? " checked" : ""} />
                    <span class="small">
                        <strong class="d-block text-dark">Tắt hẳn tưới tự động</strong>
                        <span class="text-muted">Cắt nước hoàn toàn cho các thiết bị trong lô cho đến khi xử lý xong bệnh.</span>
                    </span>
                </label>
                ${autoRuleHtml}
                <label class="border rounded-3 p-2.5 d-flex align-items-start gap-2 mb-0" style="cursor:pointer;">
                    <input type="radio" class="form-check-input mt-1" name="irrigationAction" value="keep"${defaultAction === "keep" ? " checked" : ""} />
                    <span class="small">
                        <strong class="d-block text-dark">Giữ nguyên quy tắc hiện tại</strong>
                        <span class="text-muted">Chỉ lưu sổ theo dõi bệnh, không thay đổi trạng thái tưới ngay lúc này.</span>
                    </span>
                </label>
            </div>`;
    }

    function renderSummary() {
        const treatingTotal = state.records.filter(r => r.status === "Treating").length;
        const resolvedTotal = state.records.filter(r => r.status === "Resolved").length;
        const lockedParcels = state.parcels.filter(p => p.hasDiseaseLock).length;

        if (DOM.kpiTreating) DOM.kpiTreating.textContent = String(treatingTotal);
        if (DOM.kpiLocked) DOM.kpiLocked.textContent = String(lockedParcels);
        if (DOM.kpiResolved) DOM.kpiResolved.textContent = String(resolvedTotal);

        const parcelScoped = state.selectedParcelId
            ? state.records.filter(r => String(r.parcelId) === String(state.selectedParcelId))
            : state.records;

        if (DOM.countAll) DOM.countAll.textContent = String(parcelScoped.length);
        if (DOM.countTreating) DOM.countTreating.textContent = String(parcelScoped.filter(r => r.status === "Treating").length);
        if (DOM.countResolved) DOM.countResolved.textContent = String(parcelScoped.filter(r => r.status === "Resolved").length);

        updateSidebarDiseaseBadge(treatingTotal);

        if (DOM.btnOpenRecord) {
            DOM.btnOpenRecord.disabled = state.parcels.length === 0 || state.accessRevoked;
        }
    }

    function getFilteredRecords() {
        const q = fold(state.searchQuery);
        return state.records.filter(r => {
            if (state.selectedParcelId && String(r.parcelId) !== String(state.selectedParcelId)) return false;
            if (state.statusFilter && r.status !== state.statusFilter) return false;
            if (!q) return true;
            const hay = fold(`${r.diseaseName} ${r.parcelName} ${r.severityLabel} ${r.measures || ""} ${r.recordedByName || ""} ${r.resolvedByName || ""} ${r.resolutionNote || ""}`);
            return hay.includes(q);
        });
    }

    function renderSeverityBadge(severity, label) {
        if (severity === "Severe") return `<span class="badge bg-danger-subtle text-danger border border-danger-subtle rounded-pill">${esc(label)}</span>`;
        if (severity === "Light") return `<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle rounded-pill">${esc(label)}</span>`;
        return `<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill">${esc(label)}</span>`;
    }

    function renderList() {
        renderSummary();

        if (state.accessRevoked) {
            DOM.listContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-shield-exclamation fs-1 d-block mb-2 text-warning"></i>
                    <p class="fw-semibold text-dark mb-1">Phạm vi phụ trách của bạn đã thay đổi</p>
                    <p class="small mb-0">Bạn hiện chưa được phân công vào vườn hoặc lô canh tác nào. Liên hệ quản lý vùng trồng để được cấp quyền.</p>
                </div>`;
            DOM.pagination.classList.add("d-none");
            return;
        }

        if (state.parcels.length === 0) {
            DOM.listContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-bounding-box fs-1 d-block mb-2 opacity-50"></i>
                    <p class="fw-semibold text-dark mb-1">Bạn chưa được phân công lô canh tác nào</p>
                    <p class="small mb-0">Khi quản lý vườn phân công lô cho bạn, sổ theo dõi bệnh hại của các lô đó sẽ hiển thị tại đây.</p>
                </div>`;
            DOM.pagination.classList.add("d-none");
            return;
        }

        const filtered = getFilteredRecords();
        if (filtered.length === 0) {
            const isEmptyCatalog = state.records.length === 0;
            DOM.listContainer.innerHTML = `
                <div class="text-center py-5 text-muted">
                    <i class="bi bi-clipboard2-check fs-1 d-block mb-2 text-success opacity-75"></i>
                    <p class="fw-semibold text-dark mb-1">${isEmptyCatalog ? "Chưa có ca bệnh nào được ghi nhận" : "Không tìm thấy bản ghi bệnh hại phù hợp"}</p>
                    <p class="small mb-0">${isEmptyCatalog ? "Nhấn nút “Ghi nhận bệnh” khi phát hiện dấu hiệu bệnh ngoài thực địa." : "Thử đổi bộ lọc lô, trạng thái hoặc từ khóa tìm kiếm."}</p>
                </div>`;
            DOM.pagination.classList.add("d-none");
            return;
        }

        const totalPages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
        state.page = Math.min(Math.max(1, state.page), totalPages);
        const start = (state.page - 1) * PAGE_SIZE;
        const pageItems = filtered.slice(start, start + PAGE_SIZE);

        const rowsHtml = pageItems.map(r => {
            const treating = r.status === "Treating";
            const parcel = getParcelById(r.parcelId);
            const hasDiseaseLock = Boolean(parcel?.hasDiseaseLock);
            const isAutoMode = parcel?.irrigationMode === "Auto";

            let irrigationHint = "";
            if (treating && hasDiseaseLock) {
                irrigationHint = `<div class="small text-warning-emphasis mt-1"><i class="bi bi-lock-fill me-1"></i>Tưới tự động của lô đang tạm tắt để xử lý bệnh.</div>`;
            } else if (treating && r.affectsRoot) {
                irrigationHint = `<div class="small text-muted mt-1"><i class="bi bi-droplet-half me-1"></i>${isAutoMode ? "Thiết bị tưới tự động đang dùng quy tắc “Lô có bệnh”." : "Thiết bị của lô đang dùng quy tắc tùy chỉnh."}</div>`;
            }

            const plantsText = r.affectedPlants != null ? ` · <strong>${Number(r.affectedPlants).toLocaleString("vi-VN")} cây</strong>` : "";
            const resolutionHtml = !treating && r.resolutionNote
                ? `<div class="small text-success-emphasis mt-1"><i class="bi bi-check2-all me-1"></i>Kết quả: ${esc(r.resolutionNote)}</div>`
                : "";
            const actorHtml = treating
                ? `<div class="small text-muted mt-1">Ghi nhận: <strong class="text-dark">${esc(r.recordedByName)}</strong> · ${formatDateTimeVn(r.createdAt)}</div>`
                : `<div class="small text-muted mt-1">Ghi nhận: ${esc(r.recordedByName)}${r.resolvedByName ? ` · Xử lý: <strong class="text-dark">${esc(r.resolvedByName)}</strong>` : ""}</div>`;

            const statusBadge = treating
                ? `<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle rounded-pill px-2.5 py-1.5 fw-semibold"><i class="bi bi-hourglass-split me-1"></i>Đang xử lý</span>`
                : `<span class="badge bg-success-subtle text-success border border-success-subtle rounded-pill px-2.5 py-1.5 fw-semibold"><i class="bi bi-check-circle-fill me-1"></i>Xong ${formatShortDayVn(r.resolvedAt)}</span>`;

            const actionBtn = treating
                ? `<button type="button" class="btn btn-sm btn-outline-success rounded-pill px-3 py-1 fw-semibold btn-resolve-disease" data-record-id="${r.id}">
                       <i class="bi bi-check2 me-1"></i>Đã xử lý
                   </button>`
                : "";

            return `
                <div class="border rounded-3 p-3 mb-2.5 bg-white shadow-sm-hover transition-all">
                    <div class="row g-2.5 align-items-center">
                        <div class="col-12 col-lg-3">
                            <div class="d-flex align-items-start gap-2.5">
                                <div class="rounded-3 d-flex align-items-center justify-content-center flex-shrink-0 ${treating ? "bg-danger-subtle text-danger" : "bg-success-subtle text-success"}" style="width: 38px; height: 38px;">
                                    <i class="bi ${treating ? "bi-bug-fill" : "bi-clipboard2-check-fill"}"></i>
                                </div>
                                <div class="min-w-0">
                                    <div class="fw-bold text-dark">${esc(r.diseaseName)}</div>
                                    <div class="small text-muted">${r.affectsRoot ? "Bệnh ở rễ, củ" : "Bệnh ở lá"}</div>
                                    <span class="badge bg-light text-dark border rounded-pill mt-1 fw-medium">
                                        <i class="bi bi-bounding-box me-1 text-success"></i>${esc(r.parcelName)}
                                    </span>
                                </div>
                            </div>
                        </div>
                        <div class="col-6 col-lg-2">
                            <div class="small text-muted">Ngày phát hiện</div>
                            <div class="fw-semibold text-dark tabular-nums">${formatDate(r.detectedOn)}</div>
                        </div>
                        <div class="col-12 col-lg-4">
                            <div class="d-flex flex-wrap align-items-center gap-1.5 mb-1">
                                ${renderSeverityBadge(r.severity, r.severityLabel)}
                                <span class="small text-secondary">${plantsText}</span>
                            </div>
                            <div class="small text-dark">${r.measures ? esc(r.measures) : '<span class="text-muted">Chưa ghi biện pháp</span>'}</div>
                            ${irrigationHint}
                            ${resolutionHtml}
                            ${actorHtml}
                        </div>
                        <div class="col-6 col-lg-3 d-flex flex-column flex-sm-row align-items-start align-items-sm-center justify-content-lg-end gap-2">
                            ${statusBadge}
                            ${actionBtn}
                        </div>
                    </div>
                </div>`;
        }).join("");

        DOM.listContainer.innerHTML = rowsHtml;

        const end = Math.min(filtered.length, start + PAGE_SIZE);
        DOM.pagination.classList.remove("d-none");
        if (totalPages <= 1) {
            DOM.pagination.innerHTML = `
                <div class="d-flex align-items-center justify-content-between flex-wrap gap-2 pt-2 border-top">
                    <small class="text-muted">Hiển thị ${start + 1}–${end} / ${filtered.length} bản ghi · Trang 1 / 1</small>
                </div>`;
        } else {
            const pageButtons = [];
            for (let p = 1; p <= totalPages; p++) {
                pageButtons.push(
                    `<li class="page-item${p === state.page ? " active" : ""}">`
                    + `<button type="button" class="page-link" data-page-num="${p}"${p === state.page ? ' aria-current="page"' : ""}>${p}</button></li>`
                );
            }
            DOM.pagination.innerHTML = `
                <div class="d-flex align-items-center justify-content-between flex-wrap gap-2 pt-2 border-top">
                    <small class="text-muted">Hiển thị ${start + 1}–${end} / ${filtered.length} bản ghi (5 bản ghi/trang)</small>
                    <nav aria-label="Phân trang sổ bệnh hại">
                        <ul class="pagination pagination-sm mb-0">
                            <li class="page-item${state.page <= 1 ? " disabled" : ""}">
                                <button type="button" class="page-link" data-page-nav="prev"${state.page <= 1 ? " disabled" : ""} aria-label="Trang trước">&lsaquo; Trước</button>
                            </li>
                            ${pageButtons.join("")}
                            <li class="page-item${state.page >= totalPages ? " disabled" : ""}">
                                <button type="button" class="page-link" data-page-nav="next"${state.page >= totalPages ? " disabled" : ""} aria-label="Trang sau">Sau &rsaquo;</button>
                            </li>
                        </ul>
                    </nav>
                </div>`;
        }
    }

    function openResolveModal(recordId) {
        const record = state.records.find(r => String(r.id) === String(recordId));
        if (!record) return;
        const parcel = getParcelById(record.parcelId);
        const canAskResume = Boolean(parcel && (parcel.hasActiveAutoIrrigation || parcel.hasDiseaseLock));
        const treatingRootCount = parcel?.treatingRootCount || 0;
        const treatingTotalCount = parcel?.treatingCount || 0;
        const hasOtherRootDisease = record.affectsRoot ? treatingRootCount > 1 : treatingRootCount > 0;
        const shouldConfirmResume = canAskResume && !hasOtherRootDisease &&
            ((record.affectsRoot && treatingRootCount === 1)
                || (!record.affectsRoot && treatingRootCount === 0 && treatingTotalCount === 1 && Boolean(parcel?.hasDiseaseLock)));

        DOM.frParcelId.value = String(record.parcelId);
        DOM.frRecordId.value = String(record.id);
        DOM.frSubtitle.textContent = `${record.diseaseName} · ${record.parcelName}`;
        DOM.frNote.value = "";

        if (shouldConfirmResume) {
            DOM.frResumeSection.classList.remove("d-none");
            DOM.frResumePrompt.textContent = record.affectsRoot
                ? `Đã xử lý xong ${record.diseaseName} tại ${record.parcelName}. Bạn có muốn bật lại tưới tự động bình thường cho lô này không?`
                : `Lô ${record.parcelName} đang tạm dừng tưới tự động do bệnh. Bạn có muốn bật lại tưới tự động ngay bây giờ không?`;
            if (DOM.frResumeYes) DOM.frResumeYes.checked = true;
            DOM.frRemainingNote.classList.add("d-none");
        } else {
            DOM.frResumeSection.classList.add("d-none");
            DOM.frRemainingNote.classList.toggle("d-none", !hasOtherRootDisease);
        }

        resolveModal?.show();
    }

    async function loadBoard() {
        if (state.loading) return;
        state.loading = true;
        try {
            const resp = await fetch(URLS.data, { credentials: "same-origin" });
            if (resp.status === 401) {
                window.location.href = "/Account/Login";
                return;
            }
            if (resp.status === 403) {
                state.accessRevoked = true;
                state.parcels = [];
                state.records = [];
                renderList();
                return;
            }
            if (!resp.ok) throw new Error(`HTTP ${resp.status}`);

            const data = await resp.json();
            state.accessRevoked = false;
            state.parcels = Array.isArray(data.parcels) ? data.parcels : [];
            state.records = Array.isArray(data.records) ? data.records : [];
            state.diseases = Array.isArray(data.diseases) ? data.diseases : [];
            state.severities = Array.isArray(data.severities) ? data.severities : [];
            state.todayVietnam = data.todayVietnam || "";

            syncParcelFilterOptions();
            populateCreateModalCatalog();
            renderList();
        } catch (err) {
            console.error("Load farmer diseases failed:", err);
            DOM.listContainer.innerHTML = `
                <div class="alert alert-danger rounded-3 mb-0 small">
                    <i class="bi bi-exclamation-triangle-fill me-1"></i>
                    Không tải được sổ theo dõi bệnh hại. Vui lòng thử nhấn “Làm mới”.
                </div>`;
        } finally {
            state.loading = false;
        }
    }

    async function handleCreateSubmit(event) {
        event.preventDefault();
        const parcelId = Number(getSelectValue(DOM.fdParcel));
        if (!parcelId) {
            toast("Vui lòng chọn lô canh tác.", "warning");
            return;
        }

        const irrigationRadio = DOM.createForm.querySelector('input[name="irrigationAction"]:checked');
        const affectedRaw = DOM.fdAffectedPlants.value.trim();
        const payload = {
            diseaseCode: getSelectValue(DOM.fdDisease),
            detectedOn: DOM.fdDetectedOn.value,
            affectedPlants: affectedRaw === "" ? null : Number(affectedRaw),
            severity: getSelectValue(DOM.fdSeverity),
            measures: DOM.fdMeasures.value.trim() || null,
            irrigationAction: irrigationRadio ? irrigationRadio.value : null
        };

        DOM.fdSubmitBtn.disabled = true;
        try {
            const resp = await fetch(`${URLS.create}?parcelId=${encodeURIComponent(parcelId)}`, {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": getCsrfToken()
                },
                body: JSON.stringify(payload)
            });
            const body = await resp.json().catch(() => ({}));
            if (!resp.ok) {
                toast(body.message || "Không thể ghi nhận bệnh hại. Vui lòng kiểm tra lại dữ liệu.", "danger");
                return;
            }
            createModal?.hide();
            DOM.fdAffectedPlants.value = "";
            DOM.fdMeasures.value = "";
            toast(body.message || "Đã ghi nhận bệnh hại thành công.", "success");
            await loadBoard();
        } catch (err) {
            console.error("Create disease error:", err);
            toast("Lỗi kết nối máy chủ khi ghi nhận bệnh hại.", "danger");
        } finally {
            DOM.fdSubmitBtn.disabled = false;
        }
    }

    async function handleResolveSubmit(event) {
        event.preventDefault();
        const parcelId = Number(DOM.frParcelId.value);
        const recordId = Number(DOM.frRecordId.value);
        if (!parcelId || !recordId) return;

        const showResume = !DOM.frResumeSection.classList.contains("d-none");
        const resumeRadio = showResume ? DOM.resolveForm.querySelector('input[name="resumeAuto"]:checked') : null;
        const payload = {
            note: DOM.frNote.value.trim() || null,
            resumeAuto: resumeRadio ? resumeRadio.value === "true" : null
        };

        DOM.frSubmitBtn.disabled = true;
        try {
            const resp = await fetch(`${URLS.resolve}?parcelId=${encodeURIComponent(parcelId)}&id=${encodeURIComponent(recordId)}`, {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": getCsrfToken()
                },
                body: JSON.stringify(payload)
            });
            const body = await resp.json().catch(() => ({}));
            if (!resp.ok) {
                toast(body.message || "Không thể cập nhật trạng thái xử lý bệnh.", "danger");
                return;
            }
            resolveModal?.hide();
            toast(body.message || "Đã đánh dấu xử lý xong bệnh hại.", "success");
            await loadBoard();
        } catch (err) {
            console.error("Resolve disease error:", err);
            toast("Lỗi kết nối máy chủ khi xử lý bệnh hại.", "danger");
        } finally {
            DOM.frSubmitBtn.disabled = false;
        }
    }

    // Event bindings
    DOM.btnOpenRecord?.addEventListener("click", () => {
        populateCreateModalCatalog();
        createModal?.show();
    });

    DOM.btnReload?.addEventListener("click", () => { void loadBoard(); });
    DOM.fdParcel?.addEventListener("change", renderIrrigationOptions);
    DOM.fdDisease?.addEventListener("change", renderIrrigationOptions);
    DOM.createForm?.addEventListener("submit", handleCreateSubmit);
    DOM.resolveForm?.addEventListener("submit", handleResolveSubmit);

    document.querySelectorAll('input[name="disease-status-tab"]').forEach(tab => {
        tab.addEventListener("change", () => {
            state.statusFilter = tab.value;
            state.page = 1;
            renderList();
        });
    });

    DOM.parcelFilter?.addEventListener("change", () => {
        state.selectedParcelId = getSelectValue(DOM.parcelFilter);
        state.page = 1;
        renderList();
    });

    DOM.quickSearch?.addEventListener("input", () => {
        state.searchQuery = DOM.quickSearch.value || "";
        state.page = 1;
        renderList();
    });

    DOM.listContainer?.addEventListener("click", event => {
        const btn = event.target.closest(".btn-resolve-disease");
        if (btn) openResolveModal(btn.dataset.recordId);
    });

    DOM.pagination?.addEventListener("click", event => {
        const numBtn = event.target.closest("[data-page-num]");
        if (numBtn) {
            const nextPage = Number(numBtn.dataset.pageNum);
            if (nextPage && nextPage !== state.page) {
                state.page = nextPage;
                renderList();
            }
            return;
        }
        const nav = event.target.closest("[data-page-nav]");
        if (!nav) return;
        if (nav.dataset.pageNav === "prev" && state.page > 1) state.page--;
        if (nav.dataset.pageNav === "next") state.page++;
        renderList();
    });

    // Handle SignalR realtime updates & scope changes gracefully without interrupting open modals
    let liveReloadTimer = null;
    let pendingLiveReload = false;
    function isAnyModalOpen() {
        return Boolean(
            (DOM.createModalEl && DOM.createModalEl.classList.contains("show")) ||
            (DOM.resolveModalEl && DOM.resolveModalEl.classList.contains("show"))
        );
    }
    function scheduleLiveReload() {
        clearTimeout(liveReloadTimer);
        liveReloadTimer = setTimeout(() => {
            if (isAnyModalOpen()) {
                pendingLiveReload = true;
                return;
            }
            void loadBoard();
        }, 350);
    }
    [DOM.createModalEl, DOM.resolveModalEl].forEach(el => {
        el?.addEventListener("hidden.bs.modal", () => {
            if (pendingLiveReload) {
                pendingLiveReload = false;
                scheduleLiveReload();
            }
        });
    });

    window.__igmsHandlesScopeChanged = true;
    window.addEventListener("igms:scope-changed", scheduleLiveReload);
    window.addEventListener("igms:alerts-updated", scheduleLiveReload);

    void loadBoard();
})();
