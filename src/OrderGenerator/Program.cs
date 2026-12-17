using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using OrderGenerator.Application.Orders;
using OrderGenerator.Controllers;
using OrderGenerator.Controllers.Json;
using OrderGenerator.Controllers.OpenApi;
using OrderGenerator.Infrastructure.Simulation;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers(options =>
    {
        // Report validation errors using the JSON property names (camelCase).
        options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
    })
    .ConfigureApiBehaviorOptions(options =>
        options.InvalidModelStateResponseFactory = InvalidRequestResponse.Create)
    .AddJsonOptions(options =>
    {
        ApiJsonSerializerOptions.Apply(options.JsonSerializerOptions);
        // Do not echo deserializer messages to clients.
        options.AllowInputFormatterExceptionMessages = false;
    });

builder.Services.AddProblemDetails();
// The OpenAPI generator reads these options; keep them identical to the MVC ones.
builder.Services.ConfigureHttpJsonOptions(options => ApiJsonSerializerOptions.Apply(options.SerializerOptions));
builder.Services.AddOpenApi(options => options
    .AddSchemaTransformer<ContractSchemaTransformer>()
    .AddDocumentTransformer<RequiredPropertiesTransformer>());

builder.Services.Configure<OrderSimulationOptions>(
    builder.Configuration.GetSection(OrderSimulationOptions.SectionName));
builder.Services.AddSingleton<IOrderSubmissionGateway, SimulatedOrderSubmissionGateway>();
builder.Services.AddScoped<OrderSubmissionService>();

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
