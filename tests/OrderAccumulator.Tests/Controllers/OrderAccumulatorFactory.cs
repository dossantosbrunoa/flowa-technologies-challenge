using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderAccumulator.Application.Queries;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Persistence.Initialization;
using OrderAccumulator.Tests.Application.Services.Interfaces;

namespace OrderAccumulator.Tests.Controllers;

/// <summary>
/// Application factory for HTTP tests: neither the database nor the FIX acceptor is started. The exposure service
/// answers with <see cref="List"/> and the order history service with <see cref="History"/>, which records the
/// filters it receives in <see cref="Filters"/>.
/// </summary>
public sealed class OrderAccumulatorFactory : WebApplicationFactory<Program>
{
    public Func<CancellationToken, Task<IReadOnlyList<FinancialExposureResult>>> List { get; set; } = _ =>
        Task.FromResult<IReadOnlyList<FinancialExposureResult>>([]);

    public Func<OrderFilter, CancellationToken, Task<OrderHistoryResult>> History { get; set; } = (filter, _) =>
        Task.FromResult(new OrderHistoryResult([], filter.Page, filter.PageSize, 0, 0));

    public List<OrderFilter> Filters { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            foreach (var type in new[] { typeof(DatabaseInitializerHostedService), typeof(FixAcceptorHostedService) })
                services.Remove(services.Single(descriptor =>
                    descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == type));
            services.AddScoped<IFinancialExposureService>(_ => new StubFinancialExposureService(token => List(token)));
            services.AddScoped<IOrderHistoryService>(_ => new StubOrderHistoryService((filter, token) =>
            {
                Filters.Add(filter);
                return History(filter, token);
            }));
        });
}
