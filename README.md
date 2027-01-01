# Sunnah

Picks a hadith every day and asks you on Telegram whether to use it. If you accept, it creates an Instagram carousel, sends you the preview for approval, and publishes it through Buffer once you approve. If you reject the hadith, it sends another one.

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
4. **Set up the login** as described under [Login](#login), and **set the secrets** listed under [Configuration](#configuration). The app refuses to start while one is missing. The migration in the next step only needs the connection string.
5. **Create and apply the first migration.** Skip the first command if `src/Sunnah.Infrastructure/Persistence/Migrations` already exists.
   ```
   dotnet ef migrations add Initial --project src/Sunnah.Infrastructure --startup-project src/Sunnah.Api --output-dir Persistence/Migrations
   dotnet ef database update --project src/Sunnah.Infrastructure --startup-project src/Sunnah.Api
   ```
6. **Run it**, open <https://localhost:7299> and sign in. Use the `https` address; sign-in does not work over `http`. Jobs are off by default, so nothing is generated and nothing costs money.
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
  },
  "Auth0": {
    "Domain": "your-tenant.eu.auth0.com",
    "ClientId": ""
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
| `Auth0:Domain`, `Auth0:ClientId` | Your Auth0 application's settings, see [Login](#login). The domain goes in without `https://`. Neither is a secret, and no client secret is needed |

`AppMode` is `Development` (no jobs run) or `Production`. **A server must set it to `Production`**, for example with the environment variable `AppMode=Production`, or nothing is ever posted.

The daily time (`Carousel:Cron`, `Carousel:TimeZone`) and other non-secret settings are in [appsettings.json](src/Sunnah.Api/appsettings.json). The default is 06:00 UTC. `SunnahSource:Collections` there lists the hadith collections to pick from; remove a line to stop using one. So is each service's address (`BaseUrl`, `GraphqlUrl`, `UploadUrl`); the same name in user secrets overrides it.

## Login

Every page except the health checks and `/logout` needs a sign-in through [Auth0](https://auth0.com). **The app lets in every account in the Auth0 tenant, so nobody else may be able to create one.** Step 3 takes care of that.

1. Use a tenant only for this app. In a shared one, users of your other apps could sign in here too.
2. Create an application of type **Regular Web Application**. In its settings:
   - Allowed Callback URLs: `https://localhost:7299/callback`
   - Allowed Logout URLs: `https://localhost:7299/hangfire`
   - Advanced Settings > Grant Types: **Implicit** is ticked

   When the app gets another address, add the same two paths for it.
3. Close sign-up:
   - Authentication > Database > your connection: turn on **Disable Sign Ups**.
   - Authentication > Social: turn Google, and any other, off for this application. Otherwise anyone with a Google account gets in.
4. Create your own user under User Management > Users, with a strong password.

You stay signed in for 14 days, renewed as you use the app. Removing a user in Auth0 doesn't end a session they already have.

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

In development, `/scalar` shows their docs and lets you try them.

While it runs, `/hangfire` shows the jobs and `/logout` signs you out. `/health/live` shows the process is up and `/health/ready` shows it can reach the database; these two open without signing in.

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
