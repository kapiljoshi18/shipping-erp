using Microsoft.AspNetCore.Mvc;
using ShippingErp.Shipments.Application;
using ShippingErp.Shipments.Domain;

namespace ShippingErp.Api.Controllers;

/// <summary>HTTP mapping only. Rules live in the domain; failures are translated by the exception handler.</summary>
[ApiController]
[Route("api/v1/shipments")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ShipmentsController(ShipmentService service, ShipmentQueries queries) : ControllerBase
{
    [HttpPost]
    [EndpointSummary("Create a shipment in Draft status")]
    [ProducesResponseType<ShipmentDetails>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<ShipmentDetails>> Create(
        CreateShipmentRequest request, CancellationToken cancellationToken)
    {
        var shipment = await service.CreateAsync(request.ShipmentNumber, request.ToNewShipment(), cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = shipment.Id }, shipment);
    }

    [HttpGet("{id:guid}")]
    [EndpointSummary("Get one shipment")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ShipmentDetails>> Get(Guid id, CancellationToken cancellationToken) =>
        await queries.GetAsync(id, cancellationToken);

    [HttpGet]
    [EndpointSummary("Search shipments with filters, sorting and pagination")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<PagedResult<ShipmentDetails>>> Search(
        [FromQuery] ShipmentSearch search, CancellationToken cancellationToken) =>
        await queries.SearchAsync(search, cancellationToken);

    [HttpPatch("{id:guid}/status")]
    [EndpointSummary("Move a shipment to another workflow status")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<ShipmentDetails>> ChangeStatus(
        Guid id, StatusChangeCommand request, CancellationToken cancellationToken) =>
        await service.ChangeStatusAsync(id, request, cancellationToken);

    [HttpGet("{id:guid}/status-history")]
    [EndpointSummary("Get the status changes of a shipment, oldest first")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<StatusHistoryEntry>>> GetStatusHistory(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await queries.GetStatusHistoryAsync(id, cancellationToken));

    [HttpGet("summary")]
    [EndpointSummary("Get management totals across all shipments")]
    public async Task<ActionResult<ShipmentSummary>> GetSummary(CancellationToken cancellationToken) =>
        await queries.GetSummaryAsync(cancellationToken);
}

/// <summary>All fields are nullable so that the domain can report every missing one together.</summary>
public sealed record CreateShipmentRequest
{
    /// <summary>Optional. Generated when omitted.</summary>
    public string? ShipmentNumber { get; init; }

    public string? CustomerName { get; init; }

    public string? Origin { get; init; }

    public string? Destination { get; init; }

    public ShipmentMode? Mode { get; init; }

    public decimal? EstimatedRevenue { get; init; }

    public decimal? EstimatedCost { get; init; }

    public int? BranchId { get; init; }

    public int? AssignedEmployeeId { get; init; }

    public DateTime? ExpectedDepartureDate { get; init; }

    public DateTime? ExpectedArrivalDate { get; init; }

    internal NewShipment ToNewShipment() => new()
    {
        CustomerName = CustomerName,
        Origin = Origin,
        Destination = Destination,
        Mode = Mode,
        EstimatedRevenue = EstimatedRevenue,
        EstimatedCost = EstimatedCost,
        BranchId = BranchId,
        AssignedEmployeeId = AssignedEmployeeId,
        ExpectedDepartureDate = ExpectedDepartureDate,
        ExpectedArrivalDate = ExpectedArrivalDate,
    };
}
