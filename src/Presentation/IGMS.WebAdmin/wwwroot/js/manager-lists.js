/*
 * IGMS – công cụ danh sách cho trang Vườn và Lô của FarmManager.
 *  1. form[data-name-check="garden|parcel"]: hỏi máy chủ tên đã tồn tại chưa trước khi gửi,
 *     báo lỗi ngay dưới ô tên (qua igms-form-validation) và giữ nguyên modal.
 *  2. form[data-submit-once]: khóa nút Lưu trong lúc gửi để tránh bấm hai lần.
 *  3. [data-ml-list]: tìm kiếm, lọc và phân trang danh sách vườn (trang Vườn).
 *  4. [data-pl-list]: thanh lọc một hàng, thu/mở từng vườn và phân trang (trang Lô).
 * Chỉ ẩn/hiện phần tử có sẵn trên trang, không đổi route hay dữ liệu gửi đi.
 */
(() => {
    const normalize = value => (value || '').replace(/\s+/g, ' ').trim();
    const fold = value => normalize(value).normalize('NFD').replace(/[̀-ͯ]/g, '')
        .replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase();
    const storage = {
        get(key) { try { return window.localStorage.getItem(key); } catch { return null; } },
        set(key, value) { try { value == null ? window.localStorage.removeItem(key) : window.localStorage.setItem(key, value); } catch { /* bỏ qua */ } }
    };

    /* ---------- 1. Kiểm tra trùng tên ---------- */
    const nameInputOf = form => form.querySelector('[data-name-input]');
    function checkKey(form) {
        const input = nameInputOf(form);
        const id = form.elements.namedItem('id')?.value || '';
        const garden = form.dataset.nameCheck === 'parcel' ? (form.elements.namedItem('GardenId')?.value || '') : '';
        return `${garden}|${id}|${fold(input?.value)}`;
    }
    function checkUrl(form) {
        const input = nameInputOf(form);
        const params = new URLSearchParams({ name: normalize(input.value) });
        const id = form.elements.namedItem('id')?.value;
        if (id) params.set('id', id);
        if (form.dataset.nameCheck === 'parcel') params.set('gardenId', form.elements.namedItem('GardenId')?.value || '');
        return `${form.dataset.checkUrl}${form.dataset.checkUrl.includes('?') ? '&' : '?'}${params}`;
    }
    async function runCheck(form) {
        const key = checkKey(form);
        if (form.__nameCheck?.key === key) return form.__nameCheck.promise;
        const promise = fetch(checkUrl(form), { headers: { Accept: 'application/json' }, credentials: 'same-origin' })
            .then(response => response.ok ? response.json() : { ok: true })
            .catch(() => ({ ok: true })) // Mất mạng: để máy chủ kiểm tra khi lưu.
            .then(result => ({ ok: result?.ok !== false, message: result?.message || 'Tên này đã tồn tại.' }));
        form.__nameCheck = { key, promise };
        return promise;
    }
    function applyResult(form, result) {
        const input = nameInputOf(form);
        if (!input) return;
        input.setCustomValidity(result.ok ? '' : result.message);
        if (result.ok) form.dataset.nameOk = checkKey(form);
        else delete form.dataset.nameOk;
    }
    function resetNameState(form) {
        const input = nameInputOf(form);
        if (input?.validity.customError) input.setCustomValidity('');
        delete form.dataset.nameOk;
        form.__nameCheck = null;
    }

    // Capture: chạy sau bước kiểm tra required/minlength của igms-form-validation và trước xử lý riêng của trang.
    document.addEventListener('submit', event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.matches('[data-name-check][data-check-url]')) return;
        const input = nameInputOf(form);
        if (!input || form.dataset.nameOk === checkKey(form)) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        if (form.__nameBusy) return;
        form.__nameBusy = true;
        const submitter = event.submitter;
        runCheck(form).then(result => {
            form.__nameBusy = false;
            applyResult(form, result);
            if (result.ok) {
                try { form.requestSubmit(submitter && submitter.form === form ? submitter : undefined); }
                catch { form.requestSubmit(); }
            } else {
                form.reportValidity(); // igms-form-validation hiện câu báo tiếng Việt dưới ô tên.
                input.focus();
            }
        });
    }, true);

    // Sửa tên hoặc đổi vườn: bỏ kết quả cũ trước khi igms-form-validation kiểm tra lại (capture chạy trước).
    const onEdit = event => {
        const form = event.target?.form;
        if (!form?.matches?.('[data-name-check]')) return;
        if (event.target.matches('[data-name-input], [name="GardenId"]')) resetNameState(form);
    };
    document.addEventListener('input', onEdit, true);
    document.addEventListener('change', onEdit, true);

    // Rời ô tên: kiểm tra sớm để báo lỗi trước khi bấm Lưu.
    document.addEventListener('focusout', event => {
        const input = event.target;
        if (!input?.matches?.('[data-name-input]')) return;
        const form = input.form;
        if (!form?.matches('[data-name-check][data-check-url]') || !input.checkValidity()) return;
        runCheck(form).then(result => {
            if (checkKey(form) !== form.__nameCheck?.key) return;
            applyResult(form, result);
            if (!result.ok) input.reportValidity();
        });
    });
    document.addEventListener('hidden.bs.modal', event => {
        event.target.querySelectorAll?.('form[data-name-check]').forEach(resetNameState);
    });

    /* ---------- 2. Chặn gửi hai lần ---------- */
    document.addEventListener('submit', event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-submit-once')) return;
        if (form.__submitting) { event.preventDefault(); return; }
        if (event.defaultPrevented) return;
        form.__submitting = true;
        // Khóa sau khi trình duyệt đã gom dữ liệu form, để giá trị của nút bấm vẫn được gửi.
        setTimeout(() => {
            form.querySelectorAll('button[type="submit"], input[type="submit"], button:not([type])').forEach(button => {
                if (button.disabled) return;
                button.disabled = true;
                button.dataset.submitOnceLocked = '1';
                if (button.tagName === 'BUTTON') {
                    button.dataset.submitOnceHtml = button.innerHTML;
                    button.innerHTML = '<span class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>Đang lưu…';
                }
            });
        }, 0);
    });
    window.addEventListener('pageshow', () => {
        document.querySelectorAll('form[data-submit-once]').forEach(form => {
            form.__submitting = false;
            form.querySelectorAll('[data-submit-once-locked]').forEach(button => {
                button.disabled = false;
                if (button.dataset.submitOnceHtml != null) button.innerHTML = button.dataset.submitOnceHtml;
                delete button.dataset.submitOnceLocked;
                delete button.dataset.submitOnceHtml;
            });
        });
    });

    /* ---------- Phân trang dùng chung ---------- */
    function renderPager(nav, page, pages, onGo) {
        if (!nav) return;
        nav.innerHTML = '';
        if (pages <= 1) return;
        const make = (label, target, { active = false, disabled = false, aria } = {}) => {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = `ml-page${active ? ' is-active' : ''}`;
            button.innerHTML = label;
            button.disabled = disabled;
            if (aria) button.setAttribute('aria-label', aria);
            if (active) button.setAttribute('aria-current', 'page');
            button.addEventListener('click', () => onGo(target));
            nav.append(button);
        };
        const gap = () => { const span = document.createElement('span'); span.className = 'ml-page-gap'; span.textContent = '…'; nav.append(span); };
        make('<i class="bi bi-chevron-left"></i>', page - 1, { disabled: page === 1, aria: 'Trang trước' });
        const shown = new Set([1, pages, page - 1, page, page + 1]);
        let last = 0;
        for (let i = 1; i <= pages; i++) {
            if (!shown.has(i)) continue;
            if (i - last > 1) gap();
            make(String(i), i, { active: i === page, aria: `Trang ${i}` });
            last = i;
        }
        make('<i class="bi bi-chevron-right"></i>', page + 1, { disabled: page === pages, aria: 'Trang sau' });
    }
    function pageSlice(items, page, size) {
        const pages = Math.max(1, Math.ceil(items.length / size));
        const current = Math.min(Math.max(1, page), pages);
        const start = (current - 1) * size;
        return { pages, current, start, end: Math.min(start + size, items.length) };
    }

    // Dùng lại bộ phân trang ở trang khác (ví dụ manager-nodes.js).
    window.igmsPager = { renderPager, pageSlice };

    /* ---------- Phân trang lô trong một vườn (5 lô/trang) ---------- */
    // Hàng bị bộ lọc ẩn dùng .d-none; hàng nằm ở trang khác dùng .ml-page-hidden (vẫn giữ lựa chọn hàng loạt).
    function paginateRows(rows, foot, state, size, label) {
        const slice = pageSlice(rows, state.page, size);
        state.page = slice.current;
        const shown = new Set(rows.slice(slice.start, slice.end));
        rows.forEach(row => row.classList.toggle('ml-page-hidden', !shown.has(row)));
        if (!foot) return;
        foot.classList.toggle('d-none', rows.length <= size);
        const range = foot.querySelector('[data-ml-range]');
        if (range) range.textContent = `Hiển thị ${rows.length ? slice.start + 1 : 0}–${slice.end} trên ${rows.length} ${label}`;
        renderPager(foot.querySelector('[data-ml-pager]'), state.page, slice.pages, target => {
            state.page = target;
            paginateRows(rows, foot, state, size, label);
        });
    }
    document.querySelectorAll('tbody[data-ml-rows]').forEach(body => {
        const rows = [...body.querySelectorAll(':scope > tr')];
        const foot = body.closest('.table-responsive')?.parentElement?.querySelector(':scope > [data-ml-rows-foot]');
        paginateRows(rows, foot, { page: 1 }, Number(body.dataset.mlPageSize) || 5, 'lô');
    });

    /* ---------- 3. Trang Vườn ---------- */
    document.querySelectorAll('[data-ml-list]').forEach(list => {
        const key = list.id;
        const toolbar = document.querySelector(`[data-ml-toolbar="${key}"]`);
        const foot = document.querySelector(`[data-ml-foot="${key}"]`);
        const empty = document.querySelector(`[data-ml-empty="${key}"]`);
        const items = [...list.querySelectorAll(':scope > [data-ml-item]')];
        const size = Number(list.dataset.mlPageSize) || 5;
        const search = toolbar?.querySelector('[data-ml-search]');
        const filters = [...(toolbar?.querySelectorAll('[data-ml-filter]') || [])];
        const note = toolbar?.querySelector('[data-ml-count]');
        const texts = new Map(items.map(item => [item, fold(item.dataset.mlText)]));
        let filter = 'all';
        let page = 1;

        function render() {
            const term = fold(search?.value);
            const matched = items.filter(item => {
                const parcels = Number(item.dataset.mlParcels) || 0;
                if (filter === 'has' && parcels === 0) return false;
                if (filter === 'empty' && parcels > 0) return false;
                return !term || texts.get(item).includes(term);
            });
            const slice = pageSlice(matched, page, size);
            page = slice.current;
            const visible = new Set(matched.slice(slice.start, slice.end));
            items.forEach(item => item.classList.toggle('d-none', !visible.has(item)));
            empty?.classList.toggle('d-none', matched.length > 0);
            if (note) note.textContent = matched.length === items.length ? `${items.length} vườn` : `${matched.length}/${items.length} vườn`;
            if (foot) {
                foot.classList.toggle('d-none', matched.length === 0);
                const range = foot.querySelector('[data-ml-range]');
                if (range) range.textContent = `Hiển thị ${matched.length ? slice.start + 1 : 0}–${slice.end} trên ${matched.length} vườn`;
                renderPager(foot.querySelector('[data-ml-pager]'), page, slice.pages, target => { page = target; render(); list.scrollIntoView({ block: 'start', behavior: 'smooth' }); });
            }
        }
        search?.addEventListener('input', () => { page = 1; render(); });
        filters.forEach(button => button.addEventListener('click', () => {
            filter = button.dataset.mlFilter;
            filters.forEach(other => other.classList.toggle('is-active', other === button));
            page = 1;
            render();
        }));
        // Mở trang đang chứa vườn được nhắm tới (ví dụ sau khi lưu quay về #garden-x).
        const target = location.hash ? items.find(item => { try { return item.matches(location.hash) || item.querySelector(location.hash); } catch { return false; } }) : null;
        if (target) page = Math.floor(items.indexOf(target) / size) + 1;
        render();
    });

    /* ---------- 4. Trang Lô ---------- */
    const plList = document.querySelector('[data-pl-list]');
    const plToolbar = document.querySelector('[data-pl-toolbar]');
    if (plToolbar) {
        plToolbar.querySelectorAll('[data-pl-autosubmit]').forEach(select => select.addEventListener('change', () => {
            if (plToolbar.__plSubmitting) return;
            plToolbar.__plSubmitting = true;
            // Đổi vườn thì bỏ nông hộ đang lọc (danh sách nông hộ phụ thuộc vườn).
            if (select.name === 'gardenId') {
                const farmer = plToolbar.querySelector('[name="farmerId"]');
                if (farmer) farmer.value = '';
            }
            plToolbar.submit();
        }));
        plToolbar.addEventListener('submit', event => { if (event.submitter == null && document.activeElement?.matches('[data-pl-search]')) event.preventDefault(); });
    }
    if (plList) {
        const gardens = [...plList.querySelectorAll(':scope > [data-pl-garden]')];
        const emptyCard = document.querySelector('[data-pl-empty-gardens]');
        const emptyRows = [...(emptyCard?.querySelectorAll('[data-pl-empty-garden]') || [])];
        const foot = document.querySelector('[data-pl-foot]');
        const emptyState = document.querySelector('[data-pl-empty]');
        const search = plToolbar?.querySelector('[data-pl-search]');
        const chips = [...(plToolbar?.querySelectorAll('[data-pl-chip]') || [])];
        const summary = plToolbar?.querySelector('[data-pl-summary]');
        const serverUnassigned = plToolbar?.dataset.plServerUnassigned === '1';
        const size = Number(plList.dataset.mlPageSize) || 5;
        const rowsOf = garden => [...garden.querySelectorAll('tr[data-parcel-row]')];
        const allRows = gardens.flatMap(rowsOf);
        const flags = row => (row.dataset.giHealth || '').split(/\s+/);
        const rowMatchesChip = (row, chip) =>
            chip === 'all' ||
            (chip === 'unassigned' && row.dataset.plAssigned === '0') ||
            (chip === 'assigned' && row.dataset.plAssigned === '1') ||
            ((chip === 'held' || chip === 'sick') && flags(row).includes(chip));
        let chip = serverUnassigned ? 'unassigned' : 'all';
        let page = 1;
        const rowSize = 5;
        const rowPages = new Map(gardens.map(garden => [garden, { page: 1 }]));

        plToolbar?.querySelectorAll('[data-pl-count]').forEach(badge => {
            badge.textContent = allRows.filter(row => rowMatchesChip(row, badge.dataset.plCount)).length;
        });

        // Thu/mở từng vườn; nhớ lựa chọn trên trình duyệt này.
        const collapsedKey = 'igms.parcels.collapsed';
        const collapsed = new Set((storage.get(collapsedKey) || '').split(',').filter(Boolean));
        const setCollapsed = (garden, value) => {
            garden.classList.toggle('is-collapsed', value);
            garden.querySelector('[data-pl-toggle]')?.setAttribute('aria-expanded', String(!value));
        };
        gardens.forEach(garden => {
            setCollapsed(garden, collapsed.has(garden.dataset.plGarden));
            garden.querySelector('[data-pl-toggle]')?.addEventListener('click', () => {
                const next = !garden.classList.contains('is-collapsed');
                setCollapsed(garden, next);
                next ? collapsed.add(garden.dataset.plGarden) : collapsed.delete(garden.dataset.plGarden);
                storage.set(collapsedKey, collapsed.size ? [...collapsed].join(',') : null);
            });
        });

        function render() {
            const term = fold(search?.value);
            const filtering = !!term || chip !== 'all';
            let shownRows = 0;
            const matchedGardens = gardens.filter(garden => {
                const gardenHit = term && fold(garden.dataset.plName).includes(term);
                let count = 0;
                rowsOf(garden).forEach(row => {
                    const ok = rowMatchesChip(row, chip) && (!term || gardenHit || fold(row.dataset.plName).includes(term));
                    row.classList.toggle('d-none', !ok);
                    // Lô bị ẩn không được nằm trong lựa chọn hàng loạt.
                    const box = row.querySelector('input[type="checkbox"]');
                    if (!ok && box?.checked) { box.checked = false; box.dispatchEvent(new Event('change', { bubbles: true })); }
                    if (ok) count++;
                });
                garden.querySelector('[data-pl-nomatch]')?.classList.add('d-none');
                paginateRows(rowsOf(garden).filter(row => !row.classList.contains('d-none')),
                    garden.querySelector('[data-ml-rows-foot]'), rowPages.get(garden), rowSize, 'lô');
                shownRows += count;
                return count > 0;
            });
            // Đang lọc thì mở sẵn các vườn khớp để thấy ngay lô.
            gardens.forEach(garden => garden.classList.toggle('is-filtering', filtering));

            const slice = pageSlice(matchedGardens, page, size);
            page = slice.current;
            const visible = new Set(matchedGardens.slice(slice.start, slice.end));
            gardens.forEach(garden => garden.classList.toggle('d-none', !visible.has(garden)));

            let shownEmpty = 0;
            emptyRows.forEach(row => {
                const ok = chip === 'all' && (!term || fold(row.dataset.plName).includes(term));
                row.classList.toggle('d-none', !ok);
                if (ok) shownEmpty++;
            });
            emptyCard?.classList.toggle('d-none', shownEmpty === 0);

            emptyState?.classList.toggle('d-none', matchedGardens.length > 0 || shownEmpty > 0);
            if (summary) summary.textContent = `${shownRows} lô · ${matchedGardens.length} vườn`;
            if (foot) {
                foot.classList.toggle('d-none', matchedGardens.length === 0);
                const range = foot.querySelector('[data-ml-range]');
                if (range) range.textContent = `Hiển thị ${matchedGardens.length ? slice.start + 1 : 0}–${slice.end} trên ${matchedGardens.length} vườn có lô`;
                renderPager(foot.querySelector('[data-ml-pager]'), page, slice.pages, target => { page = target; render(); plList.scrollIntoView({ block: 'start', behavior: 'smooth' }); });
            }
        }

        const resetRowPages = () => rowPages.forEach(state => { state.page = 1; });
        search?.addEventListener('input', () => { page = 1; resetRowPages(); render(); });
        chips.forEach(button => button.addEventListener('click', () => {
            const next = button.dataset.plChip;
            resetRowPages();
            // Trang đang lọc "chưa giao" ở máy chủ: tải lại đầy đủ khi chọn chip khác.
            if (serverUnassigned && next !== 'unassigned' && plToolbar) { plToolbar.submit(); return; }
            chip = next;
            chips.forEach(other => other.classList.toggle('is-active', other === button));
            page = 1;
            render();
        }));

        const hashTarget = location.hash ? gardens.find(garden => { try { return garden.matches(location.hash) || garden.querySelector(location.hash); } catch { return false; } }) : null;
        if (hashTarget) { page = Math.floor(gardens.indexOf(hashTarget) / size) + 1; setCollapsed(hashTarget, false); }
        render();
    }
})();
