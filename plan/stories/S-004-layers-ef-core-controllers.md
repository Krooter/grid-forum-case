---
id: S-004
title: Layered services on EF Core, with controllers and a gateway
requirements: []
status: draft
---

## Story

As the engineer who has to present and defend this code, I want each service built the way a .NET team builds one: four layers, Entity Framework Core, controllers, behind an API gateway, in a conventional repository layout, so that the structure is familiar and the business rules can be read without the plumbing around them.

## Context

The prototype works (S-001 to S-003), with one minimal API project per service and SQL written by hand. This story changes how it is built, not what it does: no route, status code, error code, message or rule changes. It follows the engineer's review of the first version (Specification decisions D-18 to D-22).

## Acceptance criteria

- **AC-1:** Given any service, then it is four projects, `<Service>.API`, `<Service>.Application`, `<Service>.Domain` and `<Service>.Infrastructure`, with its tests beside them, and the dependencies point inwards only.
- **AC-2:** Given any service, then its HTTP API is controllers in a `Controllers/` folder.
- **AC-3:** Given the code under `src/`, then all data access is EF Core, with no SQL strings.
- **AC-4:** Given a new, empty database, when a service starts, then it creates its own schema from its EF Core migrations.
- **AC-5:** Given the behaviour of S-001 to S-003, then every test that passed before passes now, and the two concurrency tests still fail when the unique index or the row lock is removed.
- **AC-6:** Given a client, then one address, the API gateway, reaches every route of the four services.
- **AC-7:** Given the repository, then it follows the layout the engineer gave: `deploy/`, `src/BuildingBlocks/`, `src/Gateways/`, `src/Services/`, `tests/ArchitectureTests/`, NuGet versions in one place.
- **AC-8:** Given a change that breaks a dependency rule, then a test fails.

## Out of scope

- GitHub Actions workflows and Kubernetes or Helm charts: in the engineer's layout, not chosen for this round.
- Any change of behaviour.

## Open questions

1. EF Core has no row lock and no "insert unless it exists". *Assumption:* a lock is an update of the row; the insert runs on a second context (D-22).
