// IGMS Global Scripts & Choices.js Global Auto-Enhancer

(() => {
    if (window.__igmsSelectEnhancerLoaded) return;
    window.__igmsSelectEnhancerLoaded = true;

    const SELECTOR = 'select:not([data-native-select="true"]):not(.choices__input)';
    const pendingOptionSync = new Set();
    const pendingDomRoots = new Set();
    let mutationScheduled = false;

    function shouldSkipSelect(el) {
        if (!(el instanceof HTMLSelectElement) || !el.isConnected) return true;
        if (el.dataset.nativeSelect === 'true') return true;
        if (el.closest('template, [data-user-role-picker], [data-garden-picker]')) return true;
        const isChoicesOwned = Boolean(el._igmsChoices || el._choices || el.choicesInstance || el.closest('.choices'));
        if (!isChoicesOwned) {
            if (el.classList.contains('choices__input')) return true;
            if (el.closest('[hidden]')) return true;
            // Backing hidden selects (e.g. User/_CreateForm, _EditForm controlled by user-garden-picker.js)
            if (el.classList.contains('d-none') || el.getAttribute('aria-hidden') === 'true') return true;
        } else {
            const outer = el.closest('.choices');
            if (outer && outer.closest('[hidden], template')) return true;
        }
        return false;
    }

    function markManagedOptions(el) {
        for (let i = 0; i < el.options.length; i++) {
            el.options[i]._igmsByChoices = true;
        }
    }

    function syncDisabledState(el, instance) {
        const inst = instance || el?._igmsChoices || el?._choices;
        if (!inst) return;
        const container = inst.containerOuter?.element;
        const isDisabledUi = container ? container.classList.contains('is-disabled') : false;
        if (Boolean(el.disabled) !== isDisabledUi) {
            el._igmsSyncing = true;
            try {
                if (el.disabled && typeof inst.disable === 'function') inst.disable();
                else if (!el.disabled && typeof inst.enable === 'function') inst.enable();
            } finally {
                el._igmsSyncing = false;
            }
        }
    }

    function bindDialogOverflowGuard(el, instance) {
        if (el.dataset.igmsDialogGuardBound === '1') return;
        el.dataset.igmsDialogGuardBound = '1';

        el.addEventListener('showDropdown', () => {
            const dialog = el.closest('dialog.igms-dialog');
            if (!dialog) return;
            if (dialog.scrollHeight <= dialog.clientHeight + 2) {
                dialog._igmsPrevOverflow = dialog.style.overflow;
                dialog.style.overflow = 'visible';
            }
            const dropdown = instance?.dropdown?.element || el.closest('.choices')?.querySelector('.choices__list--dropdown');
            const rect = el.closest('.choices')?.getBoundingClientRect();
            const dRect = dialog.getBoundingClientRect();
            if (dropdown && rect && dialog.scrollHeight > dialog.clientHeight + 2) {
                const spaceBelow = dRect.bottom - rect.bottom;
                const spaceAbove = rect.top - dRect.top;
                if (spaceBelow < 200 && spaceAbove > spaceBelow) {
                    el.closest('.choices')?.classList.add('is-flipped');
                }
            }
        });

        el.addEventListener('hideDropdown', () => {
            const dialog = el.closest('dialog.igms-dialog');
            if (!dialog) return;
            if (Object.prototype.hasOwnProperty.call(dialog, '_igmsPrevOverflow')) {
                dialog.style.overflow = dialog._igmsPrevOverflow || '';
                delete dialog._igmsPrevOverflow;
            }
        });
    }

    function enhanceSingleSelect(el) {
        if (shouldSkipSelect(el) || typeof Choices === 'undefined') return;

        // Already enhanced by a page-specific controller or us: only sync disabled/options cleanly.
        if (el.classList.contains('choices-initialized') || el._igmsChoices || el._choices || el.choicesInstance || el.closest('.choices')) {
            if (el._igmsChoices && el._igmsChoices === el._choices) {
                syncDisabledState(el, el._igmsChoices);
            }
            return;
        }

        const optionCount = el.options.length;
        const explicitSearch = el.dataset.search === 'true' ? true : (el.dataset.search === 'false' ? false : null);
        const searchEnabled = explicitSearch !== null ? explicitSearch : optionCount > 5;
        const searchPlaceholder = el.dataset.searchPlaceholder || 'Tìm nhanh...';
        const hasPlaceholder = el.hasAttribute('placeholder') || el.dataset.placeholder !== undefined || !!el.querySelector('option[value=""]');
        const isMultiple = el.hasAttribute('multiple');

        const instance = new Choices(el, {
            searchEnabled,
            searchPlaceholderValue: searchPlaceholder,
            noResultsText: 'Không tìm thấy kết quả phù hợp',
            itemSelectText: '',
            shouldSort: false,
            allowHTML: true,
            position: 'auto',
            searchResultLimit: 100,
            searchFloor: 1,
            fuseOptions: {
                includeScore: false,
                ignoreLocation: true,
                threshold: 0.25,
                isCaseSensitive: false
            },
            placeholder: hasPlaceholder,
            removeItemButton: isMultiple
        });

        el._igmsChoices = instance;
        el._choices = instance;
        el.choicesInstance = instance;
        el.classList.add('choices-initialized');
        markManagedOptions(el);
        syncDisabledState(el, instance);
        bindDialogOverflowGuard(el, instance);

        if (el.dataset.igmsEventsBound !== '1') {
            el.dataset.igmsEventsBound = '1';
            const syncMarks = () => markManagedOptions(el);
            el.addEventListener('addItem', syncMarks);
            el.addEventListener('removeItem', syncMarks);
            el.addEventListener('change', () => {
                delete el._igmsPendingValue;
                markManagedOptions(el);
            });
        }
    }

    function igmsInitSelects(root = document) {
        if (typeof Choices === 'undefined') return;

        if (root instanceof HTMLSelectElement) {
            enhanceSingleSelect(root);
        } else {
            const scope = (root instanceof Element || root instanceof Document || root instanceof DocumentFragment) ? root : document;
            scope.querySelectorAll(SELECTOR).forEach(enhanceSingleSelect);
        }

        if ((root === document || !(root instanceof HTMLSelectElement)) && typeof initUserGardenAssignmentToggle === 'function') {
            initUserGardenAssignmentToggle();
        }
    }

    function applyValueToInstance(el, instance, val) {
        if (!el || !instance) return;
        if (el.multiple) {
            const values = Array.isArray(val) ? val.map(String) : [...el.selectedOptions].map(o => String(o.value));
            el._igmsSyncing = true;
            try {
                if (typeof instance.removeActiveItems === 'function') instance.removeActiveItems();
                if (values.length > 0 && typeof instance.setChoiceByValue === 'function') {
                    instance.setChoiceByValue(values);
                }
            } finally {
                markManagedOptions(el);
                el._igmsSyncing = false;
            }
            return;
        }

        const targetStr = String(val ?? '');
        const currentChoicesVal = typeof instance.getValue === 'function' ? instance.getValue(true) : undefined;
        if (String(currentChoicesVal ?? '') === targetStr && el.options.length > 0 && el.options[0].value === targetStr) {
            return;
        }

        el._igmsSyncing = true;
        try {
            if (typeof instance.setChoiceByValue === 'function') {
                instance.setChoiceByValue(targetStr);
            }
        } finally {
            markManagedOptions(el);
            el._igmsSyncing = false;
        }
    }

    function igmsSyncSelect(target) {
        if (!target) return;
        const el = typeof target === 'string' ? document.querySelector(target) : target;
        if (!el) return;

        if (!(el instanceof HTMLSelectElement)) {
            if (typeof el.querySelectorAll === 'function') {
                el.querySelectorAll('select:not([data-native-select="true"])').forEach(igmsSyncSelect);
            }
            return;
        }

        if (shouldSkipSelect(el)) return;
        if (!el.classList.contains('choices-initialized')) {
            enhanceSingleSelect(el);
        }

        const instance = el._igmsChoices || el._choices || el.choicesInstance;
        if (!instance) return;

        syncDisabledState(el, instance);
        const val = el._igmsPendingValue !== undefined
            ? el._igmsPendingValue
            : (el.multiple ? [...el.selectedOptions].map(o => o.value) : el.value);
        applyValueToInstance(el, instance, val);
    }

    function rebuildSelectChoices(el) {
        const instance = el._igmsChoices;
        if (!instance || el._igmsRebuilding || el._igmsChoices !== el._choices) return;

        // Snapshot options mutated dynamically by external script before Choices.destroy() restores preset options.
        const snapshot = Array.from(el.options).map(opt => ({
            value: opt.value,
            text: opt.textContent,
            selected: opt.selected,
            disabled: opt.disabled,
            dataset: { ...opt.dataset }
        }));
        const pendingStr = el._igmsPendingValue !== undefined ? String(el._igmsPendingValue) : null;
        const hasPendingInSnapshot = pendingStr !== null && snapshot.some(o => String(o.value) === pendingStr);
        const targetVal = hasPendingInSnapshot
            ? el._igmsPendingValue
            : (el.multiple
                ? snapshot.filter(o => o.selected).map(o => o.value)
                : (snapshot.find(o => o.selected)?.value ?? (snapshot[0]?.value ?? '')));

        el._igmsRebuilding = true;
        try {
            try { instance.destroy(); } catch { }
            el._igmsChoices = null;
            el._choices = null;
            el.choicesInstance = null;
            el.classList.remove('choices-initialized');

            el.innerHTML = '';
            snapshot.forEach(item => {
                const opt = document.createElement('option');
                opt.value = item.value;
                opt.textContent = item.text;
                opt.disabled = item.disabled;
                if (item.dataset) {
                    Object.entries(item.dataset).forEach(([k, v]) => { opt.dataset[k] = v; });
                }
                if (el.multiple) {
                    opt.selected = Array.isArray(targetVal) ? targetVal.includes(item.value) : item.selected;
                } else {
                    opt.selected = String(item.value) === String(targetVal ?? '');
                }
                el.appendChild(opt);
            });

            enhanceSingleSelect(el);
        } finally {
            delete el._igmsPendingValue;
            el._igmsRebuilding = false;
        }
    }

    // Intercept select.value = x on Choices-backed selects so external scripts setting .value sync immediately.
    const nativeValueDesc = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'value');
    if (nativeValueDesc && nativeValueDesc.configurable) {
        Object.defineProperty(HTMLSelectElement.prototype, 'value', {
            configurable: true,
            enumerable: nativeValueDesc.enumerable,
            get() {
                return nativeValueDesc.get.call(this);
            },
            set(val) {
                nativeValueDesc.set.call(this, val);
                if (this._igmsChoices && this._igmsChoices === this._choices && !this._igmsSyncing && !this._igmsRebuilding) {
                    const strVal = String(val ?? '');
                    this._igmsPendingValue = strVal;
                    applyValueToInstance(this, this._igmsChoices, strVal);
                }
            }
        });
    }

    // Sync reset() forms synchronously so post-reset assignments are never overwritten.
    if (typeof HTMLFormElement !== 'undefined' && HTMLFormElement.prototype.reset) {
        const nativeFormReset = HTMLFormElement.prototype.reset;
        HTMLFormElement.prototype.reset = function () {
            const result = nativeFormReset.apply(this, arguments);
            this.querySelectorAll('select').forEach(sel => {
                if (!sel._igmsChoices || sel._igmsChoices !== sel._choices) return;
                delete sel._igmsPendingValue;
                const defaultOpt = [...sel.options].find(o => o.defaultSelected) || sel.options[0];
                const nextVal = defaultOpt ? defaultOpt.value : nativeValueDesc.get.call(sel);
                applyValueToInstance(sel, sel._igmsChoices, nextVal);
            });
            return result;
        };
    }

    // Initialize & sync selects immediately whenever <dialog>.showModal() or .show() is invoked.
    if (typeof HTMLDialogElement !== 'undefined') {
        ['showModal', 'show'].forEach(method => {
            const orig = HTMLDialogElement.prototype[method];
            if (typeof orig !== 'function') return;
            HTMLDialogElement.prototype[method] = function () {
                const res = orig.apply(this, arguments);
                igmsInitSelects(this);
                igmsSyncSelect(this);
                return res;
            };
        });
    }

    function scheduleMutationFlush() {
        if (mutationScheduled) return;
        mutationScheduled = true;
        queueMicrotask(() => {
            mutationScheduled = false;
            const roots = [...pendingDomRoots];
            const selectsToRebuild = [...pendingOptionSync];
            pendingDomRoots.clear();
            pendingOptionSync.clear();

            roots.forEach(node => {
                if (node.isConnected) igmsInitSelects(node);
            });

            selectsToRebuild.forEach(sel => {
                if (!sel.isConnected || shouldSkipSelect(sel)) return;
                if (!sel._igmsChoices) {
                    enhanceSingleSelect(sel);
                    return;
                }
                if (sel._igmsChoices !== sel._choices || sel._igmsRebuilding || sel._igmsSyncing) return;
                const hasExternalOption = Array.from(sel.options).some(opt => !opt._igmsByChoices);
                if (hasExternalOption || sel.options.length === 0) {
                    rebuildSelectChoices(sel);
                }
            });
        });
    }

    function startObserver() {
        if (!document.body || window.__igmsSelectObserver) return;
        const observer = new MutationObserver(mutations => {
            for (const m of mutations) {
                if (m.type === 'attributes' && m.target instanceof HTMLSelectElement) {
                    if (m.target._igmsChoices && m.target._igmsChoices === m.target._choices && !m.target._igmsSyncing) {
                        syncDisabledState(m.target, m.target._igmsChoices);
                    }
                    continue;
                }
                if (m.type !== 'childList') continue;

                if (m.target instanceof HTMLSelectElement) {
                    if (!m.target._igmsRebuilding && !m.target._igmsSyncing) {
                        pendingOptionSync.add(m.target);
                        scheduleMutationFlush();
                    }
                    continue;
                }

                if (m.target instanceof Element && m.target.closest('.choices')) continue;

                for (const added of m.addedNodes) {
                    if (!(added instanceof Element)) continue;
                    if (added.matches('select') || added.querySelector('select')) {
                        pendingDomRoots.add(added);
                        scheduleMutationFlush();
                    }
                }
            }
        });
        observer.observe(document.body, {
            childList: true,
            subtree: true,
            attributes: true,
            attributeFilter: ['disabled']
        });
        window.__igmsSelectObserver = observer;
    }

    // Export public global APIs & preserve legacy aliases
    window.igmsInitSelects = igmsInitSelects;
    window.igmsSyncSelect = igmsSyncSelect;
    window.initChoices = igmsInitSelects;
    window.setChoicesValue = (elOrSelector, val) => {
        const el = typeof elOrSelector === 'string' ? document.querySelector(elOrSelector) : elOrSelector;
        if (!el) return;
        if (!el.classList.contains('choices-initialized')) {
            enhanceSingleSelect(el);
        }
        const instance = el._igmsChoices || el._choices || el.choicesInstance;
        if (instance && typeof instance.setChoiceByValue === 'function') {
            el._igmsPendingValue = String(val ?? '');
            applyValueToInstance(el, instance, val);
        } else {
            el.value = val;
        }
    };

    /**
     * Controller dùng chung cho cụm chọn thời lượng ngang (Choices.js preset select + Tùy chỉnh inline).
     * Giúp Farmer/Devices và FarmManager/Nodes dùng chung 1 luồng chuẩn hóa biên, sync Choices.js và sự kiện.
     */
    window.igmsCreateDurationController = config => {
        function sync(rawVal, rawUnit, opts = {}) {
            const unit = rawUnit === 'sec' ? 'sec' : 'min';
            const isCustom = Boolean(opts.isCustom);
            const normalizeInput = opts.normalizeInput !== false;
            const minBound = unit === 'min' ? config.minMin : config.minSec;
            const maxBound = unit === 'min' ? config.maxMin : config.maxSec;
            const parsed = parseInt(rawVal, 10);
            const fallback = Number.isFinite(parsed)
                ? parsed
                : (unit === 'min' ? config.defaultMin : config.defaultSec);
            const clamped = Math.min(Math.max(fallback, minBound), maxBound);
            const totalSeconds = unit === 'min' ? clamped * 60 : clamped;

            config.controlsEl?.classList.toggle('is-custom', isCustom);
            config.customGroupEl?.classList.toggle('d-none', !isCustom);

            if (config.inputEl) {
                config.inputEl.min = String(minBound);
                config.inputEl.max = String(maxBound);
                if (normalizeInput) config.inputEl.value = String(clamped);
            }
            if (config.unitEl) {
                window.setChoicesValue(config.unitEl, unit);
            }
            if (config.selectEl) {
                const targetKey = isCustom ? 'custom' : `${clamped}:${unit}`;
                const hasOption = Array.from(config.selectEl.options).some(o => o.value === targetKey);
                window.setChoicesValue(config.selectEl, hasOption ? targetKey : 'custom');
            }

            config.onApply?.(totalSeconds, unit);
        }

        const defaultCustomVal = config.defaultCustom ?? (config.defaultUnit === 'sec' ? config.defaultSec : config.defaultMin);
        const getCurrentUnit = () => config.unitEl?.value || config.getUnit?.() || config.defaultUnit || 'min';

        config.selectEl?.addEventListener('change', () => {
            const val = config.selectEl.value;
            if (val === 'custom') {
                sync(config.inputEl?.value || defaultCustomVal, getCurrentUnit(), {
                    isCustom: true,
                    normalizeInput: true
                });
                config.inputEl?.focus();
                config.inputEl?.select?.();
                return;
            }
            const [numStr, unitStr] = val.split(':');
            sync(numStr, unitStr, { isCustom: false, normalizeInput: true });
        });

        config.inputEl?.addEventListener('input', () => {
            sync(config.inputEl.value, getCurrentUnit(), { isCustom: true, normalizeInput: false });
        });
        config.inputEl?.addEventListener('change', () => {
            sync(config.inputEl.value, getCurrentUnit(), { isCustom: true, normalizeInput: true });
        });
        config.unitEl?.addEventListener('change', () => {
            sync(config.inputEl?.value || defaultCustomVal, config.unitEl.value, {
                isCustom: true,
                normalizeInput: true
            });
        });

        return { sync };
    };

    /**
     * Hiển thị cảnh báo công tắc tủ điện ngay trong khung công tắc (không đổi chiều cao modal)
     * và đồng bộ trạng thái nút chính ở footer cho cả Farmer & FarmManager.
     */
    window.igmsRenderModalSwitchMode = mode => {
        const normalized = String(mode || 'AUTO').toUpperCase();
        const pillManual = document.getElementById('switch-mode-manual-card');
        const pillOff = document.getElementById('switch-mode-off-card');
        const pillAuto = document.getElementById('switch-mode-auto-card');
        [pillManual, pillOff, pillAuto].forEach(pill => {
            if (pill) pill.className = 'badge switch-seg-pill';
        });

        const activePill = normalized === 'MANUAL'
            ? pillManual
            : (normalized === 'OFF' ? pillOff : pillAuto);
        if (activePill) activePill.className = 'badge switch-seg-pill active';

        const container = document.getElementById('modal-switch-container');
        const subtext = document.getElementById('modal-switch-subtext');
        const titleIcon = document.getElementById('modal-switch-title-icon');
        const isBlocked = normalized === 'OFF' || normalized === 'MANUAL';

        if (container) {
            container.classList.toggle('border-danger-subtle', isBlocked);
            container.classList.toggle('bg-danger-subtle', isBlocked);
            container.classList.toggle('bg-opacity-10', isBlocked);
            container.classList.toggle('bg-light', !isBlocked);
        }
        if (titleIcon) {
            titleIcon.className = `bi bi-toggle2-on fs-6 ${isBlocked ? 'text-danger' : 'text-success'}`;
        }
        if (subtext) {
            if (isBlocked) {
                const label = normalized === 'MANUAL' ? 'THỦ CÔNG' : 'TẮT';
                subtext.className = 'text-danger fw-bold igms-switch-subtext';
                subtext.textContent = `Đang ở nấc ${label} — chuyển sang TỰ ĐỘNG để điều khiển từ xa`;
            } else {
                subtext.className = 'text-muted igms-switch-subtext';
                subtext.textContent = 'Nấc Tự động cho phép điều khiển từ xa';
            }
        }
    };

    window.igmsSyncModalStartButton = (btnEl, opts = {}) => {
        if (!btnEl) return;
        const disabled = Boolean(opts.disabled);
        btnEl.disabled = disabled;
        btnEl.classList.toggle('btn-success', !disabled);
        btnEl.classList.toggle('btn-secondary', disabled);
        if (opts.title) {
            btnEl.setAttribute('title', opts.title);
        } else {
            btnEl.removeAttribute('title');
        }
    };

    document.addEventListener('DOMContentLoaded', () => {
        igmsInitSelects(document);
        startObserver();
    });
    document.addEventListener('show.bs.modal', event => {
        if (event.target) {
            igmsInitSelects(event.target);
            igmsSyncSelect(event.target);
        }
    });
    document.addEventListener('shown.bs.modal', event => {
        if (event.target) igmsInitSelects(event.target);
    });
    document.addEventListener('igms:init-choices', event => {
        igmsInitSelects(event.detail?.root || document);
    });
    document.addEventListener('igms:sync-select', event => {
        igmsSyncSelect(event.detail?.select || event.target || document);
    });
    if (document.readyState !== 'loading') {
        igmsInitSelects(document);
        startObserver();
    }
})();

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

// Legacy bindings kept unified cleanly via window.igmsInitSelects inside IIFE above.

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
