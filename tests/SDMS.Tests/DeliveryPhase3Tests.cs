#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Controllers;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;
using Xunit.Abstractions;

namespace SDMS.Tests;

public class DeliveryPhase3Tests(ITestOutputHelper output)
{
    private sealed class Clock(DateTime value) : TimeProvider
    {
        public DateTime Value = value;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Value, DateTimeKind.Utc));
    }
    private sealed class Temp : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
    private static T As<T>(T controller, string employee, string role = RoleNames.Shipper) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier,"U_"+employee), new Claim(ClaimTypes.Role, role) },"Test")) };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http,new Temp()); return controller;
    }
    private static ShipperController Shipper(ApplicationDbContext db, string employee) => As(new ShipperController(db,
        OperationalTestFactory.Environment(),new DeliveryShiftService(db),new DeliveryHandoverService(db,new DeliveryShiftService(db)),OperationalTestFactory.Operations(db)),employee);

    [Fact]
    public void Attendance_overnight_approval_and_terminal_states_are_explicit()
    {
        var date = new DateTime(2026,12,8);
        var p = new PhanCongCa { NgayLam=date, TrangThai=ShiftAssignmentState.Scheduled,
            CaLamViec=new CaLamViec { GioBatDau=date.AddHours(22),GioKetThuc=date.AddHours(6) } };
        Assert.False(DeliveryShiftService.CanReceiveNewTask(p,date.AddDays(1).AddHours(1)));
        p.GioVaoThucTe=date.AddHours(23);
        Assert.True(DeliveryShiftService.CanReceiveNewTask(p,date.AddDays(1).AddHours(1)));
        Assert.False(DeliveryShiftService.CanReceiveNewTask(p,date.AddDays(1).AddHours(7)));
        p.ChoPhepNhanDen=date.AddDays(1).AddHours(8); p.MaNguoiGiaHan="ADMIN"; p.LyDoGiaHan="Explicit approval";
        Assert.True(DeliveryShiftService.CanReceiveNewTask(p,date.AddDays(1).AddHours(7)));
        p.GioRaThucTe=date.AddDays(1).AddHours(7);
        Assert.False(DeliveryShiftService.CanReceiveNewTask(p,date.AddDays(1).AddHours(7)));
        Assert.True(DeliveryJourneyState.IsTerminal(DeliveryJourneyState.ReturnedToWarehouse));
        Assert.True(DeliveryJourneyState.IsTerminal(DeliveryJourneyState.HandedOver));
        Assert.DoesNotContain(DeliveryJourneyState.HandedOver,DeliveryJourneyState.ActiveStates);
        Assert.True(OrderStateMachine.CanTransition(DeliveryTaskKind.ReadyReturn,DeliveryTaskKind.Returning));
        Assert.False(OrderStateMachine.CanTransition(DeliveryTaskKind.Returned,OrderStateMachine.GiaoThanhCong));
    }

    [LocalSqlServerFact]
    public async Task Attendance_expiry_returns_retry_handover_capacity_and_concurrency_on_sql_server()
    {
        var server=Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER"); Assert.Equal(@".\SQLEXPRESS",server);
        var database="SDMS_Phase3_Test_"+Guid.NewGuid().ToString("N")[..10];
        var conn=new SqlConnectionStringBuilder { DataSource=server,InitialCatalog="master",IntegratedSecurity=true,TrustServerCertificate=true };
        await using(var master=new SqlConnection(conn.ConnectionString))
        { await master.OpenAsync(); await using var cmd=master.CreateCommand();cmd.CommandText=$"CREATE DATABASE [{database}]";await cmd.ExecuteNonQueryAsync();LocalSqlServerFactAttribute.RecordDatabase(database); }
        conn.InitialCatalog=database;var options=new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(conn.ConnectionString).Options;
        ApplicationDbContext Open()=>new(options);
        output.WriteLine("Dedicated test database retained: "+database);
        await using(var db=Open())
        {
            await db.Database.MigrateAsync();
            db.Users.Add(new ApplicationUser {Id="U_ADMIN",UserName="admin",FullName="Admin"});
            db.NhanViens.Add(new NhanVien {MaNhanVien="ADMIN",UserId="U_ADMIN",HoTen="Admin",ChucVu=RoleNames.Admin,TrangThaiLamViec="Đang làm việc",NgaySinh=new DateTime(1990,1,1)});
            db.KhachHangs.Add(new KhachHang {MaKhachHang="C",HoTen="Sender",DiaChi="TP. Hồ Chí Minh",SoDienThoai="0900000001"});
            db.KhoHangs.Add(new KhoHang {MaKhoHang="K",TenKho="Source",TrangThai="Hoạt động"});
            db.TuyenGiaos.Add(new TuyenGiao {MaTuyen="R",TenTuyen="Delivery route",KhuVuc="TP. Hồ Chí Minh"});
            db.CaLamViecs.Add(new CaLamViec {MaCa="FULL",TenCa="Full day",GioBatDau=DateTime.Today,GioKetThuc=DateTime.Today.AddDays(1).AddSeconds(-1)});
            await db.SaveChangesAsync();
        }
        async Task NewShipper(string id, decimal? limit=null, string shift="FULL", DateTime? date=null)
        {
            await using var db=Open();
            db.Users.Add(new ApplicationUser {Id="U_"+id,UserName="user_"+id,FullName=id});
            db.NhanViens.Add(new NhanVien {MaNhanVien=id,UserId="U_"+id,HoTen=id,ChucVu=RoleNames.Shipper,TrangThaiLamViec="Đang làm việc",NgaySinh=new DateTime(1990,1,1)});
            db.PhanCongKhos.Add(new PhanCongKho {MaPhanCongKho="K_"+id,MaNhanVien=id,MaKhoHang="K",NgayBatDau=DateTime.Today.AddYears(-1)});
            db.PhanCongTuyens.Add(new PhanCongTuyen {MaPhanCongTuyen="R_"+id,MaNhanVien=id,MaTuyen="R",NgayBatDau=DateTime.Today.AddYears(-1)});
            db.PhanCongCas.Add(new PhanCongCa {MaPhanCongCa="P_"+id,MaNhanVien=id,MaCa=shift,NgayLam=date??DateTime.Today,TrangThai=ShiftAssignmentState.Scheduled,GioiHanKhoiLuong=limit});
            await db.SaveChangesAsync();
        }
        async Task<string> Order(decimal weight=1)
        {
            var id="O"+Guid.NewGuid().ToString("N")[..12];await using var db=Open();
            db.DonHangs.Add(new DonHang {MaDonHang=id,MaKhachHang="C",TenNguoiNhan="Recipient",SoDienThoaiNguoiNhan="0900000002",AddressDetail="Recipient address",
                DiaChiNguoiNhan="TP. Hồ Chí Minh",TrangThaiDonHang=OrderStateMachine.DaNhapKho,TongKhoiLuong=weight,KhoiLuongKhaiBao=weight,KhoiLuongThucTe=weight,
                KhoiLuongTinhCuoc=weight,PhiGiaoHang=16800,PhiTamTinh=16800,PhiChinhThuc=16800,TrangThaiXacNhanPhi=WarehouseRules.NotRequired,MaPhanLoaiHang="XL_THUONG",SoTienCOD=50000});
            db.TonKhos.Add(new TonKho {MaDonHang=id,MaKhoHang="K",SoLuongKienHang=2,KhoiLuongThucTe=weight,TrangThai="Trong kho",ViTriLuuTru="Shelf"});
            await db.SaveChangesAsync();return id;
        }
        async Task<string?> CheckIn(string id){await using var db=Open();return await OperationalTestFactory.Operations(db).CheckInAsync("P_"+id,id);}
        async Task<(HashSet<string> Ready, List<TaskHandover> Pending)> WarehouseReturns(string orderId)
        {
            await using var db=Open();
            var controller=As(new WarehouseController(db,new DeliveryHandoverService(db,new DeliveryShiftService(db)),OperationalTestFactory.Operations(db)),"ADMIN",RoleNames.Admin);
            await controller.Index();
            var pending=Assert.IsType<ViewResult>(await controller.TaskReturns("pending",orderId));
            return ((HashSet<string>)controller.ViewBag.ReadyReturnIds,Assert.IsAssignableFrom<IEnumerable<TaskHandover>>(pending.Model).ToList());
        }
        async Task<string?> Assign(string order,string id,bool back=false){await using var db=Open();return await OperationalTestFactory.Operations(db).AssignAsync(order,id,"R","ADMIN",back);}
        async Task<HanhTrinhDonHang> Journey(string order){await using var db=Open();return await db.HanhTrinhDonHangs.AsNoTracking().Where(h=>h.MaDonHang==order).OrderByDescending(h=>h.ThoiGianTiepNhan).FirstAsync();}
        async Task<string?> Receive(string journey,string employee,int count){await using var db=Open();return await new DeliveryHandoverService(db,new DeliveryShiftService(db)).ReceiveAsync(journey,employee,count);}
        async Task Pickup(string order,string employee)
        { var h=await Journey(order);await using(var db=Open()) Assert.Null(await new DeliveryHandoverService(db,new DeliveryShiftService(db)).ExportAsync(h.MaHanhTrinh,"ADMIN"));Assert.Null(await Receive(h.MaHanhTrinh,employee,2)); }
        async Task Start(string order,string employee)
        { var h=await Journey(order);await using var db=Open();var c=Shipper(db,employee);await c.StartDeliveryBatch(h.MaDotGiaoHang!);Assert.Null(c.TempData["ErrorMessage"]); }
        async Task Complete(string order,string employee,bool success)
        {var h=await Journey(order);await using var db=Open();var c=Shipper(db,employee);await c.ConfirmDelivery(h.MaHanhTrinh,success,success?"Delivered":"Recipient unavailable","Actual handover address",OperationalTestFactory.Proof(),success?"Actual recipient":null,success && !DeliveryTaskKind.IsReturn(h)?50000m:0m);Assert.Null(c.TempData["ErrorMessage"]);}
        async Task<string?> CloseBatch(string order){var h=await Journey(order);await using var db=Open();return await OperationalTestFactory.Operations(db).CloseBatchAsync(h.MaDotGiaoHang!,"ADMIN");}
        async Task Expire(string employee)
        {await using var db=Open();var p=(await db.PhanCongCas.FindAsync("P_"+employee))!;p.NgayLam=DateTime.Today.AddDays(-1);p.GioVaoThucTe=DateTime.Today.AddDays(-1).AddHours(8);await db.SaveChangesAsync();}

        await using(var db=Open())
        {db.CaLamViecs.Add(new CaLamViec {MaCa="NIGHT",TenCa="Overnight",GioBatDau=DateTime.Today.AddHours(22),GioKetThuc=DateTime.Today.AddHours(6)});await db.SaveChangesAsync();}
        await NewShipper("N",shift:"NIGHT");
        var clock=new Clock(DateTime.Today.AddHours(23));
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db,clock).CheckInAsync("P_N","N"));
        clock.Value=DateTime.Today.AddDays(1).AddHours(1);
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db,clock).CheckOutAsync("P_N","N"));
        await using(var db=Open())
        {var p=(await db.PhanCongCas.FindAsync("P_N"))!;Assert.Equal(2,(p.GioRaThucTe!.Value-p.GioVaoThucTe!.Value).TotalHours);
            Assert.Null(await OperationalTestFactory.Operations(db,clock).CloseShiftAsync("P_N","ADMIN","Counted handover; no COD"));
            var admin=As(new AdminController(db,null!,new DeliveryShiftService(db),OperationalTestFactory.Operations(db)),"ADMIN",RoleNames.Admin);
            await admin.AssignShift("NIGHT","N",DateTime.Today);Assert.NotNull(admin.TempData["Error"]);}

        await NewShipper("E",date:DateTime.Today.AddDays(-1));Assert.NotNull(await CheckIn("E"));
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).ExtendShiftAsync("P_E","ADMIN",DateTime.Now.AddHours(1),"Approved late coverage"));
        Assert.Null(await CheckIn("E"));
        await using(var db=Open())
        {var admin=As(new AdminController(db,null!,new DeliveryShiftService(db),OperationalTestFactory.Operations(db)),"ADMIN",RoleNames.Admin);
            await admin.AssignShift("FULL","E",DateTime.Today);Assert.NotNull(admin.TempData["Error"]);}

        await NewShipper("A");await NewShipper("B");
        var punches=await Task.WhenAll(CheckIn("A"),CheckIn("A"));Assert.All(punches,r=>Assert.Null(r));Assert.Null(await CheckIn("B"));
        await using(var db=Open()) Assert.Equal(1,await db.NhatKyHeThongs.CountAsync(n=>n.MaNhanVien=="A"&&n.HanhDong=="Check-in ca"));
        var b1=await Order();var b2=await Order();Assert.Null(await Assign(b1,"A"));Assert.Null(await Assign(b2,"A"));
        var first=await Journey(b1);Assert.NotNull(await Receive(first.MaHanhTrinh,"A",2));
        await using(var db=Open()) Assert.Null(await new DeliveryHandoverService(db,new DeliveryShiftService(db)).ExportAsync(first.MaHanhTrinh,"ADMIN"));
        Assert.NotNull(await Receive(first.MaHanhTrinh,"B",2));Assert.NotNull(await Receive(first.MaHanhTrinh,"A",1));Assert.Null(await Receive(first.MaHanhTrinh,"A",2));
        await using(var db=Open()){var c=Shipper(db,"A");await c.StartDeliveryBatch(first.MaDotGiaoHang!);Assert.NotNull(c.TempData["ErrorMessage"]);}
        await Expire("A");
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).WithdrawExpiredAsync(first.MaDotGiaoHang!,"ADMIN"));
        await using(var db=Open())
        {Assert.Equal(OrderStateMachine.DaNhapKho,(await db.DonHangs.FindAsync(b2))!.TrangThaiDonHang);
            Assert.Equal("Đã xuất",(await db.TonKhos.SingleAsync(t=>t.MaDonHang==b1)).TrangThai);
            Assert.NotNull(await OperationalTestFactory.Operations(db).CloseBatchAsync(first.MaDotGiaoHang!,"ADMIN"));
            Assert.NotNull(await OperationalTestFactory.Operations(db).CheckOutAsync("P_A","A"));
            var c=Shipper(db,"A");await c.StartDeliveryBatch(first.MaDotGiaoHang!);Assert.NotNull(c.TempData["ErrorMessage"]);}
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).RequestWarehouseReturnAsync(first.MaHanhTrinh,"A","Expired before departure"));
        string handback;await using(var db=Open()) handback=(await db.TaskHandovers.SingleAsync(t=>t.MaHanhTrinhNguon==first.MaHanhTrinh)).MaBanGiao;
        await using(var db=Open()) Assert.NotNull(await OperationalTestFactory.Operations(db).ReceiveWarehouseAsync(handback,"ADMIN",1,"Shelf","Count mismatch",false));
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).ReceiveWarehouseAsync(handback,"ADMIN",2,"Shelf","Admin counted both parcels",false));
        await using(var db=Open()){Assert.Null(await OperationalTestFactory.Operations(db).ReceiveWarehouseAsync(handback,"ADMIN",2,"Shelf","Repeated",false));Assert.Equal(1,await db.NhapKhos.CountAsync(n=>n.MaBanGiaoNhiemVu==handback));}
        Assert.Null(await CloseBatch(b1));
        await using(var db=Open()) {Assert.Null(await OperationalTestFactory.Operations(db).CheckOutAsync("P_A","A"));Assert.Null(await OperationalTestFactory.Operations(db).CloseShiftAsync("P_A","ADMIN","Returned goods reconciled"));}

        var ongoing=await Order();Assert.Null(await Assign(ongoing,"B"));await Pickup(ongoing,"B");await Start(ongoing,"B");await Expire("B");await Complete(ongoing,"B",true);Assert.Null(await CloseBatch(ongoing));
        await using(var db=Open())
        {
            Assert.Null(await OperationalTestFactory.Operations(db).CheckOutAsync("P_B","B"));
            Assert.NotNull(await OperationalTestFactory.Operations(db).CloseShiftAsync("P_B","ADMIN","Cash still held"));
            var pay=(await db.ThanhToans.SingleAsync(p=>p.MaDonHang==ongoing)).MaThanhToan;
            var ledger=new CodLedgerService(db);var request=Guid.NewGuid();var lines=new[]{new CodLineInput{PaymentId=pay,Amount=50000}};
            Assert.Null(await ledger.CreateAsync("B","Remittance",request,lines,"Phase 4 cash handover"));
            var doc=await db.CodDocuments.SingleAsync(d=>d.RequestId==request);
            Assert.Null(await ledger.ConfirmAsync(doc.Id,"ADMIN",lines,"Counted full cash","test-proof.pdf",null,null));
            Assert.Null(await OperationalTestFactory.Operations(db).CloseShiftAsync("P_B","ADMIN","Cash counted, customer payout still pending"));
            Assert.Equal(0,(await db.PhanCongCas.FindAsync("P_B"))!.CodDangGiuLucChot);
        }

        await NewShipper("X");await NewShipper("Y");Assert.Null(await CheckIn("X"));Assert.Null(await CheckIn("Y"));
        var moved=await Order();Assert.Null(await Assign(moved,"X"));await Pickup(moved,"X");await Start(moved,"X");await Expire("X");var source=await Journey(moved);
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).ApproveHandoverAsync(source.MaHanhTrinh,"ADMIN","Y","Approved relief after shift"));
        string field;await using(var db=Open()) field=(await db.TaskHandovers.SingleAsync(t=>t.MaHanhTrinhNguon==source.MaHanhTrinh)).MaBanGiao;
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).SendHandoverAsync(field,"X"));
        await using(var db=Open()) Assert.NotNull(await OperationalTestFactory.Operations(db).CancelHandoverAsync(field,"ADMIN","Cancel after custody check",1));
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).CancelHandoverAsync(field,"ADMIN","Source retained all parcels",2));
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).ApproveHandoverAsync(source.MaHanhTrinh,"ADMIN","Y","Approved again after custody check"));
        await using(var db=Open()) field=(await db.TaskHandovers.SingleAsync(t=>t.MaHanhTrinhNguon==source.MaHanhTrinh && TaskHandoverState.Active.Contains(t.TrangThai))).MaBanGiao;
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).SendHandoverAsync(field,"X"));
        await using(var db=Open()) Assert.NotNull(await OperationalTestFactory.Operations(db).ReceiveFieldHandoverAsync(field,"Y",1));
        await using(var db=Open()) await db.Database.ExecuteSqlRawAsync("ALTER TABLE HanhTrinhDonHang ADD CONSTRAINT CK_TestHandoverRollback CHECK (MaNhanVien <> 'Y')");
        await using(var db=Open()) Assert.NotNull(await OperationalTestFactory.Operations(db).ReceiveFieldHandoverAsync(field,"Y",2));
        await using(var db=Open())
        {Assert.Equal(DeliveryJourneyState.Delivering,(await db.HanhTrinhDonHangs.FindAsync(source.MaHanhTrinh))!.TrangThai);Assert.Null((await db.TaskHandovers.FindAsync(field))!.MaHanhTrinhMoi);
            Assert.False(await db.DotGiaoHangs.AnyAsync(b=>b.MaPhanCongCa=="P_Y"));await db.Database.ExecuteSqlRawAsync("ALTER TABLE HanhTrinhDonHang DROP CONSTRAINT CK_TestHandoverRollback");}
        async Task<string?> ReceiveField(){await using var db=Open();return await OperationalTestFactory.Operations(db).ReceiveFieldHandoverAsync(field,"Y",2);}
        var accepts=await Task.WhenAll(ReceiveField(),ReceiveField());Assert.All(accepts,r=>Assert.Null(r));
        Assert.NotNull(await CloseBatch(moved));
        await using(var db=Open())
        {Assert.Equal(1,await db.XuatKhos.CountAsync(x=>x.MaDonHang==moved));Assert.Equal(2,await db.HanhTrinhDonHangs.CountAsync(h=>h.MaDonHang==moved));Assert.Equal("X",(await db.HanhTrinhDonHangs.FindAsync(source.MaHanhTrinh))!.MaNhanVien);
            Assert.Null(await OperationalTestFactory.Operations(db).CloseBatchAsync(source.MaDotGiaoHang!,"ADMIN"));Assert.Null(await OperationalTestFactory.Operations(db).CheckOutAsync("P_X","X"));}
        await Complete(moved,"Y",true);Assert.Null(await CloseBatch(moved));
        await using(var db=Open()){Assert.Equal(1,(await db.DonHangs.FindAsync(moved))!.SoLanGiaoKhach);Assert.Equal("Y",(await db.ThanhToans.SingleAsync(t=>t.MaDonHang==moved)).MaShipper);}

        await NewShipper("RETRY");Assert.Null(await CheckIn("RETRY"));var retry=await Order();
        for(var attempt=1;attempt<=3;attempt++)
        {
            Assert.Null(await Assign(retry,"RETRY"));var h=await Journey(retry);Assert.Equal(attempt,h.LanGiao);
            await Pickup(retry,"RETRY");await Start(retry,"RETRY");await Complete(retry,"RETRY",false);
            if (attempt == 1)
            {
                // A historical failed journey may lack pickup counts; receiving it now must not invent a past receipt.
                await using var legacy = Open(); (await legacy.HanhTrinhDonHangs.FindAsync(h.MaHanhTrinh))!.SoKienThucNhan = null; await legacy.SaveChangesAsync();
                var before=await WarehouseReturns(retry);Assert.DoesNotContain(h.MaHanhTrinh,before.Ready);Assert.Empty(before.Pending);
            }
            await using(var db=Open()){Assert.Equal(attempt,(await db.DonHangs.FindAsync(retry))!.SoLanGiaoKhach);Assert.NotNull(await OperationalTestFactory.Operations(db).CloseBatchAsync(h.MaDotGiaoHang!,"ADMIN"));Assert.Null(await OperationalTestFactory.Operations(db).RequestWarehouseReturnAsync(h.MaHanhTrinh,"RETRY","Failed delivery return"));}
            if (attempt == 1) {var ready=await WarehouseReturns(retry);Assert.Contains(h.MaHanhTrinh,ready.Ready);Assert.Contains(ready.Pending,b=>b.MaHanhTrinhNguon==h.MaHanhTrinh);}
            string backId;await using(var db=Open()) backId=(await db.TaskHandovers.SingleAsync(t=>t.MaHanhTrinhNguon==h.MaHanhTrinh)).MaBanGiao;
            await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).ReceiveWarehouseAsync(backId,"ADMIN",2,"Shelf","Counted after failure",false));
            if (attempt == 1) {var received=await WarehouseReturns(retry);Assert.DoesNotContain(h.MaHanhTrinh,received.Ready);Assert.Empty(received.Pending);}
            if (attempt == 1) { await using var legacy = Open(); Assert.Null((await legacy.HanhTrinhDonHangs.FindAsync(h.MaHanhTrinh))!.SoKienThucNhan); }
            if (attempt == 1)
            {
                await using var inspected = Open();
                Assert.Null(await new WarehouseInspectionService(inspected).InspectAsync(new InspectionInput { MaDonHang=retry,MaKhoHang="K",ViTri="Shelf",SoKien=2,KhoiLuong=9,
                    MaPhanLoaiHang="XL_THUONG",BaoBi="Repacked",TinhTrang="Intact",KetQua=WarehouseRules.Pass,GhiChu="Reinspection after attempt; fee must stay frozen",DaGiuHang=true },"ADMIN"));
                Assert.Equal(16800,(await inspected.DonHangs.FindAsync(retry))!.PhiGiaoHang);
            }
            Assert.NotNull(await Assign(retry,"RETRY"));Assert.Null(await CloseBatch(retry));
        }
        await using(var db=Open()){var o=(await db.DonHangs.FindAsync(retry))!;Assert.Equal(DeliveryTaskKind.AwaitingSenderReturn,o.TrangThaiDonHang);Assert.Equal(8400,o.PhiHoanNguoiGui);Assert.Equal(3,await db.HanhTrinhDonHangs.CountAsync(h=>h.MaDonHang==retry));Assert.Null(await OperationalTestFactory.Operations(db).MarkSenderReturnAsync(retry,"ADMIN","Carrier fault; waive return",true));}
        Assert.NotNull(await Assign(retry,"RETRY"));Assert.Null(await Assign(retry,"RETRY",true));await Pickup(retry,"RETRY");await Start(retry,"RETRY");await Complete(retry,"RETRY",true);Assert.Null(await CloseBatch(retry));
        await using(var db=Open()) {var o=(await db.DonHangs.FindAsync(retry))!;Assert.Equal(DeliveryTaskKind.Returned,o.TrangThaiDonHang);Assert.Equal(3,o.SoLanGiaoKhach);Assert.Equal(0,o.PhiHoanNguoiGui);Assert.False(await db.ThanhToans.AnyAsync(t=>t.MaDonHang==retry));Assert.Equal(16800,o.PhiGiaoHang);}

        await NewShipper("CAP");Assert.Null(await CheckIn("CAP"));
        for(var i=0;i<20;i++) Assert.Null(await Assign(await Order(),"CAP"));
        Assert.NotNull(await Assign(await Order(),"CAP"));
        await NewShipper("CONFIG");Assert.Null(await CheckIn("CONFIG"));var configured=await Order();
        await using(var db=Open()) {Assert.Null(await OperationalTestFactory.Operations(db,attempts:2).AssignAsync(configured,"CONFIG","R","ADMIN"));Assert.Equal(2,(await db.DonHangs.FindAsync(configured))!.GioiHanLanGiao);}
        await NewShipper("DIFF");Assert.Null(await CheckIn("DIFF"));var mismatch=await Order();Assert.Null(await Assign(mismatch,"DIFF"));await Pickup(mismatch,"DIFF");var mismatchJourney=await Journey(mismatch);
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).RequestWarehouseReturnAsync(mismatchJourney.MaHanhTrinh,"DIFF","Packaging recount at warehouse"));
        string mismatchId;await using(var db=Open()) mismatchId=(await db.TaskHandovers.SingleAsync(b=>b.MaHanhTrinhNguon==mismatchJourney.MaHanhTrinh)).MaBanGiao;
        await using(var db=Open()) Assert.Null(await OperationalTestFactory.Operations(db).ReceiveWarehouseAsync(mismatchId,"ADMIN",1,"Held shelf","Explicit Admin exception: packaging discrepancy; hold pending inspection",true));
        await using(var db=Open()) {Assert.Equal(WarehouseRules.Held,(await db.DonHangs.FindAsync(mismatch))!.TrangThaiDonHang);Assert.Equal(TaskHandoverState.ExceptionAccepted,(await db.TaskHandovers.FindAsync(mismatchId))!.TrangThai);Assert.Equal(1,(await db.TonKhos.SingleAsync(t=>t.MaDonHang==mismatch)).SoLuongKienHang);}
        Assert.Null(await CloseBatch(mismatch));
        await NewShipper("WEIGHT",2);Assert.Null(await CheckIn("WEIGHT"));Assert.Null(await Assign(await Order(2),"WEIGHT"));Assert.NotNull(await Assign(await Order(1),"WEIGHT"));
        await NewShipper("R1");await NewShipper("R2");Assert.Null(await CheckIn("R1"));Assert.Null(await CheckIn("R2"));var raced=await Order();
        var claims=await Task.WhenAll(Assign(raced,"R1"),Assign(raced,"R2"));Assert.Equal(1,claims.Count(r=>r==null));var winner=await Journey(raced);
        await using(var db=Open()) Assert.Null(await new DeliveryHandoverService(db,new DeliveryShiftService(db)).ExportAsync(winner.MaHanhTrinh,"ADMIN"));
        var twoShippers=await Task.WhenAll(Receive(winner.MaHanhTrinh,"R1",2),Receive(winner.MaHanhTrinh,"R2",2));Assert.Equal(1,twoShippers.Count(r=>r==null));
        var receipts=await Task.WhenAll(Receive(winner.MaHanhTrinh,winner.MaNhanVien,2),Receive(winner.MaHanhTrinh,winner.MaNhanVien,2));Assert.All(receipts,r=>Assert.Null(r));
        Assert.NotNull(await Receive(winner.MaHanhTrinh,winner.MaNhanVien=="R1"?"R2":"R1",2));
        await using(var db=Open()){Assert.Equal(1,await db.HanhTrinhDonHangs.CountAsync(h=>h.MaDonHang==raced));Assert.Equal(1,await db.XuatKhos.CountAsync(x=>x.MaDonHang==raced));await db.Database.ExecuteSqlRawAsync("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS");}
        output.WriteLine("PASS: overnight attendance, approval and overlap, expiry A/B/C, stock handback, proof, retries max 3, sender return and COD isolation, 20-order/weight limits, competing Shippers, duplicate receipts, field handover and rollback across two saves.");
    }
}
