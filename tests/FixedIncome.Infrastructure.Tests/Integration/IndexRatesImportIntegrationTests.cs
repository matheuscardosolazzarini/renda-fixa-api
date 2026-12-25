using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using FixedIncome.Application;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Providers;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.ValueObjects;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Infrastructure.Jobs;
using FixedIncome.Infrastructure.Providers;
using FixedIncome.Infrastructure.Repositories;
using FixedIncome.Infrastructure.Tests.Providers;
using FixedIncome.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FixedIncome.Infrastructure.Tests.Integration;

// Importação de cotações de ponta a ponta: SgsIndexRateProvider, repositórios e caso de uso de verdade
// contra o PostgreSQL do teste (com as migrations), e só o Banco Central simulado, na camada HTTP.
// Quem grava (Arrange), quem executa o caso de uso (Act) e quem lê (Assert) usam contextos diferentes.
[Collection("PostgreSQL")]
public class IndexRatesImportIntegrationTests : IDisposable
{
    // 01/05/2025 01:30 UTC ainda é 30/04/2025 22:30 em Brasília. A data de "hoje" do caso de uso é a
    // de Brasília (R-01): se ele usasse a UTC, as requisições terminariam em 01/05/2025.
    private static readonly DateTimeOffset UtcNow = new(2025, 5, 1, 1, 30, 0, TimeSpan.Zero);

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    private readonly PostgreSqlFixture _fixture;
    private readonly string _connectionString;
    private readonly DbContextOptions<FixedIncomeDbContext> _options;
    private readonly List<IDisposable> _disposables = [];

    public IndexRatesImportIntegrationTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _connectionString = fixture.CreateDatabase();
        _options = new DbContextOptionsBuilder<FixedIncomeDbContext>()
            .UseNpgsql(_connectionString)
            .Options;
    }

    [Fact]
    public async Task Primeira_execucao_grava_o_cdi_e_o_ipca_buscados_desde_2020_01_01_ate_hoje()
    {
        // Arrange
        // Dias úteis de 2025: terça 15, quarta 16 e quinta 17/04, e terça 22/04 (depois da Paixão, 18/04,
        // e de Tiradentes, 21/04). O IPCA mensal é datado no dia 1; 01/04 é só massa de teste
        // (no mercado, o IPCA de abril só sai em maio).
        var stub = new SgsHandlerStub(
            cdi: [("15/04/2025", "0.055131"), ("16/04/2025", "0.055132"), ("17/04/2025", "0.055133"), ("22/04/2025", "0.055134")],
            ipca: [("01/02/2025", "1.31"), ("01/03/2025", "0.56"), ("01/04/2025", "0.43")]);
        var useCase = CreateUseCase(stub);

        // Act
        var response = await useCase.ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(4, response.Data!.CdiImported);
        Assert.Equal(0, response.Data.CdiDiscarded);
        Assert.Equal(3, response.Data.IpcaImported);
        Assert.Equal(
            new[]
            {
                "/dados/serie/bcdata.sgs.12/dados?formato=json&dataInicial=01/01/2020&dataFinal=30/04/2025",
                "/dados/serie/bcdata.sgs.433/dados?formato=json&dataInicial=01/01/2020&dataFinal=30/04/2025",
            },
            stub.RequestedPaths);
        Assert.Equal(
            new[]
            {
                (new DateOnly(2025, 4, 15), 0.055131m),
                (new DateOnly(2025, 4, 16), 0.055132m),
                (new DateOnly(2025, 4, 17), 0.055133m),
                (new DateOnly(2025, 4, 22), 0.055134m),
            },
            await ReadRatesAsync(IndexType.Cdi));
        Assert.Equal(
            new[]
            {
                (new DateOnly(2025, 2, 1), 1.31m),
                (new DateOnly(2025, 3, 1), 0.56m),
                (new DateOnly(2025, 4, 1), 0.43m),
            },
            await ReadRatesAsync(IndexType.Ipca));
    }

    [Fact]
    public async Task Segunda_execucao_no_mesmo_dia_nao_duplica_nem_altera_os_registros()
    {
        // Arrange
        var stub = new SgsHandlerStub(
            cdi: [("16/04/2025", "0.055132"), ("17/04/2025", "0.055133"), ("22/04/2025", "0.055134")],
            ipca: [("01/03/2025", "0.56"), ("01/04/2025", "0.43")]);
        var first = await CreateUseCase(stub).ExecuteAsync();
        var afterFirst = await ReadAllAsync();
        stub.ClearRequests();

        // Act
        // Um caso de uso novo, com contexto novo, como a próxima execução do job.
        var second = await CreateUseCase(stub).ExecuteAsync();

        // Assert
        Assert.Equal(3, first.Data!.CdiImported);
        Assert.Equal(2, first.Data.IpcaImported);
        Assert.Equal(200, second.StatusCode);
        Assert.Equal(0, second.Data!.CdiImported);
        Assert.Equal(0, second.Data.IpcaImported);
        Assert.Equal(5, afterFirst.Count);
        // Mesmos registros, com os mesmos Ids e valores: nada foi duplicado nem reinserido.
        Assert.Equal(afterFirst, await ReadAllAsync());
    }

    [Fact]
    public async Task Execucao_incremental_do_cdi_pula_paixao_fim_de_semana_e_tiradentes_ate_o_proximo_dia_util()
    {
        // Arrange
        // Última cotação gravada: quinta 17/04/2025. Depois vêm Paixão (sex 18/04), sábado, domingo e
        // Tiradentes (seg 21/04): o próximo dia útil é terça 22/04, não o dia seguinte (18/04).
        // As séries vão sem buraco até a última cotação, para que só a busca incremental tenha o que pedir.
        var earlierCdi = await SeedSeriesAsync(IndexType.Cdi, new DateOnly(2025, 4, 16));
        await SeedSeriesAsync(IndexType.Ipca, new DateOnly(2025, 3, 1));
        await SeedAsync(
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 17), 0.055133m),
            new IndexRate(IndexType.Ipca, new DateOnly(2025, 4, 1), 0.43m));
        var stub = new SgsHandlerStub(
            cdi: [("17/04/2025", "0.055133"), ("22/04/2025", "0.055134"), ("23/04/2025", "0.055135")],
            ipca: []);

        // Act
        var response = await CreateUseCase(stub).ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(
            new[] { "/dados/serie/bcdata.sgs.12/dados?formato=json&dataInicial=22/04/2025&dataFinal=30/04/2025" },
            stub.RequestedPaths);
        Assert.Equal(2, response.Data!.CdiImported);
        Assert.Equal(
            earlierCdi.Concat(new[]
            {
                (new DateOnly(2025, 4, 17), 0.055133m),
                (new DateOnly(2025, 4, 22), 0.055134m),
                (new DateOnly(2025, 4, 23), 0.055135m),
            }),
            await ReadRatesAsync(IndexType.Cdi));
    }

    [Fact]
    public async Task Cotacao_de_cdi_em_dia_nao_util_e_descartada_e_nao_grava_linha()
    {
        // Arrange
        // 19/04/2025 é sábado e 21/04/2025 é Tiradentes (feriado da tabela semeada pelas migrations).
        var stub = new SgsHandlerStub(
            cdi: [("17/04/2025", "0.055133"), ("19/04/2025", "0.055140"), ("21/04/2025", "0.055141"), ("22/04/2025", "0.055134")],
            ipca: []);

        // Act
        var response = await CreateUseCase(stub).ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(2, response.Data!.CdiImported);
        Assert.Equal(2, response.Data.CdiDiscarded);
        Assert.Equal(
            new[]
            {
                (new DateOnly(2025, 4, 17), 0.055133m),
                (new DateOnly(2025, 4, 22), 0.055134m),
            },
            await ReadRatesAsync(IndexType.Cdi));
    }

    [Fact]
    public async Task Cotacao_fora_da_faixa_na_resposta_do_sgs_falha_a_serie_sem_gravar_nada_e_importa_a_outra()
    {
        // Arrange
        // Só a cotação de 17/04 passa do máximo do CDI: as outras da mesma resposta também não são gravadas.
        var stub = new SgsHandlerStub(
            cdi: [("16/04/2025", "0.055132"), ("17/04/2025", "5.000001"), ("22/04/2025", "0.055134")],
            ipca: [("01/03/2025", "0.56"), ("01/04/2025", "0.43")]);

        // Act
        var response = await CreateUseCase(stub).ExecuteAsync();

        // Assert
        Assert.Equal(500, response.StatusCode);
        Assert.Equal("Falha ao importar as cotações de Cdi.", response.Message);
        Assert.Empty(await ReadRatesAsync(IndexType.Cdi));
        Assert.Equal(
            new[]
            {
                (new DateOnly(2025, 3, 1), 0.56m),
                (new DateOnly(2025, 4, 1), 0.43m),
            },
            await ReadRatesAsync(IndexType.Ipca));
    }

    [Fact]
    public async Task Valor_fora_da_faixa_registra_a_serie_a_data_e_o_valor_recusados_no_log()
    {
        // Arrange
        var stub = new SgsHandlerStub(
            cdi: [("16/04/2025", "0.055132"), ("17/04/2025", "5.000001"), ("22/04/2025", "0.055134")],
            ipca: []);
        var log = new LogCapture();
        using var loggerFactory = LoggerFactory.Create(logging => logging.AddProvider(log));
        var useCase = CreateUseCase(stub, logger: loggerFactory.CreateLogger<ImportIndexRatesUseCase>());

        // Act
        await useCase.ExecuteAsync();

        // Assert
        var failure = Assert.Single(log.Failures);
        Assert.Equal("Falha ao importar as cotações de Cdi.", failure.Message);
        Assert.Contains("Cotação recusada de Cdi para 2025-04-17: 5.000001.", failure.Exception?.ToString());
    }

    [Fact]
    public async Task Execucao_incremental_do_cdi_em_2035_pula_o_carnaval_do_seed_estendido_ate_o_proximo_dia_util()
    {
        // Arrange
        // Última cotação gravada: sexta 02/02/2035. Segunda 05/02 e terça 06/02 são Carnaval (Páscoa em
        // 25/03/2035), então o próximo dia útil é quarta 07/02. "Hoje" é quinta 08/02/2035, em Brasília.
        await SeedAsync(new IndexRate(IndexType.Cdi, new DateOnly(2035, 2, 2), 0.055133m));
        var stub = new SgsHandlerStub(
            cdi: [("02/02/2035", "0.055133"), ("07/02/2035", "0.055134"), ("08/02/2035", "0.055135")],
            ipca: []);

        // Act
        var response = await CreateUseCase(stub, new DateTimeOffset(2035, 2, 8, 15, 0, 0, TimeSpan.Zero)).ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(2, response.Data!.CdiImported);
        Assert.Contains(
            "/dados/serie/bcdata.sgs.12/dados?formato=json&dataInicial=07/02/2035&dataFinal=08/02/2035",
            stub.RequestedPaths);
        Assert.Equal(
            new[]
            {
                (new DateOnly(2035, 2, 2), 0.055133m),
                (new DateOnly(2035, 2, 7), 0.055134m),
                (new DateOnly(2035, 2, 8), 0.055135m),
            },
            await ReadRatesAsync(IndexType.Cdi));
    }

    [Fact]
    public async Task Cotacao_de_cdi_no_carnaval_de_2035_e_descartada_e_a_importacao_nao_falha_por_cobertura()
    {
        // Arrange
        // Primeira execução com "hoje" em 08/02/2035: o calendário real do banco precisa cobrir 2035.
        // 05/02 e 06/02/2035 são Carnaval (feriado do seed estendido) e 03/02 é sábado.
        var stub = new SgsHandlerStub(
            cdi: [("02/02/2035", "0.055133"), ("03/02/2035", "0.055140"), ("05/02/2035", "0.055141"), ("06/02/2035", "0.055142"), ("07/02/2035", "0.055134")],
            ipca: []);

        // Act
        var response = await CreateUseCase(stub, new DateTimeOffset(2035, 2, 8, 15, 0, 0, TimeSpan.Zero)).ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(2, response.Data!.CdiImported);
        Assert.Equal(3, response.Data.CdiDiscarded);
        Assert.Equal(
            new[]
            {
                (new DateOnly(2035, 2, 2), 0.055133m),
                (new DateOnly(2035, 2, 7), 0.055134m),
            },
            await ReadRatesAsync(IndexType.Cdi));
    }

    [Fact]
    public async Task Ipca_ja_importado_ate_o_mes_corrente_nao_e_buscado_de_novo()
    {
        // Arrange
        // Hoje é 30/04/2025. O cenário semeia o IPCA de abril (01/04) só para exercitar o corte from > hoje:
        // a busca recomeçaria em 01/05, depois de hoje, e por isso não existe. No mercado, o IPCA de abril
        // só sai em maio; aqui a data serve apenas de massa.
        // O CDI está atrasado um dia (29/04), então a requisição de CDI existe e a de IPCA não.
        // O IPCA vai sem buraco, para não haver lacuna a pedir.
        var earlierIpca = await SeedSeriesAsync(IndexType.Ipca, new DateOnly(2025, 3, 1));
        await SeedAsync(
            new IndexRate(IndexType.Ipca, new DateOnly(2025, 4, 1), 0.43m),
            new IndexRate(IndexType.Cdi, new DateOnly(2025, 4, 29), 0.055133m));
        var stub = new SgsHandlerStub(
            cdi: [("30/04/2025", "0.055134")],
            ipca: [("01/04/2025", "0.43"), ("01/05/2025", "0.99")]);

        // Act
        var response = await CreateUseCase(stub).ExecuteAsync();

        // Assert
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(0, response.Data!.IpcaImported);
        Assert.DoesNotContain(stub.RequestedPaths, p => p.Contains("bcdata.sgs.433"));
        Assert.Contains(stub.RequestedPaths, p => p.Contains("bcdata.sgs.12"));
        Assert.Equal(
            earlierIpca.Append((new DateOnly(2025, 4, 1), 0.43m)),
            await ReadRatesAsync(IndexType.Ipca));
    }

    [Fact]
    public async Task Job_de_importacao_inteiro_grava_as_cotacoes_no_banco_via_conteiner_de_di()
    {
        // Arrange
        var stub = new SgsHandlerStub(
            cdi: [("16/04/2025", "0.055132"), ("17/04/2025", "0.055133"), ("22/04/2025", "0.055134")],
            ipca: [("01/03/2025", "0.56"), ("01/04/2025", "0.43")]);
        var services = new ServiceCollection();
        services.AddLogging();
        // Antes do AddApplication, que registra o relógio de produção com TryAdd.
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(UtcNow));
        services.AddApplication();
        services.AddInfrastructure(_connectionString);
        // Troca o handler de rede do provedor pelo Banco Central simulado; a resiliência e a checagem
        // do corpo de AddInfrastructure continuam no pipeline.
        services.AddHttpClient<IIndexRateProvider, SgsIndexRateProvider>()
            .ConfigurePrimaryHttpMessageHandler(() => stub);
        services.AddIndexRatesImportJob(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["IndexRatesImport:Enabled"] = "true" })
            .Build());
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        var job = provider.GetRequiredService<IndexRatesImportJob>();

        // Act
        await job.StartAsync(CancellationToken.None);
        try
        {
            await WaitUntilAsync(
                async () => (await ReadRatesAsync(IndexType.Cdi)).Count == 3
                            && (await ReadRatesAsync(IndexType.Ipca)).Count == 2);
        }
        finally
        {
            await job.StopAsync(CancellationToken.None);
        }

        // Assert
        Assert.Equal(
            new[]
            {
                (new DateOnly(2025, 4, 16), 0.055132m),
                (new DateOnly(2025, 4, 17), 0.055133m),
                (new DateOnly(2025, 4, 22), 0.055134m),
            },
            await ReadRatesAsync(IndexType.Cdi));
        Assert.Equal(
            new[]
            {
                (new DateOnly(2025, 3, 1), 0.56m),
                (new DateOnly(2025, 4, 1), 0.43m),
            },
            await ReadRatesAsync(IndexType.Ipca));
        Assert.Equal(TaskStatus.RanToCompletion, job.ExecuteTask!.Status);
    }

    [Fact]
    public async Task Corpo_que_nao_termina_falha_o_primeiro_ciclo_e_o_segundo_importa_sem_reiniciar_o_job()
    {
        // Arrange
        // As 4 tentativas do CDI no primeiro ciclo não terminam; dali em diante o SGS responde.
        await using var server = new SlowSgsServerStub(slowResponses: 4);
        var log = new LogCapture();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(log));
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(UtcNow));
        services.AddApplication();
        services.AddInfrastructure(_connectionString, server.Url);
        services.Configure<HttpStandardResilienceOptions>("IIndexRateProvider-standard", options =>
        {
            options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(500);
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.UseJitter = false;
        });
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        using var job = new IndexRatesImportJob(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<IndexRatesImportJob>>(),
            TimeSpan.FromMilliseconds(100));

        // Act
        await job.StartAsync(CancellationToken.None);
        try
        {
            await WaitUntilAsync(
                async () => (await ReadRatesAsync(IndexType.Cdi)).Count == 2, TimeSpan.FromSeconds(10));
        }
        finally
        {
            // O servidor sai primeiro: sem a correção, o job fica preso lendo o corpo e não pararia.
            await server.DisposeAsync();
            await job.StopAsync(CancellationToken.None);
        }

        // Assert
        Assert.Contains("Falha ao importar as cotações de Cdi.", log.Errors);
        Assert.Equal(
            new[]
            {
                (new DateOnly(2025, 4, 16), 0.055132m),
                (new DateOnly(2025, 4, 17), 0.055133m),
            },
            await ReadRatesAsync(IndexType.Cdi));
    }

    [Fact]
    public async Task Lacuna_preenchida_faz_a_projecao_que_dava_400_passar_a_200()
    {
        // Arrange
        // CDB a 100% do CDI depositado em 01/04/2025: atravessa os dias 08 e 09/04, que faltam na série.
        var ids = await SeedScenarioWithGapsAsync();
        var stub = GapStub();
        await using var provider = BuildProvider(stub);
        var before = await ProjectAsync(provider, ids.CdiAcrossGap, new DateOnly(2025, 4, 30));

        // Act
        var import = await ImportAsync(provider);

        // Assert
        var after = await ProjectAsync(provider, ids.CdiAcrossGap, new DateOnly(2025, 4, 30));
        Assert.Equal(400, before.StatusCode);
        Assert.Equal(200, import.StatusCode);
        Assert.Equal(2, import.Data!.CdiImported);
        Assert.Equal(1, import.Data.IpcaImported);
        Assert.Equal(200, after.StatusCode);
        // 19 dias úteis de 01/04 a 29/04: 17 a 0,05% ao dia e os 2 recuperados a 0,07%.
        // 1,0005^17 x 1,0007^2 = 1,00994653; 10.000 x 1,00994653 = 10.099,47.
        Assert.Equal(19, after.Data!.BusinessDays);
        Assert.Equal(10_099.47m, after.Data.GrossAmount);
        Assert.False(after.Data.IsProjected);
        Assert.Equal(
            new[]
            {
                "/dados/serie/bcdata.sgs.12/dados?formato=json&dataInicial=29/04/2025&dataFinal=30/04/2025",
                "/dados/serie/bcdata.sgs.12/dados?formato=json&dataInicial=08/04/2025&dataFinal=09/04/2025",
                "/dados/serie/bcdata.sgs.433/dados?formato=json&dataInicial=01/04/2025&dataFinal=30/04/2025",
                "/dados/serie/bcdata.sgs.433/dados?formato=json&dataInicial=31/12/2023&dataFinal=01/01/2024",
            },
            stub.RequestedPaths);
    }

    [Fact]
    public async Task Preenchimento_nao_muda_a_data_padrao_nem_as_projecoes_que_nao_dependiam_da_lacuna()
    {
        // Arrange
        // O depósito em CDI de 14/04 começa depois da lacuna, e o IPCA que falta (01/2024) é anterior aos 12 meses
        // que o IPCA+ usa para projetar abril de 2025.
        var ids = await SeedScenarioWithGapsAsync();
        await using var provider = BuildProvider(GapStub());
        var cdiBefore = await ProjectAsync(provider, ids.CdiAfterGap, referenceDate: null);
        var ipcaBefore = await ProjectAsync(provider, ids.Ipca, referenceDate: null);

        // Act
        var import = await ImportAsync(provider);

        // Assert
        var cdiAfter = await ProjectAsync(provider, ids.CdiAfterGap, referenceDate: null);
        var ipcaAfter = await ProjectAsync(provider, ids.Ipca, referenceDate: null);
        Assert.Equal(2, import.Data!.CdiImported);
        Assert.Equal(1, import.Data.IpcaImported);
        Assert.Equal(200, cdiBefore.StatusCode);
        Assert.Equal(200, ipcaBefore.StatusCode);
        Assert.Equal(new DateOnly(2025, 4, 30), cdiBefore.Data!.ReferenceDate);
        Assert.True(ipcaBefore.Data!.IsProjected);
        Assert.Equal(cdiBefore.Data, cdiAfter.Data);
        Assert.Equal(ipcaBefore.Data, ipcaAfter.Data);
    }

    [Fact]
    public async Task Banco_inalcancavel_durante_a_importacao_registra_erro_com_a_excecao_nas_duas_series()
    {
        // Arrange: a porta é liberada logo depois de reservada, e ninguém responde nela.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var log = new LogCapture();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(log));
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(UtcNow));
        services.AddApplication();
        services.AddInfrastructure(
            $"Host=127.0.0.1;Port={port};Database=fixedincome;Username=fixedincome;Password=fixedincome");
        services.AddHttpClient<IIndexRateProvider, SgsIndexRateProvider>()
            .ConfigurePrimaryHttpMessageHandler(() => new SgsHandlerStub(cdi: [], ipca: []));
        await using var provider = services.BuildServiceProvider(validateScopes: true);

        // Act
        var response = await ImportAsync(provider);

        // Assert
        Assert.Equal(500, response.StatusCode);
        var cdi = Assert.Single(log.Failures, failure => failure.Message == "Falha ao importar as cotações de Cdi.");
        var ipca = Assert.Single(log.Failures, failure => failure.Message == "Falha ao importar as cotações de Ipca.");
        Assert.Contains("Npgsql.NpgsqlException", cdi.Exception?.ToString());
        Assert.Contains("Npgsql.NpgsqlException", ipca.Exception?.ToString());
    }

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        _fixture.DropDatabase(_connectionString);

        GC.SuppressFinalize(this);
    }

    private FixedIncomeDbContext NewContext()
    {
        var context = new FixedIncomeDbContext(_options);
        _disposables.Add(context);
        return context;
    }

    // Caso de uso real sobre um contexto só dele, diferente dos usados para gravar e ler no teste.
    private ImportIndexRatesUseCase CreateUseCase(
        SgsHandlerStub stub, DateTimeOffset? utcNow = null, ILogger<ImportIndexRatesUseCase>? logger = null)
    {
        var context = NewContext();
        var client = new HttpClient(stub) { BaseAddress = SgsIndexRateProvider.BaseAddress };
        _disposables.Add(client);

        return new ImportIndexRatesUseCase(
            new SgsIndexRateProvider(client, NullLogger<SgsIndexRateProvider>.Instance),
            new IndexRateRepository(context),
            new HolidayRepository(context),
            new FixedTimeProvider(utcNow ?? UtcNow),
            logger ?? NullLogger<ImportIndexRatesUseCase>.Instance);
    }

    // Cotações de todos os dias úteis (CDI, pelos feriados do banco) ou de todos os meses (IPCA) desde o início
    // da série até last, menos as datas de missing. Devolve o que gravou, em ordem de data.
    private async Task<List<(DateOnly Date, decimal Value)>> SeedSeriesAsync(
        IndexType type, DateOnly last, params DateOnly[] missing)
    {
        var dates = new List<DateOnly>();

        if (type == IndexType.Cdi)
        {
            var calendar = new BusinessDayCalendar(await new HolidayRepository(NewContext()).GetAllAsync());
            dates.AddRange(calendar.BusinessDaysBetween(IndexRate.SeriesStart, last.AddDays(1)));
        }
        else
        {
            for (var month = IndexRate.SeriesStart; month <= last; month = month.AddMonths(1))
            {
                dates.Add(month);
            }
        }

        var value = type == IndexType.Cdi ? 0.05m : 0.43m;
        var seeded = dates.Except(missing).Select(date => (Date: date, Value: value)).ToList();
        await SeedAsync(seeded.Select(r => new IndexRate(type, r.Date, r.Value)).ToArray());

        return seeded;
    }

    // Séries até 29/04/2025 (CDI) e 01/03/2025 (IPCA), sem 08 e 09/04/2025 no CDI e sem 01/2024 no IPCA.
    private async Task<(Guid CdiAcrossGap, Guid CdiAfterGap, Guid Ipca)> SeedScenarioWithGapsAsync()
    {
        await SeedSeriesAsync(
            IndexType.Cdi, new DateOnly(2025, 4, 29), new DateOnly(2025, 4, 8), new DateOnly(2025, 4, 9));
        await SeedSeriesAsync(IndexType.Ipca, new DateOnly(2025, 3, 1), new DateOnly(2024, 1, 1));

        var cdb = new FixedIncomeAsset(TestOwner.Id, "CDB CDI", "Banco", AssetType.Cdb, IndexType.Cdi, 100m,
            new DateOnly(2025, 4, 1), new DateOnly(2027, 4, 1));
        var ipca = new FixedIncomeAsset(TestOwner.Id, "CDB IPCA", "Banco", AssetType.Cdb, IndexType.Ipca, 6m,
            new DateOnly(2025, 4, 1), new DateOnly(2027, 4, 1));
        var across = new Position(cdb, 10_000m, new DateOnly(2025, 4, 1));
        var after = new Position(cdb, 10_000m, new DateOnly(2025, 4, 14));
        var ipcaPosition = new Position(ipca, 10_000m, new DateOnly(2025, 4, 1));

        await using var context = new FixedIncomeDbContext(_options);
        context.AddRange(cdb, ipca, across, after, ipcaPosition);
        await context.SaveChangesAsync();

        return (across.Id, after.Id, ipcaPosition.Id);
    }

    // Valores diferentes dos já gravados (0,05 e 0,43): se uma cotação recuperada passasse a valer como a
    // última ou entrasse na janela de 12 meses, as projeções que não dependiam da lacuna mudariam.
    private static SgsHandlerStub GapStub() => new(
        cdi: [("08/04/2025", "0.07"), ("09/04/2025", "0.07")],
        ipca: [("01/01/2024", "0.99")]);

    // Aplicação e infraestrutura como em produção, com o Banco Central simulado e o relógio fixo.
    private ServiceProvider BuildProvider(SgsHandlerStub stub)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // Antes do AddApplication, que registra o relógio de produção com TryAdd.
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(UtcNow));
        services.AddApplication();
        services.AddInfrastructure(_connectionString);
        services.AddHttpClient<IIndexRateProvider, SgsIndexRateProvider>()
            .ConfigurePrimaryHttpMessageHandler(() => stub);

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static async Task<ApiResponse<ImportIndexRatesResponse>> ImportAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IImportIndexRatesUseCase>().ExecuteAsync();
    }

    private static async Task<ApiResponse<PositionProjectionResponse>> ProjectAsync(
        ServiceProvider provider, Guid positionId, DateOnly? referenceDate)
    {
        await using var scope = provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IGetPositionProjectionUseCase>()
            .ExecuteAsync(TestOwner.Id, positionId, referenceDate);
    }

    private async Task SeedAsync(params IndexRate[] rates)
    {
        await using var context = new FixedIncomeDbContext(_options);
        context.IndexRates.AddRange(rates);
        await context.SaveChangesAsync();
    }

    private async Task<List<(DateOnly Date, decimal Value)>> ReadRatesAsync(IndexType type)
    {
        await using var context = new FixedIncomeDbContext(_options);
        var rates = await context.IndexRates
            .AsNoTracking()
            .Where(r => r.IndexType == type)
            .OrderBy(r => r.ReferenceDate)
            .ToListAsync();

        return rates.Select(r => (r.ReferenceDate, r.Value)).ToList();
    }

    private async Task<List<(Guid Id, IndexType Type, DateOnly Date, decimal Value)>> ReadAllAsync()
    {
        await using var context = new FixedIncomeDbContext(_options);
        var rates = await context.IndexRates
            .AsNoTracking()
            .OrderBy(r => r.IndexType)
            .ThenBy(r => r.ReferenceDate)
            .ToListAsync();

        return rates.Select(r => (r.Id, r.IndexType, r.ReferenceDate, r.Value)).ToList();
    }

    // Espera por condição com prazo fixo, sem pausa fixa: a primeira checagem é imediata.
    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan? waitLimit = null)
    {
        var limit = waitLimit ?? WaitLimit;
        var stopwatch = Stopwatch.StartNew();

        while (!await condition())
        {
            if (stopwatch.Elapsed > limit)
            {
                Assert.Fail($"As cotações não apareceram no banco em {limit.TotalSeconds:0} s.");
            }

            await Task.Delay(50);
        }
    }

    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<(string Message, Exception? Exception)> _failures = new();

        public IReadOnlyCollection<(string Message, Exception? Exception)> Failures => _failures.ToArray();

        public IReadOnlyCollection<string> Errors => _failures.Select(failure => failure.Message).ToArray();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                _failures.Enqueue((formatter(state, exception), exception));
            }
        }

        public void Dispose()
        {
        }
    }

    // Relógio fixo: o instante é o informado e o fuso local é o de Brasília (UTC-3, sem horário de
    // verão desde 2019), para GetLocalNow() não depender do fuso nem do tzdata da máquina.
    private sealed class FixedTimeProvider : TimeProvider
    {
        private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.CreateCustomTimeZone(
            "America/Sao_Paulo", TimeSpan.FromHours(-3), "Brasília", "Brasília");

        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override TimeZoneInfo LocalTimeZone => SaoPaulo;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    // Banco Central simulado: responde pela série da URL (12 = CDI, 433 = IPCA) como o SGS, só com as
    // cotações dentro de dataInicial..dataFinal; período sem cotação vira 404 "Value(s) not found";
    // dataInicial igual a dataFinal vira 400. Registra as URLs recebidas.
    private sealed class SgsHandlerStub : HttpMessageHandler
    {
        private static readonly Regex SeriesPattern = new(@"bcdata\.sgs\.(\d+)", RegexOptions.Compiled);

        private readonly Dictionary<int, List<(DateOnly Date, string Raw, string Value)>> _series;
        private readonly ConcurrentQueue<string> _requests = new();

        public SgsHandlerStub((string Date, string Value)[] cdi, (string Date, string Value)[] ipca)
        {
            _series = new Dictionary<int, List<(DateOnly, string, string)>>
            {
                [12] = Parse(cdi),
                [433] = Parse(ipca),
            };
        }

        public IReadOnlyList<string> RequestedPaths => _requests.ToList();

        public void ClearRequests() => _requests.Clear();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            _requests.Enqueue(uri.PathAndQuery);

            var seriesMatch = SeriesPattern.Match(uri.AbsolutePath);
            if (!seriesMatch.Success || !_series.TryGetValue(int.Parse(seriesMatch.Groups[1].Value), out var quotes))
            {
                throw new InvalidOperationException($"Série desconhecida na URL: {uri}");
            }

            var query = HttpUtility.ParseQueryString(uri.Query);
            if (query["dataInicial"] == query["dataFinal"])
            {
                return Task.FromResult(Respond(
                    HttpStatusCode.BadRequest, """{"erro":"DataFinal deve ser maior que dataInicial."}"""));
            }

            var from = DateOnly.ParseExact(query["dataInicial"]!, "dd/MM/yyyy", CultureInfo.InvariantCulture);
            var to = DateOnly.ParseExact(query["dataFinal"]!, "dd/MM/yyyy", CultureInfo.InvariantCulture);
            var inPeriod = quotes.Where(q => q.Date >= from && q.Date <= to).ToList();

            if (inPeriod.Count == 0)
            {
                return Task.FromResult(Respond(HttpStatusCode.NotFound, "Value(s) not found"));
            }

            var items = inPeriod.Select(q => $$"""{"data":"{{q.Raw}}","valor":"{{q.Value}}"}""");
            return Task.FromResult(Respond(HttpStatusCode.OK, $"[{string.Join(",", items)}]"));
        }

        private static List<(DateOnly, string, string)> Parse((string Date, string Value)[] quotes) =>
            quotes
                .Select(q => (DateOnly.ParseExact(q.Date, "dd/MM/yyyy", CultureInfo.InvariantCulture), q.Date, q.Value))
                .ToList();

        private static HttpResponseMessage Respond(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
