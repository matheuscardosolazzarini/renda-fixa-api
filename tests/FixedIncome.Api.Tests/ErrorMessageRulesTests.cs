using System.Net;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.UseCases;
using FixedIncome.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit.Sdk;

namespace FixedIncome.Api.Tests;

public class ErrorMessageRulesTests
{
    private const string Guid = "3fa85f64-5717-4562-b3fc-2c963f66afa6";

    [Theory]
    [InlineData("Não encontramos " + Guid + ".")]
    [InlineData("Faltou o dia 2026-01-02.")]
    [InlineData("Faltou o mês 2026-04.")]
    [InlineData("Ligue IndexRatesImport:Enabled.")]
    [InlineData("Defina Sgs__BaseUrl.")]
    [InlineData("Revise o MaturityDate.")]
    [InlineData("Revise o referenceDate.")]
    [InlineData("Revise o Rate.")]
    [InlineData("Revise o rate.")]
    [InlineData("Revise o campo id.")]
    [InlineData("Revise from.")]
    [InlineData("Rende Cdi.")]
    [InlineData("Método HTTP não permitido.")]
    [InlineData("Envie application/json.")]
    [InlineData("O campo 'name' está errado.")]
    [InlineData("Não foi possível calcular o investimento \"CDB\". Rate deve ser maior que zero.")]
    public void Termo_tecnico_e_acusado(string message)
    {
        // Act
        var violations = ErrorMessageRules.Violations(message);

        // Assert
        Assert.NotEmpty(violations);
    }

    [Theory]
    [InlineData("A taxa pode ser no máximo 500% do CDI.")]
    [InlineData("Escolha o tipo do investimento: CDB, LCI, LCA ou Tesouro.")]
    [InlineData("O valor do depósito precisa ser menor que R$ 10.000.000.000.000.000.")]
    [InlineData("A data do depósito precisa estar entre 01/01/2020 e 31/12/2050.")]
    [InlineData("Confira a taxa: o valor enviado não é válido.")]
    [InlineData("Não foi possível calcular o investimento \"MeuCdb Rate from 2026-01-02\". O resultado é grande demais para ser calculado.")]
    public void Texto_para_a_pessoa_passa(string message)
    {
        // Act
        var violations = ErrorMessageRules.Violations(message);

        // Assert
        Assert.Empty(violations);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("DELETE")]
    public async Task Resposta_4xx_sem_corpo_e_reprovada(string method)
    {
        // Arrange
        using var invoker = CriarInvocadorSemCorpo();
        using var request = new HttpRequestMessage(new HttpMethod(method), "http://localhost/api/assets");

        // Act
        var act = () => invoker.SendAsync(request, CancellationToken.None);

        // Assert
        var failure = await Assert.ThrowsAsync<XunitException>(act);
        Assert.Contains("sem corpo", failure.Message);
    }

    [Fact]
    public async Task Resposta_4xx_sem_corpo_e_aceita_em_head()
    {
        // Arrange
        using var invoker = CriarInvocadorSemCorpo();
        using var request = new HttpRequestMessage(HttpMethod.Head, "http://localhost/api/assets");

        // Act
        var response = await invoker.SendAsync(request, CancellationToken.None);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static HttpMessageInvoker CriarInvocadorSemCorpo() =>
        new(new ErrorMessageRulesHandler { InnerHandler = new EmptyNotFoundStub() });

    private sealed class EmptyNotFoundStub : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    // Lista fechada: as mensagens antigas do inventário que tinham termo técnico.
    [Theory]
    [InlineData("Name deve ser não vazio e ter até 120 caracteres.")]
    [InlineData("Issuer deve ser não vazio e ter até 120 caracteres.")]
    [InlineData("Rate deve ser maior que zero.")]
    [InlineData("Rate deve ser no máximo 500 para títulos indexados a Cdi.")]
    [InlineData("Rate deve ser no máximo 100 para títulos indexados a PreFixed.")]
    [InlineData("Rate deve ser no máximo 100 para títulos indexados a Ipca.")]
    [InlineData("Rate deve ter no máximo 6 casas decimais.")]
    [InlineData("MaturityDate deve ser posterior a IssueDate.")]
    [InlineData("Não é possível alterar IssueDate ou MaturityDate de um título com aportes.")]
    [InlineData("AssetType inválido: Xyz.")]
    [InlineData("IndexType inválido: Xyz.")]
    [InlineData("InvestedAmount deve ser maior que zero.")]
    [InlineData("InvestedAmount deve ser menor que 10000000000000000.")]
    [InlineData("InvestedAmount deve ter no máximo 2 casas decimais.")]
    [InlineData("ApplicationDate deve estar entre a emissão e o vencimento do título.")]
    [InlineData("Data de aporte 2019-06-03 fora do período coberto pelo calendário (2020-01-01 a 2050-12-31).")]
    [InlineData("Título com id " + Guid + " não encontrado.")]
    [InlineData("Cotação de CDI ausente para 2026-01-02. A importação de cotações pode estar desligada (IndexRatesImport:Enabled) ou ainda não ter rodado.")]
    [InlineData("Cotação de IPCA ausente para 2026-04.")]
    [InlineData("A projeção futura do IPCA exige os 12 meses de 2025-05 a 2026-04; há 11, falta 2026-04.")]
    [InlineData("A data de referência padrão (2026-01-02, hoje) é anterior à data de aporte (2026-02-02). Informe referenceDate.")]
    [InlineData("Data 2051-01-02 fora do período coberto pelo calendário (2020-01-01 a 2050-12-31).")]
    [InlineData("Posição com id " + Guid + " não encontrada.")]
    [InlineData("Título vinculado à posição " + Guid + " não encontrado.")]
    [InlineData("O valor do campo 'indexType' é inválido.")]
    [InlineData("O período de 2026-01-02 a 2026-01-02 está vazio: no CDI a data final não entra no acumulado, então to precisa ser posterior a from.")]
    [InlineData("O período não pode passar de 120 meses: com início em 2020-01-02, a data final vai até 2030-01-02.")]
    [InlineData("Data 2019-12-31 fora do período coberto pelo calendário (2020-01-01 a 2050-12-31).")]
    [InlineData("Cotação de IPCA ausente para 2019-06.")]
    [InlineData("Cotação de CDI ausente para 2026-01-02.")]
    [InlineData("Cotação de IPCA ausente para 2026-03.")]
    [InlineData("Não há cotação de CDI publicada no período de 2026-01-02 a 2026-01-05.")]
    [InlineData("Não há cotação de IPCA publicada no período de 2026-01-02 a 2026-03-02.")]
    [InlineData("O campo 'Name' é obrigatório.")]
    [InlineData("O valor do campo 'rate' é inválido.")]
    [InlineData("Método HTTP não permitido para este recurso.")]
    [InlineData("Tipo de conteúdo não suportado. Envie o corpo como application/json.")]
    public void Mensagem_antiga_do_inventario_e_acusada(string message)
    {
        // Act
        var violations = ErrorMessageRules.Violations(message);

        // Assert
        Assert.NotEmpty(violations);
    }
}

[Collection("PostgreSQL")]
public class ErrorMessageRulesClientTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IGetAllAssetsUseCase>();
        services.AddScoped<IGetAllAssetsUseCase, OldMessageUseCaseStub>();
    }

    [Fact]
    public async Task Cliente_da_base_reprova_4xx_com_mensagem_tecnica()
    {
        // Act
        var act = () => Client.GetAsync("/api/assets");

        // Assert
        var failure = await Assert.ThrowsAsync<XunitException>(act);
        Assert.Contains("Rate deve ser maior que zero.", failure.Message);
    }

    [Fact]
    public async Task Cliente_criado_pela_base_tambem_reprova_4xx_com_mensagem_tecnica()
    {
        // Arrange
        using var client = CreateClient();

        // Act
        var act = () => client.GetAsync("/api/assets");

        // Assert
        await Assert.ThrowsAsync<XunitException>(act);
    }

    private sealed class OldMessageUseCaseStub : IGetAllAssetsUseCase
    {
        public Task<ApiResponse<IEnumerable<AssetResponse>>> ExecuteAsync(Guid ownerId) =>
            Task.FromResult(ApiResponse<IEnumerable<AssetResponse>>.BadRequest("Rate deve ser maior que zero."));
    }
}
