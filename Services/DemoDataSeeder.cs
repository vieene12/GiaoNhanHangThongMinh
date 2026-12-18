// ============================================================================
// DemoDataSeeder.cs — Bộ nạp dữ liệu mẫu thực tế (63 kho, 63 tuyến, nhân sự, khách hàng, 1.000 đơn)
// qua lệnh CLI --seed-demo, bảo toàn tuyệt đối tài khoản Admin hiện có.
// ============================================================================

using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed record DemoSeedOptions(string Database, int Orders = 1000, int Seed = 20261213, DateTime? AsOf = null)
{
    public DateTime Snapshot => AsOf ?? new DateTime(2026, 12, 13, 16, 0, 0);
    public string Signature => $"demo-v1;{Orders};{Seed};{Snapshot:yyyyMMddHHmmss}";

    public static DemoSeedOptions Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (key.Equals("--seed-demo", StringComparison.OrdinalIgnoreCase)) continue;
            if (!new[] { "--database", "--orders", "--seed", "--as-of" }.Contains(key, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("Unknown demo argument: " + key);
            if (++i == args.Length || args[i].StartsWith("--") || !values.TryAdd(key, args[i]))
                throw new ArgumentException("Missing or duplicate demo argument: " + key);
        }
        string? Read(string key) => values.GetValueOrDefault(key);
        return new(Read("--database") ?? throw new ArgumentException("--database must confirm the exact target database."),
            int.Parse(Read("--orders") ?? "1000", CultureInfo.InvariantCulture),
            int.Parse(Read("--seed") ?? "20261213", CultureInfo.InvariantCulture),
            DateTime.ParseExact(Read("--as-of") ?? "2026-12-13", "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(16));
    }
}

public sealed record DemoDatabaseSize(decimal DataUsedMB, decimal DataAllocatedMB, decimal LogUsedMB, decimal LogAllocatedMB);

// Historical snapshots use the same states and accounting rules; no clock-dependent production services are bypassed at runtime.
public sealed class DemoDataSeeder(ApplicationDbContext db, UserManager<ApplicationUser> users, Action<string>? progress = null)
{
    public const string Marker = "DMO_MANIFEST";
    public const string Tag = "";
    private static readonly string[] RealisticShipperNames =
    [
        "Phạm Văn Hùng", "Lê Quốc Bảo", "Nguyễn Thành Đạt", "Trần Minh Quân", "Võ Hoàng Phúc",
        "Đinh Công Danh", "Huỳnh Tấn Tài", "Phan Đức Long", "Lý Hải Đăng", "Trương Văn Kiên"
    ];
    private static readonly string[] RealisticCustomerNames =
    [
        "Nguyễn Minh Tuấn", "Cửa hàng Thời trang An Nhiên", "Trần Thị Thu Hà", "Shop Mỹ Phẩm Thanh Xuân",
        "Lê Hoàng Nam", "Công ty TNHH Gia Dụng Phát Đạt", "Phạm Thị Lan Anh", "Nhà sách Tri Thức Việt",
        "Vũ Đức Thịnh", "Phụ Kiện Công Nghệ 365", "Đặng Thị Ngọc Mai", "Tạp hóa Tổng hợp Bình Minh",
        "Bùi Quang Huy", "Shop Mẹ & Bé Bông Gòn", "Hoàng Thị Kim Oanh", "Xưởng Giày Dép Minh Khôi",
        "Đỗ Văn Sơn", "Đặc sản Miền Trung Hương Quê", "Ngô Thị Bích Ngọc", "Cửa hàng Đồ Thể Thao Năng Động"
    ];
    private static readonly string[] RealisticRecipientNames =
    [
        "Nguyễn Văn An", "Trần Thị Bích", "Lê Minh Cường", "Phạm Thị Dung", "Hoàng Quốc Đạt",
        "Vũ Thị Phương Thảo", "Đặng Minh Khoa", "Bùi Thị Ngọc Hân", "Đỗ Thanh Tùng", "Ngô Thị Lan Phương",
        "Dương Văn Hải", "Lý Thị Hồng Nhung", "Phan Trọng Nghĩa", "Võ Thị Mỹ Linh", "Trịnh Xuân Bắc",
        "Đinh Thị Thanh Tâm", "Huỳnh Gia Huy", "Nguyễn Thị Kiều Oanh", "Tạ Hoàng Anh", "Chu Thị Minh Châu"
    ];
    private static readonly string[] RealisticDeliveryNotes =
    [
        "Gọi trước khi giao 15 phút",
        "Giao giờ hành chính (08:00 - 17:30)",
        "Cho kiểm tra hàng trước khi thanh toán",
        "Hàng dễ vỡ, vui lòng nhẹ tay",
        "Giao tại lễ tân hoặc bảo vệ nếu không nghe máy",
        "Liên hệ trước khi giao để xác nhận địa chỉ"
    ];
    private static string CodKindLabel(string kind) => kind switch
    {
        "Remittance" => "Kê khai nộp tiền COD",
        "Reconcile" => "Đối soát tiền COD",
        "Payout" => "Chi trả COD cho khách hàng",
        "CashPlan" => "Phương án xử lý chênh lệch tiền mặt",
        "AdjustCollection" => "Điều chỉnh số tiền thực thu",
        "AdjustReceipt" => "Điều chỉnh số tiền thực nhận",
        "VerifyLegacy" => "Xác minh khoản thu COD lịch sử",
        _ => kind
    };
    private const int ReadBatchSize = 200;
    private string stage = "";
    private readonly Stopwatch stageTimer = new();

    private void Report(string message)
    {
        if (progress != null) progress(message);
        else Console.WriteLine(message);
    }

    private void BeginStage(string name)
    {
        EndStage();
        stage = name;
        stageTimer.Restart();
        Report($"[DemoSeeder] BEGIN {stage}");
    }

    private void EndStage()
    {
        if (!stageTimer.IsRunning) return;
        stageTimer.Stop();
        Report($"[DemoSeeder] END {stage} elapsed_ms={stageTimer.ElapsedMilliseconds}");
    }

    public static async Task<DemoDatabaseSize> SizeAsync(ApplicationDbContext context)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandTimeout = context.Database.GetCommandTimeout() ?? 30;
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            SELECT CAST(SUM(CASE WHEN type=0 THEN FILEPROPERTY(name,'SpaceUsed') ELSE 0 END)*8.0/1024 AS decimal(18,3)),
                   CAST(SUM(CASE WHEN type=0 THEN size ELSE 0 END)*8.0/1024 AS decimal(18,3)),
                   CAST((SELECT used_log_space_in_bytes/1048576.0 FROM sys.dm_db_log_space_usage) AS decimal(18,3)),
                   CAST(SUM(CASE WHEN type=1 THEN size ELSE 0 END)*8.0/1024 AS decimal(18,3))
            FROM sys.database_files;
            """;
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return new(reader.GetDecimal(0), reader.GetDecimal(1), reader.GetDecimal(2), reader.GetDecimal(3));
    }

    public async Task<string> RunAsync(DemoSeedOptions options, string password)
    {
        if (options.Orders is < 500 or > 2000 || options.Snapshot.TimeOfDay != TimeSpan.FromHours(16))
            throw new ArgumentException("Use 500–2000 orders and an as-of date at 16:00 (application local time).");
        if (!string.Equals(db.Database.GetDbConnection().Database, options.Database, StringComparison.Ordinal))
            throw new InvalidOperationException("Target database does not match --database.");
        BeginStage("schema.check");
        await DatabaseSchemaGuard.EnsureCurrentAsync(db);
        BeginStage("transaction.begin");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            BeginStage("preflight.lock-and-marker");
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @r int;
                EXEC @r=sys.sp_getapplock @Resource=N'SDMS.DemoSeed.v1',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
                IF @r<0 THROW 51005,'Another demo seeder is running.',1;
                """);
            var marker = await db.NhatKyHeThongs.SingleOrDefaultAsync(n => n.MaNhatKy == Marker);
            if (marker != null)
            {
                if (marker.DuLieuTacDong != options.Signature)
                    throw new InvalidOperationException("A different demo snapshot exists. Use a separate database; no data is deleted or overwritten.");
                await ValidateAsync(options);
                EndStage();
                return "Already seeded: " + options.Signature;
            }
            BeginStage("preflight.empty-tables-and-admin");
            if (await db.DonHangs.AnyAsync() || await db.KhoHangs.AnyAsync() || await db.KhachHangs.AnyAsync()
                || await db.HangHoas.AnyAsync() || await db.CaLamViecs.AnyAsync() || await db.TuyenGiaos.AnyAsync()
                || await db.NhanViens.AnyAsync(n => n.ChucVu != RoleNames.Admin))
                throw new InvalidOperationException("Seeder requires empty operational tables, with the existing Admin preserved.");
            var roles = await db.Roles.ToListAsync();
            if (roles.Count != 3 || !new[] { RoleNames.Admin, RoleNames.Shipper, RoleNames.Customer }.All(r => roles.Any(x => x.Name == r)))
                throw new InvalidOperationException("Exactly Admin, Shipper and Customer roles must already exist.");
            var adminRole = roles.Single(r => r.Name == RoleNames.Admin).Id;
            var admin = await db.NhanViens.Where(n => n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc"
                && db.UserRoles.Any(r => r.UserId == n.UserId && r.RoleId == adminRole))
                .OrderBy(n => n.MaNhanVien).FirstOrDefaultAsync()
                ?? throw new InvalidOperationException("An existing active Admin with an Identity membership and employee profile is required.");
            if (string.IsNullOrWhiteSpace(password)) throw new ArgumentException("Set SDMS_DEMO_PASSWORD to a strong demo-only password.");
            var graph = new Snapshot(db, options, admin.MaNhanVien);
            BeginStage("accounts.create-30");
            await graph.AccountsAsync(users, roles, password);
            BeginStage("snapshot.build");
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            try { graph.Build(); }
            finally { db.ChangeTracker.AutoDetectChangesEnabled = true; }
            BeginStage("snapshot.save-ef-batches");
            await db.SaveChangesAsync();
            BeginStage("source-pointers.save-ef-batches");
            // Journey/export source pointers form a cycle; persist them only after both rows exist.
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            try
            {
                foreach (var (journey, export) in graph.SourcePointers)
                {
                    journey.MaXuatKhoNguon = export;
                    db.Entry(journey).Property(j => j.MaXuatKhoNguon).IsModified = true;
                }
                await db.SaveChangesAsync();
            }
            finally { db.ChangeTracker.AutoDetectChangesEnabled = true; }
            db.ChangeTracker.Clear();
            await ValidateAsync(options);
            BeginStage("size.check");
            var size = await SizeAsync(db);
            if (size.DataUsedMB >= 30 || size.DataAllocatedMB > 30)
                throw new InvalidOperationException($"Data budget exceeded: {size}. Nothing committed.");
            BeginStage("marker.save");
            db.NhatKyHeThongs.Add(new NhatKyHeThong { MaNhatKy = Marker, MaNhanVien = admin.MaNhanVien,
                UserId = admin.UserId, HanhDong = "Khởi tạo dữ liệu hệ thống", DuLieuTacDong = options.Signature, ThoiGian = options.Snapshot });
            await db.SaveChangesAsync();
            BeginStage("transaction.commit");
            await tx.CommitAsync();
            EndStage();
            return $"Seeded {options.Orders} orders, 10 Shippers, 20 Customers, 63 warehouses. {options.Signature}. {size}";
        }
        catch (Exception error)
        {
            Report($"[DemoSeeder] FAILED {stage} elapsed_ms={stageTimer.ElapsedMilliseconds} sql_error={(error as SqlException)?.Number.ToString(CultureInfo.InvariantCulture) ?? "n/a"}");
            stageTimer.Stop();
            try
            {
                BeginStage("transaction.rollback");
                await tx.RollbackAsync();
                EndStage();
                Report("[DemoSeeder] ROLLBACK confirmed; no seed commit.");
            }
            catch (Exception rollbackError)
            {
                // SQL Server may already have ended the transaction (XACT_ABORT on timeout, KILL, broken connection).
                // Closing the connection rolls back anything still pending; then verify committed state on a fresh connection.
                Report($"[DemoSeeder] ROLLBACK call failed ({rollbackError.GetType().Name}); verifying server state on a new connection.");
                db.ChangeTracker.Clear();
                if (!await VerifyNothingCommittedAsync(options))
                {
                    Report("[DemoSeeder] ROLLBACK unconfirmed; inspect database state before retrying.");
                    throw new AggregateException("Seed failed and rollback could not be confirmed.", error, rollbackError);
                }
                EndStage();
                Report("[DemoSeeder] ROLLBACK confirmed by server state (transaction already ended); no seed commit.");
            }
            finally { db.ChangeTracker.Clear(); }
            throw;
        }
    }

    private async Task<bool> VerifyNothingCommittedAsync(DemoSeedOptions options)
    {
        var connectionString = db.Database.GetConnectionString();
        try
        {
            if (db.Database.GetDbConnection() is SqlConnection broken) SqlConnection.ClearPool(broken);
            await db.Database.CloseConnectionAsync();
        }
        catch (Exception closeError) { Report($"[DemoSeeder] close after failure: {closeError.GetType().Name}"); }
        if (string.IsNullOrEmpty(connectionString)) return false;
        try
        {
            await using var check = new SqlConnection(connectionString);
            await check.OpenAsync();
            if (!string.Equals(check.Database, options.Database, StringComparison.Ordinal)) return false;
            await using var command = check.CreateCommand();
            command.CommandTimeout = 30;
            // LOCK_TIMEOUT: if the old transaction were still alive its locks would block; treat that as unconfirmed.
            command.CommandText = """
                SET LOCK_TIMEOUT 10000;
                SELECT (SELECT COUNT(*) FROM NhatKyHeThong WHERE MaNhatKy=@marker)
                     + (SELECT COUNT(*) FROM DonHang WHERE MaDonHang LIKE N'DMO%')
                     + (SELECT COUNT(*) FROM KhoHang WHERE MaKhoHang LIKE N'DMO%')
                     + (SELECT COUNT(*) FROM NhanVien WHERE MaNhanVien LIKE N'DMO%')
                     + (SELECT COUNT(*) FROM KhachHang WHERE MaKhachHang LIKE N'DMO%')
                     + (SELECT COUNT(*) FROM NguoiDung WHERE Email LIKE N'demo.%@sdms.example');
                """;
            command.Parameters.AddWithValue("@marker", Marker);
            var remaining = Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Report($"[DemoSeeder] post-failure check demo_rows={remaining}");
            return remaining == 0;
        }
        catch (Exception checkError)
        {
            Report($"[DemoSeeder] post-failure check failed: {checkError.GetType().Name}");
            return false;
        }
    }

    public async Task ValidateAsync(DemoSeedOptions options)
    {
        BeginStage("validate.counts-and-warehouses");
        Require(await db.DonHangs.TagWith("SDMS.DemoSeed.Validate.CountOrders").CountAsync(o => o.MaDonHang.StartsWith("DMO")) == options.Orders, "Order count");
        Require(await db.NhanViens.TagWith("SDMS.DemoSeed.Validate.CountShippers").CountAsync(n => n.MaNhanVien.StartsWith("DMO")) == 10, "Shipper count");
        Require(await db.KhachHangs.TagWith("SDMS.DemoSeed.Validate.CountCustomers").CountAsync(n => n.MaKhachHang.StartsWith("DMO")) == 20, "Customer count");
        var warehouses = await db.KhoHangs.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Warehouses")
            .Where(k => k.MaKhoHang.StartsWith("DMO")).Select(k => new { k.MaKhoHang, k.SucChuaKho }).ToListAsync();
        Require(warehouses.Count == 63, "Warehouse count");
        var geography = Addresses().ToDictionary(a => a.ProvinceCode);
        BeginStage("validate.stock");
        var stock = await db.TonKhos.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Stock")
            .Where(t => t.MaDonHang.StartsWith("DMO")).Select(t => new { t.MaDonHang, t.MaKhoHang, t.SoLuongKienHang, t.TrangThai }).ToListAsync();
        var stockByOrder = stock.ToLookup(t => t.MaDonHang);
        var activeStock = stock.Where(t => t.TrangThai is "Trong kho" or WarehouseRules.HoldStock).ToLookup(t => t.MaDonHang);
        BeginStage("validate.receipts");
        var receipts = await db.NhapKhos.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Receipts")
            .Where(n => n.MaNhapKho.StartsWith("DMO") && n.MaDonHang.StartsWith("DMO"))
            .GroupBy(n => new { n.MaDonHang, n.MaKhoHang })
            .Select(g => new { g.Key.MaDonHang, g.Key.MaKhoHang, Packages = g.Sum(n => n.SoLuongKienHang ?? 0) }).ToListAsync();
        BeginStage("validate.exports");
        var exports = await db.XuatKhos.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Exports")
            .Where(x => x.MaDonHang.StartsWith("DMO")).GroupBy(x => new { x.MaDonHang, x.MaKhoHang })
            .Select(g => new { g.Key.MaDonHang, g.Key.MaKhoHang, Packages = g.Sum(x => x.SoLuongKienHang) }).ToListAsync();
        var incoming = receipts.ToDictionary(n => (n.MaDonHang, n.MaKhoHang), n => n.Packages);
        var outgoing = exports.ToDictionary(x => (x.MaDonHang, x.MaKhoHang), x => x.Packages);
        var exportedOrders = exports.Select(x => x.MaDonHang).ToHashSet();
        var occupied = new Dictionary<string, int>();
        var cursor = "";
        var processed = 0;
        while (processed < options.Orders)
        {
            BeginStage($"validate.orders page={processed / ReadBatchSize + 1}");
            var page = await db.DonHangs.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Orders")
                .Where(o => o.MaDonHang.StartsWith("DMO") && string.Compare(o.MaDonHang, cursor) > 0)
                .OrderBy(o => o.MaDonHang).Take(ReadBatchSize)
                .Select(o => new
                {
                    Order = new DonHang { MaDonHang = o.MaDonHang, DeliveryNote = o.DeliveryNote, ThoiGianTao = o.ThoiGianTao,
                        TongKhoiLuong = o.TongKhoiLuong, ProvinceCode = o.ProvinceCode, ProvinceName = o.ProvinceName,
                        WardCode = o.WardCode, WardName = o.WardName, MaPhanLoaiHang = o.MaPhanLoaiHang,
                        PhiChinhThuc = o.PhiChinhThuc, TrangThaiXacNhanPhi = o.TrangThaiXacNhanPhi, TrangThaiDonHang = o.TrangThaiDonHang },
                    DeclaredWeight = o.ChiTietDonHangs.Sum(d => (decimal?)(d.SoLuong * d.HangHoa!.KhoiLuong)) ?? 0
                }).ToListAsync();
            Require(page.Count > 0, "Order pagination");
            foreach (var item in page)
            {
                var order = item.Order;
                Require(!string.IsNullOrWhiteSpace(order.DeliveryNote) && order.ThoiGianTao <= options.Snapshot, "Order note/date");
                Require(order.TongKhoiLuong == item.DeclaredWeight, "Declared item weight");
                Require(order.ProvinceCode != null && geography.TryGetValue(order.ProvinceCode, out var address)
                    && order.ProvinceName == address.ProvinceName && order.WardCode == address.WardCode
                    && order.WardName == address.WardName + " - " + address.DistrictName, "Address hierarchy");
                Require(activeStock[order.MaDonHang].Count() <= 1, "Single warehouse custody");
                if (exportedOrders.Contains(order.MaDonHang)) Require(WarehouseRules.CanExport(order)
                    || order.TrangThaiDonHang == WarehouseRules.Returned, "Inspection/fee before export");
            }
            foreach (var item in page.SelectMany(o => stockByOrder[o.Order.MaDonHang]))
            {
                var held = item.TrangThai is "Trong kho" or WarehouseRules.HoldStock;
                if (held) occupied[item.MaKhoHang] = occupied.GetValueOrDefault(item.MaKhoHang) + item.SoLuongKienHang;
                Require(incoming.GetValueOrDefault((item.MaDonHang, item.MaKhoHang)) - outgoing.GetValueOrDefault((item.MaDonHang, item.MaKhoHang))
                    == (held ? item.SoLuongKienHang : 0), "Stock versus receipt/export ledger");
            }
            cursor = page[^1].Order.MaDonHang;
            processed += page.Count;
            Report($"[DemoSeeder] validated_orders={processed}/{options.Orders}");
        }
        foreach (var warehouse in warehouses)
            Require(occupied.GetValueOrDefault(warehouse.MaKhoHang) <= warehouse.SucChuaKho, "Warehouse capacity");

        BeginStage("validate.route-assignments");
        var routes = (await db.PhanCongTuyens.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Routes")
            .Where(p => p.MaPhanCongTuyen.StartsWith("DMO"))
            .Select(p => new { p.MaNhanVien, p.MaTuyen, p.NgayBatDau, p.NgayKetThuc }).ToListAsync())
            .ToLookup(p => (p.MaNhanVien, p.MaTuyen));
        BeginStage("validate.journeys");
        var journeys = (await db.HanhTrinhDonHangs.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Journeys")
            .Where(h => h.MaDotGiaoHang != null && h.MaDotGiaoHang.StartsWith("DMO"))
            .Select(h => new { h.MaDotGiaoHang, h.MaNhanVien, h.MaTuyen, h.ThoiGianTiepNhan, h.ThoiGianHoanThanh,
                Weight = h.DonHang!.KhoiLuongThucTe }).ToListAsync()).ToLookup(h => h.MaDotGiaoHang!);
        cursor = "";
        var batchPage = 0;
        while (true)
        {
            BeginStage($"validate.batches page={++batchPage}");
            var page = await db.DotGiaoHangs.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.Batches")
                .Where(b => b.MaDotGiaoHang.StartsWith("DMO") && string.Compare(b.MaDotGiaoHang, cursor) > 0)
                .OrderBy(b => b.MaDotGiaoHang).Take(ReadBatchSize)
                .Select(b => new { b.MaDotGiaoHang, b.ThoiGianMo,
                    Shift = b.PhanCongCa == null ? null : new PhanCongCa { MaNhanVien = b.PhanCongCa.MaNhanVien,
                        NgayLam = b.PhanCongCa.NgayLam, GioVaoThucTe = b.PhanCongCa.GioVaoThucTe,
                        GioiHanKhoiLuong = b.PhanCongCa.GioiHanKhoiLuong, ChoPhepNhanDen = b.PhanCongCa.ChoPhepNhanDen,
                        MaNguoiGiaHan = b.PhanCongCa.MaNguoiGiaHan, LyDoGiaHan = b.PhanCongCa.LyDoGiaHan,
                        CaLamViec = b.PhanCongCa.CaLamViec == null ? null : new CaLamViec {
                            GioBatDau = b.PhanCongCa.CaLamViec.GioBatDau, GioKetThuc = b.PhanCongCa.CaLamViec.GioKetThuc } } }).ToListAsync();
            if (page.Count == 0) break;
            foreach (var batch in page)
            {
                var items = journeys[batch.MaDotGiaoHang].ToList();
                var shift = batch.Shift;
                Require(items.Count is > 0 and <= DeliveryBatchState.MaximumOrders, "Batch capacity");
                Require(shift != null && items.All(h => h.MaNhanVien == shift.MaNhanVien), "Batch owner");
                Require(items.Select(h => h.MaTuyen).Distinct().Count() == 1, "Single route per batch");
                Require(shift!.GioVaoThucTe <= batch.ThoiGianMo, "Check-in before work");
                Require(shift.GioiHanKhoiLuong >= items.Sum(h => h.Weight), "Shipper weight capacity");
                foreach (var journey in items)
                {
                    Require(journey.ThoiGianTiepNhan <= options.Snapshot && (journey.ThoiGianHoanThanh == null || journey.ThoiGianHoanThanh <= options.Snapshot), "Journey inside snapshot");
                    Require(DeliveryShiftService.IsActive(shift, journey.ThoiGianTiepNhan), "Journey inside shift");
                    Require(routes[(journey.MaNhanVien, journey.MaTuyen!)].Any(p => p.NgayBatDau <= journey.ThoiGianTiepNhan
                        && (p.NgayKetThuc == null || p.NgayKetThuc >= journey.ThoiGianTiepNhan)), "Assigned delivery route");
                }
            }
            cursor = page[^1].MaDotGiaoHang;
        }

        BeginStage("validate.cod-entries");
        var entries = (await db.CodEntries.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.CodEntries")
            .Where(e => e.PaymentId.StartsWith("DMO")).Select(e => new CodEntry { PaymentId = e.PaymentId, Amount = e.Amount,
                Actual = e.Actual, Revision = e.Revision, Document = new CodDocument { Kind = e.Document.Kind,
                    Status = e.Document.Status, CreatedAt = e.Document.CreatedAt } }).ToListAsync()).ToLookup(e => e.PaymentId);
        cursor = "";
        var codPage = 0;
        while (true)
        {
            BeginStage($"validate.cod-accounts page={++codPage}");
            var accounts = await db.ThanhToans.AsNoTracking().TagWith("SDMS.DemoSeed.Validate.CodAccounts")
                .Where(p => p.MaThanhToan.StartsWith("DMO") && string.Compare(p.MaThanhToan, cursor) > 0
                    && (p.PhuongThucThanhToan == "COD" || p.PhuongThucThanhToan == "Tiền mặt (COD)"))
                .OrderBy(p => p.MaThanhToan).Take(ReadBatchSize)
                .Select(p => new ThanhToan { MaThanhToan = p.MaThanhToan, CodExpected = p.CodExpected, CodCollected = p.CodCollected,
                    CodRevision = p.CodRevision, DonHang = new DonHang { SoTienCOD = p.DonHang!.SoTienCOD } }).ToListAsync();
            if (accounts.Count == 0) break;
            foreach (var account in accounts)
            {
                foreach (var entry in entries[account.MaThanhToan]) account.CodEntries.Add(entry);
                var balance = CodLedgerService.Balance(account);
                Require(balance.Known && balance.Expected == account.DonHang!.SoTienCOD && balance.Collected >= 0
                    && balance.Reserved <= balance.Held && balance.Paid <= balance.Received
                    && (!balance.Reconciled || balance.Paid <= balance.Approved), "COD conservation");
            }
            cursor = accounts[^1].MaThanhToan;
        }
        EndStage();
    }
    private static void Require(bool condition, string rule)
    {
        if (!condition) throw new InvalidOperationException("Demo invariant failed: " + rule);
    }

    public sealed record Address(string ProvinceCode, string ProvinceName, string DistrictCode, string DistrictName, string WardCode, string WardName)
    {
        public string Full => $"10 Đường Demo, {WardName}, {DistrictName}, {ProvinceName}";
    }

    public static Address[] Addresses()
    {
        using var stream = typeof(DemoDataSeeder).Assembly.GetManifestResourceStream("SDMS.Data.Demo.addresses.json")!;
        return JsonSerializer.Deserialize<Address[]>(stream) ?? throw new InvalidOperationException("Missing address snapshot.");
    }

    private sealed class Snapshot(ApplicationDbContext db, DemoSeedOptions options, string admin)
    {
        private readonly Random random = new(options.Seed);
        private readonly Address[] addresses = Addresses();
        private readonly List<DonHang> orders = [];
        private readonly Dictionary<(int Employee, DateTime Date), PhanCongCa> shifts = [];
        private readonly Dictionary<string, int> batchNumbers = [];
        private readonly Dictionary<(int Employee, DateTime Date), int> slots = [];
        private readonly Dictionary<string, List<CodDocument>> documents = [];
        private readonly int[] hubs = [0, 49, 31, 19, 58, 47, 46, 36];
        private int serial;
        public List<(HanhTrinhDonHang Journey, string Export)> SourcePointers { get; } = [];
        private string Id(string type) => $"DMO{type}{++serial:D5}";
        private static string Employee(int i) => $"DMONV{i + 1:D2}";
        private static string Warehouse(int i) => $"DMOK{i + 1:D2}";
        private static string Customer(int i) => $"DMOKH{i + 1:D2}";
        private static string Route(int i) => $"DMOT{i + 1:D2}";

        public async Task AccountsAsync(UserManager<ApplicationUser> manager, List<IdentityRole> roles, string password)
        {
            for (var i = 0; i < 30; i++)
            {
                var shipper = i < 10;
                var number = shipper ? i : i - 10;
                var id = shipper ? Employee(number) : Customer(number);
                var email = $"demo.{(shipper ? "shipper" : "customer")}{number + 1:D2}@sdms.example";
                var user = new ApplicationUser { Id = id, UserName = email, Email = email,
                    EmailConfirmed = true, FullName = shipper ? RealisticShipperNames[number] : RealisticCustomerNames[number],
                    Address = addresses[hubs[number % 8]].Full, LockoutEnabled = true };
                var result = await manager.CreateAsync(user, password);
                if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
                db.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = roles.Single(r => r.Name == (shipper ? RoleNames.Shipper : RoleNames.Customer)).Id });
                if (shipper) db.NhanViens.Add(new NhanVien { MaNhanVien = id, UserId = id, HoTen = user.FullName,
                    Email = email, SoDienThoai = $"09080000{number:D2}", ChucVu = RoleNames.Shipper,
                    DiaChi = user.Address, NgaySinh = new DateTime(1990, 1, 1).AddYears(number), TrangThaiLamViec = "Đang làm việc" });
                else db.KhachHangs.Add(new KhachHang { MaKhachHang = id, UserId = id, HoTen = user.FullName,
                    Email = email, SoDienThoai = $"09090000{number:D2}", DiaChi = user.Address });
            }
        }

        public void Build()
        {
            foreach (var item in WarehouseRules.Classifications)
                if (!db.NhomHangs.Any(g => g.MaNhomHang == item.Key))
                    db.NhomHangs.Add(new NhomHang { MaNhomHang = item.Key, TenNhomHang = item.Value, MoTa = item.Value });
            db.HangHoas.Add(new HangHoa { MaHangHoa = "DMOHH", MaNhomHang = "XL_THUONG", TenHangHoa = "Kiện hàng tiêu chuẩn",
                KhoiLuong = 1, DonViTinh = "Kiện", KichThuoc = "20x20x20 cm", MoTaChiTiet = "Kiện hàng đóng gói tiêu chuẩn" });
            db.CaLamViecs.Add(new CaLamViec { MaCa = "DMOCA", TenCa = "Ca ngày (08:00 - 18:00)", GioBatDau = options.Snapshot.Date.AddHours(7), GioKetThuc = options.Snapshot.Date.AddHours(19) });
            for (var w = 0; w < 63; w++)
            {
                db.KhoHangs.Add(new KhoHang { MaKhoHang = Warehouse(w), TenKho = $"Kho {addresses[w].ProvinceName}",
                    DiaChiKho = addresses[w].Full, DienTichKho = 200, SucChuaKho = 100, TrangThai = "Hoạt động" });
                db.TuyenGiaos.Add(new TuyenGiao { MaTuyen = Route(w), TenTuyen = $"Tuyến {addresses[w].ProvinceName}", KhuVuc = addresses[w].ProvinceName, MoTa = "Tuyến giao nhận nội tỉnh", MaKhoHang = Warehouse(w) });
                var employee = Array.IndexOf(hubs, w);
                if (employee < 0) continue;
                db.PhanCongKhos.Add(new PhanCongKho { MaPhanCongKho = Id("PK"), MaNhanVien = Employee(employee),
                    MaKhoHang = Warehouse(w), NgayBatDau = options.Snapshot.Date.AddYears(-1), TrangThai = "Hoạt động" });
                db.PhanCongTuyens.Add(new PhanCongTuyen { MaPhanCongTuyen = Id("PT"), MaNhanVien = Employee(employee),
                    MaTuyen = Route(w), NgayBatDau = options.Snapshot.Date.AddYears(-1) });
            }
            for (var i = 0; i < 150; i++)
            {
                var w = i < 30 ? hubs[0] : i < 57 ? hubs[1] : i < 85 ? hubs[2] : i < 95 ? hubs[3] : 1 + (i - 95) % 60;
                // Keep the final warehouse empty, including its historical stock rows.
                var order = NewOrder(w, options.Snapshot.Date.AddDays(-3 - i % 4).AddHours(8), i);
                Inspect(order, w, WarehouseRules.Pass, order.ThoiGianTao.AddHours(1));
            }
            // Explicit exception fixtures remain small while the historical volume scales independently.
            Exceptions();
            var weights = new[] { 8, 7, 5, 6, 7, 6, 8, 7, 10, 8, 12, 16 };
            var remaining = options.Orders - orders.Count;
            for (var i = 0; i < remaining; i++)
            {
                var ticket = (i + 0.5) * weights.Sum() / remaining;
                var month = 0;
                while (ticket >= weights[month]) ticket -= weights[month++];
                var start = new DateTime(options.Snapshot.Year, options.Snapshot.Month, 1).AddMonths(month - 11);
                var maxDay = month == 11 ? Math.Max(2, options.Snapshot.Day - 9) : DateTime.DaysInMonth(start.Year, start.Month);
                var day = month == 11 && i % 3 != 0 ? 1 : random.Next(1, maxDay + 1);
                var employee = random.Next(100) < 70 ? random.Next(3) : random.Next(8);
                var w = hubs[employee];
                var workDate = start.AddDays(day - 1);
                while (slots.GetValueOrDefault((employee, workDate)) >= 27) workDate = workDate.AddDays(1);
                var time = workDate.AddHours(8.5).AddMinutes(slots.GetValueOrDefault((employee, workDate)) * 20);
                var order = NewOrder(w, time, employee);
                Inspect(order, w, WarehouseRules.Pass, time.AddMinutes(10));
                var retry = i % 15 == 0;
                var senderReturn = i % 23 == 0;
                if (retry || senderReturn)
                {
                    var failed = Journey(order, w, employee, time.Date, DeliveryJourneyState.Failed);
                    ReceiveBack(order, failed, w, false);
                    if (senderReturn) PrepareReturn(order);
                }
                var delivered = Journey(order, w, employee, time.Date.AddDays(retry || senderReturn ? 1 : 0),
                    senderReturn ? DeliveryTaskKind.Returned : DeliveryJourneyState.Succeeded, senderReturn);
                if (!senderReturn) Finance(order, delivered, i % 37 == 0 ? i % 12 : 5, true);
            }
            foreach (var warehouse in db.KhoHangs.Local)
            {
                var occupied = db.TonKhos.Local.Where(t => t.MaKhoHang == warehouse.MaKhoHang && t.TrangThai is "Trong kho" or WarehouseRules.HoldStock).Sum(t => t.SoLuongKienHang);
                var hub = Array.IndexOf(hubs, int.Parse(warehouse.MaKhoHang[4..], CultureInfo.InvariantCulture) - 1);
                // Capacities calibrate the requested occupancy scenarios to the fixed fixture volume.
                warehouse.SucChuaKho = hub switch { 0 => occupied, 1 => (int)Math.Ceiling(occupied / 0.9m), 2 => occupied + 1, 3 => occupied * 2, _ => Math.Max(100, occupied * 3) };
            }
            foreach (var shift in shifts.Values)
            {
                var batches = db.DotGiaoHangs.Local.Where(b => b.MaPhanCongCa == shift.MaPhanCongCa).ToList();
                var transfers = db.LenhChuyenKhos.Local.Where(t => t.MaPhanCongCa == shift.MaPhanCongCa).ToList();
                var open = batches.Any(b => b.TrangThai != DeliveryBatchState.Completed) || transfers.Any(t => WarehouseTransferState.ActiveStates.Contains(t.TrangThai));
                if (open) continue;
                if (shift.TrangThai == ShiftAssignmentState.CheckedOut)
                {
                    shift.GioRaThucTe = shift.NgayLam.AddHours(18.5);
                    continue;
                }
                var end = transfers.Count == 0 ? shift.NgayLam.AddHours(18.5)
                    : transfers.Max(t => t.ThoiGianNhapKhoDich ?? t.SaiLechBanGiaos.Max(d => d.ThoiGianXuLy) ?? t.ThoiGianXuatKho)!.Value.AddMinutes(30);
                var held = db.ThanhToans.Local.Where(p => p.MaShipper == shift.MaNhanVien && p.ThoiGianThanhToan <= end).Select(CodLedgerService.Balance).Sum(b => b.Held);
                shift.GioRaThucTe = end; shift.ThoiGianChot = end.AddMinutes(5);
                shift.MaNguoiChot = admin; shift.CodDangGiuLucChot = held; shift.GhiChuBanGiao = "Đã đối chiếu hàng và phương án tiền";
                shift.TrangThai = ShiftAssignmentState.Closed;
            }
        }

        private DonHang NewOrder(int warehouse, DateTime time, int customer)
        {
            var address = addresses[warehouse];
            var quantity = 1;
            var orderIndex = orders.Count;
            var order = new DonHang { MaDonHang = $"DMODH{orderIndex + 1:D4}", MaKhachHang = Customer(customer % 20),
                TenNguoiNhan = RealisticRecipientNames[orderIndex % RealisticRecipientNames.Length], SoDienThoaiNguoiNhan = $"091{(1000000 + orderIndex * 73 % 8999999):D7}", DiaChiNguoiNhan = address.Full,
                AddressType = "CURRENT", ProvinceCode = address.ProvinceCode, ProvinceName = address.ProvinceName,
                WardCode = address.WardCode, WardName = address.WardName + " - " + address.DistrictName,
                AddressDetail = $"Số {10 + (orderIndex % 190)} Đường trung tâm", DeliveryNote = RealisticDeliveryNotes[orderIndex % RealisticDeliveryNotes.Length],
                TongKhoiLuong = quantity, KhoiLuongKhaiBao = quantity, SoTienCOD = random.Next(1, 20) * 50000,
                HinhThucThanhToan = "Tiền mặt (COD)", TrangThaiDonHang = OrderStateMachine.MoiTao,
                TrangThaiXacNhanPhi = WarehouseRules.AwaitingInspection, ThoiGianTao = time, NgayGiaoDuKien = time.AddDays(5), GioiHanLanGiao = 3 };
            order.PhiTamTinh = ShippingFeeService.Calculate(addresses[hubs[customer % 8]].Full, address.Full, quantity);
            order.PhiGiaoHang = order.PhiTamTinh.Value;
            order.ChiTietDonHangs.Add(new ChiTietDonHang { MaHangHoa = "DMOHH", MaDonHang = order.MaDonHang, SoLuong = quantity, TinhTrangHangHoa = "Nguyên vẹn" });
            db.DonHangs.Add(order); orders.Add(order); Audit(order, OrderStateMachine.MoiTao, time);
            return order;
        }

        private void Audit(DonHang order, string state, DateTime time, string? user = null)
        {
            db.NhatKyHeThongs.Add(new NhatKyHeThong { MaNhatKy = Id("L"), MaNhanVien = user == null ? admin : null,
                UserId = user, HanhDong = state, DuLieuTacDong = order.MaDonHang, ThoiGian = time });
        }

        private void Move(DonHang order, string state, DateTime time)
        {
            OrderStateMachine.EnsureTransition(order.TrangThaiDonHang, state);
            order.TrangThaiDonHang = state;
        }

        private void Inspect(DonHang order, int w, string result, DateTime time, bool held = true, bool increase = false, string classification = "XL_THUONG")
        {
            var weight = increase ? 3m : 1m;
            var fee = ShippingFeeService.Calculate(addresses[hubs[(int.Parse(order.MaKhachHang[5..], CultureInfo.InvariantCulture) - 1) % 8]].Full, addresses[w].Full, weight);
            // Fee operands retain the province codes and weights; full addresses already live on the order/customer.
            var basis = JsonSerializer.Serialize(new { policy = "SDMS-existing-v1",
                senderProvince = addresses[hubs[(int.Parse(order.MaKhachHang[5..], CultureInfo.InvariantCulture) - 1) % 8]].ProvinceCode,
                receiverProvince = order.ProvinceCode, declaredKg = order.TongKhoiLuong, actualKg = weight, chargeableKg = weight,
                estimated = order.PhiTamTinh, official = fee });
            order.PhienBanPhi++; order.MaPhanLoaiHang = classification; order.KhoiLuongThucTe = held ? weight : null;
            order.LuuYXuLy = classification == "XL_THUONG" ? "" : "Bảo quản theo phân loại";
            order.TrangThaiDonHang = !held ? WarehouseRules.Refused : result == WarehouseRules.Pass ? OrderStateMachine.DaNhapKho
                : result == WarehouseRules.Reject ? WarehouseRules.AwaitingSender : WarehouseRules.Held;
            if (result == WarehouseRules.Pass)
            {
                order.KhoiLuongTinhCuoc = weight; order.PhiChinhThuc = fee; order.PhiGiaoHang = fee; order.CanCuTinhPhi = basis;
                order.TrangThaiXacNhanPhi = increase ? WarehouseRules.AwaitingApproval : WarehouseRules.NotRequired;
            }
            if (!held) order.NgayHoanThanh = time;
            db.GoodsInspections.Add(new GoodsInspection { MaKiemDinh = Id("I"), MaDonHang = order.MaDonHang, MaNhanVien = admin,
                MaKhoHang = Warehouse(w), MaPhanLoaiHang = classification, SoKien = 1, KhoiLuong = weight, BaoBi = "Hộp kín",
                TinhTrang = "Nguyên vẹn", GhiChu = result == "Đạt" ? "Kiểm định đạt yêu cầu" : result == "Tạm giữ" ? "Tạm giữ chờ bổ sung đóng gói" : "Từ chối tiếp nhận do không đạt quy chuẩn", LuuYXuLy = order.LuuYXuLy, KetQua = result,
                DaGiuHang = held, PhienBan = order.PhienBanPhi, ThoiGian = time, PhiChinhThuc = order.PhiChinhThuc, CanCuTinhPhi = order.CanCuTinhPhi });
            if (held)
            {
                var stock = Stock(order, w);
                if (stock == null)
                {
                    stock = new TonKho { MaDonHang = order.MaDonHang, MaKhoHang = Warehouse(w) };
                    db.TonKhos.Add(stock);
                    Receipt(order, w, time, "Đã nhập kho", 1);
                }
                stock.SoLuongKienHang = 1; stock.KhoiLuongThucTe = weight; stock.ViTriLuuTru = "DEMO-A1";
                stock.ThoiGianCapNhat = time; stock.TrangThai = result == WarehouseRules.Pass ? "Trong kho" : WarehouseRules.HoldStock;
            }
            Audit(order, "Kiểm định " + result, time);
        }

        private TonKho? Stock(DonHang order, int w) => db.TonKhos.Local.SingleOrDefault(t => t.MaDonHang == order.MaDonHang && t.MaKhoHang == Warehouse(w));
        private NhapKho Receipt(DonHang order, int w, DateTime time, string state, int count, string? handover = null)
        {
            var row = new NhapKho { MaNhapKho = Id("N"), MaDonHang = order.MaDonHang, MaKhoHang = Warehouse(w), MaNhanVien = admin,
                ThoiGianNhap = time, SoLuongKienHang = count, KhoiLuongThucTe = order.KhoiLuongThucTe, ViTriLuuTru = "DEMO-A1",
                TrangThaiKho = state, TinhTrangDonHang = "Hàng nguyên kiện, đủ số lượng", MaBanGiaoNhiemVu = handover };
            db.NhapKhos.Add(row); return row;
        }

        private PhanCongCa Shift(int employee, DateTime date)
        {
            var key = (employee, date.Date);
            if (shifts.TryGetValue(key, out var existing)) return existing;
            var shift = new PhanCongCa { MaPhanCongCa = Id("S"), MaCa = "DMOCA", MaNhanVien = Employee(employee), NgayLam = date.Date,
                TrangThai = ShiftAssignmentState.Scheduled, GioVaoThucTe = date.Date.AddHours(7), GioiHanKhoiLuong = 100 };
            db.PhanCongCas.Add(shift); shifts.Add(key, shift); return shift;
        }

        private HanhTrinhDonHang Journey(DonHang order, int w, int employee, DateTime date, string state, bool returning = false)
        {
            while (slots.GetValueOrDefault((employee, date.Date)) >= 27) date = date.AddDays(1);
            Require(date.Date <= options.Snapshot.Date, "Work inside snapshot");
            var shift = Shift(employee, date);
            var key = (employee, date.Date);
            var slot = slots.GetValueOrDefault(key); slots[key] = slot + 1;
            var time = date.Date.AddHours(9).AddMinutes(slot * 20);
            Require(time.AddMinutes(19) <= date.Date.AddHours(18), "Shipper daily workload");
            Require(time >= order.ThoiGianTao, "Journey after creation");
            var sequence = batchNumbers.GetValueOrDefault(shift.MaPhanCongCa) + 1; batchNumbers[shift.MaPhanCongCa] = sequence;
            var final = DeliveryJourneyState.IsTerminal(state);
            var batch = new DotGiaoHang { MaDotGiaoHang = Id("B"), MaPhanCongCa = shift.MaPhanCongCa, SoThuTu = sequence,
                TrangThai = final ? DeliveryBatchState.Completed : state is DeliveryJourneyState.Delivering or DeliveryJourneyState.Failed ? DeliveryBatchState.Delivering : DeliveryBatchState.Open,
                ThoiGianMo = time, ThoiGianXuatPhat = state is DeliveryJourneyState.WaitingForExport or DeliveryJourneyState.WaitingForPickup or DeliveryJourneyState.Received ? null : time.AddMinutes(3),
                ThoiGianDong = final ? time.AddMinutes(19) : null, MaNguoiDong = final ? admin : null, CodDangGiuKhiDong = final ? 0 : null };
            var journey = new HanhTrinhDonHang { MaHanhTrinh = Id("J"), MaDonHang = order.MaDonHang, MaNhanVien = Employee(employee),
                MaDotGiaoHang = batch.MaDotGiaoHang, MaTuyen = Route(w), LoaiNhiemVu = returning ? DeliveryTaskKind.SenderReturn : DeliveryTaskKind.Customer,
                LanGiao = returning ? null : order.SoLanGiaoKhach + 1, TrangThai = state, ThoiGianTiepNhan = time,
                ThoiGianNhanHang = state is DeliveryJourneyState.WaitingForExport or DeliveryJourneyState.WaitingForPickup ? null : time.AddMinutes(2),
                SoKienThucNhan = state is DeliveryJourneyState.WaitingForExport or DeliveryJourneyState.WaitingForPickup ? null : 1,
                ThoiGianHoanThanh = final ? time.AddMinutes(12) : null, ViTriHienTai = addresses[w].Full };
            db.DotGiaoHangs.Add(batch); db.HanhTrinhDonHangs.Add(journey);
            Move(order, DeliveryTaskKind.Assigned(journey), time);
            if (state != DeliveryJourneyState.WaitingForExport)
            {
                var export = new XuatKho { MaXuatKho = Id("X"), MaDonHang = order.MaDonHang, MaKhoHang = Warehouse(w), MaNhanVien = admin,
                    MaHanhTrinh = journey.MaHanhTrinh, SoLuongKienHang = 1, TrangThai = "Đã xác nhận xuất", ThoiGianXuat = time.AddMinutes(1), GhiChu = "Xuất kho đúng số kiện bàn giao" };
                db.XuatKhos.Add(export); SourcePointers.Add((journey, export.MaXuatKho));
                Stock(order, w)!.TrangThai = "Đã xuất"; Stock(order, w)!.ThoiGianCapNhat = export.ThoiGianXuat;
                Move(order, DeliveryTaskKind.WaitingReceipt(journey), time.AddMinutes(1));
            }
            if (journey.ThoiGianNhanHang != null) Move(order, DeliveryTaskKind.Ready(journey), time.AddMinutes(2));
            if (batch.ThoiGianXuatPhat != null) Move(order, DeliveryTaskKind.Transit(journey), batch.ThoiGianXuatPhat.Value);
            if (final) Move(order, state, journey.ThoiGianHoanThanh!.Value);
            if (state is DeliveryJourneyState.Failed or DeliveryTaskKind.ReturnFailed)
            {
                journey.LyDoThatBai = "Người nhận vắng mặt"; journey.TrangThaiXuLyThatBai = FailedDeliveryResolutionState.PendingReturn;
                batch.TrangThai = DeliveryBatchState.Delivering; batch.ThoiGianDong = null; batch.MaNguoiDong = null;
            }
            if (state is DeliveryJourneyState.Succeeded or DeliveryTaskKind.Returned)
            {
                journey.NguoiNhanThucTe = order.TenNguoiNhan;
                journey.HinhAnhThucTe = "/images/demo-proof.png";
            }
            if (journey.ThoiGianHoanThanh != null) order.NgayHoanThanh = journey.ThoiGianHoanThanh;
            if (state is DeliveryJourneyState.Succeeded or DeliveryJourneyState.Failed) order.SoLanGiaoKhach++;
            Audit(order, state, journey.ThoiGianHoanThanh ?? time);
            return journey;
        }

        private void ReceiveBack(DonHang order, HanhTrinhDonHang journey, int w, bool difference)
        {
            var time = journey.ThoiGianTiepNhan.AddMinutes(15);
            var record = new TaskHandover { MaBanGiao = Id("H"), MaHanhTrinhNguon = journey.MaHanhTrinh, MaShipperGiao = journey.MaNhanVien,
                Loai = TaskHandoverState.Warehouse, TrangThai = difference ? TaskHandoverState.ExceptionAccepted : TaskHandoverState.Completed,
                SoKienDuKien = 1, SoKienThucNhan = difference ? 0 : 1, ChapNhanSaiLech = difference, LyDo = "Hoàn nhập sau giao thất bại",
                GhiChuKiemDem = difference ? "Thiếu kiện, Admin chịu trách nhiệm xác minh" : "Nhận đủ kiện",
                MaNguoiDuyet = admin, MaNguoiNhanKho = admin, ThoiGianTao = time.AddMinutes(-2), ThoiGianDuyet = time.AddMinutes(-1), ThoiGianGiao = time.AddMinutes(-1), ThoiGianNhan = time };
            db.TaskHandovers.Add(record);
            var stock = Stock(order, w)!; stock.TrangThai = difference ? WarehouseRules.HoldStock : "Trong kho";
            stock.SoLuongKienHang = difference ? 0 : 1; stock.ThoiGianCapNhat = time;
            journey.TrangThaiXuLyThatBai = FailedDeliveryResolutionState.Returned; journey.MaKhoHoan = Warehouse(w);
            journey.MaNguoiXuLyThatBai = admin; journey.ThoiGianXuLyThatBai = time;
            order.TrangThaiDonHang = difference ? WarehouseRules.Held : OrderStateMachine.DaNhapKho; order.NgayHoanThanh = null;
            Receipt(order, w, time, "Hoàn nhập giao thất bại", stock.SoLuongKienHang, record.MaBanGiao);
            var batch = db.DotGiaoHangs.Local.Single(b => b.MaDotGiaoHang == journey.MaDotGiaoHang);
            batch.TrangThai = DeliveryBatchState.Completed; batch.ThoiGianDong = time.AddMinutes(1); batch.MaNguoiDong = admin; batch.CodDangGiuKhiDong = 0;
            Audit(order, "Đã hoàn kho", time);
        }

        private void PrepareReturn(DonHang order)
        {
            order.TrangThaiDonHang = DeliveryTaskKind.AwaitingSenderReturn;
            order.PhiHoanNguoiGui = decimal.Round(order.PhiGiaoHang * 0.5m, 2); order.MienPhiHoan = false;
            order.LyDoHoanNguoiGui = "Khách hàng yêu cầu hoàn sau giao thất bại";
            order.DiaChiHoanNguoiGui = addresses[hubs[(int.Parse(order.MaKhachHang[5..], CultureInfo.InvariantCulture) - 1) % 8]].Full;
            order.TenNguoiNhanHoan = RealisticCustomerNames[(int.Parse(order.MaKhachHang[5..], CultureInfo.InvariantCulture) - 1) % RealisticCustomerNames.Length]; order.SoDienThoaiNhanHoan = "0909000001";
        }

        private void Finance(DonHang order, HanhTrinhDonHang journey, int scenario, bool historical)
        {
            var p = new ThanhToan { MaThanhToan = Id("P"), MaDonHang = order.MaDonHang, MaShipper = journey.MaNhanVien,
                PhuongThucThanhToan = "Tiền mặt (COD)", CodExpected = order.SoTienCOD, CodCollected = order.SoTienCOD,
                SoTienThanhToan = order.SoTienCOD, CodJourneyId = journey.MaHanhTrinh, ThoiGianThanhToan = journey.ThoiGianHoanThanh!.Value,
                TrangThaiThanhToan = CodPaymentState.Collected };
            db.ThanhToans.Add(p);
            var time = p.ThoiGianThanhToan.Date.AddHours(18);
            if (scenario == 10) { p.CodCollected -= 10000; p.SoTienThanhToan = p.CodCollected.Value; }
            if (scenario == 11)
            {
                p.CodCollected = null;
                Document(p, "VerifyLegacy", order.SoTienCOD, null, time, "Confirmed", 1);
            }
            if (!historical && scenario == 0) return;
            if (!historical && scenario == 1) { Document(p, "Remittance", order.SoTienCOD, null, time, "Pending", 1); return; }
            if (scenario == 9)
            {
                Document(p, "Remittance", order.SoTienCOD, null, time.AddMinutes(1), "Cancelled", 1);
            }
            var collected = p.CodCollected ?? order.SoTienCOD;
            var partial = scenario == 2;
            var received = partial ? collected / 2 : collected;
            if (scenario == 8) received -= 1000;
            Document(p, "Remittance", partial ? received : collected, received, time.AddMinutes(2), "Confirmed", p.CodRevision + 2);
            if (scenario == 8) Document(p, "AdjustReceipt", 1000, null, time.AddMinutes(3), "Confirmed", p.CodRevision + 1);
            if (scenario == 10) Document(p, "AdjustCollection", 10000, null, time.AddMinutes(3), "Confirmed", p.CodRevision + 1);
            var balance = CodLedgerService.Balance(p);
            if (scenario == 10)
                Document(p, "Remittance", 10000, 10000, time.AddMinutes(4), "Confirmed", p.CodRevision + 2);
            balance = CodLedgerService.Balance(p);
            var settlement = historical && scenario == 5
                ? new DateTime(time.Year, time.Month, DateTime.DaysInMonth(time.Year, time.Month)).AddHours(18) : time;
            if (settlement >= options.Snapshot) settlement = options.Snapshot.Date.AddDays(-1).AddHours(18);
            Document(p, "Reconcile", balance.Received, null, settlement.AddMinutes(6), "Confirmed", p.CodRevision);
            if (partial) Document(p, "CashPlan", 0, null, time.AddMinutes(7), "Confirmed", p.CodRevision, true);
            if (scenario != 3)
                Document(p, "Payout", scenario == 4 ? balance.Received / 2 : balance.Received, null, settlement.AddMinutes(8), "Confirmed", p.CodRevision);
            var batch = db.DotGiaoHangs.Local.Single(b => b.MaDotGiaoHang == journey.MaDotGiaoHang);
            batch.CodDangGiuKhiDong = p.CodCollected ?? order.SoTienCOD;
        }

        private void Document(ThanhToan payment, string kind, decimal amount, decimal? actual, DateTime time, string status, int revision, bool allowClose = false)
        {
            var actor = kind == "Remittance" ? payment.MaShipper! : admin;
            var customer = kind == "Payout" ? orders.Single(o => o.MaDonHang == payment.MaDonHang).MaKhachHang : "";
            var key = $"{kind}|{status}|{actor}|{customer}|{time:yyyyMMddHHmm}|{allowClose}";
            if (!documents.TryGetValue(key, out var pool)) documents[key] = pool = [];
            var doc = pool.LastOrDefault(d => d.Entries.Count < 100 && d.Entries.All(e => e.PaymentId != payment.MaThanhToan));
            if (doc == null)
            {
                var id = Id("C");
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(options.Signature + id));
                doc = new CodDocument { Id = id, RequestId = new Guid(hash.AsSpan(0, 16)), Fingerprint = Convert.ToHexString(hash),
                Kind = kind, Status = status, CreatedBy = kind == "Remittance" ? payment.MaShipper! : admin, CreatedAt = time,
                ConfirmedBy = status == "Pending" ? null : admin, ConfirmedAt = status == "Pending" ? null : time.AddSeconds(1),
                Note = CodKindLabel(kind), Proof = "/images/demo-proof.png", Responsible = admin,
                Plan = "Theo dõi và xử lý chênh lệch", AllowShiftClose = allowClose };
                pool.Add(doc); db.CodDocuments.Add(doc);
            }
            var entry = new CodEntry { Document = doc, DocumentId = doc.Id, PaymentId = payment.MaThanhToan, Payment = payment,
                Amount = amount, Actual = actual, Revision = kind == "Remittance" && status == "Confirmed" ? revision - 1 : revision };
            doc.Entries.Add(entry); payment.CodEntries.Add(entry); payment.CodRevision = revision;
            db.CodEntries.Add(entry);
        }

        private void Exceptions()
        {
            var date = options.Snapshot.Date;
            for (var i = 0; i < 10; i++)
            {
                var w = hubs[i % 8]; var time = date.AddDays(-5).AddHours(8);
                var order = NewOrder(w, time, i);
                if (i == 0) continue;
                if (i == 8)
                {
                    order.TongKhoiLuong = 3; order.KhoiLuongKhaiBao = 3; order.ChiTietDonHangs.Single().SoLuong = 3;
                    order.PhiTamTinh = ShippingFeeService.Calculate(addresses[hubs[i % 8]].Full, addresses[w].Full, 3);
                    order.PhiGiaoHang = order.PhiTamTinh.Value;
                }
                var result = i is 1 or 2 ? WarehouseRules.Hold : i is 3 or 4 ? WarehouseRules.Reject : WarehouseRules.Pass;
                Inspect(order, w, result, time.AddMinutes(10), i != 3, i >= 5 && i != 8, i == 3 ? WarehouseRules.Prohibited : "XL_THUONG");
                if (i is 6 or 7)
                {
                    order.TrangThaiXacNhanPhi = i == 6 ? WarehouseRules.Accepted : WarehouseRules.Declined;
                    order.ThoiGianXacNhanPhi = time.AddHours(1); Audit(order, order.TrangThaiXacNhanPhi, time.AddHours(1), Customer(i));
                    if (i == 7) { order.TrangThaiDonHang = WarehouseRules.AwaitingSender; Stock(order, w)!.TrangThai = WarehouseRules.HoldStock; }
                }
                if (i == 2)
                {
                    Inspect(order, w, WarehouseRules.Pass, time.AddHours(1));
                    order.LuuYXuLy = "Đã đóng gói lại và giải phóng tạm giữ";
                }
                if (i == 4)
                {
                    Stock(order, w)!.TrangThai = "Đã trả người gửi"; order.TrangThaiDonHang = WarehouseRules.Returned; order.NgayHoanThanh = time.AddHours(2);
                    db.XuatKhos.Add(new XuatKho { MaXuatKho = Id("X"), MaDonHang = order.MaDonHang, MaKhoHang = Warehouse(w), MaNhanVien = admin,
                        SoLuongKienHang = 1, TrangThai = "Trả người gửi tại kho", GhiChu = "Người gửi ký nhận", ThoiGianXuat = order.NgayHoanThanh.Value });
                }
            }
            // One live batch per local Shipper, all at its assigned hub.
            var live = new[] { DeliveryJourneyState.WaitingForExport, DeliveryJourneyState.WaitingForPickup, DeliveryJourneyState.Received,
                DeliveryJourneyState.Delivering, DeliveryJourneyState.Failed, DeliveryJourneyState.Delivering, DeliveryJourneyState.Delivering, DeliveryTaskKind.ReturnFailed };
            for (var i = 0; i < 8; i++)
            {
                var w = hubs[i]; var order = NewOrder(w, date.AddDays(-1).AddHours(8), i);
                Inspect(order, w, WarehouseRules.Pass, order.ThoiGianTao.AddMinutes(10));
                if (i >= 6) PrepareReturn(order);
                var journey = Journey(order, w, i, date, live[i], i >= 6);
                if (i == 5) db.TaskHandovers.Add(new TaskHandover { MaBanGiao = Id("H"), MaHanhTrinhNguon = journey.MaHanhTrinh,
                    MaShipperGiao = journey.MaNhanVien, Loai = TaskHandoverState.Warehouse, TrangThai = TaskHandoverState.Sent,
                    MaNguoiDuyet = admin, ThoiGianTao = date.AddHours(10), ThoiGianDuyet = date.AddHours(10), ThoiGianGiao = date.AddHours(10.1),
                    SoKienDuKien = 1, LyDo = "Chờ bàn giao đổi ca" });
            }
            for (var i = 0; i < 12; i++)
            {
                var w = hubs[i % 8]; var time = date.AddDays(i is 0 or 1 ? -1 : -8).AddHours(8);
                var order = NewOrder(w, time, i);
                Inspect(order, w, WarehouseRules.Pass, time.AddMinutes(10), classification: WarehouseRules.Classifications.Keys.ElementAt(i % 6));
                var journey = Journey(order, w, i % 8, time.Date, DeliveryJourneyState.Succeeded);
                Finance(order, journey, i, false);
                // Open financial cases keep their shift checked out but unclosed.
                if (i is 0 or 1)
                {
                    var shift = Shift(i % 8, time.Date); shift.TrangThai = ShiftAssignmentState.CheckedOut;
                }
            }
            for (var i = 0; i < 3; i++)
            {
                var w = hubs[3 + i]; var time = date.AddDays(-7).AddHours(8);
                var order = NewOrder(w, time, 3 + i); Inspect(order, w, WarehouseRules.Pass, time.AddMinutes(10));
                var journey = Journey(order, w, 3 + i, time.Date, DeliveryJourneyState.Failed);
                ReceiveBack(order, journey, w, i == 1);
                if (i == 2) { order.SoLanGiaoKhach = 1; PrepareReturn(order); }
            }
            RecallAndFieldHandover();
            for (var i = 0; i < 12; i++) Transfer(i);
        }

        private void RecallAndFieldHandover()
        {
            var date = options.Snapshot.Date.AddDays(-20);
            for (var i = 0; i < 2; i++)
            {
                var w = hubs[i]; var order = NewOrder(w, date.AddHours(8), i);
                Inspect(order, w, WarehouseRules.Pass, date.AddHours(8.1));
                var journey = Journey(order, w, i, date, i == 0 ? DeliveryJourneyState.WaitingForExport : DeliveryJourneyState.WaitingForPickup);
                var time = journey.ThoiGianTiepNhan.AddMinutes(5);
                if (i == 1)
                {
                    journey.LyDoTuChoiNhan = "Bao bì rách, từ chối nhận"; journey.SoKienTuChoiNhan = 0; journey.ThoiGianTuChoiNhan = time;
                    var stock = Stock(order, w)!; stock.TrangThai = WarehouseRules.HoldStock; stock.SoLuongKienHang = 0; stock.ThoiGianCapNhat = time;
                    var receipt = Receipt(order, w, time, "Thu hồi sai lệch, tạm giữ", 0); receipt.MaHanhTrinhThuHoi = journey.MaHanhTrinh; receipt.KhoiLuongThucTe = null;
                    Move(order, WarehouseRules.Held, time);
                }
                else Move(order, OrderStateMachine.DaNhapKho, time);
                journey.TrangThai = DeliveryJourneyState.Withdrawn; journey.ThoiGianHoanThanh = time;
                var batch = db.DotGiaoHangs.Local.Single(b => b.MaDotGiaoHang == journey.MaDotGiaoHang);
                batch.TrangThai = DeliveryBatchState.Completed; batch.ThoiGianDong = time; batch.MaNguoiDong = admin; batch.CodDangGiuKhiDong = 0;
                Audit(order, "Thu hồi phân công", time);
            }
            // A field handover reuses its original export; the receiving Shipper has the same route and warehouse permission.
            var warehouse = hubs[0];
            db.PhanCongKhos.Add(new PhanCongKho { MaPhanCongKho = Id("PK"), MaNhanVien = Employee(1), MaKhoHang = Warehouse(warehouse),
                NgayBatDau = options.Snapshot.Date.AddYears(-1), TrangThai = "Hoạt động" });
            db.PhanCongTuyens.Add(new PhanCongTuyen { MaPhanCongTuyen = Id("PT"), MaNhanVien = Employee(1), MaTuyen = Route(warehouse), NgayBatDau = options.Snapshot.Date.AddYears(-1) });
            date = date.AddDays(1);
            var fieldOrder = NewOrder(warehouse, date.AddHours(8), 0); Inspect(fieldOrder, warehouse, WarehouseRules.Pass, date.AddHours(8.1));
            var source = Journey(fieldOrder, warehouse, 0, date, DeliveryJourneyState.Delivering);
            var receiverShift = Shift(1, date);
            var sourceBatch = db.DotGiaoHangs.Local.Single(b => b.MaDotGiaoHang == source.MaDotGiaoHang);
            source.TrangThai = DeliveryJourneyState.HandedOver; source.ThoiGianHoanThanh = date.AddHours(9.1);
            sourceBatch.TrangThai = DeliveryBatchState.Completed; sourceBatch.ThoiGianDong = date.AddHours(9.2); sourceBatch.MaNguoiDong = admin; sourceBatch.CodDangGiuKhiDong = 0;
            var nextBatch = new DotGiaoHang { MaDotGiaoHang = Id("B"), MaPhanCongCa = receiverShift.MaPhanCongCa,
                SoThuTu = 1, TrangThai = DeliveryBatchState.Completed, ThoiGianMo = date.AddHours(9.1), ThoiGianXuatPhat = date.AddHours(9.1),
                ThoiGianDong = date.AddHours(10), MaNguoiDong = admin, CodDangGiuKhiDong = 0 };
            batchNumbers[receiverShift.MaPhanCongCa] = 1; slots[(1, date)] = 4;
            var next = new HanhTrinhDonHang { MaHanhTrinh = Id("J"), MaDonHang = fieldOrder.MaDonHang, MaNhanVien = Employee(1),
                MaTuyen = source.MaTuyen, MaDotGiaoHang = nextBatch.MaDotGiaoHang, LoaiNhiemVu = source.LoaiNhiemVu, LanGiao = 1,
                TrangThai = DeliveryJourneyState.Succeeded, SoKienThucNhan = 1, ThoiGianTiepNhan = date.AddHours(9.1), ThoiGianNhanHang = date.AddHours(9.1),
                ThoiGianHoanThanh = date.AddHours(9.8), NguoiNhanThucTe = fieldOrder.TenNguoiNhan, HinhAnhThucTe = "/images/demo-proof.png", ViTriHienTai = addresses[warehouse].Full };
            db.DotGiaoHangs.Add(nextBatch); db.HanhTrinhDonHangs.Add(next);
            SourcePointers.Add((next, SourcePointers.Single(p => p.Journey == source).Export));
            db.TaskHandovers.Add(new TaskHandover { MaBanGiao = Id("H"), Loai = TaskHandoverState.Field, TrangThai = TaskHandoverState.Completed,
                MaHanhTrinhNguon = source.MaHanhTrinh, MaHanhTrinhMoi = next.MaHanhTrinh, MaShipperGiao = Employee(0), MaShipperNhan = Employee(1),
                MaCaNhan = receiverShift.MaPhanCongCa, MaNguoiDuyet = admin, ThoiGianTao = date.AddHours(9.02), ThoiGianDuyet = date.AddHours(9.03),
                ThoiGianGiao = date.AddHours(9.05), ThoiGianNhan = date.AddHours(9.1), SoKienDuKien = 1, SoKienThucNhan = 1, LyDo = "Đổi Shipper giữa ca" });
            Move(fieldOrder, OrderStateMachine.GiaoThanhCong, next.ThoiGianHoanThanh.Value); fieldOrder.SoLanGiaoKhach = 1; fieldOrder.NgayHoanThanh = next.ThoiGianHoanThanh;
            Finance(fieldOrder, next, 5, true);
            // Retry limit uses three real failed journeys and receipts, followed by a failed sender return and warehouse recovery.
            date = options.Snapshot.Date.AddDays(-30); var w0 = hubs[2]; var exhausted = NewOrder(w0, date.AddHours(8), 2);
            Inspect(exhausted, w0, WarehouseRules.Pass, date.AddHours(8.1));
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var failed = Journey(exhausted, w0, 2, date.AddDays(attempt), DeliveryJourneyState.Failed);
                ReceiveBack(exhausted, failed, w0, false);
            }
            PrepareReturn(exhausted);
            var returnFailed = Journey(exhausted, w0, 2, date.AddDays(3), DeliveryTaskKind.ReturnFailed, true);
            ReceiveBack(exhausted, returnFailed, w0, false); PrepareReturn(exhausted);
        }

        private void Transfer(int scenario)
        {
            var source = hubs[scenario % 3]; var destination = hubs[(scenario + 1) % 3];
            var time = options.Snapshot.Date.AddDays(-90 + scenario * 4).AddHours(8);
            var active = scenario >= 10;
            if (active) time = options.Snapshot.Date.AddDays(scenario == 11 ? -3 : -1).AddHours(8);
            var order = NewOrder(source, time, scenario % 3); Inspect(order, source, WarehouseRules.Pass, time.AddMinutes(10));
            var employee = 8 + scenario % 2; var shift = Shift(employee, time.Date);
            shift.ChoPhepNhanDen = time.Date.AddDays(3).AddHours(19); shift.MaNguoiGiaHan = admin; shift.LyDoGiaHan = "Chuyến liên tỉnh";
            var transfer = new LenhChuyenKho { MaLenhChuyen = Id("T"), MaDonHang = order.MaDonHang, DonHang = order,
                MaKhoNguon = Warehouse(source), MaKhoDich = Warehouse(destination), MaShipperLienKho = Employee(employee),
                MaPhanCongCa = shift.MaPhanCongCa, MaNguoiTao = admin, SoThuTuChang = 1, ThoiGianTao = time.AddHours(1),
                TrangThai = WarehouseTransferState.WaitingForCarrierPickup, SoKienXuat = 1,
                MaNguoiXuatKho = admin, ThoiGianXuatKho = time.AddHours(2), GhiChu = "Điều chuyển liên kho theo tuyến" };
            db.LenhChuyenKhos.Add(transfer); order.TrangThaiDonHang = OrderStateMachine.DangChuyenKho;
            var stock = Stock(order, source)!; stock.TrangThai = "Đã xuất"; stock.ThoiGianCapNhat = time.AddHours(2);
            db.XuatKhos.Add(new XuatKho { MaXuatKho = Id("X"), MaDonHang = order.MaDonHang, MaKhoHang = Warehouse(source), MaNhanVien = admin,
                MaLenhChuyen = transfer.MaLenhChuyen, SoLuongKienHang = 1, ThoiGianXuat = time.AddHours(2), TrangThai = "Đã xuất chuyển", GhiChu = "Xuất chuyển liên kho" });
            foreach (var stage in new[] { TransferDiscrepancyStage.Pickup, TransferDiscrepancyStage.Handover, TransferDiscrepancyStage.DestinationReceipt })
            {
                var mismatch = (scenario % 3 == 0 && stage == TransferDiscrepancyStage.Pickup)
                    || (scenario % 3 == 1 && stage == TransferDiscrepancyStage.Handover)
                    || (scenario % 3 == 2 && stage == TransferDiscrepancyStage.DestinationReceipt);
                var actual = mismatch ? scenario == 9 ? 0 : 2 : stage == TransferDiscrepancyStage.Pickup ? 1
                    : stage == TransferDiscrepancyStage.Handover ? transfer.SoKienShipperNhan!.Value : transfer.SoKienBanGiaoThucTe!.Value;
                var error = WarehouseTransferWorkflow.ConfirmCount(transfer, stage, actual, "Kiểm đếm theo biên bản");
                Require(error == null, "Transfer step: " + error);
                if (stage == TransferDiscrepancyStage.Pickup) transfer.ThoiGianNhanVanChuyen = time.AddHours(3);
                if (stage == TransferDiscrepancyStage.Handover) transfer.ThoiGianBanGiao = time.AddDays(2);
                foreach (var discrepancy in transfer.SaiLechBanGiaos.Where(d => d.TrangThai == WarehouseTransferWorkflow.Pending))
                {
                    discrepancy.MaSaiLech = Id("D"); discrepancy.ThoiGianGhiNhan = stage == TransferDiscrepancyStage.Pickup ? time.AddHours(3) : time.AddDays(2);
                    if (scenario == 11) return;
                    error = WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, discrepancy, admin, "Đã đối chiếu: nhận số thực tế, ghi nhận trách nhiệm");
                    Require(error == null, "Transfer resolution: " + error);
                    discrepancy.ThoiGianXuLy = discrepancy.ThoiGianGhiNhan.AddMinutes(15);
                }
                if (transfer.TrangThai == WarehouseTransferState.CompletedWithLoss) return;
                if (scenario == 10) return;
            }
            transfer.TrangThai = WarehouseTransferState.Completed; transfer.ThoiGianNhapKhoDich = time.AddDays(2).AddHours(1); transfer.MaNguoiNhapKhoDich = admin;
            order.TrangThaiDonHang = OrderStateMachine.DaNhapKho;
            db.TonKhos.Add(new TonKho { MaDonHang = order.MaDonHang, MaKhoHang = Warehouse(destination), SoLuongKienHang = transfer.SoKienNhapKhoThucTe!.Value,
                KhoiLuongThucTe = 1, TrangThai = "Trong kho", ViTriLuuTru = "DEMO-A1", ThoiGianCapNhat = transfer.ThoiGianNhapKhoDich.Value });
            Receipt(order, destination, transfer.ThoiGianNhapKhoDich.Value, "Đã nhập kho", transfer.SoKienNhapKhoThucTe.Value);
            Audit(order, "Hoàn thành chuyển kho", transfer.ThoiGianNhapKhoDich.Value);
        }
    }
}
