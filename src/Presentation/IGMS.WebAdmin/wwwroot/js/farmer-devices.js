(() => {
    const root = document.getElementById('farmer-devices');
    if (!root) return;

    // Streamline / Ensure Single-Row Contextual Action Bar
    const controlCard = root.querySelector('.card');
    if (controlCard) {
        const oldH1 = controlCard.querySelector('h1');
        if (oldH1) {
            const reloadBtn = document.getElementById('reload-devices');
            const emergencyBtn = document.getElementById('emergency-irrigation');
            const manualSwitch = document.getElementById('manual-irrigation');

            controlCard.className = 'card contextual-bar mb-3';
            controlCard.innerHTML = '';

            const bar = document.createElement('div');
            bar.className = 'contextual-bar-inner';

            const left = document.createElement('div');
            left.className = 'contextual-bar-left';

            const switchDiv = document.createElement('div');
            switchDiv.className = 'form-check form-switch mb-0 d-flex align-items-center gap-2';
            if (manualSwitch) {
                manualSwitch.className = 'form-check-input igms-switch-primary';
                manualSwitch.style.cssText = 'cursor: pointer; width: 2.4rem; height: 1.25rem;';
                switchDiv.appendChild(manualSwitch);
            }
            const switchLabel = document.createElement('label');
            switchLabel.className = 'form-check-label fw-semibold text-dark user-select-none mb-0';
            switchLabel.htmlFor = 'manual-irrigation';
            switchLabel.style.cursor = 'pointer';
            switchLabel.textContent = 'Cho phép bật tưới thủ công';
            switchDiv.appendChild(switchLabel);
            left.appendChild(switchDiv);

            const onlineBadge = document.createElement('span');
            onlineBadge.id = 'devices-online-badge';
            onlineBadge.className = 'devices-status-pill badge rounded-pill small d-inline-flex align-items-center';
            onlineBadge.innerHTML = '<span class="device-online-dot" aria-hidden="true"></span><span id="devices-count-text">1 thiết bị trực tuyến</span>';
            left.appendChild(onlineBadge);

            const right = document.createElement('div');
            right.className = 'contextual-bar-right';

            if (emergencyBtn) {
                emergencyBtn.className = 'btn btn-outline-danger btn-sm px-3 py-1.5 rounded-pill fw-semibold d-inline-flex align-items-center gap-1.5';
                emergencyBtn.innerHTML = '<i class="bi bi-slash-circle-fill"></i> <span>Gửi lệnh tắt khẩn cấp</span>';
                right.appendChild(emergencyBtn);
            }

            if (reloadBtn) {
                reloadBtn.className = 'btn igms-btn-secondary btn-sm px-3 py-1.5 rounded-pill fw-semibold d-inline-flex align-items-center gap-1.5';
                reloadBtn.innerHTML = '<i class="bi bi-arrow-clockwise"></i> <span>Làm mới</span>';
                right.appendChild(reloadBtn);
            }

            bar.appendChild(left);
            bar.appendChild(right);
            controlCard.appendChild(bar);
        }
    }

    const status = document.getElementById('devices-status');
    if (status) {
        status.classList.add('visually-hidden');
    }

    const grid = document.getElementById('devices-grid');
    const refresh = document.getElementById('reload-devices');
    const manual = document.getElementById('manual-irrigation');
    const emergency = document.getElementById('emergency-irrigation');
    const confirmation = document.getElementById('emergency-irrigation-dialog');
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    let controls = [];
    let busy = false;

    function supportsIrrigation(deviceType) {
        const type = (deviceType || '').trim().toLowerCase();
        return ['actuator', 'irrigation', 'pump', 'watering'].some(kind => type.includes(kind));
    }

    function remaining(control) {
        return Math.max(0, Math.ceil((control.deadline - Date.now()) / 1000));
    }

    function formatTime(iso) {
        if (!iso) return 'Chưa có số đo mới';
        try {
            const d = new Date(iso);
            if (isNaN(d.getTime())) return 'Chưa có số đo mới';
            return d.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit', second: '2-digit' }) + ' ' +
                   d.toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' });
        } catch {
            return 'Chưa có số đo mới';
        }
    }

    function formatDurationLabel(seconds) {
        if (!seconds || seconds <= 0) return '10 phút (600s)';
        if (seconds < 60) return `${seconds} giây`;
        const min = Math.floor(seconds / 60);
        const sec = seconds % 60;
        if (sec === 0) return `${min} phút (${seconds}s)`;
        return `${min}p ${sec}s (${seconds}s)`;
    }

    function formatShortDuration(seconds) {
        if (!seconds || seconds <= 0) return '10p';
        if (seconds < 60) return `${seconds}s`;
        const min = Math.floor(seconds / 60);
        const sec = seconds % 60;
        if (sec === 0) return `${min}p`;
        return `${min}p${sec}s`;
    }

    function getSoilAssessment(val) {
        if (val == null) return { text: 'Chưa có dữ liệu', cls: 'bg-secondary-subtle text-secondary' };
        if (val < 50) return { text: 'Cực thấp (< 50%)', cls: 'bg-danger-subtle text-danger' };
        if (val < 65) return { text: 'Hơi khô (50-65%)', cls: 'bg-warning-subtle text-warning-emphasis' };
        if (val <= 85) return { text: 'Lý tưởng (65-85%)', cls: 'bg-success-subtle text-success' };
        return { text: 'Quá ẩm (> 85%)', cls: 'bg-info-subtle text-info-emphasis' };
    }

    function getTempAssessment(val) {
        if (val == null) return { text: 'Chưa có dữ liệu', cls: 'bg-secondary-subtle text-secondary' };
        if (val < 15) return { text: 'Lạnh (< 15°C)', cls: 'bg-info-subtle text-info-emphasis' };
        if (val <= 28) return { text: 'Lý tưởng (15-28°C)', cls: 'bg-success-subtle text-success' };
        if (val <= 32) return { text: 'Hơi cao (28-32°C)', cls: 'bg-warning-subtle text-warning-emphasis' };
        return { text: 'Cực nóng (> 32°C)', cls: 'bg-danger-subtle text-danger' };
    }

    function syncDuration(control, numVal, unitVal) {
        let num = parseInt(numVal, 10);
        let unit = unitVal === 'sec' ? 'sec' : 'min';

        if (unit === 'min') {
            if (isNaN(num) || num < 1) num = 1;
            if (num > 45) num = 45; // Max 45 mins = 2700s
            control.durationInput.max = 45;
            control.durationInput.min = 1;
            control.selectedDuration = num * 60;
        } else {
            if (isNaN(num) || num < 5) num = 5;
            if (num > 2700) num = 2700;
            control.durationInput.max = 2700;
            control.durationInput.min = 5;
            control.selectedDuration = num;
        }

        control.durationInput.value = num;
        control.durationUnitSelect.value = unit;
        control.totalDuration = control.selectedDuration;

        // Update summary badge
        if (control.durationSummaryBadge) {
            control.durationSummaryBadge.textContent = formatDurationLabel(control.selectedDuration);
        }

        // Update preset button active state
        if (control.durationPresets) {
            control.durationPresets.forEach(btn => {
                const pVal = parseInt(btn.dataset.val, 10);
                const pUnit = btn.dataset.unit;
                const pSec = pUnit === 'min' ? pVal * 60 : pVal;
                if (pSec === control.selectedDuration) {
                    btn.classList.add('active');
                } else {
                    btn.classList.remove('active');
                }
            });
        }

        // Update on-button label if idle
        const seconds = remaining(control);
        if (seconds <= 0 && control.on) {
            const shortDur = formatShortDuration(control.selectedDuration);
            const icon = manual && manual.checked ? '<i class="bi bi-droplet-fill" aria-hidden="true"></i>' : '<i class="bi bi-droplet" aria-hidden="true"></i>';
            control.on.innerHTML = `${icon}<span>Bật tưới (${shortDur})</span>`;
        }
    }

    function updateControls() {
        if (refresh) refresh.disabled = busy;
        if (manual) manual.disabled = busy;
        if (emergency) emergency.disabled = busy || !controls.some(control => control.active && remaining(control) > 0);

        for (const control of controls) {
            const seconds = remaining(control);
            const isIrrigating = seconds > 0;

            // Handle transition from irrigating to stopped
            if (control.wasIrrigating && !isIrrigating) {
                control.wasIrrigating = false;
                void load();
                return;
            }
            if (isIrrigating) {
                control.wasIrrigating = true;
            }

            // Duration controls disabled when irrigating or busy
            if (control.durationPresets) {
                control.durationPresets.forEach(btn => {
                    btn.disabled = busy || isIrrigating;
                });
            }
            if (control.durationInput) control.durationInput.disabled = busy || isIrrigating;
            if (control.durationUnitSelect) control.durationUnitSelect.disabled = busy || isIrrigating;

            if (control.active) {
                if (isIrrigating) {
                    const min = Math.floor(seconds / 60);
                    const sec = String(seconds % 60).padStart(2, '0');

                    if (control.progressContainer) {
                        control.progressContainer.style.display = '';
                        control.countdownVal.textContent = `${min}:${sec}`;
                        const totalDur = control.totalDuration || 600;
                        const pct = Math.min(100, Math.max(1, Math.round((seconds / totalDur) * 100)));
                        control.progressBar.style.width = `${pct}%`;
                    }

                    if (control.valveBadge) {
                        control.valveBadge.className = 'valve-status-badge badge bg-success-subtle text-success border border-success-subtle px-2.5 py-1 rounded-pill small fw-semibold';
                        control.valveBadge.innerHTML = '<span class="topbar-status-dot pulse-online me-1"></span> ĐANG TƯỚI';
                    }

                    // Button states when IRRIGATING:
                    control.on.disabled = true;
                    control.on.className = 'btn btn-secondary opacity-50 flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1';
                    control.on.innerHTML = '<span class="spinner-grow spinner-grow-sm text-white" role="status" aria-hidden="true"></span><span>Đang tưới sương…</span>';

                    control.off.disabled = busy;
                    control.off.className = 'btn btn-danger flex-fill py-2.5 fw-bold shadow-sm d-inline-flex align-items-center justify-content-center gap-1';
                    control.off.innerHTML = '<i class="bi bi-x-octagon-fill" aria-hidden="true"></i><span>Dừng tưới ngay</span>';
                } else {
                    if (control.progressContainer) {
                        control.progressContainer.style.display = 'none';
                    }

                    if (control.valveBadge) {
                        control.valveBadge.className = 'valve-status-badge badge bg-secondary-subtle text-secondary border border-secondary-subtle px-2.5 py-1 rounded-pill small fw-semibold';
                        control.valveBadge.innerHTML = '<i class="bi bi-dash-circle me-1"></i> ĐANG TẮT';
                    }

                    const shortDur = formatShortDuration(control.selectedDuration);

                    if (manual && manual.checked) {
                        control.on.disabled = busy;
                        control.on.className = 'btn btn-success flex-fill py-2.5 fw-bold shadow-sm d-inline-flex align-items-center justify-content-center gap-1';
                        control.on.innerHTML = `<i class="bi bi-droplet-fill" aria-hidden="true"></i><span>Bật tưới (${shortDur})</span>`;

                        control.off.disabled = true;
                        control.off.className = 'btn btn-outline-secondary opacity-40 flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1';
                        control.off.innerHTML = '<i class="bi bi-slash-circle" aria-hidden="true"></i><span>Tắt tưới</span>';
                    } else {
                        control.on.disabled = true;
                        control.on.className = 'btn btn-outline-secondary opacity-40 flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1';
                        control.on.innerHTML = `<i class="bi bi-droplet" aria-hidden="true"></i><span>Bật tưới (${shortDur})</span>`;

                        control.off.disabled = true;
                        control.off.className = 'btn btn-outline-secondary opacity-40 flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1';
                        control.off.innerHTML = '<i class="bi bi-slash-circle" aria-hidden="true"></i><span>Tắt tưới</span>';
                    }
                }
            } else {
                control.on.disabled = true;
                control.on.className = 'btn btn-outline-secondary opacity-40 flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1';
                control.off.disabled = true;
                control.off.className = 'btn btn-outline-secondary opacity-40 flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1';
                if (control.valveBadge) {
                    control.valveBadge.className = 'valve-status-badge badge bg-danger-subtle text-danger border border-danger-subtle px-2.5 py-1 rounded-pill small';
                    control.valveBadge.textContent = 'Mất kết nối';
                }
            }
        }
    }

    async function sendCommand(deviceCode, action, durationSec) {
        const response = await fetch(root.dataset.commandUrl, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', RequestVerificationToken: token },
            body: JSON.stringify({
                deviceId: deviceCode,
                relayId: 1,
                action,
                durationSec: action === 'ON' ? (durationSec || 600) : 1
            })
        });
        if (response.redirected || !response.ok) {
            let msg = 'Không thể gửi lệnh điều khiển.';
            try {
                const errData = await response.json();
                if (errData?.message) msg = errData.message;
            } catch { }
            if (response.status === 409) msg = 'Thiết bị đang có lệnh chờ xử lý.';
            throw new Error(msg);
        }
    }

    function renderSkeleton() {
        grid.replaceChildren();
        const col = document.createElement('div');
        col.className = 'col-12';
        col.innerHTML = `
            <div class="farmer-device-card card rounded-4 border p-4 skeleton-card shadow-sm">
                <div class="row g-4 align-items-center">
                    <div class="col-12 col-lg-6 border-end-lg pe-lg-4">
                        <div class="d-flex justify-content-between align-items-start mb-3">
                            <div class="skeleton skeleton-title" style="width: 45%;"></div>
                            <div class="skeleton" style="width: 5rem; height: 1.5rem; border-radius: 1rem;"></div>
                        </div>
                        <div class="skeleton skeleton-text mb-4" style="width: 60%;"></div>
                        <div class="row g-3">
                            <div class="col-6"><div class="skeleton" style="height: 5.5rem; width: 100%; border-radius: 0.85rem;"></div></div>
                            <div class="col-6"><div class="skeleton" style="height: 5.5rem; width: 100%; border-radius: 0.85rem;"></div></div>
                        </div>
                    </div>
                    <div class="col-12 col-lg-6 ps-lg-4">
                        <div class="skeleton skeleton-title mb-3" style="width: 40%;"></div>
                        <div class="skeleton mb-3" style="height: 2.2rem; width: 100%; border-radius: 0.5rem;"></div>
                        <div class="d-flex gap-2">
                            <div class="skeleton skeleton-btn flex-fill" style="height: 2.75rem;"></div>
                            <div class="skeleton skeleton-btn flex-fill" style="height: 2.75rem;"></div>
                        </div>
                    </div>
                </div>
            </div>
        `;
        grid.append(col);
    }

    function renderDevice(device, totalDevices) {
        const column = document.createElement('div');
        column.className = totalDevices === 1 ? 'col-12' : (totalDevices === 2 ? 'col-12 col-xl-6' : 'col-12 col-md-6 col-xl-4');

        const card = document.createElement('article');
        card.className = 'farmer-device-card card rounded-4 border h-100 p-3 p-md-4 shadow-sm transition-all bg-white';

        const canIrrigate = supportsIrrigation(device.deviceType);
        const isCurrentlyIrrigating = canIrrigate && device.isIrrigating && device.remainingDurationSec > 0;
        const active = device.status === 'Active';

        const soilMoistureFormatted = device.soilMoisture == null ? '—' : Number(device.soilMoisture).toFixed(1);
        const airTempFormatted = device.airTemperature == null ? '—' : Number(device.airTemperature).toFixed(1);
        const airHumidityFormatted = device.airHumidity == null ? '—' : `${Number(device.airHumidity).toFixed(1)}%`;
        const lightLuxFormatted = device.lightLux == null ? '—' : `${Number(device.lightLux).toLocaleString()} lx`;
        const batteryFormatted = device.batteryPct == null ? '—' : `${device.batteryPct}%`;

        const soilAssessment = getSoilAssessment(device.soilMoisture);
        const tempAssessment = getTempAssessment(device.airTemperature);

        card.innerHTML = `
            <div class="row g-4 align-items-center">
                <!-- CỘT TRÁI: Dữ liệu cảm biến thời gian thực & Thông tin trạm -->
                <div class="col-12 ${canIrrigate ? 'col-lg-6 border-end-lg pe-lg-4' : ''}">
                    <div class="d-flex align-items-center justify-content-between flex-wrap gap-2 mb-2">
                        <div class="d-flex align-items-center gap-2.5">
                            <div class="bg-success-subtle text-success rounded-3 d-flex align-items-center justify-content-center" style="width: 42px; height: 42px;">
                                <i class="bi bi-cpu-fill fs-5"></i>
                            </div>
                            <div>
                                <h2 class="h6 fw-bold mb-0 text-dark text-break">${device.deviceCode}</h2>
                                <small class="text-muted fw-medium">${device.deviceType || 'Trạm Cảm biến & Van'}</small>
                            </div>
                        </div>
                        <span class="badge ${active ? 'bg-success-subtle text-success border border-success-subtle' : 'bg-danger-subtle text-danger border border-danger-subtle'} rounded-pill px-2.5 py-1 small">
                            ${active ? '<span class="topbar-status-dot pulse-online me-1"></span> Trực tuyến' : '<span class="topbar-status-dot bg-danger me-1"></span> Mất kết nối'}
                        </span>
                    </div>

                    <p class="text-muted small mb-3">
                        <i class="bi bi-clock-history me-1" aria-hidden="true"></i>
                        <span>${device.lastReadingAt ? 'Đo lúc ' + formatTime(device.lastReadingAt) : 'Chưa có số đo mới'}</span>
                    </p>

                    <!-- 2 Thẻ Bento chỉ số cảm biến to rõ -->
                    <div class="row g-3">
                        <div class="col-6">
                            <div class="device-metric-box h-100">
                                <div class="d-flex align-items-center justify-content-between mb-1">
                                    <span class="small text-muted fw-medium">
                                        <i class="bi bi-moisture text-primary me-1" aria-hidden="true"></i>Độ ẩm đất
                                    </span>
                                </div>
                                <div class="d-flex align-items-baseline gap-1 my-1">
                                    <span class="fs-2 fw-bold text-dark">${soilMoistureFormatted}</span>
                                    <span class="text-muted fw-semibold small">%</span>
                                </div>
                                <span class="badge ${soilAssessment.cls} rounded-pill px-2 py-0.5" style="font-size: 0.72rem;">
                                    ${soilAssessment.text}
                                </span>
                            </div>
                        </div>
                        <div class="col-6">
                            <div class="device-metric-box h-100">
                                <div class="d-flex align-items-center justify-content-between mb-1">
                                    <span class="small text-muted fw-medium">
                                        <i class="bi bi-thermometer-half text-warning me-1" aria-hidden="true"></i>Nhiệt độ
                                    </span>
                                </div>
                                <div class="d-flex align-items-baseline gap-1 my-1">
                                    <span class="fs-2 fw-bold text-dark">${airTempFormatted}</span>
                                    <span class="text-muted fw-semibold small">°C</span>
                                </div>
                                <span class="badge ${tempAssessment.cls} rounded-pill px-2 py-0.5" style="font-size: 0.72rem;">
                                    ${tempAssessment.text}
                                </span>
                            </div>
                        </div>
                    </div>
                    ${!canIrrigate ? `
                    <div class="row g-3 mt-0">
                        <div class="col-6 col-md-4"><div class="device-metric-box h-100"><span class="small text-muted fw-medium"><i class="bi bi-cloud-meatball text-info me-1" aria-hidden="true"></i>Độ ẩm không khí</span><div class="fs-5 fw-bold text-dark mt-1">${airHumidityFormatted}</div></div></div>
                        <div class="col-6 col-md-4"><div class="device-metric-box h-100"><span class="small text-muted fw-medium"><i class="bi bi-brightness-high text-warning me-1" aria-hidden="true"></i>Ánh sáng</span><div class="fs-5 fw-bold text-dark mt-1">${lightLuxFormatted}</div></div></div>
                        <div class="col-6 col-md-4"><div class="device-metric-box h-100"><span class="small text-muted fw-medium"><i class="bi bi-battery-half text-success me-1" aria-hidden="true"></i>Pin</span><div class="fs-5 fw-bold text-dark mt-1">${batteryFormatted}</div></div></div>
                    </div>` : ''}
                </div>

                ${canIrrigate ? `<!-- CỘT PHẢI: Điều khiển van tưới & Tiến trình -->
                <div class="col-12 col-lg-6 ps-lg-4">
                    <div class="d-flex align-items-center justify-content-between mb-3">
                        <div>
                            <span class="fw-bold text-dark d-block">Van tưới sương · Relay 1</span>
                            <small class="text-muted">Khu vực điều khiển tưới phun</small>
                        </div>
                        <span class="valve-status-badge badge rounded-pill px-2.5 py-1 small fw-semibold"></span>
                    </div>

                    <!-- Bộ chọn mốc nhanh & Tự nhập thời lượng tưới linh hoạt -->
                    <div class="mb-3">
                        <div class="d-flex align-items-center justify-content-between mb-1.5">
                            <label class="form-label text-muted small fw-semibold mb-0 d-flex align-items-center gap-1">
                                <i class="bi bi-stopwatch"></i> Thời lượng tưới:
                            </label>
                            <span class="duration-summary-badge badge bg-success-subtle text-success border border-success-subtle font-monospace small fw-semibold px-2 py-0.5">10 phút (600s)</span>
                        </div>

                        <!-- Mốc nhanh (Quick presets) -->
                        <div class="btn-group duration-pill-group w-100 mb-2" role="group" aria-label="Mốc nhanh thời lượng">
                            <button type="button" class="btn btn-outline-secondary duration-preset" data-val="30" data-unit="sec">30 giây</button>
                            <button type="button" class="btn btn-outline-secondary duration-preset" data-val="5" data-unit="min">5 phút</button>
                            <button type="button" class="btn btn-outline-secondary duration-preset active" data-val="10" data-unit="min">10 phút</button>
                            <button type="button" class="btn btn-outline-secondary duration-preset" data-val="15" data-unit="min">15 phút</button>
                        </div>

                        <!-- Ô tùy chỉnh: số lượng + đơn vị (Phút / Giây) -->
                        <div class="input-group input-group-sm duration-custom-group">
                            <span class="input-group-text bg-light text-muted border-end-0">
                                <i class="bi bi-sliders2"></i><span class="ms-1.5 d-none d-sm-inline">Tùy chỉnh:</span>
                            </span>
                            <input type="number" class="form-control text-center fw-bold text-dark duration-input" value="10" min="1" max="45" step="1" placeholder="Nhập..." aria-label="Thời lượng tưới tùy chỉnh">
                            <select class="form-select duration-unit-select fw-semibold text-secondary" style="max-width: 100px;">
                                <option value="min" selected>Phút</option>
                                <option value="sec">Giây</option>
                            </select>
                        </div>
                    </div>

                    <!-- Tiến trình tưới (Countdown) - CHỈ 1 dòng đếm ngược duy nhất trên progress bar -->
                    <div class="irrigation-progress-container mb-3" style="display: none;">
                        <div class="d-flex justify-content-between align-items-center mb-1.5">
                            <span class="small fw-semibold text-success d-inline-flex align-items-center gap-1">
                                <i class="bi bi-droplet-half" aria-hidden="true"></i> Đang tưới sương · Thời gian còn lại:
                            </span>
                            <span class="countdown-val fs-5 font-monospace fw-bold text-success">--:--</span>
                        </div>
                        <div class="progress rounded-pill bg-success-subtle overflow-hidden" style="height: 8px;">
                            <div class="progress-bar progress-bar-striped progress-bar-animated bg-success" role="progressbar" style="width: 100%;"></div>
                        </div>
                    </div>

                    <!-- Cụm nút hành động Bật / Tắt tưới -->
                    <div class="d-flex gap-2 pt-1">
                        <button type="button" class="btn-turn-on btn flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1">
                            <i class="bi bi-droplet-fill" aria-hidden="true"></i><span>Bật tưới (10p)</span>
                        </button>
                        <button type="button" class="btn-turn-off btn flex-fill py-2.5 d-inline-flex align-items-center justify-content-center gap-1">
                            <i class="bi bi-slash-circle" aria-hidden="true"></i><span>Tắt tưới</span>
                        </button>
                    </div>
                </div>` : ''}
            </div>
        `;

        if (!canIrrigate) {
            column.append(card);
            return column;
        }

        const valveBadge = card.querySelector('.valve-status-badge');
        const progressContainer = card.querySelector('.irrigation-progress-container');
        const countdownVal = card.querySelector('.countdown-val');
        const progressBar = card.querySelector('.progress-bar');
        const btnOn = card.querySelector('.btn-turn-on');
        const btnOff = card.querySelector('.btn-turn-off');
        const durationPresets = card.querySelectorAll('.duration-preset');
        const durationInput = card.querySelector('.duration-input');
        const durationUnitSelect = card.querySelector('.duration-unit-select');
        const durationSummaryBadge = card.querySelector('.duration-summary-badge');

        const initialDeadline = isCurrentlyIrrigating ? Date.now() + device.remainingDurationSec * 1000 : 0;
        const initialTotalDuration = isCurrentlyIrrigating ? Math.max(device.remainingDurationSec, 600) : 600;

        const control = {
            code: device.deviceCode,
            active,
            wasIrrigating: isCurrentlyIrrigating,
            selectedDuration: 600,
            totalDuration: initialTotalDuration,
            deadline: initialDeadline,
            valveBadge,
            progressContainer,
            countdownVal,
            progressBar,
            durationPresets,
            durationInput,
            durationUnitSelect,
            durationSummaryBadge,
            on: btnOn,
            off: btnOff
        };

        // Wire preset buttons (30s, 5p, 10p, 15p)
        durationPresets.forEach(btn => {
            btn.addEventListener('click', () => {
                if (busy || remaining(control) > 0) return;
                const val = btn.dataset.val;
                const unit = btn.dataset.unit;
                syncDuration(control, val, unit);
            });
        });

        // Wire custom number input
        durationInput.addEventListener('input', () => {
            if (busy || remaining(control) > 0) return;
            syncDuration(control, durationInput.value, durationUnitSelect.value);
        });

        // Wire unit select with smart conversion
        durationUnitSelect.addEventListener('change', (e) => {
            if (busy || remaining(control) > 0) return;
            const newUnit = e.target.value;
            const curSec = control.selectedDuration || 600;
            if (newUnit === 'sec') {
                syncDuration(control, curSec, 'sec');
            } else {
                const minVal = Math.max(1, Math.round(curSec / 60));
                syncDuration(control, minVal, 'min');
            }
        });

        // Initial duration sync
        syncDuration(control, 10, 'min');

        // Bật tưới button event
        btnOn.addEventListener('click', async () => {
            if (busy || btnOn.disabled) return;
            busy = true;
            updateControls();
            btnOn.innerHTML = `<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span><span>Đang gửi…</span>`;

            try {
                const duration = control.selectedDuration || 600;
                await sendCommand(device.deviceCode, 'ON', duration);
                control.deadline = Date.now() + duration * 1000;
                control.totalDuration = duration;
                control.wasIrrigating = true;

                if (window.igmsToast) {
                    window.igmsToast(`✓ Đã kích hoạt van tưới ${device.deviceCode} thành công (${formatDurationLabel(duration)})`, 'success', 3500);
                }

                await load();
            } catch (error) {
                if (window.igmsToast) {
                    window.igmsToast(error.message || 'Không thể gửi lệnh điều khiển.', 'danger', 4000);
                }
            } finally {
                busy = false;
                updateControls();
            }
        });

        // Tắt tưới button event
        btnOff.addEventListener('click', async () => {
            if (busy || btnOff.disabled) return;
            busy = true;
            updateControls();
            btnOff.innerHTML = `<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span><span>Đang ngắt…</span>`;

            try {
                await sendCommand(device.deviceCode, 'OFF', 1);
                control.deadline = 0;
                control.wasIrrigating = false;

                if (window.igmsToast) {
                    window.igmsToast(`✓ Đã ngắt van tưới ${device.deviceCode} an toàn`, 'info', 3500);
                }

                await load();
            } catch (error) {
                if (window.igmsToast) {
                    window.igmsToast(error.message || 'Không thể gửi lệnh điều khiển.', 'danger', 4000);
                }
            } finally {
                busy = false;
                updateControls();
            }
        });

        column.append(card);
        controls.push(control);
        return column;
    }

    async function load() {
        controls = [];
        updateControls();
        status.innerHTML = `<i class="bi bi-arrow-repeat me-1" aria-hidden="true"></i>Đang tải dữ liệu thiết bị…`;
        renderSkeleton();

        try {
            const response = await fetch(root.dataset.devicesUrl);
            if (response.redirected || !response.ok) throw new Error();
            const data = await response.json();

            const hasIrrigationDevice = (data.devices || []).some(device => supportsIrrigation(device.deviceType));
            manual?.closest('.form-check')?.classList.toggle('d-none', !hasIrrigationDevice);
            emergency?.classList.toggle('d-none', !hasIrrigationDevice);

            grid.replaceChildren();
            if (!data.devices || data.devices.length === 0) {
                const empty = document.createElement('div');
                empty.className = 'col-12';
                empty.innerHTML = `
                    <div class="igms-empty-state shadow-sm">
                        <i class="bi bi-cpu igms-empty-icon d-block" aria-hidden="true"></i>
                        <h3 class="h5 fw-bold text-dark mb-1">Vườn này chưa có thiết bị IoT nào</h3>
                        <p class="text-muted small mb-0">Các node cảm biến ESP32 sau khi đăng ký và kích hoạt sẽ xuất hiện tại đây.</p>
                    </div>
                `;
                grid.append(empty);
                status.textContent = 'Vườn này chưa có thiết bị.';
                const countBadge = document.getElementById('devices-count-text');
                if (countBadge) countBadge.textContent = '0 thiết bị';
            } else {
                for (const device of data.devices) {
                    grid.append(renderDevice(device, data.devices.length));
                }
                status.innerHTML = `<i class="bi bi-check2-circle text-success me-1" aria-hidden="true"></i><span>Đã tải ${data.devices.length} thiết bị trong vườn.</span>`;
                const countBadge = document.getElementById('devices-count-text');
                if (countBadge) countBadge.textContent = `${data.devices.length} thiết bị trực tuyến`;
            }
        } catch {
            grid.replaceChildren();
            const errorBox = document.createElement('div');
            errorBox.className = 'col-12';
            errorBox.innerHTML = `
                <div class="igms-empty-state shadow-sm border-danger-subtle">
                    <i class="bi bi-wifi-off igms-empty-icon text-danger d-block" aria-hidden="true"></i>
                    <h3 class="h5 fw-bold text-danger mb-1">Không thể tải danh sách thiết bị</h3>
                    <p class="text-muted small mb-3">Kết nối đến WebApi gián đoạn. Vui lòng kiểm tra lại dịch vụ hoặc thử lại.</p>
                    <button type="button" class="btn igms-btn-primary" id="retry-load-devices">
                        <i class="bi bi-arrow-clockwise me-1" aria-hidden="true"></i>Thử lại ngay
                    </button>
                </div>
            `;
            errorBox.querySelector('#retry-load-devices')?.addEventListener('click', refreshDevices);
            grid.append(errorBox);
            status.textContent = 'Lỗi kết nối. Không thể tải thiết bị.';
        }
    }

    async function refreshDevices() {
        if (busy) return;
        busy = true;
        await load();
        busy = false;
        updateControls();
    }

    if (manual) {
        manual.addEventListener('change', updateControls);
    }

    if (emergency) {
        emergency.addEventListener('click', () => {
            if (confirmation) confirmation.showModal();
        });
    }

    const confirmEmergencyBtn = document.getElementById('confirm-emergency-irrigation');
    if (confirmEmergencyBtn) {
        confirmEmergencyBtn.addEventListener('click', async () => {
            if (busy) return;
            const targets = controls.filter(control => control.active && remaining(control) > 0);
            if (confirmation) confirmation.close();
            if (!targets.length) return;
            busy = true;
            updateControls();
            const results = await Promise.allSettled(targets.map(control => sendCommand(control.code, 'OFF', 1)));
            const failed = targets.filter((_, index) => results[index].status === 'rejected').map(control => control.code);
            const sent = targets.length - failed.length;

            const message = `Đã gửi lệnh tắt khẩn cấp tới ${sent}/${targets.length} thiết bị.` +
                (sent ? ' Đang dừng toàn bộ van tưới.' : '') +
                (failed.length ? ' Gửi thất bại: ' + failed.join(', ') + '.' : '');
            if (window.igmsToast) {
                window.igmsToast(message, failed.length > 0 ? 'danger' : 'success', 4000);
            }

            await load();
            busy = false;
            updateControls();
        });
    }

    if (refresh) {
        refresh.addEventListener('click', refreshDevices);
    }

    setInterval(updateControls, 1000);

    // Auto sync telemetry every 20 seconds if idle
    setInterval(() => {
        if (!busy && !controls.some(c => c.active && remaining(c) > 0)) {
            load();
        }
    }, 20000);

    void refreshDevices();
})();
