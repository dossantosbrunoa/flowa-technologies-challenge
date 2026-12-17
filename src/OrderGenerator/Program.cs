var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => "Healthy");

app.Run();

// Exposes the implicit Program class to integration tests (WebApplicationFactory).
public partial class Program;
