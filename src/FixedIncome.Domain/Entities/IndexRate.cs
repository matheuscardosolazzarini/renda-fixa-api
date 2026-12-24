using System.Globalization;
using FixedIncome.Domain.Common;
using FixedIncome.Domain.Enums;

namespace FixedIncome.Domain.Entities;

// Cotação de um indexador como publicada pelo Banco Central: % ao dia para o CDI (série 12)
// e % no mês para o IPCA (série 433). A checagem de que a data do CDI é dia útil fica no
// caso de uso de importação, porque a entidade não conhece o calendário.
public class IndexRate : BaseEntity
{
    // Início das séries do CDI e do IPCA: a importação parte daqui e não há dado anterior.
    public static readonly DateOnly SeriesStart = new(2020, 1, 1);

    // Faixa plausível, com os limites inclusivos: barra o absurdo vindo da fonte, não todo erro. Os
    // extremos cobrem as séries 12 e 433 inteiras do SGS, e não só o período importado.
    public const decimal MinimumCdi = 0m;
    public const decimal MaximumCdi = 5m;
    public const decimal MinimumIpca = -10m;
    public const decimal MaximumIpca = 100m;

    public IndexType IndexType { get; private set; }
    public DateOnly ReferenceDate { get; private set; }
    public decimal Value { get; private set; }

    public IndexRate(IndexType indexType, DateOnly referenceDate, decimal value)
    {
        switch (indexType)
        {
            case IndexType.Cdi:
                // O CDI diário não é negativo.
                if (value < MinimumCdi)
                {
                    throw Refused("O valor do CDI não pode ser negativo.", indexType, referenceDate, value);
                }

                if (value > MaximumCdi)
                {
                    throw Refused(
                        "O valor do CDI está fora da faixa aceita, de 0% a 5% ao dia.", indexType, referenceDate, value);
                }

                break;

            case IndexType.Ipca:
                // O IPCA é mensal e identificado pelo primeiro dia do mês; pode ser negativo (deflação).
                if (referenceDate.Day != 1)
                {
                    throw new DomainException("A data de referência do IPCA deve ser o primeiro dia do mês.");
                }

                if (value < MinimumIpca || value > MaximumIpca)
                {
                    throw Refused(
                        "O valor do IPCA está fora da faixa aceita, de -10% a 100% no mês.", indexType, referenceDate, value);
                }

                break;

            default:
                throw new DomainException("Só há cotação para CDI e IPCA.");
        }

        IndexType = indexType;
        ReferenceDate = referenceDate;
        Value = value;
    }

    // Construtor privado sem parâmetros, para materialização pelo EF Core.
    private IndexRate()
    {
    }

    // Quem opera precisa saber qual cotação conferir na fonte: a consulta inteira é recusada por causa dela.
    private static DomainException Refused(string message, IndexType indexType, DateOnly referenceDate, decimal value) =>
        new(message, string.Create(
            CultureInfo.InvariantCulture, $"Cotação recusada de {indexType} para {referenceDate:yyyy-MM-dd}: {value}."));
}
