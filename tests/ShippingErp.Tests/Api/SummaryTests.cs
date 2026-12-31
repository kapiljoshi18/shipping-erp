namespace ShippingErp.Tests.Api;

public class SummaryTests : ApiFixture
{
    [Fact]
    public async Task Empty_system_reports_zeroes_for_every_status()
    {
        var summary = await GetAsync("/api/v1/shipments/summary");

        Assert.Equal(0, summary.GetProperty("totalShipments").GetInt32());
        Assert.Equal(0, summary.GetProperty("totalEstimatedProfit").GetDecimal());
        Assert.Equal(
            ["Draft", "Booked", "InTransit", "CustomsClearance", "Delivered", "Closed", "Cancelled"],
            summary.GetProperty("shipmentsByStatus").Names());
    }

    [Fact]
    public async Task Totals_are_exact_and_only_unfinished_overdue_shipments_are_delayed()
    {
        await CreateAsync(("estimatedRevenue", 0.10m), ("estimatedCost", 0.20m));
        await AdvanceAsync(await CreateAsync(("estimatedRevenue", 0.20m), ("estimatedCost", 0m)), "Booked", "InTransit");
        await AdvanceAsync(
            await CreateAsync(("estimatedRevenue", 1000m), ("estimatedCost", 400m)),
            "Booked", "InTransit", "CustomsClearance", "Delivered");
        await AdvanceAsync(await CreateAsync(("estimatedRevenue", 10m), ("estimatedCost", 5m)), "Cancelled");
        await CreateAsync(
            ("estimatedRevenue", 1m), ("estimatedCost", 1m), ("expectedArrivalDate", Now.AddDays(60)));

        Clock.Advance(TimeSpan.FromDays(30)); // past the default arrival date, before the 60-day one

        var summary = await GetAsync("/api/v1/shipments/summary");
        Assert.Equal(5, summary.GetProperty("totalShipments").GetInt32());
        Assert.Equal(1011.30m, summary.GetProperty("totalEstimatedRevenue").GetDecimal());
        Assert.Equal(406.20m, summary.GetProperty("totalEstimatedCost").GetDecimal());
        Assert.Equal(605.10m, summary.GetProperty("totalEstimatedProfit").GetDecimal());
        Assert.Equal(2, summary.GetProperty("delayedShipments").GetInt32());

        var byStatus = summary.GetProperty("shipmentsByStatus");
        Assert.Equal(2, byStatus.GetProperty("Draft").GetInt32());
        Assert.Equal(1, byStatus.GetProperty("InTransit").GetInt32());
        Assert.Equal(0, byStatus.GetProperty("Closed").GetInt32());

        // The SQL rule used by the summary must agree with the in-memory rule used for each item.
        var items = (await GetAsync("/api/v1/shipments")).GetProperty("items").EnumerateArray();
        Assert.Equal(2, items.Count(i => i.GetProperty("isDelayed").GetBoolean()));
    }
}
