using Hangfire;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Serilog;
using Sunnah.Api;
using Sunnah.Application;
using Sunnah.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, logger) => logger.ReadFrom.Configuration(context.Configuration).Enrich.FromLogContext());

builder.Services
    .AddApplication(builder.Configuration)
    .AddInfrastructure(builder.Configuration);

var runJobs = builder.Configuration.Get<AppSettings>()?.AppMode == AppMode.Production;
if (runJobs) builder.Services.AddHangfireServer();

builder.Services.AddOpenApi();
builder.Services.AddDraftEndpoints();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddHealthChecks()
    .AddNpgSql(builder.Configuration.GetPostgresConnectionString(), tags: ["ready"]);

var otlp = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("sunnah"))
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation()
            // The Telegram bot token is part of its URL path, so those calls are never traced.
            .AddHttpClientInstrumentation(o => o.FilterHttpRequestMessage = r => r.RequestUri?.Host != "api.telegram.org")
            .AddNpgsql();
        if (otlp) tracing.AddOtlpExporter();
    })
    .WithMetrics(metrics =>
    {
        metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation();
        if (otlp) metrics.AddOtlpExporter();
    });

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapDraftEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(); // API docs at /scalar
}

// Local requests only (Hangfire's default). Put it behind real auth before exposing the app.
app.UseHangfireDashboard("/hangfire");

app.Services.RegisterRecurringJobs();
if (!runJobs) app.Logger.LogWarning("Jobs are off: anything queued waits until AppMode is Production.");

app.Run();
