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
