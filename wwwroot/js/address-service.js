// ============================================================================
// address-service.js — Dịch vụ tải và chuẩn hóa danh mục Tỉnh/Quận/Phường Việt Nam
// hỗ trợ cả 2 chế độ địa chỉ: 2 cấp hiện hành (Tỉnh-Phường/Xã) và 3 cấp cũ (Tỉnh-Quận-Phường).
// ============================================================================

/**
 * Address Service
 * Handles data fetching from Vietnam Administrative Units API
 */

const AddressService = {
    LEGACY_API_BASE: 'https://provinces.open-api.vn/api',
    CURRENT_API_BASE: 'https://provinces.open-api.vn/api',

    async fetchWithCatch(url) {
        try {
            const response = await fetch(url);
            if (!response.ok) throw new Error(`HTTP error! status: ${response.status}`);
            return await response.json();
        } catch (error) {
            console.error('API Error:', error);
            alert('Không thể tải dữ liệu địa chỉ. Vui lòng thử lại sau.');
            return null;
        }
    },

    // --- LEGACY (3-Level) ---
    async getLegacyProvinces() {
        return await this.fetchWithCatch(`${this.LEGACY_API_BASE}/p/`);
    },

    async getLegacyDistricts(provinceCode) {
        if (!provinceCode) return [];
        const data = await this.fetchWithCatch(`${this.LEGACY_API_BASE}/p/${provinceCode}?depth=2`);
        return data && data.districts ? data.districts : [];
    },

    async getLegacyWards(districtCode) {
        if (!districtCode) return [];
        const data = await this.fetchWithCatch(`${this.LEGACY_API_BASE}/d/${districtCode}?depth=2`);
        return data && data.wards ? data.wards : [];
    },

    // --- CURRENT (2-Level: Province -> Ward directly) ---
    async getCurrentProvinces() {
        return await this.fetchWithCatch(`${this.CURRENT_API_BASE}/p/`);
    },

    async getCurrentWards(provinceCode) {
        if (!provinceCode) return [];
        const data = await this.fetchWithCatch(`${this.CURRENT_API_BASE}/p/${provinceCode}?depth=3`);
        if (!data || !data.districts) return [];
        
        let allWards = [];
        data.districts.forEach(district => {
            if (district.wards) {
                const decoratedWards = district.wards.map(w => ({
                    code: w.code,
                    name: `${w.name} - ${district.name}`,
                    parent_code: provinceCode
                }));
                allWards = allWards.concat(decoratedWards);
            }
        });
        return allWards.sort((a, b) => a.name.localeCompare(b.name));
    }
};

window.AddressService = AddressService;
