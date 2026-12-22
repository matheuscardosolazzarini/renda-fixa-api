namespace FixedIncome.Application.Common;

// O mesmo 404 sai em cinco casos de uso: o texto fica aqui e o id vai só para o log.
internal static class AssetNotFound
{
    public static ApiResponse<T> Response<T>(Guid id, params string[] fields) =>
        ApiResponse<T>.NotFound(
            "Não encontramos este investimento.", $"Título com id {id} não encontrado.", fields);
}
