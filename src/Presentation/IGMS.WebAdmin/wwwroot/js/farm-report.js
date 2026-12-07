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

    // ---------------- Paginated & filtered logs (Alerts + Irrigation Commands) ----------------
    const esc = text => String(text ?? '').replace(/[&<>"']/g, ch => ({
        '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
    }[ch]));

    function buildPageItems(totalPages, activePage) {
        if (totalPages <= 7) return Array.from({ length: totalPages }, (_, i) => i + 1);
        if (activePage <= 4) return [1, 2, 3, 4, 5, '...', totalPages];
        if (activePage >= totalPages - 3) return [1, '...', totalPages - 4, totalPages - 3, totalPages - 2, totalPages - 1, totalPages];
        return [1, '...', activePage - 1, activePage, activePage + 1, '...', totalPages];
    }

    function renderPager(pagerEl, rangeEl, pagesEl, page, pageSize, totalCount, totalPages, unitLabel) {
        if (!pagerEl || !pagesEl) return;
        if (totalCount === 0) {
            pagerEl.classList.add('d-none');
            pagesEl.innerHTML = '';
            return;
        }
        const start = (page - 1) * pageSize + 1;
        const end = Math.min(totalCount, page * pageSize);
        if (rangeEl) rangeEl.textContent = `Hiển thị ${start.toLocaleString('vi-VN')}–${end.toLocaleString('vi-VN')} trên ${totalCount.toLocaleString('vi-VN')} ${unitLabel}`;
        if (totalPages <= 1) {
            pagerEl.classList.remove('d-none');
            pagesEl.innerHTML = `<li class="page-item disabled"><span class="page-link">Trang 1 / 1</span></li>`;
            return;
        }
        pagerEl.classList.remove('d-none');
        const prevDisabled = page <= 1;
        const nextDisabled = page >= totalPages;
        const parts = [
            `<li class="page-item${prevDisabled ? ' disabled' : ''}">`
            + `<button type="button" class="page-link" data-page="${page - 1}"${prevDisabled ? ' disabled tabindex="-1"' : ''} aria-label="Trang trước">&lsaquo;</button></li>`
        ];
        for (const item of buildPageItems(totalPages, page)) {
            if (item === '...') {
                parts.push('<li class="page-item disabled"><span class="page-link">&hellip;</span></li>');
            } else {
                const active = item === page;
                parts.push(`<li class="page-item${active ? ' active' : ''}">`
                    + `<button type="button" class="page-link" data-page="${item}"${active ? ' aria-current="page"' : ''}>${item}</button></li>`);
            }
        }
        parts.push(
            `<li class="page-item${nextDisabled ? ' disabled' : ''}">`
            + `<button type="button" class="page-link" data-page="${page + 1}"${nextDisabled ? ' disabled tabindex="-1"' : ''} aria-label="Trang sau">&rsaquo;</button></li>`
        );
        pagesEl.innerHTML = parts.join('');
    }

    function initReportLogPanel(panel) {
        const kind = panel.dataset.rpLog;
        const baseUrl = panel.dataset.url;
        const body = panel.querySelector('[data-rp-body]');
        const summary = panel.querySelector('[data-rp-summary]');
        const pager = panel.querySelector('[data-rp-pager]');
        const range = panel.querySelector('[data-rp-range]');
        const pages = panel.querySelector('[data-rp-pages]');
        const searchInput = panel.querySelector('[data-rp-search]');
        const refreshBtn = panel.querySelector('[data-rp-refresh]');
        const severitySelect = panel.querySelector('[data-rp-severity]');
        const statusSelect = panel.querySelector('[data-rp-status]');
        const ackButtons = [...panel.querySelectorAll('[data-rp-ack]')];
        const sourceButtons = [...panel.querySelectorAll('[data-rp-source]')];
        if (!baseUrl || !body) return;

        const state = {
            page: 1,
            pageSize: 10,
            acknowledged: '',
            severity: '',
            source: '',
            status: '',
            q: '',
            loading: false
        };
        let searchTimer = null;

        const setActiveGroup = (buttons, activeVal, attr) => {
            buttons.forEach(btn => {
                const isActive = (btn.getAttribute(attr) ?? '') === activeVal;
                btn.classList.toggle('btn-success', isActive);
                btn.classList.toggle('btn-outline-secondary', !isActive);
            });
        };

        async function load() {
            if (state.loading) return;
            state.loading = true;
            if (refreshBtn) refreshBtn.disabled = true;

            const params = new URLSearchParams({ page: String(state.page), pageSize: String(state.pageSize) });
            if (kind === 'alerts') {
                if (state.acknowledged) params.set('acknowledged', state.acknowledged);
                if (state.severity) params.set('severity', state.severity);
            } else {
                if (state.source) params.set('source', state.source);
                if (state.status) params.set('status', state.status);
            }
            if (state.q) params.set('q', state.q);

            const sep = baseUrl.includes('?') ? '&' : '?';
            try {
                const res = await fetch(`${baseUrl}${sep}${params}`, {
                    credentials: 'same-origin',
                    headers: { Accept: 'application/json' },
                    cache: 'no-store'
                });
                if (!res.ok) throw new Error(`HTTP ${res.status}`);
                const data = await res.json();
                state.page = data.page;
                render(data);
            } catch {
                body.innerHTML = '<p class="text-danger small mb-0"><i class="bi bi-exclamation-triangle me-1"></i>Không tải được nhật ký. Vui lòng thử làm mới.</p>';
            } finally {
                state.loading = false;
                if (refreshBtn) refreshBtn.disabled = false;
            }
        }

        function render(data) {
            const items = Array.isArray(data.items) ? data.items : [];
            const start = data.totalCount ? (data.page - 1) * data.pageSize + 1 : 0;
            const end = Math.min(data.totalCount, data.page * data.pageSize);

            if (kind === 'alerts') {
                if (summary) {
                    summary.textContent = `${data.allCount.toLocaleString('vi-VN')} cảnh báo · ${data.acknowledgedCount.toLocaleString('vi-VN')} đã xác nhận`
                        + (data.totalCount > 0
                            ? ` · Hiển thị ${start.toLocaleString('vi-VN')}–${end.toLocaleString('vi-VN')} trên ${data.totalCount.toLocaleString('vi-VN')} kết quả`
                            : ' · 0 kết quả khớp bộ lọc');
                }
                if (items.length === 0) {
                    body.innerHTML = '<p class="manager-empty mb-0">Không có cảnh báo phù hợp với bộ lọc hiện tại.</p>';
                } else {
                    const rowsHtml = items.map(a => `
                        <tr class="${a.isAcknowledged ? '' : 'rp-row-unack'}">
                            <td class="text-nowrap fw-medium">${esc(a.timeLabel)}</td>
                            <td>${esc(a.gardenName)}<span class="small text-muted d-block text-break font-monospace">${esc(a.deviceId)}</span></td>
                            <td><strong>${esc(a.alertTypeLabel)}</strong><span class="small text-muted d-block">${esc(a.message)}</span></td>
                            <td class="text-nowrap"><span class="rp-badge rp-badge--${esc(a.severityTone)}"><span class="rp-dot" aria-hidden="true"></span>${esc(a.severityLabel)}</span></td>
                            <td class="text-nowrap">${a.isAcknowledged
                                ? '<span class="rp-badge rp-badge--ack-ok"><i class="bi bi-check-circle-fill" aria-hidden="true"></i>Đã xác nhận</span>'
                                : '<span class="rp-badge rp-badge--unack"><i class="bi bi-exclamation-circle-fill" aria-hidden="true"></i>Chưa xác nhận</span>'}</td>
                        </tr>`).join('');
                    body.innerHTML = `<div class="table-responsive"><table class="table align-middle mb-0 rp-log-table">
                        <thead><tr><th scope="col">Thời gian (UTC+7)</th><th scope="col">Vườn / thiết bị</th><th scope="col">Nội dung</th><th scope="col">Mức độ</th><th scope="col">Xác nhận</th></tr></thead>
                        <tbody>${rowsHtml}</tbody></table></div>`;
                }
                renderPager(pager, range, pages, data.page, data.pageSize, data.totalCount, data.totalPages, 'cảnh báo');
            } else {
                if (summary) {
                    summary.textContent = `${data.allCount.toLocaleString('vi-VN')} lệnh (${data.manualCount.toLocaleString('vi-VN')} thủ công · ${data.autoCount.toLocaleString('vi-VN')} tự động)`
                        + (data.totalCount > 0
                            ? ` · Hiển thị ${start.toLocaleString('vi-VN')}–${end.toLocaleString('vi-VN')} trên ${data.totalCount.toLocaleString('vi-VN')} kết quả`
                            : ' · 0 kết quả khớp bộ lọc');
                }
                if (items.length === 0) {
                    body.innerHTML = '<p class="manager-empty mb-0">Không có lệnh tưới phù hợp với bộ lọc hiện tại.</p>';
                } else {
                    const rowsHtml = items.map(c => {
                        const isOn = String(c.action || '').toUpperCase() === 'ON';
                        const isAuto = String(c.commandSource || '').toLowerCase() === 'automatic';
                        const isManual = String(c.commandSource || '').toLowerCase() === 'manual';
                        const cmdHtml = isOn
                            ? `<span class="rp-badge rp-badge--cmd-on"><i class="bi bi-droplet-fill" aria-hidden="true"></i>Bật · ${esc(c.durationSec)} giây</span>`
                            : `<span class="rp-badge rp-badge--cmd-off"><i class="bi bi-power" aria-hidden="true"></i>${String(c.action || '').toUpperCase() === 'OFF' ? 'Tắt' : esc(c.action)}</span>`;
                        const srcHtml = isAuto
                            ? '<span class="rp-badge rp-badge--src-auto"><i class="bi bi-lightning-charge-fill" aria-hidden="true"></i>Tự động</span>'
                            : `<span class="rp-badge rp-badge--src-manual"><i class="bi bi-person-fill" aria-hidden="true"></i>${isManual ? 'Thủ công' : esc(c.commandSource)}</span>`;
                        return `<tr>
                            <td class="text-nowrap fw-medium">${esc(c.timeLabel)}</td>
                            <td>${esc(c.gardenName)}<span class="small text-muted d-block text-break font-monospace">${esc(c.deviceId)}</span></td>
                            <td class="text-nowrap">${cmdHtml}</td>
                            <td class="text-nowrap">${srcHtml}</td>
                            <td class="text-nowrap"><span class="rp-badge rp-badge--status-${esc(c.statusTone)}"><i class="bi ${esc(c.statusIcon)}" aria-hidden="true"></i>${esc(c.statusLabel)}</span></td>
                        </tr>`;
                    }).join('');
                    body.innerHTML = `<div class="table-responsive"><table class="table align-middle mb-0 rp-log-table">
                        <thead><tr><th scope="col">Thời gian (UTC+7)</th><th scope="col">Vườn / thiết bị</th><th scope="col">Lệnh</th><th scope="col">Nguồn</th><th scope="col">Trạng thái ghi nhận</th></tr></thead>
                        <tbody>${rowsHtml}</tbody></table></div>`;
                }
                renderPager(pager, range, pages, data.page, data.pageSize, data.totalCount, data.totalPages, 'lệnh');
            }
        }

        ackButtons.forEach(btn => btn.addEventListener('click', () => {
            state.acknowledged = btn.dataset.rpAck ?? '';
            state.page = 1;
            setActiveGroup(ackButtons, state.acknowledged, 'data-rp-ack');
            void load();
        }));
        sourceButtons.forEach(btn => btn.addEventListener('click', () => {
            state.source = btn.dataset.rpSource ?? '';
            state.page = 1;
            setActiveGroup(sourceButtons, state.source, 'data-rp-source');
            void load();
        }));
        severitySelect?.addEventListener('change', () => {
            state.severity = severitySelect.value || '';
            state.page = 1;
            void load();
        });
        statusSelect?.addEventListener('change', () => {
            state.status = statusSelect.value || '';
            state.page = 1;
            void load();
        });
        searchInput?.addEventListener('input', () => {
            clearTimeout(searchTimer);
            searchTimer = setTimeout(() => {
                state.q = searchInput.value.trim();
                state.page = 1;
                void load();
            }, 300);
        });
        refreshBtn?.addEventListener('click', () => { void load(); });
        pages?.addEventListener('click', event => {
            const btn = event.target.closest('button[data-page]');
            if (!btn || btn.disabled) return;
            const nextPage = Number(btn.dataset.page);
            if (!nextPage || nextPage === state.page) return;
            state.page = nextPage;
            void load();
            panel.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        });

        // Hydrate initial pagination buttons cleanly without waiting for user click.
        const initialTotal = Number(panel.dataset.total || 0);
        const initialPages = Math.max(1, Math.ceil(initialTotal / state.pageSize));
        renderPager(pager, range, pages, 1, state.pageSize, initialTotal, initialPages, kind === 'alerts' ? 'cảnh báo' : 'lệnh');
    }

    document.querySelectorAll('[data-rp-log]').forEach(initReportLogPanel);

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
