using System.ServiceModel;
using Grpc.Core;
using ServiceA.Clients;
using ServiceA.Soap;

namespace SCM4293.Tests;

public class AvailabilitySoapServiceTests
{
    [Fact]
    public async Task GetAvailability_MapsGrpcAvailabilityToSoapResponse()
    {
        var service = new AvailabilitySoapService(new StubRentalCreditsClient
        {
            Availability = new ServiceB.AvailabilityResponse
            {
                ResourceId = "4293-R1",
                TotalCapacity = 4313,
                RemainingCapacity = 4307
            }
        });

        var result = await service.GetAvailability("4293-R1");

        Assert.Equal("4293-R1", result.ResourceId);
        Assert.Equal(4313, result.TotalCapacity);
        Assert.Equal(4307, result.RemainingCapacity);
    }

    [Fact]
    public async Task GetAvailability_InvalidResource_ReturnsSoapFault()
    {
        var service = new AvailabilitySoapService(new StubRentalCreditsClient());

        var fault = await Assert.ThrowsAsync<FaultException>(
            () => service.GetAvailability("4293-INVALID"));

        Assert.Contains("Invalid resource ID", fault.Message);
    }

    [Fact]
    public async Task GetAvailability_GrpcFailure_ReturnsSoapFault()
    {
        var service = new AvailabilitySoapService(new StubRentalCreditsClient
        {
            Failure = new RpcException(new Status(StatusCode.Unavailable, "down"))
        });

        var fault = await Assert.ThrowsAsync<FaultException>(
            () => service.GetAvailability("4293-R1"));

        Assert.Contains("unavailable", fault.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubRentalCreditsClient : IRentalCreditsClient
    {
        public ServiceB.AvailabilityResponse Availability { get; init; } = new();
        public Exception? Failure { get; init; }

        public Task<ServiceB.AvailabilityResponse> GetAvailabilityAsync(string resourceId)
        {
            if (Failure is not null)
                throw Failure;

            return Task.FromResult(Availability);
        }

        public Task<ServiceB.OperationResponse> ReserveCreditsAsync(
            string transactionId, string resourceId, int credits) =>
            throw new NotImplementedException();

        public Task<ServiceB.OperationResponse> AdjustReservationAsync(
            string transactionId, string resourceId, int credits) =>
            throw new NotImplementedException();

        public Task<ServiceB.OperationResponse> ReleaseCreditsAsync(
            string transactionId) => throw new NotImplementedException();
    }
}
