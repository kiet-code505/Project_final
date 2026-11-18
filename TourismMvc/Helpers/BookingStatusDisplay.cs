using TourismMvc.Models.Entities;

namespace TourismMvc.Helpers;

public static class BookingStatusDisplay
{
    public static string Label(this BookingStatus status) => status == BookingStatus.CANCELLED ? "Đã hủy" : "Đã xác nhận";
    public static string CssClass(this BookingStatus status) => status == BookingStatus.CANCELLED ? "booking-cancelled" : "booking-confirmed";
}
