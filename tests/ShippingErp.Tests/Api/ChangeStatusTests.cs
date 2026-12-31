using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShippingErp.Shipments.Domain;
using ShippingErp.Shipments.Infrastructure;

namespace ShippingErp.Tests.Api;

public class ChangeStatusTests : ApiFixture
{
    [Fact]
    public async Task Valid_changes_are_saved_with_their_history()
    {
        var shipment = await CreateAsync();
        Clock.Advance(TimeSpan.FromHours(1));

        var booked = await ReadAsync(await PatchStatusAsync(shipment.Text("id"), "Booked"));
        await AdvanceAsync(shipment, "InTransit");

        Assert.Equal("Booked", booked.Text("status"));
        Assert.Equal(2, booked.GetProperty("version").GetInt32());
        Assert.Equal(Now.AddHours(1), booked.GetProperty("updatedAt").GetDateTimeOffset());

        var history = await GetAsync($"/api/v1/shipments/{shipment.Text("id")}/status-history");
        Assert.Equal(["Draft>Booked", "Booked>InTransit"], history.EnumerateArray()
            .Select(h => $"{h.Text("previousStatus")}>{h.Text("newStatus")}"));
        Assert.Equal("ops.user", history[0].Text("changedBy"));
        Assert.Equal("to Booked", history[0].Text("remarks"));
        Assert.Equal(Now.AddHours(1), history[0].GetProperty("changedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Invalid_transition_is_a_conflict_that_lists_the_allowed_statuses()
    {
        var shipment = await CreateAsync();

        var response = await PatchStatusAsync(shipment.Text("id"), "Delivered");

        var problem = await ReadProblemAsync(response, HttpStatusCode.Conflict, "invalid_status_transition");
        Assert.Equal("Draft", problem.Text("currentStatus"));
        Assert.Equal(["Booked", "Cancelled"], problem.GetProperty("allowedStatuses").Deserialize<string[]>()!);

        var path = $"/api/v1/shipments/{shipment.Text("id")}";
        Assert.Equal("Draft", (await GetAsync(path)).Text("status"));
        Assert.Empty((await GetAsync($"{path}/status-history")).EnumerateArray());
    }

    [Fact]
    public async Task Change_based_on_a_stale_version_is_refused()
    {
        var shipment = await CreateAsync();
        await AdvanceAsync(shipment, "Booked");

        var response = await PatchStatusAsync(shipment.Text("id"), "Cancelled", expectedVersion: 1);

        await ReadProblemAsync(response, HttpStatusCode.Conflict, "concurrency_conflict");
    }

    [Fact]
    public async Task Database_refuses_the_second_of_two_overlapping_updates()
    {
        var id = (await CreateAsync()).GetProperty("id").GetGuid();
        using var firstScope = CreateScope();
        using var secondScope = CreateScope();
        var first = firstScope.ServiceProvider.GetRequiredService<ShipmentsDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<ShipmentsDbContext>();
        var firstCopy = await first.Shipments.SingleAsync(s => s.Id == id);
        var secondCopy = await second.Shipments.SingleAsync(s => s.Id == id);

        firstCopy.ChangeStatus(ShipmentStatus.Booked, "first", null, Now.UtcDateTime);
        await first.SaveChangesAsync();
        secondCopy.ChangeStatus(ShipmentStatus.Cancelled, "second", null, Now.UtcDateTime);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
        var history = await GetAsync($"/api/v1/shipments/{id}/status-history");
        Assert.Equal("first", Assert.Single(history.EnumerateArray()).Text("changedBy"));
    }

    [Fact]
    public async Task Simultaneous_requests_apply_a_change_once()
    {
        var id = (await CreateAsync()).Text("id");

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PatchStatusAsync(id, "Booked")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single((await GetAsync($"/api/v1/shipments/{id}/status-history")).EnumerateArray());
    }
}
