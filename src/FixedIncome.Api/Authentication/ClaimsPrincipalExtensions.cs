using System.Security.Claims;

namespace FixedIncome.Api.Authentication;

public static class ClaimsPrincipalExtensions
{
    public const string SubjectClaim = "sub";

    // Lança em vez de devolver um dono vazio: quem chama isto numa rota pública errou.
    public static Guid GetAccountId(this ClaimsPrincipal principal) =>
        principal.TryGetAccountId(out var accountId)
            ? accountId
            : throw new InvalidOperationException("O pedido não tem uma conta identificada pelo token.");

    // RN-23: um sub só, com essa grafia, e um GUID diferente do vazio. O FindAll não diferencia
    // maiúsculas, então um "SUB" ao lado conta como segundo.
    public static bool TryGetAccountId(this ClaimsPrincipal principal, out Guid accountId)
    {
        accountId = Guid.Empty;

        return principal.FindAll(SubjectClaim).ToList() is [{ Type: SubjectClaim } subject]
            && Guid.TryParseExact(subject.Value, "D", out accountId)
            && accountId != Guid.Empty;
    }
}
