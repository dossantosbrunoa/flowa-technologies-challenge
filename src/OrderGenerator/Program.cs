using OrderGenerator.Application.Orders;
using OrderGenerator.Controllers;
using OrderGenerator.Infrastructure.Fix;
using OrderGenerator.Infrastructure.Simulation;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOrderGeneratorApi()
    .AddOrderSubmission()
    .AddSimulatedOrderGateway(builder.Configuration)
    .AddFixInitiator(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // API documentation is exposed only in Development.
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "OrderGenerator API v1"));
}

app.MapGet("/health", () => "Healthy");
app.MapControllers();

app.Run();

// Exposes the implicit Program class to integration tests (WebApplicationFactory).
public partial class Program;
