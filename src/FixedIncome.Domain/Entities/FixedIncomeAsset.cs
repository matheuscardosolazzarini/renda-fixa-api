using FixedIncome.Domain.Common;
using FixedIncome.Domain.Enums;

namespace FixedIncome.Domain.Entities;

public class FixedIncomeAsset : BaseEntity
{
    // RN-19: teto de negócio inclusivo por indexador, bem abaixo do limite da coluna rate,
    // numeric(18,6), que continua como trava técnica no banco.
    public const decimal PreFixedRateLimit = 100m;
    public const decimal IpcaRateLimit = 100m;
    public const decimal CdiRateLimit = 500m;
    public const int RateDecimalPlaces = 6;

    // Stryker disable once String : valor inicial sempre sobrescrito pelo construtor público e, na materialização do EF, pela coluna name (IsRequired); não é observável
    public string Name { get; private set; } = string.Empty;
    // Stryker disable once String : valor inicial sempre sobrescrito pelo construtor público e, na materialização do EF, pela coluna issuer (IsRequired); não é observável
    public string Issuer { get; private set; } = string.Empty;
    public AssetType AssetType { get; private set; }
    public IndexType IndexType { get; private set; }
    public decimal Rate { get; private set; }
    public DateOnly IssueDate { get; private set; }
    public DateOnly MaturityDate { get; private set; }

    public FixedIncomeAsset(
        string name,
        string issuer,
        AssetType assetType,
        IndexType indexType,
        decimal rate,
        DateOnly issueDate,
        DateOnly maturityDate)
    {
        EnsureValid(name, issuer, indexType, rate, issueDate, maturityDate);

        Name = name;
        Issuer = issuer;
        AssetType = assetType;
        IndexType = indexType;
        Rate = rate;
        IssueDate = issueDate;
        MaturityDate = maturityDate;
    }

    // Construtor privado sem parâmetros, para materialização pelo EF Core.
    private FixedIncomeAsset()
    {
    }

    // RN-06: título com aportes não pode ter IssueDate nem MaturityDate alteradas, pois
    // isso tornaria retroativamente inválido um aporte que era válido no momento do
    // registro. AssetType e IndexType não são alteráveis por decisão de escopo: mudar a
    // natureza do título equivale a criar outro. O parâmetro hasPositions vem do caso de
    // uso, que consulta o repositório — a entidade não tem acesso ao banco, mas a decisão
    // de bloquear a alteração permanece no domínio.
    public void Update(
        string name,
        string issuer,
        decimal rate,
        DateOnly issueDate,
        DateOnly maturityDate,
        bool hasPositions)
    {
        if (hasPositions && (issueDate != IssueDate || maturityDate != MaturityDate))
        {
            throw new DomainException("Este investimento tem depósitos, então a emissão e o vencimento não podem mudar.",
                fields: [nameof(issueDate), nameof(maturityDate)]);
        }

        EnsureValid(name, issuer, IndexType, rate, issueDate, maturityDate);

        Name = name;
        Issuer = issuer;
        Rate = rate;
        IssueDate = issueDate;
        MaturityDate = maturityDate;
    }

    private static void EnsureValid(
        string name,
        string issuer,
        IndexType indexType,
        decimal rate,
        DateOnly issueDate,
        DateOnly maturityDate)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
        {
            throw new DomainException("Informe um nome com até 120 caracteres.", fields: [nameof(name)]);
        }

        if (string.IsNullOrWhiteSpace(issuer) || issuer.Length > 120)
        {
            throw new DomainException("Informe um banco ou emissor com até 120 caracteres.", fields: [nameof(issuer)]);
        }

        if (rate <= 0)
        {
            throw new DomainException("A taxa precisa ser maior que zero.", fields: [nameof(rate)]);
        }

        var rateLimit = indexType switch
        {
            IndexType.PreFixed => (Limit: PreFixedRateLimit, Suffix: "% ao ano"),
            IndexType.Ipca => (IpcaRateLimit, Suffix: "% ao ano acima da inflação (IPCA)"),
            IndexType.Cdi => (CdiRateLimit, Suffix: "% do CDI"),
            // IndexType inválido é recusado pela API; o domínio não inventa teto para ele.
            _ => ((decimal Limit, string Suffix)?)null
        };

        if (rateLimit is { } ceiling && rate > ceiling.Limit)
        {
            throw new DomainException(
                $"A taxa pode ser no máximo {PtBrText.Number(ceiling.Limit)}{ceiling.Suffix}.",
                fields: [nameof(rate)]);
        }

        if (decimal.Round(rate, RateDecimalPlaces) != rate)
        {
            throw new DomainException($"A taxa pode ter no máximo {RateDecimalPlaces} casas decimais.", fields: [nameof(rate)]);
        }

        if (maturityDate <= issueDate)
        {
            throw new DomainException("O vencimento precisa ser depois da emissão.", fields: [nameof(maturityDate)]);
        }
    }

    public bool IsTaxExempt()
    {
        return AssetType == AssetType.Lci || AssetType == AssetType.Lca;
    }
}
