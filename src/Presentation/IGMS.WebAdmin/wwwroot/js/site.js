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

// Dark Mode Toggle Logic
document.addEventListener('DOMContentLoaded', () => {
    const toggleBtn = document.getElementById('darkModeToggle');
    if (toggleBtn) {
        // Load theme from localStorage
        const currentTheme = localStorage.getItem('theme') || 'light';
        document.documentElement.setAttribute('data-theme', currentTheme);
        updateToggleIcon(currentTheme);

        toggleBtn.addEventListener('click', () => {
            let theme = document.documentElement.getAttribute('data-theme');
            if (theme === 'dark') {
                theme = 'light';
            } else {
                theme = 'dark';
            }
            document.documentElement.setAttribute('data-theme', theme);
            localStorage.setItem('theme', theme);
            updateToggleIcon(theme);
        });
    }

    function updateToggleIcon(theme) {
        const icon = document.querySelector('#darkModeToggle i');
        if (icon) {
            if (theme === 'dark') {
                icon.className = 'bi bi-sun-fill fs-6 text-warning';
            } else {
                icon.className = 'bi bi-moon-stars fs-6 text-secondary';
            }
        }
    }
});
