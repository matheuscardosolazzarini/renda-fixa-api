using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using FixedIncome.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Xunit.Sdk;

namespace FixedIncome.Api.Tests;

// RN-21: a mensagem de um 4xx é mostrada como está a uma pessoa leiga. Estas regras acusam o que só
// faz sentido para quem programa.
internal static class ErrorMessageRules
{
    private static readonly (string Rule, Regex Pattern)[] Patterns =
    [
        ("GUID", new(@"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")),
        ("data ou mês em ISO", new(@"\b\d{4}-\d{2}(-\d{2})?\b")),
        ("chave de configuração", new(@"\b[A-Za-z]+(:|__)[A-Za-z]+\b")),
        ("nome composto", new(@"\b\p{L}*\p{Ll}\p{Lu}\p{L}*\b")),
        ("termo técnico", new(@"HTTP|application/json"))
    ];

    // O nome do investimento é texto digitado pela pessoa (D-6), então não é verificado.
    private static readonly Regex AssetName = new("o investimento \".*?\"\\.");

    private static readonly Regex TechnicalNames = BuildTechnicalNames();

    public static IReadOnlyList<string> Violations(string message)
    {
        var text = AssetName.Replace(message, "o investimento.");
        var violations = Patterns
            .SelectMany(p => p.Pattern.Matches(text).Select(m => $"{p.Rule}: {m.Value}"))
            .ToList();
        violations.AddRange(TechnicalNames.Matches(text).Select(m => $"nome do contrato: {m.Value}"));

        return violations;
    }

    // Nomes dos pedidos, dos parâmetros das actions e dos enums, lidos por reflexão para que um
    // campo novo entre sozinho na regra. Diferencia maiúsculas: "CDI" passa, "Cdi" não.
    private static Regex BuildTechnicalNames()
    {
        var parameters = typeof(Program).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(ControllerBase)))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .SelectMany(m => m.GetParameters())
            .ToList();
        var bodyProperties = parameters
            .Where(p => p.GetCustomAttribute<FromBodyAttribute>() is not null)
            .SelectMany(p => p.ParameterType.GetProperties())
            .Select(p => p.Name);
        var requestNames = parameters.Select(p => p.Name!).Concat(bodyProperties)
            .SelectMany(n => new[] { char.ToUpperInvariant(n[0]) + n[1..], char.ToLowerInvariant(n[0]) + n[1..] });
        var enumNames = typeof(IndexType).Assembly.GetTypes()
            .Where(t => t.IsEnum)
            .SelectMany(Enum.GetNames);

        return new Regex($@"\b({string.Join('|', requestNames.Concat(enumNames).Distinct())})\b");
    }
}

// Passa todo 4xx pelo verificador. O corpo fica em buffer, então o teste continua podendo lê-lo.
internal sealed class ErrorMessageRulesHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);

        if ((int)response.StatusCode is < 400 or >= 500)
        {
            return response;
        }

        await response.Content.LoadIntoBufferAsync();
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (body.Length == 0)
        {
            // Só o HEAD não leva corpo; nos demais, a pessoa ficaria sem mensagem.
            if (request.Method == HttpMethod.Head)
            {
                return response;
            }

            throw new XunitException(
                $"Resposta {(int)response.StatusCode} sem corpo em {request.Method} {request.RequestUri}.");
        }

        using var json = JsonDocument.Parse(body);
        var message = json.RootElement.GetProperty("message").GetString()!;
        var violations = ErrorMessageRules.Violations(message);

        if (violations.Count > 0)
        {
            throw new XunitException(
                $"Mensagem técnica em {request.Method} {request.RequestUri}: \"{message}\" "
                + $"({string.Join("; ", violations)}).");
        }

        return response;
    }
}
