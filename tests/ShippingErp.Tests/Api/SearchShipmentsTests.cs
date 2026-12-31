using System.Net;
using System.Text.Json;

namespace ShippingErp.Tests.Api;

public class SearchShipmentsTests : ApiFixture
{
    private const string Url = "/api/v1/shipments";

    private static string[] Numbers(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(i => i.Text("shipmentNumber"))];

    [Theory]
    [InlineData("shipmentNumber=a-", "A-1", "A-2")]
    [InlineData("customer=GLOBEX", "B-1")]
    [InlineData("customer=%25", "A-2")] // a literal percent sign, not a wildcard
    [InlineData("origin=pune", "B-1")]
    [InlineData("destination=dub", "A-2")]
    [InlineData("mode=Air", "A-2")]
    [InlineData("status=Booked", "A-1")]
    [InlineData("branchId=2", "B-1")]
    [InlineData("assignedEmployeeId=9", "A-2")]
    [InlineData("departureFrom=2026-07-01T00:00:00Z", "B-1")]
    [InlineData("departureTo=2026-06-06T09:00:00Z", "A-1", "A-2")]
    [InlineData("arrivalFrom=2026-08-01", "B-1")]
    [InlineData("arrivalTo=2026-06-08", "A-2")]
    [InlineData("branchId=1&mode=Sea", "A-1")]
    [InlineData("branchId=2&mode=Air")]
    [InlineData("", "A-1", "A-2", "B-1")]
    public async Task Filters_narrow_the_result(string query, params string[] expected)
    {
        var first = await CreateAsync(("shipmentNumber", "A-1"));
        await AdvanceAsync(first, "Booked");
        await CreateAsync(
            ("shipmentNumber", "A-2"), ("customerName", "100% Cotton"), ("destination", "Dubai"), ("mode", "Air"),
            ("assignedEmployeeId", 9), ("expectedArrivalDate", "2026-06-07T00:00:00Z"));
        await CreateAsync(
            ("shipmentNumber", "B-1"), ("customerName", "Globex Ltd"), ("origin", "Pune"), ("branchId", 2),
            ("expectedDepartureDate", "2026-07-15T00:00:00Z"), ("expectedArrivalDate", "2026-08-15T00:00:00Z"));

        var page = await GetAsync($"{Url}?sortBy=shipmentNumber&sortDirection=asc&{query}");

        Assert.Equal(expected, Numbers(page));
        Assert.Equal(expected.Length, page.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Pages_are_sorted_and_do_not_overlap()
    {
        foreach (var number in new[] { "N-3", "N-1", "N-5", "N-2", "N-4" })
        {
            await CreateAsync(("shipmentNumber", number)); // identical timestamps: ties must still page stably
        }

        var sorted = await GetAsync($"{Url}?sortBy=shipmentNumber&sortDirection=desc&pageSize=2&page=2");
        Assert.Equal(["N-3", "N-2"], Numbers(sorted));
        Assert.Equal(5, sorted.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, sorted.GetProperty("totalPages").GetInt32());

        var seen = new List<string>();
        for (var page = 1; page <= 3; page++)
        {
            seen.AddRange(Numbers(await GetAsync($"{Url}?pageSize=2&page={page}")));
        }

        Assert.Equal(["N-1", "N-2", "N-3", "N-4", "N-5"], seen.Order());
    }

    [Fact]
    public async Task Revenue_sorts_numerically()
    {
        await CreateAsync(("shipmentNumber", "R-9"), ("estimatedRevenue", 9m));
        await CreateAsync(("shipmentNumber", "R-1000"), ("estimatedRevenue", 1000m));
        await CreateAsync(("shipmentNumber", "R-200"), ("estimatedRevenue", 200.5m));

        var page = await GetAsync($"{Url}?sortBy=estimatedRevenue&sortDirection=asc");

        Assert.Equal(["R-9", "R-200", "R-1000"], Numbers(page));
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("page=2147483647", "page")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("sortBy=password", "sortBy")]
    [InlineData("status=Lost", "status")]
    [InlineData("departureFrom=2026-07-02&departureTo=2026-07-01", "departureTo")]
    [InlineData("arrivalFrom=2026-07-02&arrivalTo=2026-07-01", "arrivalTo")]
    public async Task Invalid_criteria_are_rejected(string query, string field)
    {
        var problem = await ReadProblemAsync(
            await Client.GetAsync($"{Url}?{query}"), HttpStatusCode.BadRequest, "validation_failed");

        Assert.Equal([field], problem.GetProperty("errors").Names());
    }
}
