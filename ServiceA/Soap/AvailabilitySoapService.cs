using System.ServiceModel;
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
    private readonly RentalCreditsClient _client;

    public AvailabilitySoapService(RentalCreditsClient client)
    {
        _client = client;
    }

    public async Task<AvailabilitySoapResponse> GetAvailability(
        string resourceId)
    {
        var result = await _client.GetAvailabilityAsync(resourceId);

        return new AvailabilitySoapResponse
        {
            ResourceId = result.ResourceId,
            TotalCapacity = result.TotalCapacity,
            RemainingCapacity = result.RemainingCapacity
        };
    }
}