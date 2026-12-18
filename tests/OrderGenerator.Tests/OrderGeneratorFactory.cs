using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderGenerator.Infrastructure.Fix.Sessions;

namespace OrderGenerator.Tests;

/// <summary>
/// Application factory for HTTP tests: the FIX initiator is removed so these tests never try to
/// connect to 127.0.0.1:9878 (which could reach a locally running OrderAccumulator).
/// </summary>
public class OrderGeneratorFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            var fixInitiator = services.Single(descriptor =>
                descriptor.ServiceType == typeof(IHostedService) &&
                descriptor.ImplementationType == typeof(FixInitiatorHostedService));
            services.Remove(fixInitiator);
        });
}
