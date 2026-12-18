// ============================================================================
// OperationsAnalyticsService.cs — Tính toán KPI hiệu suất vận hành, SLA, tồn kho 63 kho và xếp hạng Shipper.
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed class OperationsAnalyticsService(ApplicationDbContext db, TimeProvider clock)
{
    public const int DefaultRangeDays = 30;
    public const int MaxRangeDays = 366;

    public async Task<OperationsAnalyticsDto?> AnalyzeAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int? rangeDays = null,
        string? warehouseId = null,
        string? compareWarehouseId = null,
        CancellationToken cancellationToken = default)
    {
        var warehouses = await db.KhoHangs.AsNoTracking()
            .OrderBy(k => k.TenKho)
            .ToListAsync(cancellationToken);

        warehouseId = string.IsNullOrWhiteSpace(warehouseId) ? null : warehouseId.Trim();
        compareWarehouseId = string.IsNullOrWhiteSpace(compareWarehouseId) ? null : compareWarehouseId.Trim();
        if (warehouseId is not null && !warehouses.Any(w => w.MaKhoHang == warehouseId)) return null;
        if (compareWarehouseId is not null && !warehouses.Any(w => w.MaKhoHang == compareWarehouseId)) return null;

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        DateOnly from, to;
        if (fromDate.HasValue && toDate.HasValue)
        {
            if (fromDate.Value > toDate.Value || toDate.Value.DayNumber - fromDate.Value.DayNumber + 1 > MaxRangeDays)
                return null;
            from = fromDate.Value;
            to = toDate.Value;
        }
        else
        {
            var days = rangeDays is 7 or 30 or 90 or 365 ? rangeDays.Value : DefaultRangeDays;
            to = today;
            from = today.AddDays(-(days - 1));
        }

        var spanDays = to.DayNumber - from.DayNumber + 1;
        var prevTo = from.AddDays(-1);
        var prevFrom = prevTo.AddDays(-(spanDays - 1));

        var currentFromDt = from.ToDateTime(TimeOnly.MinValue);
        var currentEndDt = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var prevFromDt = prevFrom.ToDateTime(TimeOnly.MinValue);

        // Load journeys across both current and previous windows in one query.
        var allJourneys = await db.HanhTrinhDonHangs.AsNoTracking()
            .Where(h => h.ThoiGianTiepNhan >= prevFromDt && h.ThoiGianTiepNhan < currentEndDt)
            .Select(h => new JourneyRow(
                h.MaHanhTrinh,
                h.MaDonHang,
                h.MaNhanVien,
                h.LoaiNhiemVu,
                h.TrangThai,
                h.LanGiao,
                h.ThoiGianTiepNhan,
                h.MaXuatKhoNguon,
                h.XuatKhoNguon != null ? h.XuatKhoNguon.MaKhoHang : null))
            .ToListAsync(cancellationToken);

        // Resolve fallback warehouse for journeys without XuatKhoNguon link.
        var missingWhJourneyIds = allJourneys.Where(j => j.WarehouseId == null).Select(j => j.JourneyId).ToList();
        var exportByJourney = missingWhJourneyIds.Count == 0
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await db.XuatKhos.AsNoTracking()
                .Where(x => x.MaHanhTrinh != null && missingWhJourneyIds.Contains(x.MaHanhTrinh))
                .GroupBy(x => x.MaHanhTrinh!)
                .Select(g => new { JourneyId = g.Key, WarehouseId = g.OrderByDescending(x => x.ThoiGianXuat).Select(x => x.MaKhoHang).First() })
                .ToDictionaryAsync(x => x.JourneyId, x => x.WarehouseId, cancellationToken);

        var stillMissingOrderIds = allJourneys
            .Where(j => j.WarehouseId == null && !exportByJourney.ContainsKey(j.JourneyId))
            .Select(j => j.OrderId).Distinct().ToList();
        var firstReceiptByOrder = stillMissingOrderIds.Count == 0
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await DemandForecastService.FirstReceipts(db)
                .Where(n => stillMissingOrderIds.Contains(n.MaDonHang))
                .Select(n => new { n.MaDonHang, n.MaKhoHang })
                .ToDictionaryAsync(x => x.MaDonHang, x => x.MaKhoHang, cancellationToken);

        var resolvedJourneys = allJourneys.Select(j =>
        {
            var wh = j.WarehouseId
                ?? (exportByJourney.TryGetValue(j.JourneyId, out var ew) ? ew : null)
                ?? (firstReceiptByOrder.TryGetValue(j.OrderId, out var rw) ? rw : null);
            return j with { WarehouseId = wh };
        }).ToList();

        var currentJourneysAll = resolvedJourneys.Where(j => j.ReceivedAt >= currentFromDt).ToList();
        var prevJourneysAll = resolvedJourneys.Where(j => j.ReceivedAt < currentFromDt).ToList();

        var currentScoped = warehouseId is null
            ? currentJourneysAll
            : currentJourneysAll.Where(j => j.WarehouseId == warehouseId).ToList();
        var prevScoped = warehouseId is null
            ? prevJourneysAll
            : prevJourneysAll.Where(j => j.WarehouseId == warehouseId).ToList();

        var currentSummary = ComputeOutcomeSummary(currentScoped);
        var prevSummary = ComputeOutcomeSummary(prevScoped);
        var comparison = new PeriodComparisonDto(
            prevFrom,
            prevTo,
            prevSummary,
            Math.Round(currentSummary.SuccessRate - prevSummary.SuccessRate, 1),
            Math.Round(currentSummary.FailureRate - prevSummary.FailureRate, 1),
            Math.Round(currentSummary.RedeliveryRate - prevSummary.RedeliveryRate, 1),
            Math.Round(currentSummary.ReturnRate - prevSummary.ReturnRate, 1),
            (currentSummary.SucceededCount + currentSummary.FailedCount) - (prevSummary.SucceededCount + prevSummary.FailedCount));

        // Warehouse-level stock, receipts, exports, transfers, and discrepancies.
        var stockByWh = await db.TonKhos.AsNoTracking()
            .Where(t => t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock)
            .GroupBy(t => t.MaKhoHang)
            .Select(g => new
            {
                WarehouseId = g.Key,
                Total = g.Sum(t => t.SoLuongKienHang),
                Held = g.Where(t => t.TrangThai == WarehouseRules.HoldStock).Sum(t => t.SoLuongKienHang)
            })
            .ToDictionaryAsync(x => x.WarehouseId, cancellationToken);

        var receiptsByWh = await db.NhapKhos.AsNoTracking()
            .Where(n => n.ThoiGianNhap >= currentFromDt && n.ThoiGianNhap < currentEndDt)
            .GroupBy(n => n.MaKhoHang)
            .Select(g => new { WarehouseId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.WarehouseId, x => x.Count, cancellationToken);

        var exportsByWh = await db.XuatKhos.AsNoTracking()
            .Where(x => x.ThoiGianXuat >= currentFromDt && x.ThoiGianXuat < currentEndDt)
            .GroupBy(x => x.MaKhoHang)
            .Select(g => new { WarehouseId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.WarehouseId, x => x.Count, cancellationToken);

        var transfers = await db.LenhChuyenKhos.AsNoTracking()
            .Where(l => l.ThoiGianTao >= currentFromDt && l.ThoiGianTao < currentEndDt)
            .Select(l => new
            {
                l.MaLenhChuyen,
                l.MaKhoNguon,
                l.MaKhoDich,
                l.MaShipperLienKho,
                l.TrangThai
            })
            .ToListAsync(cancellationToken);

        var discrepancies = await db.SaiLechBanGiaos.AsNoTracking()
            .Where(s => s.ThoiGianGhiNhan >= currentFromDt && s.ThoiGianGhiNhan < currentEndDt)
            .Select(s => new
            {
                s.TrangThai,
                SourceWh = s.LenhChuyenKho != null ? s.LenhChuyenKho.MaKhoNguon : null,
                DestWh = s.LenhChuyenKho != null ? s.LenhChuyenKho.MaKhoDich : null
            })
            .ToListAsync(cancellationToken);

        var journeysByWh = currentJourneysAll
            .Where(j => j.WarehouseId != null)
            .GroupBy(j => j.WarehouseId!)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var warehouseMetrics = new List<WarehousePerformanceDto>(warehouses.Count);
        foreach (var wh in warehouses)
        {
            var stock = stockByWh.GetValueOrDefault(wh.MaKhoHang);
            var currentPkg = stock?.Total ?? 0;
            var heldPkg = stock?.Held ?? 0;
            var utilPct = wh.SucChuaKho > 0
                ? Math.Round(currentPkg * 100m / wh.SucChuaKho, 1)
                : (currentPkg > 0 ? 100m : 0m);

            var whJourneys = journeysByWh.GetValueOrDefault(wh.MaKhoHang) ?? [];
            var whOutcome = ComputeOutcomeSummary(whJourneys);
            var trOut = transfers.Count(t => t.MaKhoNguon == wh.MaKhoHang);
            var trIn = transfers.Count(t => t.MaKhoDich == wh.MaKhoHang);
            var discTotal = discrepancies.Count(d => d.SourceWh == wh.MaKhoHang || d.DestWh == wh.MaKhoHang);
            var discPending = discrepancies.Count(d =>
                d.TrangThai == WarehouseTransferWorkflow.Pending && (d.SourceWh == wh.MaKhoHang || d.DestWh == wh.MaKhoHang));

            var completed = whOutcome.SucceededCount + whOutcome.FailedCount;
            var health = (utilPct >= 90m || discPending > 0 || (completed >= 5 && whOutcome.FailureRate >= 20m))
                ? "Bất thường"
                : (utilPct >= 80m || heldPkg > 0 || (completed >= 5 && whOutcome.RedeliveryRate >= 15m))
                    ? "Cần theo dõi"
                    : "Ổn định";

            warehouseMetrics.Add(new WarehousePerformanceDto(
                wh.MaKhoHang,
                wh.TenKho,
                wh.TrangThai,
                wh.SucChuaKho,
                currentPkg,
                heldPkg,
                utilPct,
                receiptsByWh.GetValueOrDefault(wh.MaKhoHang),
                exportsByWh.GetValueOrDefault(wh.MaKhoHang),
                whOutcome.TotalCustomerJourneys,
                whOutcome.SucceededCount,
                whOutcome.FailedCount,
                whOutcome.RedeliveryCount,
                whOutcome.ReturnSucceededCount + whOutcome.ReturnFailedCount,
                whOutcome.SuccessRate,
                whOutcome.FailureRate,
                whOutcome.RedeliveryRate,
                whOutcome.ReturnRate,
                trOut,
                trIn,
                discTotal,
                discPending,
                health));
        }

        var orderedWarehouses = warehouseMetrics
            .OrderByDescending(w => w.HealthStatus == "Bất thường" ? 2 : w.HealthStatus == "Cần theo dõi" ? 1 : 0)
            .ThenByDescending(w => w.CustomerJourneys)
            .ThenByDescending(w => w.UtilizationPercent)
            .ThenBy(w => w.WarehouseName)
            .ToList();

        // Shipper productivity from real journeys, shifts, and inter-warehouse transfers.
        var shippers = await db.NhanViens.AsNoTracking()
            .Where(n => n.ChucVu == RoleNames.Shipper)
            .OrderBy(n => n.HoTen)
            .ToListAsync(cancellationToken);

        var shiftsByShipper = await db.PhanCongCas.AsNoTracking()
            .Where(p => p.NgayLam >= currentFromDt && p.NgayLam < currentEndDt && p.GioVaoThucTe != null)
            .GroupBy(p => p.MaNhanVien)
            .Select(g => new { ShipperId = g.Key, Shifts = g.Count() })
            .ToDictionaryAsync(x => x.ShipperId, x => x.Shifts, cancellationToken);

        var journeysByShipper = currentScoped
            .GroupBy(j => j.ShipperId)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var shipperMetrics = new List<ShipperProductivityDto>(shippers.Count);
        foreach (var sh in shippers)
        {
            var shJourneys = journeysByShipper.GetValueOrDefault(sh.MaNhanVien) ?? [];
            var shOutcome = ComputeOutcomeSummary(shJourneys);
            var shifts = shiftsByShipper.GetValueOrDefault(sh.MaNhanVien);
            var trHandled = transfers.Count(t => t.MaShipperLienKho == sh.MaNhanVien);
            var totalAll = shJourneys.Count;
            var avgPerShift = shifts > 0 ? Math.Round((decimal)totalAll / shifts, 1) : totalAll;
            var completed = shOutcome.SucceededCount + shOutcome.FailedCount;
            var tier = totalAll == 0
                ? "Chưa phát sinh"
                : completed >= 5 && shOutcome.SuccessRate < 75m
                    ? "Cần hỗ trợ"
                    : completed >= 5 && shOutcome.SuccessRate >= 88m && avgPerShift >= 3m
                        ? "Cao"
                        : "Trung bình";

            shipperMetrics.Add(new ShipperProductivityDto(
                sh.MaNhanVien,
                sh.HoTen,
                sh.TrangThaiLamViec ?? "",
                shifts,
                totalAll,
                shOutcome.SucceededCount,
                shOutcome.FailedCount,
                shOutcome.RedeliveryCount,
                shOutcome.ReturnSucceededCount + shOutcome.ReturnFailedCount,
                trHandled,
                shOutcome.SuccessRate,
                shOutcome.FailureRate,
                avgPerShift,
                tier));
        }

        var orderedShippers = shipperMetrics
            .OrderByDescending(s => s.TotalJourneys)
            .ThenByDescending(s => s.SuccessRate)
            .ThenBy(s => s.ShipperName)
            .ToList();

        // Detect anomalies & generate explainable recommendations.
        var systemAvgFailure = currentSummary.FailureRate;
        var systemAvgSuccess = currentSummary.SuccessRate;
        var scopedWarehouses = warehouseId is null
            ? orderedWarehouses
            : orderedWarehouses.Where(w => w.WarehouseId == warehouseId).ToList();

        var anomalies = DetectAnomalies(scopedWarehouses, orderedShippers, transfers.Count(t =>
            t.TrangThai == WarehouseTransferState.AwaitingDiscrepancyResolution || t.TrangThai == WarehouseTransferState.CompletedWithLoss),
            systemAvgFailure, systemAvgSuccess);
        var recommendations = BuildRecommendations(anomalies, scopedWarehouses, orderedShippers);

        var selectedWh = warehouseId is null ? null : orderedWarehouses.FirstOrDefault(w => w.WarehouseId == warehouseId);
        var comparedWh = compareWarehouseId is null ? null : orderedWarehouses.FirstOrDefault(w => w.WarehouseId == compareWarehouseId);

        var notes = new[]
        {
            "Tỷ lệ giao thành công & thất bại tính trên các hành trình GiaoKhach đã kết thúc (Giao hàng thành công / (Thành công + Thất bại + Đã bàn giao lại kho)) trong kỳ lọc.",
            "Tỷ lệ giao lại tính bằng số hành trình GiaoKhach có LanGiao ≥ 2 chia tổng hành trình GiaoKhach trong kỳ.",
            "Tỷ lệ hoàn hàng tính bằng số hành trình HoanNguoiGui đã xử lý chia tổng hành trình giao khách và hoàn hàng trong kỳ.",
            "Năng suất Shipper tính từ HanhTrinhDonHang, PhanCongCa đã check-in (GioVaoThucTe ≠ null) và LenhChuyenKho thực tế.",
            "Phát hiện bất thường kết hợp ngưỡng vận hành (lấp đầy ≥ 90%, sai lệch chuyển kho chưa xử lý, hàng tạm giữ) và độ lệch so với trung bình toàn hệ thống."
        };

        return new OperationsAnalyticsDto(
            from,
            to,
            spanDays,
            warehouseId,
            compareWarehouseId,
            warehouses,
            currentSummary,
            comparison,
            orderedWarehouses,
            selectedWh,
            comparedWh,
            orderedShippers,
            anomalies,
            recommendations,
            notes);
    }

    internal static DeliveryOutcomeSummaryDto ComputeOutcomeSummary(IReadOnlyList<JourneyRow> journeys)
    {
        var customer = journeys.Where(j => j.TaskKind == DeliveryTaskKind.Customer).ToList();
        var returns = journeys.Where(j => j.TaskKind == DeliveryTaskKind.SenderReturn).ToList();

        var succeeded = customer.Count(j => j.State == DeliveryJourneyState.Succeeded);
        var failed = customer.Count(j => j.State == DeliveryJourneyState.Failed || j.State == DeliveryJourneyState.ReturnedToWarehouse);
        var active = customer.Count(j => DeliveryJourneyState.ActiveStates.Contains(j.State));
        var redelivery = customer.Count(j => (j.AttemptNumber ?? 1) >= 2);
        var retOk = returns.Count(j => j.State == DeliveryTaskKind.Returned);
        var retFail = returns.Count(j => j.State == DeliveryTaskKind.ReturnFailed);

        var completedCustomer = succeeded + failed;
        var totalRelevant = customer.Count + returns.Count;

        var successRate = completedCustomer > 0 ? Math.Round(succeeded * 100m / completedCustomer, 1) : 0m;
        var failureRate = completedCustomer > 0 ? Math.Round(failed * 100m / completedCustomer, 1) : 0m;
        var redeliveryRate = customer.Count > 0 ? Math.Round(redelivery * 100m / customer.Count, 1) : 0m;
        var returnRate = totalRelevant > 0 ? Math.Round((retOk + retFail) * 100m / totalRelevant, 1) : 0m;

        return new DeliveryOutcomeSummaryDto(
            customer.Count, succeeded, failed, active, redelivery, retOk, retFail,
            successRate, failureRate, redeliveryRate, returnRate);
    }

    private static IReadOnlyList<OperationalAnomalyDto> DetectAnomalies(
        IReadOnlyList<WarehousePerformanceDto> warehouses,
        IReadOnlyList<ShipperProductivityDto> shippers,
        int problematicTransfersCount,
        decimal systemAvgFailure,
        decimal systemAvgSuccess)
    {
        var list = new List<OperationalAnomalyDto>();
        var failureThreshold = Math.Max(20m, systemAvgFailure + 10m);
        var shipperSuccessFloor = Math.Max(75m, systemAvgSuccess - 10m);

        foreach (var wh in warehouses)
        {
            if (wh.UtilizationPercent >= 90m)
            {
                list.Add(new OperationalAnomalyDto(
                    wh.UtilizationPercent >= 98m ? "Cao" : "Trung bình",
                    "Kho hàng",
                    wh.WarehouseId,
                    wh.WarehouseName,
                    "Kho cận ngưỡng hoặc đầy sức chứa",
                    $"{wh.CurrentStockPackages}/{wh.Capacity} kiện ({wh.UtilizationPercent:N1}%)",
                    $"Tỷ lệ lấp đầy hiện tại đạt {wh.UtilizationPercent:N1}%, vượt ngưỡng cảnh báo 90% và có nguy cơ ùn ứ nhập kho."));
            }

            var completed = wh.SucceededJourneys + wh.FailedJourneys;
            if (completed >= 5 && wh.FailureRate >= failureThreshold)
            {
                list.Add(new OperationalAnomalyDto(
                    "Cao",
                    "Giao nhận",
                    wh.WarehouseId,
                    wh.WarehouseName,
                    "Tỷ lệ giao thất bại cao bất thường",
                    $"Thất bại {wh.FailedJourneys}/{completed} ({wh.FailureRate:N1}% vs TB hệ thống {systemAvgFailure:N1}%)",
                    $"Tỷ lệ giao thất bại vượt ngưỡng {failureThreshold:N1}%, cần kiểm tra tuyến giao, khung giờ hẹn khách hoặc chất lượng phân công."));
            }

            if (wh.CustomerJourneys >= 5 && wh.RedeliveryRate >= 15m)
            {
                list.Add(new OperationalAnomalyDto(
                    "Trung bình",
                    "Giao nhận",
                    wh.WarehouseId,
                    wh.WarehouseName,
                    "Tỷ lệ giao lại cao",
                    $"Giao lại {wh.RedeliveryJourneys}/{wh.CustomerJourneys} ({wh.RedeliveryRate:N1}%)",
                    "Nhiều đơn phải giao từ lần thứ 2 trở lên, làm tăng chi phí vận hành và giảm năng suất Shipper."));
            }

            if (wh.PendingDiscrepancyCount > 0)
            {
                list.Add(new OperationalAnomalyDto(
                    "Cao",
                    "Chuyển kho",
                    wh.WarehouseId,
                    wh.WarehouseName,
                    "Có sai lệch bàn giao liên kho chưa xử lý",
                    $"{wh.PendingDiscrepancyCount} biên bản chờ xử lý (tổng {wh.DiscrepancyCount} sai lệch)",
                    "Biên bản sai lệch đang treo sẽ chặn quy trình nhập kho đích và đóng lệnh chuyển kho."));
            }

            if (wh.HeldStockPackages > 0)
            {
                list.Add(new OperationalAnomalyDto(
                    "Trung bình",
                    "Kho hàng",
                    wh.WarehouseId,
                    wh.WarehouseName,
                    "Có hàng hóa đang bị tạm giữ tại kho",
                    $"{wh.HeldStockPackages} kiện đang tạm giữ",
                    "Hàng tạm giữ chiếm dụng sức chứa kho và chưa thể xuất giao/hoàn cho tới khi kiểm định xử lý xong."));
            }
        }

        if (problematicTransfersCount > 0)
        {
            list.Add(new OperationalAnomalyDto(
                "Cao",
                "Chuyển kho",
                "SYSTEM",
                "Quy trình chuyển kho liên tỉnh",
                "Phát sinh lệnh chuyển kho sự cố hoặc thiếu toàn bộ",
                $"{problematicTransfersCount} lệnh trong kỳ",
                "Các lệnh ở trạng thái chờ xử lý sai lệch hoặc kết thúc thiếu toàn bộ cần rà soát quy trình kiểm đếm bàn giao 3 bước."));
        }

        foreach (var sh in shippers)
        {
            var completed = sh.SucceededJourneys + sh.FailedJourneys;
            if (completed >= 5 && sh.SuccessRate < shipperSuccessFloor)
            {
                list.Add(new OperationalAnomalyDto(
                    "Trung bình",
                    "Shipper",
                    sh.ShipperId,
                    sh.ShipperName,
                    "Tỷ lệ giao thành công của Shipper thấp hơn chuẩn",
                    $"Thành công {sh.SucceededJourneys}/{completed} ({sh.SuccessRate:N1}% vs chuẩn {shipperSuccessFloor:N1}%)",
                    "Cần rà soát tuyến phụ trách, tải trọng đơn trên mỗi ca hoặc hỗ trợ xử lý các đơn khó giao."));
            }
        }

        return list
            .OrderByDescending(a => a.Severity == "Cao" ? 2 : 1)
            .ThenBy(a => a.Category)
            .ThenBy(a => a.EntityName)
            .ToList();
    }

    private static IReadOnlyList<OperationalRecommendationDto> BuildRecommendations(
        IReadOnlyList<OperationalAnomalyDto> anomalies,
        IReadOnlyList<WarehousePerformanceDto> warehouses,
        IReadOnlyList<ShipperProductivityDto> shippers)
    {
        var recs = new List<OperationalRecommendationDto>();

        var overloaded = warehouses.Where(w => w.UtilizationPercent >= 90m).Take(3).ToList();
        if (overloaded.Count > 0)
        {
            var names = string.Join(", ", overloaded.Select(w => $"{w.WarehouseName} ({w.UtilizationPercent:N1}%)"));
            recs.Add(new OperationalRecommendationDto(
                "Ưu tiên cao",
                "Điều phối kho",
                names,
                "Kích hoạt điều chuyển giảm tải sang kho còn dư sức chứa qua Module 2",
                $"Phát hiện {overloaded.Count} kho đạt ≥ 90% sức chứa, có nguy cơ từ chối nhập kho mới.",
                "Giảm áp lực tồn kho xuống dưới 80% và hạn chế ùn ứ tại kho trung tâm.",
                "DemandForecast",
                "Index"));
        }

        var pendingDisc = warehouses.Where(w => w.PendingDiscrepancyCount > 0).ToList();
        if (pendingDisc.Count > 0)
        {
            recs.Add(new OperationalRecommendationDto(
                "Ưu tiên cao",
                "Quy trình chuyển kho",
                string.Join(", ", pendingDisc.Select(w => w.WarehouseName)),
                "Xử lý ngay các biên bản sai lệch bàn giao liên kho đang chờ duyệt",
                $"Còn {pendingDisc.Sum(w => w.PendingDiscrepancyCount)} sai lệch chưa xử lý làm tắc luồng nhập kho đích.",
                "Khơi thông hàng chuyển kho và cập nhật chính xác tồn kho thực tế.",
                "Admin",
                "WarehouseTransfers"));
        }

        var heldWh = warehouses.Where(w => w.HeldStockPackages > 0).ToList();
        if (heldWh.Count > 0)
        {
            recs.Add(new OperationalRecommendationDto(
                "Trung bình",
                "Kiểm định & Tồn kho",
                string.Join(", ", heldWh.Select(w => $"{w.WarehouseName} ({w.HeldStockPackages} kiện)")),
                "Rà soát và giải phóng kiện hàng đang tạm giữ tại kho",
                $"Tổng cộng {heldWh.Sum(w => w.HeldStockPackages)} kiện đang tạm giữ chiếm dụng sức chứa.",
                "Giải phóng mặt bằng kho và rút ngắn thời gian hoàn trả/xử lý khiếu nại.",
                "Warehouse",
                "Operations"));
        }

        var highFail = warehouses.Where(w => (w.SucceededJourneys + w.FailedJourneys) >= 5 && w.FailureRate >= 15m)
            .OrderByDescending(w => w.FailureRate).Take(3).ToList();
        if (highFail.Count > 0)
        {
            recs.Add(new OperationalRecommendationDto(
                "Ưu tiên cao",
                "Tối ưu giao hàng",
                string.Join(", ", highFail.Select(w => $"{w.WarehouseName} ({w.FailureRate:N1}% thất bại)")),
                "Phân bổ lại tuyến giao và xác nhận lịch hẹn khách trước khi xuất kho",
                "Tỷ lệ giao thất bại cao kéo theo tăng số lần giao lại và chi phí hoàn người gửi.",
                "Cải thiện tỷ lệ giao thành công ngay lần đầu và giảm tỷ lệ hoàn hàng.",
                "Admin",
                "DeliveryAssignments"));
        }

        var overloadedShippers = shippers.Where(s => s.ShiftsWorked > 0 && s.AvgJourneysPerShift >= 10m).ToList();
        var underutilizedShippers = shippers.Where(s => s.WorkStatus == "Đang làm việc" && s.TotalJourneys == 0).ToList();
        if (overloadedShippers.Count > 0 && underutilizedShippers.Count > 0)
        {
            recs.Add(new OperationalRecommendationDto(
                "Trung bình",
                "Cân bằng nhân sự",
                $"{overloadedShippers.Count} Shipper tải cao / {underutilizedShippers.Count} Shipper chưa có đơn",
                "Điều chỉnh phân ca và phân công tuyến để cân bằng khối lượng giao",
                $"Một số Shipper gánh trung bình ≥ 10 hành trình/ca trong khi có {underutilizedShippers.Count} Shipper đang hoạt động chưa phát sinh đơn trong kỳ.",
                "Giảm áp lực quá tải ca làm việc và nâng cao tỷ lệ giao đúng hẹn.",
                "Admin",
                "Shifts"));
        }

        if (recs.Count == 0 && anomalies.Count == 0)
        {
            recs.Add(new OperationalRecommendationDto(
                "Trung bình",
                "Duy trì vận hành",
                "Toàn hệ thống",
                "Tiếp tục theo dõi định kỳ 7/30 ngày và duy trì nhịp phân công hiện tại",
                "Không phát hiện bất thường nghiêm trọng về sức chứa, sai lệch chuyển kho hay tỷ lệ giao thất bại trong kỳ.",
                "Giữ ổn định chất lượng giao nhận và năng suất Shipper."));
        }

        return recs;
    }

    internal sealed record JourneyRow(
        string JourneyId,
        string OrderId,
        string ShipperId,
        string TaskKind,
        string State,
        int? AttemptNumber,
        DateTime ReceivedAt,
        string? SourceExportId,
        string? WarehouseId);
}
