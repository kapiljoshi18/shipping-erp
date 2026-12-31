# Shipment Management API

A small, production-minded API for the shipment operations module of a shipping ERP.
Built with .NET 10 (LTS), ASP.NET Core, Entity Framework Core and SQLite.

Design and leadership answers are in [ARCHITECTURE.md](ARCHITECTURE.md).

## Prerequisites

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Nothing else; SQLite is embedded.

## Run

```bash
dotnet restore
dotnet build
dotnet run --project src/ShippingErp.Api
```

Swagger UI: <http://localhost:5266/swagger>. Ready-made requests: [`requests.http`](requests.http).

## Test

```bash
dotnet test
```

Domain tests cover the rules directly. API tests send real HTTP requests to the real application, each on
its own temporary, migrated SQLite file with a controllable clock.

## Database setup

In Development the database (`src/ShippingErp.Api/shipping-erp.db`) is created and migrated on startup.
Delete the file to start again. To apply migrations by hand instead:

```bash
dotnet tool restore
dotnet ef database update --project src/ShippingErp.Shipments --startup-project src/ShippingErp.Api
```

Outside Development, startup migration is off and there is no default connection string. Set
`ConnectionStrings__Shipments`, and run migrations as a deployment step so that several instances never race.

## Endpoints

| Method and path | Purpose | Success | Errors |
|---|---|---|---|
| `POST /api/v1/shipments` | Create a shipment | 201 | 400, 409 |
| `GET /api/v1/shipments/{id}` | Get one shipment, with estimated profit | 200 | 404 |
| `GET /api/v1/shipments` | Search, sort and page | 200 | 400 |
| `PATCH /api/v1/shipments/{id}/status` | Change status | 200 | 400, 404, 409 |
| `GET /api/v1/shipments/{id}/status-history` | Status changes, oldest first | 200 | 404 |
| `GET /api/v1/shipments/summary` | Management totals | 200 | |

**Search parameters**

- Partial match: `customer`, `origin`, `destination`. Prefix match: `shipmentNumber`.
- Exact match: `mode`, `status`, `branchId`, `assignedEmployeeId`.
- Inclusive ranges: `departureFrom`, `departureTo`, `arrivalFrom`, `arrivalTo`.
- `sortBy`: `createdAt` (default), `shipmentNumber`, `customerName`, `expectedDepartureDate`,
  `expectedArrivalDate`, `estimatedRevenue`. `sortDirection`: `asc` or `desc` (default).
- `page` (default 1) and `pageSize` (default 20, maximum 100).

**Workflow**

```
Draft -> Booked -> InTransit -> CustomsClearance -> Delivered -> Closed
  |        |           |               |
  +--------+-----------+---------------+--> Cancelled
```

**Errors** are always RFC 9457 problem documents with a stable `code` and a `traceId` to quote to support:

| Status | `code` |
|---|---|
| 400 | `validation_failed` (with `errors` per field) |
| 404 | `shipment_not_found` |
| 409 | `duplicate_shipment_number`, `invalid_status_transition` (with `allowedStatuses`), `concurrency_conflict` |
| 500 | `unexpected_error` (details are only logged) |
| Other | `request_failed` (unknown route, wrong method, unsupported media type) |

## Assumptions

- **Cancellation** is allowed until delivery. A delivered shipment can only be closed.
- **No steps are skipped**, so domestic shipments also pass through customs clearance.
- **Dates are UTC instants**, so a same-day road shipment is valid. An offset is converted; a value without one
  is read as UTC, and a date alone means 00:00 UTC. Past dates are accepted, to allow late data entry.
- **Shipment number** is optional on create. If omitted, one is generated (`SHP-20260601-7K3M9QXD`).
  Numbers are stored in upper case, so `abc-1` and `ABC-1` are duplicates.
- **Amounts** share one currency and have at most 2 decimals. Cost may exceed revenue; a loss is legitimate.
- **Summary totals** cover all shipments, including cancelled ones.
- **`changedBy`** is supplied by the caller, because authentication is out of scope. In production it would come
  from the access token.
- **Branch and employee IDs** are checked to be positive, not to exist; those modules do not exist yet.

## Requirements status

| Requirement | Status |
|---|---|
| 4.1 Create a shipment | Complete |
| 4.2 Retrieve and search | Complete; all ten listed filters |
| 4.3 Change status, with history | Complete, plus an endpoint to read the history |
| 4.4 Management summary | Complete |
| 4.5 Error handling and validation | Complete |
| 4.6 Automated tests | Complete; all four required scenarios and more |
| 5 ARCHITECTURE.md | Complete |
| 6 Migration, OpenAPI, sample requests, disclosure | Complete |
| Optional: optimistic concurrency | Complete; send `expectedVersion` when changing status |

Not implemented, as the brief excludes them: authentication, user management, messaging, Redis, microservices.
ARCHITECTURE.md explains how each would be approached.

## Known limitations

- Shipment details cannot be edited after creation; only the status can change.
- There is no `Idempotency-Key` support. A client can make creation safe to retry by supplying its own
  shipment number: the retry gets a 409 instead of creating a second shipment.
- SQLite allows one writer at a time and is for evaluation only. Moving to SQL Server or PostgreSQL means changing
  the provider, regenerating the migration, and updating the unique-violation check in `ShipmentService`.
- SQLite ignores case only for ASCII letters in text searches.
- Partial-match filters cannot use an index, and deep pages get slower. ARCHITECTURE.md, section 5, covers both.

## Disclosure

- **AI:** Claude Code (Anthropic) was used to write the code, tests and documentation in this repository.
- **Templates:** project skeletons and `.gitignore` came from `dotnet new`; the migration was generated by `dotnet ef`.
- **Libraries:** EF Core, Microsoft.AspNetCore.OpenApi, Swagger UI (Swashbuckle) and xUnit. No other code was reused.
