using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShippingErp.Shipments.Infrastructure;

namespace ShippingErp.Tests.Api;

public class ErrorHandlingTests : ApiFixture
{
    [Fact]
    public async Task Unknown_shipment_is_not_found_on_every_endpoint()
    {
        var path = $"/api/v1/shipments/{Guid.NewGuid()}";

        await ReadProblemAsync(await Client.GetAsync(path), HttpStatusCode.NotFound, "shipment_not_found");
        await ReadProblemAsync(
            await Client.GetAsync($"{path}/status-history"), HttpStatusCode.NotFound, "shipment_not_found");
        await ReadProblemAsync(
            await PatchStatusAsync(path.Split('/')[^1], "Booked"), HttpStatusCode.NotFound, "shipment_not_found");
    }

    [Fact]
    public async Task Framework_level_errors_use_the_same_shape()
    {
        await ReadProblemAsync(
            await Client.GetAsync("/api/v1/shipments/not-a-guid"), HttpStatusCode.NotFound, "request_failed");
        await ReadProblemAsync(
            await Client.DeleteAsync("/api/v1/shipments"), HttpStatusCode.MethodNotAllowed, "request_failed");
        await ReadProblemAsync(
            await Client.PostAsync("/api/v1/shipments", new StringContent("x", Encoding.UTF8, "text/plain")),
            HttpStatusCode.UnsupportedMediaType,
            "request_failed");
    }

    [Fact]
    public async Task Unexpected_errors_reveal_nothing_about_the_cause()
    {
        using (var scope = CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<ShipmentsDbContext>().Database;
            await database.ExecuteSqlRawAsync("DROP TABLE ShipmentStatusHistory; DROP TABLE Shipments;");
        }

        var response = await Client.GetAsync("/api/v1/shipments");

        var problem = await ReadProblemAsync(response, HttpStatusCode.InternalServerError, "unexpected_error");
        Assert.Equal(["code", "status", "title", "traceId", "type"], problem.Names().Order());
        Assert.DoesNotContain("sqlite", problem.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }
}
