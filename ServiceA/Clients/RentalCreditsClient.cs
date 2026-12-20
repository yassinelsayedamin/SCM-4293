
using Grpc.Net.Client;
using ServiceB;

namespace ServiceA.Clients;

public interface IRentalCreditsClient
{
    Task<AvailabilityResponse> GetAvailabilityAsync(string resourceId);
    Task<OperationResponse> ReserveCreditsAsync(string transactionId, string resourceId, int credits);
    Task<OperationResponse> AdjustReservationAsync(string transactionId, string resourceId, int credits);
    Task<OperationResponse> ReleaseCreditsAsync(string transactionId);
}

public class RentalCreditsClient : IRentalCreditsClient
{
    private readonly RentalCredits.RentalCreditsClient _client;

    public RentalCreditsClient()
    {
        var serviceBUrl =
            Environment.GetEnvironmentVariable("SERVICEB_GRPC_URL")
            ?? "http://localhost:5099";

        var channel = GrpcChannel.ForAddress(serviceBUrl);

        _client = new RentalCredits.RentalCreditsClient(channel);
    }

    public async Task<AvailabilityResponse> GetAvailabilityAsync(
        string resourceId)
    {
        return await _client.GetAvailabilityAsync(
            new AvailabilityRequest { ResourceId = resourceId });
    }

    public async Task<OperationResponse> ReserveCreditsAsync(
        string transactionId, string resourceId, int credits)
    {
        return await _client.ReserveCreditsAsync(
            new ReservationRequest
            {
                TransactionId = transactionId,
                ResourceId = resourceId,
                Credits = credits
            });
    }

    public async Task<OperationResponse> AdjustReservationAsync(
        string transactionId, string resourceId, int credits)
    {
        return await _client.AdjustReservationAsync(
            new ReservationRequest
            {
                TransactionId = transactionId,
                ResourceId = resourceId,
                Credits = credits
            });
    }

    public async Task<OperationResponse> ReleaseCreditsAsync(
        string transactionId)
    {
        return await _client.ReleaseCreditsAsync(
            new ReleaseRequest { TransactionId = transactionId });
    }
}
