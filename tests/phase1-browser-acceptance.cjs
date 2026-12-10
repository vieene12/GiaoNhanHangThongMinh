// Run against the isolated copy created by Phase1CopyAcceptanceTests only.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium } = require(path.join(process.env.TEMP, 'sdms-browser-acceptance/node_modules/playwright-core'));
const fixture = JSON.parse(fs.readFileSync(path.join(process.env.TEMP, 'sdms-acceptance-fixture.json'), 'utf8'));
assert.match(fixture.database, /^SDMS_Acceptance_[a-f0-9]+$/);
const base = 'http://127.0.0.1:5198';
const artifacts = path.resolve('docs/verification/phase1-ui');
fs.mkdirSync(artifacts, { recursive: true });

(async () => {
  const browser = await chromium.launch({ executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe', headless: true });
  try {
    const errors = [];
    async function login(role) {
      const context = await browser.newContext({ baseURL: base, viewport: { width: 1440, height: 1000 } });
      const page = await context.newPage();
      page.on('pageerror', error => errors.push(`${role}: ${error.message}`));
      await page.goto('/Identity/Account/Login');
      await page.locator('[name="Input.Identifier"]').fill(`ui-${role.toLowerCase()}@sdms.local`);
      await page.locator('[name="Input.Password"]').fill(fixture.password);
      await page.locator('button[type="submit"]').click();
      await page.waitForURL(url => !url.pathname.includes('/Login'));
      assert.ok(!page.url().includes('AccessDenied'), role);
      return page;
    }
    async function check(page, url, denied = false) {
      const response = await page.goto(url);
      assert.equal(response.status(), 200, `${url}: ${response.status()}`);
      assert.equal(page.url().includes('AccessDenied'), denied, `${url}: ${page.url()}`);
      assert.ok(!(await page.locator('body').innerText()).includes('An unhandled exception'));
    }
    async function post(page, source, action, fields) {
      await check(page, source);
      const token = await page.locator('[name="__RequestVerificationToken"]').first().inputValue();
      const response = await page.request.post(action, action === '/Shipper/ConfirmDelivery' ? { multipart: { ...fields, nguoiNhanThucTe: 'Acceptance recipient', codThucThu: '50000', proofImageFile: { name: 'proof.png', mimeType: 'image/png', buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jU1sAAAAASUVORK5CYII=', 'base64') }, __RequestVerificationToken: token } } : { form: { ...fields, __RequestVerificationToken: token } });
      assert.equal(response.status(), 200, `${action}: ${response.status()}`);
      assert.ok(!/AccessDenied|\/Login/.test(response.url()), action);
      return response.text();
    }
    const admin = await login('Admin'), customer = await login('Customer'), shipper = await login('Shipper');
    await post(shipper, '/Shipper/Operations', '/Shipper/CheckIn', { maPhanCongCa: 'UI_PC' });
    for (const url of ['/Admin/Index','/Admin/Staff','/Admin/DeliveryAssignments','/Admin/WarehouseTransfers','/Warehouse/Index','/Warehouse/Inventory','/Warehouse/DeliveryHandover','/Warehouse/Transfers']) await check(admin, url);
    for (const url of ['/Customer/Index','/Customer/Orders','/Customer/CreateOrder']) await check(customer, url);
    for (const url of ['/Shipper/Index','/Shipper/WorkSchedule','/Shipper/MyDeliveries','/Shipper/DeliveryHistory','/InterWarehouse/Index']) await check(shipper, url);
    for (const [page, urls] of [[admin,['/Shipper/MyDeliveries','/InterWarehouse/Index']], [customer,['/Warehouse/Index','/Admin/Index','/InterWarehouse/Index']], [shipper,['/Warehouse/Index','/Warehouse/DeliveryHandover','/Admin/Index','/Customer/Orders']]])
      for (const url of urls) await check(page, url, true);
    await check(shipper, '/Shipper/Index');
    assert.equal(await shipper.locator('a[href="/Warehouse/Index"]').count(), 0);
    await shipper.screenshot({ path: path.join(artifacts, 'shipper.png'), fullPage: true });
    await check(customer, '/Customer/CreateOrder');
    await customer.screenshot({ path: path.join(artifacts, 'customer.png'), fullPage: true });
    const orderIds = [];
    for (let i = 0; i < 2; i++) {
      await post(customer, '/Customer/CreateOrder', '/Customer/CreateOrder', {
        TenNguoiNhan: `Acceptance recipient ${i}`, SoDienThoaiNguoiNhan: '0900011122',
        DiaChiNguoiNhan: 'Quận 1, TP. Hồ Chí Minh', AddressDetail: 'Acceptance address',
        SoTienCOD: '50000', HinhThucThanhToan: 'COD', 'manualItems[0].TenHangHoa': 'Acceptance parcel',
        'manualItems[0].KhoiLuong': '1', 'manualItems[0].SoLuong': '1'
      });
      await check(customer, '/Customer/Orders');
      const links = await customer.locator('a[href*="/Customer/Track/"]').evaluateAll(links => links.map(a => a.getAttribute('href')));
      const id = links.map(x => x.split('/').pop()).find(id => !orderIds.includes(id));
      assert.ok(id, 'Created order must appear in customer list'); orderIds.push(id);
      await check(admin, `/Warehouse/ReceiveOrder/${id}`);
      if (await admin.locator('form[action="/Warehouse/ConfirmInspection"]').count()) {
        // The same handover regression remains runnable after warehouse phase 2.
        await admin.locator('[name="MaKhoHang"]').selectOption('UI_K1');
        await admin.locator('[name="ViTri"]').fill('Acceptance shelf');
        await admin.locator('[name="SoKien"]').fill('2');
        await admin.locator('[name="KhoiLuong"]').fill('1');
        await admin.locator('[name="BaoBi"]').fill('Nguyên vẹn');
        await admin.locator('[name="TinhTrang"]').fill('Bình thường');
        await admin.locator('form[action="/Warehouse/ConfirmInspection"] button[type="submit"]').click();
        await admin.waitForURL(url => url.pathname.startsWith('/Warehouse/Operations'));
        continue;
      }
      await admin.locator('[name="maKhoHang"]').selectOption('UI_K1');
      await admin.locator('[name="viTri"]').fill('Acceptance shelf');
      await admin.locator('[name="soLuongKienHang"]').fill('2');
      await admin.locator('[name="khoiLuongThucTe"]').fill('1');
      await admin.locator('form[action="/Warehouse/ConfirmReceipt"] button[type="submit"]').click();
      await admin.waitForURL('**/Warehouse');
    }
    const [delivery, transfer] = orderIds;
    await post(admin, '/Admin/DeliveryAssignments', '/Admin/AssignDelivery', { maDonHang: delivery, maNhanVien: 'UI_SHIPPER', maTuyen: 'UI_ROUTE' });
    await check(admin, '/Warehouse/DeliveryHandover');
    await admin.screenshot({ path: path.join(artifacts, 'admin-handover.png'), fullPage: true });
    const row = admin.locator('tr').filter({ hasText: delivery });
    const journey = await row.locator('[name="maHanhTrinh"]').inputValue();
    await row.locator('button[type="submit"]').click();
    await admin.waitForLoadState('domcontentloaded');
    await check(shipper, '/Shipper/MyDeliveries');
    const received = await post(shipper, '/Shipper/MyDeliveries', '/Shipper/ScanToPickUp', { maHanhTrinh: journey, soKienThucNhan: '2' });
    assert.ok(!received.includes('Chờ Admin xuất kho</span>'), 'Admin export completed');
    await check(shipper, '/Shipper/MyDeliveries');
    const batch = await shipper.locator('form[action="/Shipper/StartDeliveryBatch"] [name="maDotGiaoHang"]').inputValue();
    await post(shipper, '/Shipper/MyDeliveries', '/Shipper/StartDeliveryBatch', { maDotGiaoHang: batch });
    await post(shipper, `/Shipper/UpdateStatus/${journey}`, '/Shipper/ConfirmDelivery', { maHanhTrinh: journey, isSuccess: 'true', note: 'Acceptance delivered', viTriHienTai: 'Recipient address' });
    await check(customer, `/Customer/Track/${delivery}`);
    assert.ok((await customer.locator('body').innerText()).includes('Giao hàng thành công'));
    await post(admin, '/Admin/DeliveryAssignments', '/Admin/CloseDeliveryBatch', { maDotGiaoHang: batch });
    await post(admin, '/Admin/WarehouseTransfers', '/Admin/CreateWarehouseTransfer', { maDonHang: transfer, maKhoDich: 'UI_K2', maShipperLienKho: 'UI_SHIPPER' });
    await post(admin, '/Warehouse/Transfers', '/Warehouse/ConfirmTransferExport', { maDonHang: transfer });
    await post(shipper, '/InterWarehouse/Index', '/InterWarehouse/AcceptTransfer', { maDonHang: transfer, soKienThucNhan: '2' });
    await post(shipper, '/InterWarehouse/Index', '/InterWarehouse/ConfirmHandover', { maDonHang: transfer, soKienThucNhan: '2' });
    await post(admin, '/Warehouse/Transfers', '/Warehouse/ConfirmTransferReceipt', { maDonHang: transfer, viTri: 'Destination shelf', soKienThucNhan: '2' });
    await check(admin, '/Warehouse/Inventory');
    assert.ok((await admin.locator('body').innerText()).includes(transfer));
    assert.deepEqual(errors, []);
    fs.writeFileSync(path.join(artifacts, 'result.json'), JSON.stringify({ database: fixture.database, delivery, transfer, journey, batch, passed: true, pageErrors: errors }, null, 2));
    console.log('PASS: real login, three-role navigation, direct URL denial, customer create, Admin receipt/export, Shipper delivery, transfer source/pickup/handover/destination; no page errors.');
  } finally { await browser.close(); }
})().catch(error => { console.error(error.message); process.exitCode = 1; });

