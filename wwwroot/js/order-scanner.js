// ============================================================================
// order-scanner.js — Modal quét mã vạch / QR đơn hàng dùng chung trên toàn hệ thống
// (hỗ trợ quét trực tiếp bằng Camera, tải ảnh chứa mã vạch hoặc nhập tay / máy quét USB).
// ============================================================================

(function () {
    "use strict";

    const LIB_URL = "https://unpkg.com/html5-qrcode@2.3.8/html5-qrcode.min.js";
    let libPromise = null;
    let html5Qr = null;
    let activeConfig = null;
    let decoding = false;
    let lastTriggerEl = null;

    function loadLib() {
        if (typeof window.Html5Qrcode !== "undefined") return Promise.resolve();
        if (libPromise) return libPromise;
        libPromise = new Promise((resolve, reject) => {
            const s = document.createElement("script");
            s.src = LIB_URL;
            s.onload = () => resolve();
            s.onerror = () => {
                libPromise = null;
                reject(new Error("Không thể tải thư viện quét mã."));
            };
            document.head.appendChild(s);
        });
        return libPromise;
    }

    function ensureModal() {
        let overlay = document.getElementById("sd-global-scanner-modal");
        if (overlay) return overlay;

        overlay = document.createElement("div");
        overlay.id = "sd-global-scanner-modal";
        overlay.className = "sd-scan-overlay no-print";
        overlay.hidden = true;
        overlay.innerHTML = `
            <div class="sd-scan-dialog" role="dialog" aria-modal="true" aria-labelledby="sd-scan-title">
                <div class="sd-scan-head">
                    <div class="sd-scan-title-wrap">
                        <i class="fas fa-qrcode" aria-hidden="true"></i>
                        <h3 id="sd-scan-title">Quét mã vận đơn</h3>
                    </div>
                    <button type="button" class="sd-scan-close" data-scan-close aria-label="Đóng trình quét mã">
                        <i class="fas fa-xmark" aria-hidden="true"></i>
                    </button>
                </div>
                <div class="sd-scan-body">
                    <div id="sd-global-qr-reader" class="sd-scan-viewport"></div>
                    <div id="sd-scan-status" class="sd-scan-status" aria-live="polite">Đang khởi động camera...</div>
                    <div class="sd-scan-tools">
                        <label class="sd-btn sd-btn-outline sd-btn-sm sd-scan-file-btn">
                            <i class="fas fa-image" aria-hidden="true"></i> Quét từ ảnh nhãn
                            <input type="file" id="sd-scan-file-input" accept="image/*" hidden />
                        </label>
                        <form id="sd-scan-manual-form" class="sd-scan-manual">
                            <input type="text" id="sd-scan-manual-input" class="form-control form-control-sm sd-mono" maxlength="32" placeholder="Hoặc nhập/quét USB mã đơn..." aria-label="Nhập mã đơn thủ công" />
                            <button type="submit" class="sd-btn sd-btn-primary sd-btn-sm">Áp dụng</button>
                        </form>
                    </div>
                </div>
            </div>`;
        document.body.appendChild(overlay);

        overlay.querySelector("[data-scan-close]").addEventListener("click", closeScanner);
        overlay.addEventListener("click", e => {
            if (e.target === overlay) closeScanner();
        });
        document.addEventListener("keydown", e => {
            if (e.key === "Escape" && !overlay.hidden) closeScanner();
        });

        const fileInput = overlay.querySelector("#sd-scan-file-input");
        fileInput.addEventListener("change", async () => {
            const file = fileInput.files && fileInput.files[0];
            if (!file) return;
            setStatus("Đang đọc mã từ hình ảnh...");
            try {
                await stopCamera();
                await loadLib();
                const reader = new window.Html5Qrcode("sd-global-qr-reader");
                const decoded = await reader.scanFile(file, true);
                reader.clear();
                handleDecoded(decoded);
            } catch {
                setStatus("Không nhận diện được mã vạch/QR trong ảnh. Vui lòng thử ảnh rõ nét hơn hoặc nhập tay.", true);
            } finally {
                fileInput.value = "";
            }
        });

        const manualForm = overlay.querySelector("#sd-scan-manual-form");
        manualForm.addEventListener("submit", e => {
            e.preventDefault();
            const val = (overlay.querySelector("#sd-scan-manual-input").value || "").trim();
            if (val) handleDecoded(val);
        });

        return overlay;
    }

    function setStatus(text, isWarn) {
        const el = document.getElementById("sd-scan-status");
        if (!el) return;
        el.textContent = text;
        el.classList.toggle("sd-scan-status-warn", !!isWarn);
    }

    async function stopCamera() {
        if (!html5Qr) return;
        const inst = html5Qr;
        html5Qr = null;
        try {
            if (inst.isScanning) await inst.stop();
        } catch { }
        try { inst.clear(); } catch { }
    }

    async function closeScanner(restoreFocus = true) {
        await stopCamera();
        const overlay = document.getElementById("sd-global-scanner-modal");
        if (overlay) overlay.hidden = true;
        activeConfig = null;
        decoding = false;
        if (restoreFocus && lastTriggerEl && typeof lastTriggerEl.focus === "function") {
            lastTriggerEl.focus();
        }
        lastTriggerEl = null;
    }

    function handleDecoded(rawCode) {
        if (decoding) return;
        const code = String(rawCode || "").trim();
        if (!code || !activeConfig) return;
        decoding = true;
        const cfg = activeConfig;
        closeScanner(false);

        const target = typeof cfg.target === "string"
            ? document.querySelector(cfg.target)
            : cfg.target;
        if (!target) return;

        target.value = code;
        target.dispatchEvent(new Event("input", { bubbles: true }));
        target.dispatchEvent(new Event("change", { bubbles: true }));
        target.focus();

        if (typeof window.sdShowToast === "function") {
            window.sdShowToast("success", `Đã quét mã vận đơn: ${code}`);
        }

        if (cfg.clickSelector) {
            const btn = document.querySelector(cfg.clickSelector);
            if (btn) btn.click();
        } else if (cfg.autoSubmit && target.form) {
            target.form.submit();
        }
    }

    async function openScanner(config) {
        lastTriggerEl = document.activeElement;
        activeConfig = config;
        decoding = false;
        const overlay = ensureModal();
        overlay.hidden = false;
        const manualInp = overlay.querySelector("#sd-scan-manual-input");
        if (manualInp) manualInp.value = "";
        setStatus("Đang khởi động camera...");

        try {
            await loadLib();
            await stopCamera();
            html5Qr = new window.Html5Qrcode("sd-global-qr-reader");
            await html5Qr.start(
                { facingMode: "environment" },
                { fps: 10, qrbox: { width: 240, height: 150 } },
                decodedText => handleDecoded(decodedText),
                () => { }
            );
            setStatus("Đưa mã vạch hoặc mã QR đơn hàng vào khung hình...");
        } catch {
            setStatus("Không truy cập được camera (chưa cấp quyền hoặc thiết bị không có camera). Bạn có thể chọn ảnh nhãn hoặc nhập mã bên dưới.", true);
            if (manualInp) manualInp.focus();
        }
    }

    window.sdOpenOrderScanner = openScanner;

    document.addEventListener("click", e => {
        const btn = e.target.closest("[data-scan-target]");
        if (!btn) return;
        e.preventDefault();
        openScanner({
            target: btn.getAttribute("data-scan-target"),
            autoSubmit: btn.getAttribute("data-scan-submit") === "1",
            clickSelector: btn.getAttribute("data-scan-click") || null
        });
    });
})();
