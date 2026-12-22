using System.ComponentModel.DataAnnotations;

namespace FixedIncome.Application.DTOs;

public record CreatePositionRequest(
    [Required] Guid? AssetId,
    [Required] decimal? InvestedAmount,
    [Required] DateOnly? ApplicationDate);
