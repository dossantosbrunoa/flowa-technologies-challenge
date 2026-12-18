using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Infrastructure.Extensions;

var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddOrderProcessing(builder.Configuration)
    .AddFixAcceptor(builder.Configuration);

var host = builder.Build();
host.Run();
