extern alias serviceb;

using RentalCreditsService = serviceb::ServiceB.Services.RentalCreditsService;
using ServiceBProto = serviceb::ServiceB;

namespace SCM4293.Tests;

public class RentalCreditsServiceTests
{
    [Fact]
    public async Task ReserveCredits_ReducesRemainingCapacity()
    {
        var service = new RentalCreditsService(new serviceb::ServiceB.Services.RentalCreditsState());
        var result = await service.ReserveCredits(
            new ServiceBProto.ReservationRequest
            {
                TransactionId = "tx-1",
                ResourceId = "4293-R1",
                Credits = 12
            }, null!);

        var availability = await service.GetAvailability(
            new ServiceBProto.AvailabilityRequest { ResourceId = "4293-R1" }, null!);

        Assert.True(result.Success);
        Assert.Equal(4301, availability.RemainingCapacity);
    }

    [Fact]
    public async Task ReserveCredits_InsufficientCapacity_LeavesStateUnchanged()
    {
        var service = new RentalCreditsService(new serviceb::ServiceB.Services.RentalCreditsState());
        var result = await service.ReserveCredits(
            new ServiceBProto.ReservationRequest
            {
                TransactionId = "too-large",
                ResourceId = "4293-R1",
                Credits = 4314
            }, null!);

        var availability = await service.GetAvailability(
            new ServiceBProto.AvailabilityRequest { ResourceId = "4293-R1" }, null!);

        Assert.False(result.Success);
        Assert.Equal(4313, availability.RemainingCapacity);
    }

    [Fact]
    public async Task AdjustReservation_AppliesDifferenceFromPreviousAmount()
    {
        var service = new RentalCreditsService(new serviceb::ServiceB.Services.RentalCreditsState());
        await service.ReserveCredits(new ServiceBProto.ReservationRequest
        {
            TransactionId = "tx-adjust",
            ResourceId = "4293-R2",
            Credits = 10
        }, null!);

        var adjusted = await service.AdjustReservation(
            new ServiceBProto.ReservationRequest
            {
                TransactionId = "tx-adjust",
                ResourceId = "4293-R2",
                Credits = 14
            }, null!);

        var availability = await service.GetAvailability(
            new ServiceBProto.AvailabilityRequest { ResourceId = "4293-R2" }, null!);

        Assert.True(adjusted.Success);
        Assert.Equal(4304, availability.RemainingCapacity);
    }

    [Fact]
    public async Task ReleaseCredits_DuplicateReleaseDoesNotAddCapacityTwice()
    {
        var service = new RentalCreditsService(new serviceb::ServiceB.Services.RentalCreditsState());
        await service.ReserveCredits(new ServiceBProto.ReservationRequest
        {
            TransactionId = "tx-release",
            ResourceId = "4293-R3",
            Credits = 20
        }, null!);

        var first = await service.ReleaseCredits(
            new ServiceBProto.ReleaseRequest { TransactionId = "tx-release" }, null!);
        var second = await service.ReleaseCredits(
            new ServiceBProto.ReleaseRequest { TransactionId = "tx-release" }, null!);
        var availability = await service.GetAvailability(
            new ServiceBProto.AvailabilityRequest { ResourceId = "4293-R3" }, null!);

        Assert.True(first.Success);
        Assert.False(second.Success);
        Assert.Equal(4323, availability.RemainingCapacity);
    }
}
