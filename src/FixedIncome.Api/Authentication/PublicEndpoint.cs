using Microsoft.AspNetCore.Authorization;

namespace FixedIncome.Api.Authentication;

// RN-25: pública é a rota anotada como tal, pela mesma anotação que a autorização lê. Rota inexistente
// não tem endpoint e por isso não é pública.
public static class PublicEndpoint
{
    public static bool IsPublic(this Endpoint? endpoint) => endpoint?.Metadata.IsPublic() == true;

    public static bool IsPublic(this IEnumerable<object> endpointMetadata) =>
        endpointMetadata.OfType<IAllowAnonymous>().Any();
}
