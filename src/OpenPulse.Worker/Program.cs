using OpenPulse.Application;
using OpenPulse.Infrastructure;
using OpenPulse.Infrastructure.Configuration;
using OpenPulse.Worker;

DotEnvLoader.LoadIfPresent();

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
    options.UseUtcTimestamp = true;
    options.SingleLine = true;
});

builder.Services.Configure<WorkerOptions>(
    builder.Configuration.GetSection(WorkerOptions.SectionName));
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<MonitorSchedulerService>();

var host = builder.Build();
await host.RunAsync();
