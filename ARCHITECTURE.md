# Architecture and leadership note

## 1. Solution structure and business logic

The solution is the first slice of a modular monolith:

- **`ShippingErp.Shipments`** is the module. `Domain` holds the rules, `Application` the use cases and queries,
  `Infrastructure` the EF Core mapping and migrations. It has no reference to ASP.NET Core.
- **`ShippingErp.Api`** is the host: routing, JSON, and translating errors to HTTP.

Business logic lives in `Domain`. `Shipment` can only be changed through `Create` and `ChangeStatus`, so an invalid
shipment cannot be built and a status cannot change without a history record. `ShipmentWorkflow` is the only place
that defines transitions.

Services use `DbContext` directly. It is already a unit of work, and a repository on top would hide the query features
the search depends on. One project per module, not four, keeps navigation cheap; I would split one when it hurts.

## 2. Modular monolith or microservices?

Modular monolith. Module boundaries in a new ERP are guesses, and moving a boundary is a refactoring in a monolith
but a migration across services. One deployment also keeps transactions, debugging and operations simple.
Each module owns its schema and exposes a small contract; architecture tests in CI would block shortcuts.

I would extract a module when there is evidence for it: it needs very different scaling (such as tracking ingestion),
separate compliance or availability (payments), or its team is regularly blocked by the shared release.

## 3. Consistency between shipment, billing and payment

- **Inside a module:** one database transaction.
- **Between modules:** no shared tables. A module saves its change and an event, such as `ShipmentDelivered`, in the
  same transaction (outbox). A background worker delivers it at least once, and consumers record processed event IDs,
  so repeats are harmless.
- **Failures:** compensate, do not roll back. A cancelled shipment leads to a credit note, never a deleted invoice.
- **Money:** payments are append-only ledger entries, with a daily reconciliation against the bank or gateway.

## 4. Duplicate requests and concurrent edits

**Implemented:** a unique index guarantees shipment numbers even in a race. `Version` is an optimistic concurrency
token: of two overlapping updates, the second gets 409 and must reload. A client can also send the `expectedVersion`
it last displayed, which catches edits made while a screen was open.

**Next:** an `Idempotency-Key` header on POST. The key, a request hash and the response are stored in the same
transaction as the change, so a retry gets the original response. For payments I would make it mandatory.

## 5. Millions of records and large reports

**Today:** filtering, sorting, paging and aggregation run in SQL, reads are untracked, page size is capped, and
indexes match the common filters. The summary is one grouped query.

**As volume grows, in this order, guided by query plans:**

1. Keyset pagination instead of deep offsets, optional exact counts, and full-text or trigram indexes for partial matches.
2. Summary tables updated from events, with a short cache, for dashboards. State the data's age on screen.
3. A read replica or warehouse for heavy reports, run as background jobs that produce a file.
4. Partitioning by date and archiving closed shipments.

## 6. Access, audit, secrets, logging and monitoring

- **Identity and roles:** OpenID Connect with policy-based authorisation, such as `shipments.cancel`. `changedBy` comes
  from the token.
- **Branch access:** allowed branches are claims, applied centrally as an EF Core global query filter and checked on
  writes, with database row-level security as a second barrier. Head-office access is an explicit permission.
- **Audit:** status history is already append-only. An EF Core interceptor would record other field changes, and
  the application account would have no update or delete rights on audit tables.
- **Secrets:** a vault with managed identity and rotation; nothing in source control, plus secret scanning in CI.
- **Logging:** structured logs with trace IDs, and no customer data or credentials. Errors return the trace ID.
- **Monitoring:** OpenTelemetry, health checks, and alerts on symptoms: error rate, latency, outbox age and failed
  jobs. Business signals too, such as a sudden drop in bookings.

## 7. Organising and leading the team

- **Ownership:** squads of three to five own related modules end to end, for example Operations (shipment, transport,
  customs), Finance (billing, payments) and Platform (identity, documents, reporting). Each module has a named backup.
- **Alignment:** module contracts are agreed before parallel work starts. Significant decisions get a one-page record,
  and a short weekly session covers cross-module design.
- **Delivery:** thin end-to-end slices, demonstrated every two weeks to real operations and finance users. Unfinished
  work ships behind feature flags.
- **People:** I stay hands-on in reviews and risky areas but off the critical path. Pairing, regular one-to-ones, and
  giving developers whole features to lead are how I grow the next leads.
- **Incidents:** a clear on-call rota, restore service first, then a blameless review with owned actions.

## 8. Standards, reviews, testing and technical debt

- **Standards:** enforced by tools, not by reviewers. Here, nullable types, analysers and warnings-as-errors fail the build.
- **Pull requests:** small (ideally under 400 lines), with the reason stated, green CI and one approval; two for
  payments, security and migrations. First response within half a working day. Review for correctness and clarity.
- **Testing:** every rule has a domain test, every endpoint an API test against a real database, and every bug fix a
  test that failed first. Contract tests between modules. No coverage target, but untested rules do not merge.
- **Migrations:** backward compatible (expand, then contract), so any release can be rolled back.
- **Technical debt:** recorded with its cost and a trigger for fixing it, with about 15-20% of capacity reserved.
  Automated dependency updates, and a planned move to each .NET LTS release.
