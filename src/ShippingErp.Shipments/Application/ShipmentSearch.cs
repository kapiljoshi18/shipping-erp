using ShippingErp.Shipments.Domain;

namespace ShippingErp.Shipments.Application;

public enum ShipmentSortField
{
    CreatedAt,
    ShipmentNumber,
    CustomerName,
    ExpectedDepartureDate,
    ExpectedArrivalDate,
    EstimatedRevenue,
}

public enum SortDirection
{
    Asc,
    Desc,
}

/// <summary>Search criteria. Filters are combined with AND; omitted ones are ignored.</summary>
public sealed record ShipmentSearch
{
    public const int MaxPageSize = 100;

    /// <summary>Prefix match, case-insensitive.</summary>
    public string? ShipmentNumber { get; init; }

    /// <summary>Partial match, case-insensitive.</summary>
    public string? Customer { get; init; }

    /// <summary>Partial match, case-insensitive.</summary>
    public string? Origin { get; init; }

    /// <summary>Partial match, case-insensitive.</summary>
    public string? Destination { get; init; }

    public ShipmentMode? Mode { get; init; }

    public ShipmentStatus? Status { get; init; }

    public int? BranchId { get; init; }

    public int? AssignedEmployeeId { get; init; }

    /// <summary>Inclusive.</summary>
    public DateTime? DepartureFrom { get; init; }

    /// <summary>Inclusive.</summary>
    public DateTime? DepartureTo { get; init; }

    /// <summary>Inclusive.</summary>
    public DateTime? ArrivalFrom { get; init; }

    /// <summary>Inclusive.</summary>
    public DateTime? ArrivalTo { get; init; }

    public ShipmentSortField SortBy { get; init; } = ShipmentSortField.CreatedAt;

    public SortDirection SortDirection { get; init; } = SortDirection.Desc;

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;
}
