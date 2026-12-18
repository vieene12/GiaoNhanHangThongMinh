// ============================================================================
// SmartEtaDto.cs — DTO kết quả dự báo thời gian giao hàng dự kiến (ETA).
// ============================================================================

namespace SDMS.Models;

public sealed record SmartEtaDto(
    string OrderId,
    string Label,
    DateOnly? EarliestDate,
    DateOnly? LatestDate,
    bool IsTerminal,
    bool IsPaused,
    bool HasHighWarehouseLoad,
    int SampleSize,
    string Basis);
