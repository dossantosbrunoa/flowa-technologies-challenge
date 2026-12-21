using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services;
using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Persistence.Initialization;
using OrderAccumulator.Tests.Application.Services;

namespace OrderAccumulator.Tests.Controllers;

/// <summary>
/// Application factory for HTTP tests: neither the database nor the FIX acceptor is started, and the
/// exposure service answers with <see cref="List"/>.
/// </summary>
public sealed class OrderAccumulatorFactory : WebApplicationFactory<Program>
{
    public Func<CancellationToken, Task<IReadOnlyList<FinancialExposureResult>>> List { get; set; } = _ =>
        Task.FromResult<IReadOnlyList<FinancialExposureResult>>([]);

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            foreach (var type in new[] { typeof(DatabaseInitializerHostedService), typeof(FixAcceptorHostedService) })
                services.Remove(services.Single(descriptor =>
                    descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == type));
            services.AddScoped<IFinancialExposureService>(_ => new StubFinancialExposureService(token => List(token)));
        });
}
