using System.Globalization;
using System.Text.Json;
using FixedIncome.Application.Providers;
using FixedIncome.Application.Repositories;
using FixedIncome.Application.Tests.TestData;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Application.Tests.UseCases;

public class ImportIndexRatesUseCaseTests
{
    private static readonly DateTimeOffset Now = new(2025, 4, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2025, 4, 30);

    public static IEnumerable<object[]> ProviderFailures()
    {
        yield return new object[] { new HttpRequestException("SGS indisponível") };
        yield return new object[] { new DomainException("Cotação inválida") };
        yield return new object[] { new FormatException("Data fora do formato") };
        yield return new object[] { new JsonException("JSON malformado") };
    }

    [Fact]
    public async Task Primeira_execucao_busca_cdi_e_ipca_desde_2020_01_01_ate_hoje()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(
            new[]
            {
                (IndexType.Cdi, new DateOnly(2020, 1, 1), Today),
                (IndexType.Ipca, new DateOnly(2020, 1, 1), Today),
            },
            harness.Provider.Calls);
    }

    [Fact]
    public async Task Execucao_incremental_do_cdi_parte_do_proximo_dia_util_apos_a_ultima_data_importada()
    {
        // Arrange
        var harness = new Harness();
        harness.Repository.Seed(new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 16), 0.05m));

        // Act
        await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Contains((IndexType.Cdi, new DateOnly(2025, 4, 17), Today), harness.Provider.Calls);
    }

    [Fact]
    public async Task Execucao_incremental_do_cdi_pula_feriado_e_fim_de_semana_ate_o_proximo_dia_util()
    {
        // Arrange: 17/04/2025 é quinta; 18/04 é a Paixão, 19-20/04 é fim de semana e 21/04 é Tiradentes.
        var harness = new Harness();
        harness.Repository.Seed(new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 17), 0.05m));

        // Act
        await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Contains((IndexType.Cdi, new DateOnly(2025, 4, 22), Today), harness.Provider.Calls);
    }

    [Fact]
    public async Task Cdi_importado_na_sexta_nao_chama_o_provedor_no_domingo()
    {
        // Arrange: o próximo dia útil após a sexta 25/04 é a segunda 28/04, posterior a hoje (domingo 27/04).
        var harness = new Harness();
        harness.SeedCompleteSeries(new DateOnly(2025, 4, 25), new DateOnly(2025, 4, 1));
        var useCase = harness.CreateUseCase(new DateTimeOffset(2025, 4, 27, 12, 0, 0, TimeSpan.Zero));

        // Act
        var response = await useCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Empty(harness.Provider.Calls);
    }

    [Fact]
    public async Task Cdi_importado_na_sexta_busca_apenas_a_segunda_quando_hoje_e_a_segunda()
    {
        // Arrange: fronteira em que o próximo dia útil (28/04) é igual a hoje.
        var harness = new Harness();
        harness.SeedCompleteSeries(new DateOnly(2025, 4, 25), new DateOnly(2025, 4, 1));
        var useCase = harness.CreateUseCase(new DateTimeOffset(2025, 4, 28, 12, 0, 0, TimeSpan.Zero));

        // Act
        await useCase.ExecuteAsync();

        // Assert
        Assert.Equal(
            new[] { (IndexType.Cdi, new DateOnly(2025, 4, 28), new DateOnly(2025, 4, 28)) },
            harness.Provider.Calls);
    }

    [Fact]
    public async Task Cdi_descartado_que_e_o_mais_recente_nao_e_buscado_nem_avisado_de_novo_na_execucao_seguinte()
    {
        // Arrange: o provedor devolve 17/04 (quinta, útil) e 19/04 (sábado, descartado e mais recente).
        var harness = new Harness();
        harness.SeedCompleteSeries(new DateOnly(2025, 4, 16), ipcaLast: null);
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 17), 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 19), 0.05m));

        // Act
        var first = await harness.UseCase.ExecuteAsync();
        var warningsAfterFirst = harness.Logger.Entries.Count(e => e.Level == LogLevel.Warning);
        harness.Provider.Calls.Clear();
        var second = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(1, first.Data!.CdiImported);
        Assert.Equal(1, first.Data!.CdiDiscarded);
        Assert.Equal(1, warningsAfterFirst);
        Assert.Contains((IndexType.Cdi, new DateOnly(2025, 4, 22), Today), harness.Provider.Calls);
        Assert.Equal(0, second.Data!.CdiDiscarded);
        Assert.Equal(1, harness.Logger.Entries.Count(e => e.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task Execucao_incremental_do_ipca_parte_do_primeiro_dia_do_mes_seguinte_ao_ultimo_publicado()
    {
        // Arrange: o IPCA de março é datado em 01/03; o dia seguinte (02/03) perderia o de abril (01/04).
        var harness = new Harness();
        harness.Repository.Seed(new IndexRate(IndexType.Ipca, new DateOnly(2025, 3, 1), 0.56m));

        // Act
        await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Contains((IndexType.Ipca, new DateOnly(2025, 4, 1), Today), harness.Provider.Calls);
    }

    [Fact]
    public async Task Importa_o_ipca_publicado_com_data_no_primeiro_dia_do_mes_inclusive_em_fim_de_semana()
    {
        // Arrange: 01/06/2025 é domingo; o IPCA é mensal e não passa pelo filtro de dia útil.
        var harness = new Harness();
        harness.Provider.Add(new IndexRate(IndexType.Ipca, new DateOnly(2025, 6, 1), 0.24m));
        var useCase = harness.CreateUseCase(new DateTimeOffset(2025, 7, 15, 12, 0, 0, TimeSpan.Zero));

        // Act
        var response = await useCase.ExecuteAsync();

        // Assert
        Assert.Equal(1, response.Data!.IpcaImported);
        Assert.Equal(0.24m, harness.Repository.Get(IndexType.Ipca, new DateOnly(2025, 6, 1))!.Value);
    }

    [Fact]
    public async Task Executar_duas_vezes_com_os_mesmos_dados_nao_duplica_as_cotacoes()
    {
        // Arrange
        var harness = new Harness();
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 14), 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 15), 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 16), 0.05m),
            new IndexRate(IndexType.Ipca, new DateOnly(2025, 3, 1), 0.56m));

        // Act
        await harness.UseCase.ExecuteAsync();
        var countAfterFirst = harness.Repository.Count;
        var second = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(4, countAfterFirst);
        Assert.Equal(4, harness.Repository.Count);
        Assert.Equal(200, second.StatusCode);
        Assert.Equal(0, second.Data!.CdiImported);
        Assert.Equal(0, second.Data!.IpcaImported);
    }

    [Fact]
    public async Task Cdi_em_dia_nao_util_e_descartado_e_registrado_em_log()
    {
        // Arrange: 16/04/2025 é quarta (útil); 18/04 é a Paixão (feriado) e 19/04 é sábado.
        var harness = new Harness();
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 16), 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 18), 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 19), 0.05m));

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(1, response.Data!.CdiImported);
        Assert.Equal(2, response.Data!.CdiDiscarded);
        Assert.NotNull(harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 16)));
        Assert.Null(harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 18)));
        Assert.Null(harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 19)));
        Assert.Equal(2, harness.Logger.Entries.Count(e => e.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task Sem_cotacao_nova_a_buscar_nao_chama_o_provedor()
    {
        // Arrange: CDI já importado até hoje e IPCA já importado até o mês corrente.
        var harness = new Harness();
        harness.SeedCompleteSeries(Today, new DateOnly(2025, 4, 1));

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Empty(harness.Provider.Calls);
    }

    [Theory]
    [MemberData(nameof(ProviderFailures))]
    public async Task Falha_do_provedor_no_cdi_vira_erro_com_log_sem_lancar_excecao_e_nao_impede_o_ipca(
        Exception failure)
    {
        // Arrange
        var harness = new Harness();
        harness.Provider.FailWith(IndexType.Cdi, failure);
        harness.Provider.Add(new IndexRate(IndexType.Ipca, new DateOnly(2025, 3, 1), 0.56m));

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(500, response.StatusCode);
        Assert.False(response.Success);
        Assert.Contains("Cdi", response.Message);
        Assert.Contains(harness.Logger.Entries, e => e.Level == LogLevel.Error && e.Exception == failure);
        Assert.NotNull(harness.Repository.Get(IndexType.Ipca, new DateOnly(2025, 3, 1)));
    }

    [Theory]
    [MemberData(nameof(ProviderFailures))]
    public async Task Falha_do_provedor_no_ipca_vira_erro_com_log_sem_lancar_excecao_e_nao_impede_o_cdi(
        Exception failure)
    {
        // Arrange
        var harness = new Harness();
        harness.Provider.FailWith(IndexType.Ipca, failure);
        harness.Provider.Add(new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 16), 0.05m));

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(500, response.StatusCode);
        Assert.Contains("Ipca", response.Message);
        Assert.Contains(harness.Logger.Entries, e => e.Level == LogLevel.Error && e.Exception == failure);
        Assert.NotNull(harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 16)));
    }

    [Theory]
    [InlineData(IndexType.Cdi)]
    [InlineData(IndexType.Ipca)]
    public async Task Cancelamento_pedido_pelo_chamador_sobe_sem_virar_falha_e_sem_gravar_a_serie(IndexType cancelled)
    {
        // Arrange
        var harness = new Harness();
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 16), 0.05m),
            new IndexRate(IndexType.Ipca, new DateOnly(2025, 3, 1), 0.56m));
        harness.Provider.FailWith(cancelled, new TaskCanceledException());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        var act = () => harness.UseCase.ExecuteAsync(cancellation.Token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        Assert.Empty(harness.Logger.Entries);
        // O que foi gravado antes do cancelamento fica; a série cancelada e as seguintes, não.
        Assert.Equal(cancelled == IndexType.Cdi ? 0 : 1, harness.Repository.Count);
    }

    [Fact]
    public async Task Cancelamento_que_o_chamador_nao_pediu_continua_registrado_como_falha()
    {
        // Arrange
        var harness = new Harness();
        var timeout = new TaskCanceledException("Tempo esgotado.");
        harness.Provider.FailWith(IndexType.Cdi, timeout);
        using var cancellation = new CancellationTokenSource();

        // Act
        var response = await harness.UseCase.ExecuteAsync(cancellation.Token);

        // Assert
        Assert.Equal(500, response.StatusCode);
        Assert.Contains(harness.Logger.Entries, e => e.Level == LogLevel.Error && e.Exception == timeout);
    }

    // Casos C1 a C15 da spec da F17: série completa desde 2020, menos as datas que faltam, com a última cotação
    // em 29/04/2025 no CDI e 01/03/2025 no IPCA. A incremental de cada série vem antes do preenchimento.
    [Theory]
    [InlineData("C1", IndexType.Cdi, "2025-04-09", "2025-04-09..2025-04-09")]
    [InlineData("C2", IndexType.Cdi, "2025-04-08 2025-04-09 2025-04-10", "2025-04-08..2025-04-10")]
    [InlineData("C3", IndexType.Cdi, "2025-04-11 2025-04-14", "2025-04-11..2025-04-14")]
    [InlineData("C4", IndexType.Cdi, "2025-04-17 2025-04-22", "2025-04-17..2025-04-22")]
    [InlineData("C5", IndexType.Cdi, "2025-04-08 2025-04-10", "2025-04-08..2025-04-08 2025-04-10..2025-04-10")]
    [InlineData("C6", IndexType.Cdi, "2025-04-01 2025-04-03 2025-04-07 2025-04-09 2025-04-11 2025-04-14",
        "2025-04-01..2025-04-01 2025-04-03..2025-04-03 2025-04-07..2025-04-07 2025-04-09..2025-04-09 2025-04-11..2025-04-14")]
    [InlineData("C7", IndexType.Cdi, "2025-04-01 2025-04-03 2025-04-07 2025-04-09 2025-04-11 2025-04-15",
        "2025-04-01..2025-04-15")]
    [InlineData("C8", IndexType.Cdi, "2020-01-02", "2020-01-02..2020-01-02")]
    [InlineData("C9", IndexType.Cdi, "2025-04-28", "2025-04-28..2025-04-28")]
    [InlineData("C10", IndexType.Cdi, "", "")]
    [InlineData("C11", IndexType.Ipca, "2024-08-01", "2024-08-01..2024-08-01")]
    [InlineData("C12", IndexType.Ipca, "2024-06-01 2024-09-01", "2024-06-01..2024-06-01 2024-09-01..2024-09-01")]
    [InlineData("C13", IndexType.Ipca, "2024-12-01 2025-01-01", "2024-12-01..2025-01-01")]
    [InlineData("C14", IndexType.Ipca, "2025-02-01", "2025-02-01..2025-02-01")]
    [InlineData("C15", IndexType.Ipca, "", "")]
    public async Task Cada_periodo_continuo_de_datas_que_faltam_vira_um_pedido_e_as_datas_sao_recuperadas(
        string scenario, IndexType type, string missingDates, string expectedRequests)
    {
        // Arrange
        var missing = missingDates.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Date).ToArray();
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), type, missing);
        harness.Provider.Add(missing.Select(date => new IndexRate(type, date, 0.07m)).ToArray());
        var gapCalls = expectedRequests
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(period => period.Split(".."))
            .Select(ends => (type, Date(ends[0]), Date(ends[1])))
            .ToList();
        var expectedCalls = new List<(IndexType, DateOnly, DateOnly)> { (IndexType.Cdi, Today, Today) };
        if (type == IndexType.Cdi)
        {
            expectedCalls.AddRange(gapCalls);
        }

        expectedCalls.Add((IndexType.Ipca, new DateOnly(2025, 4, 1), Today));
        if (type == IndexType.Ipca)
        {
            expectedCalls.AddRange(gapCalls);
        }

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.True(response.StatusCode == 200, scenario);
        Assert.Equal(expectedCalls, harness.Provider.Calls);
        Assert.All(missing, date => Assert.Equal(0.07m, harness.Repository.Get(type, date)?.Value));
        Assert.Equal(type == IndexType.Cdi ? missing.Length : 0, response.Data!.CdiImported);
        Assert.Equal(type == IndexType.Ipca ? missing.Length : 0, response.Data.IpcaImported);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Data_ja_gravada_que_volta_no_preenchimento_com_outro_valor_nao_e_alterada()
    {
        // Arrange: seis períodos viram um pedido só, de 01/04 a 15/04, e a resposta traz também os dias já gravados,
        // com outro valor, e um sábado (05/04).
        DateOnly[] missing =
        [
            new(2025, 4, 1), new(2025, 4, 3), new(2025, 4, 7), new(2025, 4, 9), new(2025, 4, 11), new(2025, 4, 15),
        ];
        DateOnly[] stored = [new(2025, 4, 2), new(2025, 4, 4), new(2025, 4, 8), new(2025, 4, 10), new(2025, 4, 14)];
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi, missing);
        harness.Provider.Add(missing.Concat(stored).Append(new DateOnly(2025, 4, 5))
            .Select(date => new IndexRate(IndexType.Cdi, date, 0.07m))
            .ToArray());

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(6, response.Data!.CdiImported);
        Assert.Equal(0, response.Data.CdiDiscarded);
        Assert.All(stored, date => Assert.Equal(0.05m, harness.Repository.Get(IndexType.Cdi, date)!.Value));
        Assert.All(missing, date => Assert.Equal(0.07m, harness.Repository.Get(IndexType.Cdi, date)!.Value));
        Assert.Null(harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 5)));
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Lacuna_achada_e_registrada_com_a_quantidade_e_o_periodo()
    {
        // Arrange
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(
            new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi,
            new DateOnly(2025, 4, 8), new DateOnly(2025, 4, 9), new DateOnly(2025, 4, 11));
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 8), 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 9), 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 11), 0.05m));

        // Act
        await harness.UseCase.ExecuteAsync();

        // Assert
        var entry = Assert.Single(harness.Logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Equal("Lacuna na série Cdi: 3 cotação(ões) faltando entre 2025-04-08 e 2025-04-11.", entry.Message);
    }

    [Fact]
    public async Task Lacuna_que_continua_gera_um_aviso_e_e_pedida_de_novo_na_execucao_seguinte()
    {
        // Arrange: a fonte devolve 08/04 e não tem 09/04.
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(
            new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi,
            new DateOnly(2025, 4, 8), new DateOnly(2025, 4, 9));
        harness.Provider.Add(new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 8), 0.05m));

        // Act
        var first = await harness.UseCase.ExecuteAsync();
        var warningsAfterFirst = harness.Logger.Entries.Count(e => e.Level == LogLevel.Warning);
        harness.Provider.Calls.Clear();
        var second = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, first.StatusCode);
        Assert.Equal(1, first.Data!.CdiImported);
        Assert.Equal(1, warningsAfterFirst);
        Assert.Equal(200, second.StatusCode);
        Assert.Equal(0, second.Data!.CdiImported);
        Assert.Contains((IndexType.Cdi, new DateOnly(2025, 4, 9), new DateOnly(2025, 4, 9)), harness.Provider.Calls);
        Assert.Equal(2, harness.Logger.Entries.Count(e => e.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task Lacuna_antiga_e_preenchida_com_a_serie_em_dia_sem_nada_novo_a_pedir()
    {
        // Arrange: CDI gravado até hoje e IPCA até o mês corrente, cada um com um buraco.
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(Today, new DateOnly(2025, 4, 1), IndexType.Cdi, new DateOnly(2025, 4, 8));
        harness.Repository.Remove(IndexType.Ipca, new DateOnly(2024, 8, 1));
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 8), 0.07m),
            new IndexRate(IndexType.Ipca, new DateOnly(2024, 8, 1), 0.44m));

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(
            new[]
            {
                (IndexType.Cdi, new DateOnly(2025, 4, 8), new DateOnly(2025, 4, 8)),
                (IndexType.Ipca, new DateOnly(2024, 8, 1), new DateOnly(2024, 8, 1)),
            },
            harness.Provider.Calls);
        Assert.Equal(1, response.Data!.CdiImported);
        Assert.Equal(1, response.Data.IpcaImported);
    }

    [Fact]
    public async Task Lacuna_antiga_e_preenchida_quando_a_busca_incremental_volta_vazia()
    {
        // Arrange: a fonte não tem nada depois da última cotação de cada série.
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(
            new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi, new DateOnly(2025, 4, 8));
        harness.Repository.Remove(IndexType.Ipca, new DateOnly(2024, 8, 1));
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 8), 0.07m),
            new IndexRate(IndexType.Ipca, new DateOnly(2024, 8, 1), 0.44m));

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(1, response.Data!.CdiImported);
        Assert.Equal(1, response.Data.IpcaImported);
        Assert.Equal(0.07m, harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 8))!.Value);
        Assert.Equal(0.44m, harness.Repository.Get(IndexType.Ipca, new DateOnly(2024, 8, 1))!.Value);
    }

    [Fact]
    public async Task Busca_incremental_que_falha_nao_tenta_o_preenchimento()
    {
        // Arrange
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(
            new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi, new DateOnly(2025, 4, 8));
        harness.Provider.FailOn(IndexType.Cdi, Today, new HttpRequestException("SGS indisponível"));

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(500, response.StatusCode);
        Assert.Equal(
            new[]
            {
                (IndexType.Cdi, Today, Today),
                (IndexType.Ipca, new DateOnly(2025, 4, 1), Today),
            },
            harness.Provider.Calls);
    }

    [Fact]
    public async Task Falha_em_um_periodo_mantem_o_que_ja_foi_gravado_e_conta_como_falha_da_serie()
    {
        // Arrange: três períodos; o segundo falha.
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(
            new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi,
            new DateOnly(2025, 4, 8), new DateOnly(2025, 4, 10), new DateOnly(2025, 4, 14));
        harness.Provider.Add(
            new IndexRate(IndexType.Cdi, Today, 0.05m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 8), 0.07m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 14), 0.07m));
        var failure = new HttpRequestException("SGS indisponível");
        harness.Provider.FailOn(IndexType.Cdi, new DateOnly(2025, 4, 10), failure);

        // Act
        var response = await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(500, response.StatusCode);
        Assert.Equal("Falha ao importar as cotações de Cdi.", response.Message);
        Assert.Contains(harness.Logger.Entries, e => e.Level == LogLevel.Error && e.Exception == failure);
        Assert.NotNull(harness.Repository.Get(IndexType.Cdi, Today));
        Assert.NotNull(harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 8)));
        Assert.Null(harness.Repository.Get(IndexType.Cdi, new DateOnly(2025, 4, 10)));
        Assert.DoesNotContain(
            (IndexType.Cdi, new DateOnly(2025, 4, 14), new DateOnly(2025, 4, 14)), harness.Provider.Calls);
    }

    [Fact]
    public async Task Cancelamento_no_preenchimento_sobe_sem_virar_falha()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(
            new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi, new DateOnly(2025, 4, 8));
        harness.Provider.Add(new IndexRate(IndexType.Cdi, Today, 0.05m));
        harness.Provider.FailOn(
            IndexType.Cdi, new DateOnly(2025, 4, 8), new TaskCanceledException(), cancellation.Cancel);

        // Act
        var act = () => harness.UseCase.ExecuteAsync(cancellation.Token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
        Assert.NotNull(harness.Repository.Get(IndexType.Cdi, Today));
    }

    [Fact]
    public async Task Cancelamento_na_leitura_das_cotacoes_ja_gravadas_sobe_sem_virar_falha()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var harness = new Harness(HolidaysSince2020());
        harness.SeedCompleteSeries(new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1));
        harness.Repository.BeforePeriodRead = cancellation.Cancel;

        // Act
        var act = () => harness.UseCase.ExecuteAsync(cancellation.Token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Mes_de_ipca_que_falta_e_importado_mesmo_sem_nenhum_feriado_cadastrado()
    {
        // Arrange: sem calendário, o CDI falha; o IPCA não depende dele.
        var harness = new Harness();
        harness.SeedCompleteSeries(cdiLast: null, new DateOnly(2025, 3, 1), IndexType.Ipca, new DateOnly(2024, 8, 1));
        harness.Provider.Add(new IndexRate(IndexType.Ipca, new DateOnly(2024, 8, 1), 0.44m));
        var useCase = harness.CreateUseCase(Now, holidays: []);

        // Act
        var response = await useCase.ExecuteAsync();

        // Assert
        Assert.Equal(500, response.StatusCode);
        Assert.Equal("Falha ao importar as cotações de Cdi.", response.Message);
        Assert.Equal(
            new[]
            {
                (IndexType.Ipca, new DateOnly(2025, 4, 1), Today),
                (IndexType.Ipca, new DateOnly(2024, 8, 1), new DateOnly(2024, 8, 1)),
            },
            harness.Provider.Calls);
        Assert.Equal(0.44m, harness.Repository.Get(IndexType.Ipca, new DateOnly(2024, 8, 1))!.Value);
    }

    [Fact]
    public async Task Lacuna_de_cdi_e_procurada_desde_o_comeco_do_calendario_quando_ele_e_posterior_ao_inicio_da_serie()
    {
        // Arrange: o calendário de TestMarket começa em 2025 e falta o primeiro dia útil dele.
        var harness = new Harness();
        harness.SeedCompleteSeries(
            new DateOnly(2025, 4, 29), new DateOnly(2025, 3, 1), IndexType.Cdi, new DateOnly(2025, 1, 2));

        // Act
        await harness.UseCase.ExecuteAsync();

        // Assert
        Assert.Equal(
            new[]
            {
                (IndexType.Cdi, Today, Today),
                (IndexType.Cdi, new DateOnly(2025, 1, 2), new DateOnly(2025, 1, 2)),
                (IndexType.Ipca, new DateOnly(2025, 4, 1), Today),
            },
            harness.Provider.Calls);
    }

    private static DateOnly Date(string text) =>
        DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Calendário com cobertura desde o início da série. Antes de 2025 basta o 01/01/2020: a série gravada no
    // Arrange sai deste mesmo calendário, e os pedidos conferidos são os de 2025 e o do primeiro dia útil de 2020.
    private static IReadOnlyList<Holiday> HolidaysSince2020() =>
        TestMarket.Holidays()
            .Prepend(new Holiday(new DateOnly(2020, 1, 1), "Feriado nacional"))
            .ToList();

    private sealed class Harness
    {
        public IndexRateProviderStub Provider { get; } = new();
        public IndexRateRepositoryStub Repository { get; } = new();
        public LoggerStub Logger { get; } = new();
        public ImportIndexRatesUseCase UseCase { get; }

        private readonly IReadOnlyList<Holiday> _holidays;

        public Harness(IReadOnlyList<Holiday>? holidays = null)
        {
            _holidays = holidays ?? TestMarket.Holidays();
            UseCase = CreateUseCase(Now);
        }

        public ImportIndexRatesUseCase CreateUseCase(DateTimeOffset now, IReadOnlyList<Holiday>? holidays = null) => new(
            Provider,
            Repository,
            new HolidayRepositoryStub(holidays ?? _holidays),
            new TimeProviderStub(now),
            Logger);

        // Grava as séries sem buraco, do início até a última data informada: o CDI em todos os dias úteis desde o
        // que for posterior entre o início da série e o do calendário, e o IPCA em todos os meses desde 2020.
        public void SeedCompleteSeries(DateOnly? cdiLast, DateOnly? ipcaLast) =>
            SeedCompleteSeries(cdiLast, ipcaLast, IndexType.Cdi);

        // As datas de missing ficam de fora da série informada.
        public void SeedCompleteSeries(
            DateOnly? cdiLast, DateOnly? ipcaLast, IndexType missingType, params DateOnly[] missing)
        {
            var rates = new List<IndexRate>();

            if (cdiLast is { } lastCdi)
            {
                var calendar = new BusinessDayCalendar(_holidays);
                var start = calendar.CoverageStart > IndexRate.SeriesStart
                    ? calendar.CoverageStart
                    : IndexRate.SeriesStart;
                rates.AddRange(calendar.BusinessDaysBetween(start, lastCdi.AddDays(1))
                    .Select(day => new IndexRate(IndexType.Cdi, day, 0.05m)));
            }

            for (var month = IndexRate.SeriesStart; month <= ipcaLast; month = month.AddMonths(1))
            {
                rates.Add(new IndexRate(IndexType.Ipca, month, 0.43m));
            }

            Repository.Seed(rates.Where(r => r.IndexType != missingType || !missing.Contains(r.ReferenceDate)).ToArray());
        }
    }

    private sealed class TimeProviderStub : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public TimeProviderStub(DateTimeOffset now)
        {
            _now = now;
        }

        public override DateTimeOffset GetUtcNow() => _now;

        // Brasília fixo em UTC-3 (sem horário de verão desde 2019), para os testes não
        // dependerem do fuso nem do tzdata da máquina.
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone(
            "America/Sao_Paulo", TimeSpan.FromHours(-3), "Brasília", "Brasília");
    }

    private sealed class IndexRateProviderStub : IIndexRateProvider
    {
        private readonly List<IndexRate> _available = [];
        private readonly Dictionary<IndexType, Exception> _failures = [];
        private readonly Dictionary<(IndexType, DateOnly), (Exception Failure, Action? Before)> _requestFailures = [];

        public List<(IndexType Type, DateOnly From, DateOnly To)> Calls { get; } = [];

        public void Add(params IndexRate[] rates) => _available.AddRange(rates);

        public void FailWith(IndexType type, Exception failure) => _failures[type] = failure;

        // Falha só o pedido que começa na data informada; before roda antes de lançar.
        public void FailOn(IndexType type, DateOnly from, Exception failure, Action? before = null) =>
            _requestFailures[(type, from)] = (failure, before);

        public Task<IEnumerable<IndexRate>> FetchAsync(
            IndexType type, DateOnly from, DateOnly to, CancellationToken cancellationToken)
        {
            Calls.Add((type, from, to));

            if (_failures.TryGetValue(type, out var failure))
            {
                throw failure;
            }

            if (_requestFailures.TryGetValue((type, from), out var requestFailure))
            {
                requestFailure.Before?.Invoke();
                throw requestFailure.Failure;
            }

            return Task.FromResult(_available
                .Where(r => r.IndexType == type && r.ReferenceDate >= from && r.ReferenceDate <= to)
                .AsEnumerable());
        }
    }

    private sealed class IndexRateRepositoryStub : IIndexRateRepository
    {
        private readonly Dictionary<(IndexType, DateOnly), IndexRate> _rates = [];

        public int Count => _rates.Count;

        public void Seed(params IndexRate[] rates) => UpsertAsync(rates);

        public IndexRate? Get(IndexType type, DateOnly date) => _rates.GetValueOrDefault((type, date));

        public void Remove(IndexType type, DateOnly date) => _rates.Remove((type, date));

        // Roda antes da leitura do período, que confere o token como a consulta ao banco.
        public Action? BeforePeriodRead { get; set; }

        public Task<IEnumerable<IndexRate>> GetByIndexTypeAndPeriodAsync(IndexType indexType, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        {
            BeforePeriodRead?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult(_rates.Values
                .Where(r => r.IndexType == indexType && r.ReferenceDate >= from && r.ReferenceDate <= to)
                .AsEnumerable());
        }

        public Task<IndexRate?> GetLastBeforeAsync(IndexType indexType, DateOnly date) =>
            Task.FromResult(_rates.Values
                .Where(r => r.IndexType == indexType && r.ReferenceDate < date)
                .OrderByDescending(r => r.ReferenceDate)
                .FirstOrDefault());

        public Task<DateOnly?> GetLastReferenceDateAsync(IndexType indexType, CancellationToken cancellationToken = default) =>
            Task.FromResult(_rates.Values
                .Where(r => r.IndexType == indexType)
                .Select(r => (DateOnly?)r.ReferenceDate)
                .Max());

        // Mesma semântica do repositório real: o par tipo e data é a chave; repetir atualiza.
        public Task UpsertAsync(IEnumerable<IndexRate> rates)
        {
            foreach (var rate in rates)
            {
                _rates[(rate.IndexType, rate.ReferenceDate)] = rate;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class HolidayRepositoryStub : IHolidayRepository
    {
        private readonly IEnumerable<Holiday> _holidays;

        public HolidayRepositoryStub(IEnumerable<Holiday> holidays)
        {
            _holidays = holidays;
        }

        public Task<IEnumerable<Holiday>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(_holidays);
    }

    private sealed class LoggerStub : ILogger<ImportIndexRatesUseCase>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
