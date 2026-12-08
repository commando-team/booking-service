using MassTransit;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Enrichers.Span;
using Serilog.Events;
using Serilog.Formatting.Json;
using Shared.Correlation;
using Worker.Services;
using Worker.Telemetry;
using Worker.Workers;

try
{
    BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
}
catch (BsonSerializationException)
{
    // The test host can load API and Worker in the same process.
}

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithSpan()
    .Enrich.WithProperty("Service", "Worker")
    .WriteTo.Console(new JsonFormatter())
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, lc) => lc
    .ReadFrom.Configuration(builder.Configuration)
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithSpan()
    .Enrich.WithProperty("Service", "Worker")
    .WriteTo.Console(new JsonFormatter()));

var connectionString = builder.Configuration.GetConnectionString("Mongo")
                       ?? builder.Configuration["ConnectionStrings:Mongo"]
                       ?? "mongodb://localhost:27017";

builder.Services.AddSingleton<IMongoDatabase>(_ => new MongoClient(connectionString).GetDatabase("booking-service"));

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("Worker"))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddMeter(WorkerMetrics.MeterName)
        .AddMeter("MassTransit")
        .AddMeter("System.Runtime")
        .AddPrometheusExporter())
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation();
        tracing.AddSource(ExpiredBookingsWorker.ActivitySourceName);
        tracing.AddSource("MassTransit");
        tracing.AddSource("MongoDB.Driver");

        var tracingOtlpEndpoint = builder.Configuration["OTLP_ENDPOINT"];
        if (!string.IsNullOrEmpty(tracingOtlpEndpoint))
        {
            tracing.AddOtlpExporter(options => options.Endpoint = new Uri(tracingOtlpEndpoint));
        }
    });

builder.Services.AddScoped(typeof(CorrelationIdPublishFilter<>));
builder.Services.AddScoped(typeof(CorrelationIdSendFilter<>));
builder.Services.AddScoped(typeof(CorrelationIdConsumeFilter<>));

builder.Services.AddMassTransit(x =>
{
    x.UsingRabbitMq((context, cfg) =>
    {
        var rabbitHost = builder.Configuration["RabbitMQ:Host"] ?? "localhost";
        var rabbitPort = builder.Configuration.GetValue<ushort>("RabbitMQ:Port", 5672);
        var rabbitUser = builder.Configuration["RabbitMQ:Username"] ?? "guest";
        var rabbitPass = builder.Configuration["RabbitMQ:Password"] ?? "guest";
        cfg.Host(rabbitHost, rabbitPort, "/", h =>
        {
            h.Username(rabbitUser);
            h.Password(rabbitPass);
        });
        cfg.UseMessageRetry(r => r.Immediate(2));
        cfg.UsePublishFilter(typeof(CorrelationIdPublishFilter<>), context);
        cfg.UseSendFilter(typeof(CorrelationIdSendFilter<>), context);
        cfg.UseConsumeFilter(typeof(CorrelationIdConsumeFilter<>), context);
        cfg.ConfigureEndpoints(context);
    });
});

builder.Services.AddSingleton<ILeaseLockService, MongoLeaseLockService>();
builder.Services.AddHostedService<ExpiredBookingsWorker>();

builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapPrometheusScrapingEndpoint();
app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/readyz", new HealthCheckOptions { Predicate = _ => false });

app.Run();

public sealed class WorkerProgram;
