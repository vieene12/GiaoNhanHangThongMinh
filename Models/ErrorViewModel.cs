// ============================================================================
// ErrorViewModel.cs — ViewModel hiển thị mã truy vết lỗi (RequestId) trên trang Error.
// ============================================================================

namespace SDMS.Models
{
    public class ErrorViewModel
    {
        public string? RequestId { get; set; }

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
