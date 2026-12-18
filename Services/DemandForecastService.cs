// ============================================================================
// DemandForecastService.cs — Dịch vụ dự báo sản lượng đơn hàng 7–14 ngày tới bằng ML.NET SSA.
// ============================================================================

using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Transforms.TimeSeries;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed class DemandForecastService(ApplicationDbContext db, TimeProvider clock)
{
    private sealed class Sample { public float Count { get; set; } }
    private sealed class Prediction
    {
        public float[] Forecast { get; set; } = [];
    }

    public async Task<DemandForecastDto?> GetAsync(string? warehouseId, CancellationToken cancellationToken = default)
    {
        var warehouses = await db.KhoHangs.AsNoTracking().OrderBy(x => x.TenKho).ToListAsync(cancellationToken);
        if (warehouseId is not null && !warehouses.Any(x => x.MaKhoHang == warehouseId)) return null;

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var from = today.AddDays(-179).ToDateTime(TimeOnly.MinValue);
        var tomorrow = today.AddDays(1).ToDateTime(TimeOnly.MinValue);

        // One order belongs to its first receiving warehouse, even after later transfers.
        var firstReceipts = FirstReceipts(db);
        var daily = await firstReceipts
            .Where(x => x.ThoiGianNhap >= from && x.ThoiGianNhap < tomorrow &&
                (warehouseId == null || x.MaKhoHang == warehouseId))
            .GroupBy(x => x.ThoiGianNhap.Date)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var counts = daily.ToDictionary(x => DateOnly.FromDateTime(x.Date), x => x.Count);
        var firstDay = counts.Count == 0 ? today : counts.Keys.Min();
        var history = Enumerable.Range(0, today.DayNumber - firstDay.DayNumber + 1)
            .Select(i => new DemandPoint(firstDay.AddDays(i), counts.GetValueOrDefault(firstDay.AddDays(i))))
            .ToArray();
        if (daily.Count == 0)
        {
            var emptyOverload = await GetOverloadOverviewAsync(warehouses, cancellationToken);
            return new(warehouseId, warehouses, [], [], "Chưa có dữ liệu", null, null, 0, 0, emptyOverload);
        }

        var (predicted, method) = Predict(history.Select(x => x.Count).ToArray(), daily.Count);
        var forecast = predicted.Select((value, i) => new DemandForecastPoint(today.AddDays(i + 1), value)).ToArray();
        var total7 = forecast.Take(7).Sum(x => x.Count);
        var total30 = forecast.Sum(x => x.Count);
        var overload = await GetOverloadOverviewAsync(warehouses, cancellationToken);
        return new(warehouseId, warehouses, history, forecast, method,
            Trend(total7, history.TakeLast(7).Sum(x => x.Count)),
            Trend(total30, history.TakeLast(30).Sum(x => x.Count)), total7, total30, overload);
    }

    public async Task<WarehouseOverloadOverview> GetOverloadOverviewAsync(
        IReadOnlyList<KhoHang>? allWarehouses = null,
        CancellationToken cancellationToken = default)
    {
        var warehouses = allWarehouses ?? await db.KhoHangs.AsNoTracking().OrderBy(x => x.TenKho).ToListAsync(cancellationToken);
        var activeWarehouses = warehouses.Where(w => w.TrangThai == "Hoạt động").ToList();
        var now = clock.GetLocalNow().DateTime;
        var today = DateOnly.FromDateTime(now);
        var from180 = today.AddDays(-179).ToDateTime(TimeOnly.MinValue);
        var from30 = today.AddDays(-29).ToDateTime(TimeOnly.MinValue);
        var tomorrow = today.AddDays(1).ToDateTime(TimeOnly.MinValue);

        var receiptStats = await FirstReceipts(db)
            .Where(n => n.ThoiGianNhap >= from180 && n.ThoiGianNhap < tomorrow && n.SoLuongKienHang > 0)
            .GroupBy(n => n.MaKhoHang)
            .Select(g => new { WarehouseId = g.Key, Orders = g.Count(), Packages = g.Sum(x => x.SoLuongKienHang ?? 0) })
            .ToListAsync(cancellationToken);

        var totalReceiptOrders = receiptStats.Sum(x => x.Orders);
        var totalReceiptPackages = receiptStats.Sum(x => x.Packages);
        var systemAvgPkgPerOrder = totalReceiptOrders > 0
            ? Math.Round((decimal)totalReceiptPackages / totalReceiptOrders, 2, MidpointRounding.AwayFromZero)
            : 1.00m;
        var pkgPerOrderByWarehouse = receiptStats.ToDictionary(
            x => x.WarehouseId,
            x => x.Orders >= 10
                ? Math.Round((decimal)x.Packages / x.Orders, 2, MidpointRounding.AwayFromZero)
                : systemAvgPkgPerOrder);

        var dailyReceipts = await FirstReceipts(db)
            .Where(x => x.ThoiGianNhap >= from180 && x.ThoiGianNhap < tomorrow)
            .GroupBy(x => new { x.MaKhoHang, Date = x.ThoiGianNhap.Date })
            .Select(g => new { g.Key.MaKhoHang, g.Key.Date, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var outbound30ByWarehouse = await db.XuatKhos.AsNoTracking()
            .Where(x => x.ThoiGianXuat >= from30 && x.ThoiGianXuat < tomorrow)
            .GroupBy(x => x.MaKhoHang)
            .Select(g => new { WarehouseId = g.Key, Packages = g.Sum(x => x.SoLuongKienHang) })
            .ToDictionaryAsync(x => x.WarehouseId, x => x.Packages, cancellationToken);

        var currentStockByWarehouse = await db.TonKhos.AsNoTracking()
            .Where(t => t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock)
            .GroupBy(t => t.MaKhoHang)
            .Select(g => new { WarehouseId = g.Key, Packages = g.Sum(t => t.SoLuongKienHang) })
            .ToDictionaryAsync(x => x.WarehouseId, x => x.Packages, cancellationToken);

        var activeIncomingTransfers = await db.LenhChuyenKhos.AsNoTracking()
            .Where(l => WarehouseTransferState.ActiveStates.Contains(l.TrangThai))
            .Select(l => new { l.MaDonHang, l.MaKhoDich })
            .ToListAsync(cancellationToken);
        var incomingByWarehouse = new Dictionary<string, int>(StringComparer.Ordinal);
        if (activeIncomingTransfers.Count > 0)
        {
            var incomingOrderIds = activeIncomingTransfers.Select(x => x.MaDonHang).Distinct().ToList();
            var stockPkgMap = await db.TonKhos.AsNoTracking()
                .Where(t => incomingOrderIds.Contains(t.MaDonHang) && (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock))
                .GroupBy(t => t.MaDonHang)
                .Select(g => new { OrderId = g.Key, Packages = g.Sum(t => t.SoLuongKienHang) })
                .ToDictionaryAsync(x => x.OrderId, x => x.Packages, cancellationToken);
            var exportPkgMap = await db.XuatKhos.AsNoTracking()
                .Where(x => incomingOrderIds.Contains(x.MaDonHang))
                .GroupBy(x => x.MaDonHang)
                .Select(g => new { OrderId = g.Key, Packages = g.OrderByDescending(x => x.ThoiGianXuat).Select(x => x.SoLuongKienHang).FirstOrDefault() })
                .ToDictionaryAsync(x => x.OrderId, x => x.Packages, cancellationToken);
            foreach (var tr in activeIncomingTransfers)
            {
                var pkg = stockPkgMap.TryGetValue(tr.MaDonHang, out var sp) && sp > 0 ? sp
                    : exportPkgMap.TryGetValue(tr.MaDonHang, out var ep) && ep > 0 ? ep
                    : 1;
                incomingByWarehouse[tr.MaKhoDich] = incomingByWarehouse.GetValueOrDefault(tr.MaKhoDich) + pkg;
            }
        }

        var receiptsByWarehouse = dailyReceipts
            .GroupBy(x => x.MaKhoHang)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => DateOnly.FromDateTime(x.Date), x => x.Count));

        var warehouseOverloads = new List<WarehouseOverloadDto>(activeWarehouses.Count);
        foreach (var warehouse in activeWarehouses)
        {
            var pkgRatio = pkgPerOrderByWarehouse.GetValueOrDefault(warehouse.MaKhoHang, systemAvgPkgPerOrder);
            var counts = receiptsByWarehouse.GetValueOrDefault(warehouse.MaKhoHang);
            int inboundOrders7 = 0, inboundOrders30 = 0;
            string method = "Chưa có dữ liệu";
            if (counts != null && counts.Count > 0)
            {
                var firstDay = counts.Keys.Min();
                var series = Enumerable.Range(0, today.DayNumber - firstDay.DayNumber + 1)
                    .Select(i => counts.GetValueOrDefault(firstDay.AddDays(i)))
                    .ToArray();
                var (predictedOrders, usedMethod) = Predict(series, counts.Count);
                inboundOrders7 = predictedOrders.Take(7).Sum();
                inboundOrders30 = predictedOrders.Sum();
                method = usedMethod;
            }

            var inboundPkg7 = (int)Math.Ceiling(inboundOrders7 * pkgRatio);
            var inboundPkg30 = (int)Math.Ceiling(inboundOrders30 * pkgRatio);
            var outbound30Total = outbound30ByWarehouse.GetValueOrDefault(warehouse.MaKhoHang);
            var avgDailyOutbound = outbound30Total / 30m;
            var outboundPkg7 = (int)Math.Round(avgDailyOutbound * 7m, MidpointRounding.AwayFromZero);
            var outboundPkg30 = outbound30Total;
            var currentPkg = currentStockByWarehouse.GetValueOrDefault(warehouse.MaKhoHang);
            var incomingPkg = incomingByWarehouse.GetValueOrDefault(warehouse.MaKhoHang);

            var projected7 = Math.Max(0, currentPkg + incomingPkg + inboundPkg7 - outboundPkg7);
            var projected30 = Math.Max(0, currentPkg + incomingPkg + inboundPkg30 - outboundPkg30);

            warehouseOverloads.Add(new WarehouseOverloadDto(
                warehouse.MaKhoHang, warehouse.TenKho, warehouse.SucChuaKho, currentPkg, pkgRatio,
                inboundOrders7, inboundPkg7, outboundPkg7, projected7,
                inboundOrders30, inboundPkg30, outboundPkg30, projected30, method, incomingPkg));
        }

        var orderedOverloads = warehouseOverloads
            .OrderByDescending(w => Math.Max(w.Utilization7Percent, w.Utilization30Percent))
            .ThenBy(w => w.WarehouseName)
            .ToList();

        var overloadedSources = orderedOverloads.Where(w => w.IsOverloaded7 || w.IsOverloaded30).ToList();
        static int SafeSpare(WarehouseOverloadDto w) =>
            w.Capacity - Math.Max(w.CurrentPackages + w.IncomingTransferPackages, Math.Max(w.ProjectedPackages7, w.ProjectedPackages30));

        var destinationCandidates = orderedOverloads
            .Where(w => !w.IsOverloaded7 && !w.IsOverloaded30 && SafeSpare(w) > 0)
            .OrderByDescending(SafeSpare)
            .ToList();

        var recommendations = new List<TransferRecommendationDto>();
        if (overloadedSources.Count > 0)
        {
            var sourceIds = overloadedSources.Select(s => s.WarehouseId).ToHashSet(StringComparer.Ordinal);
            var blockedInBatches = DeliveryBatchState.OrdersInUnclosedBatches(db.HanhTrinhDonHangs);
            var eligibleStocks = await db.TonKhos.AsNoTracking()
                .Include(t => t.DonHang)
                .Where(t => sourceIds.Contains(t.MaKhoHang)
                    && t.TrangThai == "Trong kho"
                    && t.DonHang != null
                    && t.DonHang.TrangThaiDonHang == OrderStateMachine.DaNhapKho
                    && !blockedInBatches.Contains(t.MaDonHang)
                    && !db.LenhChuyenKhos.Any(l => l.MaDonHang == t.MaDonHang && WarehouseTransferState.ActiveStates.Contains(l.TrangThai))
                    && !db.HanhTrinhDonHangs.Any(h => h.MaDonHang == t.MaDonHang && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai)))
                .OrderBy(t => t.MaDonHang)
                .ToListAsync(cancellationToken);

            foreach (var source in overloadedSources)
            {
                var orders = eligibleStocks
                    .Where(t => t.MaKhoHang == source.WarehouseId && t.DonHang != null && WarehouseRules.CanExport(t.DonHang))
                    .Take(10)
                    .Select(t => new EligibleTransferOrderDto(t.MaDonHang, t.SoLuongKienHang, t.DonHang!.DiaChiNguoiNhan))
                    .ToList();
                var requiredSpare = orders.Count > 0 ? orders.Min(o => o.Packages) : 1;
                var bestDest = destinationCandidates.FirstOrDefault(d =>
                    d.WarehouseId != source.WarehouseId && SafeSpare(d) >= requiredSpare);
                var destSpare = bestDest is null ? 0 : SafeSpare(bestDest);
                var excess = Math.Max(1, Math.Max(source.ProjectedPackages7 - source.Capacity, source.ProjectedPackages30 - source.Capacity));
                recommendations.Add(new TransferRecommendationDto(
                    source.WarehouseId, source.WarehouseName, source.Capacity, source.CurrentPackages,
                    source.ProjectedPackages7, source.ProjectedPackages30, excess,
                    bestDest?.WarehouseId, bestDest?.WarehouseName, destSpare, orders));
            }
        }

        var recentRejections = await db.NhatKyHeThongs.AsNoTracking()
            .Where(n => n.HanhDong == WarehouseTransferService.RejectionAuditAction)
            .OrderByDescending(n => n.ThoiGian)
            .Take(10)
            .Select(n => new TransferRejectionLogDto(n.MaNhatKy, n.MaNhanVien ?? "", n.DuLieuTacDong ?? "", n.ThoiGian))
            .ToListAsync(cancellationToken);

        var todayDate = now.Date;
        var yesterdayDate = todayDate.AddDays(-1);
        var shiftCandidates = await db.PhanCongCas.AsNoTracking()
            .Include(p => p.CaLamViec)
            .Include(p => p.NhanVien)
            .Where(p => p.TrangThai == ShiftAssignmentState.Scheduled
                && p.NhanVien != null
                && p.NhanVien.ChucVu == RoleNames.Shipper
                && p.NhanVien.TrangThaiLamViec == "Đang làm việc"
                && (p.NgayLam.Date == todayDate || p.NgayLam.Date == yesterdayDate || p.ChoPhepNhanDen >= now))
            .ToListAsync(cancellationToken);

        var activeShippers = shiftCandidates
            .Where(p => DeliveryShiftService.CanReceiveNewTask(p, now) && p.CaLamViec != null && p.NhanVien != null)
            .GroupBy(p => p.MaNhanVien)
            .Select(g =>
            {
                var p = g.OrderByDescending(x => x.NgayLam).First();
                var (_, end) = DeliveryShiftService.GetWindow(p.CaLamViec!, p.NgayLam);
                if (p.ChoPhepNhanDen > end && p.MaNguoiGiaHan != null && !string.IsNullOrWhiteSpace(p.LyDoGiaHan))
                    end = p.ChoPhepNhanDen.Value;
                return new TransferShipperOptionDto(p.MaNhanVien, p.NhanVien!.HoTen, p.CaLamViec!.TenCa, end);
            })
            .OrderBy(s => s.ShipperName)
            .ToList();

        var assumptions = new ForecastAssumptionsDto(
            systemAvgPkgPerOrder,
            $"Quy đổi đơn → kiện dựa trên trung bình lịch sử phiếu Nhập Kho lần đầu 180 ngày gần nhất (toàn hệ thống: {systemAvgPkgPerOrder:N2} kiện/đơn; dùng hệ số riêng nếu kho có ≥ 10 phiếu).",
            "Dự báo nhập kho kế thừa Module 1 (ML.NET SSA khi đủ ≥ 90 ngày lịch sử và ≥ 30 ngày phát sinh đơn; ngược lại dùng trung bình trượt 7 ngày) nhân hệ số quy đổi đơn → kiện.",
            "Dự báo xuất kho lấy tốc độ xuất trung bình ngày trong 30 ngày gần nhất (XuatKho.SoLuongKienHang / 30) nhân cho chu kỳ 7 ngày và 30 ngày.",
            "Tồn dự kiến = Tồn hiện tại (Trong kho + Tạm giữ) + Đang chuyển đến + Nhập dự báo - Xuất dự báo (tối thiểu 0). Kho quá tải khi Tồn dự kiến > Sức chứa kho (100%); cảnh báo cao từ 85%.");

        return new WarehouseOverloadOverview(assumptions, orderedOverloads, recommendations, activeWarehouses, activeShippers, recentRejections);
    }

    internal static IQueryable<NhapKho> FirstReceipts(ApplicationDbContext db) =>
        db.NhapKhos.AsNoTracking().Where(x => !db.NhapKhos.Any(y =>
            y.MaDonHang == x.MaDonHang && (y.ThoiGianNhap < x.ThoiGianNhap ||
            (y.ThoiGianNhap == x.ThoiGianNhap && y.MaNhapKho.CompareTo(x.MaNhapKho) < 0))));

    internal static (int[] Counts, string Method) Predict(int[] history, int activeDays)
    {
        if (history.Length == 0) return ([], "Chưa có dữ liệu");
        var values = history.Select(x => (float)x).ToArray();
        var useSsa = values.Length >= 90 && activeDays >= 30;
        float[] predicted;
        if (useSsa)
        {
            try
            {
                var ml = new MLContext(seed: 1);
                var source = ml.Data.LoadFromEnumerable(values.Select(x => new Sample { Count = x }));
                var model = ml.Forecasting.ForecastBySsa(nameof(Prediction.Forecast), nameof(Sample.Count),
                    windowSize: 14, seriesLength: 60, trainSize: values.Length, horizon: 30).Fit(source);
                var engine = model.CreateTimeSeriesEngine<Sample, Prediction>(ml);
                predicted = engine.Predict().Forecast;
            }
            catch (Exception error) when (error is ArgumentException or DllNotFoundException or BadImageFormatException)
            {
                useSsa = false;
                predicted = [];
            }
        }
        else predicted = [];

        if (!useSsa || predicted.Length != 30 || predicted.Any(x => !float.IsFinite(x)))
        {
            useSsa = false;
            var average = values.TakeLast(Math.Min(7, values.Length)).Average();
            predicted = Enumerable.Repeat(average, 30).ToArray();
        }

        return (predicted.Select(value => Math.Max(0, (int)Math.Round(value, MidpointRounding.AwayFromZero))).ToArray(),
            useSsa ? "ML.NET SSA" : "Baseline: trung bình trượt 7 ngày");
    }

    private static string Trend(int forecast, int recent) => recent == 0
        ? "Chưa đủ cơ sở so sánh"
        : forecast > recent ? "Tăng" : forecast < recent ? "Giảm" : "Ổn định";
}
