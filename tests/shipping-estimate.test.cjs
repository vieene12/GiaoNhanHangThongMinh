const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const fields = {};
const context = { window: {}, document: {
    addEventListener() {}, getElementById: id => fields[id] ??= { value: '', innerText: '' },
}, Intl, getProvisionalTotals: () => ({ totalWeightKg: 3, totalValue: 0 }) };
vm.createContext(context);
vm.runInContext(fs.readFileSync('wwwroot/js/site.js', 'utf8'), context);
const view = fs.readFileSync('Views/Customer/CreateOrder.cshtml', 'utf8');
vm.runInContext(view.slice(view.indexOf('function calculateAllTotals()'), view.indexOf('function updatePaymentSide(method)')), context);

for (const [sender, receiver, code, expected] of [
    ['TP. Hồ Chí Minh', 'Hà Nội', '01', 35000],
    ['Hà Nội', 'TP. Hồ Chí Minh', '79', 35000],
    ['TP. Hồ Chí Minh', 'Đà Nẵng', '48', 33900],
    ['Hà Nội', 'Hải Phòng', '31', 32800],
    ['', '', '', 32800],
]) {
    fields['sender-info-select'] = { selectedIndex: 0, options: [{ dataset: { province: sender } }] };
    fields['addr-province-name'] = { value: receiver };
    fields['addr-province'] = { value: code };
    context.calculateAllTotals();
    assert.equal(fields['pricing-express-fee'].innerText, expected.toLocaleString('vi-VN') + ' đ');
}
console.log('Shipping estimates: province names, real sender address, three routes and fallback passed.');

context.document.getElementsByName = () => [{ checked: true, value: 'CURRENT' }];
fields['wrapper-district'] = { style: {} };
context.loadProvinces = async () => {};
context.updateCombinedAddress = () => {};
vm.runInContext(view.slice(view.indexOf('async function onAddressTypeChange()'),
    view.indexOf('async function onProvinceChange()')), context);
fields['addr-province-name'].value = 'Hà Nội';
context.onAddressTypeChange().then(() => {
    for (const field of ['province', 'district', 'ward']) {
        assert.equal(fields[`addr-${field}-code`].value, '');
        assert.equal(fields[`addr-${field}-name`].value, '');
    }
    assert.equal(fields['pricing-express-fee'].innerText, '32.800 đ');
    console.log('Address mode reset clears the old province before recalculating.');
}).catch(error => { console.error(error); process.exitCode = 1; });
