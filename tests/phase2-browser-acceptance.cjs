const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium, fixture, artifacts, base } = require('./acceptance-env.cjs')('phase2');
fs.mkdirSync(artifacts, { recursive: true });

(async () => {
  const browser = await chromium.launch({ executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe', headless: true });
  const errors = [];
  try {
    async function login(role) {
      const context = await browser.newContext({ baseURL: base, viewport: { width: 1440, height: 1000 } });
      const page = await context.newPage(); page.on('pageerror', error => errors.push(error.message));
      await page.goto('/Identity/Account/Login');
      await page.locator('[name="Input.Identifier"]').fill(`ui-${role.toLowerCase()}@sdms.local`);
      await page.locator('[name="Input.Password"]').fill(fixture.password);
      await page.locator('button[type="submit"]').click(); await page.waitForURL(url => !url.pathname.includes('/Login'));
      return page;
    }
    async function go(page, url) { const r = await page.goto(url); assert.equal(r.status(), 200, url); assert.ok(!/AccessDenied|\/Login/.test(page.url()), url); }
    async function post(page, source, action, data) {
      await go(page, source);
      const token = await page.locator('[name="__RequestVerificationToken"]').first().inputValue();
      const r = await page.request.post(action, { form: { ...data, __RequestVerificationToken: token } });
      assert.equal(r.status(), 200, `${action}: ${r.status()}`); assert.ok(!/AccessDenied|\/Login/.test(r.url()), action);
      return (await r.text()).replace(/&#x([a-f0-9]+);/gi, (_, hex) => String.fromCodePoint(parseInt(hex, 16)))
        .replace(/&#([0-9]+);/g, (_, value) => String.fromCodePoint(Number(value)));
    }
    const admin = await login('Admin'), customer = await login('Customer'), shipper = await login('Shipper');
    const checkIn = await post(shipper, '/Shipper/Operations', '/Shipper/CheckIn', { maPhanCongCa: 'UI_PC' });
    assert.ok(checkIn.includes('Đã check-in, lưu thời gian thực tế.'), 'Shipper check-in must succeed before assignment');
    async function create(kg = 1) {
      await post(customer, '/Customer/CreateOrder', '/Customer/CreateOrder', { TenNguoiNhan: 'Phase 2 recipient', SoDienThoaiNguoiNhan: '0900011122',
        DiaChiNguoiNhan: 'TP. Hồ Chí Minh', AddressDetail: 'Phase 2 address', SoTienCOD: '0', HinhThucThanhToan: 'COD',
        'manualItems[0].TenHangHoa': 'Phase 2 test parcel', 'manualItems[0].KhoiLuong': `${kg}`, 'manualItems[0].SoLuong': '1',
        PhiGiaoHang: '1', PhiTamTinh: '1', PhiChinhThuc: '1', KhoiLuongTinhCuoc: '0.01' });
      await go(customer, '/Customer/Orders');
      return (await customer.locator('a[href*="/Customer/Track/"]').first().getAttribute('href')).split('/').pop();
    }
    async function inspect(id, kg, result = 'Đạt', held = true, category = 'XL_THUONG', version = 0) {
      await go(admin, `/Warehouse/ReceiveOrder/${id}`);
      await admin.locator('[name="MaKhoHang"]').selectOption('UI_K1');
      await admin.locator('[name="ViTri"]').fill('Phase 2 shelf'); await admin.locator('[name="SoKien"]').fill(held ? '2' : '0');
      await admin.locator('[name="KhoiLuong"]').fill(`${kg}`); await admin.locator('[name="BaoBi"]').fill('Đã kiểm tra bao bì');
      await admin.locator('[name="TinhTrang"]').fill(result === 'Đạt' ? 'Nguyên vẹn' : 'Bao bì hư hỏng');
      await admin.locator('[name="MaPhanLoaiHang"]').selectOption(category); await admin.locator('[name="KetQua"]').selectOption(result);
      await admin.locator('[name="DaGiuHang"]').selectOption(`${held}`); await admin.locator('[name="GhiChu"]').fill('Biên bản nghiệm thu: kiểm đếm thực tế');
      await admin.locator('[name="LuuYXuLy"]').fill('Giữ thẳng, không xếp chồng');
      await admin.screenshot({ path: path.join(artifacts, 'inspection-desktop.png'), fullPage: true });
      await admin.locator('form[action="/Warehouse/ConfirmInspection"] button').click();
      await admin.waitForLoadState('domcontentloaded');
      assert.ok(admin.url().includes('/Warehouse/Operations'), `Inspection result ${admin.url()}: ${(await admin.locator('body').innerText()).slice(0, 1800)}`);
      assert.ok(!(await admin.locator('body').innerText()).includes('Thông tin kiểm định chưa hợp lệ'));
    }
    const increased = await create(); await inspect(increased, 3, 'Đạt', true, 'XL_DEVO');
    await go(customer, '/Customer/Fees');
    const section = customer.locator('section').filter({ hasText: increased });
    assert.ok((await section.innerText()).includes('16.800')); assert.ok((await section.innerText()).includes('32.800'));
    await customer.screenshot({ path: path.join(artifacts, 'customer-fee.png'), fullPage: true });
    const blocked = await post(admin, '/Admin/DeliveryAssignments', '/Admin/AssignDelivery', { maDonHang: increased, maNhanVien: 'UI_SHIPPER', maTuyen: 'UI_ROUTE' });
    assert.ok(blocked.includes('chưa được khách chấp thuận phí tăng'));
    const stale = await post(customer, '/Customer/Fees', '/Customer/ConfirmFee', { id: increased, revision: '0', accept: 'true' });
    assert.ok(stale.includes('Mức phí đã thay đổi'));
    await go(customer, '/Customer/Fees'); await customer.locator('section').filter({ hasText: increased }).locator('button[value="true"]').click();
    await customer.waitForLoadState('domcontentloaded');
    const assigned = await post(admin, '/Admin/DeliveryAssignments', '/Admin/AssignDelivery', { maDonHang: increased, maNhanVien: 'UI_SHIPPER', maTuyen: 'UI_ROUTE' });
    assert.ok(!assigned.includes('alert-danger'), 'Assignment must succeed after fee approval and check-in');
    await go(admin, '/Warehouse/DeliveryHandover');
    const row = admin.locator('tr').filter({ hasText: increased }); const journey = await row.locator('[name="maHanhTrinh"]').inputValue();
    await row.locator('button').click(); await admin.waitForLoadState('domcontentloaded');
    await go(customer, `/Customer/Track/${increased}`);
    assert.ok(!(await customer.locator('body').innerText()).includes('đã nhận bàn giao kiện hàng'), 'Pending export is still Admin custody');
    await go(shipper, '/Shipper/MyDeliveries');
    const details = shipper.locator('details').filter({ hasText: increased }); await details.locator('summary').click();
    assert.ok((await details.innerText()).includes('Hàng dễ vỡ')); assert.ok((await details.innerText()).includes('không xếp chồng'));
    await shipper.screenshot({ path: path.join(artifacts, 'shipper-handling.png'), fullPage: true });
    await post(shipper, '/Shipper/MyDeliveries', '/Shipper/RefusePickup', { maHanhTrinh: journey, soKien: '1', lyDo: 'Thiếu kiện, chưa nhận hàng' });
    await post(admin, '/Warehouse/DeliveryHandover', '/Warehouse/RecallDeliveryExport', { maHanhTrinh: journey, soKienThucNhan: '1', ghiChu: 'Admin kiểm đếm thiếu 1 kiện, tạm giữ' });
    await go(admin, `/Warehouse/Operations?code=${increased}`); assert.ok((await admin.locator('body').innerText()).includes('Tạm giữ tại kho'));
    await post(admin, '/Warehouse/Operations', '/Warehouse/ReturnAtCounter', { maDonHang: increased, soKien: '1', ghiChu: 'Người gửi nhận lại theo biên bản thiếu kiện' });

    const declined = await create(); await inspect(declined, 3);
    await go(customer, '/Customer/Fees'); await customer.locator('section').filter({ hasText: declined }).locator('button[value="false"]').click();
    await customer.waitForLoadState('domcontentloaded');
    await post(admin, '/Warehouse/Operations', '/Warehouse/ReturnAtCounter', { maDonHang: declined, soKien: '2', ghiChu: 'Người gửi ký nhận hàng do không đồng ý phí' });
    await go(customer, `/Customer/Track/${declined}`);
    await customer.screenshot({ path: path.join(artifacts, 'customer-returned.png'), fullPage: true });
    assert.ok((await customer.locator('body').innerText()).toLocaleLowerCase('vi-VN').includes('đã trả người gửi tại kho'), `Returned tracking text: ${(await customer.locator('body').innerText()).slice(-2200)}`);

    const held = await create(); await inspect(held, 1, 'Tạm giữ');
    const refused = await create(); await inspect(refused, 0, 'Từ chối', false, 'XL_CAM');
    await go(admin, `/Warehouse/Operations?code=${refused}`); assert.ok((await admin.locator('body').innerText()).includes('Người gửi giữ hàng; kho không giữ'));
    const reduced = await create(3); await inspect(reduced, 1, 'Đạt', true, 'XL_LONG');
    await go(customer, '/Customer/Fees'); assert.ok((await customer.locator('section').filter({ hasText: reduced }).innerText()).includes('Phí đã giảm'));
    await post(admin, '/Admin/WarehouseTransfers', '/Admin/CreateWarehouseTransfer', { maDonHang: reduced, maKhoDich: 'UI_K2', maShipperLienKho: 'UI_SHIPPER' });
    await post(admin, '/Warehouse/Transfers', '/Warehouse/ConfirmTransferExport', { maDonHang: reduced });
    await go(shipper, '/InterWarehouse'); assert.ok((await shipper.locator('body').innerText()).includes('Hàng chất lỏng'));
    await post(shipper, '/InterWarehouse', '/InterWarehouse/AcceptTransfer', { maDonHang: reduced, soKienThucNhan: '2' });
    await post(shipper, '/InterWarehouse', '/InterWarehouse/ConfirmHandover', { maDonHang: reduced, soKienThucNhan: '2' });
    await post(admin, '/Warehouse/Transfers', '/Warehouse/ConfirmTransferReceipt', { maDonHang: reduced, viTri: 'Destination', soKienThucNhan: '2' });
    await go(admin, '/Warehouse/History'); await admin.screenshot({ path: path.join(artifacts, 'history.png'), fullPage: true });
    await go(admin, '/Admin/AuditLogs'); assert.ok((await admin.locator('body').innerText()).includes('Acceptance Customer'), 'Customer decision audit shows the authenticated actor');
    await admin.setViewportSize({ width: 390, height: 844 }); await go(admin, `/Warehouse/ReceiveOrder/${held}`);
    await admin.evaluate(async () => { await document.fonts.ready; await Promise.all(document.getAnimations().filter(a => a.effect?.getTiming().iterations !== Infinity).map(a => a.finished.catch(() => {}))); });
    assert.ok(await admin.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1), 'No horizontal form overflow on mobile');
    await admin.screenshot({ path: path.join(artifacts, 'inspection-mobile.png'), fullPage: true });
    assert.deepEqual(errors, []);
    fs.writeFileSync(path.join(artifacts, 'result.json'), JSON.stringify({ passed: true, database: fixture.database,
      increased, declined, held, refused, reduced, pageErrors: errors }, null, 2));
    console.log('PASS: inspection UI, server fee against tampering, approval export gate, customer acceptance/decline, holds/refusal without custody, Shipper refusal, recall evidence, counter return, fee reduction, classification across transfers and mobile layout.');
  } finally { await browser.close(); }
})().catch(error => { console.error(error.stack); process.exitCode = 1; });
