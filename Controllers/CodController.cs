// ============================================================================
// CodController.cs — Quản lý sổ COD và chứng từ đối soát cho Admin, Shipper và Customer:
// nộp tiền COD, xác nhận thực nhận, ghi nhận chênh lệch, chi trả cho khách và tải chứng từ minh chứng.
// ============================================================================

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;

namespace SDMS.Controllers;

[Authorize(Roles = "Admin,Customer,Shipper")]
[AutoValidateAntiforgeryToken]
public class CodController(ApplicationDbContext db,CodLedgerService ledger,IWebHostEnvironment environment) : Controller
{
    public async Task<IActionResult> Index(string? order)
    {
        var user=User.FindFirstValue(ClaimTypes.NameIdentifier);
        var query=ledger.Accounts().AsNoTrackingWithIdentityResolution();
        var orders=db.DonHangs.AsNoTracking();
        if(User.IsInRole(RoleNames.Customer))
        {
            query=query.Where(p=>p.DonHang!.KhachHang!.UserId==user);
            orders=orders.Where(d=>d.KhachHang!.UserId==user);
        }
        else
        {
            var employee=await EmployeeAsync();if(employee==null)return Forbid();
            if(User.IsInRole(RoleNames.Shipper))
            {
                query=query.Where(p=>p.MaShipper==employee.MaNhanVien);
                orders=orders.Where(d=>d.HanhTrinhDonHangs.Any(h=>h.MaNhanVien==employee.MaNhanVien && h.LoaiNhiemVu==DeliveryTaskKind.Customer && h.TrangThai!=DeliveryJourneyState.Withdrawn && h.TrangThai!=DeliveryJourneyState.HandedOver));
            }
        }
        // Totals include all owned accounts; the order filter only narrows detail rows.
        var balances=(await query.ToListAsync()).Select(CodLedgerService.Balance).ToList();
        var journeyIds=balances.Select(b=>b.Account.CodJourneyId).Where(id=>id!=null).ToList();
        ViewBag.Tasks=await db.HanhTrinhDonHangs.Include(h=>h.DotGiaoHang).Where(h=>journeyIds.Contains(h.MaHanhTrinh)).ToDictionaryAsync(h=>h.MaHanhTrinh);
        ViewBag.Balances=balances; ViewBag.Order=order;
        ViewBag.Expected=await orders.SumAsync(d=>d.SoTienCOD);
        ViewBag.Uncollected=await orders.Where(d=>d.SoTienCOD>0 && !db.ThanhToans.Any(p=>p.MaDonHang==d.MaDonHang && (p.PhuongThucThanhToan=="COD"||p.PhuongThucThanhToan=="Tiền mặt (COD)")))
            .OrderByDescending(d=>d.ThoiGianTao).Take(100).ToListAsync();
        if(User.IsInRole(RoleNames.Admin))
        {
            ViewBag.ReturnFees=await db.DonHangs.Where(d=>d.TrangThaiDonHang==DeliveryTaskKind.Returned).SumAsync(d=>d.PhiHoanNguoiGui??0);
            ViewBag.ShippingFees=await db.DonHangs.Where(d=>d.TrangThaiDonHang==OrderStateMachine.GiaoThanhCong).SumAsync(d=>d.PhiGiaoHang);
        }
        return View(balances.Where(b=>string.IsNullOrWhiteSpace(order)||b.Account.MaDonHang==order).ToList());
    }

    [HttpPost,Authorize(Roles=RoleNames.Shipper)]
    public async Task<IActionResult> Declare(Guid requestId,List<CodLineInput> lines,string note)
    {
        if(!ModelState.IsValid)return Result("Thông tin kê khai không hợp lệ.");
        var employee=await EmployeeAsync();if(employee==null)return Forbid();
        return Result(await ledger.CreateAsync(employee.MaNhanVien,"Remittance",requestId,Selected(lines),note));
    }

    [HttpPost,Authorize(Roles=RoleNames.Admin),RequestSizeLimit(6*1024*1024)]
    public async Task<IActionResult> Record(string kind,Guid requestId,List<CodLineInput> lines,string note,IFormFile? proof,string? responsible,string? plan,bool allowShiftClose=false)
    {
        if(!ModelState.IsValid)return Result("Thông tin tiền/chứng từ không hợp lệ.");
        var employee=await EmployeeAsync();if(employee==null)return Forbid();
        if(kind=="Remittance")return Forbid();
        var saved=await SaveProofAsync(proof);if(saved==null)return Result("Cần chứng từ PDF, PNG hoặc JPEG thật, tối đa 5 MB.");
        var error=await ledger.CreateAsync(employee.MaNhanVien,kind,requestId,Selected(lines),note,saved,responsible,plan,allowShiftClose);
        await RemoveUnusedProofAsync(saved);return Result(error);
    }

    [HttpPost,Authorize(Roles=RoleNames.Admin),RequestSizeLimit(6*1024*1024)]
    public async Task<IActionResult> Confirm(string id,List<CodLineInput> lines,string note,IFormFile? proof,string? responsible,string? plan)
    {
        if(!ModelState.IsValid)return Result("Số thực nhận không hợp lệ.");
        var employee=await EmployeeAsync();if(employee==null)return Forbid();
        var saved=await SaveProofAsync(proof);if(saved==null)return Result("Cần chứng từ PDF, PNG hoặc JPEG thật, tối đa 5 MB.");
        var error=await ledger.ConfirmAsync(id,employee.MaNhanVien,lines,note,saved,responsible,plan);
        await RemoveUnusedProofAsync(saved);return Result(error);
    }

    [HttpPost,Authorize(Roles="Admin,Shipper")]
    public async Task<IActionResult> Cancel(string id,string note)
    {
        var employee=await EmployeeAsync();if(employee==null)return Forbid();
        return Result(await ledger.CancelAsync(id,employee.MaNhanVien,note));
    }

    public async Task<IActionResult> Proof(string id)
    {
        var doc=await db.CodDocuments.Include(d=>d.Entries).ThenInclude(e=>e.Payment).ThenInclude(p=>p.DonHang).ThenInclude(d=>d!.KhachHang).AsNoTracking().SingleOrDefaultAsync(d=>d.Id==id);
        if(doc==null||doc.Proof==null)return NotFound();
        var user=User.FindFirstValue(ClaimTypes.NameIdentifier);
        if(User.IsInRole(RoleNames.Customer))
        {if(doc.Kind!="Payout"||doc.Entries.Any(e=>e.Payment.DonHang?.KhachHang?.UserId!=user))return Forbid();}
        else
        {var employee=await EmployeeAsync();if(employee==null)return Forbid();if(!User.IsInRole(RoleNames.Admin)&&doc.Entries.Any(e=>e.Payment.MaShipper!=employee.MaNhanVien))return Forbid();}
        if(Path.GetFileName(doc.Proof)!=doc.Proof)return NotFound();
        var path=Path.Combine(ProofRoot,doc.Proof);if(!System.IO.File.Exists(path))return NotFound();
        var mime=Path.GetExtension(path) switch { ".pdf"=>"application/pdf",".png"=>"image/png",_=>"image/jpeg" };
        return PhysicalFile(path,mime,doc.Proof);
    }

    private static List<CodLineInput> Selected(List<CodLineInput> lines)=>lines.Where(l=>!string.IsNullOrWhiteSpace(l.PaymentId)||l.Amount!=0).ToList();
    private Task<NhanVien?> EmployeeAsync()=>db.NhanViens.SingleOrDefaultAsync(n=>n.UserId==User.FindFirstValue(ClaimTypes.NameIdentifier)&&n.TrangThaiLamViec=="Đang làm việc"&&n.ChucVu==(User.IsInRole(RoleNames.Admin)?RoleNames.Admin:RoleNames.Shipper));
    private IActionResult Result(string? error){TempData[error==null?"Success":"Error"]=error??"Đã ghi nhận COD và lịch sử chứng từ.";return RedirectToAction(nameof(Index));}
    private string ProofRoot=>Path.Combine(environment.ContentRootPath,"App_Data","cod-proofs");
    private async Task<string?> SaveProofAsync(IFormFile? proof)
    {
        if(proof==null||proof.Length<8||proof.Length>5*1024*1024)return null;
        await using var input=proof.OpenReadStream();var header=new byte[8];if(await input.ReadAsync(header)!=8)return null;
        var ext=header.AsSpan().SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})?".png":header[0]==255&&header[1]==216&&header[2]==255?".jpg":System.Text.Encoding.ASCII.GetString(header,0,5)=="%PDF-"?".pdf":null;
        if(ext==null)return null;Directory.CreateDirectory(ProofRoot);var name=Guid.NewGuid().ToString("N")+ext;
        await using var file=System.IO.File.Create(Path.Combine(ProofRoot,name));await file.WriteAsync(header);await input.CopyToAsync(file);return name;
    }
    private async Task RemoveUnusedProofAsync(string name){if(!await db.CodDocuments.AnyAsync(d=>d.Proof==name))System.IO.File.Delete(Path.Combine(ProofRoot,name));}
}
