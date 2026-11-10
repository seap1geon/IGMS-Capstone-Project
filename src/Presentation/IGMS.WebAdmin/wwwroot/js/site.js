// IGMS Global Scripts & Choices.js Initialization

function initChoices() {
    if (typeof Choices === 'undefined') return;

    document.querySelectorAll('.searchable-select:not(.choices-initialized)').forEach(el => {
        new Choices(el, {
            searchEnabled: true,
            itemSelectText: '',
            placeholder: true
        });
        el.classList.add('choices-initialized');
    });
}

// Bind initChoices() to DOMContentLoaded and Bootstrap's shown.bs.modal event
document.addEventListener('DOMContentLoaded', initChoices);
document.addEventListener('shown.bs.modal', initChoices);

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

// Keep the desktop menu links available in both sidebar widths.
document.addEventListener('DOMContentLoaded', () => {
    const sidebar = document.getElementById('desktopSidebar');
    const toggle = document.getElementById('desktopSidebarToggle');
    if (!sidebar || !toggle) return;

    const root = document.documentElement;

    sidebar.querySelectorAll('.nav-link').forEach(link => {
        const label = link.querySelector('.sidebar-link-text');
        if (label) link.title = label.textContent.trim();
    });

    function apply(collapsed) {
        root.dataset.sidebar = collapsed ? 'collapsed' : 'expanded';
        toggle.setAttribute('aria-expanded', String(!collapsed));
        const label = collapsed ? 'Mở rộng thanh bên' : 'Thu gọn thanh bên';
        toggle.setAttribute('aria-label', label);
        toggle.title = label;
        toggle.querySelector('i').className = collapsed ? 'bi bi-layout-sidebar-inset' : 'bi bi-layout-sidebar';
    }

    apply(root.dataset.sidebar === 'collapsed');
    toggle.addEventListener('click', () => {
        const collapsed = root.dataset.sidebar !== 'collapsed';
        sidebar.classList.add('sidebar-animate');
        apply(collapsed);
        try { localStorage.setItem('igms-sidebar', root.dataset.sidebar); } catch { }
    });
    window.addEventListener('pageshow', event => {
        if (!event.persisted) return;
        try { apply(localStorage.getItem('igms-sidebar') === 'collapsed'); } catch { }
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

// Find visible content without filtering tables or interrupting controls.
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

    const normalize = text => text.toLocaleLowerCase('vi-VN').normalize('NFD')
        .replace(/\p{M}/gu, '').replace(/đ/g, 'd').replace(/\s+/g, ' ').trim();
    const visible = node => node.getClientRects().length &&
        !node.closest('[hidden], [aria-hidden="true"], .modal, dialog, [data-page-search-ignore]');

    function setCompactOpen(open) {
        area.classList.toggle('is-open', open);
        toggle.setAttribute('aria-expanded', String(open));
        toggle.setAttribute('aria-label', open ? 'Đóng tìm kiếm trong trang' : 'Mở tìm kiếm trong trang');
    }

    function dismiss() {
        panel.hidden = true;
        if (compact.matches) setCompactOpen(false);
    }

    function jumpTo(target) {
        dismiss();
        if (!target.isConnected) return;
        highlighted?.classList.remove('page-search-match');
        clearTimeout(highlightTimer);
        highlighted = target;
        target.classList.add('page-search-match');
        if (!target.hasAttribute('tabindex')) {
            target.tabIndex = -1;
            target.addEventListener('blur', () => target.removeAttribute('tabindex'), { once: true });
        }
        target.focus({ preventScroll: true });
        target.scrollIntoView({ block: 'center' });
        highlightTimer = setTimeout(() => target.classList.remove('page-search-match'), 2200);
    }

    function update() {
        const query = normalize(search.value);
        clear.hidden = !search.value;
        results.replaceChildren();
        panel.hidden = !query;
        if (!query) return;
        const targets = document.querySelectorAll('main :is(h1,h2,h3,h4,h5,h6,tbody tr), main .card:not(:has(h1,h2,h3,h4,h5,h6,table))');
        let count = 0;
        for (const target of targets) {
            if (!visible(target) || (target.matches('h1,h2,h3,h4,h5,h6') && target.closest('tr'))) continue;
            const text = target.textContent.replace(/\s+/g, ' ').trim();
            if (!normalize(text).includes(query)) continue;
            count++;
            if (count > 8) continue;

            const item = document.createElement('li');
            const result = document.createElement('button');
            result.type = 'button';
            result.className = 'header-search-result';
            const title = target.matches('tr') ? target.cells[0]?.textContent.trim() : text;
            result.textContent = (title || text).slice(0, 115);
            result.addEventListener('click', () => jumpTo(target));
            item.append(result);
            results.append(item);
        }
        status.textContent = !count ? 'Không tìm thấy. Thử tên, mã hoặc tiêu đề khác.'
            : count > 8 ? 'Hiển thị 8 trong ' + count + ' kết quả' : count + ' kết quả trong trang';
    }

    function focusSearch() {
        if (compact.matches) setCompactOpen(true);
        search.focus();
    }

    search.addEventListener('input', update);
    search.addEventListener('focus', update);
    search.addEventListener('keydown', event => {
        if (event.key === 'Enter' && !panel.hidden) {
            event.preventDefault();
            results.querySelector('button')?.click();
        }
    });
    clear.addEventListener('click', () => { search.value = ''; search.focus(); update(); });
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
    document.addEventListener('keydown', event => {
        if (event.defaultPrevented || document.querySelector('dialog[open], .modal.show')) return;
        const typing = event.target.closest('input, textarea, select, [contenteditable="true"]');
        if (event.key === '/' && !typing && !event.altKey && !event.ctrlKey && !event.metaKey) {
            event.preventDefault();
            focusSearch();
        }
        if (event.key === 'Escape' && area.contains(document.activeElement)) {
            event.preventDefault();
            dismiss();
            if (compact.matches) toggle.focus();
        }
    });
});
