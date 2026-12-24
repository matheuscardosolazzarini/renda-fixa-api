using System.Globalization;
using System.Net;
using System.Text.Json;
using FixedIncome.Application.Providers;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Infrastructure.Providers;

// Cliente do SGS (Sistema Gerenciador de Séries Temporais) do Banco Central.
// Séries: 12 = CDI (% ao dia), 433 = IPCA (% no mês, datado no dia 1).
public class SgsIndexRateProvider : IIndexRateProvider
{
    public static readonly Uri BaseAddress = new("https://api.bcb.gov.br/");

    private const string DateFormat = "dd/MM/yyyy";

    // A API limita o período das consultas de séries diárias a 10 anos.
    private const int MaxWindowYears = 10;

    private const int MaxErrorBodyLength = 500;

    private const int MaxUnreadableTextLength = 100;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly ILogger<SgsIndexRateProvider> _logger;

    public SgsIndexRateProvider(HttpClient httpClient, ILogger<SgsIndexRateProvider> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<IEnumerable<IndexRate>> FetchAsync(
        IndexType type, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var series = type switch
        {
            IndexType.Cdi => 12,
            IndexType.Ipca => 433,
            _ => throw new ArgumentException("Só há série no SGS para CDI e IPCA.", nameof(type))
        };

        // Período invertido não tem cotação: lista vazia e nenhuma chamada. Cobre a importação
        // incremental quando a última data importada já é a de hoje.
        var rates = new List<IndexRate>();

        // Janelas consecutivas de até 10 anos, sem sobreposição nem lacuna.
        for (var windowStart = from; windowStart <= to;)
        {
            var windowEnd = windowStart.AddYears(MaxWindowYears).AddDays(-1);
            if (windowEnd > to)
            {
                windowEnd = to;
            }

            rates.AddRange(await FetchWindowAsync(type, series, windowStart, windowEnd, cancellationToken));

            windowStart = windowEnd.AddDays(1);
        }

        return rates;
    }

    private async Task<IEnumerable<IndexRate>> FetchWindowAsync(
        IndexType type, int series, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        // O SGS responde 400 quando dataInicial == dataFinal. Para um período de um dia, a consulta
        // começa na véspera e o resultado é filtrado abaixo para manter só o período pedido.
        // R-16 (QA8-16e, 09/11/2026): por curl direto, datas iguais com dados devolveram 200 e sem
        // dados devolveram 404 "Value(s) not found"; o 400 que motivou este contorno (F7) não se
        // reproduziu. O contorno fica porque o 400 pode voltar e o efeito é nulo: o resultado é
        // filtrado ao período pedido.
        var queryFrom = from == to ? from.AddDays(-1) : from;

        var url = $"dados/serie/bcdata.sgs.{series}/dados?formato=json" +
                  $"&dataInicial={Format(queryFrom)}&dataFinal={Format(to)}";

        using var response = await _httpClient.GetAsync(url, cancellationToken);

        // Só o 404 significa período sem dado publicado: o BC responde 404 com "Value(s) not found".
        // Qualquer outro erro (400, 406 por janela acima de 10 anos, 408, 429, 5xx...) é falha
        // real e propaga com status e corpo, para não virar "sem cotações" em silêncio.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return NoQuotes(series, 404, queryFrom, to);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = SgsLogText.Clean(
                await response.Content.ReadAsStringAsync(cancellationToken), MaxErrorBodyLength);

            throw new HttpRequestException(
                $"SGS série {series} respondeu {(int)response.StatusCode} para {FormatForLog(queryFrom)} a {FormatForLog(to)}: {body}",
                null,
                response.StatusCode);
        }

        // Para o mesmo período sem dado, o SGS alterna entre 404 e 200, sempre com o corpo
        // {"erro":{"statusCode":404,...}}. O 200 com esse corpo é a mesma ausência de cotação.
        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        if (IsNotFoundErrorBody(content))
        {
            return NoQuotes(series, 200, queryFrom, to);
        }

        var items = JsonSerializer.Deserialize<List<SgsItem?>>(content, JsonOptions)
                    ?? new List<SgsItem?>();

        // Violação de invariante (CDI negativo, IPCA fora do dia 1) sobe como DomainException:
        // dado inválido da fonte não deve ser gravado nem silenciado.
        // O filtro descarta o que a consulta trouxe fora do período pedido: a cotação da véspera
        // (período de um dia) e, na série mensal do IPCA, o mês anterior que o SGS devolve junto.
        return items
            .Select(item => item ?? throw new FormatException(
                $"SGS série {series} devolveu uma cotação nula para {FormatForLog(queryFrom)} a {FormatForLog(to)}."))
            .Select(item => (Date: ParseDate(item.Data), item.Valor))
            .Where(item => item.Date >= from && item.Date <= to)
            .Select(item => new IndexRate(type, item.Date, ParseValue(item.Valor)))
            .ToList();
    }

    // TryParse com FormatException própria: a das versões que lançam repete o texto recebido sem limpeza.
    private static DateOnly ParseDate(string text) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw Unreadable("uma data", text);

    // Cultura explícita: em pt-BR, "0.36" viraria 36.
    private static decimal ParseValue(string text) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Unreadable("um valor", text);

    private static FormatException Unreadable(string what, string? text) =>
        new($"SGS devolveu {what} que não dá para ler: {SgsLogText.Clean(text, MaxUnreadableTextLength)}");

    private IEnumerable<IndexRate> NoQuotes(int series, int httpStatus, DateOnly from, DateOnly to)
    {
        _logger.LogWarning(
            "SGS série {Series} respondeu {Status} sem dados para {From} a {To}; tratado como sem cotações.",
            series, httpStatus, FormatForLog(from), FormatForLog(to));
        return Array.Empty<IndexRate>();
    }

    private static bool IsNotFoundErrorBody(string content)
    {
        if (!content.AsSpan().TrimStart().StartsWith("{"))
        {
            return false;
        }

        using var document = JsonDocument.Parse(content);
        // O texto começa com "{", então a raiz só pode ser um objeto.
        return document.RootElement.TryGetProperty("erro", out var error)
               && error.ValueKind == JsonValueKind.Object
               && error.TryGetProperty("statusCode", out var status)
               && status.ValueKind == JsonValueKind.Number
               && status.TryGetInt32(out var code)
               && code == 404;
    }

    private static string Format(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    // Datas em log e mensagens de erro em ano-mês-dia, sem depender da cultura do processo.
    private static string FormatForLog(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record SgsItem(string Data, string Valor);
}
