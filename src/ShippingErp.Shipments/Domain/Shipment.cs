using System.Linq.Expressions;

namespace ShippingErp.Shipments.Domain;

/// <summary>
/// Aggregate root. State can only change through <see cref="Create"/> and <see cref="ChangeStatus"/>,
/// so an invalid shipment cannot exist and no status change can skip its history record.
/// </summary>
public sealed class Shipment
{
    public const int ShipmentNumberMaxLength = 30;
    public const int CustomerNameMaxLength = 200;
    public const int LocationMaxLength = 100;
    public const int ChangedByMaxLength = 100;
    public const int RemarksMaxLength = 500;
    public const decimal MaxAmount = 999_999_999_999.99m;

    // Typed as a collection, not an array, so that EF Core can translate Contains to SQL.
    private static readonly IReadOnlyCollection<ShipmentStatus> FinishedStatuses =
        [ShipmentStatus.Delivered, ShipmentStatus.Closed, ShipmentStatus.Cancelled];

    private readonly List<ShipmentStatusChange> _statusHistory = [];

    private Shipment()
    {
    }

    public Guid Id { get; private set; }

    public string ShipmentNumber { get; private set; } = string.Empty;

    public string CustomerName { get; private set; } = string.Empty;

    public string Origin { get; private set; } = string.Empty;

    public string Destination { get; private set; } = string.Empty;

    public ShipmentMode Mode { get; private set; }

    public ShipmentStatus Status { get; private set; }

    public decimal EstimatedRevenue { get; private set; }

    public decimal EstimatedCost { get; private set; }

    public decimal EstimatedProfit => EstimatedRevenue - EstimatedCost;

    public int BranchId { get; private set; }

    public int AssignedEmployeeId { get; private set; }

    public DateTime ExpectedDepartureDate { get; private set; }

    public DateTime ExpectedArrivalDate { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency token, incremented on every change.</summary>
    public int Version { get; private set; }

    /// <summary>Changes made to this instance. Not loaded from the database unless included explicitly.</summary>
    public IReadOnlyCollection<ShipmentStatusChange> StatusHistory => _statusHistory;

    public static Shipment Create(string shipmentNumber, NewShipment input, DateTime now)
    {
        var errors = new ValidationErrors();

        var number = NormaliseNumber(shipmentNumber);
        errors.AddIf(
            number.Length is 0 or > ShipmentNumberMaxLength
                || !number.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'),
            "shipmentNumber",
            $"Must be 1 to {ShipmentNumberMaxLength} letters, digits or hyphens.");

        var customerName = errors.RequiredText(input.CustomerName, "customerName", CustomerNameMaxLength);
        var origin = errors.RequiredText(input.Origin, "origin", LocationMaxLength);
        var destination = errors.RequiredText(input.Destination, "destination", LocationMaxLength);

        errors.AddIf(
            input.Mode is not { } mode || !Enum.IsDefined(mode),
            "mode",
            $"Must be one of: {string.Join(", ", Enum.GetNames<ShipmentMode>())}.");

        ValidateAmount(input.EstimatedRevenue, "estimatedRevenue", errors);
        ValidateAmount(input.EstimatedCost, "estimatedCost", errors);
        errors.AddIf(input.BranchId is null or <= 0, "branchId", "Must be a positive number.");
        errors.AddIf(input.AssignedEmployeeId is null or <= 0, "assignedEmployeeId", "Must be a positive number.");

        var departure = input.ExpectedDepartureDate?.AsUtc();
        var arrival = input.ExpectedArrivalDate?.AsUtc();
        errors.AddIf(departure is null, "expectedDepartureDate", "This field is required.");
        errors.AddIf(arrival is null, "expectedArrivalDate", "This field is required.");
        errors.AddIf(arrival <= departure, "expectedArrivalDate", "Must be later than the expected departure date.");

        errors.ThrowIfAny();

        return new Shipment
        {
            Id = Guid.CreateVersion7(now),
            ShipmentNumber = number,
            CustomerName = customerName,
            Origin = origin,
            Destination = destination,
            Mode = input.Mode!.Value,
            Status = ShipmentStatus.Draft,
            EstimatedRevenue = input.EstimatedRevenue!.Value,
            EstimatedCost = input.EstimatedCost!.Value,
            BranchId = input.BranchId!.Value,
            AssignedEmployeeId = input.AssignedEmployeeId!.Value,
            ExpectedDepartureDate = departure!.Value,
            ExpectedArrivalDate = arrival!.Value,
            CreatedAt = now,
            Version = 1,
        };
    }

    public void ChangeStatus(ShipmentStatus? newStatus, string? changedBy, string? remarks, DateTime now)
    {
        var errors = new ValidationErrors();
        errors.AddIf(
            newStatus is not { } status || !Enum.IsDefined(status),
            "status",
            $"Must be one of: {string.Join(", ", Enum.GetNames<ShipmentStatus>())}.");
        var user = errors.RequiredText(changedBy, "changedBy", ChangedByMaxLength);
        var note = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        errors.AddIf(note?.Length > RemarksMaxLength, "remarks", $"Must be {RemarksMaxLength} characters or fewer.");
        errors.ThrowIfAny();

        var target = newStatus!.Value;
        var allowed = ShipmentWorkflow.AllowedFrom(Status);
        if (!allowed.Contains(target))
        {
            throw new InvalidStatusTransitionException(Status, target, allowed);
        }

        _statusHistory.Add(new ShipmentStatusChange(Id, Status, target, user, note, now));
        Status = target;
        UpdatedAt = now;
        Version++;
    }

    /// <summary>The delay rule as a database predicate. Keep in step with <see cref="IsDelayedAt"/>.</summary>
    public static Expression<Func<Shipment, bool>> DelayedAt(DateTime now) =>
        s => s.ExpectedArrivalDate < now && !FinishedStatuses.Contains(s.Status);

    /// <summary>The delay rule for a loaded shipment. Keep in step with <see cref="DelayedAt"/>.</summary>
    public bool IsDelayedAt(DateTime now) =>
        ExpectedArrivalDate < now && !FinishedStatuses.Contains(Status);

    /// <summary>Canonical form of a shipment number, so that case and padding cannot hide a duplicate.</summary>
    internal static string NormaliseNumber(string shipmentNumber) => shipmentNumber.Trim().ToUpperInvariant();

    private static void ValidateAmount(decimal? amount, string field, ValidationErrors errors)
    {
        if (amount is not { } value)
        {
            errors.Add(field, "This field is required.");
        }
        else if (value is < 0 or > MaxAmount)
        {
            errors.Add(field, $"Must be between 0 and {MaxAmount}.");
        }
        else if (decimal.Round(value, 2) != value)
        {
            errors.Add(field, "Must have at most 2 decimal places.");
        }
    }
}
