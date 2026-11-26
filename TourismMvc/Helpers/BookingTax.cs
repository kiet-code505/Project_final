namespace TourismMvc.Helpers;

public static class BookingTax
{
    public const decimal Rate = 0.05m;

    // Round tax once per booking, to whole Vietnamese dong.
    public static decimal Calculate(decimal subtotal) =>
        decimal.Round(subtotal * Rate, 0, MidpointRounding.AwayFromZero);
}
