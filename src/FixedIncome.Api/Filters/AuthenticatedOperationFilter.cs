using FixedIncome.Api.Authentication;
using FixedIncome.Application.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace FixedIncome.Api.Filters;

// RN-25 no contrato: a mesma anotação que o pipeline lê decide quais operações pedem token.
public class AuthenticatedOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.ApiDescription.ActionDescriptor.EndpointMetadata.IsPublic())
        {
            return;
        }

        var bearer = new OpenApiSecurityScheme
        {
            Reference = new OpenApiReference
            {
                Type = ReferenceType.SecurityScheme,
                Id = JwtBearerDefaults.AuthenticationScheme
            }
        };
        operation.Security.Add(new OpenApiSecurityRequirement { [bearer] = [] });

        // O 401 e o 503 saem no envelope dos outros erros da operação, o mesmo do 429. Uma ação sem 429
        // anotado usa o envelope sem dado.
        var content = operation.Responses.TryGetValue("429", out var limited)
            ? limited.Content
            : new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new()
                {
                    Schema = context.SchemaGenerator.GenerateSchema(
                        typeof(ApiResponse<object>), context.SchemaRepository)
                }
            };
        operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Unauthorized", Content = content });
        operation.Responses.TryAdd("503", new OpenApiResponse { Description = "Service Unavailable", Content = content });
    }
}
