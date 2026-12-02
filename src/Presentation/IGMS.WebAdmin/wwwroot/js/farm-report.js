(() => {
    const tablist = document.querySelector('[data-rp-tablist]');
    if (tablist) {
        const tabs = [...tablist.querySelectorAll('[role="tab"]')];
        const panels = tabs.map(t => document.getElementById(t.dataset.rpTarget)).filter(Boolean);
        const activate = (nextTab, moveFocus = false) => {
            tabs.forEach((tab, idx) => {
                const selected = tab === nextTab;
                tab.setAttribute('aria-selected', String(selected));
                tab.tabIndex = selected ? 0 : -1;
                const panel = panels[idx];
                if (panel) {
                    panel.hidden = !selected;
                    if (selected) panel.setAttribute('tabindex', '0');
                    else panel.removeAttribute('tabindex');
                }
            });
            nextTab.scrollIntoView({ block: 'nearest', inline: 'nearest' });
            if (moveFocus) nextTab.focus();
        };

        tabs.forEach(tab => tab.addEventListener('click', () => activate(tab)));
        tablist.addEventListener('keydown', event => {
            const idx = tabs.indexOf(document.activeElement);
            if (idx < 0) return;
            const nextIdx = switchTabIndex(event.key, idx, tabs.length);
            if (nextIdx === null) return;
            event.preventDefault();
            activate(tabs[nextIdx], true);
        });
    }

    function switchTabIndex(key, idx, len) {
        if (key === 'ArrowRight') return (idx + 1) % len;
        if (key === 'ArrowLeft') return (idx - 1 + len) % len;
        if (key === 'Home') return 0;
        if (key === 'End') return len - 1;
        return null;
    }

    const canvas = document.getElementById('farm-report-chart');
    if (!canvas || !window.Chart) return;

    const rows = JSON.parse(canvas.dataset.series);
    const container = document.getElementById('report-chart-container');
    const table = document.getElementById('report-daily-table');
    container.hidden = false;
    const chart = new Chart(canvas, {
        type: 'line',
        data: {
            labels: rows.map(row => row.label),
            datasets: [
                { label: 'Độ ẩm đất (%)', data: rows.map(row => row.soil), borderColor: '#10b981', yAxisID: 'percent' },
                { label: 'Độ ẩm không khí (%)', data: rows.map(row => row.humidity), borderColor: '#38bdf8', borderDash: [6, 4], yAxisID: 'percent' },
                { label: 'Nhiệt độ (°C)', data: rows.map(row => row.temperature), borderColor: '#f59e0b', yAxisID: 'temperature' }
            ]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            animation: false,
            spanGaps: false,
            interaction: { mode: 'index', intersect: false },
            scales: {
                x: { ticks: { maxTicksLimit: 10 } },
                percent: { min: 0, max: 100, title: { display: true, text: '%' } },
                temperature: { position: 'right', title: { display: true, text: '°C' }, grid: { drawOnChartArea: false } }
            }
        }
    });

    // The table stays available if the chart library could not be loaded.
    table.open = false;
    function syncChartTheme() {
        const style = getComputedStyle(container);
        const color = style.getPropertyValue('--ui-muted').trim();
        const grid = style.getPropertyValue('--ui-line').trim();
        chart.options.plugins.legend.labels.color = color;
        for (const scale of Object.values(chart.options.scales)) {
            scale.ticks.color = color;
            scale.title.color = color;
            scale.grid.color = grid;
        }
        chart.update('none');
    }
    syncChartTheme();
    new MutationObserver(syncChartTheme).observe(document.documentElement, {
        attributes: true, attributeFilter: ['data-theme']
    });
})();
