#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SDMS.Data;
using SDMS.Controllers;
using SDMS.Models;
using SDMS.Services;
using Xunit;
using Xunit.Abstractions;

namespace SDMS.Tests;

public class CodPhase4Tests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("0",true)] [InlineData("0.01",true)] [InlineData("1000000000",true)]
    [InlineData("-1",false)] [InlineData("1.001",false)] [InlineData("1000000000.01",false)]
    public void Money_boundaries_preserve_decimal_precision(string value,bool valid) => Assert.Equal(valid,CodLedgerService.Money(decimal.Parse(value,System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Old_collected_submitted_reconciled_labels_are_not_evidence_of_actual_cash_or_payout()
    {
        foreach(var state in new[]{CodPaymentState.Collected,CodPaymentState.Submitted,CodPaymentState.Reconciled})
        {
            var b=CodLedgerService.Balance(new ThanhToan {SoTienThanhToan=100,TrangThaiThanhToan=state,DonHang=new DonHang{SoTienCOD=100}});
            Assert.False(b.Known);Assert.Equal(0,b.Collected);Assert.Equal(0,b.Received);Assert.Equal(0,b.Paid);Assert.Equal(0,b.Payable);Assert.False(b.Reconciled);
        }
        var zero = new ThanhToan { CodExpected=100, CodCollected=0, CodRevision=1 };
        var decision=new CodDocument{Kind="Reconcile",Status="Confirmed"};zero.CodEntries.Add(new CodEntry{Amount=0,Revision=1,Document=decision});
        Assert.Equal("Chưa đủ điều kiện",CodLedgerService.Balance(zero).PayoutState);
    }

    [LocalSqlServerFact]
    public async Task Sql_ledger_preserves_legacy_and_handles_partial_grouped_cash_discrepancies_adjustments_concurrency_payout_and_shift_close()
    {
        Assert.Equal(@".\SQLEXPRESS",Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER"));
        var name="SDMS_Phase4_Test_"+Guid.NewGuid().ToString("N")[..10];
        var cs=new SqlConnectionStringBuilder{DataSource=@".\SQLEXPRESS",InitialCatalog="master",IntegratedSecurity=true,TrustServerCertificate=true};
        await using(var connection=new SqlConnection(cs.ConnectionString)){await connection.OpenAsync();await using var cmd=connection.CreateCommand();cmd.CommandText=$"CREATE DATABASE [{name}]";await cmd.ExecuteNonQueryAsync();LocalSqlServerFactAttribute.RecordDatabase(name);}
        cs.InitialCatalog=name;var options=new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(cs.ConnectionString).Options;
        ApplicationDbContext Open()=>new(options);
        await using(var db=Open())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261208074418_CompleteDeliveryShiftOperations");
            var schemaError = await Assert.ThrowsAsync<InvalidOperationException>(() => DatabaseSchemaGuard.EnsureCurrentAsync(db));
            Assert.Contains("migration(s) pending", schemaError.Message);
            Assert.DoesNotContain("20261210035421_CompleteCodFinancialLedger", await db.Database.GetAppliedMigrationsAsync());
            foreach(var id in new[]{"A","S","OTHER"})db.NhanViens.Add(new NhanVien{MaNhanVien=id,HoTen=id,ChucVu=id=="A"?RoleNames.Admin:RoleNames.Shipper,TrangThaiLamViec="Đang làm việc",NgaySinh=new DateTime(1990,1,1)});
            db.KhachHangs.AddRange(new KhachHang{MaKhachHang="C",HoTen="Customer",SoDienThoai="0900000011"},new KhachHang{MaKhachHang="C2",HoTen="Other customer",SoDienThoai="0900000012"});await db.SaveChangesAsync();
            foreach(var state in new[]{CodPaymentState.Collected,CodPaymentState.Submitted,CodPaymentState.Reconciled})
            {
                var id="OLD"+Guid.NewGuid().ToString("N")[..8];db.DonHangs.Add(new DonHang{MaDonHang=id,MaKhachHang="C",TenNguoiNhan="Old recipient",SoDienThoaiNguoiNhan="0900000000",DiaChiNguoiNhan="Old address",SoTienCOD=100});await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan) VALUES ({id},{id},N'OTHER',100,N'COD',GETDATE(),{state})");
            }
            await db.Database.MigrateAsync();await DatabaseSchemaGuard.EnsureCurrentAsync(db);
            var old=await db.ThanhToans.ToListAsync();Assert.Equal(3,old.Count);
            Assert.All(old,p=>{Assert.Null(p.CodCollected);Assert.Null(p.CodExpected);Assert.Equal(100,p.SoTienThanhToan);});Assert.Empty(await db.CodDocuments.ToListAsync());
            Assert.Equal(new[]{CodPaymentState.Reconciled,CodPaymentState.Submitted,CodPaymentState.Collected}.OrderBy(s=>s),old.Select(p=>p.TrangThaiThanhToan!).OrderBy(s=>s));
            Assert.NotNull(await new CodLedgerService(db).ShiftBlockAsync("OTHER"));
        }
        await using(var db=Open())
        {
            db.Users.Add(new ApplicationUser{Id="COD_INPUT_CUSTOMER",UserName="cod-input-test",FullName="COD input test"});
            (await db.KhachHangs.FindAsync("C"))!.UserId="COD_INPUT_CUSTOMER";await db.SaveChangesAsync();
            var controller=new CustomerController(db){ControllerContext=new Microsoft.AspNetCore.Mvc.ControllerContext{HttpContext=new Microsoft.AspNetCore.Http.DefaultHttpContext
                {User=new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[]{new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier,"COD_INPUT_CUSTOMER")},"Test"))}}};
            DonHang Request(decimal cod)=>new(){TenNguoiNhan="COD precision test",SoDienThoaiNguoiNhan="0900000030",DiaChiNguoiNhan="TP. Hồ Chí Minh",AddressDetail="Test address",SoTienCOD=cod,HinhThucThanhToan="COD"};
            var items=new List<ManualItemInput>{new(){TenHangHoa="Test parcel",KhoiLuong=1,SoLuong=1}};
            var beforeOrders=await db.DonHangs.CountAsync();var beforeGoods=await db.HangHoas.CountAsync();var beforeDetails=await db.ChiTietDonHangs.CountAsync();
            foreach(var invalid in new[]{1.005m,0.001m,-1m,1_000_000_000.01m})Assert.IsType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>(await controller.CreateOrder(Request(invalid),items));
            Assert.Equal(beforeOrders,await db.DonHangs.CountAsync());Assert.Equal(beforeGoods,await db.HangHoas.CountAsync());Assert.Equal(beforeDetails,await db.ChiTietDonHangs.CountAsync());
            foreach(var valid in new[]{0m,1.01m,1_000_000_000m})
            {
                var order=Request(valid);Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToActionResult>(await controller.CreateOrder(order,items));
                Assert.Equal(valid,await db.DonHangs.AsNoTracking().Where(d=>d.MaDonHang==order.MaDonHang).Select(d=>d.SoTienCOD).SingleAsync());
            }
        }
        async Task<string> Account(decimal expected=100,decimal? actual=100,string shipper="S",string customer="C")
        {
            await using var db=Open();var id="P"+Guid.NewGuid().ToString("N")[..12];
            db.DonHangs.Add(new DonHang{MaDonHang=id,MaKhachHang=customer,TenNguoiNhan="Recipient",SoDienThoaiNguoiNhan="0900000001",DiaChiNguoiNhan="Address",SoTienCOD=expected,TrangThaiDonHang=OrderStateMachine.GiaoThanhCong});
            db.ThanhToans.Add(new ThanhToan{MaThanhToan=id,MaDonHang=id,MaShipper=shipper,SoTienThanhToan=actual??100,CodExpected=actual==null?null:expected,CodCollected=actual,PhuongThucThanhToan="COD",TrangThaiThanhToan=CodPaymentState.Collected});await db.SaveChangesAsync();return id;
        }
        CodLineInput Line(string id,decimal amount)=>new(){PaymentId=id,Amount=amount};
        async Task<string?> Record(string kind,CodLineInput[] lines,string actor="A",Guid? key=null,string? responsible=null,string? plan=null,bool close=false)
        {await using var db=Open();return await new CodLedgerService(db).CreateAsync(actor,kind,key??Guid.NewGuid(),lines,"Counted evidence and reason","private-proof.pdf",responsible,plan,close);}
        async Task<CodBalance> Balance(string id){await using var db=Open();return CodLedgerService.Balance(await new CodLedgerService(db).Accounts().AsNoTracking().SingleAsync(p=>p.MaThanhToan==id));}
        async Task<string> Declare(CodLineInput[] lines,Guid? key=null){var request=key??Guid.NewGuid();Assert.Null(await Record("Remittance",lines,"S",request));await using var db=Open();return (await db.CodDocuments.SingleAsync(d=>d.RequestId==request)).Id;}
        async Task<string?> Confirm(string id,CodLineInput[] lines,string? responsible=null,string? plan=null)
        {await using var db=Open();return await new CodLedgerService(db).ConfirmAsync(id,"A",lines,"Admin counted","receipt.pdf",responsible,plan);}
        var legacy=await Account(actual:null);Assert.NotNull(await Record("Remittance",[Line(legacy,20)],"S"));Assert.Null(await Record("VerifyLegacy",[Line(legacy,80)],responsible:"Carrier",plan:"Verify 20 short by signed historical evidence"));
        Assert.Equal(80,(await Balance(legacy)).Collected);Assert.Equal(100,(await Balance(legacy)).Account.SoTienThanhToan);
        Assert.Equal(100,(await Balance(legacy)).Account.CodExpected);
        Assert.NotNull(await Record("VerifyLegacy",[Line(legacy,100)]));
        // Keep this verified shortage on another employee so the main shift has only its own responsibility.
        await using(var db=Open()){(await db.ThanhToans.FindAsync(legacy))!.MaShipper="OTHER";await db.SaveChangesAsync();}
        var full=await Account();var shortPaid=await Account(actual:80);var over=await Account(actual:120);
        Assert.NotNull(await Record("AdjustReceipt",[Line(full,decimal.MinValue)],responsible:"Admin",plan:"Reject out-of-range input without overflow"));
        Assert.Equal(-20,(await Balance(shortPaid)).CollectionDifference);Assert.Equal(20,(await Balance(over)).CollectionDifference);
        var request=Guid.NewGuid();var grouped=await Declare([Line(full,40),Line(shortPaid,30)],request);
        Assert.Null(await Record("Remittance",[Line(full,40),Line(shortPaid,30)],"S",request));
        Assert.NotNull(await Record("Remittance",[Line(full,41)],"S",request));
        Assert.Equal(100,(await Balance(full)).Held);Assert.Equal(40,(await Balance(full)).Reserved);
        Assert.NotNull(await Record("Remittance",[Line(full,61)],"S"));Assert.NotNull(await Record("Remittance",[Line(full,1)],"OTHER"));
        Assert.NotNull(await Record("Remittance",[Line(full,1)],"A"));
        Assert.NotNull(await Record("Reconcile",[Line(full,40)]));
        Assert.NotNull(await Confirm(grouped,[Line(full,40)]));
        Assert.NotNull(await Confirm(grouped,[Line(full,35),Line(shortPaid,30)]));
        Assert.Null(await Confirm(grouped,[Line(full,35),Line(shortPaid,30)],"Shipper S","Retain missing 5 under counted cash responsibility"));
        Assert.Equal(65,(await Balance(full)).Held);Assert.Equal(-5,(await Balance(full)).HandoverDifference);
        Assert.Null(await Confirm(grouped,[Line(full,35),Line(shortPaid,30)]));
        Assert.NotNull(await Confirm(grouped,[Line(full,40),Line(shortPaid,30)]));
        await using(var db=Open())Assert.NotNull(await new CodLedgerService(db).CancelAsync(grouped,"A","Cannot cancel confirmed"));
        var remaining=await Declare([Line(full,65),Line(shortPaid,50),Line(over,120)]);
        Assert.Null(await Confirm(remaining,[Line(full,65),Line(shortPaid,50),Line(over,120)]));
        Assert.Equal(0,(await Balance(full)).Held);Assert.Equal(100,(await Balance(full)).Received);
        Assert.NotNull(await Record("Reconcile",[Line(shortPaid,100)]));
        Assert.Null(await Record("Reconcile",[Line(shortPaid,80),Line(over,100),Line(full,100)],responsible:"Carrier/Admin",plan:"Sender accepts 20 short; 20 excess kept for refund; prior 5 recovered"));
        Assert.Equal(100,(await Balance(full)).Payable);
        var payoutKey=Guid.NewGuid();Assert.Null(await Record("Payout",[Line(full,40),Line(shortPaid,20)],key:payoutKey));
        Assert.Null(await Record("Payout",[Line(full,40),Line(shortPaid,20)],key:payoutKey));Assert.Equal(40,(await Balance(full)).Paid);
        Assert.NotNull(await Record("Payout",[Line(full,61)]));
        var otherCustomer=await Account(customer:"C2",shipper:"OTHER");Assert.NotNull(await Record("Payout",[Line(full,1),Line(otherCustomer,1)]));
        var concurrent=await Task.WhenAll(Record("Payout",[Line(full,60)]),Record("Payout",[Line(full,60)]));Assert.Equal(1,concurrent.Count(e=>e==null));Assert.Equal(100,(await Balance(full)).Paid);
        Assert.Null(await Record("Payout",[Line(shortPaid,60),Line(over,100)]));Assert.Equal(80,(await Balance(shortPaid)).Paid);
        Assert.NotNull(await Record("AdjustReceipt",[Line(full,-1)],responsible:"Admin",plan:"Cannot erase funds paid"));
        Assert.Null(await Record("AdjustReceipt",[Line(over,-20)],responsible:"Admin",plan:"Refund excess collected to recipient, proof attached"));
        Assert.False((await Balance(over)).Reconciled);Assert.Equal(0,(await Balance(over)).Payable);Assert.Equal(100,(await Balance(over)).Paid);
        Assert.Null(await Record("AdjustCollection",[Line(over,-20)],responsible:"Admin",plan:"Recipient refund completed"));
        Assert.Null(await Record("Reconcile",[Line(over,100)]));
        // Failed SQL save rolls back the entire multi-order payout and audit.
        var rollback=await Account();var rollback2=await Account();var remit=await Declare([Line(rollback,100),Line(rollback2,100)]);Assert.Null(await Confirm(remit,[Line(rollback,100),Line(rollback2,100)]));Assert.Null(await Record("Reconcile",[Line(rollback,100),Line(rollback2,100)]));
        await using(var db=Open())await db.Database.ExecuteSqlRawAsync("ALTER TABLE PhanBoCOD ADD CONSTRAINT CK_TestRollbackCOD CHECK (Amount <> 13)");
        int beforeDocs,beforeAudit;await using(var db=Open()){beforeDocs=await db.CodDocuments.CountAsync();beforeAudit=await db.NhatKyHeThongs.CountAsync();}
        Assert.NotNull(await Record("Payout",[Line(rollback,11),Line(rollback2,13)]));Assert.Equal(0,(await Balance(rollback)).Paid);Assert.Equal(0,(await Balance(rollback2)).Paid);
        await using(var db=Open()){Assert.Equal(beforeDocs,await db.CodDocuments.CountAsync());Assert.Equal(beforeAudit,await db.NhatKyHeThongs.CountAsync());}
        await using(var db=Open())await db.Database.ExecuteSqlRawAsync("ALTER TABLE PhanBoCOD DROP CONSTRAINT CK_TestRollbackCOD");
        var cashPlan=await Account();var part=await Declare([Line(cashPlan,40)]);Assert.Null(await Confirm(part,[Line(cashPlan,40)]));
        await using(var db=Open())
        {
            db.CaLamViecs.Add(new CaLamViec{MaCa="CASH",TenCa="Cash test",GioBatDau=DateTime.Today,GioKetThuc=DateTime.Today.AddHours(8)});
            db.PhanCongCas.Add(new PhanCongCa{MaPhanCongCa="CASH_S",MaCa="CASH",MaNhanVien="S",NgayLam=DateTime.Today.AddDays(-1),GioVaoThucTe=DateTime.Today.AddDays(-1),GioRaThucTe=DateTime.Today,TrangThai=ShiftAssignmentState.CheckedOut});await db.SaveChangesAsync();
            Assert.NotNull(await OperationalTestFactory.Operations(db).CloseShiftAsync("CASH_S","A","Cash is still held"));
        }
        Assert.NotNull(await Record("Reconcile",[Line(cashPlan,40)],close:true));
        Assert.Null(await Record("Reconcile",[Line(cashPlan,40)],responsible:"Shipper S",plan:"Cash 60 remains with S; close approval will follow"));
        var beforePlan=await Balance(cashPlan);Assert.False(beforePlan.HasCashPlan);
        Assert.NotNull(await Record("CashPlan",[Line(cashPlan,0)],actor:"S",responsible:"S",plan:"Wrong actor",close:true));
        Assert.NotNull(await Record("CashPlan",[Line(cashPlan,40)],responsible:"S",plan:"Cannot change approval amount",close:true));
        Assert.NotNull(await Record("CashPlan",[Line(cashPlan,0)],close:true));
        var planKey=Guid.NewGuid();
        Assert.Null(await Record("CashPlan",[Line(cashPlan,0)],key:planKey,responsible:"Shipper S",plan:"Cash 60 under signed custody, approved to close",close:true));
        Assert.Null(await Record("CashPlan",[Line(cashPlan,0)],key:planKey,responsible:"Shipper S",plan:"Cash 60 under signed custody, approved to close",close:true));
        var afterPlan=await Balance(cashPlan);
        Assert.True(afterPlan.HasCashPlan);Assert.Equal(beforePlan.Account.CodRevision,afterPlan.Account.CodRevision);
        Assert.Equal(beforePlan.Received,afterPlan.Received);Assert.Equal(beforePlan.Collected,afterPlan.Collected);Assert.Equal(beforePlan.Paid,afterPlan.Paid);Assert.Equal(beforePlan.Approved,afterPlan.Approved);
        Assert.Equal(beforePlan.Resolution!.Document.Id,afterPlan.Resolution!.Document.Id);Assert.False(afterPlan.Resolution.Document.AllowShiftClose);
        await using(var db=Open())Assert.Equal(1,await db.CodDocuments.CountAsync(d=>d.RequestId==planKey));
        await using(var db=Open())
        {
            Assert.Null(await new CodLedgerService(db).ShiftBlockAsync("S"));
            Assert.Null(await OperationalTestFactory.Operations(db).CloseShiftAsync("CASH_S","A","Signed responsibility approved, no need to wait for customer payout"));
            Assert.Equal(60,(await db.PhanCongCas.FindAsync("CASH_S"))!.CodDangGiuLucChot);
        }
        Assert.Equal(40,(await Balance(cashPlan)).Payable); // Customer payout is not a prerequisite for shift closure.
        var reserved=await Account();var duplicateKey=Guid.NewGuid();
        var declarations=await Task.WhenAll(Record("Remittance",[Line(reserved,100)],"S",duplicateKey),Record("Remittance",[Line(reserved,100)],"S",duplicateKey));Assert.All(declarations,e=>Assert.Null(e));
        await using(var db=Open()){Assert.Equal(1,await db.CodDocuments.CountAsync(d=>d.RequestId==duplicateKey));var d=await db.CodDocuments.SingleAsync(d=>d.RequestId==duplicateKey);Assert.Null(await new CodLedgerService(db).CancelAsync(d.Id,"S","Counted cancellation"));}
        Assert.Equal(0,(await Balance(reserved)).Reserved);
        await using(var db=Open())
        {
            var shipping=(await db.DonHangs.FindAsync(full))!;shipping.PhiGiaoHang=12345;
            db.DonHangs.Add(new DonHang{MaDonHang="RETURN_FEE",MaKhachHang="C",TenNguoiNhan="Recipient",SoDienThoaiNguoiNhan="0900000001",DiaChiNguoiNhan="Address",TrangThaiDonHang=DeliveryTaskKind.Returned,PhiHoanNguoiGui=500,SoTienCOD=1000000});
            await db.SaveChangesAsync();
            var report=new AdminController(db,null!,new DeliveryShiftService(db),OperationalTestFactory.Operations(db));
            await report.OrderReport();Assert.Equal(12345m,(decimal)report.ViewBag.TongDoanhThu);Assert.Equal(500m,(decimal)report.ViewBag.ReturnFees);
            async Task<double> Rate()=>((AdminDashboardViewModel)((Microsoft.AspNetCore.Mvc.ViewResult)await report.Index()).Model!).SuccessRate;
            Assert.Equal(0,await Rate());
            HanhTrinhDonHang Journey(string id,string state,string kind=DeliveryTaskKind.Customer)=>new(){MaHanhTrinh=id,MaDonHang=full,MaNhanVien="S",TrangThai=state,LoaiNhiemVu=kind,ThoiGianHoanThanh=DateTime.Now};
            db.HanhTrinhDonHangs.AddRange(Journey("KPI_HANDOVER",DeliveryJourneyState.HandedOver),Journey("KPI_SUCCESS",DeliveryJourneyState.Succeeded));await db.SaveChangesAsync();
            Assert.Equal(100,await Rate());
            db.HanhTrinhDonHangs.AddRange(Journey("KPI_FAIL",DeliveryJourneyState.Failed),Journey("KPI_STOCK",DeliveryJourneyState.ReturnedToWarehouse),Journey("KPI_WITHDRAW",DeliveryJourneyState.Withdrawn),Journey("KPI_RETURN",DeliveryTaskKind.Returned,DeliveryTaskKind.SenderReturn),Journey("KPI_RETURN_FAIL",DeliveryTaskKind.ReturnFailed,DeliveryTaskKind.SenderReturn),Journey("KPI_RETURN_OLD",DeliveryJourneyState.Succeeded,DeliveryTaskKind.SenderReturn),Journey("KPI_ACTIVE",DeliveryJourneyState.Delivering));await db.SaveChangesAsync();
            Assert.Equal(50,await Rate());
            var oldSuccess=Journey("KPI_LEGACY","Thành công");oldSuccess.ThoiGianHoanThanh=null;db.HanhTrinhDonHangs.Add(oldSuccess);await db.SaveChangesAsync();Assert.Equal(66.7,await Rate());
            await db.Database.ExecuteSqlRawAsync("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS");Assert.Equal(3,await db.Roles.CountAsync());
        }
        Assert.Null(await Record("AdjustReceipt",[Line(cashPlan,1)],responsible:"Admin",plan:"New counted receipt invalidates previous plan"));
        Assert.False((await Balance(cashPlan)).HasCashPlan);
        output.WriteLine("PASS: "+name+"; historical nullable verification, grouped/partial remittance, differences, append-only corrections, guarded reconciliation/payout, concurrent requests, rollback, cash responsibility shift gate.");
    }
}
