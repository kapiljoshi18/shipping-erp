using System.Text.Json.Serialization;
using ShippingErp.Api.Errors;
using ShippingErp.Shipments;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Shipments")
    ?? throw new InvalidOperationException("Connection string 'Shipments' is not configured.");

builder.Services.AddShipmentsModule(connectionString);
builder.Services.AddApiErrorHandling();
builder.Services
    .AddControllers()
    .AddJsonOptions(options => AddEnumsAsStrings(options.JsonSerializerOptions.Converters));

// The OpenAPI generator reads these options rather than the MVC ones above.
builder.Services.ConfigureHttpJsonOptions(options => AddEnumsAsStrings(options.SerializerOptions.Converters));
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Shipping ERP API v1"));
}

app.MapControllers();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await app.Services.MigrateShipmentsDatabaseAsync();
}

await app.RunAsync();

static void AddEnumsAsStrings(IList<JsonConverter> converters) =>
    converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
