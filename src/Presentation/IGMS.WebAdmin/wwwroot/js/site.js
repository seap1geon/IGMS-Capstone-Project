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

// A small, page-local search keeps the header useful without sending farmers away
// from an active monitoring or control screen.
document.addEventListener('DOMContentLoaded', () => {
    const search = document.getElementById('globalPageSearch');
    if (!search) return;

    const searchableItems = () => Array.from(document.querySelectorAll(
        'main .card, main tr, main .alert-card, main .actuator-box'
    ));

    const filterPage = () => {
        const query = search.value.trim().toLocaleLowerCase('vi-VN');
        searchableItems().forEach(item => {
            const matches = !query || (item.textContent || '').toLocaleLowerCase('vi-VN').includes(query);
            item.classList.toggle('page-search-hidden', !matches);
        });
    };

    search.addEventListener('input', filterPage);
    search.addEventListener('search', filterPage);
    document.addEventListener('keydown', event => {
        if (event.key === '/' && !['INPUT', 'TEXTAREA', 'SELECT'].includes(document.activeElement?.tagName)) {
            event.preventDefault();
            search.focus();
        }
        if (event.key === 'Escape' && document.activeElement === search) {
            search.value = '';
            filterPage();
            search.blur();
        }
    });
});
