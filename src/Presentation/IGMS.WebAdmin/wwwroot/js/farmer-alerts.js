(() => {
    const root = document.getElementById('farmer-alerts');
    if (!root) return;

    const list = document.getElementById('alerts-container');
    const status = document.getElementById('alerts-status');
    const pagination = document.getElementById('alerts-pagination');
    const previous = document.getElementById('alerts-prev');
    const next = document.getElementById('alerts-next');
    const refresh = document.getElementById('reload-alerts');
    const filter = document.getElementById('alerts-filter');

    // Dialog elements
    const detailDialog = document.getElementById('alertDetailDialog');
    const dialogIconBox = document.getElementById('alert-dialog-icon-box');
    const dialogIcon = document.getElementById('alert-dialog-icon');
    const dialogTitle = document.getElementById('alert-dialog-title');
    const dialogDevice = document.getElementById('alert-dialog-device');
    const dialogSub = document.getElementById('alert-dialog-sub');
    const dialogSeverity = document.getElementById('alert-dialog-severity');
    const dialogStatus = document.getElementById('alert-dialog-status');
    const dialogTime = document.getElementById('alert-dialog-time');
    const dialogLastReading = document.getElementById('alert-dialog-last-reading');
    const dialogMessage = document.getElementById('alert-dialog-message');
    const dialogHint = document.getElementById('alert-dialog-hint');
    const dialogResolvedNotice = document.getElementById('alert-dialog-resolved-notice');
    const confirmBtn = document.getElementById('alert-dialog-confirm-btn');

    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    let page = 1;
    let lastPage = 1;
    let currentSelectedAlert = null;
    let currentSelectedCard = null;
    let loading = false;
    let saving = false;

    // Metadata dictionary for alert types with Vietnamese names, icons, subheadings & field hints
    const ALERT_META = {
        DeviceOffline: {
            title: 'Thiết bị mất kết nối',
            icon: 'bi-wifi-off',
            sub: 'Trạm quan trắc mất liên lạc',
            hint: 'Kiểm tra nguồn pin năng lượng mặt trời, cáp kết nối và tầm phủ sóng LoRa/Wi-Fi của trạm Gateway ngoài vườn.'
        },
        SoilMoistureLow: {
            title: 'Độ ẩm đất thấp',
            icon: 'bi-droplet-half',
            sub: 'Độ ẩm đất dưới ngưỡng an toàn',
            hint: 'Kiểm tra máy bơm nước, van điện từ khu vực hoặc kiểm tra độ tiếp xúc đầu dò cảm biến độ ẩm đất.'
        },
        SoilMoistureHigh: {
            title: 'Độ ẩm đất quá cao',
            icon: 'bi-water',
            sub: 'Độ ẩm đất vượt ngưỡng an toàn',
            hint: 'Kiểm tra rò rỉ van tưới hoặc khả năng thoát nước của luống đất để tránh nguy cơ úng rễ cây.'
        },
        AirTemperatureLow: {
            title: 'Nhiệt độ không khí thấp',
            icon: 'bi-thermometer-snow',
            sub: 'Nhiệt độ dưới mức tối ưu',
            hint: 'Nhiệt độ môi trường hạ thấp. Kiểm tra hệ thống sưởi ấm hoặc đóng kín màng che nhà màng để giữ ấm.'
        },
        AirTemperatureHigh: {
            title: 'Nhiệt độ không khí quá cao',
            icon: 'bi-thermometer-sun',
            sub: 'Nhiệt độ vượt ngưỡng an toàn',
            hint: 'Kích hoạt quạt thông gió đối lưu, kéo lưới cắt nắng hoặc mở hệ thống phun sương làm mát.'
        },
        AirHumidityLow: {
            title: 'Độ ẩm không khí thấp',
            icon: 'bi-moisture',
            sub: 'Không khí quá khô',
            hint: 'Bật hệ thống phun sương để bổ sung ẩm cho tán lá, giảm thiểu thoát hơi nước và sốc nhiệt cho cây.'
        },
        AirHumidityHigh: {
            title: 'Độ ẩm không khí quá cao',
            icon: 'bi-cloud-rain',
            sub: 'Độ ẩm bão hòa kéo dài',
            hint: 'Bật quạt thông gió cưỡng bức và mở cửa thông gió đỉnh mái để giảm ẩm, ngăn ngừa nấm bệnh lây lan.'
        },
        LightLow: {
            title: 'Cường độ ánh sáng thấp',
            icon: 'bi-brightness-low',
            sub: 'Thiếu ánh sáng quang hợp',
            hint: 'Kiểm tra độ bám bụi trên mái kính/màng poly, vệ sinh bề mặt hoặc bật đèn LED quang hợp nhân tạo.'
        },
        LightHigh: {
            title: 'Cường độ ánh sáng quá cao',
            icon: 'bi-sun-fill',
            sub: 'Bức xạ ánh sáng gay gắt',
            hint: 'Kéo lưới chắn nắng tự động để giảm bớt bức xạ trực tiếp, tránh hiện tượng cháy lá non.'
        },
        BatteryLow: {
            title: 'Dung lượng pin thiết bị yếu',
            icon: 'bi-battery',
            sub: 'Nguồn năng lượng sắp cạn',
            hint: 'Vệ sinh tấm pin mặt trời và kiểm tra cáp sạc nguồn dự phòng của trạm quan trắc.'
        },
        RssiWeak: {
            title: 'Tín hiệu sóng vô tuyến yếu',
            icon: 'bi-broadcast-pin',
            sub: 'Sóng viễn thông suy giảm',
            hint: 'Kiểm tra góc nghiêng của ăng-ten LoRa/Wi-Fi và loại bỏ vật cản kim loại che chắn giữa trạm và bộ thu.'
        }
    };

    function formatDateTimeClean(dateStr) {
        if (!dateStr) return null;
        try {
            const d = new Date(dateStr);
            if (isNaN(d.getTime())) return dateStr.replace(/\.0000000.*/, '');
            const pad = n => String(n).padStart(2, '0');
            const hh = pad(d.getHours());
            const mm = pad(d.getMinutes());
            const dd = pad(d.getDate());
            const MM = pad(d.getMonth() + 1);
            const yyyy = d.getFullYear();
            return `${hh}:${mm} • ${dd}/${MM}/${yyyy}`;
        } catch {
            return dateStr;
        }
    }

    function formatTimeShort(dateStr) {
        if (!dateStr) return '';
        try {
            const d = new Date(dateStr);
            if (isNaN(d.getTime())) return '';
            const pad = n => String(n).padStart(2, '0');
            return `${pad(d.getHours())}:${pad(d.getMinutes())}`;
        } catch {
            return '';
        }
    }

    function parseAlertDetails(alert) {
        const meta = ALERT_META[alert.alertType] || {
            title: alert.alertType || 'Cảnh báo hệ thống',
            icon: 'bi-exclamation-triangle-fill',
            sub: 'Cảnh báo giám sát nông nghiệp',
            hint: 'Kiểm tra hiện trạng thiết bị và môi trường xung quanh vị trí đo.'
        };

        let rawMessage = alert.message || '';
        let lastReadingText = null;

        // Extract Last reading if present: "Last reading: 2026-10-30T12:45:25.0000000Z." or similar
        const lastReadingMatch = rawMessage.match(/Last reading:\s*([0-9T:\-\.]+Z?)/i);
        if (lastReadingMatch && lastReadingMatch[1]) {
            const rawDate = lastReadingMatch[1].replace(/Z?\.?$/, '');
            lastReadingText = formatDateTimeClean(rawDate);
        }

        // Clean description without the raw timestamp suffix
        let cleanSummary = rawMessage
            .replace(/Last reading:\s*[0-9T:\-\.]+Z?\.?/gi, '')
            .trim();

        // Translate English system phrases to friendly Vietnamese
        cleanSummary = cleanSummary
            .replace('Device has not sent any telemetry for more than 15 minutes.', 'Thiết bị không gửi tín hiệu quan trắc trong hơn 15 phút qua.')
            .replace(/Device has not sent telemetry for more than (\d+) minutes\.?/gi, 'Thiết bị không gửi tín hiệu đo trong hơn $1 phút.')
            .replace(/Device has not sent any telemetry for more than (\d+) minutes\.?/gi, 'Thiết bị không gửi tín hiệu đo trong hơn $1 phút.')
            .replace('Soil moisture is below the irrigation threshold:', 'Độ ẩm đất thấp hơn ngưỡng tưới:')
            .replace('Soil moisture is above the safe range:', 'Độ ẩm đất vượt ngưỡng an toàn:')
            .replace('Air temperature is above the safe range:', 'Nhiệt độ không khí cao hơn ngưỡng an toàn:')
            .replace('Air temperature is below the safe range:', 'Nhiệt độ không khí thấp hơn ngưỡng an toàn:')
            .replace('Relative humidity is below the safe range:', 'Độ ẩm không khí thấp hơn ngưỡng an toàn:')
            .replace('Relative humidity is above the safe range:', 'Độ ẩm không khí cao hơn ngưỡng an toàn:')
            .replace('Canopy light is below the safe range:', 'Cường độ ánh sáng thấp hơn ngưỡng an toàn:')
            .replace('Canopy light is above the safe range:', 'Cường độ ánh sáng cao hơn ngưỡng an toàn:')
            .replace('Device battery is low:', 'Dung lượng pin thiết bị thấp:')
            .replace('Device radio signal is weak:', 'Tín hiệu sóng vô tuyến yếu:')
            .replace(/Warning threshold:/gi, 'Ngưỡng cảnh báo:')
            .replace(/critical threshold:/gi, 'ngưỡng nguy cấp:')
            .replace(/;\s*$/g, '')
            .trim();

        if (!cleanSummary) {
            cleanSummary = meta.sub;
        }

        return {
            meta,
            lastReadingText,
            cleanSummary
        };
    }

    function getSeverityInfo(severity) {
        const s = (severity || '').toLowerCase();
        if (s === 'critical' || s === 'danger' || s === 'high') {
            return {
                badge: '<span class="badge bg-danger-subtle text-danger border border-danger-subtle px-2 py-1"><i class="bi bi-exclamation-octagon-fill me-1"></i>Nguy cấp</span>',
                iconClass: 'alert-icon-critical',
                levelText: 'Nguy cấp'
            };
        }
        if (s === 'warning' || s === 'medium') {
            return {
                badge: '<span class="badge bg-warning-subtle text-warning-emphasis border border-warning-subtle px-2 py-1"><i class="bi bi-exclamation-triangle-fill me-1"></i>Cảnh báo</span>',
                iconClass: 'alert-icon-warning',
                levelText: 'Cảnh báo'
            };
        }
        return {
            badge: '<span class="badge bg-info-subtle text-info-emphasis border border-info-subtle px-2 py-1"><i class="bi bi-info-circle-fill me-1"></i>Thông tin</span>',
            iconClass: 'alert-icon-info',
            levelText: 'Thông tin'
        };
    }

    function getStatusBadge(isAcknowledged) {
        if (isAcknowledged) {
            return '<span class="badge bg-success-subtle text-success border border-success-subtle px-2 py-1 d-inline-flex align-items-center"><i class="bi bi-check2 me-1"></i>Đã xử lý</span>';
        }
        return '<span class="badge bg-danger-subtle text-danger border border-danger-subtle px-2 py-1 d-inline-flex align-items-center gap-1"><span class="alert-pulse-dot" aria-hidden="true"></span>Chưa xử lý</span>';
    }

    function renderSkeleton() {
        list.replaceChildren();
        for (let i = 0; i < 3; i++) {
            const card = document.createElement('article');
            card.className = 'igms-alert-card border p-3 d-flex align-items-center gap-3';
            card.innerHTML = `
                <div class="skeleton" style="width: 44px; height: 44px; border-radius: 0.75rem; flex-shrink: 0;"></div>
                <div class="flex-grow-1">
                    <div class="d-flex align-items-center gap-2 mb-2">
                        <div class="skeleton skeleton-title" style="width: 25%; margin-bottom: 0;"></div>
                        <div class="skeleton" style="width: 4rem; height: 1.25rem; border-radius: 1rem;"></div>
                        <div class="skeleton" style="width: 5rem; height: 1.25rem; border-radius: 1rem;"></div>
                    </div>
                    <div class="skeleton skeleton-text" style="width: 60%; margin-bottom: 0;"></div>
                </div>
                <div class="d-none d-sm-flex flex-column align-items-end gap-1">
                    <div class="skeleton" style="width: 7rem; height: 1rem; border-radius: 4px;"></div>
                    <div class="skeleton" style="width: 5rem; height: 1.25rem; border-radius: 1rem;"></div>
                </div>
                <div class="skeleton" style="width: 1.5rem; height: 1.5rem; border-radius: 50%;"></div>
            `;
            list.append(card);
        }
    }

    function renderEmptyState() {
        list.replaceChildren();
        const empty = document.createElement('div');
        empty.className = 'igms-empty-state card rounded-4 border p-5 text-center';
        empty.innerHTML = `
            <div class="igms-empty-icon mb-3">
                <i class="bi bi-bell-slash text-muted" style="font-size: 3rem;"></i>
            </div>
            <h3 class="h5 fw-bold mb-2">Không có cảnh báo nào</h3>
            <p class="text-muted mb-0">Hệ thống đang hoạt động an toàn và không ghi nhận sự cố bất thường.</p>
        `;
        list.append(empty);
    }

    function renderAlert(alert) {
        const { meta, cleanSummary } = parseAlertDetails(alert);
        const sev = getSeverityInfo(alert.severity);

        const card = document.createElement('article');
        card.className = `igms-alert-card ${alert.isAcknowledged ? 'is-resolved' : 'is-unresolved'}`;
        card.setAttribute('role', 'button');
        card.setAttribute('tabindex', '0');
        card.setAttribute('data-alert-id', alert.id);
        card.setAttribute('aria-label', `${meta.title} - ${alert.deviceId || 'ESP32'} - ${alert.isAcknowledged ? 'Đã xử lý' : 'Chưa xử lý'}`);

        card.innerHTML = `
            <div class="alert-icon-box ${sev.iconClass}">
                <i class="bi ${meta.icon}" aria-hidden="true"></i>
            </div>
            <div class="flex-grow-1 min-w-0">
                <div class="d-flex align-items-center gap-2 flex-wrap mb-1">
                    <span class="fw-bold text-dark text-truncate alert-title-text">${meta.title}</span>
                    <span class="badge bg-secondary-subtle text-secondary font-monospace" style="font-size: 0.72rem;">${alert.deviceId || 'ESP32'}</span>
                    ${sev.badge}
                </div>
                <p class="mb-0 text-muted small text-truncate alert-summary-text">${cleanSummary}</p>
            </div>
            <div class="d-flex align-items-center gap-3 flex-shrink-0 ms-auto ms-sm-0">
                <div class="text-end d-none d-sm-block">
                    <div class="small fw-semibold text-nowrap text-secondary">${formatDateTimeClean(alert.triggeredAt)}</div>
                    <div class="mt-1 alert-status-slot">${getStatusBadge(alert.isAcknowledged)}</div>
                </div>
                <div class="d-sm-none text-end">
                    <div class="small fw-semibold text-nowrap mb-1 text-secondary">${formatTimeShort(alert.triggeredAt)}</div>
                    <div class="alert-status-slot">${getStatusBadge(alert.isAcknowledged)}</div>
                </div>
                <i class="bi bi-chevron-right alert-chevron" aria-hidden="true"></i>
            </div>
        `;

        card.addEventListener('click', () => openAlertDetail(alert, card));
        card.addEventListener('keydown', (e) => {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                openAlertDetail(alert, card);
            }
        });

        return card;
    }

    function openAlertDetail(alert, cardElement) {
        currentSelectedAlert = alert;
        currentSelectedCard = cardElement;

        const { meta, lastReadingText, cleanSummary } = parseAlertDetails(alert);
        const sev = getSeverityInfo(alert.severity);

        // Populate Dialog Header
        dialogIconBox.className = `alert-icon-box ${sev.iconClass} flex-shrink-0`;
        dialogIcon.className = `bi ${meta.icon} fs-5`;
        dialogTitle.textContent = meta.title;
        dialogDevice.textContent = alert.deviceId || 'ESP32';
        dialogSub.textContent = meta.sub;

        // Populate Bento 2-column info grid
        dialogSeverity.innerHTML = sev.badge;
        dialogStatus.innerHTML = getStatusBadge(alert.isAcknowledged);
        dialogTime.textContent = formatDateTimeClean(alert.triggeredAt) || '—';
        dialogLastReading.textContent = lastReadingText || (alert.alertType === 'DeviceOffline' ? 'Không có dữ liệu' : formatDateTimeClean(alert.triggeredAt));

        // Populate Description and Troubleshooting Hint
        dialogMessage.textContent = cleanSummary;
        dialogHint.textContent = meta.hint;

        // Footer Action Handling
        if (alert.isAcknowledged) {
            dialogResolvedNotice.classList.remove('d-none');
            dialogResolvedNotice.style.display = 'inline-flex';
            confirmBtn.classList.add('d-none');
            confirmBtn.style.display = 'none';
        } else {
            dialogResolvedNotice.classList.add('d-none');
            dialogResolvedNotice.style.display = 'none';
            confirmBtn.classList.remove('d-none');
            confirmBtn.style.display = 'inline-flex';
            confirmBtn.disabled = false;
            confirmBtn.innerHTML = '<i class="bi bi-check2-circle fs-6"></i> <span>Xác nhận đã xử lý</span>';
        }

        if (typeof detailDialog.showModal === 'function') {
            detailDialog.showModal();
        }
    }

    let deepLinkHandled = false;

    function handleDeepLink(items) {
        if (deepLinkHandled) return;
        const urlParams = new URLSearchParams(window.location.search);
        const targetAlertId = urlParams.get('openAlertId') || urlParams.get('alertId') || urlParams.get('id');
        if (!targetAlertId) return;

        const targetAlert = items?.find(a => String(a.id) === String(targetAlertId));
        const card = list.querySelector(`[data-alert-id="${targetAlertId}"]`);

        if (card && targetAlert) {
            deepLinkHandled = true;

            // Clean the parameter from the URL so F5 doesn't re-trigger
            const cleanUrl = new URL(window.location.href);
            cleanUrl.searchParams.delete('openAlertId');
            cleanUrl.searchParams.delete('alertId');
            cleanUrl.searchParams.delete('id');
            window.history.replaceState({}, document.title, cleanUrl.toString());

            // Smooth scroll & pulse
            setTimeout(() => {
                card.scrollIntoView({ behavior: 'smooth', block: 'center' });
                card.classList.add('igms-alert-highlight');
                openAlertDetail(targetAlert, card);
            }, 150);
        } else if (!card && filter && filter.value !== '') {
            // If user is filtering (e.g. only Unresolved) and the alert is not on this view,
            // switch filter to "Tất cả" to find it!
            const radioAll = document.getElementById('filter-all');
            if (radioAll) radioAll.checked = true;
            filter.value = '';
            void load(1);
        }
    }

    window.igmsOpenAlertDetail = (alertId) => {
        const card = list.querySelector(`[data-alert-id="${alertId}"]`);
        if (card) {
            card.scrollIntoView({ behavior: 'smooth', block: 'center' });
            card.classList.add('igms-alert-highlight');
            setTimeout(() => card.classList.remove('igms-alert-highlight'), 3000);
        }
    };

    async function load(requestedPage) {
        if (loading) return;
        loading = true;
        filter.disabled = refresh.disabled = previous.disabled = next.disabled = true;
        status.textContent = 'Đang tải cảnh báo…';
        renderSkeleton();
        pagination.hidden = true;

        try {
            const url = new URL(root.dataset.alertsUrl, location.href);
            if (filter.value) url.searchParams.set('acknowledged', filter.value);
            url.searchParams.set('pageSize', '10');

            async function fetchPage(pageNumber) {
                url.searchParams.set('page', pageNumber);
                const response = await fetch(url);
                if (response.redirected || !response.ok) throw new Error('Network error');
                return response.json();
            }

            let result = await fetchPage(requestedPage);
            lastPage = Math.max(1, Math.ceil(result.totalCount / result.pageSize));
            if (!result.items.length && requestedPage > lastPage) {
                requestedPage = lastPage;
                result = await fetchPage(requestedPage);
            }
            page = requestedPage;
            list.replaceChildren();

            if (!result.items.length) {
                renderEmptyState();
            } else {
                for (const alert of result.items) {
                    list.append(renderAlert(alert));
                }
            }

            handleDeepLink(result.items);

            status.textContent = result.totalCount
                ? `${result.totalCount} cảnh báo · Trang ${page} / ${lastPage}`
                : 'Hiện không có cảnh báo nào trong bộ lọc này.';

            updateAlertCounters();

            pagination.hidden = result.totalCount <= result.pageSize;
            previous.disabled = page <= 1;
            next.disabled = page * result.pageSize >= result.totalCount;
        } catch {
            status.textContent = 'Không thể tải cảnh báo. Chọn Làm mới để thử lại.';
            list.replaceChildren();
            const errBox = document.createElement('div');
            errBox.className = 'card rounded-4 border border-danger-subtle p-4 text-center';
            errBox.innerHTML = `
                <i class="bi bi-exclamation-triangle text-danger mb-2" style="font-size: 2rem;"></i>
                <h3 class="h6 fw-bold text-danger mb-1">Mất kết nối máy chủ</h3>
                <p class="text-muted small mb-3">Không thể tải dữ liệu cảnh báo từ hệ thống.</p>
                <div>
                    <button type="button" class="btn igms-btn-primary btn-sm" id="btn-retry-alerts">
                        <i class="bi bi-arrow-clockwise me-1"></i>Thử lại ngay
                    </button>
                </div>
            `;
            list.append(errBox);
            document.getElementById('btn-retry-alerts')?.addEventListener('click', () => load(requestedPage));
        } finally {
            filter.disabled = refresh.disabled = false;
            loading = false;
        }
    }

    async function unreadCount() {
        try {
            const url = new URL(root.dataset.alertsUrl, location.href);
            url.searchParams.set('acknowledged', 'false');
            url.searchParams.set('pageSize', '1');
            const response = await fetch(url);
            return response.ok && !response.redirected ? (await response.json()).totalCount : null;
        } catch {
            return null;
        }
    }

    async function updateAlertCounters() {
        try {
            const unread = await unreadCount();
            if (unread != null) {
                document.querySelectorAll('#alert-counter, .alert-counter-mobile, .sidebar-alert-count, [data-notification-unread-badge]').forEach(counter => {
                    counter.textContent = unread > 99 ? '99+' : unread;
                    counter.style.display = unread > 0 ? '' : 'none';
                });
            }
        } catch {
            // ignore
        }
    }

    // Acknowledge Action via Dialog
    if (confirmBtn) {
        confirmBtn.addEventListener('click', async () => {
            if (!currentSelectedAlert || saving) return;
            saving = true;
            confirmBtn.disabled = true;
            confirmBtn.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span> <span>Đang xử lý…</span>';

            try {
                const url = new URL(root.dataset.acknowledgeUrl, location.href);
                url.searchParams.set('id', currentSelectedAlert.id);
                url.searchParams.set('unresolve', 'false');

                const response = await fetch(url, {
                    method: 'POST',
                    headers: { RequestVerificationToken: token }
                });

                if (response.redirected || !response.ok) throw new Error('Acknowledge failed');

                currentSelectedAlert.isAcknowledged = true;
                if (typeof detailDialog.close === 'function') {
                    detailDialog.close();
                }

                // Optimistically update card in DOM without jitter or full reload
                if (currentSelectedCard) {
                    currentSelectedCard.classList.remove('is-unresolved');
                    currentSelectedCard.classList.add('is-resolved');
                    currentSelectedCard.querySelectorAll('.alert-status-slot').forEach(slot => {
                        slot.innerHTML = getStatusBadge(true);
                    });

                    // If user is currently filtering by "Chưa xử lý", animate fade out and remove card
                    if (filter.value === 'false') {
                        currentSelectedCard.style.transition = 'opacity 0.3s ease, transform 0.3s ease';
                        currentSelectedCard.style.opacity = '0';
                        currentSelectedCard.style.transform = 'translateY(-10px)';
                        setTimeout(() => {
                            currentSelectedCard.remove();
                            if (!list.children.length) {
                                renderEmptyState();
                            }
                        }, 300);
                    }
                }

                if (window.igmsToast) {
                    window.igmsToast('Đã đánh dấu cảnh báo là đã xử lý.', 'success');
                } else if (window.igmsNotify) {
                    window.igmsNotify('Đã đánh dấu cảnh báo là đã xử lý.');
                }

                updateAlertCounters();
            } catch {
                if (window.igmsToast) {
                    window.igmsToast('Không thể xác nhận cảnh báo. Vui lòng thử lại.', 'danger');
                } else if (window.igmsNotify) {
                    window.igmsNotify('Không thể xác nhận cảnh báo. Vui lòng thử lại.', true);
                }
                confirmBtn.disabled = false;
                confirmBtn.innerHTML = '<i class="bi bi-check2-circle fs-6"></i> <span>Xác nhận đã xử lý</span>';
            } finally {
                saving = false;
            }
        });
    }

    // Backdrop click & Close Buttons for Dialog
    if (detailDialog) {
        detailDialog.querySelectorAll('[data-close-dialog]').forEach(btn => {
            btn.addEventListener('click', () => detailDialog.close());
        });

        detailDialog.addEventListener('click', (event) => {
            const rect = detailDialog.getBoundingClientRect();
            const isInDialog = (
                rect.top <= event.clientY &&
                event.clientY <= rect.top + rect.height &&
                rect.left <= event.clientX &&
                event.clientX <= rect.left + rect.width
            );
            if (!isInDialog) {
                detailDialog.close();
            }
        });

        detailDialog.addEventListener('cancel', event => {
            if (saving) event.preventDefault();
        });
    }

    // Filter and Pagination Event Listeners
    if (filter) {
        filter.addEventListener('change', () => load(1));
    }

    document.querySelectorAll('input[name="alerts-filter-tab"]').forEach(radio => {
        radio.addEventListener('change', event => {
            if (filter) filter.value = event.target.value;
            load(1);
        });
    });

    if (refresh) refresh.addEventListener('click', () => load(page));
    if (previous) previous.addEventListener('click', () => load(page - 1));
    if (next) next.addEventListener('click', () => load(page + 1));

    // Initial load
    void load(1);
})();
