// ============================================================================
// site.js — Tiện ích giao diện toàn cục cho SmartDelivery:
// - Đóng/mở sidebar desktop & mobile, lưu trạng thái accordion nhóm menu.
// - Hệ thống thông báo Toast (window.sdShowToast), chống XSS (window.escapeHtml).
// - Khởi tạo widget Chatbox Trợ lý AI nổi toàn cục (ẩn trên trang Tạo đơn & In nhãn).
// ============================================================================

/* ==========================================================================
   ✨ PREMIUM ACTIONS & CALCULATORS BY ANTIGRAVITY (2026)
   ========================================================================== */

window.escapeHtml = function(value) {
    const entities = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
    return String(value ?? '').replace(/[&<>"']/g, character => entities[character]);
};

// --- GLOBAL TOAST NOTIFICATION HELPER ---
window.sdShowToast = function(type, message, durationMs) {
    if (!message || typeof document === 'undefined' || !document.body) return;
    let stack = document.getElementById('sd-toast-stack');
    if (!stack) {
        stack = document.createElement('div');
        stack.id = 'sd-toast-stack';
        stack.className = 'sd-toast-stack no-print';
        stack.setAttribute('aria-live', 'polite');
        document.body.appendChild(stack);
    }

    const kind = ['success', 'error', 'warning', 'info'].includes(type) ? type : 'info';
    const iconMap = {
        success: 'fa-circle-check',
        error: 'fa-circle-exclamation',
        warning: 'fa-triangle-exclamation',
        info: 'fa-circle-info'
    };

    const toast = document.createElement('div');
    toast.className = `sd-toast sd-toast-${kind}`;
    toast.setAttribute('role', kind === 'error' ? 'alert' : 'status');

    const icon = document.createElement('i');
    icon.className = `fas ${iconMap[kind]} sd-toast-icon`;
    icon.setAttribute('aria-hidden', 'true');

    const body = document.createElement('span');
    body.className = 'sd-toast-msg';
    body.textContent = String(message);

    const closeBtn = document.createElement('button');
    closeBtn.type = 'button';
    closeBtn.className = 'sd-toast-close';
    closeBtn.setAttribute('aria-label', 'Đóng thông báo');
    closeBtn.innerHTML = '<i class="fas fa-xmark" aria-hidden="true"></i>';

    const dismiss = () => {
        if (toast.dataset.closing) return;
        toast.dataset.closing = '1';
        toast.classList.add('sd-toast-leaving');
        setTimeout(() => toast.remove(), 220);
    };
    closeBtn.addEventListener('click', dismiss);

    toast.appendChild(icon);
    toast.appendChild(body);
    toast.appendChild(closeBtn);
    stack.appendChild(toast);

    const ttl = typeof durationMs === 'number' ? durationMs : (kind === 'error' ? 6500 : 4500);
    if (ttl > 0) setTimeout(dismiss, ttl);
};

// --- 1. GLOBAL HELPER FUNCTIONS FOR SHIPPING FEE CALCULATION ---
window.getProvinceRegion = function(province) {
    if (!province) return "South";
    province = province.trim().toLowerCase();
    
    const northProvinces = [
        "hà nội", "hải phòng", "hải dương", "hưng yên", "bắc ninh", "hà nam", "nam định", "ninh bình",
        "thái bình", "vĩnh phúc", "vĩnh phước", "hòa bình", "thái nguyên", "lạng sơn", "quảng ninh", 
        "bắc giang", "phú thọ", "hà giang", "cao bằng", "bắc kạn", "bắc cạn", "tuyên quang", "lào cai", 
        "yên bái", "điện biên", "lai châu", "sơn la", "thanh hóa", "nghệ an", "hà tĩnh"
    ];
    
    const centralProvinces = [
        "quảng bình", "quảng trị", "thừa thiên huế", "thừa thiên-huế", "đà nẵng", "quảng nam", "quảng ngãi", 
        "kon tum", "gia lai", "khánh hòa", "phú yên", "bình định"
    ];
    
    const southProvinces = [
        "bình thuận", "ninh thuận", "đắk lắk", "đak lak", "dak lak", "lâm đồng", "đắk nông", "đak nông", "dak nong",
        "bình dương", "bình phước", "bến tre", "đồng nai", "long an", "tiền giang", "tây ninh", 
        "bà rịa - vũng tàu", "bà rịa-vũng tàu", "tp. hồ chí minh", "tp. hcm", "hồ chí minh", "trà vinh", 
        "vĩnh long", "an giang", "bạc liêu", "cà mau", "cần thơ", "đồng tháp", "hậu giang", "kiên giang", "sóc trăng"
    ];

    if (northProvinces.includes(province)) return "North";
    if (centralProvinces.includes(province)) return "Central";
    if (southProvinces.includes(province)) return "South";

    // Fallback checks
    if (province.includes("hồ chí minh") || province.includes("hcm")) return "South";
    if (province.includes("hà nội") || province.includes("phòng") || province.includes("ninh")) return "North";
    if (province.includes("huế") || province.includes("đà nẵng")) return "Central";

    return "South"; // default fallback
};

window.getRouteType = function(senderProv, receiverProv) {
    const r1 = window.getProvinceRegion(senderProv);
    const r2 = window.getProvinceRegion(receiverProv);
    
    if (r1 === r2) return "Nội miền";
    if ((r1 === "North" && r2 === "South") || (r1 === "South" && r2 === "North")) return "Liên miền";
    return "Cận miền";
};

window.calculateViettelPostFee = function(weight, routeType) {
    if (weight <= 2.0) {
        let price = 30000;
        if (weight <= 0.1) price = 8000;
        else if (weight <= 0.25) price = 9600;
        else if (weight <= 0.5) price = 13200;
        else if (weight <= 1.0) price = 16800;
        else if (weight <= 1.5) price = 25500;
        
        return {
            baseFee: price,
            surcharge: 0,
            totalFee: price
        };
    } else {
        const basePriceAt2kg = 30000;
        let rate3to100 = 2800;
        let rate101plus = 1300;
        
        if (routeType === "Cận miền") {
            rate3to100 = 3900;
            rate101plus = 2000;
        } else if (routeType === "Liên miền") {
            rate3to100 = 5000;
            rate101plus = 3200;
        }
        
        let surcharge = 0;
        if (weight <= 100.0) {
            surcharge = Math.ceil(weight - 2.0) * rate3to100;
        } else {
            surcharge = (98 * rate3to100) + Math.ceil(weight - 100.0) * rate101plus;
        }
        
        return {
            baseFee: basePriceAt2kg,
            surcharge: surcharge,
            totalFee: basePriceAt2kg + surcharge
        };
    }
};

document.addEventListener('DOMContentLoaded', function () {
    // --- 2. DYNAMIC HOMEPAGE ESTIMATOR (COUNT-UP) ---
    const homeSenderProv = document.getElementById('home-sender-prov');
    const homeReceiverProv = document.getElementById('home-receiver-prov');
    const homeWeightSlider = document.getElementById('home-weight-slider');
    const homeWeightNum = document.getElementById('home-weight-num');
    const homeWeightVal = document.getElementById('home-weight-val');
    const btnCalculate = document.getElementById('btn-home-calculate');
    
    const resultPrice = document.getElementById('home-result-price');
    const basePriceDisp = document.getElementById('home-base-price');
    const overweightPriceDisp = document.getElementById('home-overweight-price');
    const routeTypeDisp = document.getElementById('home-route-type');
    const resultWeightDisp = document.getElementById('home-result-weight');

    let currentPriceValue = 0;

    // Sync Slider and Number Input
    if (homeWeightSlider && homeWeightNum) {
        homeWeightSlider.addEventListener('input', function () {
            homeWeightNum.value = parseFloat(this.value);
            if (homeWeightVal) {
                homeWeightVal.innerText = parseFloat(this.value).toFixed(2);
            }
        });

        homeWeightNum.addEventListener('input', function () {
            let val = parseFloat(this.value);
            if (isNaN(val) || val <= 0) val = 0.01;
            homeWeightSlider.value = val;
            if (homeWeightVal) {
                homeWeightVal.innerText = val.toFixed(2);
            }
        });
    }

    // Count Up Animator Helper for Premium feel
    function animateCount(element, start, end, duration) {
        if (!element) return;
        if (start === end) {
            element.innerText = new Intl.NumberFormat('vi-VN').format(end);
            return;
        }
        let startTimestamp = null;
        const step = (timestamp) => {
            if (!startTimestamp) startTimestamp = timestamp;
            const progress = Math.min((timestamp - startTimestamp) / duration, 1);
            const currentValue = Math.floor(progress * (end - start) + start);
            element.innerText = new Intl.NumberFormat('vi-VN').format(currentValue);
            if (progress < 1) {
                window.requestAnimationFrame(step);
            } else {
                element.innerText = new Intl.NumberFormat('vi-VN').format(end);
            }
        };
        window.requestAnimationFrame(step);
    }

    function calculateHomeFee() {
        if (!homeWeightNum || !homeSenderProv || !homeReceiverProv) return;
        const weight = parseFloat(homeWeightNum.value) || 0.1;
        const sender = homeSenderProv.value;
        const receiver = homeReceiverProv.value;

        const routeType = window.getRouteType(sender, receiver);
        const feeObj = window.calculateViettelPostFee(weight, routeType);

        // Update displays
        if (routeTypeDisp) routeTypeDisp.innerText = routeType;
        if (resultWeightDisp) resultWeightDisp.innerText = weight.toFixed(2) + ' kg';

        // Animate total price count up
        animateCount(resultPrice, currentPriceValue, feeObj.totalFee, 250);
        currentPriceValue = feeObj.totalFee;

        // Standard labels
        const formatter = new Intl.NumberFormat('vi-VN');
        if (basePriceDisp) basePriceDisp.innerText = formatter.format(feeObj.baseFee) + 'đ';
        if (overweightPriceDisp) overweightPriceDisp.innerText = formatter.format(feeObj.surcharge) + 'đ';
    }

    // Calculate when clicking "Tính cước"
    if (btnCalculate) {
        btnCalculate.addEventListener('click', function (e) {
            e.preventDefault();
            calculateHomeFee();
        });
    }

    // Also calculate automatically on input changes for instant feedback
    [homeSenderProv, homeReceiverProv].forEach(elem => {
        if (elem) {
            elem.addEventListener('change', calculateHomeFee);
        }
    });

    if (homeWeightSlider) {
        homeWeightSlider.addEventListener('change', calculateHomeFee);
    }
    if (homeWeightNum) {
        homeWeightNum.addEventListener('change', calculateHomeFee);
    }

    // Initial estimation run
    if (homeWeightNum) {
        calculateHomeFee();
    }

    // --- 3. DYNAMIC INTERACTIVE SHIPMENT TRACKER ---
    const searchBtn = document.getElementById('btn-track');
    const searchInput = document.getElementById('input-track');
    const resultContainer = document.getElementById('tracking-result-container');

    if (searchBtn && searchInput) {
        searchBtn.addEventListener('click', function (e) {
            e.preventDefault();
            triggerTracking();
        });

        // Also trigger on enter key
        searchInput.addEventListener('keypress', function (e) {
            if (e.key === 'Enter') {
                e.preventDefault();
                triggerTracking();
            }
        });
    }

    function triggerTracking() {
        const trackingCode = searchInput.value.trim().toUpperCase();
        if (!trackingCode) {
            if (typeof Swal !== 'undefined') {
                Swal.fire({
                    icon: 'warning',
                    title: 'Nhập thông tin',
                    text: 'Vui lòng nhập mã vận đơn để thực hiện tra cứu.',
                    confirmButtonColor: '#2563eb'
                });
            } else {
                alert('Vui lòng nhập mã vận đơn để thực hiện tra cứu.');
            }
            return;
        }

        // Fetch tracking status from server database
        fetch(`/Home/GetTrackingStatus?id=${encodeURIComponent(trackingCode)}`)
            .then(response => response.json())
            .then(data => {
                if (!data.success) {
                    if (typeof Swal !== 'undefined') {
                        Swal.fire({
                            icon: 'error',
                            title: 'Không tìm thấy đơn hàng',
                            text: data.message || 'Mã vận đơn không tồn tại trên hệ thống.',
                            confirmButtonColor: '#2563eb'
                        });
                    } else {
                        alert(data.message || 'Mã vận đơn không tồn tại trên hệ thống.');
                    }
                    resultContainer.style.display = 'none';
                    return;
                }

                // Display shipping card container
                resultContainer.style.display = 'block';
                resultContainer.scrollIntoView({ behavior: 'smooth', block: 'nearest' });

                // Update code display
                const codeDisplay = document.getElementById('track-code-disp');
                if (codeDisplay) codeDisplay.innerText = data.maDonHang;

                // Update status badge
                const badgeElement = document.getElementById('track-status-badge');
                let badgeClass = "badge-info";
                let badgeIcon = "fa-circle-notch fa-spin";
                let friendlyStatus = data.trangThai;
                
                if (data.trangThai === "Đã giao" || data.trangThai === "Giao thành công") {
                    badgeClass = "badge-success";
                    badgeIcon = "fa-check-circle";
                    friendlyStatus = "Giao hàng thành công";
                } else if (data.trangThai === "Giao thất bại" || data.trangThai === "Giao hàng thất bại") {
                    badgeClass = "badge-danger";
                    badgeIcon = "fa-times-circle";
                    friendlyStatus = "Giao hàng thất bại";
                } else if (data.trangThai === "Mới tạo") {
                    badgeClass = "badge-warning";
                    badgeIcon = "fa-spinner";
                    friendlyStatus = "Đã tiếp nhận";
                } else if (data.trangThai === "Đã phân công" || data.trangThai === "Đang giao" || data.trangThai === "Đang đi giao") {
                    badgeClass = "badge-info";
                    badgeIcon = "fa-truck-fast";
                    friendlyStatus = "Đang vận chuyển";
                }

                if (badgeElement) {
                    badgeElement.className = `badge ${badgeClass}`;
                    badgeElement.innerHTML = `<i class="fas ${badgeIcon}"></i> ${window.escapeHtml(friendlyStatus)}`;
                }

                // Render steps
                const timelineContainer = document.querySelector('.stepper-timeline');
                if (timelineContainer) {
                    // We need to render steps dynamically based on the returned data
                    const progressLine = timelineContainer.querySelector('.stepper-progress-line');
                    timelineContainer.innerHTML = '';
                    if (progressLine) timelineContainer.appendChild(progressLine);

                    let completedCount = 0;
                    data.steps.forEach((step, idx) => {
                        if (step.completed) completedCount++;

                        const stepItem = document.createElement('div');
                        stepItem.className = 'step-item';
                        if (step.completed) {
                            stepItem.classList.add('completed');
                        }
                        
                        stepItem.innerHTML = `
                            <div class="step-marker"></div>
                            <span class="step-title">${window.escapeHtml(step.title)}</span>
                            <span class="step-desc">${window.escapeHtml(step.desc)}</span>
                            <span class="step-time">${window.escapeHtml(step.time)}</span>
                        `;
                        timelineContainer.appendChild(stepItem);
                    });

                    // Set progress line and truck position
                    let progressPercent = 0;
                    if (completedCount === 1) progressPercent = 0;
                    else if (completedCount === 2) progressPercent = 33;
                    else if (completedCount === 3) progressPercent = 66;
                    else if (completedCount === 4) progressPercent = 100;

                    const progressBar = document.querySelector('.stepper-progress-line');
                    const truckProgressBar = document.querySelector('.truck-line-progress');
                    const truckIcon = document.querySelector('.truck-icon-anim');

                    if (progressBar) progressBar.style.height = '0%';
                    if (truckProgressBar) truckProgressBar.style.width = '0%';
                    if (truckIcon) truckIcon.style.left = '0%';

                    setTimeout(() => {
                        if (progressBar) progressBar.style.height = `${progressPercent}%`;
                        if (truckProgressBar) truckProgressBar.style.width = `${progressPercent}%`;
                        if (truckIcon) truckIcon.style.left = `${progressPercent}%`;

                        // Add pulse ripple to the active step
                        const stepItems = timelineContainer.querySelectorAll('.step-item');
                        const activeIndex = completedCount - 1;
                        if (activeIndex >= 0 && activeIndex < stepItems.length) {
                            stepItems[activeIndex].classList.add('active');
                            const marker = stepItems[activeIndex].querySelector('.step-marker');
                            if (marker) {
                                const pulseDiv = document.createElement('div');
                                pulseDiv.className = 'step-marker-pulse';
                                marker.appendChild(pulseDiv);
                            }
                        }
                    }, 150);
                }
            })
            .catch(err => {
                console.error(err);
                alert('Có lỗi xảy ra khi thực hiện tra cứu mã vận đơn.');
            });
    }
});
