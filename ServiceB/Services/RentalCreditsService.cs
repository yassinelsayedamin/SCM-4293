using Grpc.Core;
using ServiceB;

namespace ServiceB.Services;

public class RentalCreditsService : RentalCredits.RentalCreditsBase
{
    private readonly RentalCreditsState _state;

    public RentalCreditsService(RentalCreditsState state) => _state = state;

    public override Task<AvailabilityResponse> GetAvailability(
        AvailabilityRequest request,
        ServerCallContext context)
    {
        lock (_state.LockObject)
        {
            if (!_state.InitialCapacity.ContainsKey(request.ResourceId))
            {
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Resource not found."));
            }

            return Task.FromResult(new AvailabilityResponse
            {
                ResourceId = request.ResourceId,
                TotalCapacity = _state.InitialCapacity[request.ResourceId],
                RemainingCapacity = _state.RemainingCapacity[request.ResourceId]
            });
        }
    }

    public override Task<OperationResponse> ReserveCredits(
        ReservationRequest request,
        ServerCallContext context)
    {
        lock (_state.LockObject)
        {
            if (string.IsNullOrWhiteSpace(request.TransactionId) ||
                !_state.InitialCapacity.ContainsKey(request.ResourceId) ||
                request.Credits <= 0 ||
                _state.Reservations.ContainsKey(request.TransactionId))
            {
                return Task.FromResult(Failure("Invalid or duplicate reservation."));
            }

            if (_state.RemainingCapacity[request.ResourceId] < request.Credits)
            {
                return Task.FromResult(Failure("Insufficient capacity."));
            }

            _state.RemainingCapacity[request.ResourceId] -= request.Credits;

            _state.Reservations[request.TransactionId] =
                (request.ResourceId, request.Credits);

            return Task.FromResult(Success(
                "Credits reserved successfully.",
                _state.RemainingCapacity[request.ResourceId]));
        }
    }

    public override Task<OperationResponse> AdjustReservation(
        ReservationRequest request,
        ServerCallContext context)
    {
        lock (_state.LockObject)
        {
            if (!_state.Reservations.TryGetValue(
                request.TransactionId, out var oldReservation))
            {
                return Task.FromResult(Failure("Reservation not found."));
            }

            if (!_state.InitialCapacity.ContainsKey(request.ResourceId) ||
                request.Credits <= 0 ||
                oldReservation.ResourceId != request.ResourceId)
            {
                return Task.FromResult(Failure("Invalid adjustment."));
            }

            int difference = request.Credits - oldReservation.Credits;

            if (difference > 0 &&
                _state.RemainingCapacity[request.ResourceId] < difference)
            {
                return Task.FromResult(Failure("Insufficient capacity."));
            }

            _state.RemainingCapacity[request.ResourceId] -= difference;

            _state.Reservations[request.TransactionId] =
                (request.ResourceId, request.Credits);

            return Task.FromResult(Success(
                "Reservation adjusted successfully.",
                _state.RemainingCapacity[request.ResourceId]));
        }
    }

    public override Task<OperationResponse> ReleaseCredits(
        ReleaseRequest request,
        ServerCallContext context)
    {
        lock (_state.LockObject)
        {
            if (!_state.Reservations.TryGetValue(
                request.TransactionId, out var reservation))
            {
                return Task.FromResult(Failure(
                    "Reservation not found or already released."));
            }

            _state.RemainingCapacity[reservation.ResourceId] += reservation.Credits;
            _state.Reservations.Remove(request.TransactionId);

            return Task.FromResult(Success(
                "Credits released successfully.",
                _state.RemainingCapacity[reservation.ResourceId]));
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

public sealed class RentalCreditsState
{
    public object LockObject { get; } = new();

    public Dictionary<string, int> InitialCapacity { get; } = new()
    {
        ["4293-R1"] = 4313,
        ["4293-R2"] = 4318,
        ["4293-R3"] = 4323
    };

    public Dictionary<string, int> RemainingCapacity { get; }
    public Dictionary<string, (string ResourceId, int Credits)> Reservations { get; } = new();

    public RentalCreditsState() => RemainingCapacity = new(InitialCapacity);
}
