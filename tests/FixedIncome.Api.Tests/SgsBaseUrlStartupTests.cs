using System.Diagnostics;

namespace FixedIncome.Api.Tests;

// Processo real, pelo mesmo motivo de MissingConnectionStringStartupTests: o que se afirma é o
// exit code e a saída da partida.
public class SgsBaseUrlStartupTests
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData("abc")]
    [InlineData("ftp://x")]
    [InlineData("/caminho")]
    [InlineData("")]
    [InlineData("ftp://usuario:segredo-123@sgs.invalid")]
    public async Task Sgs_base_url_invalida_impede_a_partida_sem_repetir_o_valor(string valor)
    {
        // Arrange
        var apiDirectory = Path.GetDirectoryName(typeof(Program).Assembly.Location)!;
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = apiDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(Path.Combine(apiDirectory, "FixedIncome.Api.dll"));
        // Linha de comando, e não variável de ambiente, para o valor vazio chegar igual em todo sistema.
        startInfo.ArgumentList.Add($"--Sgs:BaseUrl={valor}");
        // A recusa vale mesmo com a importação desligada.
        startInfo.ArgumentList.Add("--IndexRatesImport:Enabled=false");

        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "Production";
        startInfo.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        // Só precisa existir: a partida é recusada antes de qualquer acesso ao banco.
        startInfo.Environment["ConnectionStrings__DefaultConnection"] =
            "Host=sem-banco;Database=teste;Username=teste;Password=teste";

        using var process = new Process { StartInfo = startInfo };

        // Act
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
            Assert.Fail("A API não encerrou sozinha: deveria recusar Sgs:BaseUrl na partida.");
        }

        var output = await stdoutTask + await stderrTask;

        // Assert
        Assert.Equal(1, process.ExitCode);
        Assert.Contains("Sgs:BaseUrl", output);
        if (valor.Length > 0)
        {
            Assert.DoesNotContain(valor, output);
        }

        Assert.DoesNotContain("segredo-123", output);
        Assert.DoesNotContain("   at ", output);
        Assert.DoesNotContain("Unhandled exception", output);
    }
}
