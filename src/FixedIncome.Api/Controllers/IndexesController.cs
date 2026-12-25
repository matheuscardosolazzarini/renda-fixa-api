using System.ComponentModel.DataAnnotations;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FixedIncome.Api.Controllers;

// RN-25: pública, só tem dado de mercado.
[AllowAnonymous]
[ApiController]
[Route("api/[controller]")]
public class IndexesController : ControllerBase
{
    private readonly IGetIndexRatesUseCase _getIndexRatesUseCase;
    private readonly IGetIndexAccumulationUseCase _getIndexAccumulationUseCase;
    private readonly IGetIndexMonthlyVariationUseCase _getIndexMonthlyVariationUseCase;

    public IndexesController(
        IGetIndexRatesUseCase getIndexRatesUseCase,
        IGetIndexAccumulationUseCase getIndexAccumulationUseCase,
        IGetIndexMonthlyVariationUseCase getIndexMonthlyVariationUseCase)
    {
        _getIndexRatesUseCase = getIndexRatesUseCase;
        _getIndexAccumulationUseCase = getIndexAccumulationUseCase;
        _getIndexMonthlyVariationUseCase = getIndexMonthlyVariationUseCase;
    }

    // [Required] em DateOnly? faz o [ApiController] responder 400 antes de o método ser chamado,
    // por isso o acesso a .Value é seguro. Em DateOnly sem ? a ausência não geraria erro.
    [HttpGet("{indexType}")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<IndexRateResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<IndexRateResponse>>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<IndexRateResponse>>), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetRates(
        IndexType indexType,
        [FromQuery, Required] DateOnly? from,
        [FromQuery, Required] DateOnly? to)
    {
        if (IsNotInformedByName(indexType))
        {
            var invalid = UnsupportedIndexType.Response<IEnumerable<IndexRateResponse>>();
            return StatusCode(invalid.StatusCode, invalid);
        }

        var response = await _getIndexRatesUseCase.ExecuteAsync(indexType, from!.Value, to!.Value);
        return StatusCode(response.StatusCode, response);
    }

    [HttpGet("{indexType}/accumulated")]
    [ProducesResponseType(typeof(ApiResponse<IndexAccumulationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<IndexAccumulationResponse>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<IndexAccumulationResponse>), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetAccumulated(
        IndexType indexType,
        [FromQuery, Required] DateOnly? from,
        [FromQuery, Required] DateOnly? to)
    {
        if (IsNotInformedByName(indexType))
        {
            var invalid = UnsupportedIndexType.Response<IndexAccumulationResponse>();
            return StatusCode(invalid.StatusCode, invalid);
        }

        var response = await _getIndexAccumulationUseCase.ExecuteAsync(indexType, from!.Value, to!.Value);
        return StatusCode(response.StatusCode, response);
    }

    [HttpGet("{indexType}/monthly")]
    [ProducesResponseType(typeof(ApiResponse<IndexMonthlyVariationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<IndexMonthlyVariationResponse>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<IndexMonthlyVariationResponse>), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetMonthly(
        IndexType indexType,
        [FromQuery, Required] DateOnly? from,
        [FromQuery, Required] DateOnly? to)
    {
        if (IsNotInformedByName(indexType))
        {
            var invalid = UnsupportedIndexType.Response<IndexMonthlyVariationResponse>();
            return StatusCode(invalid.StatusCode, invalid);
        }

        var response = await _getIndexMonthlyVariationUseCase.ExecuteAsync(indexType, from!.Value, to!.Value);
        return StatusCode(response.StatusCode, response);
    }

    // O binder de enum aceita o número do valor (Enum.TryParse aceita dígitos), mas a API só
    // documenta o nome: o número também é rejeitado no corpo das demais rotas.
    private bool IsNotInformedByName(IndexType indexType)
    {
        var rawValue = Request.RouteValues["indexType"] as string;

        return !string.Equals(Enum.GetName(indexType), rawValue?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
