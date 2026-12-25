using FixedIncome.Api.Authentication;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.UseCases;
using Microsoft.AspNetCore.Mvc;

namespace FixedIncome.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PortfolioController : ControllerBase
{
    private readonly IGetPortfolioSummaryUseCase _getPortfolioSummaryUseCase;

    public PortfolioController(IGetPortfolioSummaryUseCase getPortfolioSummaryUseCase)
    {
        _getPortfolioSummaryUseCase = getPortfolioSummaryUseCase;
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<PortfolioSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<PortfolioSummaryResponse>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<PortfolioSummaryResponse>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<PortfolioSummaryResponse>), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetSummary([FromQuery] DateOnly? referenceDate, CancellationToken cancellationToken = default)
    {
        var response = await _getPortfolioSummaryUseCase.ExecuteAsync(User.GetAccountId(), referenceDate, cancellationToken);
        return StatusCode(response.StatusCode, response);
    }
}
