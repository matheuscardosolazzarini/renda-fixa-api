using System.ComponentModel.DataAnnotations;

namespace FixedIncome.Application.DTOs;

public record UpdateAssetRequest(
    string Name,
    string Issuer,
    [Required] decimal? Rate,
    [Required] DateOnly? IssueDate,
    [Required] DateOnly? MaturityDate);
