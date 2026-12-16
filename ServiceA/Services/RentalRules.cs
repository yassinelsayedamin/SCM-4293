
namespace ServiceA.Services;

public static class RentalRules
{
    public static bool IsValidQuantity(int quantity)
    {
        return quantity > 0;
    }

    public static bool IsValidDays(int days)
    {
        return days >= 1 && days <= 4;
    }

    public static int CalculateCredits(int quantity, int days)
    {
        if (!IsValidQuantity(quantity))
            throw new ArgumentOutOfRangeException(nameof(quantity));

        if (!IsValidDays(days))
            throw new ArgumentOutOfRangeException(nameof(days));

        return quantity * days;
    }
}
