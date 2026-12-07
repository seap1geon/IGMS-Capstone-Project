/*
 * IGMS · FarmManager · Trang Thiết bị IoT (Views/FarmManager/Nodes.cshtml).
 *  - Nạp trạng thái tưới thật (máy chủ, data-irrigating-sec) vào phiên tưới của manager-irrigation.js.
 *  - Thanh lọc: tìm mã thiết bị / lô / vườn, ô chọn vườn có tìm kiếm, lọc trạng thái, đổi dạng Thẻ / Bảng.
 *  - Phân trang phía trình duyệt: 6 thẻ mỗi vườn, 10 dòng ở dạng bảng (dùng window.igmsPager của manager-lists.js).
 *  - Khóa nút "Điều khiển tưới" khi thiết bị mất kết nối hoặc chưa gắn lô; mở lại khi trực tuyến hoặc đang tưới.
 * Chỉ đọc/ghi phần tử trong #manager-nodes; không đổi API, SignalR hay hộp thoại có sẵn.
 * Phải nạp TRƯỚC manager-irrigation.js.
 */
(() => {
    "use strict";

    const root = document.getElementById("manager-nodes");
    if (!root) return;

    const cards = [...root.querySelectorAll("article[data-node-card]")];

    /* ---------- 1. Trạng thái tưới từ máy chủ -> phiên tưới (sessionStorage của manager-irrigation.js) ---------- */
    (function seedIrrigationSessions() {
        const KEY = "igms.manager.irrigation";
        try {
            const sessions = JSON.parse(sessionStorage.getItem(KEY) || "{}");
            const now = Date.now();
            cards.forEach(card => {
                const key = `${card.dataset.gardenId}|${card.dataset.deviceCode}`;
                const seconds = parseInt(card.dataset.irrigatingSec || "0", 10) || 0;
                if (seconds > 0) {
                    const deadline = now + seconds * 1000;
                    const current = sessions[key];
                    if (!current || !(current.deadline > now)) sessions[key] = { deadline, total: seconds };
                    else current.deadline = deadline; // máy chủ là nguồn đúng về thời gian còn lại
                } else if (sessions[key]) {
                    delete sessions[key]; // máy chủ báo đã dừng / hết giờ / lỗi
                }
            });
            sessionStorage.setItem(KEY, JSON.stringify(sessions));
        } catch { /* sessionStorage không dùng được: chỉ còn trạng thái của phiên hiện tại */ }
    })();

    if (cards.length === 0) return;

    /* ---------- Đưa hộp thoại của từng thiết bị ra khỏi khung vườn ----------
       Hộp thoại "Chi tiết & cấu hình" / "Xóa thiết bị" được render cạnh thẻ, tức là bên trong khung vườn.
       Khung vườn bị ẩn (dạng bảng, hoặc bị bộ lọc ẩn) thì hộp thoại cũng bị ẩn theo: Bootstrap vẫn bật lớp nền mờ
       nhưng không thấy hộp thoại, trang như bị đơ. Chuyển các hộp thoại cấp ngoài cùng sang một khối luôn hiện
       ở cuối #manager-nodes (vẫn trong #manager-nodes để các sự kiện giao cho root vẫn chạy; id giữ nguyên). */
    (function hoistModals() {
        const holder = document.createElement("div");
        holder.dataset.mnModals = "";
        holder.style.display = "contents"; // không tạo thêm khoảng trống trong cột flex của trang
        root.querySelectorAll("section[data-mn-garden] .modal").forEach(modal => {
            if (modal.parentElement.closest(".modal")) return; // hộp thoại lồng trong hộp thoại khác: đi cùng hộp cha
            holder.appendChild(modal);
        });
        if (holder.childElementCount) root.appendChild(holder);
    })();

    const pager = window.igmsPager;
    const fold = value => (value || "").replace(/\s+/g, " ").trim().normalize("NFD").replace(/[̀-ͯ]/g, "")
        .replace(/đ/g, "d").replace(/Đ/g, "D").toLowerCase();
    const storage = {
        get(key) { try { return localStorage.getItem(key); } catch { return null; } },
        set(key, value) { try { localStorage.setItem(key, value); } catch { /* bỏ qua */ } }
    };

    const filterBar = root.querySelector("[data-mn-filter]");
    const searchInput = filterBar?.querySelector("[data-mn-search]");
    const statusButtons = [...(filterBar?.querySelectorAll("[data-mn-status]") || [])];
    const viewButtons = [...(filterBar?.querySelectorAll("[data-mn-view]") || [])];
    const gardens = [...root.querySelectorAll("section[data-mn-garden]")];
    const tableCard = root.querySelector("[data-mn-table]");
    const rows = [...(tableCard?.querySelectorAll("tr[data-mn-row]") || [])];
    const rowById = new Map(rows.map(row => [row.dataset.mnRow, row]));
    const emptyState = root.querySelector("[data-mn-empty]");
    const gardensFoot = root.querySelector("[data-mn-gardens-foot]");
    const GRID_SIZE = 6;
    const TABLE_SIZE = 10;
    const GARDENS_SIZE = 5;
    const VIEW_KEY = "igms.nodes.view";
    const COLLAPSED_KEY = "igms.nodes.collapsed";

    const state = {
        term: "",
        garden: "",          // "" = tất cả vườn
        parcel: "",          // "" = tất cả lô trong vườn đang chọn
        status: "all",
        view: storage.get(VIEW_KEY) === "table" ? "table" : "grid",
        gardenPages: new Map(gardens.map(section => [section, { page: 1 }])),
        gardensPage: { page: 1 },
        tablePage: { page: 1 }
    };

    /* ---------- Thu gọn / mở từng vườn ----------
       Lần đầu (chưa lưu lựa chọn): ít hơn 3 vườn thì mở hết, nhiều hơn thì chỉ mở vườn đầu tiên. */
    const collapsed = (() => {
        const saved = storage.get(COLLAPSED_KEY);
        if (saved !== null) { try { return new Set(JSON.parse(saved)); } catch { /* lưu hỏng: dùng mặc định */ } }
        return new Set(gardens.length < 3 ? [] : gardens.slice(1).map(section => section.dataset.mnGarden));
    })();
    function setCollapsed(section, value) {
        section.classList.toggle("is-collapsed", value);
        section.querySelector("[data-mn-toggle]")?.setAttribute("aria-expanded", String(!value));
    }
    // Bấm vào bất kỳ chỗ nào trên dòng tiêu đề vườn (trừ nút/đường dẫn như "Chỉ xem vườn này") để thu / mở.
    gardens.forEach(section => {
        const head = section.querySelector(".nd-garden-head");
        if (!head || !section.querySelector("[data-mn-toggle]")) return; // giao diện cũ: không có nút thu/mở
        setCollapsed(section, collapsed.has(section.dataset.mnGarden));
        head.classList.add("mn-head-toggle");
        head.addEventListener("click", event => {
            const control = event.target.closest("a, button, input, select, label");
            if (control && !control.matches("[data-mn-toggle]")) return;
            const next = !section.classList.contains("is-collapsed");
            setCollapsed(section, next);
            next ? collapsed.add(section.dataset.mnGarden) : collapsed.delete(section.dataset.mnGarden);
            storage.set(COLLAPSED_KEY, JSON.stringify([...collapsed]));
        });
    });

    /* ---------- Trạng thái từng thiết bị (đọc trực tiếp từ thẻ, SignalR cập nhật thẻ) ---------- */
    const badgeOf = card => document.getElementById(`live-status-badge-${card.dataset.nodeCard}`);
    const isOnline = card => {
        const badge = badgeOf(card);
        return badge ? badge.classList.contains("ig-chip-green") : card.dataset.online === "1";
    };
    const isAssigned = card => card.dataset.assigned === "1";
    const isIrrigating = card => card.classList.contains("is-irrigating");
    const matchesStatus = (card, status) =>
        status === "all" ||
        (status === "online" && isOnline(card)) ||
        (status === "offline" && !isOnline(card)) ||
        (status === "unassigned" && !isAssigned(card)) ||
        (status === "irrigating" && isIrrigating(card));
    const searchText = new Map(cards.map(card => [card, fold([
        card.dataset.deviceCode, card.dataset.parcelName, card.dataset.gardenName,
        card.querySelector(".nd-rule-value")?.textContent
    ].join(" "))]));

    /* ---------- Khóa / mở nút Điều khiển tưới ---------- */
    function blockReason(card) {
        if (isIrrigating(card)) return ""; // luôn cho mở để dừng tưới
        if (!isAssigned(card)) return "Thiết bị chưa gắn lô – không gửi được lệnh tưới";
        if (!isOnline(card)) return "Thiết bị đang mất kết nối – không gửi được lệnh tưới";
        return "";
    }
    function applyIrrigateLock(wrap, reason) {
        const button = wrap?.querySelector("[data-irrigation-open]");
        if (!button) return;
        const locked = reason !== "";
        if (button.disabled !== locked) button.disabled = locked;
        button.classList.toggle("ig-btn-primary", !locked);
        button.classList.toggle("mn-btn-off", locked);
        if (locked) wrap.setAttribute("title", reason);
        else wrap.removeAttribute("title");
    }

    /* ---------- Dạng bảng: chép số đo và trạng thái từ thẻ ---------- */
    const LIVE = { soil: "live-soil-", temp: "live-temp-", humidity: "live-humidity-", light: "live-light-" };
    function syncRow(card) {
        const row = rowById.get(card.dataset.nodeCard);
        if (!row) return;
        Object.entries(LIVE).forEach(([field, prefix]) => {
            const source = document.getElementById(prefix + card.dataset.nodeCard);
            const target = row.querySelector(`[data-mn-live="${field}"]`);
            if (source && target && target.textContent !== source.textContent) target.textContent = source.textContent;
        });
        const statusCell = row.querySelector("[data-mn-row-status]");
        const badge = badgeOf(card);
        if (statusCell && badge) {
            const irrigationChip = card.querySelector("[data-irrigation-chip]");
            const html = badge.outerHTML.replace(/\sid="[^"]*"/, "") +
                (isIrrigating(card) && irrigationChip ? irrigationChip.outerHTML.replace(/\sd-none/, "") : "");
            if (statusCell.innerHTML !== html) statusCell.innerHTML = html;
        }
        applyIrrigateLock(row.querySelector("[data-mn-irrigate]"), blockReason(card));
    }
    function syncCard(card) {
        applyIrrigateLock(card.querySelector("[data-mn-irrigate]"), blockReason(card));
        syncRow(card);
    }

    /* ---------- Ô chọn có tìm kiếm dùng chung cho Vườn và Lô theo vườn ---------- */
    const escapeHtml = text => text.replace(/[&<>"']/g, ch => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[ch]));
    function highlight(name, term) {
        if (!term) return escapeHtml(name);
        const folded = fold(name);
        const at = folded.indexOf(term);
        // fold() giữ nguyên độ dài chuỗi cho chữ tiếng Việt thường gặp, nên vị trí khớp dùng được trên tên gốc.
        if (at < 0 || folded.length !== name.replace(/\s+/g, " ").trim().length) return escapeHtml(name);
        const clean = name.replace(/\s+/g, " ").trim();
        return `${escapeHtml(clean.slice(0, at))}<b>${escapeHtml(clean.slice(at, at + term.length))}</b>${escapeHtml(clean.slice(at + term.length))}`;
    }

    function createSearchCombo(comboEl, config) {
        if (!comboEl) return null;
        const input = comboEl.querySelector("[data-mn-combo-input]");
        const menu = comboEl.querySelector("[data-mn-combo-menu]");
        const icon = comboEl.querySelector("[data-mn-combo-icon]");
        let items = [];
        let activeIndex = -1;

        function renderMenu() {
            if (!menu) return;
            const term = fold(input.value);
            const options = config.getOptions();
            const matched = options.filter(option => !term || fold(option.name).includes(term));
            const currentVal = config.getValue();
            items = [{ id: "", name: config.allLabel, count: config.getAllCount(), all: true }, ...matched];
            activeIndex = Math.max(0, items.findIndex(item => item.id === currentVal));

            const hint = options.length === 0
                ? `<div class="mn-combo-hint">${escapeHtml(config.noDataHint || config.emptyHint)}</div>`
                : matched.length === 0
                    ? `<div class="mn-combo-hint">${escapeHtml(config.emptyHint)}</div>`
                    : term
                        ? `<div class="mn-combo-hint">${matched.length} ${config.unitLabel} khớp · không phân biệt hoa thường, có/không dấu</div>`
                        : "";

            menu.innerHTML = items.map((item, index) => `
                <div class="mn-combo-item${index === activeIndex ? " is-hl" : ""}${item.id === currentVal ? " is-selected" : ""}" role="option"
                     id="${config.optionIdPrefix}${index}" data-index="${index}" aria-selected="${item.id === currentVal}">
                    <i class="bi ${item.all ? "bi-grid-3x3-gap" : config.iconClass}" aria-hidden="true"></i>
                    <span class="mn-combo-name">${item.all ? escapeHtml(config.allLabel) : highlight(item.name, term)}</span>
                    <span class="mn-combo-n">${item.count}</span>
                </div>`).join("") + hint;
            input.setAttribute("aria-activedescendant", activeIndex >= 0 ? `${config.optionIdPrefix}${activeIndex}` : "");
        }

        function open() {
            if (!menu) return;
            menu.classList.remove("d-none");
            comboEl.classList.add("is-open");
            input.setAttribute("aria-expanded", "true");
            if (icon) icon.className = "bi bi-search";
            renderMenu();
        }

        function syncDisplay() {
            const currentVal = config.getValue();
            const selected = config.getOptions().find(option => option.id === currentVal);
            comboEl.classList.toggle("has-value", Boolean(currentVal));
            if (input) input.value = selected ? selected.name : "";
        }

        function close() {
            if (!menu) return;
            menu.classList.add("d-none");
            comboEl.classList.remove("is-open");
            input.setAttribute("aria-expanded", "false");
            if (icon) icon.className = `bi ${config.iconClass}`;
            syncDisplay();
        }

        function pick(index) {
            const item = items[index];
            if (!item) return;
            config.onPick(item);
            close();
            input.blur();
        }

        input.addEventListener("focus", () => { input.select(); open(); });
        input.addEventListener("input", () => { if (!comboEl.classList.contains("is-open")) open(); else renderMenu(); });
        input.addEventListener("keydown", event => {
            if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                if (!comboEl.classList.contains("is-open")) open();
                activeIndex = Math.min(items.length - 1, Math.max(0, activeIndex + (event.key === "ArrowDown" ? 1 : -1)));
                menu.querySelectorAll(".mn-combo-item").forEach((el, index) => el.classList.toggle("is-hl", index === activeIndex));
                menu.querySelector(".mn-combo-item.is-hl")?.scrollIntoView({ block: "nearest" });
                input.setAttribute("aria-activedescendant", `${config.optionIdPrefix}${activeIndex}`);
            } else if (event.key === "Enter") {
                event.preventDefault();
                if (comboEl.classList.contains("is-open")) pick(activeIndex);
            } else if (event.key === "Escape") {
                close();
                input.blur();
            }
        });
        menu.addEventListener("mousedown", event => event.preventDefault()); // giữ focus để chọn được
        menu.addEventListener("click", event => {
            const item = event.target.closest(".mn-combo-item");
            if (item) pick(Number(item.dataset.index));
        });
        const toggleBtn = comboEl.querySelector("[data-mn-combo-toggle]");
        toggleBtn?.addEventListener("click", () => {
            if (input.disabled) return;
            if (comboEl.classList.contains("is-open")) { close(); input.blur(); }
            else input.focus();
        });
        document.addEventListener("click", event => { if (!comboEl.contains(event.target)) close(); });

        return {
            close,
            syncDisplay,
            setPlaceholder(text) { if (input) input.placeholder = text; },
            setVisible(visible) { comboEl.classList.toggle("d-none", !visible); },
            setDisabled(disabled, title = "") {
                if (disabled) close();
                comboEl.classList.toggle("is-disabled", disabled);
                if (input) input.disabled = disabled;
                if (toggleBtn) toggleBtn.disabled = disabled;
                if (title) comboEl.setAttribute("title", title);
                else comboEl.removeAttribute("title");
            }
        };
    }

    const ownedParcels = (() => {
        try {
            const raw = filterBar?.dataset.mnParcels;
            const parsed = raw ? JSON.parse(raw) : [];
            return Array.isArray(parsed) ? parsed : [];
        } catch {
            return [];
        }
    })();

    const gardenOptions = [...new Map(cards.map(card => [card.dataset.gardenId, card.dataset.gardenName])).entries()]
        .map(([id, name]) => ({ id, name, count: cards.filter(card => card.dataset.gardenId === id).length }))
        .sort((a, b) => a.name.localeCompare(b.name, "vi"));

    function getParcelOptionsForGarden(gardenId) {
        if (!gardenId) return [];
        const gardenCards = cards.filter(card => card.dataset.gardenId === gardenId);
        const byId = new Map();
        ownedParcels.forEach(p => {
            if (String(p.gardenId) === gardenId && p.id) {
                byId.set(String(p.id), String(p.name || `Lô #${p.id}`));
            }
        });
        gardenCards.forEach(card => {
            const pid = card.dataset.parcelId;
            if (pid && !byId.has(pid)) {
                byId.set(pid, card.dataset.parcelName || `Lô #${pid}`);
            }
        });
        return [...byId.entries()]
            .map(([id, name]) => ({ id, name, count: gardenCards.filter(card => card.dataset.parcelId === id).length }))
            .sort((a, b) => a.name.localeCompare(b.name, "vi"));
    }

    function setActiveStatus(nextStatus) {
        state.status = nextStatus;
        statusButtons.forEach(other => other.classList.toggle("is-active", other.dataset.mnStatus === nextStatus));
    }

    const activeGardenForParcels = () => state.garden || (gardenOptions.length === 1 ? gardenOptions[0].id : "");

    const parcelCombo = createSearchCombo(filterBar?.querySelector("[data-mn-parcel-combo]"), {
        iconClass: "bi-bounding-box",
        allLabel: "Tất cả lô",
        optionIdPrefix: "mnParcelOpt",
        emptyHint: "Không có lô khớp từ khóa",
        noDataHint: "Vườn này chưa có lô canh tác nào",
        unitLabel: "lô",
        getOptions: () => getParcelOptionsForGarden(activeGardenForParcels()),
        getAllCount: () => {
            const gid = activeGardenForParcels();
            return gid ? cards.filter(card => card.dataset.gardenId === gid).length : cards.length;
        },
        getValue: () => state.parcel,
        onPick(item) {
            state.parcel = item.id;
            if (state.parcel && !state.garden && gardenOptions.length === 1) {
                state.garden = gardenOptions[0].id;
                gardenCombo?.syncDisplay();
            }
            if (state.parcel && state.status === "unassigned") {
                setActiveStatus("all");
            }
            resetPages();
            render();
        }
    });

    function syncParcelFilterVisibility() {
        const gid = activeGardenForParcels();
        if (!gid) {
            state.parcel = "";
            parcelCombo?.setPlaceholder("Chọn vườn để lọc lô");
            parcelCombo?.setDisabled(true, "Chọn một vườn trước để lọc theo lô");
            parcelCombo?.syncDisplay();
            return;
        }
        const parcelOptions = getParcelOptionsForGarden(gid);
        if (state.parcel && !parcelOptions.some(option => option.id === state.parcel)) {
            state.parcel = "";
        }
        parcelCombo?.setDisabled(false);
        parcelCombo?.setPlaceholder(`Tất cả lô (${parcelOptions.length})`);
        parcelCombo?.syncDisplay();
    }

    const gardenCombo = createSearchCombo(filterBar?.querySelector("[data-mn-combo]"), {
        iconClass: "bi-tree",
        allLabel: "Tất cả vườn",
        optionIdPrefix: "mnGardenOpt",
        emptyHint: "Không có vườn khớp từ khóa",
        unitLabel: "vườn",
        getOptions: () => gardenOptions,
        getAllCount: () => cards.length,
        getValue: () => state.garden,
        onPick(item) {
            const changed = state.garden !== item.id;
            state.garden = item.id;
            if (changed) state.parcel = "";
            syncParcelFilterVisibility();
            resetPages();
            render();
        }
    });

    /* ---------- Lọc + phân trang ---------- */
    function resetPages() {
        state.gardenPages.forEach(page => { page.page = 1; });
        state.gardensPage.page = 1;
        state.tablePage.page = 1;
    }
    const cardInScope = card =>
        (!state.garden || card.dataset.gardenId === state.garden) &&
        (!state.parcel || card.dataset.parcelId === state.parcel);
    const cardMatches = card =>
        cardInScope(card) &&
        matchesStatus(card, state.status) &&
        (!state.term || searchText.get(card).includes(state.term));

    function paginate(items, foot, pageState, size, onPage) {
        // Không có thanh phân trang (ví dụ giao diện cũ chưa build lại) thì hiện tất cả, không bao giờ giấu mục mà không có nút chuyển trang.
        if (!pager || !foot) { items.forEach(item => item.classList.remove("mn-page-hidden")); foot?.classList.add("d-none"); return; }
        const slice = pager.pageSlice(items, pageState.page, size);
        pageState.page = slice.current;
        const shown = new Set(items.slice(slice.start, slice.end));
        items.forEach(item => item.classList.toggle("mn-page-hidden", !shown.has(item)));
        if (!foot) return;
        foot.classList.toggle("d-none", items.length <= size);
        const range = foot.querySelector("[data-ml-range]");
        if (range) range.textContent = `Hiển thị ${items.length ? slice.start + 1 : 0}–${slice.end} trên ${items.length} thiết bị`;
        pager.renderPager(foot.querySelector("[data-ml-pager]"), pageState.page, slice.pages, target => {
            pageState.page = target;
            render();
            onPage?.();
        });
    }

    function updateCounts() {
        filterBar?.querySelectorAll("[data-mn-count]").forEach(badge => {
            const status = badge.dataset.mnCount;
            const count = cards.filter(card => cardInScope(card) && matchesStatus(card, status)).length;
            if (badge.textContent !== String(count)) badge.textContent = count;
        });
    }

    function render() {
        const matched = new Set(cards.filter(cardMatches));
        const tableView = state.view === "table";

        // Dạng thẻ: mỗi vườn phân trang riêng; vườn không còn thẻ nào khớp thì ẩn.
        // Đang lọc / tìm thì mở sẵn các vườn khớp để thấy ngay thiết bị.
        const filtering = !!state.term || state.status !== "all" || !!state.garden || !!state.parcel;
        const shownGardens = gardens.filter(section => {
            const sectionCards = [...section.querySelectorAll("article[data-node-card]")];
            const visible = sectionCards.filter(card => matched.has(card));
            sectionCards.forEach(card => card.classList.toggle("d-none", !matched.has(card)));
            section.classList.toggle("d-none", tableView || visible.length === 0);
            section.classList.toggle("is-filtering", filtering);
            const sub = section.querySelector("[data-mn-garden-sub]");
            if (sub) {
                const online = sectionCards.filter(isOnline).length;
                const irrigating = sectionCards.filter(isIrrigating).length;
                const text = `${sectionCards.length} thiết bị · ${online} đang trực tuyến` + (irrigating ? ` · ${irrigating} đang tưới` : "")
                    + (filtering && visible.length !== sectionCards.length ? ` · ${visible.length} khớp bộ lọc` : "");
                if (sub.textContent !== text) sub.textContent = text;
            }
            paginate(visible, section.querySelector("[data-mn-foot]"), state.gardenPages.get(section), GRID_SIZE,
                () => section.scrollIntoView({ block: "start", behavior: "smooth" }));
            return !tableView && visible.length > 0;
        });
        // Danh sách vườn: tối đa 5 vườn mỗi trang.
        if (tableView) {
            gardens.forEach(section => section.classList.remove("mn-page-hidden"));
            gardensFoot?.classList.add("d-none");
        } else {
            paginate(shownGardens, gardensFoot, state.gardensPage, GARDENS_SIZE,
                () => (shownGardens[0] || root).scrollIntoView({ block: "start", behavior: "smooth" }));
            const range = gardensFoot?.querySelector("[data-ml-range]");
            if (range) range.textContent = range.textContent.replace("thiết bị", "vườn");
        }

        // Dạng bảng: một bảng chung, 10 dòng/trang.
        if (tableCard) {
            const visibleRows = rows.filter(row => {
                const card = cards.find(item => item.dataset.nodeCard === row.dataset.mnRow);
                const ok = card && matched.has(card);
                row.classList.toggle("d-none", !ok);
                return ok;
            });
            tableCard.classList.toggle("d-none", !tableView || visibleRows.length === 0);
            paginate(visibleRows, tableCard.querySelector("[data-mn-foot]"), state.tablePage, TABLE_SIZE,
                () => tableCard.scrollIntoView({ block: "start", behavior: "smooth" }));
        }

        emptyState?.classList.toggle("d-none", matched.size > 0);
        updateCounts();
    }

    searchInput?.addEventListener("input", () => { state.term = fold(searchInput.value); resetPages(); render(); });
    statusButtons.forEach(button => button.addEventListener("click", () => {
        const nextStatus = button.dataset.mnStatus;
        if (nextStatus === "unassigned" && state.parcel) {
            state.parcel = "";
            parcelCombo?.syncDisplay();
        }
        setActiveStatus(nextStatus);
        resetPages();
        render();
    }));
    function setView(view) {
        state.view = view;
        storage.set(VIEW_KEY, view);
        viewButtons.forEach(button => {
            const active = button.dataset.mnView === view;
            button.classList.toggle("is-active", active);
            button.setAttribute("aria-pressed", String(active));
        });
        render();
    }
    viewButtons.forEach(button => button.addEventListener("click", () => setView(button.dataset.mnView)));

    /* ---------- Theo dõi thay đổi trực tiếp (SignalR đổi số đo / trạng thái, manager-irrigation đổi đang tưới) ---------- */
    const statusKey = card => `${isOnline(card)}|${isIrrigating(card)}`;
    const lastStatus = new Map(cards.map(card => [card, statusKey(card)]));
    let renderQueued = false;
    const dirty = new Set();
    const observer = new MutationObserver(mutations => {
        mutations.forEach(mutation => {
            const card = mutation.target.closest?.("article[data-node-card]") || mutation.target.parentElement?.closest("article[data-node-card]");
            if (card) dirty.add(card);
        });
        if (renderQueued) return;
        renderQueued = true;
        requestAnimationFrame(() => {
            renderQueued = false;
            let statusChanged = false;
            dirty.forEach(card => {
                syncCard(card);
                const key = statusKey(card);
                if (lastStatus.get(card) !== key) { lastStatus.set(card, key); statusChanged = true; }
            });
            dirty.clear();
            // Chỉ lọc lại khi trạng thái đổi (không phải mỗi lần số đo đổi) để trang không nhảy.
            if (statusChanged) render();
        });
    });
    cards.forEach(card => observer.observe(card, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ["class"] }));

    cards.forEach(syncCard);
    const initialGarden = filterBar?.dataset.initialGarden || "";
    const initialParcel = filterBar?.dataset.initialParcel || "";
    if (initialGarden && gardenOptions.some(option => option.id === initialGarden)) {
        state.garden = initialGarden;
        gardenCombo?.syncDisplay();
    }
    syncParcelFilterVisibility();
    if (state.garden && initialParcel && getParcelOptionsForGarden(state.garden).some(option => option.id === initialParcel)) {
        state.parcel = initialParcel;
        parcelCombo?.syncDisplay();
    }
    setView(state.view);
})();
