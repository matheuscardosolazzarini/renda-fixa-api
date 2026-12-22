using System.ComponentModel.DataAnnotations;

namespace FixedIncome.Application.DTOs;

public record CreateAssetRequest(
    string Name,
    string Issuer,
    string AssetType,
    string IndexType,
    [Required] decimal? Rate,
    [Required] DateOnly? IssueDate,
    [Required] DateOnly? MaturityDate);
