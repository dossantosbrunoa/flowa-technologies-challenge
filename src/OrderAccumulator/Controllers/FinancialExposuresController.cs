using Microsoft.AspNetCore.Mvc;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Controllers.Contracts;

namespace OrderAccumulator.Controllers;

[ApiController]
[Route("api/exposures")]
public sealed class FinancialExposuresController(IFinancialExposureService exposureService) : ControllerBase
{
    private const string ProblemJson = "application/problem+json";

    /// <summary>Returns the saved exposure of every symbol.</summary>
    [HttpGet]
    [EndpointDescription("Returns the saved financial exposure of every symbol, ordered by symbol name. Read only: it does not wait for the orders being processed and shows the last committed value.")]
    [ProducesResponseType<IReadOnlyList<FinancialExposureResponse>>(StatusCodes.Status200OK, "application/json",
        Description = "One item per symbol. currentExposure is negative when the accepted sells exceed the buys; utilizationPercentage goes from 0 to 100 and is not rounded.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, ProblemJson,
        Description = "The exposure could not be read. No internal details are returned.")]
    public async Task<IReadOnlyList<FinancialExposureResponse>> List(CancellationToken cancellationToken) =>
        (await exposureService.ListAsync(cancellationToken))
            .Select(exposure => new FinancialExposureResponse(
                exposure.Symbol, exposure.CurrentExposure, exposure.Limit, exposure.UtilizationPercentage))
            .ToArray();
}
