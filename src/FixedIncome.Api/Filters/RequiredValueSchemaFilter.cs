using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace FixedIncome.Api.Filters;

// Os campos de valor dos pedidos são anuláveis só para o model binding saber que faltaram. O
// Swashbuckle não lê o [Required] do parâmetro do record e os publicaria como nullable.
public class RequiredValueSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        var required = context.Type.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Where(parameter => parameter.IsDefined(typeof(RequiredAttribute))
                && Nullable.GetUnderlyingType(parameter.ParameterType) is not null);

        foreach (var parameter in required)
        {
            if (schema.Properties.TryGetValue(JsonNamingPolicy.CamelCase.ConvertName(parameter.Name!), out var property))
            {
                property.Nullable = false;
            }
        }
    }
}
