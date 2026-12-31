using System.Net;
using System.Text;
using System.Text.Json;

namespace ShippingErp.Tests.Api;

public class CreateShipmentTests : ApiFixture
{
    [Fact]
    public async Task Creates_a_draft_that_can_be_read_back_from_its_location()
    {
        var response = await PostAsync();
        var created = await ReadAsync(response, HttpStatusCode.Created);

        Assert.Equal("Draft", created.Text("status"));
        Assert.Matches("^SHP-20260601-[0-9A-Z]{8}$", created.Text("shipmentNumber"));
        Assert.Equal(500.25m, created.GetProperty("estimatedProfit").GetDecimal());
        Assert.Equal(Now, created.GetProperty("createdAt").GetDateTimeOffset());
        Assert.EndsWith("Z", created.Text("createdAt"), StringComparison.Ordinal);

        var fetched = await GetAsync(response.Headers.Location!.ToString());
        Assert.True(JsonElement.DeepEquals(created, fetched), $"{created}\n{fetched}");
    }

    [Fact]
    public async Task Offsets_are_converted_to_utc()
    {
        var created = await CreateAsync(("expectedDepartureDate", "2026-06-10T05:30:00+05:30"));

        Assert.Equal("2026-06-10T00:00:00Z", created.Text("expectedDepartureDate"));
    }

    [Fact]
    public async Task Invalid_dates_return_a_field_level_validation_problem()
    {
        var response = await PostAsync(("expectedArrivalDate", Now.AddDays(4)));

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(["expectedArrivalDate"], problem.GetProperty("errors").Names());
    }

    [Fact]
    public async Task Duplicate_shipment_number_is_a_conflict_regardless_of_case()
    {
        await CreateAsync(("shipmentNumber", "ACME-001"));

        var response = await PostAsync(("shipmentNumber", "acme-001"));

        await ReadProblemAsync(response, HttpStatusCode.Conflict, "duplicate_shipment_number");
    }

    [Fact]
    public async Task Simultaneous_creates_with_one_number_produce_one_shipment()
    {
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => PostAsync(("shipmentNumber", "RACE-1"))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var rejected in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await ReadProblemAsync(rejected, HttpStatusCode.Conflict, "duplicate_shipment_number");
        }
    }

    [Theory]
    [InlineData("{ not json", "body")]
    [InlineData("", "body")]
    [InlineData("""{ "mode": "Teleport" }""", "mode")]
    [InlineData("""{ "mode": 2 }""", "mode")]
    [InlineData("""{ "estimatedCost": "lots" }""", "estimatedCost")]
    public async Task Unreadable_json_gets_the_same_error_shape_without_internal_type_names(string json, string field)
    {
        var response = await Client.PostAsync(
            "/api/v1/shipments", new StringContent(json, Encoding.UTF8, "application/json"));

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal([field], problem.GetProperty("errors").Names());
        Assert.DoesNotContain("System.", problem.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("ShippingErp", problem.GetRawText(), StringComparison.Ordinal);
    }
}
