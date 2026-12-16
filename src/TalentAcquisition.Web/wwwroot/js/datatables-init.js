(function (window) {
    'use strict';

    function parseOrder(table) {
        var value = table.getAttribute('data-datatable-order');
        if (!value) return [[0, 'asc']];

        try {
            var order = JSON.parse(value);
            return Array.isArray(order) ? order : [[0, 'asc']];
        } catch {
            return [[0, 'asc']];
        }
    }

    function initTable(table) {
        var $ = window.jQuery;
        if (!table.id || $.fn.dataTable.isDataTable(table)) return;

        $(table).find('tbody tr[data-dt-empty]').remove();

        var options = {
            pageLength: 10,
            lengthMenu: [[10, 20, 25, 50, 100], [10, 20, 25, 50, 100]],
            order: parseOrder(table),
            responsive: true,
            autoWidth: false,
            columnDefs: [{ targets: 'no-sort', orderable: false, searchable: false }],
            language: {
                search: '',
                searchPlaceholder: 'Search records',
                lengthMenu: 'Show _MENU_ entries',
                info: 'Showing _START_ to _END_ of _TOTAL_ entries',
                infoFiltered: ' (filtered from _MAX_ total entries)',
                infoEmpty: 'Showing 0 to 0 of 0 entries',
                zeroRecords: 'No matching records found',
                emptyTable: 'No records available',
                paginate: { previous: 'Previous', next: 'Next' }
            }
        };

        var dataTable = $(table).DataTable(options);
        var filterSelector = table.getAttribute('data-datatable-filter-selector');
        if (filterSelector) {
            document.querySelectorAll(filterSelector).forEach(function (filter) {
                filter.addEventListener('change', function () {
                    var column = dataTable.column(Number(filter.dataset.dtFilterColumn));
                    var value = filter.value;
                    var expression = value ? value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') : '';
                    column.search(expression, true, false).draw();
                });
            });
        }
    }

    function init() {
        var $ = window.jQuery;
        if (!$ || !$.fn || !$.fn.DataTable) return false;

        $('table[data-datatable]').each(function () { initTable(this); });
        return true;
    }

    function start() {
        if (init()) return;

        if (!window.__dataTablesRetryCount) window.__dataTablesRetryCount = 0;
        if (window.__dataTablesRetryCount++ < 50) window.setTimeout(start, 100);
        else console.error('DataTables could not start after waiting for jQuery and the DataTables library.');
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start);
    else start();
    window.addEventListener('load', start);
})(window);
