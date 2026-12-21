using OrderAccumulator.Controllers.Extensions;
using OrderAccumulator.Infrastructure.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOrderAccumulatorApi()
    .AddOrderAccumulator(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    // API documentation is exposed only in Development.
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "OrderAccumulator API v1"));
}

app.MapControllers();

// The HTTP server is the last hosted service to start, so it only opens with an initialized database.
app.Run();
