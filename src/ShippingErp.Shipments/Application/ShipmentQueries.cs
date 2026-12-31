using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ShippingErp.Shipments.Domain;
using ShippingErp.Shipments.Infrastructure;

namespace ShippingErp.Shipments.Application;

/// <summary>Read side: untracked, and filtered, sorted, paged and aggregated by the database.</summary>
public sealed class ShipmentQueries(ShipmentsDbContext db, TimeProvider clock)
{
    private const string LikeEscape = "\\";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ShipmentDetails> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var shipment = await db.Shipments.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new ShipmentNotFoundException(id);
        return ShipmentDetails.From(shipment, Now);
    }

    public async Task<IReadOnlyList<StatusHistoryEntry>> GetStatusHistoryAsync(
        Guid id, CancellationToken cancellationToken)
    {
        var history = await db.StatusChanges
            .Where(h => h.ShipmentId == id)
            .OrderBy(h => h.Id)
            .Select(h => new StatusHistoryEntry(h.PreviousStatus, h.NewStatus, h.ChangedAt, h.ChangedBy, h.Remarks))
            .ToListAsync(cancellationToken);

        // An empty history is normal for a draft, so only then is it worth checking that the shipment exists.
        if (history.Count == 0 && !await db.Shipments.AnyAsync(s => s.Id == id, cancellationToken))
        {
            throw new ShipmentNotFoundException(id);
        }

        return history;
    }

    public async Task<PagedResult<ShipmentDetails>> SearchAsync(
        ShipmentSearch search, CancellationToken cancellationToken)
    {
        Validate(search);

        var matches = Filter(db.Shipments.AsNoTracking(), search);
        var totalCount = await matches.CountAsync(cancellationToken);
        var page = await Sort(matches, search)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(cancellationToken);

        var now = Now;
        return new PagedResult<ShipmentDetails>(
            [.. page.Select(s => ShipmentDetails.From(s, now))], search.Page, search.PageSize, totalCount);
    }

    public async Task<ShipmentSummary> GetSummaryAsync(CancellationToken cancellationToken)
    {
        // One grouped query, so every figure comes from the same snapshot and at most seven rows are read.
        var isDelayed = Shipment.DelayedAt(Now);
        var groups = await db.Shipments
            .GroupBy(s => s.Status)
            .Select(g => new
            {
                Status = g.Key,
                Count = g.Count(),
                Revenue = g.Sum(s => s.EstimatedRevenue),
                Cost = g.Sum(s => s.EstimatedCost),
                Delayed = g.AsQueryable().Count(isDelayed),
            })
            .ToListAsync(cancellationToken);

        var revenue = groups.Sum(g => g.Revenue);
        var cost = groups.Sum(g => g.Cost);
        return new ShipmentSummary(
            groups.Sum(g => g.Count),
            Enum.GetValues<ShipmentStatus>().ToDictionary(
                status => status,
                status => groups.SingleOrDefault(g => g.Status == status)?.Count ?? 0),
            revenue,
            cost,
            revenue - cost,
            groups.Sum(g => g.Delayed));
    }

    private static void Validate(ShipmentSearch search)
    {
        var errors = new ValidationErrors();
        errors.AddIf(
            search.PageSize is < 1 or > ShipmentSearch.MaxPageSize,
            "pageSize",
            $"Must be between 1 and {ShipmentSearch.MaxPageSize}.");
        errors.AddIf(
            search.Page is < 1 or > int.MaxValue / ShipmentSearch.MaxPageSize,
            "page",
            $"Must be between 1 and {int.MaxValue / ShipmentSearch.MaxPageSize}.");
        errors.AddIf(
            search.DepartureFrom?.AsUtc() > search.DepartureTo?.AsUtc(),
            "departureTo",
            "Must not be earlier than departureFrom.");
        errors.AddIf(
            search.ArrivalFrom?.AsUtc() > search.ArrivalTo?.AsUtc(),
            "arrivalTo",
            "Must not be earlier than arrivalFrom.");
        errors.ThrowIfAny();
    }

    private static IQueryable<Shipment> Filter(IQueryable<Shipment> query, ShipmentSearch search)
    {
        if (!string.IsNullOrWhiteSpace(search.ShipmentNumber))
        {
            var pattern = EscapeLike(Shipment.NormaliseNumber(search.ShipmentNumber)) + "%";
            query = query.Where(s => EF.Functions.Like(s.ShipmentNumber, pattern, LikeEscape));
        }

        if (!string.IsNullOrWhiteSpace(search.Customer))
        {
            var pattern = ContainsPattern(search.Customer);
            query = query.Where(s => EF.Functions.Like(s.CustomerName, pattern, LikeEscape));
        }

        if (!string.IsNullOrWhiteSpace(search.Origin))
        {
            var pattern = ContainsPattern(search.Origin);
            query = query.Where(s => EF.Functions.Like(s.Origin, pattern, LikeEscape));
        }

        if (!string.IsNullOrWhiteSpace(search.Destination))
        {
            var pattern = ContainsPattern(search.Destination);
            query = query.Where(s => EF.Functions.Like(s.Destination, pattern, LikeEscape));
        }

        if (search.Mode is { } mode)
        {
            query = query.Where(s => s.Mode == mode);
        }

        if (search.Status is { } status)
        {
            query = query.Where(s => s.Status == status);
        }

        if (search.BranchId is { } branchId)
        {
            query = query.Where(s => s.BranchId == branchId);
        }

        if (search.AssignedEmployeeId is { } employeeId)
        {
            query = query.Where(s => s.AssignedEmployeeId == employeeId);
        }

        if (search.DepartureFrom?.AsUtc() is { } departureFrom)
        {
            query = query.Where(s => s.ExpectedDepartureDate >= departureFrom);
        }

        if (search.DepartureTo?.AsUtc() is { } departureTo)
        {
            query = query.Where(s => s.ExpectedDepartureDate <= departureTo);
        }

        if (search.ArrivalFrom?.AsUtc() is { } arrivalFrom)
        {
            query = query.Where(s => s.ExpectedArrivalDate >= arrivalFrom);
        }

        if (search.ArrivalTo?.AsUtc() is { } arrivalTo)
        {
            query = query.Where(s => s.ExpectedArrivalDate <= arrivalTo);
        }

        return query;
    }

    private static IQueryable<Shipment> Sort(IQueryable<Shipment> query, ShipmentSearch search)
    {
        return search.SortBy switch
        {
            ShipmentSortField.ShipmentNumber => By(s => s.ShipmentNumber),
            ShipmentSortField.CustomerName => By(s => s.CustomerName),
            ShipmentSortField.ExpectedDepartureDate => By(s => s.ExpectedDepartureDate),
            ShipmentSortField.ExpectedArrivalDate => By(s => s.ExpectedArrivalDate),
            ShipmentSortField.EstimatedRevenue => By(s => s.EstimatedRevenue),
            _ => By(s => s.CreatedAt),
        };

        // Id breaks ties; without it, rows with equal keys could repeat or vanish between pages.
        IQueryable<Shipment> By<TKey>(Expression<Func<Shipment, TKey>> key) =>
            search.SortDirection == SortDirection.Asc
                ? query.OrderBy(key).ThenBy(s => s.Id)
                : query.OrderByDescending(key).ThenByDescending(s => s.Id);
    }

    private static string ContainsPattern(string text) => $"%{EscapeLike(text.Trim())}%";

    private static string EscapeLike(string text) => text
        .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
        .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
        .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
