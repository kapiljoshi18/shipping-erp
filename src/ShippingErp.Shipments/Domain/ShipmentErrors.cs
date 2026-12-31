namespace ShippingErp.Shipments.Domain;

/// <summary>
/// Base type for expected failures. The API host maps each subtype to one HTTP status;
/// <see cref="Code"/> is the stable, machine-readable identifier clients can branch on.
/// </summary>
public abstract class ShipmentException(string code, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string Code { get; } = code;
}

public sealed class ShipmentValidationException(IReadOnlyDictionary<string, string[]> errors)
    : ShipmentException("validation_failed", "One or more validation errors occurred.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class ShipmentNotFoundException(Guid id)
    : ShipmentException("shipment_not_found", $"Shipment '{id}' was not found.");

public abstract class ShipmentConflictException(string code, string message, Exception? innerException = null)
    : ShipmentException(code, message, innerException);

public sealed class DuplicateShipmentNumberException(string shipmentNumber, Exception? innerException = null)
    : ShipmentConflictException(
        "duplicate_shipment_number",
        $"Shipment number '{shipmentNumber}' is already in use.",
        innerException);

public sealed class ConcurrentUpdateException(Exception? innerException = null)
    : ShipmentConflictException(
        "concurrency_conflict",
        "The shipment was changed by someone else. Reload it and try again.",
        innerException);

public sealed class InvalidStatusTransitionException(
    ShipmentStatus from,
    ShipmentStatus to,
    IReadOnlyCollection<ShipmentStatus> allowed)
    : ShipmentConflictException("invalid_status_transition", BuildMessage(from, to, allowed))
{
    public ShipmentStatus CurrentStatus { get; } = from;

    public IReadOnlyCollection<ShipmentStatus> AllowedStatuses { get; } = allowed;

    private static string BuildMessage(
        ShipmentStatus from, ShipmentStatus to, IReadOnlyCollection<ShipmentStatus> allowed) =>
        allowed.Count == 0
            ? $"Cannot change status from {from} to {to}. {from} is a final status."
            : $"Cannot change status from {from} to {to}. Allowed: {string.Join(", ", allowed)}.";
}
