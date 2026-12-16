
using ServiceA.Services;

namespace SCM4293.Tests;

public class RentalRulesTests
{
    [Theory]
    [InlineData(2, 3, 6)]
    [InlineData(5, 2, 10)]
    [InlineData(1, 1, 1)]
    [InlineData(10, 4, 40)]
    public void CalculateCredits_ValidInput_ReturnsCorrectCredits(
        int quantity,
        int days,
        int expected)
    {
        var result = RentalRules.CalculateCredits(quantity, days);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void IsValidQuantity_InvalidQuantity_ReturnsFalse(int quantity)
    {
        var result = RentalRules.IsValidQuantity(quantity);

        Assert.False(result);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void IsValidDays_ValidDays_ReturnsTrue(int days)
    {
        var result = RentalRules.IsValidDays(days);

        Assert.True(result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(-1)]
    public void IsValidDays_InvalidDays_ReturnsFalse(int days)
    {
        var result = RentalRules.IsValidDays(days);

        Assert.False(result);
    }

    [Fact]
    public void CalculateCredits_InvalidQuantity_ThrowsException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RentalRules.CalculateCredits(0, 2));
    }

    [Fact]
    public void CalculateCredits_InvalidDays_ThrowsException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RentalRules.CalculateCredits(2, 5));
    }
}
