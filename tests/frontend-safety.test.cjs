const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const context = {
    window: {}, document: { addEventListener() {} },
    resultPanel: { innerHTML: '' },
};
vm.createContext(context);
vm.runInContext(fs.readFileSync('wwwroot/js/site.js', 'utf8'), context);
const payload = '<img src=x onerror="alert(1)"> & \'quoted\'';
const encoded = '&lt;img src=x onerror=&quot;alert(1)&quot;&gt; &amp; &#39;quoted&#39;';
assert.equal(context.window.escapeHtml(payload), encoded);
assert.equal(context.window.escapeHtml(null), '');

const warehouse = fs.readFileSync('Views/Warehouse/Index.cshtml', 'utf8');
vm.runInContext(warehouse.slice(warehouse.indexOf('function renderOrderDetails(order)'),
    warehouse.indexOf('function renderError(message)')), context);
context.renderOrderDetails({
    maDonHang: 'DH_TEST', trangThai: 'Mới tạo', nguoiGui: payload, nguoiNhan: payload,
    diaChiNhan: payload, items: [{ tenHangHoa: payload, soLuong: 1, khoiLuong: 1 }],
});
assert.ok(!context.resultPanel.innerHTML.includes(payload));
assert.equal(context.resultPanel.innerHTML.split(encoded).length - 1, 4);

const createOrder = fs.readFileSync('Views/Customer/CreateOrder.cshtml', 'utf8');
const catalogContainer = { innerHTML: '', appendChild(node) { this.child = node; } };
context.document.getElementById = () => catalogContainer;
context.document.createElement = () => ({ innerHTML: '', children: [], appendChild(node) { this.children.push(node); } });
vm.runInContext(createOrder.slice(createOrder.indexOf('function renderCatalogGoods(goodsList)'),
    createOrder.indexOf('function filterCatalogGoods()')), context);
context.renderCatalogGoods([{ id: 'HH_TEST', name: payload, dimensions: payload,
    description: payload, category: payload, weightG: 1000 }]);
const catalogHtml = catalogContainer.child.children[0].innerHTML;
assert.ok(!catalogHtml.includes(payload));
assert.equal(catalogHtml.split(encoded).length - 1, 4);
console.log('Frontend safety: warehouse and catalog render untrusted values as text.');
