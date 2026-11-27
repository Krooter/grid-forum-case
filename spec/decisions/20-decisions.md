# 20 — Decision log

The decisions made for the forum reporting prototype, one page each, newest last. Each page says who decided, why, what was rejected, and what follows from it. **When a decision changes, add a new page that supersedes the old one rather than editing it.**

**Status** on a decision's page is one of:
- **Accepted:** in force; the engineer decided it or confirmed it.
- **Provisional:** in force; an agent proposed it while building, and the engineer hasn't confirmed it yet.
- **Superseded:** replaced by a later entry.

A new decision takes the next free number: its page is `D-<n>.md` in this folder, and it gets one line here with the same title.

## Decisions

- [D-01](D-01.md) · The spec describes the prototype as built; the target design lives in design/
- [D-02](D-02.md) · Everything runs in Docker: a PostgreSQL image per service, and RabbitMQ as the queue
- [D-03](D-03.md) · Four services, each with its own database: users, posts, reports, moderation
- [D-04](D-04.md) · Services talk only through messages, sent through an outbox and received through an inbox
- [D-05](D-05.md) · Handling a report is a saga orchestrated by reports-service
- [D-06](D-06.md) · One report per reporter and reported user is enforced by a unique index
- [D-07](D-07.md) · A rejected, withdrawn or resolved report frees the reporter to report that user again
- [D-08](D-08.md) · The count is recalculated under a row lock, and the block is requested once
- [D-09](D-09.md) · What blocking an account means
- [D-10](D-10.md) · Unblocking resolves the reports that led to the block and starts the count again
- [D-11](D-11.md) · Only reports assessed as a rule violation count; Claude assesses, with keywords as the fallback
- [D-12](D-12.md) · "Logged in" is a JWT that users-service signs and every service checks with a shared key
- [D-13](D-13.md) · Three kinds of test: the saga as pure functions, each service on a real PostgreSQL, the whole flow on Compose
- [D-14](D-14.md) · The message contracts are one shared assembly
- [D-15](D-15.md) · Microservices with their own databases, events between them, simple CRUD, and a saga
- [D-16](D-16.md) · .NET 10 minimal APIs, SQL by hand with Dapper, and hand-written messaging
- [D-17](D-17.md) · A report is answered with 202 and decided afterwards
- [D-18](D-18.md) · Data access is Entity Framework Core; no hand-written SQL
- [D-19](D-19.md) · Each service is four projects: API with controllers, Application, Domain, Infrastructure
- [D-20](D-20.md) · Each service applies its EF Core migrations at startup; the database images no longer carry the schema
- [D-21](D-21.md) · An API gateway is the client's entry point
- [D-22](D-22.md) · A row lock is taken by updating the row, and "insert unless it exists" is a separate insert
- [D-23](D-23.md) · The demo client is a Vue app built into the gateway's web root
- [D-24](D-24.md) · Replies live in posts-service, and a reply is reported through `postId`
- [D-25](D-25.md) · The web client is a forum UI, with Vue Router in hash mode
