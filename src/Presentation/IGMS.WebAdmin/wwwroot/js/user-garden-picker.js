/**
 * IGMS · Form tài khoản (Views/User/_CreateForm, _EditForm): chọn vai trò bằng thẻ và phân công vườn có tìm kiếm.
 * - Quản lý vùng trồng (FarmManager): chọn nhiều vườn bằng ô tích; vườn đã chọn hiện thành chip ở khung "Đang quản lý",
 *   danh sách bên dưới chỉ còn vườn chưa chọn.
 * - Nông hộ (Farmer): chỉ một vườn, chọn bằng nút tròn.
 * Giá trị thật vẫn nằm trong các <select> ẩn (Role, AssignedGardenId, AssignedGardenIds) nên server và
 * phần xác nhận chuyển vườn trong site.js không đổi. Danh sách và vùng chip có chiều cao tối đa, cuộn bên trong khi nhiều vườn.
 */
(() => {
    'use strict';

    const ROLE_META = {
        SystemAdmin: { label: 'Quản trị hệ thống', hint: 'Không gắn với vườn', icon: 'bi-shield-lock' },
        FarmManager: { label: 'Quản lý vùng trồng', hint: 'Quản lý nhiều vườn', icon: 'bi-diagram-3' },
        Farmer: { label: 'Nông hộ', hint: 'Chỉ thuộc một vườn', icon: 'bi-person-badge' }
    };

    const esc = text => String(text ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    /** Không phân biệt hoa thường và dấu tiếng Việt. */
    const fold = text => String(text ?? '').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase().trim();
    const mark = (text, query) => {
        if (!query) return esc(text);
        const at = fold(text).indexOf(query);
        if (at < 0) return esc(text);
        return `${esc(text.slice(0, at))}<mark>${esc(text.slice(at, at + query.length))}</mark>${esc(text.slice(at + query.length))}`;
    };
    const byName = (a, b) => a.name.localeCompare(b.name, 'vi', { numeric: true, sensitivity: 'base' });
    const listNames = names => names.length <= 3 ? names.join(', ') : `${names.slice(0, 3).join(', ')} và ${names.length - 3} vườn khác`;

    // ---------------- Vai trò: thẻ chọn thay cho ô thả xuống ----------------
    function initRolePicker(host) {
        const select = host.closest('form')?.querySelector('select[name="Role"]');
        if (!select) return;
        host.dataset.bound = '1';
        const roles = [...select.options].filter(o => o.value);
        host.innerHTML = roles.map(o => {
            const meta = ROLE_META[o.value] || { label: o.textContent.trim(), hint: '', icon: 'bi-person' };
            return `<button type="button" class="ugp-role" data-role="${esc(o.value)}" aria-pressed="false">
                <i class="bi ${meta.icon}"></i><span><b>${esc(meta.label)}</b>${meta.hint ? `<small>${esc(meta.hint)}</small>` : ''}</span></button>`;
        }).join('');
        const sync = () => host.querySelectorAll('.ugp-role').forEach(b => {
            const on = b.dataset.role === select.value;
            b.classList.toggle('is-on', on);
            b.setAttribute('aria-pressed', on ? 'true' : 'false');
        });
        host.addEventListener('click', event => {
            const button = event.target.closest('.ugp-role');
            if (!button || button.dataset.role === select.value) return;
            select.value = button.dataset.role;
            select.dispatchEvent(new Event('change', { bubbles: true }));
        });
        select.addEventListener('change', sync);
        sync();
    }

    // ---------------- Phân công vườn ----------------
    function initGardenPicker(host) {
        const form = host.closest('form');
        const roleSelect = form?.querySelector('select[name="Role"]');
        const multiSelect = form?.querySelector('select[name="AssignedGardenIds"]');
        const singleSelect = form?.querySelector('select[name="AssignedGardenId"]');
        if (!roleSelect || !multiSelect || !singleSelect) return;
        host.dataset.bound = '1';
        form.classList.add('ugp-compact'); // cỡ chữ và khoảng cách gọn để cả form vừa hộp thoại

        let gardens = [];
        try { gardens = JSON.parse(host.dataset.options || '[]'); } catch { gardens = []; }
        gardens = gardens.map(g => ({ id: String(g.id), name: g.name || '', location: g.location || '', parcels: g.parcelCount || 0, managers: g.managers || [] })).sort(byName);
        const byId = new Map(gardens.map(g => [g.id, g]));
        const nameOf = id => byId.get(id)?.name || '';

        const multi = new Set([...multiSelect.options].filter(o => o.selected).map(o => o.value));
        const initialMulti = new Set(multi);
        let single = singleSelect.value || '';
        const initialSingle = host.dataset.originalId || single;
        let query = '';

        host.innerHTML = `<div class="ugp-box">
            <div class="ugp-head" data-ugp="head"></div>
            <div class="ugp-chips" data-ugp="chips"></div>
            <div class="ugp-combo" data-ugp="combo">
                <div class="ugp-trigger">
                    <i class="bi bi-search"></i>
                    <input type="text" data-ugp="search" autocomplete="off" spellcheck="false" role="combobox" aria-expanded="false" aria-label="Tìm và chọn vườn" />
                    <button type="button" class="ugp-caret" data-ugp-toggle aria-label="Mở hoặc đóng danh sách vườn"><i class="bi bi-chevron-down"></i></button>
                </div>
                <div class="ugp-pop" data-ugp="pop">
                    <div class="ugp-tools" data-ugp="tools"></div>
                    <div class="ugp-list" data-ugp="list" role="group" aria-label="Danh sách vườn"></div>
                    <div class="ugp-pop-foot"><span data-ugp="pop-count"></span><button type="button" class="ugp-done" data-ugp-close>Xong</button></div>
                </div>
            </div>
            <div class="ugp-summary" data-ugp="summary"></div>
        </div>
        <div class="ugp-note" data-ugp="note"></div>`;
        const part = name => host.querySelector(`[data-ugp="${name}"]`);
        const search = part('search');
        const mode = () => roleSelect.value === 'Farmer' ? 'single' : 'multi';
        const combo = part('combo');
        const pop = part('pop');

        // Danh sách vườn là một bảng nổi: chỉ mở khi bấm vào ô / mũi tên hoặc gõ tìm, bấm ra ngoài, Esc hoặc "Xong" để đóng.
        // Bảng tự mở lên trên khi phía dưới (trong hộp thoại đang cuộn) không đủ chỗ, chiều cao danh sách co theo chỗ trống.
        const scrollParent = el => {
            for (let node = el.parentElement; node && node !== document.body; node = node.parentElement) {
                const style = getComputedStyle(node);
                // Hộp thoại có vùng cuộn (overflow auto/scroll/hidden) sẽ cắt bảng nổi: lấy vùng đó làm giới hạn.
                if (/(auto|scroll|hidden)/.test(style.overflowY)) return node;
            }
            return null;
        };
        function place() {
            const trigger = combo.querySelector('.ugp-trigger').getBoundingClientRect();
            const box = scrollParent(combo)?.getBoundingClientRect() || { top: 0, bottom: window.innerHeight };
            const top = Math.max(box.top, 0);
            const bottom = Math.min(box.bottom, window.innerHeight);
            const below = bottom - trigger.bottom - 12;
            const above = trigger.top - top - 12;
            const up = below < 260 && above > below;
            combo.classList.toggle('is-up', up);
            const room = Math.max(140, (up ? above : below) - 92);
            part('list').style.maxHeight = `${Math.min(280, room)}px`;
        }
        const isOpen = () => combo.classList.contains('is-open');
        function open() {
            if (isOpen()) return;
            place(); // đo chỗ trống trước khi mở, để chính bảng nổi không làm vùng cuộn dài thêm
            combo.classList.add('is-open');
            search.setAttribute('aria-expanded', 'true');
        }
        function close() {
            if (!isOpen()) return;
            combo.classList.remove('is-open');
            search.setAttribute('aria-expanded', 'false');
            if (search.value) { search.value = ''; query = ''; render(); }
        }
        search.addEventListener('focus', open);
        search.addEventListener('click', open);
        combo.querySelector('[data-ugp-toggle]').addEventListener('click', () => {
            if (isOpen()) { close(); search.blur(); } else { search.focus(); open(); }
        });
        document.addEventListener('mousedown', event => { if (isOpen() && !combo.contains(event.target)) close(); });
        host.addEventListener('keydown', event => {
            if (event.key === 'Escape' && isOpen()) { event.preventDefault(); event.stopPropagation(); close(); search.focus(); }
        });
        window.addEventListener('resize', () => { if (isOpen()) place(); });

        const writeBack = () => {
            [...multiSelect.options].forEach(o => { o.selected = multi.has(o.value); });
            singleSelect.value = single;
            if (singleSelect.value !== single) singleSelect.value = '';
        };

        const sub = g => {
            const bits = [];
            if (g.location) bits.push(esc(g.location));
            bits.push(g.parcels ? `${g.parcels} lô` : 'chưa có lô');
            return bits.join(' · ');
        };
        const matches = g => !query || fold(g.name).includes(query) || fold(g.location).includes(query);

        function render() {
            const isMulti = mode() === 'multi';
            host.classList.toggle('is-single', !isMulti);
            if (isMulti) renderMulti(); else renderSingle();
            writeBack();
        }

        /**
         * Danh sách hiện mọi vườn khớp tìm kiếm, vườn đã chọn có dấu tích. Tích / bỏ tích chỉ cập nhật trạng thái,
         * không vẽ lại danh sách, nên dấu tích hiện ngay và vị trí cuộn giữ nguyên.
         */
        function renderMultiList() {
            const shown = gardens.filter(matches);
            part('list').innerHTML = !gardens.length ? '<div class="ugp-empty"><i class="bi bi-tree"></i>Hệ thống chưa có vườn nào.</div>'
                : !shown.length ? `<div class="ugp-empty"><i class="bi bi-search"></i>Không tìm thấy vườn khớp “${esc(search.value.trim())}”.</div>`
                : shown.map(g => `<label class="ugp-item"><input type="checkbox" data-ugp-check="${g.id}" />
                    <span class="ugp-item-text"><span class="ugp-item-name" title="${esc(g.name)}">${mark(g.name, query)}</span><span class="ugp-item-sub">${sub(g)}</span></span>
                    <span class="ugp-item-side" title="${esc(g.managers.join(', '))}">${g.managers.length ? `Đã có quản lý: ${esc(g.managers.join(', '))}` : 'Chưa có quản lý'}</span></label>`).join('');
        }

        function syncMultiList() {
            const boxes = [...part('list').querySelectorAll('[data-ugp-check]')];
            boxes.forEach(box => {
                const on = multi.has(box.dataset.ugpCheck);
                box.checked = on;
                box.closest('.ugp-item').classList.toggle('is-checked', on);
            });
            const unchecked = boxes.filter(box => !box.checked).length;
            const picked = boxes.length - unchecked;
            part('tools').innerHTML = !boxes.length ? ''
                : `<span>${query ? `${boxes.length} vườn khớp “${esc(search.value.trim())}”` : `${boxes.length} vườn`} · đã tích ${picked}</span>
                   ${unchecked > 1 ? `<button type="button" class="ugp-link" data-ugp-all>Chọn tất cả ${unchecked} vườn còn lại</button>` : ''}`;
        }

        let listOnlyState = false;
        /** Chỉ cập nhật chip, tóm tắt và dấu tích (không vẽ lại danh sách). */
        function refresh() {
            listOnlyState = true;
            render();
            listOnlyState = false;
        }

        function renderMulti() {
            const chosen = gardens.filter(g => multi.has(g.id));
            part('head').innerHTML = `<i class="bi bi-check2-square"></i><span>Đang quản lý</span><span class="ugp-count">${chosen.length} vườn</span>
                ${chosen.length ? '<button type="button" class="ugp-head-btn" data-ugp-clear>Bỏ chọn tất cả</button>' : ''}`;
            part('chips').hidden = false;
            part('chips').innerHTML = chosen.length
                ? chosen.map(g => `<span class="ugp-chip${initialMulti.has(g.id) ? '' : ' is-new'}" title="${esc(g.name)}">
                    ${initialMulti.has(g.id) ? '' : '<em>Mới</em>'}<span class="ugp-chip-name">${esc(g.name)}</span>
                    <button type="button" data-ugp-remove="${g.id}" aria-label="Bỏ vườn ${esc(g.name)}"><i class="bi bi-x"></i></button></span>`).join('')
                : '<span class="ugp-empty-inline">Chưa phân công vườn nào. Tích ở danh sách bên dưới để thêm.</span>';

            search.placeholder = 'Thêm vườn: bấm để chọn hoặc gõ tên, địa điểm...';
            part('pop-count').textContent = `Đang chọn ${chosen.length} vườn`;
            if (!listOnlyState) renderMultiList();
            syncMultiList();

            const added = gardens.filter(g => multi.has(g.id) && !initialMulti.has(g.id)).map(g => g.name);
            const removed = gardens.filter(g => !multi.has(g.id) && initialMulti.has(g.id)).map(g => g.name);
            const summary = part('summary');
            summary.hidden = !added.length && !removed.length;
            summary.innerHTML = `<i class="bi bi-arrow-left-right"></i><span>Khi lưu:
                ${added.length ? `<b class="is-add" title="${esc(added.join(', '))}">+${added.length} vườn mới</b>` : ''}
                ${added.length && removed.length ? ' · ' : ''}
                ${removed.length ? `<b class="is-remove" title="${esc(removed.join(', '))}">−${removed.length} vườn bỏ (${esc(listNames(removed))})</b>` : ''}</span>`;
            part('note').hidden = true;
        }

        function renderSingle() {
            part('head').innerHTML = `<i class="bi bi-geo-alt"></i><span>Vườn hiện tại</span>
                ${single ? `<span class="ugp-count ugp-count-name" title="${esc(nameOf(single))}">${esc(nameOf(single))}</span><button type="button" class="ugp-head-btn" data-ugp-unassign>Bỏ phân công</button>`
                         : '<span class="ugp-count is-empty">Chưa phân công</span>'}`;
            part('chips').hidden = true;
            search.placeholder = single ? 'Đổi vườn: bấm để chọn hoặc gõ tên...' : 'Chọn vườn cho nông hộ: bấm hoặc gõ tên...';
            part('pop-count').textContent = single ? `Đang chọn: ${nameOf(single)}` : 'Chưa chọn vườn';
            const shown = gardens.filter(matches);
            part('tools').innerHTML = query ? `<span>${shown.length} vườn khớp “${esc(search.value.trim())}”</span>` : '';
            part('list').innerHTML = !gardens.length ? '<div class="ugp-empty"><i class="bi bi-tree"></i>Hệ thống chưa có vườn nào.</div>'
                : !shown.length ? `<div class="ugp-empty"><i class="bi bi-search"></i>Không tìm thấy vườn khớp “${esc(search.value.trim())}”.</div>`
                : shown.map(g => `<label class="ugp-item${g.id === single ? ' is-selected' : ''}"><input type="radio" name="ugp-single-${host.dataset.uid}" data-ugp-pick="${g.id}" ${g.id === single ? 'checked' : ''} />
                    <span class="ugp-item-text"><span class="ugp-item-name" title="${esc(g.name)}">${mark(g.name, query)}</span><span class="ugp-item-sub">${sub(g)}</span></span>
                    ${g.id === single ? '<span class="ugp-item-side is-on">Đang chọn</span>' : ''}</label>`).join('');

            const summary = part('summary');
            const changed = single !== (initialSingle || '');
            summary.hidden = !changed;
            summary.innerHTML = `<i class="bi bi-arrow-left-right"></i><span>Khi lưu: ${
                initialSingle && single ? `chuyển từ <b>${esc(nameOf(initialSingle))}</b> sang <b class="is-add">${esc(nameOf(single))}</b>`
                : single ? `phân công vào <b class="is-add">${esc(nameOf(single))}</b>`
                : `bỏ phân công khỏi <b class="is-remove">${esc(nameOf(initialSingle))}</b>`}</span>`;
            const note = part('note');
            note.hidden = false;
            note.innerHTML = '<i class="bi bi-info-circle"></i><span>Nông hộ chỉ thuộc <b>một</b> vườn. Khi chọn vườn khác, hệ thống sẽ hỏi xác nhận bỏ vườn cũ trước khi lưu.</span>';
        }

        host.addEventListener('change', event => {
            const check = event.target.closest('[data-ugp-check]');
            if (check) {
                if (check.checked) multi.add(check.dataset.ugpCheck); else multi.delete(check.dataset.ugpCheck);
                refresh();
                return;
            }
            const pick = event.target.closest('[data-ugp-pick]');
            if (pick) { single = pick.dataset.ugpPick; render(); close(); }
        });
        host.addEventListener('click', event => {
            const remove = event.target.closest('[data-ugp-remove]');
            if (remove) { multi.delete(remove.dataset.ugpRemove); refresh(); return; }
            if (event.target.closest('[data-ugp-clear]')) { multi.clear(); refresh(); return; }
            if (event.target.closest('[data-ugp-all]')) {
                gardens.filter(g => !multi.has(g.id) && matches(g)).forEach(g => multi.add(g.id));
                refresh();
                return;
            }
            if (event.target.closest('[data-ugp-unassign]')) { single = ''; render(); return; }
            if (event.target.closest('[data-ugp-close]')) close();
        });
        // Enter trong ô tìm kiếm không được gửi form.
        search.addEventListener('keydown', event => {
            if (event.key === 'Enter') event.preventDefault();
            if (event.key === 'ArrowDown') { event.preventDefault(); open(); part('list').querySelector('input')?.focus(); }
        });
        let timer = null;
        search.addEventListener('input', () => {
            clearTimeout(timer);
            open();
            timer = setTimeout(() => { query = fold(search.value); render(); }, 120);
        });
        roleSelect.addEventListener('change', () => { query = ''; search.value = ''; combo.classList.remove('is-open'); render(); });
        render();
    }

    let uid = 0;
    function initAll() {
        document.querySelectorAll('[data-user-role-picker]:not([data-bound])').forEach(initRolePicker);
        document.querySelectorAll('[data-garden-picker]:not([data-bound])').forEach(host => {
            host.dataset.uid = String(++uid);
            initGardenPicker(host);
        });
    }

    // interactions.js gọi window.initChoices() sau khi nạp form vào hộp thoại: chạy thêm initAll ngay sau đó.
    const original = window.initChoices;
    window.initChoices = function () {
        if (typeof original === 'function') original.apply(this, arguments);
        initAll();
    };
    window.initUserGardenPicker = initAll;
    document.addEventListener('DOMContentLoaded', initAll);
    document.addEventListener('shown.bs.modal', initAll);
    document.addEventListener('igms:init-choices', initAll);
    if (document.readyState !== 'loading') initAll();
})();
