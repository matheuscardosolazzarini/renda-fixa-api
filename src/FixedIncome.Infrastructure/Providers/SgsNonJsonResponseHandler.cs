using System.Text.Json;

namespace FixedIncome.Infrastructure.Providers;

// O SGS às vezes responde 200 com uma página HTML no lugar do JSON, ou com o JSON cortado no meio.
// O Polly só enxerga o que passa pelo pipeline do HttpClient: uma JsonException lançada pelo
// provedor, depois da resposta lida, nunca dispara retry. Por isso este handler é registrado depois
// do handler de resiliência (dentro dele) e converte o corpo que não começa com { ou [ ou que não é
// JSON bem formado por inteiro em HttpRequestException, que o retry trata como transitória.
// A validação usa JsonDocument.Parse com as opções padrão, as mesmas que o provedor aplica ao ler o corpo.
// O handler também lê o corpo inteiro de toda resposta, com o token da tentativa: os limites de tempo da
// resiliência param no cabeçalho, e um corpo que não termina prenderia a importação para sempre.
// A leitura para em MaxResponseBytes, qualquer que seja o status.
public sealed class SgsNonJsonResponseHandler : DelegatingHandler
{
    private const int MaxSnippetLength = 100;

    // 1 MB: a maior consulta possível, 10 anos de CDI, tem cerca de um décimo disso.
    private const int MaxResponseBytes = 1_048_576;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);

        try
        {
            await BufferContentAsync(response, cancellationToken);
        }
        catch
        {
            response.Dispose();
            throw;
        }

        // Status de erro segue para o provedor, que já distingue 404 (sem dado) das demais falhas.
        if (!response.IsSuccessStatusCode)
        {
            return response;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        var start = body.TrimStart();
        if ((start.StartsWith('{') || start.StartsWith('[')) && IsWellFormedJson(body))
        {
            return response;
        }

        var status = response.StatusCode;
        response.Dispose();

        var snippet = SgsLogText.Clean(body, MaxSnippetLength);
        throw new HttpRequestException(
            $"SGS respondeu {(int)status} com corpo que não é JSON: {snippet}",
            null,
            status);
    }

    // O corpo lido volta para a resposta, para o provedor conseguir ler depois. CopyToAsync, e não
    // ReadAsStreamAsync: a conexão cortada no meio continua HttpRequestException, que o retry repete.
    private static async Task BufferContentAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var original = response.Content;
        if (original.Headers.ContentLength > MaxResponseBytes)
        {
            throw ResponseTooLarge();
        }

        using var destination = new LimitedStream();
        await original.CopyToAsync(destination, cancellationToken);

        var content = new ByteArrayContent(destination.ToArray());
        foreach (var header in original.Headers)
        {
            content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        response.Content = content;
        original.Dispose();
    }

    // InvalidDataException não é transitória para o retry, de propósito: repetir baixaria o excesso de novo.
    private static InvalidDataException ResponseTooLarge() =>
        new($"Resposta do SGS maior que o limite de {MaxResponseBytes} bytes.");

    private static bool IsWellFormedJson(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // Destino só de escrita que recusa o primeiro bloco que passa do limite.
    private sealed class LimitedStream : Stream
    {
        private readonly MemoryStream _buffer = new();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public byte[] ToArray() => _buffer.ToArray();

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (_buffer.Length + buffer.Length > MaxResponseBytes)
            {
                throw ResponseTooLarge();
            }

            _buffer.Write(buffer);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Write(buffer, offset, count);
            return Task.CompletedTask;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.Span);
            return ValueTask.CompletedTask;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
