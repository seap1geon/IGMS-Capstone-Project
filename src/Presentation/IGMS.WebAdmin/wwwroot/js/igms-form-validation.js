/*
 * IGMS – kiểm tra dữ liệu nhập cho các trang FarmManager.
 * Thay bong bóng mặc định của trình duyệt ("Please fill out this field", "Value must be...")
 * bằng thông báo tiếng Việt của IGMS: hiện ngay dưới từng ô sai, tóm tắt số ô cần sửa ở đầu form,
 * hiện tất cả lỗi cùng lúc và tự xóa khi người dùng sửa đúng.
 *
 * Dùng thêm trong HTML (tùy chọn):
 *   data-igms-label="..."                 tên ô dùng trong câu báo (mặc định lấy từ <label>)
 *   data-igms-msg-required / -min / -max / -type / -step / -pattern   câu báo riêng cho từng loại lỗi
 *   data-igms-less-than="TênÔKhác"        giá trị ô này phải nhỏ hơn ô kia (ví dụ ngưỡng bật < ngưỡng dừng)
 *   data-igms-less-than-msg="..."         câu báo cho ràng buộc trên
 *   form[data-igms-native-validation]     bỏ qua form này
 */
(() => {
    const ERROR_CLASS = 'igms-field-error';
    const SUMMARY_CLASS = 'igms-form-summary';
    const INVALID_CLASS = 'igms-invalid';
    const nf = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 6 });

    const managed = form => form instanceof HTMLFormElement && !form.hasAttribute('data-igms-native-validation');
    const fieldsOf = form => [...form.elements].filter(el => el.willValidate && !['submit', 'button', 'reset', 'hidden'].includes(el.type));

    function adopt(root) {
        (root.querySelectorAll ? root.querySelectorAll('form') : []).forEach(form => {
            if (managed(form)) form.noValidate = true;
        });
        if (root instanceof HTMLFormElement && managed(root)) root.noValidate = true;
    }

    function labelOf(el) {
        if (el.dataset.igmsLabel) return el.dataset.igmsLabel;
        let text = '';
        if (el.id) text = document.querySelector(`label[for="${CSS.escape(el.id)}"]`)?.textContent || '';
        if (!text) text = el.closest('label')?.textContent || '';
        if (!text) text = el.getAttribute('aria-label') || '';
        if (!text) {
            let node = el.parentElement;
            for (let depth = 0; node && depth < 3 && !text; depth++, node = node.parentElement) {
                text = node.querySelector(':scope > label, :scope > .form-label')?.textContent || '';
            }
        }
        if (!text) text = el.placeholder || '';
        text = text.replace(/\*/g, '').replace(/\s+/g, ' ').trim();
        return text || 'ô này';
    }
    // "Tên vườn" -> "tên vườn" (giữ nguyên chữ viết tắt như "URL", "IoT").
    const isUpper = ch => !!ch && ch === ch.toLocaleUpperCase('vi') && ch !== ch.toLocaleLowerCase('vi');
    const lower = text => isUpper(text.charAt(1)) ? text : text.charAt(0).toLocaleLowerCase('vi') + text.slice(1);
    const number = value => { const n = Number(value); return Number.isFinite(n) ? nf.format(n) : value; };
    function dateText(value) {
        if (!value) return value;
        const today = new Date();
        const iso = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-${String(today.getDate()).padStart(2, '0')}`;
        if (value === iso) return 'hôm nay';
        const [y, m, d] = value.split('-');
        return d && m && y ? `${d}/${m}/${y}` : value;
    }

    function messageFor(el) {
        const v = el.validity;
        const label = labelOf(el);
        const L = label.charAt(0).toLocaleUpperCase('vi') + label.slice(1);
        const l = lower(label);
        const custom = key => el.dataset[`igmsMsg${key}`];
        const isDate = ['date', 'datetime-local', 'month', 'time'].includes(el.type);
        const hasMin = el.min !== '' && el.min != null;
        const hasMax = el.max !== '' && el.max != null;

        if (v.customError) return el.validationMessage;
        if (v.valueMissing) {
            if (custom('Required')) return custom('Required');
            if (el.tagName === 'SELECT' || el.type === 'radio') return `Vui lòng chọn ${l}.`;
            if (el.type === 'checkbox') return `Vui lòng đánh dấu ${l}.`;
            if (el.type === 'file') return 'Vui lòng chọn tệp.';
            return `Vui lòng nhập ${l}.`;
        }
        if (v.badInput) return isDate ? `${L} chưa đúng ngày.` : `${L} phải là số.`;
        if (v.typeMismatch) {
            if (custom('Type')) return custom('Type');
            if (el.type === 'url') return 'Nhập đường link đầy đủ, bắt đầu bằng https:// (ví dụ https://moh.gov.vn/...).';
            if (el.type === 'email') return 'Email chưa đúng dạng, ví dụ ten@igms.vn.';
            return `${L} chưa đúng định dạng.`;
        }
        if (v.rangeUnderflow || v.rangeOverflow) {
            const key = v.rangeUnderflow ? 'Min' : 'Max';
            if (custom(key)) return custom(key);
            if (isDate) return v.rangeUnderflow ? `${L} không được trước ${dateText(el.min)}.` : `${L} không được sau ${dateText(el.max)}.`;
            if (v.rangeUnderflow && Number(el.min) > 0 && Number(el.min) < 1 && !hasMax) return `${L} phải lớn hơn 0.`;
            if (hasMin && hasMax) return `${L} phải từ ${number(el.min)} đến ${number(el.max)}.`;
            return v.rangeUnderflow ? `${L} phải từ ${number(el.min)} trở lên.` : `${L} không được vượt quá ${number(el.max)}.`;
        }
        if (v.stepMismatch) {
            if (custom('Step')) return custom('Step');
            return Number(el.step || 1) === 1 ? `${L} phải là số nguyên.` : `${L} chỉ nhận bước ${number(el.step)}.`;
        }
        if (v.tooShort) return `${L} cần ít nhất ${el.minLength} ký tự.`;
        if (v.tooLong) return `${L} tối đa ${el.maxLength} ký tự.`;
        if (v.patternMismatch) return custom('Pattern') || el.title || `${L} chưa đúng định dạng.`;
        return `${L} chưa hợp lệ.`;
    }

    // Ràng buộc giữa hai ô, ví dụ ngưỡng bật tưới phải nhỏ hơn ngưỡng dừng.
    function applyCrossRules(form) {
        form.querySelectorAll('[data-igms-less-than]').forEach(el => {
            const other = form.elements.namedItem(el.dataset.igmsLessThan);
            if (el.__igmsCross) { el.setCustomValidity(''); el.__igmsCross = false; }
            if (!other || el.value === '' || other.value === '') return;
            const a = Number(el.value), b = Number(other.value);
            if (Number.isFinite(a) && Number.isFinite(b) && a >= b && !el.validity.customError) {
                el.setCustomValidity(el.dataset.igmsLessThanMsg || `${labelOf(el)} phải nhỏ hơn ${lower(labelOf(other))}.`);
                el.__igmsCross = true;
            }
        });
    }

    function anchorOf(el) {
        // Đặt câu báo sau wrapper Choices.js hoặc nhóm ô (.input-group...) để không làm vỡ bố cục.
        const choicesWrap = el.closest('.choices');
        if (choicesWrap) return choicesWrap;
        const group = el.closest('.input-group, .form-check, .form-floating');
        if (group) return group;
        // Ô nằm trong một hàng flex/grid cùng đơn vị hoặc nút (ví dụ "m²", "cây"): đặt câu báo dưới cả hàng.
        const parent = el.parentElement;
        if (parent && parent !== el.form && !parent.querySelector('label')) {
            const style = getComputedStyle(parent);
            const rowFlex = style.display.includes('flex') && !style.flexDirection.startsWith('column');
            if (rowFlex || style.display.includes('grid')) return parent;
        }
        return el;
    }
    function clearField(el) {
        el.classList.remove(INVALID_CLASS);
        el.removeAttribute('aria-invalid');
        const anchor = anchorOf(el);
        if (anchor !== el) anchor.classList.remove('igms-invalid-box');
        const next = anchor.nextElementSibling;
        if (next?.classList.contains(ERROR_CLASS) && next.dataset.for === (el.name || el.id)) next.remove();
    }
    function showField(el, message) {
        clearField(el);
        el.classList.add(INVALID_CLASS);
        el.setAttribute('aria-invalid', 'true');
        const box = document.createElement('div');
        box.className = ERROR_CLASS;
        box.dataset.for = el.name || el.id;
        box.id = `igms-err-${Math.random().toString(36).slice(2, 9)}`;
        const icon = document.createElement('i');
        icon.className = 'bi bi-exclamation-circle';
        icon.setAttribute('aria-hidden', 'true');
        const text = document.createElement('span');
        text.textContent = message;
        box.append(icon, text);
        const anchor = anchorOf(el);
        // Ô có khung chung với đơn vị (m², cây): tô đỏ cả khung.
        if (anchor !== el && !anchor.matches('.input-group, .form-check, .form-floating')) anchor.classList.add('igms-invalid-box');
        anchor.insertAdjacentElement('afterend', box);
        el.setAttribute('aria-describedby', box.id);
    }
    function updateSummary(form, count) {
        let summary = form.querySelector(`:scope .${SUMMARY_CLASS}`);
        if (count < 2) { summary?.remove(); return; }
        if (!summary) {
            summary = document.createElement('div');
            summary.className = SUMMARY_CLASS;
            summary.setAttribute('role', 'alert');
            const host = form.querySelector('.modal-body') || form;
            host.prepend(summary);
        }
        summary.innerHTML = '<i class="bi bi-exclamation-circle" aria-hidden="true"></i><span></span>';
        summary.querySelector('span').textContent = `Còn ${count} ô cần sửa trước khi lưu. Ô đầu tiên bị lỗi đã được chọn sẵn.`;
    }

    function validate(form, { focus = true } = {}) {
        applyCrossRules(form);
        const fields = fieldsOf(form);
        let firstInvalid = null;
        let count = 0;
        const seenRadio = new Set();
        fields.forEach(el => {
            if (el.type === 'radio') { if (seenRadio.has(el.name)) return; seenRadio.add(el.name); }
            if (el.checkValidity()) { clearField(el); return; }
            count++;
            showField(el, messageFor(el));
            firstInvalid ??= el;
        });
        updateSummary(form, count);
        if (firstInvalid && focus) {
            const choicesWrap = firstInvalid.closest('.choices');
            const scrollTarget = choicesWrap || firstInvalid;
            scrollTarget.scrollIntoView({ block: 'center', behavior: 'smooth' });
            const focusTarget = choicesWrap?.querySelector('[tabindex], input:not([type="hidden"])') || choicesWrap || firstInvalid;
            focusTarget.focus?.({ preventScroll: true });
        }
        return count === 0;
    }

    // Kiểm tra trước mọi xử lý submit khác của trang (capture), kể cả hộp xác nhận.
    document.addEventListener('submit', event => {
        const form = event.target;
        if (!managed(form)) return;
        if (!validate(form)) {
            event.preventDefault();
            event.stopImmediatePropagation();
        }
    }, true);

    // Trang gọi reportValidity()/checkValidity(): chặn bong bóng trình duyệt, hiện lỗi kiểu IGMS.
    let pending = null;
    document.addEventListener('invalid', event => {
        const form = event.target.form;
        if (!managed(form)) return;
        event.preventDefault();
        if (pending) return;
        pending = requestAnimationFrame(() => { pending = null; validate(form); });
    }, true);

    // Sửa đến đâu, xóa lỗi đến đó (chỉ với ô đã từng báo lỗi).
    const recheck = event => {
        const el = event.target;
        const form = el.form;
        if (!managed(form) || !el.classList?.contains(INVALID_CLASS) && !form.querySelector(`.${INVALID_CLASS}`)) return;
        applyCrossRules(form);
        form.querySelectorAll(`.${INVALID_CLASS}, [data-igms-less-than]`).forEach(field => {
            if (field.checkValidity()) clearField(field);
            else if (field === el || field.classList.contains(INVALID_CLASS)) showField(field, messageFor(field));
        });
        updateSummary(form, form.querySelectorAll(`.${INVALID_CLASS}`).length);
    };
    document.addEventListener('input', recheck);
    document.addEventListener('change', recheck);

    // Mở lại modal: xóa lỗi cũ.
    document.addEventListener('hidden.bs.modal', event => {
        event.target.querySelectorAll?.('form').forEach(form => {
            form.querySelectorAll(`.${INVALID_CLASS}`).forEach(clearField);
            form.querySelector(`.${SUMMARY_CLASS}`)?.remove();
        });
    });

    adopt(document);
    new MutationObserver(records => records.forEach(record => record.addedNodes.forEach(node => {
        if (node.nodeType === 1) adopt(node);
    }))).observe(document.documentElement, { childList: true, subtree: true });

    window.igmsValidateForm = validate;
})();
