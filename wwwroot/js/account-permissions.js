for (const actions of document.querySelectorAll('.staff-account-actions')) {
    const buttons = actions.querySelectorAll('button[aria-controls]');
    for (const button of buttons) {
        button.addEventListener('click', () => {
            const open = button.getAttribute('aria-expanded') === 'false';
            for (const item of buttons) {
                const expanded = item === button && open;
                item.setAttribute('aria-expanded', String(expanded));
                document.getElementById(item.getAttribute('aria-controls')).hidden = !expanded;
            }
        });
    }
}

for (const role of document.querySelectorAll('select[name="role"]')) {
    const permissions = role.form.querySelector('.account-permissions');
    const fields = permissions.querySelectorAll('select');
    const staffValues = Array.from(fields, field => role.value === 'Admin' ? 'None' : field.value);

    function updatePermissions() {
        const admin = role.value === 'Admin';
        fields.forEach((field, index) => {
            if (admin && !permissions.disabled) staffValues[index] = field.value;
            field.value = admin ? 'Manage' : staffValues[index];
        });
        permissions.disabled = admin;
    }

    if (role.value === 'Admin') permissions.disabled = true;
    role.addEventListener('change', updatePermissions);
    updatePermissions();
}
