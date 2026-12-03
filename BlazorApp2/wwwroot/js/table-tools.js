(function () {
    const initialized = new WeakSet();
    const pageSizes = [10, 25, 50, 100];

    function exportExcel(table) {
        const clone = table.cloneNode(true);
        clone.querySelectorAll('[hidden]').forEach(x => x.removeAttribute('hidden'));
        clone.querySelectorAll('[data-no-export]').forEach(x => x.remove());
        const html = '<html><head><meta charset="utf-8"></head><body>' + clone.outerHTML + '</body></html>';
        const blob = new Blob(['\ufeff', html], { type: 'application/vnd.ms-excel;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url; a.download = 'tabela-infinity-' + new Date().toISOString().slice(0,10) + '.xls';
        document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(url);
    }

    function exportPdf(table) {
        const win = window.open('', '_blank');
        if (!win) { window.alert('Permita pop-ups para gerar o PDF.'); return; }
        const style = [...document.querySelectorAll('link[rel="stylesheet"]')].map(x => x.outerHTML).join('');
        const exportTable = table.cloneNode(true);
        exportTable.querySelectorAll('[hidden]').forEach(x => x.removeAttribute('hidden'));
        win.document.write('<!doctype html><html><head><meta charset="utf-8"><title>Exportação Infinity</title>' + style +
            '<style>body{padding:24px;font-family:Arial}table{width:100%;border-collapse:collapse}th,td{border:1px solid #bbb;padding:7px;text-align:left}thead{display:table-header-group}tr{break-inside:avoid}@media print{body{padding:0}}</style></head><body><h2>Relatório - Infinity</h2>' + exportTable.outerHTML + '</body></html>');
        win.document.close(); win.focus();
        setTimeout(() => { win.print(); }, 350);
    }

    function setup(table) {
        if (initialized.has(table) || !table.querySelector('tbody')) return;
        initialized.add(table);
        const body = table.tBodies[0];
        const rows = Array.from(body.rows);


        const toolbar = document.createElement('div');
        toolbar.className = 'infinity-table-toolbar';
        toolbar.innerHTML = '<div class="infinity-page-size"><span>Mostrar</span><select aria-label="Quantidade de resultados">' +
            pageSizes.map(n => `<option value="${n}" ${n===10?'selected':''}>${n}</option>`).join('') +
            '</select><span>resultados</span></div><div class="infinity-export-wrap"><button type="button" class="infinity-export-button">Exportar <span class="infinity-export-arrow">⌄</span></button><div class="infinity-export-menu" hidden><button type="button" data-format="pdf">⇩ Exportar PDF</button><button type="button" data-format="excel">⇩ Exportar Excel</button></div></div>';
        table.parentNode.insertBefore(toolbar, table);
        const select = toolbar.querySelector('select');
        const menu = toolbar.querySelector('.infinity-export-menu');
        const exportButton = toolbar.querySelector('.infinity-export-button');
        let currentPage = 0, pageSize = 10;
        const pager = document.createElement('div');
        pager.className = 'infinity-pagination';
        table.parentNode.insertBefore(pager, table.nextSibling);

        function render() {
            const pages = Math.max(1, Math.ceil(rows.length / pageSize));
            currentPage = Math.min(currentPage, pages - 1);
            rows.forEach((row, i) => row.hidden = i < currentPage * pageSize || i >= (currentPage + 1) * pageSize);
            pager.innerHTML = `<span>${rows.length ? currentPage*pageSize+1 : 0}–${Math.min((currentPage+1)*pageSize,rows.length)} de ${rows.length}</span><div><button type="button" ${currentPage===0?'disabled':''} data-step="-1">‹</button><span>Página ${currentPage+1} de ${pages}</span><button type="button" ${currentPage>=pages-1?'disabled':''} data-step="1">›</button></div>`;
        }
        select.addEventListener('change', () => { pageSize = Number(select.value); currentPage = 0; render(); });
        pager.addEventListener('click', e => {
            const b = e.target.closest('button[data-step]');
            if (!b || b.disabled) return;
            currentPage += Number(b.dataset.step); render();
        });
        exportButton.addEventListener('click', () => { menu.hidden = !menu.hidden; exportButton.classList.toggle('open', !menu.hidden); });
        menu.addEventListener('click', e => {
            const b = e.target.closest('button[data-format]');
            if (!b) return;
            menu.hidden = true; exportButton.classList.remove('open');
            if (b.dataset.format === 'excel') exportExcel(table); else exportPdf(table);
        });
        document.addEventListener('click', e => { if (!toolbar.contains(e.target)) { menu.hidden = true; exportButton.classList.remove('open'); } });
        render();
    }

    function scan(root) {
        if (root.matches && root.matches('table')) setup(root);
        root.querySelectorAll && root.querySelectorAll('table').forEach(setup);
    }
    document.addEventListener('DOMContentLoaded', () => {
        scan(document);
        new MutationObserver(records => records.forEach(record => record.addedNodes.forEach(node => {
            if (node.nodeType === 1) scan(node);
        }))).observe(document.body, { childList: true, subtree: true });
    });
})();
