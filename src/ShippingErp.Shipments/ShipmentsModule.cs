using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShippingErp.Shipments.Application;
using ShippingErp.Shipments.Infrastructure;

namespace ShippingErp.Shipments;

public static class ShipmentsModule
{
    public static IServiceCollection AddShipmentsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ShipmentsDbContext>(options => options.UseSqlite(connectionString));
        services.AddScoped<ShipmentService>();
        services.AddScoped<ShipmentQueries>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    public static async Task MigrateShipmentsDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ShipmentsDbContext>().Database.MigrateAsync();
    }
}
