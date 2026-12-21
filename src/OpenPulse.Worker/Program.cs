using OpenPulse.Application;
using OpenPulse.Infrastructure;
using OpenPulse.Infrastructure.Configuration;
using OpenPulse.Worker;

DotEnvLoader.LoadIfPresent();

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddSimpleConsole(options =>
    {
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
        options.UseUtcTimestamp = true;
        options.SingleLine = true;
    });
}
else
{
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = false;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        options.UseUtcTimestamp = true;
    });
}

builder.Services.Configure<WorkerOptions>(
    builder.Configuration.GetSection(WorkerOptions.SectionName));
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

if (builder.Environment.IsProduction())
{
    builder.Services
        .AddOptions<DatabaseOptions>()
        .Validate(
            db => !string.IsNullOrWhiteSpace(db.ConnectionString) &&
                  !db.ConnectionString.Contains("change_me", StringComparison.OrdinalIgnoreCase) &&
                  !db.ConnectionString.Contains("replace_with_", StringComparison.OrdinalIgnoreCase),
            "Database connection string must be configured with a non-placeholder password in Production.")
        .ValidateOnStart();
}

builder.Services.AddHostedService<MonitorSchedulerService>();

var host = builder.Build();
await host.RunAsync();
