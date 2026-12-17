(function () {
    var table = document.querySelector('.norm-editor-table table');
    if (!table) return;
    var filter = document.getElementById('normEditorFilter');
    var changedOnly = document.getElementById('normEditorChangedOnly');
    var rows = Array.prototype.slice.call(table.querySelectorAll('tr[data-editor-row]'));
    function original(row) { var o = row.querySelector('input[name^="me_o_"]'); return o ? o.value : ''; }
    function current(row) {
        var s = row.querySelectorAll('select');
        return (s[0] ? s[0].value : '') + '|' + (s[1] ? s[1].value : '');
    }
    function refresh(row) {
        var changed = current(row) !== original(row);
        row.classList.toggle('norm-editor-changed', changed);
        var reason = row.querySelector('input[name^="me_r_"]');
        if (reason) reason.classList.toggle('norm-editor-needs-reason', changed && reason.value.trim().length < 5);
        return changed;
    }
    function apply() {
        var text = (filter && filter.value || '').toLowerCase();
        rows.forEach(function (row) {
            var changed = refresh(row);
            var matches = !text || row.textContent.toLowerCase().indexOf(text) >= 0 ||
                Array.prototype.some.call(row.querySelectorAll('select'), function (s) { return s.options[s.selectedIndex] && s.options[s.selectedIndex].text.toLowerCase().indexOf(text) >= 0; });
            var important = row.hasAttribute('data-unmapped') || changed;
            row.style.display = matches && (!changedOnly || !changedOnly.checked || important) ? '' : 'none';
        });
    }
    table.addEventListener('change', apply);
    table.addEventListener('input', function (e) { if (e.target.name && e.target.name.indexOf('me_r_') === 0) refresh(e.target.closest('tr')); });
    if (filter) filter.addEventListener('input', apply);
    if (changedOnly) changedOnly.addEventListener('change', apply);
    apply();
})();
