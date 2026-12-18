// ============================================================================
// SmartAddressParserService.cs — Phân tích chuỗi địa chỉ tiếng Việt tự do thành Tỉnh/Quận/Phường chuẩn hóa.
// ============================================================================

using System.Text.RegularExpressions;
using SDMS.Models;

namespace SDMS.Services;

// Deterministic, offline Vietnamese free-text address parser and normalizer for SDMS CreateOrder.
public static class SmartAddressParserService
{
    private sealed record ProvinceEntry(string Code, string Name, string NormalizedShort, string[] Aliases);

    private static readonly Lazy<IReadOnlyList<ProvinceEntry>> Provinces = new(BuildProvinceCatalog);

    private static readonly Regex PhoneRegex =
        new(@"(?<!\d)(?:\+?84|0)(?:3|5|7|8|9)\d{8}(?!\d)", RegexOptions.Compiled);

    private static readonly Regex WardPrefixRegex =
        new(@"^(?:phuong\s+|ph\.\s*|p\.\s*|p\s+|p(?=\d)|xa\s+|x\.\s*|x\s+|thi\s+tran\s+|tt\.\s*|tt\s+)(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex DistrictPrefixRegex =
        new(@"^(?:quan\s+|q\.\s*|q\s+|q(?=\d)|huyen\s+|h\.\s*|h\s+|thi\s+xa\s+|tx\.\s*|tx\s+|thanh\s+pho\s+|tp\.\s*|tp\s+)(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static SmartAddressParseDto Parse(string? rawInput)
    {
        var raw = (rawInput ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new SmartAddressParseDto(
                raw, null, null, null, null, null, null, string.Empty, "Thấp",
                ["Vui lòng nhập chuỗi địa chỉ người nhận để bóc tách."]);
        }

        // 1. Extract optional Vietnamese phone number if customer pasted it together.
        string? phone = null;
        var working = raw;
        var phoneMatch = PhoneRegex.Match(working);
        if (phoneMatch.Success)
        {
            phone = phoneMatch.Value.StartsWith("+84", StringComparison.Ordinal)
                ? "0" + phoneMatch.Value[3..]
                : phoneMatch.Value.StartsWith("84", StringComparison.Ordinal) && phoneMatch.Value.Length == 11
                    ? "0" + phoneMatch.Value[2..]
                    : phoneMatch.Value;
            working = (working[..phoneMatch.Index] + " " + working[(phoneMatch.Index + phoneMatch.Length)..]).Trim();
        }

        // 2. Split into comma/semicolon/dash segments.
        var segments = working
            .Split([',', ';', '|', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim().Trim('-').Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        if (segments.Count == 0)
        {
            return new SmartAddressParseDto(
                raw, null, null, null, null, null, phone, string.Empty, "Thấp",
                ["Không tìm thấy nội dung địa chỉ sau khi tách số điện thoại."]);
        }

        // 3. Match Province (search from last segment backwards; fallback to suffix inside last segment).
        ProvinceEntry? matchedProvince = null;
        var provinceSegIdx = -1;
        for (var i = segments.Count - 1; i >= 0; i--)
        {
            var found = MatchProvinceSegment(segments[i]);
            if (found is not null)
            {
                matchedProvince = found;
                provinceSegIdx = i;
                break;
            }
        }

        var remaining = new List<string>(segments);
        if (provinceSegIdx >= 0)
        {
            remaining.RemoveAt(provinceSegIdx);
        }
        else if (remaining.Count > 0)
        {
            // Try matching province at the end of a single-line unseparated address.
            var last = remaining[^1];
            var suffixMatch = MatchProvinceSuffix(last);
            if (suffixMatch.Province is not null)
            {
                matchedProvince = suffixMatch.Province;
                if (string.IsNullOrWhiteSpace(suffixMatch.Remainder))
                    remaining.RemoveAt(remaining.Count - 1);
                else
                    remaining[^1] = suffixMatch.Remainder;
            }
        }

        // 4. Match District & Ward from remaining segments (backwards).
        string? districtName = null;
        string? wardName = null;
        var detailParts = new List<string>();

        for (var i = remaining.Count - 1; i >= 0; i--)
        {
            var seg = remaining[i];
            var norm = OperationsAssistantService.NormalizeVietnamese(seg);

            if (wardName is null && TryParseWard(seg, norm, out var parsedWard))
            {
                wardName = parsedWard;
                continue;
            }
            if (districtName is null && TryParseDistrict(seg, norm, out var parsedDistrict))
            {
                districtName = parsedDistrict;
                continue;
            }
            detailParts.Insert(0, seg);
        }

        // If province matched, district still empty, and >= 2 detail segments exist, treat last detail segment as district (e.g. "Số 8 Trần Phú, Hải Châu, Đà Nẵng").
        if (matchedProvince is not null && districtName is null && detailParts.Count >= 2)
        {
            var candidate = detailParts[^1];
            if (!Regex.IsMatch(candidate, @"^\d"))
            {
                districtName = candidate;
                detailParts.RemoveAt(detailParts.Count - 1);
            }
        }
        // If ward still empty and >= 2 detail segments remain, treat last detail segment as ward.
        if (matchedProvince is not null && wardName is null && detailParts.Count >= 2)
        {
            var candidate = detailParts[^1];
            if (!Regex.IsMatch(candidate, @"^\d"))
            {
                wardName = candidate;
                detailParts.RemoveAt(detailParts.Count - 1);
            }
        }

        var detail = detailParts.Count > 0 ? string.Join(", ", detailParts) : null;

        var warnings = new List<string>();
        if (matchedProvince is null)
            warnings.Add("Chưa nhận diện được Tỉnh/Thành phố. Vui lòng chọn Tỉnh/Thành phố thủ công.");
        if (string.IsNullOrWhiteSpace(wardName))
            warnings.Add("Chưa nhận diện rõ Phường/Xã; vui lòng kiểm tra lại dropdown Xã/Phường.");
        if (string.IsNullOrWhiteSpace(detail))
            warnings.Add("Chưa có số nhà / tên đường chi tiết; vui lòng bổ sung vào ô Địa chỉ chi tiết.");

        var confidence = matchedProvince is not null && !string.IsNullOrWhiteSpace(detail) && (!string.IsNullOrWhiteSpace(wardName) || !string.IsNullOrWhiteSpace(districtName))
            ? "Cao"
            : matchedProvince is not null
                ? "Trung bình"
                : "Thấp";

        var normalizedParts = new[] { detail, wardName, districtName, matchedProvince?.Name }
            .Where(x => !string.IsNullOrWhiteSpace(x));
        var normalizedFull = string.Join(", ", normalizedParts);

        return new SmartAddressParseDto(
            raw,
            detail,
            wardName,
            districtName,
            matchedProvince?.Code,
            matchedProvince?.Name,
            phone,
            normalizedFull,
            confidence,
            warnings);
    }

    private static bool TryParseWard(string original, string normalized, out string formatted)
    {
        formatted = string.Empty;
        var m = WardPrefixRegex.Match(normalized);
        if (!m.Success) return false;
        var body = m.Groups[1].Value.Trim();
        if (string.IsNullOrWhiteSpace(body)) return false;

        var prefix = normalized.StartsWith("x", StringComparison.Ordinal) ? "Xã"
            : normalized.StartsWith("tt", StringComparison.Ordinal) || normalized.StartsWith("thi tran", StringComparison.Ordinal) ? "Thị trấn"
            : "Phường";

        var cleanOriginal = StripPrefixPreserveAccents(original, @"^(?:phường\s+|phuong\s+|ph\.\s*|p\.\s*|p\s+|p(?=\d)|xã\s+|xa\s+|x\.\s*|x\s+|thị\s+trấn\s+|thi\s+tran\s+|tt\.\s*|tt\s+)");
        formatted = $"{prefix} {(string.IsNullOrWhiteSpace(cleanOriginal) ? body : cleanOriginal)}".Trim();
        return true;
    }

    private static bool TryParseDistrict(string original, string normalized, out string formatted)
    {
        formatted = string.Empty;
        var m = DistrictPrefixRegex.Match(normalized);
        if (!m.Success) return false;
        var body = m.Groups[1].Value.Trim();
        if (string.IsNullOrWhiteSpace(body)) return false;

        var prefix = normalized.StartsWith("h", StringComparison.Ordinal) ? "Huyện"
            : normalized.StartsWith("tx", StringComparison.Ordinal) || normalized.StartsWith("thi xa", StringComparison.Ordinal) ? "Thị xã"
            : normalized.StartsWith("tp", StringComparison.Ordinal) || normalized.StartsWith("thanh pho", StringComparison.Ordinal) ? "Thành phố"
            : "Quận";

        var cleanOriginal = StripPrefixPreserveAccents(original, @"^(?:quận\s+|quan\s+|q\.\s*|q\s+|q(?=\d)|huyện\s+|huyen\s+|h\.\s*|h\s+|thị\s+xã\s+|thi\s+xa\s+|tx\.\s*|tx\s+|thành\s+phố\s+|thanh\s+pho\s+|tp\.\s*|tp\s+)");
        formatted = $"{prefix} {(string.IsNullOrWhiteSpace(cleanOriginal) ? body : cleanOriginal)}".Trim();
        return true;
    }

    private static string StripPrefixPreserveAccents(string input, string pattern) =>
        Regex.Replace(input.Trim(), pattern, "", RegexOptions.IgnoreCase).Trim();

    private static ProvinceEntry? MatchProvinceSegment(string segment)
    {
        var norm = OperationsAssistantService.NormalizeVietnamese(segment)
            .Replace(".", " ")
            .Replace("-", " ");
        norm = Regex.Replace(norm, @"\s+", " ").Trim();
        var withoutPrefix = Regex.Replace(norm, @"^(?:tinh|thanh pho|tp)\s+", "").Trim();

        foreach (var p in Provinces.Value)
        {
            if (norm == p.NormalizedShort || withoutPrefix == p.NormalizedShort)
                return p;
            if (p.Aliases.Any(a => norm == a || withoutPrefix == a))
                return p;
        }
        return null;
    }

    private static (ProvinceEntry? Province, string Remainder) MatchProvinceSuffix(string text)
    {
        var norm = OperationsAssistantService.NormalizeVietnamese(text).Replace(".", " ");
        norm = Regex.Replace(norm, @"\s+", " ").Trim();
        foreach (var p in Provinces.Value.OrderByDescending(x => x.NormalizedShort.Length))
        {
            foreach (var alias in new[] { p.NormalizedShort }.Concat(p.Aliases).OrderByDescending(x => x.Length))
            {
                if (alias.Length >= 4 && norm.EndsWith(" " + alias, StringComparison.Ordinal))
                {
                    var cut = text.Length - Math.Min(text.Length, alias.Length + 4);
                    var rem = cut > 0 ? text[..cut].Trim().TrimEnd(',', '-', ' ') : "";
                    return (p, rem);
                }
            }
        }
        return (null, text);
    }

    private static IReadOnlyList<ProvinceEntry> BuildProvinceCatalog()
    {
        var extraAliases = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["ho chi minh"] = ["hcm", "tp hcm", "tphcm", "sai gon", "saigon", "sg"],
            ["ha noi"] = ["hn", "tp hn", "tphn"],
            ["da nang"] = ["dn", "tp dn"],
            ["hai phong"] = ["hp", "tp hp"],
            ["can tho"] = ["ct", "tp ct"],
            ["thua thien hue"] = ["hue", "tt hue"],
            ["ba ria vung tau"] = ["brvt", "vung tau", "ba ria"],
            ["dak lak"] = ["daklak", "dac lac"],
            ["dak nong"] = ["daknong", "dac nong"]
        };

        var result = new List<ProvinceEntry>();
        foreach (var addr in DemoDataSeeder.Addresses())
        {
            var shortNorm = OperationsAssistantService.NormalizeVietnamese(addr.ProvinceName)
                .Replace("thanh pho ", "")
                .Replace("tinh ", "")
                .Replace("-", " ");
            shortNorm = Regex.Replace(shortNorm, @"\s+", " ").Trim();
            var aliases = extraAliases.TryGetValue(shortNorm, out var extra) ? extra : [];
            // Normalize code to match provinces.open-api.vn integer code string (e.g. "01" -> "1" and keep "01" fallback).
            var cleanCode = int.TryParse(addr.ProvinceCode, out var num) ? num.ToString() : addr.ProvinceCode;
            result.Add(new ProvinceEntry(cleanCode, addr.ProvinceName, shortNorm, aliases));
        }
        return result;
    }
}
