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

// Regression checks for CreateOrder submit validation (CURRENT vs LEGACY), weight rounding, and option matching.
const submitAlerts = [];
let submittedCount = 0;
const appendedInputs = [];
const regFields = {
    'create-order-form': { submit: () => { submittedCount++; } },
    'agreement-checkbox': { checked: true },
    'SoDienThoaiNguoiNhan': { value: '0912345678' },
    'TenNguoiNhan': { value: 'Nguyen Van A' },
    'addr-house': { value: '25 Le Loi' },
    'addr-province': { value: '79' },
    'addr-district': { value: '' },
    'addr-ward': { value: '26734' },
    'total-weight-hidden': { value: '0.13' },
    'post-products-data-container': { innerHTML: '', appendChild: el => appendedInputs.push(el) },
};
const regCtx = {
    alert: msg => submitAlerts.push(msg),
    document: {
        getElementById: id => regFields[id] ?? null,
        createElement: () => ({}),
    },
    apiAddressType: 'CURRENT',
    manualItems: [{ id: 1, name: 'Ao so mi', weightG: 125, qty: 1, price: 0 }, { id: 2, name: 'Tem', weightG: 5, qty: 1, price: 0 }],
};
vm.createContext(regCtx);
vm.runInContext(view.slice(view.indexOf('function syncInputsForSubmit()'), view.indexOf('// Volumetric Weight Calculation')), regCtx);
vm.runInContext(view.slice(view.indexOf('function normalizeViJs(str)'), view.indexOf('async function parseSmartAddress()')), regCtx);
vm.runInContext(view.slice(view.indexOf('function notifyCreateOrder('), view.indexOf('// Initialize triggers')), regCtx);

// 1. CURRENT mode (2-tier) allows empty district and rounds weights to 2 decimals.
regCtx.submitCreateOrderForm();
assert.equal(submittedCount, 1);
assert.equal(submitAlerts.length, 0);
const weightInputs = appendedInputs.filter(el => el.name.endsWith('.KhoiLuong')).map(el => el.value);
assert.deepEqual(weightInputs, ['0.13', '0.01']);

// 2. LEGACY mode (3-tier) still requires district.
regCtx.apiAddressType = 'LEGACY';
regCtx.submitCreateOrderForm();
assert.equal(submittedCount, 1);
assert.equal(submitAlerts.length, 1);

// 3. selectMatchingOption matches zero-padded code "01" -> "1" and prefers exact/boundary "Phường 1" over "Phường 10".
const provSel = { value: '', options: [{ value: '', text: 'Chọn' }, { value: '1', text: 'Thành phố Hà Nội' }] };
assert.equal(regCtx.selectMatchingOption(provSel, 'Hà Nội', '01'), true);
assert.equal(provSel.value, '1');

const wardSel = {
    value: '',
    options: [
        { value: '', text: 'Chọn' },
        { value: '10', text: 'Phường 10 - Quận 1' },
        { value: '1', text: 'Phường 1 - Quận 1' },
    ],
};
assert.equal(regCtx.selectMatchingOption(wardSel, 'Phường 1 - Quận 1', null), true);
assert.equal(wardSel.value, '1');
console.log('CreateOrder submit, weight rounding, and address option matching regressions passed.');
