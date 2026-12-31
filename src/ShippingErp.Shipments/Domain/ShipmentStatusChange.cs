namespace ShippingErp.Shipments.Domain;

/// <summary>An immutable audit record of one status transition.</summary>
public sealed class ShipmentStatusChange
{
    private ShipmentStatusChange()
    {
    }

    internal ShipmentStatusChange(
        Guid shipmentId,
        ShipmentStatus previousStatus,
        ShipmentStatus newStatus,
        string changedBy,
        string? remarks,
        DateTime changedAt)
    {
        ShipmentId = shipmentId;
        PreviousStatus = previousStatus;
        NewStatus = newStatus;
        ChangedBy = changedBy;
        Remarks = remarks;
        ChangedAt = changedAt;
    }

    public long Id { get; private set; }

    public Guid ShipmentId { get; private set; }

    public ShipmentStatus PreviousStatus { get; private set; }

    public ShipmentStatus NewStatus { get; private set; }

    public string ChangedBy { get; private set; } = string.Empty;

    public string? Remarks { get; private set; }

    public DateTime ChangedAt { get; private set; }
}
