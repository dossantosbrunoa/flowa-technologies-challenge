using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Infrastructure.Extensions;

var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddOrderProcessing()
    // Before the FIX acceptor: hosted services start in order, and no order may arrive without the database.
    .AddPersistence(builder.Configuration)
    .AddFixAcceptor(builder.Configuration);

var host = builder.Build();
host.Run();
