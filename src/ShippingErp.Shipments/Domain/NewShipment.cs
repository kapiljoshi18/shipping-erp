namespace ShippingErp.Shipments.Domain;

/// <summary>
/// Raw input for <see cref="Shipment.Create"/>. Everything is nullable because it is unvalidated;
/// the domain decides what is mandatory and reports all problems together.
/// </summary>
public sealed record NewShipment
{
    public string? CustomerName { get; init; }

    public string? Origin { get; init; }

    public string? Destination { get; init; }

    public ShipmentMode? Mode { get; init; }

    public decimal? EstimatedRevenue { get; init; }

    public decimal? EstimatedCost { get; init; }

    public int? BranchId { get; init; }

    public int? AssignedEmployeeId { get; init; }

    public DateTime? ExpectedDepartureDate { get; init; }

    public DateTime? ExpectedArrivalDate { get; init; }
}
