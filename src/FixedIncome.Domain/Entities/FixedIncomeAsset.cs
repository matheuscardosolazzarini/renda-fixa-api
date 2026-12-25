using System.Globalization;
using System.Text;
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

    // RN-26: a conta que cadastrou. Sem setter: o dono nunca muda.
    public Guid OwnerId { get; }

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
        Guid ownerId,
        string name,
        string issuer,
        AssetType assetType,
        IndexType indexType,
        decimal rate,
        DateOnly issueDate,
        DateOnly maturityDate)
    {
        // Sem campo: o dono vem do token, e não do pedido.
        if (ownerId == Guid.Empty)
        {
            throw new DomainException("Não identificamos a conta dona deste investimento.");
        }

        EnsureValid(name, issuer, indexType, rate, issueDate, maturityDate);

        OwnerId = ownerId;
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
        if (IsBlank(name) || name.Length > 120)
        {
            throw new DomainException("Informe um nome com até 120 caracteres.", fields: [nameof(name)]);
        }

        if (IsBlank(issuer) || issuer.Length > 120)
        {
            throw new DomainException("Informe um banco ou emissor com até 120 caracteres.", fields: [nameof(issuer)]);
        }

        if (HasRefusedCharacter(name))
        {
            throw new DomainException("O nome tem um caractere que não pode ser usado. Digite de novo.", fields: [nameof(name)]);
        }

        if (HasRefusedCharacter(issuer))
        {
            throw new DomainException("O banco ou emissor tem um caractere que não pode ser usado. Digite de novo.", fields: [nameof(issuer)]);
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

    // RN-21: texto em que não se vê nada conta como vazio.
    private static bool IsBlank(string? text) =>
        text is null || text.EnumerateRunes().All(rune => Rune.IsWhiteSpace(rune) || IsInvisible(rune));

    // Formato (Cf), U+2800 e os Default_Ignorable_Code_Point que não são Cf.
    private static bool IsInvisible(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format
        || rune.Value is 0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or (>= 0x180B and <= 0x180F) or 0x2065
            or 0x2800 or 0x3164 or (>= 0xFE00 and <= 0xFE0F) or 0xFFA0 or (>= 0xFFF0 and <= 0xFFF8)
            or (>= 0xE0000 and <= 0xE0FFF);

    // RN-21: controle (Cc), separadores de linha e de parágrafo e os que mudam a direção do
    // texto (Bidi_Control). Os demais invisíveis passam, porque os emojis compostos usam alguns.
    private static bool HasRefusedCharacter(string text) =>
        text.EnumerateRunes().Any(rune => Rune.IsControl(rune)
            || rune.Value is 0x2028 or 0x2029 or 0x061C or 0x200E or 0x200F
                or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069));

    public bool IsTaxExempt()
    {
        return AssetType == AssetType.Lci || AssetType == AssetType.Lca;
    }
}
