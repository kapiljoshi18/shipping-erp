using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShippingErp.Shipments.Domain;
using ShippingErp.Shipments.Infrastructure;

namespace ShippingErp.Shipments.Application;

/// <summary>Commands: load, let the domain decide, save.</summary>
public sealed partial class ShipmentService(
    ShipmentsDbContext db,
    TimeProvider clock,
    ILogger<ShipmentService> logger)
{
    private const int SqliteUniqueConstraintViolation = 2067;

    // No I, L, O or U: numbers are read out over the phone and typed from paper.
    private const string NumberAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <param name="shipmentNumber">Optional; generated when blank.</param>
    public async Task<ShipmentDetails> CreateAsync(
        string? shipmentNumber, NewShipment input, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var isGenerated = string.IsNullOrWhiteSpace(shipmentNumber);
        var shipment = Shipment.Create(isGenerated ? GenerateNumber(now) : shipmentNumber!, input, now);

        // Gives a clean answer in the common case. The unique index below is what guarantees uniqueness.
        if (!isGenerated
            && await db.Shipments.AnyAsync(s => s.ShipmentNumber == shipment.ShipmentNumber, cancellationToken))
        {
            throw new DuplicateShipmentNumberException(shipment.ShipmentNumber);
        }

        db.Shipments.Add(shipment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw new DuplicateShipmentNumberException(shipment.ShipmentNumber, exception);
        }

        LogCreated(shipment.Id, shipment.ShipmentNumber, shipment.BranchId);
        return ShipmentDetails.From(shipment, now);
    }

    public async Task<ShipmentDetails> ChangeStatusAsync(
        Guid id, StatusChangeCommand command, CancellationToken cancellationToken)
    {
        var shipment = await db.Shipments.SingleOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new ShipmentNotFoundException(id);

        if (command.ExpectedVersion is { } expected && expected != shipment.Version)
        {
            throw new ConcurrentUpdateException();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var previous = shipment.Status;
        shipment.ChangeStatus(command.Status, command.ChangedBy, command.Remarks, now);

        try
        {
            // One transaction: the new status and its history record are saved together or not at all.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }

        LogStatusChanged(shipment.Id, previous, shipment.Status);
        return ShipmentDetails.From(shipment, now);
    }

    private static string GenerateNumber(DateTime now) =>
        $"SHP-{now:yyyyMMdd}-{RandomNumberGenerator.GetString(NumberAlphabet, 8)}";

    // Provider-specific: SQL Server reports 2601/2627 and PostgreSQL 23505.
    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteUniqueConstraintViolation };

    [LoggerMessage(LogLevel.Information, "Shipment {ShipmentId} created as {ShipmentNumber} for branch {BranchId}")]
    private partial void LogCreated(Guid shipmentId, string shipmentNumber, int branchId);

    [LoggerMessage(LogLevel.Information, "Shipment {ShipmentId} moved from {PreviousStatus} to {NewStatus}")]
    private partial void LogStatusChanged(Guid shipmentId, ShipmentStatus previousStatus, ShipmentStatus newStatus);
}
