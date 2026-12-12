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
        a.href = url;
        a.download = 'relatorio-infinity-' + new Date().toISOString().slice(0, 10) + '.xls';
        document.body.appendChild(a);
        a.click();
        a.remove();
        URL.revokeObjectURL(url);
    }

    function exportPdf(table) {
        const win = window.open('', '_blank');
        if (!win) { window.alert('Permita pop-ups para gerar o PDF.'); return; }
        const style = [...document.querySelectorAll('link[rel="stylesheet"]')].map(x => x.outerHTML).join('');
        const clone = table.cloneNode(true);
        clone.querySelectorAll('[hidden]').forEach(x => x.removeAttribute('hidden'));
        clone.querySelectorAll('[data-no-export]').forEach(x => x.remove());
        win.document.write('<!doctype html><html><head><meta charset="utf-8"><title>Relatório Infinity</title>' + style +
            '<style>body{padding:24px;font-family:Arial;color:#172b45}h2{margin:0 0 18px;color:#155d9d}table{width:100%;border-collapse:collapse;font-size:11px}th,td{border:1px solid #cbd8e6;padding:7px;text-align:left}thead{display:table-header-group}tr{break-inside:avoid}@media print{body{padding:0}}</style></head><body><h2>Relatório - Infinity</h2>' + clone.outerHTML + '</body></html>');
        win.document.close();
        win.focus();
        setTimeout(() => win.print(), 350);
    }

    function setup(table) {
        if (initialized.has(table) || !table.querySelector('tbody') || table.closest('.pagina-formulario, [data-no-table-tools], form')) return;
        initialized.add(table);
        const body = table.tBodies[0];
        let rows = Array.from(body.rows);
        let currentPage = 0;
        let pageSize = 10;

        const tableHost = table.closest('.table-responsive') || table;
        const hostParent = tableHost.parentNode;
        const shell = document.createElement('section');
        shell.className = 'infinity-table-shell';
        shell.setAttribute('aria-label', 'Tabela de dados');
        hostParent.insertBefore(shell, tableHost);
        shell.appendChild(tableHost);
        const toolbar = document.createElement('div');
        toolbar.className = 'infinity-table-toolbar';
        toolbar.innerHTML = `
            <div class="infinity-table-controls">
                <label class="infinity-page-size">
                    <span class="infinity-control-caption">Exibir</span>
                    <select aria-label="Quantidade de resultados por página">
                        ${pageSizes.map(n => `<option value="${n}" ${n === 10 ? 'selected' : ''}>${n}</option>`).join('')}
                    </select>
                    <span class="infinity-control-caption">por página</span>
                </label>
                <span class="infinity-result-count" aria-live="polite"></span>
            </div>
            <div class="infinity-export-wrap">
                <button type="button" class="infinity-export-button" aria-expanded="false">
                    <span class="infinity-export-icon" aria-hidden="true">⇩</span>
                    <span>Exportar</span>
                    <span class="infinity-export-arrow" aria-hidden="true">⌄</span>
                </button>
                <div class="infinity-export-menu" role="menu" hidden>
                    <button type="button" role="menuitem" data-format="pdf"><span aria-hidden="true">▤</span><span><strong>Exportar PDF</strong><small>Documento para impressão</small></span></button>
                    <button type="button" role="menuitem" data-format="excel"><span aria-hidden="true">▦</span><span><strong>Exportar Excel</strong><small>Planilha compatível</small></span></button>
                </div>
            </div>`;
        shell.insertBefore(toolbar, tableHost);

        const select = toolbar.querySelector('select');
        const menu = toolbar.querySelector('.infinity-export-menu');
        const exportButton = toolbar.querySelector('.infinity-export-button');
        const resultCount = toolbar.querySelector('.infinity-result-count');
        const pager = document.createElement('div');
        pager.className = 'infinity-pagination';
        shell.appendChild(pager);

        function render() {
            rows = Array.from(body.rows);
            const pages = Math.max(1, Math.ceil(rows.length / pageSize));
            currentPage = Math.min(currentPage, pages - 1);
            rows.forEach((row, i) => {
                row.hidden = i < currentPage * pageSize || i >= (currentPage + 1) * pageSize;
            });
            const first = rows.length ? currentPage * pageSize + 1 : 0;
            const last = Math.min((currentPage + 1) * pageSize, rows.length);
            resultCount.textContent = `${rows.length} resultado(s)`;
            pager.innerHTML = `
                <span class="infinity-pagination-summary">Exibindo <strong>${first}–${last}</strong> de <strong>${rows.length}</strong> registro(s)</span>
                <div class="infinity-pagination-actions">
                    <button type="button" aria-label="Página anterior" ${currentPage === 0 ? 'disabled' : ''} data-step="-1">‹</button>
                    <span>Página <strong>${currentPage + 1}</strong> de <strong>${pages}</strong></span>
                    <button type="button" aria-label="Próxima página" ${currentPage >= pages - 1 ? 'disabled' : ''} data-step="1">›</button>
                </div>`;
        }

        select.addEventListener('change', () => {
            pageSize = Number(select.value);
            currentPage = 0;
            render();
        });
        pager.addEventListener('click', e => {
            const button = e.target.closest('button[data-step]');
            if (!button || button.disabled) return;
            currentPage += Number(button.dataset.step);
            render();
        });
        exportButton.addEventListener('click', () => {
            const open = menu.hidden;
            menu.hidden = !open;
            exportButton.classList.toggle('open', open);
            exportButton.setAttribute('aria-expanded', String(open));
        });
        menu.addEventListener('click', e => {
            const button = e.target.closest('button[data-format]');
            if (!button) return;
            menu.hidden = true;
            exportButton.classList.remove('open');
            exportButton.setAttribute('aria-expanded', 'false');
            if (button.dataset.format === 'excel') exportExcel(table);
            else exportPdf(table);
        });
        document.addEventListener('click', e => {
            if (!toolbar.contains(e.target)) {
                menu.hidden = true;
                exportButton.classList.remove('open');
                exportButton.setAttribute('aria-expanded', 'false');
            }
        });
        new MutationObserver(() => render()).observe(body, { childList: true });
        render();
    }

    function scan(root) {
        if (root.matches && root.matches('table')) setup(root);
        if (root.querySelectorAll) root.querySelectorAll('table').forEach(setup);
    }

    document.addEventListener('DOMContentLoaded', () => {
        scan(document);
        new MutationObserver(records => records.forEach(record => record.addedNodes.forEach(node => {
            if (node.nodeType === 1) scan(node);
        }))).observe(document.body, { childList: true, subtree: true });
    });

    window.infinityTableTools = window.infinityTableTools || {};
    window.infinityTableTools.exportGroup = function (elementId, format, fileName) {
        const source = document.getElementById(elementId);
        if (!source) {
            window.alert('Não foi possível localizar os dados para exportação.');
            return;
        }

        const clone = source.cloneNode(true);
        clone.querySelectorAll('[data-no-export], button, input, select, textarea, .infinity-table-toolbar, .infinity-pagination')
            .forEach(element => element.remove());
        clone.querySelectorAll('[hidden]').forEach(element => element.removeAttribute('hidden'));

        const safeName = String(fileName || 'relatorio-infinity').replace(/[^a-z0-9_-]/gi, '-');
        const title = source.querySelector('h2, h3, h4, h5')?.textContent?.trim() || 'Relatório Infinity';
        const styles = [...document.querySelectorAll('link[rel="stylesheet"]')]
            .map(link => link.outerHTML).join('');
        const exportStyles = '<style>body{padding:24px;font-family:Arial,sans-serif;color:#172b45}' +
            'h2,h3,h4,h5{margin:18px 0 10px;color:#155d9d}table{width:100%;border-collapse:collapse;' +
            'font-size:11px;margin:8px 0 20px}th,td{border:1px solid #cbd8e6;padding:7px;text-align:left}' +
            'thead{display:table-header-group}tr{break-inside:avoid}#' + elementId + '{width:100%}' +
            '@media print{body{padding:0}}</style>';
        const html = '<!doctype html><html><head><meta charset="utf-8"><title>' +
            title.replace(/[<>&"]/g, '') + '</title>' + styles + exportStyles +
            '</head><body>' + clone.outerHTML + '</body></html>';

        if (format === 'excel') {
            const blob = new Blob(['\ufeff', html], { type: 'application/vnd.ms-excel;charset=utf-8;' });
            const url = URL.createObjectURL(blob);
            const anchor = document.createElement('a');
            anchor.href = url;
            anchor.download = safeName + '.xls';
            document.body.appendChild(anchor);
            anchor.click();
            anchor.remove();
            URL.revokeObjectURL(url);
            return;
        }

        const printWindow = window.open('', '_blank');
        if (!printWindow) {
            window.alert('Permita pop-ups para gerar o PDF.');
            return;
        }
        printWindow.document.write(html);
        printWindow.document.close();
        printWindow.focus();
        setTimeout(() => printWindow.print(), 350);
    };
})();
