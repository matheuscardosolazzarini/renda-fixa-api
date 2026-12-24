using System.Diagnostics;

namespace FixedIncome.Api.Tests;

// Processo real, pelo mesmo motivo de MissingConnectionStringStartupTests: o que se afirma é o
// exit code e a saída da partida.
public class AllowedHostsStartupTests
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData("")]
    [InlineData(";")]
    [InlineData("   ")]
    [InlineData(" ; ")]
    public async Task Lista_de_hosts_vazia_impede_a_partida(string value)
    {
        // Arrange
        var startInfo = StartInfo(Path.GetDirectoryName(typeof(Program).Assembly.Location)!);
        // Linha de comando, e não variável de ambiente, para o valor vazio chegar igual em todo sistema.
        startInfo.ArgumentList.Add($"--AllowedHosts={value}");

        // Act
        var (exitCode, output) = await RunAsync(startInfo);

        // Assert
        AssertRefused(exitCode, output);
    }

    [Fact]
    public async Task Sem_a_chave_de_hosts_a_partida_e_impedida()
    {
        // Arrange
        // Numa pasta sem appsettings.json, a chave não vem de lugar nenhum.
        var emptyDirectory = Directory.CreateTempSubdirectory();
        var startInfo = StartInfo(emptyDirectory.FullName);

        try
        {
            // Act
            var (exitCode, output) = await RunAsync(startInfo);

            // Assert
            AssertRefused(exitCode, output);
        }
        finally
        {
            emptyDirectory.Delete(recursive: true);
        }
    }

    private static void AssertRefused(int exitCode, string output)
    {
        Assert.Equal(1, exitCode);
        Assert.Contains("Configuração inválida para AllowedHosts", output);
        Assert.DoesNotContain("   at ", output);
        Assert.DoesNotContain("Unhandled exception", output);
    }

    private static ProcessStartInfo StartInfo(string workingDirectory)
    {
        var apiDirectory = Path.GetDirectoryName(typeof(Program).Assembly.Location)!;
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(Path.Combine(apiDirectory, "FixedIncome.Api.dll"));
        startInfo.ArgumentList.Add("--IndexRatesImport:Enabled=false");

        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "Production";
        startInfo.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        startInfo.Environment.Remove("AllowedHosts");
        // Só precisa existir: a partida é recusada antes de qualquer acesso ao banco.
        startInfo.Environment["ConnectionStrings__DefaultConnection"] =
            "Host=sem-banco;Database=teste;Username=teste;Password=teste";

        return startInfo;
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(ProcessStartInfo startInfo)
    {
        using var process = new Process { StartInfo = startInfo };
        process.Start();
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(StartupTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("A API não encerrou sozinha: deveria recusar AllowedHosts na partida.");
        }

        return (process.ExitCode, await stdoutTask + await stderrTask);
    }
}
