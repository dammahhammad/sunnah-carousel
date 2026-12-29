# Sunnah

Creates a hadith carousel for Instagram every day, sends it to you on Telegram for approval, and publishes it through Buffer once you approve.

Each carousel has four or five 1080×1350 slides: a hook, the hadith word for word, a short reflection, and the source. An LLM writes the hook, reflection and caption. It never writes the hadith text.

> **Status:** the code builds, its tests pass and the database is set up, but it has not run end to end yet.

## Quick start

You need the .NET 10 SDK (in Visual Studio, that means 2026 or later), PowerShell 7, the `dotnet-ef` 10.x tool, and PostgreSQL 17 or later (installed, or in Docker with the compose file).

1. **Start the database.**
   With Docker, first create a `.env` file next to `docker-compose.yml` containing `POSTGRES_PASSWORD=` and a password of your own. Git ignores that file.
   ```
   docker compose up -d postgres
   ```
   With an installed PostgreSQL, create the login and database once, with a password of your own:
   ```
   psql -U postgres -c "CREATE ROLE sunnah LOGIN PASSWORD 'your-password'" -c "CREATE DATABASE sunnah OWNER sunnah"
   ```
2. **Build.**
   ```
   dotnet build Sunnah.sln
   ```
3. **Install the browser that renders slides.** Once per machine.
   ```
   pwsh src/Sunnah.Api/bin/Debug/net10.0/playwright.ps1 install chromium
   ```
4. **Set the secrets** listed under [Configuration](#configuration). The app refuses to start while one is missing. The migration in the next step only needs the connection string.
5. **Create and apply the first migration.** Skip the first command if `src/Sunnah.Infrastructure/Persistence/Migrations` already exists.
   ```
   dotnet ef migrations add Initial --project src/Sunnah.Infrastructure --startup-project src/Sunnah.Api --output-dir Persistence/Migrations
   dotnet ef database update --project src/Sunnah.Infrastructure --startup-project src/Sunnah.Api
   ```
6. **Run it** and open <https://localhost:7299/hangfire>. Jobs are off by default, so nothing is generated and nothing costs money.
   ```
   dotnet run --project src/Sunnah.Api
   ```
   To make a carousel, set `AppMode` to `Production` in [appsettings.json](src/Sunnah.Api/appsettings.json), restart, and trigger `daily-carousel`. In `Production`, a daily run missed today starts by itself, and unfinished jobs continue. Set it back to `Development` afterwards.

## Configuration

Keys and the connection string go in user secrets, never in `appsettings.json`. In Visual Studio, right-click **Sunnah.Api**, choose **Manage User Secrets**, and paste this with your values. In the connection string, use the database password you chose in step 1.

```json
{
  "Postgres": {
    "ConnectionString": "Host=localhost;Port=5432;Database=sunnah;Username=sunnah;Password=your-password"
  },
  "SunnahSource": {
    "ApiKey": ""
  },
  "Gemini": {
    "ApiKey": ""
  },
  "R2": {
    "AccountId": "",
    "AccessKeyId": "",
    "SecretAccessKey": "",
    "Bucket": ""
  },
  "Telegram": {
    "BotToken": "",
    "ApproverUserId": 0
  },
  "Buffer": {
    "AccessToken": "",
    "OrganizationId": "",
    "ChannelId": ""
  }
}
```

They are read into the [AppSettings](src/Sunnah.Infrastructure/AppSettings.cs) class. User secrets only load in development. Elsewhere, use environment variables with `__` in place of `:`, for example `Telegram__BotToken`.

| Key | Where it comes from |
|---|---|
| `Postgres:ConnectionString` | Your PostgreSQL server |
| `SunnahSource:ApiKey` | Your sunnahsource.org dashboard ([API docs](docs/sunnahsource-hadith-api-docs.md)). A sunnah.com key does not work |
| `Gemini:ApiKey` | Google AI Studio; used for both text and images. Image generation has no free tier, so the project needs billing turned on |
| `R2:AccountId`, `R2:AccessKeyId`, `R2:SecretAccessKey`, `R2:Bucket` | Cloudflare R2 |
| `Telegram:BotToken` | @BotFather. Send your bot `/start` so it can message you |
| `Telegram:ApproverUserId` | Your numeric Telegram user ID; only this account can approve |
| `Buffer:AccessToken`, `Buffer:OrganizationId`, `Buffer:ChannelId` | Buffer. The queries that list the IDs are in the comments on `BufferSettings` in `AppSettings.cs` |

`AppMode` is `Development` (no jobs run) or `Production`. **A server must set it to `Production`**, for example with the environment variable `AppMode=Production`, or nothing is ever posted.

The daily time (`Carousel:Cron`, `Carousel:TimeZone`) and other non-secret settings are in [appsettings.json](src/Sunnah.Api/appsettings.json). The default is 06:00 UTC. `SunnahSource:Collections` there lists the hadith collections to pick from; remove a line to stop using one. So is each service's address (`BaseUrl`, `GraphqlUrl`, `UploadUrl`); the same name in user secrets overrides it.

## Commands

| Command | What it does |
|---|---|
| `dotnet build Sunnah.sln` | Builds everything; warnings fail the build |
| `dotnet test Sunnah.sln` | Runs all tests; no database or API keys needed |
| `docker compose up -d postgres` | Starts the local database |

| Endpoint | What it does |
|---|---|
| `GET /drafts` | Lists the latest drafts, newest first (`?limit=`, 30 by default, at most 100) |
| `GET /drafts/{id}` | One draft with its text, slides and change requests. Image links last 15 minutes |
| `POST /drafts/today` | Queues today's run. It waits while jobs are off |

These only answer requests from the same machine. In development, `/scalar` shows their docs and lets you try them.

While it runs, `/hangfire` shows the jobs (local requests only), `/health/live` shows the process is up, and `/health/ready` shows it can reach the database.

## Architecture

```
Domain  ←  Application  ←  Infrastructure  ←  Api
```

- **Domain:** the carousel, its status rules and the word-for-word guarantee. No packages.
- **Application:** one handler per use case, and an interface for each outside service.
- **Infrastructure:** PostgreSQL, Hangfire jobs, and adapters for sunnahsource.org, Gemini, Playwright, R2, Telegram and Buffer.
- **Api:** the host.

[docs/spec.md](docs/spec.md) describes how it behaves. The reasons behind it are recorded as decisions:

| | Decision |
|---|---|
| [001](docs/decisions/001-telegram-for-approval.md) | Telegram, with polling, for approval |
| [002](docs/decisions/002-llm-never-writes-hadith-text.md) | The LLM never writes hadith text |
| [003](docs/decisions/003-publish-at-most-once.md) | Publish at most once |
| [005](docs/decisions/005-hangfire-with-sweeper-no-outbox.md) | Hangfire with a sweeper, no outbox |
| [006](docs/decisions/006-clean-architecture-plain-handlers.md) | Clean Architecture with plain handlers |

## Contributing

1. For anything beyond a small fix, agree on the change to [docs/spec.md](docs/spec.md) before writing code.
2. Add a test for new logic, and run `dotnet test Sunnah.sln`.
3. Record decisions that would be expensive to reverse in `docs/decisions/`, using the next number. Don't rewrite an old one; add a new one that supersedes it.

[CLAUDE.md](CLAUDE.md) holds the rules for AI agents. They are worth a read for people too.
