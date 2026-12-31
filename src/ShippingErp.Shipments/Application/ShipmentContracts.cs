using ShippingErp.Shipments.Domain;

namespace ShippingErp.Shipments.Application;

public sealed record ShipmentDetails(
    Guid Id,
    string ShipmentNumber,
    string CustomerName,
    string Origin,
    string Destination,
    ShipmentMode Mode,
    ShipmentStatus Status,
    decimal EstimatedRevenue,
    decimal EstimatedCost,
    decimal EstimatedProfit,
    int BranchId,
    int AssignedEmployeeId,
    DateTime ExpectedDepartureDate,
    DateTime ExpectedArrivalDate,
    bool IsDelayed,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    int Version)
{
    internal static ShipmentDetails From(Shipment s, DateTime now) => new(
        s.Id,
        s.ShipmentNumber,
        s.CustomerName,
        s.Origin,
        s.Destination,
        s.Mode,
        s.Status,
        s.EstimatedRevenue,
        s.EstimatedCost,
        s.EstimatedProfit,
        s.BranchId,
        s.AssignedEmployeeId,
        s.ExpectedDepartureDate,
        s.ExpectedArrivalDate,
        s.IsDelayedAt(now),
        s.CreatedAt,
        s.UpdatedAt,
        s.Version);
}

public sealed record StatusHistoryEntry(
    ShipmentStatus PreviousStatus,
    ShipmentStatus NewStatus,
    DateTime ChangedAt,
    string ChangedBy,
    string? Remarks);

/// <param name="Status">Target status.</param>
/// <param name="ChangedBy">Employee or user making the change.</param>
/// <param name="Remarks">Optional note stored in the history.</param>
/// <param name="ExpectedVersion">
/// Optional. The version the caller last read; the change is refused if the shipment has moved on since.
/// </param>
public sealed record StatusChangeCommand(
    ShipmentStatus? Status,
    string? ChangedBy,
    string? Remarks,
    int? ExpectedVersion);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record ShipmentSummary(
    int TotalShipments,
    IReadOnlyDictionary<ShipmentStatus, int> ShipmentsByStatus,
    decimal TotalEstimatedRevenue,
    decimal TotalEstimatedCost,
    decimal TotalEstimatedProfit,
    int DelayedShipments);
