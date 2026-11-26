// IGMS Global Scripts & Choices.js Initialization

function initChoices() {
    if (typeof Choices === 'undefined') return;

    document.querySelectorAll('.igms-choices:not(.choices-initialized), .searchable-select:not(.choices-initialized)').forEach(el => {
        const searchPlaceholder = el.dataset.searchPlaceholder || 'Gõ để tìm kiếm...';
        const hasPlaceholder = el.hasAttribute('placeholder') || el.dataset.placeholder !== undefined || !!el.querySelector('option[value=""]');
        const isMultiple = el.hasAttribute('multiple');
        const instance = new Choices(el, {
            searchEnabled: true,
            searchPlaceholderValue: searchPlaceholder,
            noResultsText: 'Không tìm thấy kết quả phù hợp',
            itemSelectText: '',
            shouldSort: false,
            searchResultLimit: 100,
            searchFloor: 1,
            fuseOptions: {
                includeScore: false,
                ignoreLocation: true,
                threshold: 0.25,
                isCaseSensitive: false
            },
            placeholder: hasPlaceholder,
            removeItemButton: isMultiple,
            allowHTML: false
        });
        el._choices = instance;
        el.choicesInstance = instance;
        el.classList.add('choices-initialized');
    });

    initUserGardenAssignmentToggle();
}

function initUserGardenAssignmentToggle() {
    document.querySelectorAll('[data-garden-assignment-section]').forEach(section => {
        if (section.dataset.gardenToggleBound === '1') return;
        const form = section.closest('form');
        const roleSelect = form?.querySelector('select[name="Role"]');
        const singleWrap = section.querySelector('[data-garden-single-wrap]');
        const multiWrap = section.querySelector('[data-garden-multi-wrap]');
        if (!roleSelect || !singleWrap || !multiWrap) return;

        const sync = () => {
            const role = (roleSelect.value || '').trim();
            if (role === 'FarmManager') {
                section.classList.remove('d-none');
                singleWrap.classList.add('d-none');
                multiWrap.classList.remove('d-none');
            } else if (role === 'Farmer') {
                section.classList.remove('d-none');
                singleWrap.classList.remove('d-none');
                multiWrap.classList.add('d-none');
            } else {
                section.classList.add('d-none');
            }
        };

        section.dataset.gardenToggleBound = '1';
        roleSelect.addEventListener('change', sync);
        sync();

        const origIdInput = form.querySelector('input[name="OriginalAssignedGardenId"]');
        const origNameInput = form.querySelector('input[name="OriginalAssignedGardenName"]');
        const confirmInput = form.querySelector('input[name="ConfirmGardenTransfer"]');
        const singleSelect = singleWrap.querySelector('select[name="AssignedGardenId"]');
        if (origIdInput && confirmInput && singleSelect && form.dataset.transferConfirmBound !== '1') {
            form.dataset.transferConfirmBound = '1';
            form.addEventListener('submit', async event => {
                if (event.defaultPrevented) return;
                if ((roleSelect.value || '').trim() !== 'Farmer') return;
                const origId = (origIdInput.value || '').trim();
                const nextId = (singleSelect.value || '').trim();
                if (!origId || !nextId || origId === nextId || confirmInput.value === 'true') return;

                event.preventDefault();
                event.stopImmediatePropagation();
                const origName = (origNameInput?.value || '').trim() || 'vườn hiện tại';
                const nextName = singleSelect.options[singleSelect.selectedIndex]?.textContent?.trim() || 'vườn đã chọn';
                const ok = typeof window.igmsConfirm === 'function'
                    ? await window.igmsConfirm({
                        title: 'Chuyển vườn cho nông hộ',
                        message: `Nông hộ này đã được phân vào vườn “${origName}”. Bạn có muốn bỏ phân vườn cũ (và kết thúc các lô đang giao) để chuyển sang vườn “${nextName}” không?`,
                        confirmText: 'Đồng ý chuyển',
                        tone: 'warning'
                    })
                    : window.confirm(`Nông hộ này đã được phân vào vườn “${origName}”. Bạn có muốn bỏ phân vườn cũ để chuyển sang vườn “${nextName}” không?`);
                if (!ok) return;
                confirmInput.value = 'true';
                form.requestSubmit(event.submitter || undefined);
            });
        }
    });
}

// Global helper to update a select backed by Choices.js
window.initChoices = initChoices;
window.setChoicesValue = (elOrSelector, val) => {
    const el = typeof elOrSelector === 'string' ? document.querySelector(elOrSelector) : elOrSelector;
    if (!el) return;
    const instance = el._choices || el.choicesInstance;
    if (instance && typeof instance.setChoiceByValue === 'function') {
        instance.setChoiceByValue(String(val ?? ''));
    } else {
        el.value = val;
    }
};

// Bind initChoices() to DOMContentLoaded and Bootstrap's shown.bs.modal event
document.addEventListener('DOMContentLoaded', initChoices);
document.addEventListener('shown.bs.modal', initChoices);
document.addEventListener('igms:init-choices', initChoices);

// Restore a saved theme when Back/Forward reuses an earlier document.
function restoreSavedTheme() {
    let theme;
    try { theme = localStorage.getItem('theme') === 'dark' ? 'dark' : 'light'; } catch { return; }
    document.documentElement.setAttribute('data-theme', theme);
    document.documentElement.style.colorScheme = theme;
}
window.addEventListener('pagereveal', restoreSavedTheme);
window.addEventListener('pageshow', event => { if (event.persisted) restoreSavedTheme(); });

// The layout applies the theme before first paint. Only wire up user actions here.
document.addEventListener('DOMContentLoaded', () => {
    const toggleBtn = document.getElementById('darkModeToggle');
    if (!toggleBtn) return;
    const root = document.documentElement;
    // Fallback for layouts that do not yet use the early initializer.
    if (!root.hasAttribute('data-theme')) {
        let savedTheme = 'light';
        try { savedTheme = localStorage.getItem('theme') === 'dark' ? 'dark' : 'light'; } catch { }
        root.setAttribute('data-theme', savedTheme);
        root.style.colorScheme = savedTheme;
    }
    const updateLabel = () => {
        const dark = root.getAttribute('data-theme') === 'dark';
        toggleBtn.setAttribute('aria-pressed', String(dark));
        toggleBtn.setAttribute('aria-label', dark ? 'Chuyển sang chế độ sáng' : 'Chuyển sang chế độ tối');
        // Keep older layouts with a single icon working as well.
        if (!toggleBtn.querySelector('.theme-moon')) {
            const icon = toggleBtn.querySelector('i');
            if (icon) icon.className = dark ? 'bi bi-sun-fill fs-6 text-warning' : 'bi bi-moon-stars fs-6';
        }
    };
    updateLabel();
    window.addEventListener('pageshow', updateLabel);
    window.addEventListener('pagereveal', updateLabel);
    toggleBtn.addEventListener('click', () => {
        const theme = root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
        root.setAttribute('data-theme', theme);
        root.style.colorScheme = theme;
        try { localStorage.setItem('theme', theme); } catch { }
        updateLabel();
    });
});

// Provide accessible titles for desktop menu icons and sync hover state
document.addEventListener('DOMContentLoaded', () => {
    const sidebar = document.getElementById('desktopSidebar');
    if (!sidebar) return;

    sidebar.querySelectorAll('.nav-link').forEach(link => {
        const label = link.querySelector('.sidebar-link-text');
        if (label) link.title = label.textContent.trim();
    });

    let collapseTimer;
    const expandSidebar = () => {
        window.clearTimeout(collapseTimer);
        sidebar.classList.add('sidebar-expanded');
        document.body.classList.add('sidebar-hovered');
    };
    const scheduleCollapse = () => {
        window.clearTimeout(collapseTimer);
        collapseTimer = window.setTimeout(() => {
            if (sidebar.matches(':hover') || sidebar.contains(document.activeElement)) return;
            sidebar.classList.remove('sidebar-expanded');
            document.body.classList.remove('sidebar-hovered');
        }, 100);
    };

    sidebar.addEventListener('mouseenter', expandSidebar);
    sidebar.addEventListener('mouseleave', scheduleCollapse);
    sidebar.addEventListener('focusin', expandSidebar);
    sidebar.addEventListener('focusout', () => {
        if (!sidebar.contains(document.activeElement)) scheduleCollapse();
    });
});

// Preserve context for keyboard users and theme changes on every role's pages.
document.addEventListener('DOMContentLoaded', () => {
    document.querySelectorAll('.sidebar-nav a.nav-link.active:not([data-bs-toggle])').forEach(link => {
        link.setAttribute('aria-current', 'page');
    });
    document.querySelectorAll('main .table-responsive').forEach(region => {
        region.tabIndex = 0;
        region.setAttribute('role', 'region');
        region.setAttribute('aria-label', 'Bảng dữ liệu, cuộn ngang để xem thêm cột');
    });
    function updateCharts() {
        if (!window.Chart || !Chart.instances) return;
        const dark = document.documentElement.getAttribute('data-theme') === 'dark';
        const color = dark ? '#b0c4b9' : '#52665e';
        Object.values(Chart.instances).forEach(chart => {
            if (chart.options.plugins?.legend?.labels) chart.options.plugins.legend.labels.color = color;
            Object.values(chart.options.scales || {}).forEach(scale => {
                if (scale.ticks) scale.ticks.color = color;
                if (scale.title) scale.title.color = color;
                if (scale.grid) scale.grid.color = dark ? '#3a5548' : '#dce6e0';
            });
            if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) chart.options.animation = false;
            chart.update('none');
        });
    }
    updateCharts();
    new MutationObserver(updateCharts).observe(document.documentElement, { attributes:true, attributeFilter:['data-theme'] });
});

// ========================================================
// Smart Command & In-page Search Palette (Hotkeys: / and Ctrl+K)
// ========================================================
document.addEventListener('DOMContentLoaded', () => {
    const search = document.getElementById('globalPageSearch');
    if (!search) return;

    const area = document.getElementById('header-search');
    const toggle = document.getElementById('page-search-toggle');
    const clear = document.getElementById('page-search-clear');
    const panel = document.getElementById('page-search-panel');
    const results = document.getElementById('page-search-results');
    const status = document.getElementById('page-search-status');
    const compact = window.matchMedia('(max-width: 1199px)');

    let highlighted;
    let highlightTimer;
    let selectedIndex = -1;

    const normalize = text => (text || '').toLocaleLowerCase('vi-VN').normalize('NFD')
        .replace(/\p{M}/gu, '').replace(/đ/g, 'd').replace(/\s+/g, ' ').trim();

    const visible = node => node && node.getClientRects().length &&
        !node.closest('[hidden], [aria-hidden="true"], .modal, dialog, [data-page-search-ignore], .header-search');

    function setCompactOpen(open) {
        if (!area || !toggle) return;
        area.classList.toggle('is-open', open);
        toggle.setAttribute('aria-expanded', String(open));
        toggle.setAttribute('aria-label', open ? 'Đóng tìm kiếm trong trang' : 'Mở tìm kiếm trong trang');
    }

    function dismiss() {
        if (!panel) return;
        panel.hidden = true;
        selectedIndex = -1;
        if (compact.matches) setCompactOpen(false);
    }

    function jumpTo(target) {
        dismiss();
        if (!target || !target.isConnected) return;
        if (highlighted) {
            highlighted.classList.remove('igms-search-highlight-pulse', 'page-search-match');
        }
        clearTimeout(highlightTimer);
        highlighted = target;

        // Apply smooth scroll and pulse highlight
        target.classList.add('igms-search-highlight-pulse');
        if (!target.hasAttribute('tabindex')) {
            target.tabIndex = -1;
            target.addEventListener('blur', () => target.removeAttribute('tabindex'), { once: true });
        }
        target.focus({ preventScroll: true });
        target.scrollIntoView({ behavior: 'smooth', block: 'center' });

        highlightTimer = setTimeout(() => {
            target.classList.remove('igms-search-highlight-pulse');
        }, 2200);
    }

    // Highlight matching keywords with <mark>
    function renderHighlightedHtml(text, query) {
        if (!query) return escapeHtml(text);
        const normText = normalize(text);
        const normQuery = normalize(query);
        const idx = normText.indexOf(normQuery);
        if (idx === -1) return escapeHtml(text);

        const matched = text.substring(idx, idx + query.length);
        const before = escapeHtml(text.substring(0, idx));
        const after = escapeHtml(text.substring(idx + query.length));
        return `${before}<mark class="palette-mark">${escapeHtml(matched)}</mark>${after}`;
    }

    function escapeHtml(str) {
        return (str || '').replace(/[&<>"']/g, m => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
        }[m]));
    }

    // Detect type of item to assign relevant icons & badges
    function classifyElement(text, target) {
        const lower = text.toLowerCase();
        if (/esp32|node|thiết bị|trạm|cổng|mac|firmware/.test(lower)) {
            return { icon: 'bi-cpu-fill', badge: 'Thiết bị' };
        }
        if (/nhiệt độ|độ ẩm|pin|môi trường|ánh sáng|áp suất|ec|ph|cảm biến|lưu lượng|mực nước/.test(lower)) {
            return { icon: 'bi-activity', badge: 'Chỉ số cảm biến' };
        }
        if (target.matches('tr') || target.closest('tbody')) {
            return { icon: 'bi-table', badge: 'Bảng dữ liệu' };
        }
        if (/cảnh báo|nguy cấp|lỗi|mất kết nối|quá nhiệt/.test(lower)) {
            return { icon: 'bi-exclamation-triangle-fill', badge: 'Cảnh báo' };
        }
        if (target.matches('button, a, input, select') || /bơm|van|tưới|công tắc/.test(lower)) {
            return { icon: 'bi-sliders2-vertical', badge: 'Thao tác' };
        }
        return { icon: 'bi-card-text', badge: 'Nội dung' };
    }

    // Render default Empty-Query State (Quick Nav + Quick Actions)
    function renderDefaultPalette() {
        results.replaceChildren();
        selectedIndex = -1;

        // 1. Gather navigation links from active sidebar
        const sidebarLinks = Array.from(document.querySelectorAll('.sidebar-desktop .nav-link, #sidebarMobileOffcanvas .nav-link'))
            .filter(a => a.href && !a.href.endsWith('#') && a.textContent.trim())
            .filter((a, idx, self) => self.findIndex(s => s.getAttribute('href') === a.getAttribute('href')) === idx);

        if (sidebarLinks.length > 0) {
            const navHeader = document.createElement('li');
            navHeader.className = 'palette-section-title';
            navHeader.textContent = 'Điều hướng nhanh';
            results.appendChild(navHeader);

            sidebarLinks.forEach(link => {
                const iconClass = link.querySelector('i')?.className || 'bi-arrow-right-circle';
                const label = link.querySelector('.sidebar-link-text')?.textContent.trim() || link.textContent.trim();
                const isActive = link.classList.contains('active');

                const li = document.createElement('li');
                const btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'palette-item';
                btn.innerHTML = `
                    <div class="palette-item-icon"><i class="${iconClass}"></i></div>
                    <div class="palette-item-content">
                        <div class="palette-item-title">${escapeHtml(label)}</div>
                        <div class="palette-item-subtitle">${isActive ? 'Trang đang xem' : 'Chuyển nhanh tới phân hệ này'}</div>
                    </div>
                    <span class="palette-item-badge">${isActive ? 'Hiện tại' : 'Đi tới &rarr;'}</span>
                `;
                btn.addEventListener('click', () => {
                    dismiss();
                    window.location.href = link.href;
                });
                li.appendChild(btn);
                results.appendChild(li);
            });
        }

        // 2. Quick Actions
        const actionHeader = document.createElement('li');
        actionHeader.className = 'palette-section-title';
        actionHeader.textContent = 'Thao tác nhanh';
        results.appendChild(actionHeader);

        // Action 1: Toggle Dark/Light Mode
        const isDark = document.documentElement.getAttribute('data-theme') === 'dark';
        const themeLi = document.createElement('li');
        const themeBtn = document.createElement('button');
        themeBtn.type = 'button';
        themeBtn.className = 'palette-item';
        themeBtn.innerHTML = `
            <div class="palette-item-icon"><i class="bi ${isDark ? 'bi-sun-fill' : 'bi-moon-stars'}"></i></div>
            <div class="palette-item-content">
                <div class="palette-item-title">Đổi giao diện: ${isDark ? 'Chế độ Sáng' : 'Chế độ Tối'}</div>
                <div class="palette-item-subtitle">Chuyển đổi theme Light / Dark cho toàn bộ trang</div>
            </div>
            <span class="palette-item-badge">Giao diện</span>
        `;
        themeBtn.addEventListener('click', () => {
            dismiss();
            const darkToggle = document.getElementById('darkModeToggle');
            if (darkToggle) darkToggle.click();
        });
        themeLi.appendChild(themeBtn);
        results.appendChild(themeLi);

        // Action 2: Refresh Page Data
        const refreshLi = document.createElement('li');
        const refreshBtn = document.createElement('button');
        refreshBtn.type = 'button';
        refreshBtn.className = 'palette-item';
        refreshBtn.innerHTML = `
            <div class="palette-item-icon"><i class="bi bi-arrow-clockwise"></i></div>
            <div class="palette-item-content">
                <div class="palette-item-title">Làm mới dữ liệu trang</div>
                <div class="palette-item-subtitle">Cập nhật ngay chỉ số và trạng thái thời gian thực</div>
            </div>
            <span class="palette-item-badge">F5</span>
        `;
        refreshBtn.addEventListener('click', () => {
            dismiss();
            const pageRefresh = document.querySelector('#btn-refresh-alerts, #btn-refresh-devices, [data-action="refresh"]');
            if (pageRefresh) pageRefresh.click();
            else window.location.reload();
        });
        refreshLi.appendChild(refreshBtn);
        results.appendChild(refreshLi);

        // Action 3: Profile
        const profileLi = document.createElement('li');
        const profileBtn = document.createElement('button');
        profileBtn.type = 'button';
        profileBtn.className = 'palette-item';
        profileBtn.innerHTML = `
            <div class="palette-item-icon"><i class="bi bi-person-circle"></i></div>
            <div class="palette-item-content">
                <div class="palette-item-title">Hồ sơ cá nhân & Thiết lập</div>
                <div class="palette-item-subtitle">Cập nhật thông tin, 2FA và bảo mật tài khoản</div>
            </div>
            <span class="palette-item-badge">Tài khoản</span>
        `;
        profileBtn.addEventListener('click', () => {
            dismiss();
            window.location.href = '/Profile';
        });
        profileLi.appendChild(profileBtn);
        results.appendChild(profileLi);

        if (status) status.textContent = 'Gợi ý điều hướng và thao tác nhanh';
    }

    // Live In-Page Scanner
    function update() {
        const rawQuery = search.value.trim();
        const query = normalize(rawQuery);
        clear.hidden = !search.value;
        selectedIndex = -1;

        if (!query) {
            renderDefaultPalette();
            panel.hidden = false;
            return;
        }

        results.replaceChildren();

        // Target scan: Bento cards, Cards, Table rows, Headings
        const targets = document.querySelectorAll(`
            main .bento-card,
            main .card:not(:has(.bento-card)),
            main table tbody tr,
            main :is(h1,h2,h3,h4,h5,h6):not(table :is(h1,h2,h3,h4,h5,h6))
        `);

        let count = 0;
        const matchedItems = [];

        for (const target of targets) {
            if (!visible(target)) continue;

            const text = target.textContent.replace(/\s+/g, ' ').trim();
            if (!normalize(text).includes(query)) continue;

            // Extract best snippet/title
            let itemTitle = '';
            let itemSubtitle = '';

            if (target.matches('tr')) {
                const cells = Array.from(target.cells).map(c => c.textContent.trim()).filter(Boolean);
                itemTitle = cells.slice(0, 2).join(' · ');
                itemSubtitle = cells.slice(2).join(' | ');
            } else if (target.matches('.bento-card, .card')) {
                const heading = target.querySelector('.bento-title, .card-title, h4, h5, h6');
                const val = target.querySelector('.bento-value, .fs-1, .fs-2, .fs-3, .fw-bold');
                itemTitle = heading ? heading.textContent.trim() : text.slice(0, 60);
                if (val && !itemTitle.includes(val.textContent.trim())) {
                    itemTitle += ` (${val.textContent.trim()})`;
                }
                itemSubtitle = text.slice(0, 100);
            } else {
                itemTitle = text.slice(0, 80);
                itemSubtitle = 'Khối nội dung trên màn hình';
            }

            count++;
            if (matchedItems.length < 10) {
                matchedItems.push({
                    target,
                    title: itemTitle || text.slice(0, 60),
                    subtitle: itemSubtitle || '',
                    fullText: text
                });
            }
        }

        if (matchedItems.length === 0) {
            const emptyLi = document.createElement('li');
            emptyLi.className = 'palette-empty-box';
            emptyLi.innerHTML = `
                <i class="bi bi-search text-muted mb-2 d-block" style="font-size: 1.8rem;"></i>
                <div class="fw-semibold text-secondary mb-1">Không tìm thấy nội dung phù hợp</div>
                <div class="small text-muted">Thử tìm theo mã thiết bị, tên cảm biến hoặc tiêu đề khác.</div>
            `;
            results.appendChild(emptyLi);
            if (status) status.textContent = `0 kết quả cho "${rawQuery}"`;
        } else {
            const sectionHeader = document.createElement('li');
            sectionHeader.className = 'palette-section-title';
            sectionHeader.textContent = `Kết quả trong trang (${count})`;
            results.appendChild(sectionHeader);

            matchedItems.forEach(item => {
                const meta = classifyElement(item.fullText, item.target);
                const li = document.createElement('li');
                const btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'palette-item';
                btn.innerHTML = `
                    <div class="palette-item-icon"><i class="bi ${meta.icon}"></i></div>
                    <div class="palette-item-content">
                        <div class="palette-item-title">${renderHighlightedHtml(item.title, rawQuery)}</div>
                        <div class="palette-item-subtitle">${escapeHtml(item.subtitle.slice(0, 85))}</div>
                    </div>
                    <span class="palette-item-badge">${meta.badge}</span>
                `;
                btn.addEventListener('click', () => jumpTo(item.target));
                li.appendChild(btn);
                results.appendChild(li);
            });

            if (status) {
                status.textContent = count > 10
                    ? `Hiển thị 10 trong ${count} kết quả cho "${rawQuery}"`
                    : `${count} kết quả cho "${rawQuery}"`;
            }
        }

        panel.hidden = false;
    }

    function focusSearch() {
        if (compact.matches) setCompactOpen(true);
        search.focus();
        update();
    }

    // Keyboard navigation in Palette (ArrowUp, ArrowDown, Enter)
    search.addEventListener('input', update);
    search.addEventListener('focus', () => {
        if (panel.hidden) update();
    });

    search.addEventListener('keydown', event => {
        const items = Array.from(results.querySelectorAll('.palette-item'));
        if (!items.length) {
            if (event.key === 'Escape') {
                event.preventDefault();
                dismiss();
            }
            return;
        }

        if (event.key === 'ArrowDown') {
            event.preventDefault();
            selectedIndex = (selectedIndex + 1) % items.length;
            updateSelection(items);
        } else if (event.key === 'ArrowUp') {
            event.preventDefault();
            selectedIndex = (selectedIndex - 1 + items.length) % items.length;
            updateSelection(items);
        } else if (event.key === 'Enter') {
            event.preventDefault();
            if (selectedIndex >= 0 && items[selectedIndex]) {
                items[selectedIndex].click();
            } else if (items[0]) {
                items[0].click();
            }
        } else if (event.key === 'Escape') {
            event.preventDefault();
            dismiss();
            search.blur();
        }
    });

    function updateSelection(items) {
        items.forEach((item, idx) => {
            const isSel = idx === selectedIndex;
            item.classList.toggle('is-active', isSel);
            if (isSel) {
                item.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
            }
        });
    }

    clear.addEventListener('click', () => {
        search.value = '';
        search.focus();
        update();
    });

    toggle.addEventListener('click', () => {
        if (area.classList.contains('is-open')) dismiss();
        else focusSearch();
    });

    document.addEventListener('pointerdown', event => {
        if (!area.contains(event.target) && !toggle.contains(event.target)) dismiss();
    });

    document.addEventListener('focusin', event => {
        if (!area.contains(event.target) && !toggle.contains(event.target)) dismiss();
    });

    compact.addEventListener('change', dismiss);

    // Global Hotkeys: `/` (when not typing) and `Ctrl+K` / `Cmd+K` (always)
    document.addEventListener('keydown', event => {
        if (event.defaultPrevented || document.querySelector('dialog[open], .modal.show')) return;
        const typing = event.target.closest('input, textarea, select, [contenteditable="true"]');

        // Ctrl + K or Cmd + K (Works globally)
        if ((event.ctrlKey || event.metaKey) && (event.key === 'k' || event.key === 'K')) {
            event.preventDefault();
            focusSearch();
            return;
        }

        // `/` shortcut (Only when not actively typing)
        if (event.key === '/' && !typing && !event.altKey && !event.ctrlKey && !event.metaKey) {
            event.preventDefault();
            focusSearch();
            return;
        }

        // Escape
        if (event.key === 'Escape' && area.contains(document.activeElement)) {
            event.preventDefault();
            dismiss();
            if (compact.matches) toggle.focus();
        }
    });

    // Streamline Farmer Reports header if old markup is rendered
    const reportPeriod = document.getElementById('reportPeriod');
    if (reportPeriod) {
        const chartIcon = document.querySelector('.bi-bar-chart-line-fill');
        if (chartIcon) {
            const oldHeaderRow = chartIcon.closest('.d-flex.flex-column, .d-flex.flex-md-row');
            if (oldHeaderRow) {
                const bar = document.createElement('div');
                bar.className = 'card contextual-bar mb-4';
                bar.innerHTML = `
                    <div class="contextual-bar-inner">
                        <div class="contextual-bar-left">
                            <span class="badge bg-success-subtle text-success border border-success-subtle px-2.5 py-1.5 rounded-pill small d-inline-flex align-items-center gap-1.5 fw-semibold" style="font-size: 0.78rem;">
                                <i class="bi bi-tree-fill"></i>
                                <span id="reportGardenName">Vườn Sâm Ngọc Linh</span>
                            </span>
                            <span class="text-muted small d-none d-md-inline" style="font-size: 0.82rem;">
                                Dữ liệu quan trắc vi khí hậu & vận hành tưới
                            </span>
                        </div>
                        <div class="contextual-bar-right">
                            <span class="badge bg-light text-secondary border rounded-pill px-3 py-1.5 fw-semibold d-inline-flex align-items-center gap-1.5" style="font-size: 0.78rem;">
                                <i class="bi bi-calendar3 text-success"></i>
                                <span id="reportPeriod">${reportPeriod.textContent || '30 ngày gần nhất'}</span>
                            </span>
                            <button type="button" class="btn igms-btn-secondary btn-sm px-3 py-1.5 rounded-pill fw-semibold d-inline-flex align-items-center gap-1.5" onclick="window.print()">
                                <i class="bi bi-printer"></i>
                                <span>In báo cáo</span>
                            </button>
                        </div>
                    </div>
                `;
                oldHeaderRow.replaceWith(bar);
            }
        }
    }

    // Normalize metrics card labels: "Độ Ẩm Đất Sâm" -> "Độ Ẩm Đất", "Nhiệt Độ Rừng" -> "Nhiệt Độ"
    document.querySelectorAll('.card span, .card div, th').forEach(el => {
        if (el.children.length === 0) {
            const txt = el.textContent.trim();
            if (/^độ ẩm đất sâm$/i.test(txt)) {
                el.textContent = 'Độ Ẩm Đất';
            } else if (/^nhiệt độ rừng$/i.test(txt)) {
                el.textContent = 'Nhiệt Độ';
            }
        }
    });
});
