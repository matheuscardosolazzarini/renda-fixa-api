using System.Text.Json;
using FixedIncome.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace FixedIncome.Api.Errors;

public static class InvalidModelStateResponse
{
    private const string UnreadableRequest = "Não conseguimos ler os dados enviados. Confira e tente de novo.";

    // Só os campos desta lista entram em fields: uma chave que não está aqui não tem como ser
    // apontada a uma pessoa. A ordem é a das frases na resposta, com a data inicial antes da final.
    private static readonly (string Field, string Label)[] Labels =
    [
        ("name", "o nome"),
        ("issuer", "o banco ou emissor"),
        ("assetType", "o tipo do investimento"),
        ("indexType", "como o investimento rende"),
        ("rate", "a taxa"),
        ("issueDate", "a data de emissão"),
        ("maturityDate", "a data de vencimento"),
        ("assetId", "o investimento"),
        ("investedAmount", "o valor do depósito"),
        ("applicationDate", "a data do depósito"),
        ("referenceDate", "a data"),
        ("from", "a data inicial"),
        ("to", "a data final"),
        ("id", "o código")
    ];

    public static IActionResult Create(ActionContext context)
    {
        var messages = new List<string>();
        var fields = new List<string>();

        // Chaves "$.campo" vêm de falha de conversão de tipo dentro do corpo JSON; as demais são
        // nome de propriedade ou de parâmetro. O corpo como um todo ("", "request", "$") e as
        // chaves desconhecidas não estão nos rótulos e ficam sem campo.
        var errorsByField = context.ModelState
            .Where(pair => pair.Value is { Errors.Count: > 0 })
            .ToLookup(
                pair => JsonNamingPolicy.CamelCase.ConvertName(
                    pair.Key.StartsWith("$.", StringComparison.Ordinal) ? pair.Key[2..] : pair.Key),
                pair => pair.Value!.Errors,
                StringComparer.OrdinalIgnoreCase);

        foreach (var (field, label) in Labels)
        {
            if (!errorsByField.Contains(field))
            {
                continue;
            }

            fields.Add(field);

            // O indexType da rota não é um dado que a pessoa preencheu: vale o texto dos indexadores.
            if (field == "indexType" && context.RouteData.Values.ContainsKey(field))
            {
                messages.Add(UnsupportedIndexType.Message);
                continue;
            }

            // A mensagem original do ASP.NET Core nunca é reaproveitada: pode trazer caminho
            // interno e o nome do tipo .NET. Dela só se lê se o campo faltou.
            messages.AddRange(errorsByField[field].SelectMany(errors => errors).Select(error =>
                // Só o final da frase: o ASP.NET Core repete no texto o valor que a pessoa digitou.
                error.ErrorMessage.EndsWith("field is required.", StringComparison.OrdinalIgnoreCase)
                    ? $"Informe {label}."
                    : $"Confira {label}: o valor enviado não é válido."));
        }

        // O erro de um campo é mais útil que o do corpo inteiro, que só sai quando nenhum campo
        // foi identificado.
        var message = messages.Count > 0 ? string.Join(" ", messages.Distinct()) : UnreadableRequest;

        var response = ApiResponse<object>.BadRequest(message, fields: fields);

        return new ObjectResult(response) { StatusCode = response.StatusCode };
    }
}
