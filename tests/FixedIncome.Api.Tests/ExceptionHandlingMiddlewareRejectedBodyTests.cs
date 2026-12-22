using System.Text;
using System.Text.Json;
using FixedIncome.Api.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

public class ExceptionHandlingMiddlewareRejectedBodyTests
{
    private const string Unreadable = "Não conseguimos ler os dados enviados. Confira e tente de novo.";

    [Theory]
    [InlineData(413, 413, "Os dados enviados são grandes demais.")]
    [InlineData(408, 408, "Não foi possível concluir o pedido.")]
    [InlineData(400, 400, Unreadable)]
    [InlineData(431, 400, Unreadable)]
    public async Task Corpo_recusado_pelo_servidor_responde_no_envelope_e_loga_em_information(
        int exceptionStatus, int expectedStatus, string expectedMessage)
    {
        // Arrange
        var exception = new BadHttpRequestException("Recusado pelo servidor.", exceptionStatus);

        // Act
        var (status, body, entries) = await InvokeAsync(exception);

        // Assert
        AssertEnvelope(expectedStatus, expectedMessage, status, body);
        Assert.Equal((LogLevel.Information, exception), Assert.Single(entries));
    }

    [Fact]
    public async Task Bytes_que_nao_batem_com_o_charset_dao_400_e_logam_em_information()
    {
        // Arrange
        var exception = new DecoderFallbackException("Bytes inválidos.");

        // Act
        var (status, body, entries) = await InvokeAsync(exception);

        // Assert
        AssertEnvelope(400, Unreadable, status, body);
        Assert.Equal((LogLevel.Information, (Exception)exception), Assert.Single(entries));
    }

    [Fact]
    public async Task Tamanho_de_pedaco_que_nao_cabe_em_int_da_400_e_loga_em_information()
    {
        // Arrange
        // O formato em que o Kestrel entrega esse erro de chunked.
        var exception = new IOException("Bad chunk size data.", new OverflowException());

        // Act
        var (status, body, entries) = await InvokeAsync(exception);

        // Assert
        AssertEnvelope(400, Unreadable, status, body);
        Assert.Equal((LogLevel.Information, (Exception)exception), Assert.Single(entries));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Outra_excecao_continua_500_e_vai_ao_log_como_erro(bool withInnerException)
    {
        // Arrange
        var exception = new IOException(
            "Falha qualquer de leitura.", withInnerException ? new InvalidOperationException() : null);

        // Act
        var (status, body, entries) = await InvokeAsync(exception);

        // Assert
        AssertEnvelope(500, "Ocorreu um erro interno. Tente novamente mais tarde.", status, body);
        Assert.Equal((LogLevel.Error, (Exception)exception), Assert.Single(entries));
    }

    private static async Task<(int Status, string Body, List<(LogLevel, Exception?)> Entries)> InvokeAsync(
        Exception exception)
    {
        var logger = new LoggerStub();
        var middleware = new ExceptionHandlingMiddleware(_ => throw exception, logger);
        var context = new DefaultHttpContext();
        using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        await middleware.InvokeAsync(context);

        return (context.Response.StatusCode, Encoding.UTF8.GetString(responseBody.ToArray()), logger.Entries);
    }

    private static void AssertEnvelope(int expectedStatus, string expectedMessage, int status, string body)
    {
        Assert.Equal(expectedStatus, status);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal(5, root.EnumerateObject().Count());
        Assert.Equal(expectedStatus, root.GetProperty("statusCode").GetInt32());
        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal(expectedMessage, root.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("data").ValueKind);
        Assert.Empty(root.GetProperty("fields").EnumerateArray());
    }

    private sealed class LoggerStub : ILogger<ExceptionHandlingMiddleware>
    {
        public List<(LogLevel, Exception?)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, exception));
    }
}
