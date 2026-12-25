using System.Runtime.CompilerServices;

namespace FixedIncome.Api.Tests;

// Os testes esperam de forma síncrona (construtor e Dispose do ApiTestBase) e rodam em paralelo, o que
// esgota o pool de threads. A busca das chaves tem prazo real de 3 segundos (RN-24): sem folga no pool,
// um JWKS em loopback estoura o prazo e o teste falha sem defeito no código.
internal static class TestThreadPool
{
    [ModuleInitializer]
    public static void KeepSpareThreads() => ThreadPool.SetMinThreads(64, 64);
}
