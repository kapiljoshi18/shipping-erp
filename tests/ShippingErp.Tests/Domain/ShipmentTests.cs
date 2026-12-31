using ShippingErp.Shipments.Domain;
using static ShippingErp.Shipments.Domain.ShipmentStatus;

namespace ShippingErp.Tests.Domain;

public class ShipmentTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);

    private static readonly NewShipment ValidInput = new()
    {
        CustomerName = "Acme Traders",
        Origin = "Mumbai",
        Destination = "Rotterdam",
        Mode = ShipmentMode.Sea,
        EstimatedRevenue = 1500.50m,
        EstimatedCost = 1000.25m,
        BranchId = 1,
        AssignedEmployeeId = 7,
        ExpectedDepartureDate = Now.AddDays(5),
        ExpectedArrivalDate = Now.AddDays(25),
    };

    private static readonly ShipmentStatus[] HappyPath =
        [Draft, Booked, InTransit, CustomsClearance, Delivered, Closed];

    [Fact]
    public void Create_starts_in_draft_and_stamps_creation_time()
    {
        var shipment = Create(ValidInput with { CustomerName = "  Acme Traders  " });

        Assert.Equal(Draft, shipment.Status);
        Assert.Equal(Now, shipment.CreatedAt);
        Assert.Null(shipment.UpdatedAt);
        Assert.NotEqual(Guid.Empty, shipment.Id);
        Assert.Equal("Acme Traders", shipment.CustomerName);
        Assert.Empty(shipment.StatusHistory);
    }

    [Fact]
    public void Estimated_profit_is_revenue_minus_cost_and_may_be_a_loss()
    {
        Assert.Equal(500.25m, Create(ValidInput).EstimatedProfit);
        Assert.Equal(-1000.25m, Create(ValidInput with { EstimatedRevenue = 0 }).EstimatedProfit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_rejects_arrival_that_is_not_after_departure(int hoursAfterDeparture)
    {
        var departure = Now.AddDays(5);

        var errors = CreateErrors(ValidInput with
        {
            ExpectedDepartureDate = departure,
            ExpectedArrivalDate = departure.AddHours(hoursAfterDeparture),
        });

        Assert.Equal(["expectedArrivalDate"], errors.Keys);
    }

    [Fact]
    public void Create_reports_every_missing_mandatory_field_at_once()
    {
        var errors = CreateErrors(new NewShipment { CustomerName = "   " });

        Assert.Equal(
            [
                "assignedEmployeeId", "branchId", "customerName", "destination", "estimatedCost",
                "estimatedRevenue", "expectedArrivalDate", "expectedDepartureDate", "mode", "origin",
            ],
            errors.Keys.Order());
    }

    public static TheoryData<string, NewShipment> InvalidInputs => new()
    {
        { "estimatedRevenue", ValidInput with { EstimatedRevenue = -0.01m } },
        { "estimatedCost", ValidInput with { EstimatedCost = -0.01m } },
        { "estimatedRevenue", ValidInput with { EstimatedRevenue = 10.001m } },
        { "estimatedCost", ValidInput with { EstimatedCost = decimal.MaxValue } },
        { "customerName", ValidInput with { CustomerName = new string('x', 201) } },
        { "origin", ValidInput with { Origin = new string('x', 101) } },
        { "destination", ValidInput with { Destination = new string('x', 101) } },
        { "mode", ValidInput with { Mode = (ShipmentMode)99 } },
        { "branchId", ValidInput with { BranchId = 0 } },
        { "assignedEmployeeId", ValidInput with { AssignedEmployeeId = -1 } },
    };

    [Theory]
    [MemberData(nameof(InvalidInputs), DisableDiscoveryEnumeration = true)]
    public void Create_rejects_invalid_values(string expectedField, NewShipment input) =>
        Assert.Equal([expectedField], CreateErrors(input).Keys);

    [Theory]
    [InlineData("")]
    [InlineData("AB 12")]
    [InlineData("SHP_1")]
    [InlineData("123456789012345678901234567890X")]
    public void Create_rejects_malformed_shipment_numbers(string number)
    {
        var exception = Assert.Throws<ShipmentValidationException>(
            () => Shipment.Create(number, ValidInput, Now));

        Assert.Equal(["shipmentNumber"], exception.Errors.Keys);
    }

    [Fact]
    public void Shipment_numbers_are_normalised_so_case_cannot_create_duplicates() =>
        Assert.Equal("SHP-1A", Shipment.Create(" shp-1a ", ValidInput, Now).ShipmentNumber);

    [Fact]
    public void Dates_are_normalised_to_utc()
    {
        var unspecified = new DateTime(2026, 6, 6, 0, 0, 0, DateTimeKind.Unspecified);

        var shipment = Create(ValidInput with { ExpectedDepartureDate = unspecified });

        Assert.Equal(DateTimeKind.Utc, shipment.ExpectedDepartureDate.Kind);
        Assert.Equal(unspecified, shipment.ExpectedDepartureDate);
    }

    [Fact]
    public void Shipment_can_travel_the_whole_workflow_and_records_each_step()
    {
        var shipment = Create(ValidInput);

        foreach (var status in HappyPath.Skip(1))
        {
            shipment.ChangeStatus(status, "ops.user", null, Now);
        }

        Assert.Equal(Closed, shipment.Status);
        Assert.Equal(
            HappyPath.Zip(HappyPath.Skip(1)),
            shipment.StatusHistory.Select(h => (h.PreviousStatus, h.NewStatus)));
    }

    /// <summary>Checks all 49 from/to pairs against an independently written list of the legal ones.</summary>
    [Fact]
    public void Only_the_documented_transitions_are_allowed()
    {
        HashSet<(ShipmentStatus, ShipmentStatus)> legal =
        [
            (Draft, Booked), (Booked, InTransit), (InTransit, CustomsClearance),
            (CustomsClearance, Delivered), (Delivered, Closed),
            (Draft, Cancelled), (Booked, Cancelled), (InTransit, Cancelled), (CustomsClearance, Cancelled),
        ];

        foreach (var from in Enum.GetValues<ShipmentStatus>())
        {
            foreach (var to in Enum.GetValues<ShipmentStatus>())
            {
                var shipment = InStatus(from);
                var historyBefore = shipment.StatusHistory.Count;

                var error = Record.Exception(() => shipment.ChangeStatus(to, "ops.user", null, Now));

                if (legal.Contains((from, to)))
                {
                    Assert.Null(error);
                    Assert.Equal(to, shipment.Status);
                }
                else
                {
                    Assert.True(error is InvalidStatusTransitionException, $"{from} -> {to} should be rejected");
                    Assert.Equal(from, shipment.Status);
                    Assert.Equal(historyBefore, shipment.StatusHistory.Count);
                }
            }
        }
    }

    [Fact]
    public void Status_change_records_who_when_and_why()
    {
        var shipment = Create(ValidInput);
        var changedAt = Now.AddHours(2);

        shipment.ChangeStatus(Booked, " ops.user ", " Space confirmed ", changedAt);

        var change = Assert.Single(shipment.StatusHistory);
        Assert.Equal(Draft, change.PreviousStatus);
        Assert.Equal(Booked, change.NewStatus);
        Assert.Equal("ops.user", change.ChangedBy);
        Assert.Equal("Space confirmed", change.Remarks);
        Assert.Equal(changedAt, change.ChangedAt);
        Assert.Equal(changedAt, shipment.UpdatedAt);
    }

    [Fact]
    public void Status_change_requires_a_status_and_a_user_and_limits_remarks()
    {
        var exception = Assert.Throws<ShipmentValidationException>(
            () => Create(ValidInput).ChangeStatus(null, " ", new string('x', 501), Now));

        Assert.Equal(["changedBy", "remarks", "status"], exception.Errors.Keys.Order());
    }

    [Theory]
    [InlineData(Draft, true)]
    [InlineData(Booked, true)]
    [InlineData(InTransit, true)]
    [InlineData(CustomsClearance, true)]
    [InlineData(Delivered, false)]
    [InlineData(Closed, false)]
    [InlineData(Cancelled, false)]
    public void Overdue_shipment_is_delayed_only_while_unfinished(ShipmentStatus status, bool expected)
    {
        var shipment = InStatus(status);

        Assert.Equal(expected, shipment.IsDelayedAt(ValidInput.ExpectedArrivalDate!.Value.AddSeconds(1)));
        Assert.False(shipment.IsDelayedAt(ValidInput.ExpectedArrivalDate.Value));
    }

    private static Shipment Create(NewShipment input) => Shipment.Create("SHP-1", input, Now);

    private static IReadOnlyDictionary<string, string[]> CreateErrors(NewShipment input) =>
        Assert.Throws<ShipmentValidationException>(() => Create(input)).Errors;

    private static Shipment InStatus(ShipmentStatus target)
    {
        var shipment = Create(ValidInput);
        var path = target == Cancelled ? [Cancelled] : HappyPath.Skip(1).TakeWhile(s => s <= target);
        foreach (var status in path)
        {
            shipment.ChangeStatus(status, "setup", null, Now);
        }

        return shipment;
    }
}
