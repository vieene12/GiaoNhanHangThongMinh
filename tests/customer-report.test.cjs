const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync('Views/Customer/Index.cshtml', 'utf8');
const functions = source.slice(source.indexOf('    function localDate('), source.indexOf('    function onCustomDateChange('));
assert.ok(functions.includes('function applyQuickDateFilter'));
assert.ok(source.includes('var codVal = item.SoTienCOD;'));
for (const [today, choice, from, to] of [
    ['2026-01-15T12:00:00', 'last-month', '2025-12-01', '2025-12-31'],
    ['2028-02-15T12:00:00', 'this-month', '2028-02-01', '2028-02-29'],
    ['2026-11-30T12:00:00', 'this-month', '2026-11-01', '2026-11-30'],
]) {
    const fields = { 'filter-from-date': {}, 'filter-to-date': {} };
    const RealDate = Date;
    const context = {
        Date: class extends RealDate { constructor(...args) { super(...(args.length ? args : [today])); } },
        document: { getElementById: id => fields[id] },
        filterAndCalculate() {},
    };
    vm.createContext(context);
    vm.runInContext(functions + `\napplyQuickDateFilter('${choice}');`, context);
    assert.equal(fields['filter-from-date'].value, from);
    assert.equal(fields['filter-to-date'].value, to);
}
console.log('Customer report: COD source, year boundary, leap year and current month passed.');
