const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium, fixture, artifacts, base } = require('./acceptance-env.cjs')('phase3');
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
      await post(customer, '/Customer/CreateOrder', '/Customer/CreateOrder', { TenNguoiNhan: 'Phase 3 recipient', SoDienThoaiNguoiNhan: '0900011122',
        DiaChiNguoiNhan: 'TP. Hồ Chí Minh', AddressDetail: 'Phase 3 address', SoTienCOD: '0', HinhThucThanhToan: 'COD',
        'manualItems[0].TenHangHoa': 'Phase 3 test parcel', 'manualItems[0].KhoiLuong': `${kg}`, 'manualItems[0].SoLuong': '1',
        PhiGiaoHang: '1', PhiTamTinh: '1', PhiChinhThuc: '1', KhoiLuongTinhCuoc: '0.01' });
      await go(customer, '/Customer/Orders');
      return (await customer.locator('a[href*="/Customer/Track/"]').first().getAttribute('href')).split('/').pop();
    }
    async function inspect(id, kg, result = 'Đạt', held = true, category = 'XL_THUONG', version = 0) {
      await go(admin, `/Warehouse/ReceiveOrder/${id}`);
      await admin.locator('[name="MaKhoHang"]').selectOption('UI_K1');
      await admin.locator('[name="ViTri"]').fill('Phase 3 shelf'); await admin.locator('[name="SoKien"]').fill(held ? '2' : '0');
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
    const order = await create(); await inspect(order, 1);
    const assignment = { maDonHang: order, maNhanVien: 'UI_SHIPPER', maTuyen: 'UI_ROUTE' };
    const proof = { name: 'proof.png', mimeType: 'image/png', buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jU1sAAAAASUVORK5CYII=', 'base64') };
    async function assign(returning = false) {
      const assigned = await post(admin, '/Admin/DeliveryAssignments', returning ? '/Admin/AssignSenderReturn' : '/Admin/AssignDelivery', assignment);
      assert.ok(!assigned.includes('alert-danger'), 'Assignment must succeed before warehouse export');
      await go(admin, '/Warehouse/DeliveryHandover');
      const row = admin.locator('tr').filter({ hasText: order }).filter({ has: admin.locator('[name="maHanhTrinh"]') });
      const journey = await row.locator('[name="maHanhTrinh"]').inputValue();
      await row.locator('button[type="submit"]').click(); await admin.waitForLoadState('domcontentloaded');
      return journey;
    }
    async function batchId() {
      await go(shipper, '/Shipper/MyDeliveries');
      return shipper.locator('form[action="/Shipper/StartDeliveryBatch"] [name="maDotGiaoHang"]').inputValue();
    }
    async function finish(journey, success) {
      await go(shipper, `/Shipper/UpdateStatus/${journey}`);
      const token = await shipper.locator('[name="__RequestVerificationToken"]').first().inputValue();
      const r = await shipper.request.post('/Shipper/ConfirmDelivery', { multipart: { maHanhTrinh: journey, isSuccess: String(success), note: 'Customer unavailable', viTriHienTai: 'Test delivery location', nguoiNhanThucTe: 'Sender recipient', proofImageFile: proof, __RequestVerificationToken: token } });
      assert.equal(r.status(), 200); assert.ok(!/AccessDenied|Login/.test(r.url()));
    }
    async function giveBack(journey) {
      await post(shipper, '/Shipper/Operations', '/Shipper/RequestWarehouseReturn', { maHanhTrinh: journey, lyDo: 'Counted physical return' });
      await go(admin, '/Warehouse/TaskReturns');
      const section = admin.locator('section').filter({ hasText: order }).filter({ has: admin.locator('form') });
      const handover = await section.locator('[name="maBanGiao"]').inputValue();
      const missing = await post(admin, '/Warehouse/TaskReturns', '/Warehouse/ReceiveTaskReturn', { maBanGiao: handover, soKien: '1', viTri: 'Return shelf', ghiChu: 'One of two parcels' });
      assert.ok(missing.includes('kiện') && missing.includes(order));
      await go(admin, '/Warehouse/TaskReturns');
      assert.equal(await admin.locator(`form input[value="${handover}"]`).count(), 1, 'Short receipt did not close handover');
      await admin.screenshot({ path: path.join(artifacts, 'warehouse-count.png'), fullPage: true });
      await post(admin, '/Warehouse/TaskReturns', '/Warehouse/ReceiveTaskReturn', { maBanGiao: handover, soKien: '2', viTri: 'Return shelf', ghiChu: 'Admin counted both parcels' });
      await go(admin, '/Warehouse/TaskReturns');
      assert.equal(await admin.locator(`form input[value="${handover}"]`).count(), 0);
    }
    // Received but not started: cannot close; warehouse responsibility transfers only after counting.
    let journey = await assign();
    await post(shipper, '/Shipper/MyDeliveries', '/Shipper/ScanToPickUp', { maHanhTrinh: journey, soKienThucNhan: '1' });
    let batch = await batchId();
    await post(shipper, '/Shipper/MyDeliveries', '/Shipper/StartDeliveryBatch', { maDotGiaoHang: batch });
    await go(shipper, '/Shipper/MyDeliveries');
    assert.equal(await shipper.locator('form[action="/Shipper/StartDeliveryBatch"]').count(), 1, 'Cannot start before full pickup');
    await post(shipper, '/Shipper/MyDeliveries', '/Shipper/ScanToPickUp', { maHanhTrinh: journey, soKienThucNhan: '2' });
    await post(admin, '/Admin/DeliveryAssignments', '/Admin/CloseDeliveryBatch', { maDotGiaoHang: batch });
    await giveBack(journey);
    await post(admin, '/Admin/DeliveryAssignments', '/Admin/CloseDeliveryBatch', { maDotGiaoHang: batch });
    for (let attempt = 1; attempt <= 3; attempt++) {
      journey = await assign();
      await post(shipper, '/Shipper/MyDeliveries', '/Shipper/ScanToPickUp', { maHanhTrinh: journey, soKienThucNhan: '2' });
      batch = await batchId();
      await post(shipper, '/Shipper/MyDeliveries', '/Shipper/StartDeliveryBatch', { maDotGiaoHang: batch });
      await finish(journey, false); await giveBack(journey);
      await post(admin, '/Admin/DeliveryAssignments', '/Admin/CloseDeliveryBatch', { maDotGiaoHang: batch });
    }
    await go(customer, `/Customer/Track/${order}`);
    assert.ok((await customer.locator('body').innerText()).toLocaleLowerCase('vi-VN').includes('chờ hoàn người gửi'));
    journey = await assign(true);
    await post(shipper, '/Shipper/MyDeliveries', '/Shipper/ScanToPickUp', { maHanhTrinh: journey, soKienThucNhan: '2' });
    batch = await batchId(); await post(shipper, '/Shipper/MyDeliveries', '/Shipper/StartDeliveryBatch', { maDotGiaoHang: batch });
    await finish(journey, true);
    await post(admin, '/Admin/DeliveryAssignments', '/Admin/CloseDeliveryBatch', { maDotGiaoHang: batch });
    await go(customer, `/Customer/Track/${order}`);
    assert.ok((await customer.locator('body').innerText()).toLocaleLowerCase('vi-VN').includes('đã hoàn người gửi'));
    await customer.screenshot({ path: path.join(artifacts, 'sender-return-history.png'), fullPage: true });
    await post(shipper, '/Shipper/Operations', '/Shipper/CheckOut', { maPhanCongCa: 'UI_PC' });
    // Phase 4: close goods independently, then count money before ordinary shift closure.
    await go(shipper, '/Cod');
    const outstanding = await shipper.locator('form[action="/Cod/Declare"] select').first().locator('option').evaluateAll(options => options.filter(o=>o.value).map(o=>({id:o.value,amount:Number(o.textContent.split(' — còn kê khai ')[1].replace(/\D/g,''))/100})));
    for(const cash of outstanding) {
      const key=require('node:crypto').randomUUID();
      await post(shipper,'/Cod','/Cod/Declare',{requestId:key,note:'Regression cash handover','lines[0].PaymentId':cash.id,'lines[0].Amount':String(cash.amount)});
      await go(admin,'/Cod');
      const doc=admin.locator('[data-document][data-kind="Remittance"][data-status="Pending"]').first();const id=await doc.getAttribute('data-document');
      const token=await doc.locator('[name="__RequestVerificationToken"]').first().inputValue();
      const r=await admin.request.post('/Cod/Confirm',{multipart:{id,note:'Counted full cash',proof,__RequestVerificationToken:token,'lines[0].PaymentId':cash.id,'lines[0].Amount':String(cash.amount)}});assert.equal(r.status(),200);
    }
    await post(admin, '/Admin/ShiftOperations', '/Admin/CloseShift', { maPhanCongCa: 'UI_PC', ghiChu: 'Goods and money counted; payout may follow' });
    await go(admin,'/Admin/ShiftOperations');assert.ok((await admin.locator('body').innerText()).includes('Đã chốt ca'));

    await go(admin, '/Admin/ShiftOperations'); await admin.screenshot({ path: path.join(artifacts, 'closed-shift.png'), fullPage: true });
    await go(shipper, '/Shipper/Operations');
    assert.equal(await shipper.locator('form[action="/Shipper/CheckOut"]').count(), 0);
    await shipper.setViewportSize({ width: 390, height: 844 });
    await shipper.evaluate(async () => { await document.fonts.ready; await Promise.all(document.getAnimations().filter(a => a.effect?.getTiming().iterations !== Infinity).map(a => a.finished.catch(() => {}))); });
    assert.ok(await shipper.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1), 'Tables scroll within the page');
    await shipper.screenshot({ path: path.join(artifacts, 'operations-mobile.png'), fullPage: true });
    assert.deepEqual(errors, []);
    fs.writeFileSync(path.join(artifacts, 'result.json'), JSON.stringify({ passed: true, database: fixture.database, order, journey, batch, pageErrors: errors }, null, 2));
    console.log('PASS: partial pickup/start gate, received-before-departure handback, Admin counting, 3 failed attempts with stock receipts, sender return proof/history, checkout/close and mobile UI.');
  } finally { await browser.close(); }
})().catch(error => { console.error(error.stack); process.exitCode = 1; });
