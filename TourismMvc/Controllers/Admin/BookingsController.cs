using Microsoft.AspNetCore.Mvc;
using TourismMvc.Models.ViewModels;
using TourismMvc.Services;

namespace TourismMvc.Controllers.Admin;

[Route("admin/bookings"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class BookingsController(IAdminBookingService bookings) : AdminControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] AdminBookingFilter filter)
    {
        if (filter.FromDate > filter.ToDate) ModelState.AddModelError("ToDate", "Ngày kết thúc phải từ ngày bắt đầu trở đi.");
        return View("~/Views/Admin/Bookings/Index.cshtml", await bookings.SearchAsync(filter));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, string? returnUrl)
    {
        var vm = await bookings.GetDetailsAsync(id);
        if (vm == null) return Missing();
        vm.ReturnUrl = SafeReturnUrl(returnUrl);
        return View("~/Views/Admin/Bookings/Details.cshtml", vm);
    }

    [HttpGet("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, string? returnUrl)
    {
        var vm = await bookings.GetDetailsAsync(id);
        if (vm == null) return Missing();
        vm.ReturnUrl = SafeReturnUrl(returnUrl);
        return View("~/Views/Admin/Bookings/Action.cshtml", new AdminBookingActionViewModel { Details = vm });
    }

    [HttpPost("{id:int}/cancel"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, AdminBookingActionInput input)
    {
        if (!ModelState.IsValid || !input.ExpectedStatus.HasValue)
        {
            TempData["Error"] = "Thông tin xác nhận chưa hợp lệ. Vui lòng mở lại booking và thử lại.";
            return Redirect(SafeReturnUrl(input.ReturnUrl));
        }
        var result = await bookings.CancelAsync(id, input.ExpectedStatus.Value);
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return Redirect(SafeReturnUrl(input.ReturnUrl));
    }

    private string SafeReturnUrl(string? url) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url)
        && (url.Split('?', '#')[0].Equals("/admin/bookings", StringComparison.OrdinalIgnoreCase) || url.StartsWith("/admin/bookings/", StringComparison.OrdinalIgnoreCase))
        ? url : "/admin/bookings";

    private IActionResult Missing()
    {
        TempData["Error"] = "Không tìm thấy booking. Đơn có thể đã được thay đổi hoặc xóa.";
        return RedirectToAction(nameof(Index));
    }
}
