using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ShippingErp.Tests.Api;

/// <summary>
/// Hosts the real application on its own migrated SQLite file with a controllable clock.
/// xUnit creates one per test, so tests share nothing and can run in parallel.
/// </summary>
public abstract class ApiFixture : IDisposable
{
    protected static readonly DateTimeOffset Now = new(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"shipping-erp-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    protected ApiFixture()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Testing");
            host.UseSetting("ConnectionStrings:Shipments", $"Data Source={_databasePath}");
            host.UseSetting("Database:MigrateOnStartup", "true");
            host.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
        });
        Client = _factory.CreateClient();
    }

    protected FakeTimeProvider Clock { get; } = new(Now);

    protected HttpClient Client { get; }

    protected IServiceScope CreateScope() => _factory.Services.CreateScope();

    /// <summary>A valid create request; pass overrides to change or (with null) blank out fields.</summary>
    protected static Dictionary<string, object?> NewShipment(params (string Field, object? Value)[] overrides)
    {
        var body = new Dictionary<string, object?>
        {
            ["customerName"] = "Acme Traders",
            ["origin"] = "Mumbai",
            ["destination"] = "Rotterdam",
            ["mode"] = "Sea",
            ["estimatedRevenue"] = 1500.50m,
            ["estimatedCost"] = 1000.25m,
            ["branchId"] = 1,
            ["assignedEmployeeId"] = 7,
            ["expectedDepartureDate"] = Now.AddDays(5),
            ["expectedArrivalDate"] = Now.AddDays(25),
        };
        foreach (var (field, value) in overrides)
        {
            body[field] = value;
        }

        return body;
    }

    protected Task<HttpResponseMessage> PostAsync(params (string Field, object? Value)[] overrides) =>
        Client.PostAsJsonAsync("/api/v1/shipments", NewShipment(overrides));

    protected async Task<JsonElement> CreateAsync(params (string Field, object? Value)[] overrides) =>
        await ReadAsync(await PostAsync(overrides), HttpStatusCode.Created);

    protected Task<HttpResponseMessage> PatchStatusAsync(string id, string status, int? expectedVersion = null) =>
        Client.PatchAsJsonAsync(
            $"/api/v1/shipments/{id}/status",
            new { status, changedBy = "ops.user", remarks = $"to {status}", expectedVersion });

    protected async Task AdvanceAsync(JsonElement shipment, params string[] statuses)
    {
        foreach (var status in statuses)
        {
            await ReadAsync(await PatchStatusAsync(shipment.Text("id"), status));
        }
    }

    protected async Task<JsonElement> GetAsync(string path) => await ReadAsync(await Client.GetAsync(path));

    protected static async Task<JsonElement> ReadAsync(
        HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>Asserts the parts every error response must share, then returns it for specific checks.</summary>
    protected static async Task<JsonElement> ReadProblemAsync(
        HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        var problem = await ReadAsync(response, expected);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.Text("code"));
        Assert.NotEmpty(problem.Text("title"));
        Assert.NotEmpty(problem.Text("traceId"));
        return problem;
    }

    public void Dispose()
    {
        _factory.Dispose();
        using (var connection = new SqliteConnection($"Data Source={_databasePath}"))
        {
            SqliteConnection.ClearPool(connection);
        }

        File.Delete(_databasePath);
        GC.SuppressFinalize(this);
    }
}

internal static class JsonElementExtensions
{
    public static string Text(this JsonElement element, string property) =>
        element.GetProperty(property).GetString()!;

    public static string[] Names(this JsonElement element) =>
        [.. element.EnumerateObject().Select(p => p.Name)];
}
