using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace FixedIncome.Api.Tests;

// Configuração do login (D-7). Processo real, pelo mesmo motivo de MissingConnectionStringStartupTests:
// o que se afirma é o exit code e a saída da partida.
public class AuthConfigurationStartupTests
{
    private const string Listening = "Now listening on";
    private const string JwksUrl = "http://127.0.0.1:1/.well-known/jwks.json";
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("/caminho")]
    [InlineData("auth:8080/.well-known/jwks.json")]
    [InlineData("ftp://auth.invalid/jwks")]
    [InlineData("file:///tmp/jwks.json")]
    [InlineData("http://usuario:segredo-123@auth.invalid/jwks")]
    [InlineData("https://usuario-123@auth.invalid/jwks")]
    public async Task Jwks_url_invalida_impede_a_partida_sem_repetir_o_valor(string value)
    {
        // Arrange
        // Linha de comando, e não variável de ambiente, para o valor vazio chegar igual em todo sistema.
        var arguments = new[] { $"--Auth:JwksUrl={value}" };

        // Act
        var (exitCode, output) = await RunAsync(ApiDirectory(), arguments);

        // Assert
        AssertRefused(exitCode, output, "Auth:JwksUrl");
        if (value.Trim().Length > 0)
        {
            Assert.DoesNotContain(value, output);
        }

        Assert.DoesNotContain("segredo-123", output);
        Assert.DoesNotContain("usuario-123", output);
    }

    [Fact]
    public async Task Sem_jwks_url_a_partida_e_impedida()
    {
        // Act
        // Em Production só o appsettings.json é lido, e ele não traz o endereço.
        var (exitCode, output) = await RunAsync(ApiDirectory(), []);

        // Assert
        AssertRefused(exitCode, output, "Auth:JwksUrl");
    }

    [Theory]
    [InlineData("Auth:Issuer", "")]
    [InlineData("Auth:Issuer", "   ")]
    [InlineData("Auth:Audience", "")]
    [InlineData("Auth:Audience", "   ")]
    public async Task Emissor_ou_audiencia_em_branco_impede_a_partida(string key, string value)
    {
        // Act
        var (exitCode, output) = await RunAsync(
            ApiDirectory(), [$"--Auth:JwksUrl={JwksUrl}", $"--{key}={value}"]);

        // Assert
        AssertRefused(exitCode, output, key);
    }

    [Theory]
    [InlineData("Auth:Issuer", "--Auth:Audience=rende-api")]
    [InlineData("Auth:Audience", "--Auth:Issuer=rende-auth")]
    public async Task Sem_emissor_ou_audiencia_a_partida_e_impedida(string missingKey, string otherArgument)
    {
        // Arrange
        // Numa pasta sem appsettings.json, só vale o que vem na linha de comando.
        var emptyDirectory = Directory.CreateTempSubdirectory();

        try
        {
            // Act
            var (exitCode, output) = await RunAsync(
                emptyDirectory.FullName, ["--AllowedHosts=localhost", $"--Auth:JwksUrl={JwksUrl}", otherArgument]);

            // Assert
            AssertRefused(exitCode, output, missingKey);
        }
        finally
        {
            emptyDirectory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("http://auth:8080/.well-known/jwks.json")]
    [InlineData("https://login.invalid/.well-known/jwks.json")]
    public async Task Jwks_url_http_ou_https_e_aceita_mesmo_fora_do_ar(string value)
    {
        // Act
        var (exitCode, output) = await RunAsync(ApiDirectory(), [$"--Auth:JwksUrl={value}"]);

        // Assert
        Assert.True(exitCode is null, $"A API deveria ter subido. Saída:\n{output}");
    }

    private static void AssertRefused(int? exitCode, string output, string key)
    {
        Assert.True(exitCode is not null, $"A API subiu, e deveria recusar {key}.");
        Assert.Equal(1, exitCode);
        Assert.Contains($"Configuração inválida para {key}: informe", output);
        Assert.DoesNotContain("   at ", output);
        Assert.DoesNotContain("Unhandled exception", output);
    }

    private static string ApiDirectory() => Path.GetDirectoryName(typeof(Program).Assembly.Location)!;

    // Devolve o exit code, ou null quando a API chegou a subir (o processo é encerrado na hora).
    private static async Task<(int? ExitCode, string Output)> RunAsync(string workingDirectory, string[] arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(Path.Combine(ApiDirectory(), "FixedIncome.Api.dll"));
        startInfo.ArgumentList.Add("--IndexRatesImport:Enabled=false");
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "Production";
        startInfo.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        startInfo.Environment.Remove("AllowedHosts");
        startInfo.Environment.Remove("Auth__JwksUrl");
        startInfo.Environment.Remove("Auth__Issuer");
        startInfo.Environment.Remove("Auth__Audience");
        // Só precisa existir: nada aqui chega ao banco.
        startInfo.Environment["ConnectionStrings__DefaultConnection"] =
            "Host=sem-banco;Database=teste;Username=teste;Password=teste";

        var output = new StringBuilder();
        var listening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Append(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (output)
            {
                output.Append(line).Append('\n');
            }

            if (line.Contains(Listening))
            {
                listening.TrySetResult();
            }
        }

        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => Append(e.Data);
        process.ErrorDataReceived += (_, e) => Append(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var exited = process.WaitForExitAsync();
        var first = await Task.WhenAny(exited, listening.Task, Task.Delay(StartupTimeout));
        var refused = first == exited;
        if (!refused)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            Assert.True(first == listening.Task, $"A API não subiu nem encerrou. Saída:\n{output}");
        }

        // Sem argumento de prazo, para esperar também o fim da leitura das saídas.
        process.WaitForExit();

        lock (output)
        {
            return (refused ? process.ExitCode : null, output.ToString());
        }
    }
}

// As ferramentas de migração (o bundle do release e o `dotnet ef`) executam o Program só até o host ser
// montado, com a connection string e nada mais. Este teste faz o mesmo, pelo mesmo evento que elas usam.
public class AuthConfigurationMigrationToolsTests
{
    [Fact]
    public async Task O_host_e_montado_sem_as_chaves_de_login()
    {
        // Arrange
        var emptyDirectory = Directory.CreateTempSubdirectory();
        string[] arguments =
        [
            $"--contentRoot={emptyDirectory.FullName}",
            // Development liga a conferência do contêiner de serviços na montagem.
            "--environment=Development",
            "--ConnectionStrings:DefaultConnection=Host=sem-banco;Database=teste;Username=teste;Password=teste"
        ];

        try
        {
            // Act
            var built = await Task.Run(() => RunUntilHostIsBuilt(arguments));

            // Assert
            Assert.True(built, "O Program encerrou antes de montar o host.");
        }
        finally
        {
            emptyDirectory.Delete(recursive: true);
        }
    }

    private static bool RunUntilHostIsBuilt(string[] arguments)
    {
        using var observer = new HostBuiltObserverStub();

        try
        {
            typeof(Program).Assembly.EntryPoint!.Invoke(null, [arguments]);

            return false;
        }
        catch (Exception exception) when (exception is HostBuiltException
            || (exception is TargetInvocationException && exception.InnerException is HostBuiltException))
        {
            return true;
        }
    }

    private sealed class HostBuiltException : Exception;

    private sealed class HostBuiltObserverStub :
        IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        // O evento é do processo inteiro: só interrompe o host montado por este teste.
        private static readonly AsyncLocal<HostBuiltObserverStub?> Current = new();
        private readonly List<IDisposable> _subscriptions = [];

        public HostBuiltObserverStub()
        {
            Current.Value = this;
            _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == "Microsoft.Extensions.Hosting")
            {
                _subscriptions.Add(value.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == "HostBuilt" && Current.Value == this)
            {
                throw new HostBuiltException();
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose()
        {
            Current.Value = null;
            foreach (var subscription in _subscriptions.ToArray())
            {
                subscription.Dispose();
            }
        }
    }
}
