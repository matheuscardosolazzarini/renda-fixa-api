using System.Text.RegularExpressions;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace FixedIncome.Infrastructure.Tests.Migrations;

// D-11 da F18. Cada teste parte de um banco vazio e sobe as migrations até onde precisa, como o bundle.
[Collection("PostgreSQL")]
public sealed class F18AssetOwnerMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261208051345_F14AssetConcurrencyToken";

    private const string RefusalMessage =
        "Ainda há investimentos ou depósitos sem dono. Apague-os antes de migrar (docs/EXECUCAO.md). Nada foi alterado.";

    private readonly PostgreSqlFixture _postgres;
    private readonly string _connectionString;

    public F18AssetOwnerMigrationTests(PostgreSqlFixture postgres)
    {
        _postgres = postgres;
        _connectionString = postgres.CreateEmptyDatabase();
    }

    public void Dispose() => _postgres.DropDatabase(_connectionString);

    [Fact]
    public async Task Banco_vazio_recebe_todas_as_migrations()
    {
        // Arrange
        await using var context = CreateContext();

        // Act
        await context.Database.MigrateAsync();

        // Assert
        var applied = await context.Database.GetAppliedMigrationsAsync();
        Assert.Contains(applied, migration => migration.EndsWith("_F18AssetOwner", StringComparison.Ordinal));
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Banco_com_carteira_sem_dono_recusa_a_migration_e_nada_muda(bool withDeposit)
    {
        // Arrange
        await MigrateToAsync(PreviousMigration);
        await using (var connection = await OpenAsync())
        {
            await InsertLegacyPortfolioAsync(connection, withDeposit);
        }

        var before = await SnapshotAsync();
        await using var context = CreateContext();

        // Act
        var act = () => context.Database.MigrateAsync();

        // Assert
        var exception = await Assert.ThrowsAsync<PostgresException>(act);
        Assert.Equal(RefusalMessage, exception.MessageText);
        Assert.Equal(before, await SnapshotAsync());
        Assert.Contains("fixed_income_asset=1", before);
        Assert.Contains(withDeposit ? "position=1" : "position=0", before);
    }

    // Sem a trava de tabela, a conferência não enxerga o que ainda não foi confirmado e a falha
    // passa a ser a do NOT NULL, com outra mensagem.
    [Fact]
    public async Task Investimento_gravado_enquanto_a_migration_comeca_e_visto_pela_conferencia()
    {
        // Arrange
        await MigrateToAsync(PreviousMigration);
        await using var writer = await OpenAsync();
        await using var transaction = await writer.BeginTransactionAsync();
        await InsertLegacyPortfolioAsync(writer, withDeposit: false);
        await using var observer = await OpenAsync();
        await using var context = CreateContext();

        // Act
        var migration = Task.Run(() => context.Database.MigrateAsync());
        await WaitUntilBlockedOrDoneAsync(observer, migration);
        await transaction.CommitAsync();

        // Assert
        var exception = await Assert.ThrowsAsync<PostgresException>(() => migration);
        Assert.Equal(RefusalMessage, exception.MessageText);
    }

    [Fact]
    public async Task Depois_da_limpeza_do_EXECUCAO_md_a_migration_passa_e_preserva_cotacoes_e_feriados()
    {
        // Arrange
        await MigrateToAsync(PreviousMigration);
        await using var connection = await OpenAsync();
        await InsertLegacyPortfolioAsync(connection, withDeposit: true);
        await ExecuteAsync(connection, """
            INSERT INTO index_rate (id, index_type, reference_date, value)
            VALUES (gen_random_uuid(), 'Cdi', DATE '2026-01-05', 0.05);
            """);
        var holidays = await CountAsync(connection, "holiday");

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            foreach (var statement in CleanupStatements())
            {
                await ExecuteAsync(connection, statement);
            }

            await transaction.CommitAsync();
        }

        await using var context = CreateContext();

        // Act
        await context.Database.MigrateAsync();

        // Assert
        Assert.Contains(
            await context.Database.GetAppliedMigrationsAsync(),
            migration => migration.EndsWith("_F18AssetOwner", StringComparison.Ordinal));
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.Equal(0, await CountAsync(connection, "fixed_income_asset"));
        Assert.Equal(0, await CountAsync(connection, "position"));
        Assert.Equal(1, await CountAsync(connection, "index_rate"));
        Assert.Equal(399, holidays);
        Assert.Equal(holidays, await CountAsync(connection, "holiday"));
    }

    [Fact]
    public async Task Coluna_do_dono_e_obrigatoria_sem_valor_padrao_e_com_indice()
    {
        // Arrange
        await using var context = CreateContext();

        // Act
        await context.Database.MigrateAsync();

        // Assert
        var column = await context.Database
            .SqlQueryRaw<string>("""
                SELECT data_type || '|' || is_nullable || '|' || coalesce(column_default, 'sem padrão') AS "Value"
                FROM information_schema.columns
                WHERE table_name = 'fixed_income_asset' AND column_name = 'owner_id'
                """)
            .ToListAsync();
        var index = await context.Database
            .SqlQueryRaw<string>("""
                SELECT indexdef AS "Value" FROM pg_indexes
                WHERE tablename = 'fixed_income_asset' AND indexname = 'IX_fixed_income_asset_owner_id'
                """)
            .ToListAsync();
        Assert.Equal("uuid|NO|sem padrão", Assert.Single(column));
        Assert.EndsWith("USING btree (owner_id)", Assert.Single(index));
    }

    [Fact]
    public async Task Volta_da_migration_tira_o_indice_e_a_coluna_mesmo_com_carteiras_de_duas_contas()
    {
        // Arrange
        await MigrateToAsync(PreviousMigration);
        var previous = await SnapshotAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        await using (var connection = await OpenAsync())
        {
            await ExecuteAsync(connection, """
                INSERT INTO fixed_income_asset (id, owner_id, name, issuer, asset_type, index_type, rate, issue_date, maturity_date)
                VALUES (gen_random_uuid(), gen_random_uuid(), 'CDB A', 'Banco X', 'Cdb', 'PreFixed', 10, DATE '2025-01-02', DATE '2027-01-04'),
                       (gen_random_uuid(), gen_random_uuid(), 'CDB B', 'Banco X', 'Cdb', 'PreFixed', 10, DATE '2025-01-02', DATE '2027-01-04');
                """);
        }

        // Act
        await MigrateToAsync(PreviousMigration);

        // Assert
        var reverted = await SnapshotAsync();
        Assert.Contains("fixed_income_asset=2", reverted);
        Assert.Equal(
            previous.Where(line => !line.StartsWith("fixed_income_asset=", StringComparison.Ordinal)),
            reverted.Where(line => !line.StartsWith("fixed_income_asset=", StringComparison.Ordinal)));
    }

    private FixedIncomeDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FixedIncomeDbContext>().UseNpgsql(_connectionString).Options);

    private async Task MigrateToAsync(string migration)
    {
        await using var context = CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(migration);
    }

    // Contagens, colunas, índices e histórico: o que precisa ficar igual quando a migration recusa.
    private async Task<List<string>> SnapshotAsync()
    {
        await using var context = CreateContext();

        return await context.Database
            .SqlQueryRaw<string>("""
                SELECT line AS "Value" FROM (
                    SELECT 'fixed_income_asset=' || count(*) AS line FROM fixed_income_asset
                    UNION ALL SELECT 'position=' || count(*) FROM position
                    UNION ALL SELECT 'coluna ' || table_name || '.' || column_name || ' ' || data_type || ' '
                        || is_nullable || ' ' || coalesce(column_default, '')
                        FROM information_schema.columns WHERE table_schema = 'public'
                    UNION ALL SELECT indexdef FROM pg_indexes WHERE schemaname = 'public'
                    UNION ALL SELECT 'migration ' || "MigrationId" FROM "__EFMigrationsHistory"
                ) AS snapshot
                ORDER BY line
                """)
            .ToListAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    // No esquema anterior à F18, sem a coluna do dono.
    private static async Task InsertLegacyPortfolioAsync(NpgsqlConnection connection, bool withDeposit)
    {
        var assetId = Guid.NewGuid();
        await ExecuteAsync(connection, $"""
            INSERT INTO fixed_income_asset (id, name, issuer, asset_type, index_type, rate, issue_date, maturity_date)
            VALUES ('{assetId}', 'CDB antigo', 'Banco X', 'Cdb', 'PreFixed', 10, DATE '2025-01-02', DATE '2027-01-04');
            """);

        if (withDeposit)
        {
            await ExecuteAsync(connection, $"""
                INSERT INTO position (id, asset_id, invested_amount, application_date)
                VALUES (gen_random_uuid(), '{assetId}', 1000, DATE '2025-06-02');
                """);
        }
    }

    // Os -c do comando de limpeza, tirados do documento que a pessoa segue.
    private static List<string> CleanupStatements()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FixedIncome.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var command = Assert.Single(
            File.ReadLines(Path.Combine(directory.FullName, "docs", "EXECUCAO.md")),
            line => line.StartsWith("docker compose exec -T db psql -1 ", StringComparison.Ordinal));

        var statements = Regex.Matches(command, "-c \"([^\"]+)\"").Select(match => match.Groups[1].Value).ToList();
        Assert.NotEmpty(statements);
        return statements;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task WaitUntilBlockedOrDoneAsync(NpgsqlConnection observer, Task migration)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!migration.IsCompleted)
        {
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
                observer);
            if ((long)(await command.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            await Task.Delay(50, deadline.Token);
        }
    }
}
