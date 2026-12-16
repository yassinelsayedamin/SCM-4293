using Grpc.Core;
using ServiceB;

namespace ServiceB.Services;

public class RentalCreditsService : RentalCredits.RentalCreditsBase
{
    private static readonly object LockObject = new();

    // Initial capacity for each resource
    private static readonly Dictionary<string, int> InitialCapacity = new()
    {
        ["4293-R1"] = 4313,
        ["4293-R2"] = 4318,
        ["4293-R3"] = 4323
    };

    // Current remaining capacity
    private static readonly Dictionary<string, int> RemainingCapacity =
        new(InitialCapacity);

    // Active reservations: Transaction ID -> Resource ID and Credits
    private static readonly Dictionary<string, (string ResourceId, int Credits)>
        Reservations = new();

    public override Task<AvailabilityResponse> GetAvailability(
        AvailabilityRequest request,
        ServerCallContext context)
    {
        lock (LockObject)
        {
            if (!InitialCapacity.ContainsKey(request.ResourceId))
            {
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Resource not found."));
            }

            return Task.FromResult(new AvailabilityResponse
            {
                ResourceId = request.ResourceId,
                TotalCapacity = InitialCapacity[request.ResourceId],
                RemainingCapacity = RemainingCapacity[request.ResourceId]
            });
        }
    }

    public override Task<OperationResponse> ReserveCredits(
        ReservationRequest request,
        ServerCallContext context)
    {
        lock (LockObject)
        {
            if (string.IsNullOrWhiteSpace(request.TransactionId) ||
                !InitialCapacity.ContainsKey(request.ResourceId) ||
                request.Credits <= 0 ||
                Reservations.ContainsKey(request.TransactionId))
            {
                return Task.FromResult(Failure("Invalid or duplicate reservation."));
            }

            if (RemainingCapacity[request.ResourceId] < request.Credits)
            {
                return Task.FromResult(Failure("Insufficient capacity."));
            }

            RemainingCapacity[request.ResourceId] -= request.Credits;

            Reservations[request.TransactionId] =
                (request.ResourceId, request.Credits);

            return Task.FromResult(Success(
                "Credits reserved successfully.",
                RemainingCapacity[request.ResourceId]));
        }
    }

    public override Task<OperationResponse> AdjustReservation(
        ReservationRequest request,
        ServerCallContext context)
    {
        lock (LockObject)
        {
            if (!Reservations.TryGetValue(
                request.TransactionId, out var oldReservation))
            {
                return Task.FromResult(Failure("Reservation not found."));
            }

            if (!InitialCapacity.ContainsKey(request.ResourceId) ||
                request.Credits <= 0 ||
                oldReservation.ResourceId != request.ResourceId)
            {
                return Task.FromResult(Failure("Invalid adjustment."));
            }

            int difference = request.Credits - oldReservation.Credits;

            if (difference > 0 &&
                RemainingCapacity[request.ResourceId] < difference)
            {
                return Task.FromResult(Failure("Insufficient capacity."));
            }

            RemainingCapacity[request.ResourceId] -= difference;

            Reservations[request.TransactionId] =
                (request.ResourceId, request.Credits);

            return Task.FromResult(Success(
                "Reservation adjusted successfully.",
                RemainingCapacity[request.ResourceId]));
        }
    }

    public override Task<OperationResponse> ReleaseCredits(
        ReleaseRequest request,
        ServerCallContext context)
    {
        lock (LockObject)
        {
            if (!Reservations.TryGetValue(
                request.TransactionId, out var reservation))
            {
                return Task.FromResult(Failure(
                    "Reservation not found or already released."));
            }

            RemainingCapacity[reservation.ResourceId] += reservation.Credits;
            Reservations.Remove(request.TransactionId);

            return Task.FromResult(Success(
                "Credits released successfully.",
                RemainingCapacity[reservation.ResourceId]));
        }
    }

    private static OperationResponse Failure(string message)
    {
        return new OperationResponse
        {
            Success = false,
            Message = message
        };
    }

    private static OperationResponse Success(
        string message, int remainingCapacity)
    {
        return new OperationResponse
        {
            Success = true,
            Message = message,
            RemainingCapacity = remainingCapacity
        };
    }
}
