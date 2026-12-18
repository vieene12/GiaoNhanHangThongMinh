// ============================================================================
// CodLedgerService.cs — Dịch vụ kế toán sổ cái COD (chứng từ bất biến, phân bổ tiền,
// xử lý thiếu/thừa, chi trả khách hàng, chống trùng RequestId và ràng buộc chốt ca).
// ============================================================================

using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed record CodBalance(ThanhToan Account, bool Known, decimal Expected, decimal Collected,
    decimal Declared, decimal Received, decimal Reserved, decimal Paid, CodEntry? Resolution)
{
    public decimal Held => Math.Max(0, Collected - Received);
    public decimal CollectionDifference => Collected - Expected;
    public decimal HandoverDifference => Account.CodEntries.Where(e => e.Document.Kind == "Remittance" && e.Document.Status == "Confirmed").Sum(e => e.Actual!.Value - e.Amount);
    public bool Reconciled => Known && Reserved == 0 && Resolution?.Revision == Account.CodRevision;
    public decimal Approved => Reconciled ? Resolution!.Amount : 0;
    public decimal Payable => Math.Max(0, Approved - Paid);
    public bool HasCashPlan => Reconciled &&
        ((Resolution!.Document.AllowShiftClose && !string.IsNullOrWhiteSpace(Resolution.Document.Plan))
        || Account.CodEntries.Any(e => e.Revision == Account.CodRevision && e.Document.Kind == "CashPlan"
            && e.Document.Status == "Confirmed" && e.Document.AllowShiftClose
            && !string.IsNullOrWhiteSpace(e.Document.Responsible) && !string.IsNullOrWhiteSpace(e.Document.Plan)));
    public string CollectionState => Known ? "Đã khai báo thu" : "Chưa xác minh thu";
    public string HandoverState => Received <= 0 ? "Chưa nộp" : Received < Collected ? "Nộp một phần" : "Đã nộp đủ";
    public string ReconcileState => Reconciled ? "Đã đối soát" : !Known ? "Chờ xác minh" : CollectionDifference != 0 || HandoverDifference != 0 ? "Có chênh lệch" : "Chờ xác minh";
    public string PayoutState => !Reconciled || (Approved == 0 && Expected > 0) ? "Chưa đủ điều kiện" : Paid == 0 && Payable > 0 ? "Chờ thanh toán" : Payable > 0 ? "Thanh toán một phần" : "Đã thanh toán";
}

public sealed class CodLedgerService(ApplicationDbContext db)
{
    public static string KindLabel(string kind) => kind switch
    {
        "Remittance" => "Bàn giao COD", "VerifyLegacy" => "Xác minh thu lịch sử", "AdjustCollection" => "Điều chỉnh thực thu",
        "AdjustReceipt" => "Điều chỉnh thực nhận", "Reconcile" => "Đối soát và duyệt", "Payout" => "Thanh toán Customer",
        "CashPlan" => "Duyệt bổ sung trách nhiệm tiền chốt ca", _ => kind
    };
    public static string StatusLabel(string status) => status switch { "Pending" => "Chờ xác nhận", "Confirmed" => "Đã xác nhận", "Cancelled" => "Đã hủy", _ => status };
    public static bool Money(decimal amount) => amount >= 0 && amount <= 1_000_000_000m && decimal.Round(amount, 2) == amount;
    private static bool SignedMoney(decimal amount) => amount >= -1_000_000_000m && amount <= 1_000_000_000m && decimal.Round(amount, 2) == amount;
    public static bool IsCod(ThanhToan p) => p.PhuongThucThanhToan is "COD" or "Tiền mặt (COD)";
    // shortcut: one SQL lock serializes COD for this project; use account locks if measured load requires it.
    public static Task LockAsync(ApplicationDbContext db) => db.Database.ExecuteSqlRawAsync("""
        DECLARE @result int;
        EXEC @result=sys.sp_getapplock @Resource=N'SDMS.COD.Ledger',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
        IF @result<0 THROW 51004,N'COD is busy; retry after checking the result.',1;
        """);

    public static CodBalance Balance(ThanhToan p)
    {
        var entries = p.CodEntries.Where(e => e.Document.Status == "Confirmed").ToList();
        var verification = entries.SingleOrDefault(e => e.Document.Kind == "VerifyLegacy");
        var known = p.CodCollected != null || verification != null;
        var collected = (p.CodCollected ?? verification?.Amount ?? 0) + entries.Where(e => e.Document.Kind == "AdjustCollection").Sum(e => e.Amount);
        var received = entries.Where(e => e.Document.Kind == "Remittance").Sum(e => e.Actual ?? 0) + entries.Where(e => e.Document.Kind == "AdjustReceipt").Sum(e => e.Amount);
        var pending = p.CodEntries.Where(e => e.Document.Kind == "Remittance" && e.Document.Status == "Pending").Sum(e => e.Amount);
        var resolution = entries.Where(e => e.Document.Kind == "Reconcile").OrderByDescending(e => e.Revision).ThenByDescending(e => e.Document.CreatedAt).FirstOrDefault();
        return new(p, known, p.CodExpected ?? p.DonHang?.SoTienCOD ?? 0, collected,
            p.CodEntries.Where(e => e.Document.Kind == "Remittance" && e.Document.Status != "Cancelled").Sum(e => e.Amount), received, pending,
            entries.Where(e => e.Document.Kind == "Payout").Sum(e => e.Amount), resolution);
    }

    public IQueryable<ThanhToan> Accounts() => db.ThanhToans.Include(p => p.DonHang).Include(p => p.CodEntries).ThenInclude(e => e.Document)
        .Where(p => p.PhuongThucThanhToan == "COD" || p.PhuongThucThanhToan == "Tiền mặt (COD)").AsSplitQuery();

    public async Task<string?> ShiftBlockAsync(string shipper)
    {
        var accounts = await Accounts().Where(p => p.MaShipper == shipper).ToListAsync();
        if (accounts.Select(Balance).Any(b => !b.Known || b.Reserved > 0 || (b.Held > 0 && !b.HasCashPlan)
            || (!b.Reconciled && (b.CollectionDifference != 0 || b.HandoverDifference != 0))))
            return "Không chốt ca: COD chưa xác minh, còn kê khai chờ nhận hoặc tiền chưa bàn giao/chưa có phương án trách nhiệm được Admin duyệt.";
        return null;
    }

    public async Task<decimal> HeldAsync(string shipper, string? batch = null)
    {
        var accounts = await Accounts().Where(p => p.MaShipper == shipper).ToListAsync();
        if (batch != null)
        {
            var orders = await db.HanhTrinhDonHangs.Where(h => h.MaDotGiaoHang == batch).Select(h => h.MaDonHang).ToListAsync();
            accounts = accounts.Where(p => orders.Contains(p.MaDonHang)).ToList();
        }
        return accounts.Select(Balance).Sum(b => b.Held);
    }

    public async Task<string?> CreateAsync(string actor, string kind, Guid requestId, IReadOnlyList<CodLineInput> lines,
        string note, string? proof = null, string? responsible = null, string? plan = null, bool allowShiftClose = false)
    {
        if (requestId == Guid.Empty || lines.Count is < 1 or > 100 || lines.Select(l => l.PaymentId).Distinct().Count() != lines.Count
            || lines.Any(l => string.IsNullOrEmpty(l.PaymentId) || l.PaymentId.Length > 20) || !Text(note,500)) return "Cần mã yêu cầu, 1–100 đơn khác nhau và ghi chú hợp lệ.";
        if (responsible?.Length > 255 || plan?.Length > 500 || proof?.Length > 255) return "Thông tin trách nhiệm/chứng từ quá dài.";
        if (kind is not ("Remittance" or "VerifyLegacy" or "AdjustCollection" or "AdjustReceipt" or "Reconcile" or "Payout" or "CashPlan")) return "Loại chứng từ không hợp lệ.";
        if (lines.Any(l => !SignedMoney(l.Amount) || (l.Amount < 0 && kind is not ("AdjustCollection" or "AdjustReceipt")))) return "Số tiền không hợp lệ, tối đa 2 chữ số thập phân.";
        if (kind is "Remittance" or "Payout" && lines.Any(l => l.Amount <= 0)) return "Phân bổ phải lớn hơn 0.";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { actor,kind,lines=lines.OrderBy(l=>l.PaymentId),note,responsible,plan,allowShiftClose }))));
        return await RunAsync(async () =>
        {
            var employee = await db.NhanViens.SingleOrDefaultAsync(n => n.MaNhanVien == actor && n.TrangThaiLamViec == "Đang làm việc");
            if (employee?.ChucVu != (kind == "Remittance" ? RoleNames.Shipper : RoleNames.Admin)) return "Không có quyền lập chứng từ này.";
            var previous = await db.CodDocuments.SingleOrDefaultAsync(d => d.RequestId == requestId);
            if (previous != null) return previous.Fingerprint == hash ? null : "Mã yêu cầu đã được dùng cho nội dung khác.";
            if (kind != "Remittance" && !Text(proof,255)) return "Cần chứng từ đính kèm.";
            var ids=lines.Select(l=>l.PaymentId).ToList(); var accounts = await Accounts().Where(p=>ids.Contains(p.MaThanhToan)).ToListAsync();
            if (accounts.Count != lines.Count) return "Không tìm thấy khoản COD.";
            if (kind == "Remittance" && accounts.Any(p=>p.MaShipper != actor)) return "Không được kê khai tiền của Shipper khác.";
            if (kind == "Payout" && accounts.Select(p=>p.DonHang!.MaKhachHang).Distinct().Count()!=1) return "Một phiếu thanh toán chỉ cho một Customer.";
            var document = new CodDocument { Id=Id(),RequestId=requestId,Fingerprint=hash,Kind=kind,CreatedBy=actor,Note=note.Trim(),Proof=proof,
                Responsible=responsible,Plan=plan,AllowShiftClose=allowShiftClose,Status=kind=="Remittance"?"Pending":"Confirmed",ConfirmedBy=kind=="Remittance"?null:actor,ConfirmedAt=kind=="Remittance"?null:DateTime.Now };
            foreach(var line in lines)
            {
                var p=accounts.Single(p=>p.MaThanhToan==line.PaymentId); var b=Balance(p);
                if (kind != "VerifyLegacy" && !b.Known) return "COD lịch sử chưa xác minh; không dùng số tiền cũ làm thực thu.";
                switch(kind)
                {
                    case "VerifyLegacy":
                        if(b.Known) return "Khoản thu đã xác minh; cần lập điều chỉnh, không ghi đè.";
                        if(line.Amount!=b.Expected && (!Text(responsible,255)||!Text(plan,500))) return "Xác minh lịch sử có chênh lệch cần trách nhiệm và phương án theo chứng từ.";
                        p.CodExpected ??= p.DonHang!.SoTienCOD;
                        break;
                    case "Remittance": if(line.Amount > b.Held-b.Reserved) return "Kê khai vượt tiền đang giữ hoặc đã được giữ chỗ bởi kê khai khác."; break;
                    case "AdjustCollection":
                    case "AdjustReceipt":
                        if(line.Amount==0 || !Text(responsible,255) || !Text(plan,500)) return "Điều chỉnh cần số tiền khác 0, nguyên nhân, trách nhiệm và phương án.";
                        var adjusted=(kind=="AdjustCollection"?b.Collected:b.Received)+line.Amount;
                        if(!Money(adjusted) || adjusted < b.Paid || b.Reserved>0) return "Điều chỉnh làm số dư âm/nhỏ hơn đã thanh toán hoặc còn kê khai chờ nhận.";
                        break;
                    case "Reconcile":
                        if(b.Reserved>0 || line.Amount>b.Received || line.Amount>b.Expected || line.Amount<b.Paid) return "Chưa thể đối soát: còn giao dịch chờ nhận hoặc số duyệt vượt thực nhận/phải thu, nhỏ hơn đã thanh toán.";
                        if((b.CollectionDifference!=0 || b.HandoverDifference!=0 || b.Held>0 || line.Amount!=b.Expected || allowShiftClose) && (!Text(responsible,255)||!Text(plan,500))) return "Chênh lệch cần nguyên nhân, người chịu trách nhiệm, phương án và chứng từ.";
                        if(b.Reconciled) return "Đã đối soát phiên bản này; điều chỉnh có chứng từ trước khi đối soát lại.";
                        break;
                    case "CashPlan":
                        if(!b.Reconciled || b.Held<=0 || b.HasCashPlan) return "Cần khoản đã đối soát đúng phiên bản, còn tiền giữ và chưa được duyệt phương án chốt ca.";
                        if(line.Amount!=0 || !allowShiftClose || !Text(responsible,255) || !Text(plan,500)) return "Phê duyệt bổ sung không đổi số tiền (nhập 0); cần trách nhiệm, phương án và xác nhận chốt ca.";
                        break;
                    case "Payout": if(!b.Reconciled || line.Amount>b.Payable || line.Amount>b.Received-b.Paid) return "Không đủ số dư được duyệt/thực nhận để thanh toán Customer."; break;
                }
                if(kind is not ("Reconcile" or "Payout" or "CashPlan")) p.CodRevision++;
                document.Entries.Add(new CodEntry { PaymentId=p.MaThanhToan,Amount=line.Amount,Revision=p.CodRevision });
            }
            db.CodDocuments.Add(document); Audit(actor,"Lập chứng từ COD",document.Id); return null;
        });
    }

    public Task<string?> ConfirmAsync(string documentId,string admin,IReadOnlyList<CodLineInput> actual,string note,string proof,string? responsible,string? plan) => RunAsync(async () =>
    {
        if(!await IsAdminAsync(admin) || !Text(note,500) || !Text(proof,255) || responsible?.Length>255 || plan?.Length>500) return "Admin phải ghi chú và đính kèm chứng từ hợp lệ.";
        var doc=await db.CodDocuments.Include(d=>d.Entries).ThenInclude(e=>e.Payment).SingleOrDefaultAsync(d=>d.Id==documentId && d.Kind=="Remittance");
        if(doc==null) return "Không có kê khai.";
        if(actual.Count!=doc.Entries.Count || actual.Select(l=>l.PaymentId).Distinct().Count()!=actual.Count || actual.Any(l=>!Money(l.Amount)) || doc.Entries.Any(e=>!actual.Any(l=>l.PaymentId==e.PaymentId))) return "Phải phân bổ đủ số thực nhận từng đơn, không trùng.";
        if(doc.Status=="Confirmed") return doc.Entries.All(e=>e.Actual==actual.Single(l=>l.PaymentId==e.PaymentId).Amount)?null:"Đã xác nhận; chỉ được lập điều chỉnh mới.";
        if(doc.Status!="Pending") return "Kê khai đã hủy.";
        if(doc.Entries.Any(e=>e.Amount!=actual.Single(l=>l.PaymentId==e.PaymentId).Amount) && (!Text(responsible,255)||!Text(plan,500))) return "Số thực nhận khác kê khai: cần nguyên nhân, người chịu trách nhiệm và phương án.";
        foreach(var e in doc.Entries){e.Actual=actual.Single(l=>l.PaymentId==e.PaymentId).Amount;e.Payment.CodRevision++;}
        doc.Status="Confirmed";doc.ConfirmedBy=admin;doc.ConfirmedAt=DateTime.Now;doc.Proof=proof;doc.Note += "\nAdmin: "+note;doc.Responsible=responsible;doc.Plan=plan;
        if(doc.Note.Length>500) return "Tổng ghi chú vượt 500 ký tự.";
        Audit(admin,"Xác nhận thực nhận COD",doc.Id);return null;
    });

    public Task<string?> CancelAsync(string id,string actor,string reason) => RunAsync(async () =>
    {
        if(!await db.NhanViens.AnyAsync(n=>n.MaNhanVien==actor && n.TrangThaiLamViec=="Đang làm việc" && (n.ChucVu==RoleNames.Admin || n.ChucVu==RoleNames.Shipper))) return "Tài khoản thao tác không còn hiệu lực.";
        if(!Text(reason,255)) return "Cần lý do hủy.";
        var d=await db.CodDocuments.Include(d=>d.Entries).ThenInclude(e=>e.Payment).SingleOrDefaultAsync(d=>d.Id==id && d.Kind=="Remittance");
        if(d==null || (d.CreatedBy!=actor && !await IsAdminAsync(actor))) return "Không có quyền hủy kê khai.";
        if(d.Status=="Cancelled")return null;if(d.Status!="Pending")return "Chứng từ đã xác nhận không được sửa/xóa/hủy; lập điều chỉnh.";
        d.Status="Cancelled";d.ConfirmedBy=actor;d.ConfirmedAt=DateTime.Now;d.Plan=reason;foreach(var e in d.Entries)e.Payment.CodRevision++;
        Audit(actor,"Hủy kê khai COD",id);return null;
    });

    private Task<bool> IsAdminAsync(string id)=>db.NhanViens.AnyAsync(n=>n.MaNhanVien==id&&n.ChucVu==RoleNames.Admin&&n.TrangThaiLamViec=="Đang làm việc");
    private static bool Text(string? s,int max)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=max;
    private static string Id()=>"COD"+Guid.NewGuid().ToString("N")[..17].ToUpperInvariant();
    private void Audit(string actor,string action,string id)=>db.NhatKyHeThongs.Add(new NhatKyHeThong{MaNhatKy=Id(),MaNhanVien=actor,HanhDong=action,DuLieuTacDong=id,ThoiGian=DateTime.Now});
    private async Task<string?> RunAsync(Func<Task<string?>> action)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try{await LockAsync(db);var error=await action();if(error!=null){db.ChangeTracker.Clear();return error;}await db.SaveChangesAsync();await tx.CommitAsync();return null;}
        catch(Exception e) when(e is DbUpdateException || e is SqlException {Number:1205 or 51004}){db.ChangeTracker.Clear();return "COD vừa thay đổi hoặc đang bận. Tải lại để kiểm tra trước khi gửi lại.";}
    }
}
