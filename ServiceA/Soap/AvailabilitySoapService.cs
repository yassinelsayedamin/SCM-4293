using System.ServiceModel;
using Grpc.Core;
using ServiceA.Clients;

namespace ServiceA.Soap;

[ServiceContract]
public interface IAvailabilitySoapService
{
    [OperationContract]
    Task<AvailabilitySoapResponse> GetAvailability(
        string resourceId);
}

public class AvailabilitySoapResponse
{
    public string ResourceId { get; set; } = "";
    public int TotalCapacity { get; set; }
    public int RemainingCapacity { get; set; }
}

public class AvailabilitySoapService : IAvailabilitySoapService
{
    private readonly IRentalCreditsClient _client;

    public AvailabilitySoapService(IRentalCreditsClient client)
    {
        _client = client;
    }

    public async Task<AvailabilitySoapResponse> GetAvailability(
        string resourceId)
    {
        if (resourceId is not ("4293-R1" or "4293-R2" or "4293-R3"))
        {
            throw new FaultException("Invalid resource ID.");
        }

        ServiceB.AvailabilityResponse result;
        try
        {
            result = await _client.GetAvailabilityAsync(resourceId);
        }
        catch (RpcException)
        {
            throw new FaultException("Availability service is unavailable.");
        }

        return new AvailabilitySoapResponse
        {
            ResourceId = result.ResourceId,
            TotalCapacity = result.TotalCapacity,
            RemainingCapacity = result.RemainingCapacity
        };
    }
}
