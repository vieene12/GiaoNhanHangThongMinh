using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using System.Security.Claims;

namespace SDMS.Controllers;

[Authorize]
public class CustomerController : Controller
{
    private readonly ApplicationDbContext _context;

    public CustomerController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var khachHang = await _context.KhachHangs.FirstOrDefaultAsync(k => k.UserId == userId);

        if (khachHang == null)
        {
            var user = await _context.Users.FindAsync(userId);
            khachHang = new KhachHang
            {
                MaKhachHang = "KH" + Guid.NewGuid().ToString().Substring(0, 8).ToUpper(),
                HoTen = user?.FullName ?? User.Identity?.Name ?? "Customer",
                SoDienThoai = user?.PhoneNumber ?? "0123456789",
                UserId = userId
            };
            _context.KhachHangs.Add(khachHang);
            await _context.SaveChangesAsync();
        }
        else if (khachHang.HoTen != null && khachHang.HoTen.Contains("@"))
        {
            var user = await _context.Users.FindAsync(userId);
            if (user != null && !string.IsNullOrEmpty(user.FullName))
            {
                khachHang.HoTen = user.FullName;
                _context.Update(khachHang);
                await _context.SaveChangesAsync();
            }
        }

        var orders = await _context.DonHangs
            .Include(d => d.ChiTietDonHangs)
                .ThenInclude(c => c.HangHoa)
            .Where(d => d.MaKhachHang == khachHang.MaKhachHang)
            .OrderByDescending(d => d.ThoiGianTao)
            .ToListAsync();

        return View(orders);
    }

    public async Task<IActionResult> Orders()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var orders = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Where(d => d.KhachHang.UserId == userId)
            .OrderByDescending(d => d.ThoiGianTao)
            .ToListAsync();
        return View(orders);
    }

    public async Task<IActionResult> CreateOrder()
    {
        ViewBag.HangHoas = await _context.HangHoas.ToListAsync();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateOrder(DonHang order, List<ManualItemInput>? manualItems)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var khachHang = await _context.KhachHangs.FirstOrDefaultAsync(k => k.UserId == userId);

        if (khachHang == null)
        {
            var user = await _context.Users.FindAsync(userId);
            khachHang = new KhachHang
            {
                MaKhachHang = "KH" + Guid.NewGuid().ToString().Substring(0, 8).ToUpper(),
                HoTen = user?.FullName ?? User.Identity?.Name ?? "Customer",
                SoDienThoai = user?.PhoneNumber ?? "0123456789",
                UserId = userId
            };
            _context.KhachHangs.Add(khachHang);
            await _context.SaveChangesAsync();
        }
        else if (khachHang.HoTen != null && khachHang.HoTen.Contains("@"))
        {
            var user = await _context.Users.FindAsync(userId);
            if (user != null && !string.IsNullOrEmpty(user.FullName))
            {
                khachHang.HoTen = user.FullName;
                _context.Update(khachHang);
                await _context.SaveChangesAsync();
            }
        }

        order.MaDonHang = "DH" + DateTime.Now.Ticks.ToString().Substring(10);
        order.MaKhachHang = khachHang.MaKhachHang;
        order.ThoiGianTao = DateTime.Now;
        order.TrangThaiDonHang = "Mới tạo";
        
        string senderAddress = khachHang?.DiaChi ?? "TP. Hồ Chí Minh";
        string receiverAddress = order.DiaChiNguoiNhan ?? "TP. Hồ Chí Minh";
        order.PhiGiaoHang = CalculateViettelPostFee(senderAddress, receiverAddress, order.TongKhoiLuong);

        _context.DonHangs.Add(order);

        if (manualItems != null && manualItems.Count > 0)
        {
            // Ensure default custom category "KHAC" exists
            var nhomHangKhac = await _context.NhomHangs.FirstOrDefaultAsync(n => n.MaNhomHang == "KHAC");
            if (nhomHangKhac == null)
            {
                nhomHangKhac = new NhomHang
                {
                    MaNhomHang = "KHAC",
                    TenNhomHang = "Hàng hóa khác",
                    MoTa = "Khách hàng tự nhập"
                };
                _context.NhomHangs.Add(nhomHangKhac);
                await _context.SaveChangesAsync();
            }

            foreach (var item in manualItems)
            {
                if (string.IsNullOrWhiteSpace(item.TenHangHoa)) continue;

                // Create a unique database product record for this item
                var hangHoa = new HangHoa
                {
                    MaHangHoa = "HH" + Guid.NewGuid().ToString("N").Substring(0, 18).ToUpper(),
                    MaNhomHang = "KHAC",
                    TenHangHoa = item.TenHangHoa,
                    KhoiLuong = item.KhoiLuong,
                    DonViTinh = "Cái",
                    MoTaChiTiet = $"Tự nhập từ đơn hàng {order.MaDonHang}"
                };
                _context.HangHoas.Add(hangHoa);

                // Link the product to this order
                var detail = new ChiTietDonHang
                {
                    MaDonHang = order.MaDonHang,
                    MaHangHoa = hangHoa.MaHangHoa,
                    SoLuong = item.SoLuong > 0 ? item.SoLuong : 1,
                    TinhTrangHangHoa = "Mới"
                };
                _context.ChiTietDonHangs.Add(detail);
            }
        }

        await _context.SaveChangesAsync();
        return RedirectToAction(nameof(Orders));
    }

    public async Task<IActionResult> Track(string id)
    {
        var order = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Include(d => d.ChiTietDonHangs)
                .ThenInclude(c => c.HangHoa)
            .Include(d => d.NhapKhos)
                .ThenInclude(n => n.KhoHang)
            .Include(d => d.NhapKhos)
                .ThenInclude(n => n.NhanVien)
            .Include(d => d.HanhTrinhDonHangs)
                .ThenInclude(h => h.NhanVien)
            .FirstOrDefaultAsync(d => d.MaDonHang == id);

        if (order == null) return NotFound();

        return View(order);
    }

    public async Task<IActionResult> PrintLabel(string id)
    {
        var order = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Include(d => d.ChiTietDonHangs)
                .ThenInclude(c => c.HangHoa)
            .FirstOrDefaultAsync(d => d.MaDonHang == id);

        if (order == null) return NotFound();

        return View(order);
    }
    private static string ExtractProvinceFromAddress(string address)
    {
        if (string.IsNullOrEmpty(address)) return "";
        
        var parts = address.Split(',');
        if (parts.Length > 0)
        {
            var lastPart = parts[^1].Trim();
            if (!string.IsNullOrEmpty(lastPart))
            {
                return lastPart;
            }
        }
        
        var allProvinces = new[]
        {
            "TP. Hồ Chí Minh", "TP. HCM", "Hồ Chí Minh", "Hà Nội", "Hải Phòng", "Đà Nẵng", "Cần Thơ", "Hải Dương", 
            "Hưng Yên", "Bắc Ninh", "Hà Nam", "Nam Định", "Thái Bình", "Vĩnh Phúc", "Ninh Bình", "Hà Giang", 
            "Cao Bằng", "Bắc Kạn", "Tuyên Quang", "Lào Cai", "Yên Bái", "Điện Biên", "Lai Châu", "Sơn La", 
            "Hòa Bình", "Thái Nguyên", "Lạng Sơn", "Quảng Ninh", "Bắc Giang", "Phú Thọ", "Thanh Hóa", 
            "Nghệ An", "Hà Tĩnh", "Quảng Bình", "Quảng Trị", "Thừa Thiên Huế", "Quảng Nam", "Quảng Ngãi", 
            "Bình Định", "Phú Yên", "Khánh Hòa", "Ninh Thuận", "Bình Thuận", "Kon Tum", "Gia Lai", 
            "Đắk Lắk", "Đắk Nông", "Lâm Đồng", "Bình Dương", "Đồng Nai", "Bà Rịa - Vũng Tàu", "Tây Ninh", 
            "Long An", "Tiền Giang", "Bến Tre", "Trà Vinh", "Vĩnh Long", "Đồng Tháp", "An Giang", 
            "Kiên Giang", "Hậu Giang", "Sóc Trăng", "Bạc Liêu", "Cà Mau", "Bình Phước"
        };
        
        foreach (var p in allProvinces)
        {
            if (address.Contains(p, System.StringComparison.OrdinalIgnoreCase))
            {
                return p;
            }
        }
        
        return "";
    }

    private static string GetRegionFromProvince(string province)
    {
        if (string.IsNullOrEmpty(province)) return "South";
        
        province = province.Trim().ToLower();

        var northProvinces = new System.Collections.Generic.HashSet<string>
        {
            "hà nội", "hải phòng", "hải dương", "hưng yên", "bắc ninh", "hà nam", "nam định", "ninh bình",
            "thái bình", "vĩnh phúc", "vĩnh phước", "hòa bình", "thái nguyên", "lạng sơn", "quảng ninh", 
            "bắc giang", "phú thọ", "hà giang", "cao bằng", "bắc kạn", "bắc cạn", "tuyên quang", "lào cai", 
            "yên bái", "điện biên", "lai châu", "sơn la", "thanh hóa", "nghệ an", "hà tĩnh"
        };

        var centralProvinces = new System.Collections.Generic.HashSet<string>
        {
            "quảng bình", "quảng trị", "thừa thiên huế", "thừa thiên-huế", "đà nẵng", 
            "quảng nam", "quảng ngãi", "bình định", "phú yên", "khánh hòa", "kon tum", "gia lai"
        };

        var southProvinces = new System.Collections.Generic.HashSet<string>
        {
            "bình thuận", "ninh thuận", "đắk lắk", "đak lak", "dak lak", "lâm đồng", "đắk nông", "đak nông", "dak nong",
            "bình dương", "bình phước", "bến tre", "đồng nai", "long an", "tiền giang", "tây ninh", 
            "bà rịa - vũng tàu", "bà rịa-vũng tàu", "tp. hồ chí minh", "tp. hcm", "hồ chí minh", "trà vinh", 
            "vĩnh long", "an giang", "bạc liêu", "cà mau", "cần thơ", "đồng tháp", "hậu giang", "kiên giang", "sóc trăng"
        };

        if (northProvinces.Contains(province)) return "North";
        if (centralProvinces.Contains(province)) return "Central";
        if (southProvinces.Contains(province)) return "South";

        if (province.Contains("hồ chí minh") || province.Contains("hcm")) return "South";
        if (province.Contains("hà nội") || province.Contains("phòng") || province.Contains("ninh")) return "North";
        if (province.Contains("huế") || province.Contains("đà nẵng")) return "Central";

        return "South";
    }

    private static decimal CalculateViettelPostFee(string senderAddress, string receiverAddress, decimal weight)
    {
        string senderProvince = ExtractProvinceFromAddress(senderAddress);
        string receiverProvince = ExtractProvinceFromAddress(receiverAddress);
        
        if (string.IsNullOrEmpty(senderProvince)) senderProvince = "TP. Hồ Chí Minh";
        if (string.IsNullOrEmpty(receiverProvince)) receiverProvince = "TP. Hồ Chí Minh";
        
        string r1 = GetRegionFromProvince(senderProvince);
        string r2 = GetRegionFromProvince(receiverProvince);
        
        string routeType = "Nội miền";
        if (r1 == r2)
        {
            routeType = "Nội miền";
        }
        else if ((r1 == "North" && r2 == "South") || (r1 == "South" && r2 == "North"))
        {
            routeType = "Liên miền";
        }
        else
        {
            routeType = "Cận miền";
        }
        
        if (weight <= 2.0m)
        {
            decimal price = 30000;
            if (weight <= 0.1m) price = 8000;
            else if (weight <= 0.25m) price = 9600;
            else if (weight <= 0.5m) price = 13200;
            else if (weight <= 1.0m) price = 16800;
            else if (weight <= 1.5m) price = 25500;
            
            return price;
        }
        else
        {
            decimal basePriceAt2kg = 30000;
            decimal rate3to100 = 2800;
            decimal rate101plus = 1300;
            
            if (routeType == "Cận miền")
            {
                rate3to100 = 3900;
                rate101plus = 2000;
            }
            else if (routeType == "Liên miền")
            {
                rate3to100 = 5000;
                rate101plus = 3200;
            }
            
            decimal surcharge = 0;
            if (weight <= 100.0m)
            {
                surcharge = System.Math.Ceiling(weight - 2.0m) * rate3to100;
            }
            else
            {
                surcharge = (98m * rate3to100) + System.Math.Ceiling(weight - 100.0m) * rate101plus;
            }
            
            return basePriceAt2kg + surcharge;
        }
    }
}

public class ManualItemInput
{
    public string TenHangHoa { get; set; } = string.Empty;
    public decimal KhoiLuong { get; set; } // in kg
    public int SoLuong { get; set; }
}
