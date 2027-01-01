# Sunnah

Posts one hadith carousel to Instagram per day, after a human approves it in Telegram.

## Commands

```
dotnet build Sunnah.sln
dotnet test Sunnah.sln
dotnet test tests/Sunnah.Domain.Tests --filter "FullyQualifiedName~DraftTransitions"
```

Warnings are errors in every project.

## Boundaries

**Always**
- Keep hadith wording out of the LLM's reach. The domain places the source text; no prompt, schema or revision path may write it ([ADR-002](docs/decisions/002-llm-never-writes-hadith-text.md)).
- Return `Result` for expected failures (vendor errors, stale taps, bad LLM output). Throw only for bugs.
- Update [docs/spec.md](docs/spec.md) in the same change when behaviour changes. Add an ADR when a decision would be expensive to reverse.
- Follow SOLID and current C# practice, in the fewest lines that stay readable: reuse what exists, map or decide each thing in one place, and add no layer, option or parameter without a present need.
- Review your own diff for duplication, leftovers and overstated docs before handing it over.
- Say plainly when code hasn't been compiled or run.

**Ask first**
- Adding a NuGet package, or changing a pinned version. Some pins are deliberate; the reasons are in `Directory.Packages.props`.
- Changing the database schema or `DraftTransitions`.

**Never**
- Run the app. It uses real API keys and messages the approver; the owner runs it. Building and testing are fine without asking.
- Create, edit or apply EF migrations. Change the entity and its configuration, then say a migration is needed; the owner runs it.
- Add a retry to Buffer's `createPost`, at any layer. It can double-post ([ADR-003](docs/decisions/003-publish-at-most-once.md)).
- Put secrets in `appsettings*.json`, or print user secrets.
- Add MediatR, AutoMapper, domain events, an outbox, or an SDK for Gemini, Telegram or Buffer. They were considered and left out ([ADR-005](docs/decisions/005-hangfire-with-sweeper-no-outbox.md), [ADR-006](docs/decisions/006-clean-architecture-plain-handlers.md)).

## Traps the code doesn't show

- **Adding a `DraftStatus` touches five places:** the enum, `DraftTransitions`, `GetStuckAsync` in `Repositories.cs`, the switch in `SweepStuckDraftsHandler`, and the index filter in `Configurations.cs`. Miss the middle ones and drafts hang silently. Statuses are stored as text, so renaming one needs a data migration.
- **The sweeper relies on `UpdatedAt`**, which `SunnahDbContext` sets during `SaveChanges`. `ExecuteUpdateAsync` and raw SQL skip it.
- **The Telegram bot token is part of the request URL.** Two settings keep it out of logs and traces: the `System.Net.Http.HttpClient` log level in both appsettings files, and the trace filter in `Program.cs`. Don't loosen either.
- **Only one running copy per bot token.** A second one, even on another machine, gets `409 Conflict` from Telegram.
- **Telegram payloads are anonymous objects serialised to snake_case,** so renaming a C# property there changes the API call.
- **Paths are case-insensitive on Windows.** Deleting `sunnah.sln` once deleted `Sunnah.sln` too.

## Where things are

Read only the part you need.

- [docs/spec.md](docs/spec.md): current behaviour, guarantees, open questions
- [docs/decisions/](docs/decisions/): why it is built this way

## Keeping this file useful

Add a line only for something you couldn't have learned by reading the code. If a line exists because the code is confusing, fix the code and delete the line.
