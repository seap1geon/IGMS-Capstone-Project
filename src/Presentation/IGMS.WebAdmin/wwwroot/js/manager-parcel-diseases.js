/**
 * IGMS · Realtime SignalR refresher + 5/page pagination for the FarmManager ParcelClimate "Bệnh hại" tab.
 * Listens to `igms:alerts-updated` dispatched by NotificationHub (`NotificationsChanged`)
 * and refreshes the parcel disease log + tab count badge in place without requiring F5.
 */
(() => {
    'use strict';

    const PAGE_SIZE = 5;

    const pad = n => String(n).padStart(2, '0');
    const parseUtc = value => {
        if (!value) return null;
        let s = String(value);
        if (s.includes('T') && !/Z$|[+-]\d{2}:?\d{2}$/.test(s)) s += 'Z';
        const d = new Date(s);
        return Number.isNaN(d.getTime()) ? null : d;
    };
    const formatTimeShort = value => {
        const d = parseUtc(value);
        return d ? `${pad(d.getHours())}:${pad(d.getMinutes())} ${pad(d.getDate())}/${pad(d.getMonth() + 1)}` : '';
    };
    const formatDayShort = value => {
        const d = parseUtc(value);
        return d ? `${pad(d.getDate())}/${pad(d.getMonth() + 1)}` : '';
    };
    const esc = text => String(text ?? '').replace(/[&<>"']/g, c => ({
        '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
    }[c]));

    function init(root) {
        const body = root.querySelector('[data-pd="body"]');
        const refreshBtn = root.querySelector('[data-pd="refresh"]');
        const pager = root.querySelector('[data-pd="pager"]');
        const rangeText = root.querySelector('[data-pd="range-text"]');
        const pageLabel = root.querySelector('[data-pd="page-label"]');
        const prevBtn = root.querySelector('[data-pd="prev"]');
        const nextBtn = root.querySelector('[data-pd="next"]');
        const badge = document.querySelector('[data-pd-badge]');
        const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
        const url = root.dataset.url;
        const resolveUrl = root.dataset.resolveUrl;
        const parcelId = root.dataset.parcelId;
        if (!body || !url) return;

        let latestData = null;
        let page = 1;
        let loading = false;
        let pending = false;
        let debounceTimer = null;

        function isModalOpen() {
            const diseaseModal = document.getElementById('diseaseModal');
            const resolveModal = document.getElementById('resolveDiseaseModal');
            return Boolean(
                (diseaseModal && diseaseModal.classList.contains('show')) ||
                (resolveModal && resolveModal.classList.contains('show'))
            );
        }

        function scheduleReload() {
            clearTimeout(debounceTimer);
            debounceTimer = setTimeout(() => {
                if (loading || isModalOpen()) {
                    pending = true;
                    return;
                }
                void load();
            }, 300);
        }

        async function load() {
            if (loading) {
                pending = true;
                return;
            }
            loading = true;
            if (refreshBtn) refreshBtn.disabled = true;
            try {
                const res = await fetch(url, {
                    credentials: 'same-origin',
                    headers: { Accept: 'application/json' },
                    cache: 'no-store'
                });
                if (!res.ok) return;
                latestData = await res.json();
                render();
            } catch {
                // Keep existing server-rendered content on transient network failure.
            } finally {
                loading = false;
                if (refreshBtn) refreshBtn.disabled = false;
                if (pending && !isModalOpen()) {
                    pending = false;
                    scheduleReload();
                }
            }
        }

        function render() {
            if (!latestData) return;
            const records = Array.isArray(latestData.records) ? latestData.records : [];
            const treatingCount = Number(latestData.treatingCount || 0);
            const treatingRootCount = Number(latestData.treatingRootCount || 0);
            const isAutoMode = latestData.irrigationMode === 'Auto';
            const hasDiseaseLock = Boolean(latestData.hasDiseaseLock);
            const canAskResume = hasDiseaseLock || isAutoMode;

            if (badge) {
                badge.textContent = treatingCount > 99 ? '99+' : String(treatingCount);
                badge.classList.toggle('d-none', treatingCount === 0);
            }

            if (records.length === 0) {
                body.innerHTML = '<div class="ig-list-empty"><i class="bi bi-clipboard2-check"></i>Chưa ghi nhận bệnh nào cho lô này.</div>';
                pager?.classList.add('d-none');
                return;
            }

            const totalPages = Math.max(1, Math.ceil(records.length / PAGE_SIZE));
            page = Math.min(Math.max(1, page), totalPages);
            const start = (page - 1) * PAGE_SIZE;
            const end = Math.min(records.length, start + PAGE_SIZE);
            const pageItems = records.slice(start, end);

            const rowsHtml = pageItems.map(r => {
                const treating = r.status === 'Treating';
                const rootDisease = Boolean(r.affectsRoot);
                const shouldConfirmResume = treating && canAskResume &&
                    ((rootDisease && treatingRootCount === 1)
                        || (!rootDisease && treatingRootCount === 0 && treatingCount === 1 && hasDiseaseLock));

                const plantsText = r.affectedPlants != null ? ` · ${Number(r.affectedPlants).toLocaleString('vi-VN')} cây` : '';
                const measuresText = r.measures && String(r.measures).trim()
                    ? esc(r.measures)
                    : 'Chưa ghi biện pháp';

                let modeNote = '';
                if (treating && hasDiseaseLock) {
                    modeNote = '<span class="gi-sub d-block text-warning-emphasis">Tưới tự động của lô đang tạm tắt để xử lý bệnh.</span>';
                } else if (treating && rootDisease) {
                    modeNote = `<span class="gi-sub d-block">${isAutoMode
                        ? 'Thiết bị tưới tự động của lô đang dùng quy tắc "Lô có bệnh".'
                        : 'Thiết bị của lô dùng quy tắc tùy chỉnh nên quy tắc không tự đổi; chọn quy tắc phù hợp nếu cần.'}</span>`;
                }

                const resolutionNote = !treating && r.resolutionNote && String(r.resolutionNote).trim()
                    ? `<span class="gi-sub d-block">Kết quả: ${esc(r.resolutionNote)}</span>`
                    : '';

                const actorLine = r.recordedByName
                    ? `<span class="gi-sub d-block">Ghi nhận: ${esc(r.recordedByName)}${!treating && r.resolvedByName ? ` · Xử lý: ${esc(r.resolvedByName)}` : ''}</span>`
                    : '';

                const statusHtml = treating
                    ? '<span class="ig-chip ig-chip-amber">Đang xử lý</span>'
                    : `<span class="ig-chip ig-chip-green">Xong ${formatDayShort(r.resolvedAt)}</span>`;

                let actionHtml = '';
                if (treating) {
                    if (shouldConfirmResume) {
                        actionHtml = `<button type="button" class="ig-btn ig-btn-sm" data-bs-toggle="modal" data-bs-target="#resolveDiseaseModal"
                                data-disease-id="${esc(r.id)}"
                                data-disease-name="${esc(r.diseaseName)}"
                                data-is-root="${rootDisease ? 'true' : 'false'}">
                            <i class="bi bi-check2"></i>Đã xử lý
                        </button>`;
                    } else {
                        actionHtml = `<form action="${esc(resolveUrl)}" method="post" class="m-0">
                            <input type="hidden" name="__RequestVerificationToken" value="${esc(token)}" />
                            <input type="hidden" name="parcelId" value="${esc(parcelId)}" />
                            <input type="hidden" name="id" value="${esc(r.id)}" />
                            <button type="submit" class="ig-btn ig-btn-sm"><i class="bi bi-check2"></i>Đã xử lý</button>
                        </form>`;
                    }
                }

                return `
                    <div class="gi-row gi-cols-disease" role="row">
                        <span>
                            <strong>${esc(r.diseaseName)}</strong>
                            <span class="gi-sub d-block">${rootDisease ? 'Bệnh ở rễ, củ' : 'Bệnh ở lá'} · ghi lúc ${formatTimeShort(r.createdAt)}</span>
                            ${actorLine}
                        </span>
                        <span class="gi-num">${esc(r.detectedOn)}</span>
                        <span>
                            ${esc(r.severityLabel)}${plantsText}
                            <span class="gi-sub d-block">${measuresText}</span>
                            ${modeNote}
                            ${resolutionNote}
                        </span>
                        <span>${statusHtml}</span>
                        <span class="text-end d-print-none">${actionHtml}</span>
                    </div>`;
            }).join('');

            body.innerHTML = `<div class="gi-table" role="table">
                <div class="gi-row gi-row-head gi-cols-disease" role="row"><span>Bệnh</span><span>Ngày</span><span>Mức độ · biện pháp</span><span>Tình trạng</span><span></span></div>
                ${rowsHtml}
            </div>`;

            if (pager) {
                pager.classList.toggle('d-none', records.length <= PAGE_SIZE);
                if (rangeText) rangeText.textContent = `Hiển thị ${start + 1}–${end} trên ${records.length} bản ghi`;
                if (pageLabel) pageLabel.textContent = `Trang ${page} / ${totalPages}`;
                if (prevBtn) prevBtn.disabled = page <= 1;
                if (nextBtn) nextBtn.disabled = page >= totalPages;
            }
        }

        prevBtn?.addEventListener('click', () => {
            if (page > 1) {
                page--;
                render();
            }
        });
        nextBtn?.addEventListener('click', () => {
            const total = latestData?.records?.length || 0;
            if (page * PAGE_SIZE < total) {
                page++;
                render();
            }
        });
        refreshBtn?.addEventListener('click', () => { void load(); });
        window.addEventListener('igms:alerts-updated', scheduleReload);

        ['diseaseModal', 'resolveDiseaseModal'].forEach(id => {
            document.getElementById(id)?.addEventListener('hidden.bs.modal', () => {
                if (pending) {
                    pending = false;
                    scheduleReload();
                }
            });
        });

        // Hydrate full dataset so pagination controls work immediately without waiting for SignalR.
        void load();
    }

    document.addEventListener('DOMContentLoaded', () => {
        document.querySelectorAll('[data-parcel-diseases]').forEach(init);
    });
})();
