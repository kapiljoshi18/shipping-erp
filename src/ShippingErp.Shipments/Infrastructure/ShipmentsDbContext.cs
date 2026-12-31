using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ShippingErp.Shipments.Domain;

namespace ShippingErp.Shipments.Infrastructure;

public sealed class ShipmentsDbContext(DbContextOptions<ShipmentsDbContext> options) : DbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();

    public DbSet<ShipmentStatusChange> StatusChanges => Set<ShipmentStatusChange>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);

        // Stored by name: readable in reports, and reordering the enum cannot corrupt existing rows.
        configurationBuilder.Properties<ShipmentStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<ShipmentMode>().HaveConversion<string>().HaveMaxLength(10);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Shipment>(ConfigureShipment);
        modelBuilder.Entity<ShipmentStatusChange>(ConfigureStatusChange);
    }

    private static void ConfigureShipment(EntityTypeBuilder<Shipment> shipment)
    {
        shipment.ToTable("Shipments", table => table.HasCheckConstraint(
            "CK_Shipments_ArrivalAfterDeparture", "\"ExpectedArrivalDate\" > \"ExpectedDepartureDate\""));

        shipment.Property(s => s.Id).ValueGeneratedNever();
        shipment.Property(s => s.ShipmentNumber).HasMaxLength(Shipment.ShipmentNumberMaxLength);
        shipment.Property(s => s.CustomerName).HasMaxLength(Shipment.CustomerNameMaxLength);
        shipment.Property(s => s.Origin).HasMaxLength(Shipment.LocationMaxLength);
        shipment.Property(s => s.Destination).HasMaxLength(Shipment.LocationMaxLength);
        shipment.Property(s => s.Version).IsConcurrencyToken();
        shipment.Ignore(s => s.EstimatedProfit);

        shipment.HasMany(s => s.StatusHistory)
            .WithOne()
            .HasForeignKey(h => h.ShipmentId)
            .OnDelete(DeleteBehavior.Restrict);

        shipment.HasIndex(s => s.ShipmentNumber).IsUnique();
        shipment.HasIndex(s => s.CreatedAt);
        shipment.HasIndex(s => s.ExpectedDepartureDate);
        shipment.HasIndex(s => new { s.Status, s.ExpectedArrivalDate });
        shipment.HasIndex(s => new { s.BranchId, s.CreatedAt });
        shipment.HasIndex(s => s.AssignedEmployeeId);
    }

    private static void ConfigureStatusChange(EntityTypeBuilder<ShipmentStatusChange> change)
    {
        change.ToTable("ShipmentStatusHistory");
        change.Property(h => h.ChangedBy).HasMaxLength(Shipment.ChangedByMaxLength);
        change.Property(h => h.Remarks).HasMaxLength(Shipment.RemarksMaxLength);
    }

    /// <summary>Databases do not store DateTime.Kind, so values are marked as UTC when read back.</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
