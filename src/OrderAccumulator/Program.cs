using OrderAccumulator.Infrastructure.Extensions;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddOrderAccumulator(builder.Configuration);

var host = builder.Build();
host.Run();
