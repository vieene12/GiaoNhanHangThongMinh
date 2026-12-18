// ============================================================================
// WarehouseTransferService.cs — Tạo lệnh chuyển kho liên kho, kiểm tra tồn kho nguồn và ca Shipper hợp lệ.
// ============================================================================

using System.Data;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed record WarehouseTransferResult(bool Succeeded, string Message, string? TransferId = null);

public static class WarehouseTransferService
{
    public const string RejectionAuditAction = "Từ chối đề xuất điều chuyển";

    public static async Task<WarehouseTransferResult> CreateAsync(
        ApplicationDbContext db,
        DeliveryShiftService shiftService,
        string adminId,
        string maDonHang,
        string maKhoDich,
        string maShipperLienKho,
        string? ghiChu,
        DateTime now,
        string? adminUserId = null,
        bool enforceDestinationCapacity = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(maDonHang)
            || string.IsNullOrWhiteSpace(maKhoDich)
            || string.IsNullOrWhiteSpace(maShipperLienKho)
            || ghiChu?.Length > 255)
        {
            return new(false, "Thông tin lệnh chuyển kho không hợp lệ.");
        }

        maDonHang = maDonHang.Trim();
        maKhoDich = maKhoDich.Trim();
        maShipperLienKho = maShipperLienKho.Trim();

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        // Serialize concurrent approvals for the same order on SQL Server to prevent duplicate transfers.
        if (db.Database.IsSqlServer())
        {
            var lockResource = $"SDMS.TransferOrder.{maDonHang}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @r int;
                EXEC @r = sys.sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
                IF @r < 0 THROW 51011, 'Concurrent transfer creation in progress.', 1;
                """, cancellationToken);
        }

        if (await DeliveryBatchState.OrdersInUnclosedBatches(db.HanhTrinhDonHangs)
            .AnyAsync(id => id == maDonHang, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(false, "Đơn còn thuộc đợt giao chưa đóng. Hãy hoàn tất xử lý và đóng đợt cũ trước khi chuyển kho.");
        }

        var activeTransferExists = await db.LenhChuyenKhos.AnyAsync(l =>
            l.MaDonHang == maDonHang && WarehouseTransferState.ActiveStates.Contains(l.TrangThai), cancellationToken);
        if (activeTransferExists)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(false, "Đơn hàng này đã có lệnh chuyển kho đang hoạt động, không thể tạo trùng.");
        }

        var stock = await db.TonKhos
            .Include(t => t.DonHang)
            .FirstOrDefaultAsync(t => t.MaDonHang == maDonHang && t.TrangThai == "Trong kho", cancellationToken);
        var destination = await db.KhoHangs.FirstOrDefaultAsync(k =>
            k.MaKhoHang == maKhoDich && k.TrangThai == "Hoạt động", cancellationToken);
        var shipperExists = await db.NhanViens.AnyAsync(n =>
            n.MaNhanVien == maShipperLienKho
            && n.ChucVu == RoleNames.Shipper
            && n.TrangThaiLamViec == "Đang làm việc", cancellationToken);
        var transferShift = await shiftService.FindActiveAssignmentAsync(maShipperLienKho, now);
        var activeDeliveryExists = await db.HanhTrinhDonHangs.AnyAsync(h =>
            h.MaDonHang == maDonHang
            && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai), cancellationToken);
        var previousTransfer = await db.LenhChuyenKhos
            .Where(l => l.MaDonHang == maDonHang)
            .OrderByDescending(l => l.SoThuTuChang)
            .FirstOrDefaultAsync(cancellationToken);

        if (stock == null
            || stock.DonHang?.TrangThaiDonHang != OrderStateMachine.DaNhapKho
            || !WarehouseRules.CanExport(stock.DonHang!)
            || destination == null
            || !shipperExists
            || transferShift == null
            || stock.MaKhoHang == maKhoDich
            || activeDeliveryExists
            || (previousTransfer != null
                && (previousTransfer.TrangThai != WarehouseTransferState.Completed
                    || previousTransfer.MaKhoDich != stock.MaKhoHang)))
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(false, "Không thể tạo lệnh: kiểm tra tồn kho, kho đích, Shipper liên kho và lệnh đang hoạt động.");
        }

        if (enforceDestinationCapacity)
        {
            var destOccupied = await db.TonKhos
                .Where(t => t.MaKhoHang == maKhoDich && (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock))
                .SumAsync(t => (int?)t.SoLuongKienHang, cancellationToken) ?? 0;
            var destIncoming = await GetIncomingTransferPackagesAsync(db, maKhoDich, cancellationToken);
            if (destination.SucChuaKho <= 0 || destOccupied + destIncoming + stock.SoLuongKienHang > destination.SucChuaKho)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(false, $"Kho đích {destination.TenKho} sẽ vượt sức chứa sau điều chuyển ({destOccupied + destIncoming + stock.SoLuongKienHang}/{destination.SucChuaKho} kiện).");
            }
        }

        var transfer = new LenhChuyenKho
        {
            MaLenhChuyen = "LCK" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
            MaDonHang = maDonHang,
            MaKhoNguon = stock.MaKhoHang,
            MaKhoDich = maKhoDich,
            MaShipperLienKho = maShipperLienKho,
            MaPhanCongCa = transferShift.MaPhanCongCa,
            MaNguoiTao = adminId,
            SoThuTuChang = (previousTransfer?.SoThuTuChang ?? 0) + 1,
            MaLenhTruoc = previousTransfer?.MaLenhChuyen,
            ThoiGianTao = now,
            TrangThai = WarehouseTransferState.WaitingForSourceExport,
            GhiChu = ghiChu?.Trim()
        };
        OrderStateMachine.EnsureTransition(stock.DonHang.TrangThaiDonHang, OrderStateMachine.ChoChuyenKho);
        stock.DonHang.TrangThaiDonHang = OrderStateMachine.ChoChuyenKho;
        db.LenhChuyenKhos.Add(transfer);
        db.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            MaNhatKy = "NK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            MaNhanVien = adminId,
            UserId = adminUserId,
            HanhDong = "Tạo lệnh chuyển kho",
            DuLieuTacDong = Truncate($"Lệnh: {transfer.MaLenhChuyen}; Đơn: {maDonHang}; {stock.MaKhoHang} -> {maKhoDich}", 100),
            ThoiGian = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(true, "Tạo và phân công lệnh chuyển kho thành công.", transfer.MaLenhChuyen);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(false, "Đơn hàng vừa được tạo lệnh chuyển bởi thao tác khác.");
        }
    }

    public static async Task<WarehouseTransferResult> RejectRecommendationAsync(
        ApplicationDbContext db,
        string adminId,
        string maKhoNguon,
        string? maKhoDich,
        string? maDonHang,
        string lyDo,
        DateTime now,
        string? adminUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(maKhoNguon) || string.IsNullOrWhiteSpace(lyDo))
            return new(false, "Vui lòng nhập đầy đủ kho nguồn và lý do từ chối đề xuất.");

        maKhoNguon = maKhoNguon.Trim();
        var trimmedReason = lyDo.Trim();
        if (trimmedReason.Length < 3 || trimmedReason.Length > 255)
            return new(false, "Lý do từ chối phải từ 3 đến 255 ký tự.");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var sourceExists = await db.KhoHangs.AnyAsync(k => k.MaKhoHang == maKhoNguon, cancellationToken);
        if (!sourceExists)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(false, "Kho nguồn không tồn tại.");
        }

        var logId = "NK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
        var destPart = string.IsNullOrWhiteSpace(maKhoDich) ? "-" : maKhoDich.Trim();
        var orderPart = string.IsNullOrWhiteSpace(maDonHang) ? "" : $"; Đơn:{maDonHang.Trim()}";
        db.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            MaNhatKy = logId,
            MaNhanVien = adminId,
            UserId = adminUserId,
            HanhDong = RejectionAuditAction,
            DuLieuTacDong = Truncate($"{maKhoNguon}->{destPart}{orderPart}; Lý do: {trimmedReason}", 100),
            ThoiGian = now
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(true, "Đã từ chối đề xuất điều chuyển và lưu lý do vào nhật ký.", logId);
    }

    internal static async Task<int> GetIncomingTransferPackagesAsync(
        ApplicationDbContext db,
        string destinationWarehouseId,
        CancellationToken cancellationToken = default)
    {
        var activeTransfers = await db.LenhChuyenKhos
            .Where(l => l.MaKhoDich == destinationWarehouseId && WarehouseTransferState.ActiveStates.Contains(l.TrangThai))
            .Select(l => new { l.MaDonHang, l.MaKhoNguon })
            .ToListAsync(cancellationToken);
        if (activeTransfers.Count == 0) return 0;

        var orderIds = activeTransfers.Select(x => x.MaDonHang).Distinct().ToList();
        var stockPkg = await db.TonKhos
            .Where(t => orderIds.Contains(t.MaDonHang) && (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock))
            .GroupBy(t => t.MaDonHang)
            .Select(g => new { OrderId = g.Key, Packages = g.Sum(t => t.SoLuongKienHang) })
            .ToDictionaryAsync(x => x.OrderId, x => x.Packages, cancellationToken);
        var exportPkg = await db.XuatKhos
            .Where(x => orderIds.Contains(x.MaDonHang))
            .GroupBy(x => x.MaDonHang)
            .Select(g => new { OrderId = g.Key, Packages = g.OrderByDescending(x => x.ThoiGianXuat).Select(x => x.SoLuongKienHang).FirstOrDefault() })
            .ToDictionaryAsync(x => x.OrderId, x => x.Packages, cancellationToken);

        return activeTransfers.Sum(t =>
            stockPkg.TryGetValue(t.MaDonHang, out var sp) && sp > 0 ? sp
            : exportPkg.TryGetValue(t.MaDonHang, out var ep) && ep > 0 ? ep
            : 1);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
