const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium } = require(path.join(process.env.TEMP, 'sdms-browser-acceptance/node_modules/playwright-core'));
const fixture = JSON.parse(fs.readFileSync(path.join(process.env.TEMP, 'sdms-acceptance-fixture.json'), 'utf8'));
assert.match(fixture.database, /^SDMS_Acceptance_[a-f0-9]+$/);
const artifacts = path.resolve('docs/verification/phase4-ui');
fs.mkdirSync(artifacts, { recursive: true });

(async () => {
  const browser = await chromium.launch({ executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe', headless: true });
  const errors = [];
  try {
    async function login(role) {
      const context = await browser.newContext({ baseURL: 'http://127.0.0.1:5198', viewport: { width: 1440, height: 1000 } });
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
    const admin = await login('Admin'), customer = await login('Customer'), shipper = await login('Shipper'), outsider = await login('Customer2');
    async function create(kg = 1, cod = 50000) {
      await post(customer, '/Customer/CreateOrder', '/Customer/CreateOrder', { TenNguoiNhan: 'Phase 4 recipient', SoDienThoaiNguoiNhan: '0900011122',
        DiaChiNguoiNhan: 'TP. Hồ Chí Minh', AddressDetail: 'Phase 4 address', SoTienCOD: String(cod), HinhThucThanhToan: 'COD',
        'manualItems[0].TenHangHoa': 'Phase 4 test parcel', 'manualItems[0].KhoiLuong': `${kg}`, 'manualItems[0].SoLuong': '1',
        PhiGiaoHang: '1', PhiTamTinh: '1', PhiChinhThuc: '1', KhoiLuongTinhCuoc: '0.01' });
      await go(customer, '/Customer/Orders');
      return (await customer.locator('a[href*="/Customer/Track/"]').first().getAttribute('href')).split('/').pop();
    }
    async function inspect(id, kg, result = 'Đạt', held = true, category = 'XL_THUONG', version = 0) {
      await go(admin, `/Warehouse/ReceiveOrder/${id}`);
      await admin.locator('[name="MaKhoHang"]').selectOption('UI_K1');
      await admin.locator('[name="ViTri"]').fill('Phase 4 shelf'); await admin.locator('[name="SoKien"]').fill(held ? '2' : '0');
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
    const proof = { name: 'cash-evidence.png', mimeType: 'image/png', buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jU1sAAAAASUVORK5CYII=', 'base64') };
    const crypto = require('node:crypto');
    async function cashPost(page, action, data, withProof = false) {
      await go(page, '/Cod');
      const token = await page.locator('[name="__RequestVerificationToken"]').first().inputValue();
      const fields = {...data,__RequestVerificationToken:token};
      const r = await page.request.post(action, withProof ? {multipart:{...fields,proof}} : {form:fields});
      assert.equal(r.status(),200,action);assert.ok(!/AccessDenied|Login/.test(r.url()),action);
      return (await r.text()).replace(/&#x([a-f0-9]+);/gi,(_,hex)=>String.fromCodePoint(parseInt(hex,16)));
    }
    const dataLines = pairs => Object.fromEntries(pairs.flatMap(([id,amount],i)=>[[`lines[${i}].PaymentId`,id],[`lines[${i}].Amount`,String(amount)]]));
    async function declare(pairs) {
      await cashPost(shipper,'/Cod/Declare',{requestId:crypto.randomUUID(),note:'Shipper declares counted cash',...dataLines(pairs)});
      await go(shipper,'/Cod');
      return await shipper.locator('[data-document][data-kind="Remittance"][data-status="Pending"]').first().getAttribute('data-document');
    }
    async function confirm(id,pairs) {
      await cashPost(admin,'/Cod/Confirm',{id,note:'Actual cash counted and signed',responsible:'Shipper and Admin',plan:'Recorded difference with signed evidence; remaining cash to follow',...dataLines(pairs)},true);
    }
    async function record(kind,pairs,key = crypto.randomUUID()) {
      return cashPost(admin,'/Cod/Record',{kind,requestId:key,note:'Signed manual financial decision',responsible:'Carrier Admin',plan:'Short collection 5000 documented and approved; excess 5000 awaits recipient refund; no fee deduction',...dataLines(pairs)},true);
    }
    await go(customer,'/Customer/Orders');
    const beforeInvalid=await customer.locator('a[href*="/Customer/Track/"]').count();
    for(const invalid of ['1.005','0.001','not-money']) {
      await go(customer,'/Customer/CreateOrder');
      const token=await customer.locator('[name="__RequestVerificationToken"]').first().inputValue();
      const response=await customer.request.post('/Customer/CreateOrder',{form:{__RequestVerificationToken:token,TenNguoiNhan:'Rejected COD test',SoDienThoaiNguoiNhan:'0900011122',DiaChiNguoiNhan:'TP. Hồ Chí Minh',AddressDetail:'Test address',SoTienCOD:invalid,HinhThucThanhToan:'COD','manualItems[0].TenHangHoa':'Rejected test parcel','manualItems[0].KhoiLuong':'1','manualItems[0].SoLuong':'1'}});
      assert.equal(response.status(),400,`Invalid COD ${invalid} must be rejected`);assert.ok((await response.text()).includes('COD'));
    }
    await go(customer,'/Customer/Orders');assert.equal(await customer.locator('a[href*="/Customer/Track/"]').count(),beforeInvalid,'Invalid COD creates no order');
    await post(shipper,'/Shipper/Operations','/Shipper/CheckIn',{maPhanCongCa:'UI_PC'});
    const orders=[];const journeys=[];
    for(const cod of [50000,30000,0]) {
      const id=await create(1,cod);orders.push(id);await inspect(id,1);
      await post(admin,'/Admin/DeliveryAssignments','/Admin/AssignDelivery',{maDonHang:id,maNhanVien:'UI_SHIPPER',maTuyen:'UI_ROUTE'});
      await go(admin,'/Warehouse/DeliveryHandover');const row=admin.locator('tr').filter({hasText:id});
      const journey=await row.locator('[name="maHanhTrinh"]').inputValue();journeys.push(journey);
      await row.locator('button[type="submit"]').click();await admin.waitForLoadState('domcontentloaded');
      await post(shipper,'/Shipper/MyDeliveries','/Shipper/ScanToPickUp',{maHanhTrinh:journey,soKienThucNhan:'2'});
    }
    await go(shipper,'/Shipper/MyDeliveries');const batch=await shipper.locator('form[action="/Shipper/StartDeliveryBatch"] [name="maDotGiaoHang"]').inputValue();
    await post(shipper,'/Shipper/MyDeliveries','/Shipper/StartDeliveryBatch',{maDotGiaoHang:batch});
    await go(shipper,'/Shipper/MyDeliveries');
    await shipper.evaluate(id => submitOrderCode(id), orders[0]);
    const modal=shipper.locator('#quick-update-modal');await modal.waitFor({state:'visible'});
    await shipper.locator('#modal-actualCod').fill('50000');await shipper.locator('#modal-label-fail').click();
    assert.equal(await shipper.locator('#modal-actualCod').inputValue(),'');assert.equal(await shipper.locator('#modal-actualCod').isDisabled(),true);
    assert.equal(await shipper.locator('#modal-note').getAttribute('required'),'');
    await shipper.screenshot({path:path.join(artifacts,'quick-update-failure.png'),fullPage:true});
    await shipper.locator('#btn-close-update-modal').click();await modal.waitFor({state:'hidden'});
    await shipper.evaluate(id => submitOrderCode(id), orders[0]);await modal.waitFor({state:'visible'});
    assert.equal(await modal.locator('[name="isSuccess"][value="true"]').isChecked(),true);
    assert.equal(await shipper.locator('#modal-actualCod').inputValue(),'');assert.equal(await shipper.locator('#modal-actualCod').isDisabled(),false);
    assert.equal(await shipper.locator('#modal-actualCod').getAttribute('required'),'');
    await shipper.locator('#btn-close-update-modal').click();await modal.waitFor({state:'hidden'});
    for(let i=0;i<journeys.length;i++) {
      await go(shipper,`/Shipper/UpdateStatus/${journeys[i]}`);
      const token=await shipper.locator('[name="__RequestVerificationToken"]').first().inputValue();
      const fields={maHanhTrinh:journeys[i],isSuccess:'true',note:'Proof of delivery',viTriHienTai:'Recipient address',nguoiNhanThucTe:'Actual recipient',proofImageFile:proof,__RequestVerificationToken:token};
      if(i===0) {
        const r=await shipper.request.post('/Shipper/ConfirmDelivery',{multipart:fields});assert.equal(r.status(),200);
        const text=(await r.text()).replace(/&#x([a-f0-9]+);/gi,(_,hex)=>String.fromCodePoint(parseInt(hex,16)));assert.ok(text.includes('Phải nhập COD thực thu'));
      }
      const values=[45000,35000,0];const r=await shipper.request.post('/Shipper/ConfirmDelivery',{multipart:{...fields,codThucThu:String(values[i])}});assert.equal(r.status(),200);
      await go(customer,`/Customer/Track/${orders[i]}`);assert.ok((await customer.locator('body').innerText()).includes('Giao hàng thành công'));
    }
    await post(admin,'/Admin/DeliveryAssignments','/Admin/CloseDeliveryBatch',{maDotGiaoHang:batch});
    await go(shipper,'/Cod');
    const a=await shipper.locator('[data-payment]').filter({hasText:orders[0]}).getAttribute('data-payment');
    const b=await shipper.locator('[data-payment]').filter({hasText:orders[1]}).getAttribute('data-payment');
    assert.equal(await shipper.locator('[data-payment]').filter({hasText:orders[2]}).count(),0,'No COD transaction for zero COD');
    await post(shipper,'/Shipper/Operations','/Shipper/CheckOut',{maPhanCongCa:'UI_PC'});
    const blocked=await post(admin,'/Admin/ShiftOperations','/Admin/CloseShift',{maPhanCongCa:'UI_PC',ghiChu:'Attempt close with cash held'});
    assert.ok(blocked.includes('Không chốt ca'));
    const first=await declare([[a,20000],[b,15000]]);assert.ok(first);
    const pending=await record('Reconcile',[[a,20000]]);assert.ok(pending.includes('Chưa thể đối soát'));
    await confirm(first,[[a,18000],[b,15000]]);
    await go(admin,'/Cod');await admin.screenshot({path:path.join(artifacts,'partial-remittance.png'),fullPage:true});
    await record('Reconcile',[[a,18000]]);
    await go(admin,'/Cod');const moneyBefore=await admin.locator(`[data-payment="${a}"] td`).evaluateAll(cells=>cells.slice(1,5).map(c=>c.innerText));
    const planForm=admin.locator('form[action="/Cod/Record"]').filter({has:admin.locator('input[name="kind"][value="CashPlan"]')});
    await planForm.locator('..').locator('summary').click();
    await planForm.locator('select').selectOption(a);await planForm.locator('[name="note"]').fill('Supplement close responsibility without changing approved money');
    await planForm.locator('[name="responsible"]').fill('UI_SHIPPER');await planForm.locator('[name="plan"]').fill('Remaining cash retained under signed custody until counted next remittance');
    await planForm.locator('[name="proof"]').setInputFiles(proof);await planForm.locator('button[type="submit"]').click();await admin.waitForLoadState('domcontentloaded');
    await go(admin,'/Cod');assert.equal(await admin.locator('[data-document][data-kind="CashPlan"]').count(),1);
    const moneyAfter=await admin.locator(`[data-payment="${a}"] td`).evaluateAll(cells=>cells.slice(1,5).map(c=>c.innerText));assert.deepEqual(moneyAfter,moneyBefore,'Supplement changes no money');
    assert.ok((await admin.locator(`[data-payment="${a}"]`).innerText()).includes('Đã duyệt phương án'));
    await admin.screenshot({path:path.join(artifacts,'supplement-cash-plan.png'),fullPage:true});

    const second=await declare([[a,27000],[b,20000]]);await confirm(second,[[a,27000],[b,20000]]);
    await record('Reconcile',[[a,45000],[b,30000]]);
    const key=crypto.randomUUID();await record('Payout',[[a,25000],[b,15000]],key);await record('Payout',[[a,25000],[b,15000]],key);
    const over=await record('Payout',[[a,20001]]);assert.ok(over.includes('Không đủ số dư'));
    await go(customer,'/Cod');const paidRow=customer.locator('[data-payment]').filter({hasText:a});assert.ok((await paidRow.innerText()).includes('Thanh toán một phần'));
    await customer.screenshot({path:path.join(artifacts,'customer-partial.png'),fullPage:true});
    await go(outsider,`/Cod?order=${orders[0]}`);assert.equal(await outsider.locator('[data-payment]').count(),0);
    const forbidden=await customer.request.get(`/Cod/Proof/${first}`,{maxRedirects:0});assert.ok([302,403].includes(forbidden.status()),'Customer cannot download cash receipt for Shipper/Admin');
    const denied=await customer.request.post('/Cod/Record',{form:{kind:'Payout'}});assert.ok([403,200].includes(denied.status()));assert.ok(denied.status()===403||denied.url().includes('AccessDenied'));
    await post(admin,'/Admin/ShiftOperations','/Admin/CloseShift',{maPhanCongCa:'UI_PC',ghiChu:'Cash received; Customer payout may finish after shift'});
    await go(admin,'/Admin/ShiftOperations');assert.ok((await admin.locator('body').innerText()).includes('Đã chốt ca'));
    await record('Payout',[[a,20000],[b,15000]]);
    await go(customer,'/Cod');
    for(const id of [a,b])assert.ok((await customer.locator('[data-payment]').filter({hasText:id}).innerText()).includes('Đã thanh toán'));
    const payoutProof=await customer.locator('[data-document][data-kind="Payout"][data-status="Confirmed"]').first().locator('a').getAttribute('href');
    assert.equal((await customer.request.get(payoutProof)).status(),200,'Owner downloads payout evidence');
    const other=await outsider.request.get(payoutProof,{maxRedirects:0});assert.ok([302,403].includes(other.status()),'Other customer cannot download payout');
    await customer.screenshot({path:path.join(artifacts,'customer-paid.png'),fullPage:true});
    await go(shipper,'/Cod');await shipper.setViewportSize({width:390,height:844});
    await shipper.evaluate(async()=>{await document.fonts.ready;await Promise.all(document.getAnimations().filter(a=>a.effect?.getTiming().iterations!==Infinity).map(a=>a.finished.catch(()=>{})));});
    assert.ok(await shipper.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),'Mobile page does not overflow');
    await shipper.screenshot({path:path.join(artifacts,'shipper-mobile.png'),fullPage:true});
    await go(admin,'/Admin/Index');assert.equal((await admin.locator('.sd-adm-kpi').filter({hasText:'Tỷ lệ lần giao khách thành công'}).locator('.sd-adm-kpi-val').innerText()).trim(),'100%');
    await go(admin,'/Admin/OrderReport');assert.ok((await admin.locator('body').innerText()).includes('COD'));
    assert.deepEqual(errors,[]);
    fs.writeFileSync(path.join(artifacts,'result.json'),JSON.stringify({passed:true,database:fixture.database,orders,journeys,batch,payments:[a,b],remittances:[first,second],paid:75000,pageErrors:errors},null,2));
    console.log('PASS: Customer create, zero/short/over COD, mandatory actual collection, grouped partial remittance, actual receipt difference, reconciliation pending gate, partial/full payout, duplicate key/overpayment, ownership evidence, shift close before final payout, mobile.');
  } finally { await browser.close(); }
})().catch(error=>{console.error(error.stack);process.exitCode=1;});
