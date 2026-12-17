using OrderAccumulator.Infrastructure.Fix;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddFixAcceptor(builder.Configuration);

var host = builder.Build();
host.Run();
