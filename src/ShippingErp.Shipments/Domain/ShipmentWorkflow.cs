using static ShippingErp.Shipments.Domain.ShipmentStatus;

namespace ShippingErp.Shipments.Domain;

/// <summary>The single definition of which status may follow which.</summary>
public static class ShipmentWorkflow
{
    private static readonly Dictionary<ShipmentStatus, ShipmentStatus[]> Transitions = new()
    {
        [Draft] = [Booked, Cancelled],
        [Booked] = [InTransit, Cancelled],
        [InTransit] = [CustomsClearance, Cancelled],
        [CustomsClearance] = [Delivered, Cancelled],

        // Goods already handed over cannot be cancelled; the shipment can only be closed.
        [Delivered] = [Closed],
        [Closed] = [],
        [Cancelled] = [],
    };

    public static IReadOnlyCollection<ShipmentStatus> AllowedFrom(ShipmentStatus status) => Transitions[status];
}
