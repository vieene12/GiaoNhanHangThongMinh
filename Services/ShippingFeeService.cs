// ============================================================================
// ShippingFeeService.cs — Bộ tính cước vận chuyển theo tuyến tỉnh/vùng miền và khối lượng (kg).
// ============================================================================

namespace SDMS.Services;

public static class ShippingFeeService
{
    public static string ExtractProvinceFromAddress(string address)
    {
        if (string.IsNullOrEmpty(address)) return "";
        
        var parts = address.Split(',');
        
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
        
        foreach (var part in parts.Reverse())
        {
            var province = allProvinces.FirstOrDefault(p => part.Trim().Equals(p, StringComparison.OrdinalIgnoreCase));
            if (province != null) return province;
        }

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

    public static decimal Calculate(string senderAddress, string receiverAddress, decimal weight)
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
