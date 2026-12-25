# Spec de execução — F18: Login e carteira por pessoa

Status: aprovada (24/12/2026)

Revisada em 24/12/2026 com as instruções do `revisor-seguranca` (nenhum bloqueante, 4 importantes) e pelo `revisor-arquitetura`
(2 bloqueantes, 4 importantes), que a aprovou na segunda leitura, com mais 1 importante. Todos foram incorporados.

Documento de execução para agente. Objetivo: a API passa a exigir o token emitido pelo `renda-fixa-auth`, e cada conta passa
a ver só a própria carteira, sem mudar nenhum valor calculado. A fonte é a `ESPECIFICACAO.md` (RN-22 a RN-26 e as linhas
"Validação do token" e "Dono dos dados" das decisões técnicas) e a seção F18 do `ROADMAP.md`. O contrato do token está em
`../renda-fixa-auth/docs/API.md`, seções "Token de acesso" e "Chave pública".

## Contexto

Linha de base medida em 24/12/2026:

- branch `f18-login`, criada da `main` em `36a1f78`, igual a `origin/main`;
- alterações só em `docs/` e `.claude/`, que são a preparação da fase;
- build sem erro;
- **1827 testes verdes**: Domain 836, Application 264, Infrastructure 231, Api 488 e Architecture 8. A contagem de nenhum
  projeto pode cair.

Os testes de Infrastructure e de Api usam Testcontainers, então o Docker precisa estar no ar. As portas 8080, 5432 e 8090 são
das stacks `renda-fixa-api` e `rende`, que guardam dados do Matheus. **Nenhum agente derruba, migra ou limpa essas duas
stacks**, nem apaga volume delas: teste de Compose, migração e limpeza roda com outro nome de projeto, outras portas e banco
descartável. O `../renda-fixa-auth` e o `../renda-fixa-web` são só leitura.

**Cuidado com o banco padrão.** O `appsettings.Development.json` aponta para `localhost:5432`, e o comando de migration do
`EXECUCAO.md` usa a rede do contêiner `fixedincome-db`: os dois são o banco do Matheus. Em toda a fase, `dotnet ef database
update`, o bundle e `dotnet run` só rodam com `ConnectionStrings__DefaultConnection` apontando para um banco descartável, conferida
antes. O comando do `EXECUCAO.md` só com a rede do contêiner de teste (`f18-teste-db-1`), e o `.http` só com a porta de teste.

### Medições

Feitas em 24/12/2026 num protótipo descartável, fora do repositório: `JwtBearer` 8.0.34 (que traz o IdentityModel 7.7.3), um
JWKS falso controlável, uma cópia da API com a validação e o PostgreSQL 16, e as imagens `3764ab4` do `renda-fixa-auth`. Valem
como fato, sem refazer.

Chaves: gerenciador padrão da biblioteca (`ConfigurationManager`) contra um cache próprio.

| O que foi medido | Padrão | Cache próprio |
|---|---|---|
| Token bom, sem nenhuma chave e com o JWKS fora do ar | **401** | 503 |
| 8 pedidos simultâneos, sem chave e com o JWKS sem responder (prazo de 1 s) | 5,1 s, 5 buscas em fila | 1,0 s, 1 busca |
| Primeiro token assinado com a chave nova, depois da troca | 200 | 200 |
| Token da chave antiga, depois de a API já ter a nova | **200**, ainda aceito | 401 |
| JWKS cai com a chave em cache | 200 | 200 |
| JWKS responde 50 MB, com `MaxResponseContentBufferSize` de 64 KB | não medido | 503 em 12 ms, sem ler o resto |
| JWKS pinga 1 byte a cada 100 ms | não medido | 503 no prazo de 1 s |
| JWKS responde HTML, lista vazia ou redirecionamento | não medido | 503, uma busca |
| JWKS com charset inválido no `Content-Type` | não medido | lido como texto, lança `InvalidOperationException`; como bytes, não |
| Chave com ponto fora da curva ou `x` curto | não medido | `JsonWebKeySet` aceita; `ECDsa.Create` recusa, com `PlatformNotSupportedException` no Windows ou `CryptographicException` |
| Quem começou a busca desiste do pedido | não medido | os outros recebem 200 da mesma busca |

Token, com o cache próprio e as opções da D-4:

| Caso | Resposta |
|---|---|
| Assinatura ou corpo alterado, vencido há 1 s, sem `exp`, outro `iss` ou `aud`, sem `iss` ou `aud` | 401 |
| `typ` `JWT`, `AT+JWT`, `application/at+jwt` ou ausente; sem `kid` | 401 |
| `alg` `none`, `HS256` com a chave pública como segredo, `ES384` no cabeçalho | 401 |
| `sub` `abc`, GUID vazio, GUID entre chaves ou sem hífens, vazio, ausente, número ou lista de dois | 401 |
| `aud` em lista que contém a certa | 200 |
| Texto que não é JWT, `a.b.c`, 8 KB de lixo | 401, sem exceção |
| Token no log, com todos os níveis ligados (`Trace`) | não aparece |

Pipeline e ambiente, com a cópia da API em contêiner e tokens reais do `renda-fixa-auth`:

| O que foi medido | Resultado | Decisão |
|---|---|---|
| API sobe sem o `auth` existir | sobe; `/health`, Swagger e `/api/indexes` em 200; sem token 401; com token 503 | D-2, D-6 |
| O `auth` aparece depois, sem reiniciar a API | 200 na busca seguinte | D-2 |
| `FallbackPolicy` em rota inexistente ou método errado, sem token | 401; com token, 404 e 405 | D-8 |
| Corpo de 31 MB sem token | 401, sem ler o corpo; o 413 só sai para quem entrou | D-8, D-14 |
| Swagger em Production | 401 sem token, 404 com token | D-8 |
| Imagem do `auth` sem `ASPNETCORE_ENVIRONMENT` | gera a chave e cria a conta de demonstração do mesmo jeito | D-12 |
| Imagem `-migrator` do `auth` com um banco que não existe | cria o banco | D-13 |

Migração, em PostgreSQL 16:

| O que foi medido | Resultado | Decisão |
|---|---|---|
| A migração como o EF gera, com um investimento no banco | passa, e o investimento fica com dono `00000000-…`, sem aviso | D-11 |
| Sem o valor padrão e sem trava | falha com `column "owner_id" … contains null values` | D-11 |
| Com a trava da D-11 | sai com código 1 e a mensagem na última linha; contagens, colunas e histórico iguais aos de antes | D-11 |
| Banco vazio, e banco com dados depois do comando de limpeza | passa; `owner_id` `NOT NULL`, sem padrão, com índice; cotações e 399 feriados preservados | D-11 |
| API da versão anterior gravando no esquema novo | erro de `NOT NULL` | D-11 |
| Volta da migração com investimentos de duas contas | passa, e a versão anterior mostra tudo junto | Riscos |

## Fora de escopo

O que o ROADMAP lista: telas e proxy no `renda-fixa-web`, AWS, exclusão dos dados de conta apagada, papéis e carteira
compartilhada. Também não entram: mudança no `renda-fixa-auth`, limite de pedidos por conta, consulta ao `renda-fixa-auth` a cada
pedido, registro de quem acessou o quê e nova versão do .NET.

## Decisões fechadas na aprovação

Decisões do Matheus em 24/12/2026, como propostas. As regras correspondentes estão na `ESPECIFICACAO.md`.

- **DP-1. Números do cache de chaves (RN-24).** Validade de 5 minutos, intervalo de 5 segundos entre buscas, prazo de 3
  segundos e 64 KB. São constantes no código, não configuração.
- **DP-2. 503 também quando o `kid` é desconhecido e a última busca falhou**, mesmo com outras chaves em cache. O pedido
  original só falava em nenhuma chave. O motivo é o mesmo: logo depois de uma troca de chave com o JWKS inacessível, um 401
  encerraria a sessão de quem tem um token bom.
- **DP-3. Rota inexistente responde 401 sem token** (RN-25). É consequência de negar por padrão.
- **DP-4. Textos do 401 e do 503** (RN-23 e RN-24).

## Decisões de desenho

**D-1. Cache próprio das chaves.** Classe `SigningKeyCache`, em `src/FixedIncome.Api/Authentication/`, registrada como
singleton. As duas primeiras linhas da medição são o motivo: o gerenciador padrão não separa "token ruim" de "não consigo saber"
e continua aceitando a chave retirada. O cache só guarda e busca chaves; toda a criptografia e toda a conferência do token
continuam na biblioteca. Fica na Api, e não na Infrastructure, porque só o pipeline HTTP o usa: sem interface.

**D-2. Quando buscar.** `ResolveAsync(kid)` devolve um de três resultados: conhecida, desconhecida ou indisponível.

| Situação | O que faz | Resultado |
|---|---|---|
| `kid` no cache, cache com menos de 5 min | nada | conhecida |
| `kid` no cache, cache vencido, última busca deu certo | espera a busca em andamento ou busca | deu certo: vale a lista nova. Falhou: conhecida, pelo cache |
| `kid` no cache, cache vencido, última busca falhou | se ninguém estiver buscando e o intervalo de 5 s passou, busca; senão segue com o cache, sem esperar | igual à linha de cima |
| `kid` fora do cache (ou cache vazio) | espera a busca em andamento ou, passado o intervalo, busca; depois confere de novo | está na lista: conhecida. Não está e a última busca deu certo: desconhecida. A última falhou: indisponível |

- As duas linhas de cache vencido são diferentes de propósito. Na primeira, seguir sem esperar deixaria passar pedidos simultâneos
  com uma chave já retirada, depois de horas sem uso. Na segunda, o JWKS está fora do ar, e só quem o testa paga a espera.
- Toda tentativa é registrada e o semáforo é liberado em `finally`, inclusive quando a busca termina em exceção não prevista: ela
  conta como falha, vai para o log como `Error` e não vira 500 nem anula o intervalo.
- Uma busca por vez, com `SemaphoreSlim`. A busca não usa o `RequestAborted` de quem a começou, porque outros esperam o
  resultado; quem só espera pode desistir com o próprio.
- Chaves, hora do último sucesso, hora do fim da última tentativa e resultado dela ficam num único objeto imutável, trocado de
  uma vez. O tempo vem de `TimeProvider.GetTimestamp()`, que não muda com o relógio da máquina.
- Não há busca na partida nem em segundo plano: o primeiro token paga a primeira busca.
- Log: `Information` na busca que deu certo, com a quantidade de chaves; `Warning` na que falhou, com o motivo. O intervalo
  limita a quantidade de linhas. O `kid` de um token recusado não vai para o log.

**D-3. A busca.** `HttpClient` pelo `IHttpClientFactory`, com `SocketsHttpHandler { AllowAutoRedirect = false }`, `Timeout` de 3
s (cobre o corpo, porque a resposta é lida inteira) e `MaxResponseContentBufferSize` de 65.536 bytes. Só 200 é aceito, e o corpo é
lido como bytes, em UTF-8. Do JWKS entram as chaves com `kty` `EC`, `crv` `P-256`, `kid` não vazio, `use` ausente ou `sig`, `alg`
ausente ou `ES256` e um ponto que o `ECDsa` consegue importar; as outras são ignoradas. `kid` repetido ou nenhuma chave
aproveitável é busca que falhou, e o cache não muda. Erro de rede, prazo, tamanho, status e JSON ilegível também.

**D-4. Conferência do token.** `AddJwtBearer`, com:

- um `TokenValidationParameters` novo, e não o que já vem nas opções, que a configuração do ambiente pode ter alterado:
  `ValidateIssuer`, `ValidateAudience` e `ValidateLifetime` em `true`, `TryAllIssuerSigningKeys` em `false`,
  `ValidAlgorithms` só `ES256`, `ValidTypes` só `at+jwt`, `ValidIssuer` e `ValidAudience` da configuração, `ClockSkew` zero, e
  `IssuerSigningKeyResolver` que devolve só a chave do `kid` do token, lida do cache;
- `MapInboundClaims`, `SaveToken` e `IncludeErrorDetails` em `false`. O último tira o motivo da recusa do `WWW-Authenticate`;
- `OnMessageReceived`: em rota pública, `NoResult()`, sem olhar o token. Nas outras, extrai o token com a regra da biblioteca
  (`Bearer ` sem diferenciar maiúsculas, espaços das pontas cortados), grava em `context.Token`, lê o `kid` e chama o
  `ResolveAsync`. Texto que não é JWT ou sem `kid` segue para a biblioteca recusar, sem busca. "Desconhecida" vira `Fail` com
  mensagem fixa, sem o `kid`. "Indisponível" vira `Fail` com uma exceção própria. Quem desiste enquanto espera a chave também é
  "indisponível": se o cancelamento sair do evento, a biblioteca o grava como erro no log, contra o que a F17 garantiu. Nesse
  caso o `OnChallenge` encerra com 499, como a API já faz com pedido abandonado, e não com 503;
- `OnTokenValidated`: exige um único `sub`, `Guid.TryParseExact` no formato `D`, diferente de `Guid.Empty`;
- `OnChallenge`: se a falha é a exceção de "indisponível", `HandleResponse()`, 503 e `Retry-After: 5`. Senão, o 401 padrão, com
  `WWW-Authenticate: Bearer`.

O registro (`AddAuthentication`) vem **depois** de `AddApplication()`: o .NET 8 registra ali o `TimeProvider.System` se não houver
outro, e a API perderia o relógio de Brasília em silêncio, mudando a data de "hoje" entre 21h e 24h.

Fontes: [RFC 8725](https://www.rfc-editor.org/rfc/rfc8725) (3.1 algoritmo, 3.8 emissor, 3.9 audiência, 3.11 tipo),
[RFC 6750](https://www.rfc-editor.org/rfc/rfc6750) (cabeçalho e 401).

**D-5. A pessoa.** Método de extensão `GetAccountId(this ClaimsPrincipal)`, em `Authentication/`, que lê o `sub` e lança
`InvalidOperationException` se ele faltar: uma rota pública que o chamasse por engano falha, em vez de usar um dono vazio. O
controller o chama e passa o `ownerId` como primeiro parâmetro do caso de uso.

**D-6. Texto do 401 e do 503.** O 401 e o 503 saem sem corpo, e o `UseStatusCodePages` já existente escreve o envelope, com dois
textos novos no `StatusCodeMessage.For`.

| Status | Texto | `fields` |
|---|---|---|
| 401 | Entre na sua conta para continuar. | vazia |
| 503 | Não conseguimos confirmar o seu acesso agora. Espere um pouco e tente de novo. | vazia |

**D-7. Configuração.**

| Chave | `appsettings.json` | `appsettings.Development.json` | Recusada quando |
|---|---|---|---|
| `Auth:JwksUrl` | ausente | `http://localhost:8082/.well-known/jwks.json` | ausente, vazia, não é URL absoluta `http` ou `https`, ou tem usuário e senha |
| `Auth:Issuer` | `rende-auth` | | ausente ou só com espaços |
| `Auth:Audience` | `rende-api` | | ausente ou só com espaços |

Inválida, a partida sai com código 1 e uma mensagem na saída de erro com o nome da chave e o que ela aceita, sem repetir o valor.
**A conferência fica depois do `builder.Build()`**, logo depois da de `AllowedHosts` e pelo mesmo motivo: o bundle de
migração executa o `Program.cs` até ali, sem `appsettings.json` e só com a connection string. O registro dos serviços não pode
falhar com as chaves ausentes.

**D-8. Negado por padrão.** `FallbackPolicy` com `RequireAuthenticatedUser()`. `[AllowAnonymous]` no `IndexesController` e
`.AllowAnonymous()` no `/health` (`GET` e `HEAD`); nenhum outro lugar. O Swagger
continua no lugar em que está, antes da autorização e só em `Development`. Ordem do pipeline:

`UseForwardedHeaders` → Swagger → `ExceptionHandlingMiddleware` → `UseStatusCodePages` → `Cache-Control` (D-9) →
`UseRateLimiter` → `UseHttpsRedirection` → `UseAuthentication` → `UseAuthorization` → controllers.

O limite de pedidos vem antes da autenticação para também conter quem manda token inválido, e continua por IP. O
`UseAuthentication` precisa estar escrito: sem ele, o `WebApplication` o põe sozinho no começo do pipeline, antes do limite.

**D-9. `Cache-Control: no-store`.** Middleware curto no `Program.cs`: se o endpoint não é público, `Response.OnStarting` grava o
cabeçalho. Vale para sucesso e erro, inclusive 401, 429, 500 e 503, e uma rota nova já nasce com ele.

**D-10. Dono no código.**

- `FixedIncomeAsset` ganha `OwnerId`, primeiro parâmetro do construtor, sem método que o altere. `Guid.Empty` lança
  `DomainException`, com o texto "Não identificamos a conta dona deste investimento.". `Position` não muda.
- Assinaturas dos repositórios. `ownerId` é o primeiro parâmetro, como nos casos de uso, e nunca tem valor padrão:

```csharp
// IFixedIncomeAssetRepository
Task<IEnumerable<FixedIncomeAsset>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default);
Task<FixedIncomeAsset?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default);
// IPositionRepository
Task<IEnumerable<Position>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default);
Task<Position?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default);
Task<IEnumerable<Position>> GetByAssetIdAsync(Guid ownerId, Guid assetId, CancellationToken cancellationToken = default);
Task<int> CountAsync(Guid ownerId, CancellationToken cancellationToken = default);
```

- Trocar `ownerId` por `id` numa chamada compila, mas nunca alcança dado de outra conta: a consulta não acha nada. O erro ainda
  poderia zerar a contagem do teto ou esconder os depósitos da RN-06, então os stubs de `Application` conferem o `ownerId`
  recebido. Com isso basta o `Guid`, sem um tipo novo para o dono.
- O filtro vai na consulta, nunca depois dela. Para o depósito, pelo investimento:
  `Where(p => _context.FixedIncomeAssets.Any(a => a.Id == p.AssetId && a.OwnerId == ownerId))`.
- As gravações (`AddAsync`, `UpdateAsync`, `DeleteAsync`) não mudam de assinatura: recebem a entidade, que só existe com dono ou
  veio de uma leitura filtrada.
- Os dez casos de uso de investimento, depósito, projeção e resumo recebem `ownerId` como primeiro parâmetro. Os de
  indexador e a importação não mudam.
- Investimento de outra conta cai no mesmo caminho do que não existe: `AssetNotFound`, com o mesmo texto, `fields` e log. O mesmo
  vale para o depósito. Não há caminho, texto nem log que diga "é de outra pessoa".
- RN-22: `CountAsync(ownerId)`. Texto e limite iguais.

**D-11. Migração `F18AssetOwner`.** Uma migração só, nesta ordem, dentro da transação que o EF já abre:

1. `LOCK TABLE fixed_income_asset, position IN ACCESS EXCLUSIVE MODE`, para nada ser gravado entre a conferência e a mudança;
2. bloco `DO` que lança exceção se houver linha em qualquer das duas tabelas, com o texto: "Ainda há investimentos ou depósitos
   sem dono. Apague-os antes de migrar (docs/EXECUCAO.md). Nada foi alterado.";
3. `AddColumn<Guid>` de `owner_id`, `nullable: false`, **sem o `defaultValue` que o EF gera**. É a segunda trava: sem ele, o
   próprio PostgreSQL recusa a coluna se houver linha;
4. índice `IX_fixed_income_asset_owner_id`.

O `Down` tira o índice e a coluna. O comando de limpeza já está no `EXECUCAO.md`, testado na medição; quem o roda nas stacks do
Matheus é ele.

**D-12. Compose.** Três serviços novos, com o banco do login separado do da API:

| Serviço | Imagem | Detalhes |
|---|---|---|
| `auth-db` | `postgres:16-alpine` | volume `auth-db-data`, sem porta publicada, healthcheck com `pg_isready -h 127.0.0.1` |
| `auth-migrator` | `…/renda-fixa-auth:3764ab4adb2431aeadfa6afaa70ede52a4a607da-migrator` | `platform: linux/amd64`, depois do `auth-db` saudável |
| `auth` | `…/renda-fixa-auth:3764ab4adb2431aeadfa6afaa70ede52a4a607da` | `127.0.0.1:8082:8080`, volume `auth-signing-key` em `/var/lib/rende-auth`, depois do `auth-migrator` |

O nome `auth` é obrigatório: é o que o serviço aceita no `Host`. Só no Compose ficam ligados `Registration__Enabled`,
`SigningKey__GenerateIfMissing` e a conta de demonstração (`demo@example.com` e `rende-demonstracao`), com um comentário dizendo
que são valores públicos. `SigningKey__Path` é `/var/lib/rende-auth/signing-key.pem`.

A API ganha `Auth__JwksUrl: http://auth:8080/.well-known/jwks.json` e **não** ganha `depends_on` do
`auth`. O arquivo continua sem `name:`: mudar o nome do projeto deixaria para trás o volume com os dados do Matheus.

**D-13. Smoke do `release.yml`.** Depois da migração da API e antes de subi-la:

1. lê a imagem do `auth` do `docker-compose.yml` (o SHA mora num lugar só) e falha se achar zero ou mais de um SHA;
2. roda o `-migrator` do `auth` contra o mesmo PostgreSQL do job, num banco `smoke_auth`, que ele cria;
3. sobe o `auth` com `--network host`, `ASPNETCORE_URLS=http://127.0.0.1:8082`, o mesmo `SigningKey__Path`, chave automática e cadastro aberto. É um runner
   descartável, a única exceção ao "só no Compose";
4. sobe a API com `Auth__JwksUrl` apontando para ele;
5. exige 200 em `/health` e **401 em `/api/assets` sem token**;
6. cadastra uma conta com senha aleatória, mascara o token com `::add-mask::`, passa o cabeçalho ao `curl` por arquivo e exige
   **200 em `/api/assets`**. Esse 200 é o que prova o banco, as migrations e a validação.

Em falha, mostra também o log do `auth`; no fim, remove os dois contêineres. Nenhuma permissão nova no workflow.

**D-14. Testes com login** (P1 a P3, como nos passos). Um emissor de teste gera a chave e assina os tokens, e um servidor de JWKS sobe em
`http://127.0.0.1:0` uma vez por assembly. `Auth:JwksUrl` aponta para ele, tanto no `WebApplicationFactory` quanto nos testes que
sobem a API como processo. O `Client` e o `CreateClient()` do `ApiTestBase` passam a mandar o token de uma conta fixa; há um
método para outra conta e um para cliente sem token. Os testes de corpo recusado (413, 408 e 400 do Kestrel) passam a mandar
token, porque sem ele a resposta é 401. Os `INSERT` diretos dos testes ganham `owner_id`. Nenhum valor esperado de cálculo muda.

**D-15. Swagger e `.http`.** `AddSecurityDefinition` do tipo HTTP bearer, para o botão "Authorize", e um filtro de operação que,
nas rotas não públicas, marca o cadeado e documenta 401 e 503. O filtro lê a mesma anotação do pipeline. Só acréscimo: nenhum campo
existente do contrato muda. No `.http`, o primeiro passo é o login com a conta de demonstração em `http://localhost:8082`, e as requisições seguintes usam o token da resposta.

## Pacotes autorizados

| Pacote | Versão | Projeto | Motivo |
|---|---|---|---|
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 8.0.34 | Api | valida o token. É a última 8.0.x em 24/12/2026, sem vulnerabilidade conhecida, com o IdentityModel 7.7.3 |

Os `packages.lock.json` mudam com ele, inclusive os dos projetos de teste que referenciam a Api. Nenhum outro pacote.

## Implementação em passos

Cada passo começa pelos testes, vistos falhando, e termina com `dotnet build` sem warning e `dotnet test` verde. Nenhum é mecânico.

- **P1. Configuração e cache de chaves** (D-1, D-2, D-3 e D-7). Testes do cache com um servidor HTTP de verdade em loopback e um
  `TimeProvider` controlado. A API ainda não exige token, mas já exige a configuração: o servidor de JWKS dos testes entra aqui, e
  o `InitializeAsync` do `RejectedBodyKestrelTests.ApiProcess` passa a definir `Auth__JwksUrl` (não no `Configure`, que as classes
  derivadas sobrescrevem). O pacote e os `packages.lock.json` entram aqui, porque o cache usa os tipos de chave da biblioteca.
- **P2. Token e acesso negado por padrão** (D-4, D-5, D-6, D-8 e o cliente autenticado da D-14). No fim, os 1827 testes anteriores
  passam com o cliente autenticado. Inclui a regra nova do `LayerDependencyTests`.
- **P3. Dono do investimento** (D-10, primeira parte, e D-11). Domínio, configuração, migração, o cadastro gravando o dono, e o
  `owner_id` nos `INSERT` diretos de `AssetTextCharacterTests`, `PositionProjectionFlowTests` e `FixedIncomeAssetRepositoryTests`.
- **P4. Leituras por conta** (D-10). Repositórios, casos de uso, controllers e RN-22. Testes com duas contas.
- **P5. Contrato** (D-9 e D-15).
- **P6. Compose e `release.yml`** (D-12 e D-13). `actionlint` e `zizmor` sem achado novo no workflow. O teste do Compose usa `-p f18-teste` e
  um override fora do repositório, com `container_name: !reset null` em `db` e `api` e `ports: !override` em `db`, `api` e `auth`.
  Sem isso ele colide com os contêineres `fixedincome-db` e `fixedincome-api`, que estão no ar com dados do Matheus: o `-p` não muda
  `container_name`, e um override comum soma as portas. Antes do `up`, `docker compose config` precisa mostrar só portas e nomes
  de teste. **É proibido parar ou remover `fixedincome-*` e `rende-*`**; com nome ou porta em uso, o agente para e avisa.
- **P7. Documentação.** `API.md` (seção "Autenticação", coluna de acesso nas rotas, 401 e 503 em "Erros", RN-22 por conta),
  `EXECUCAO.md` (serviços do Compose, como entrar e obter o token no bash e no PowerShell, chaves `Auth:*`, smoke, `docker run` com
  `Auth__JwksUrl`), `TESTES.md`, `README.md` (autenticação sai do "ficam de fora"; no máximo 200 linhas) e uma linha no
  `NUVEM-AWS.md` dizendo que o ambiente não sobe com esta versão (`infra/aws/tests/readme/rodar.sh` precisa continuar passando).
  Avisar no `EXECUCAO.md` que apagar o volume `auth-db-data` cria contas com id novo: a carteira antiga continua no banco da API,
  mas ninguém mais a alcança. Também entram no `EXECUCAO.md`: `https` em `Auth:JwksUrl` fora da rede do Docker; a volta da migração
  junta as carteiras e perde os donos, e subir de novo exige apagar tudo; em "Localmente, com o SDK", o `auth` junto do `db`; em
  "Como a imagem é publicada", o smoke novo; em "Ler um erro do bundle", a mensagem da trava, que sai na última linha. No
  `NUVEM-AWS.md`, "Sem autenticação durante a demo". No `API.md`, o intervalo de regras citado no começo.

**Comparação de valores (etapa 6).** A migração não aceita uma carteira pronta, então os mesmos investimentos e depósitos são
cadastrados pela API nas duas versões (a imagem `36a1f78` e a da fase), em dois bancos descartáveis com as mesmas cotações. Resumo
e projeções nas mesmas datas precisam ser iguais, fora os ids.

## Testes

| Regra | Teste |
|---|---|
| RN-23 | cada linha da tabela de token das medições, em `/api/assets`: status, envelope, `WWW-Authenticate: Bearer` sem motivo. Um caso válido ao lado de cada recusa muda só o campo testado |
| RN-23 | nenhum token, inteiro ou em partes, na saída da API com o log em `Trace`, para token bom, vencido e alterado. Um `kid` desconhecido com marcador e quebra de linha também não aparece |
| RN-23 | `bearer` minúsculo e espaços em volta do token, com o cache vazio, dão 200 |
| RN-24 | JWKS fora do ar, lento, pingando, acima de 64 KB (com e sem `Content-Length`), HTML, lista vazia e redirecionamento: 503 com `Retry-After` sem chave, e 200 com a chave em cache |
| RN-24 | chave trocada: o primeiro token novo passa, e o antigo é recusado depois |
| RN-24 | cache vencido depois de uma busca boa, JWKS lento e já sem a chave antiga, dois pedidos simultâneos com ela: os dois recebem 401 |
| RN-24 | cache vencido com o JWKS fora do ar: na primeira falha, todos esperam uma busca só; depois dela, só um pedido espera a cada busca. Todos recebem 200 |
| RN-24 | cache com chaves e `kid` desconhecido: 503 com `Retry-After` se a última busca falhou, na hora e dentro dos 5 s; 401 se deu certo |
| RN-24 | JWKS com `kty`, `crv`, `use` ou `alg` diferente, `kid` vazio, ponto fora da curva: chave ignorada. `kid` repetido, `{"keys":[null]}` e charset inválido: o cache não muda, dez pedidos fazem uma busca, e a API volta quando o JWKS volta |
| RN-24 | 100 `kid` desconhecidos dentro do intervalo provocam uma busca; fronteiras de 5 s e de 5 min dos dois lados, com relógio controlado |
| RN-24 | pedidos simultâneos sem chave fazem uma busca só; quem a começou desiste, e os outros recebem a resposta; quem desiste esperando não gera log de erro |
| RN-24 | a API sobe com o JWKS fora, `/health` e `/api/indexes` respondem com um token no cabeçalho sem esperar a busca |
| RN-25 | percorre o `EndpointDataSource`: o conjunto das rotas públicas é igual a uma lista fixa, e cada uma das outras, em cada método, dá 401 sem token. Falha se a lista de rotas vier vazia |
| RN-25 | um controller só de teste, sem anotação, dá 401 |
| RN-25 | rota inexistente e método errado dão 401 sem token, e 404 e 405 com token |
| D-8 | com o limite de leituras em 1, o segundo pedido com token inválido recebe 429, e um `kid` desconhecido acima do limite não provoca busca |
| D-4 | o `TimeProvider` da API montada é o `BrasiliaTimeProvider` |
| D-15 | no `swagger.json`, cadeado, 401 e 503 em todas as rotas protegidas e em nenhuma pública |
| RN-25 | `Cache-Control: no-store` em 200, 201, 204, 400, 401, 404, 429, 500 e 503 das rotas protegidas |
| RN-25 | Swagger em `Production` não responde |
| RN-26 | com as contas A e B: `GET`, `PUT` e `DELETE /api/assets/{id}`, `GET /api/assets/{id}/projection`, `GET /api/positions/{id}/projection` e `POST /api/positions`, com o id de B usado por A. Status, corpo e cabeçalhos (menos `Date`) iguais aos de um id que não existe, as linhas de log diferem só no id pedido, e os dados de B ficam iguais |
| RN-26 | `GET /api/assets`, `GET /api/positions` e o resumo de A não trazem nada de B, com as duas carteiras cheias |
| RN-26 | `ownerId` no corpo e na URL é ignorado; nenhuma resposta e nenhum schema do `swagger.json` tem o dono |
| RN-26 | repositórios contra o PostgreSQL: cada leitura e a contagem, com dados de duas contas |
| RN-26 | por reflexão, todo método de leitura das duas interfaces de repositório tem `Guid ownerId` sem valor padrão |
| RN-26 | domínio: dono vazio é recusado |
| RN-22 | a conta A no teto não impede B de registrar; a contagem de A ignora os depósitos de B |
| D-7 | cada chave ausente e inválida: código 1, nome da chave na saída, valor ausente dela. O bundle, ou o `dotnet ef`, roda sem as chaves |
| D-11 | banco vazio; banco com dados (mensagem, contagens, colunas e histórico iguais); depois da limpeza; coluna sem padrão no catálogo do PostgreSQL; a volta tira índice e coluna |

O `revisor-arquitetura` e o `revisor-seguranca` conferem na etapa 5 se cada linha acima falharia sem a regra. A
`LayerDependencyTests` passa a proibir `Microsoft.IdentityModel` em `Domain` e `Application`.

## Critérios

Os da seção F18 do `ROADMAP.md`.

## Riscos aceitos

| Risco | Motivo |
|---|---|
| O .NET 8 não recebe correção de segurança desde 10/11/2026 | Decisão do Matheus. Rever antes de publicar em nuvem |
| Depois de sair, o token vale até vencer, no máximo 15 minutos | A API não consulta o `renda-fixa-auth` a cada pedido. Já aceito na A1 |
| Uma chave retirada do JWKS vale por até 5 minutos ou, se ele caiu, até a primeira busca que der certo depois disso | É o preço de continuar funcionando com o login fora. O token dela vence em 15 minutos, mas quem roubou a chave emite outros: nesse caso, reiniciar a API limpa o cache |
| Um token bom recebe 401 se a chave foi trocada menos de 5 segundos depois de uma busca que deu certo | A janela é curta, e a troca de chave exige reiniciar o `renda-fixa-auth` |
| `Auth:JwksUrl` aceita `http` | Dentro da rede do Docker não há TLS. Quem controla essa rede poderia trocar as chaves e entrar em qualquer conta. Fora dela, o endereço precisa ser `https`; o `EXECUCAO.md` avisa |
| O limite de pedidos é por IP, e não por conta | Atrás do Nginx, uma pessoa pode gastar o limite das outras. Os números da F17 têm folga para o uso local. Com o JWKS sem responder, nem é preciso ter conta: tokens com `kid` inventado ocupam as 8 vagas de leitura por até 3 s a cada 8 s |
| O teto de depósitos é por conta, então o volume total cresce com o número de contas | O cadastro é fechado por padrão no `renda-fixa-auth` |
| Voltar a migração junta as carteiras de todas as contas | A versão anterior não tem conta. A volta é manual, apaga os donos e não tem retorno sem apagar as carteiras; o `EXECUCAO.md` avisa |
| As imagens do `renda-fixa-auth` são fixadas por tag, que pode ser sobrescrita | Repositório do próprio Matheus |

## Decisões tomadas sem o Matheus

Dúvidas pequenas resolvidas durante a implementação (24/12/2026), pela opção mais segura que respeita a spec. Nenhuma muda
regra da `ESPECIFICACAO.md`, decisão de segurança ou valor de cálculo.

| # | Decisão | Motivo |
|---|---|---|
| 1 | `sub` repetido no mesmo token, ou com outra grafia (`SUB`) ao lado, é recusado com 401 | A RN-23 diz "uma vez só", e a biblioteca ficaria com o último sem avisar |
| 2 | `Authority` e `MetadataAddress` são anulados na configuração do `JwtBearer` | Uma variável de ambiente faria a biblioteca buscar chaves e emissores por conta própria |
| 3 | Quem desiste enquanto espera a chave recebe "indisponível" do cache, em vez de uma exceção | O cancelamento não sai do evento, como pede a D-4, e a resposta é 499 |
| 4 | JWKS com charset inválido no cabeçalho e corpo bom é aceito. Com corpo ruim, o cache não muda | A tabela de testes permitia duas leituras. Vale a D-3: o corpo é lido como bytes |
| 5 | `kid` repetido só conta entre as chaves aproveitáveis | A D-3 manda ignorar as outras |
| 6 | `OwnerId` não tem nem `private set` | Nem a própria entidade troca o dono |
| 7 | O 401 e o 503 do Swagger usam o mesmo envelope do 429 da operação | É o que os outros erros dela já usam |
| 8 | O 400 de `Host` recusado e o 414 e o 431 do servidor web saem sem `Cache-Control: no-store` | São respondidos antes do pipeline, cuja ordem a D-8 fixa. Não têm dado da carteira |
| 9 | O smoke do `release.yml` exige um SHA de 40 dígitos: `latest` também falha | Mais rígido que "zero ou mais de um SHA" |
| 10 | Os comandos de `docker run` do `EXECUCAO.md` usam a rede do Compose | O login só aceita os `Host` da lista dele, e `host.docker.internal` daria 503 |
| 11 | O projeto de testes da Api mantém no mínimo 64 threads livres | Sem folga, a busca de chaves estourava o prazo real de 3 s dentro dos testes |
| 12 | Os achados menores das revisões que só pediam teste, texto ou limpeza foram corrigidos | Eram baratos e sem mudança de comportamento |
| 13 | No QA, os limites de cadastro e entrada do login foram elevados, e a conta apagada saiu por SQL, só nas stacks descartáveis | Com 5 cadastros por minuto o roteiro pararia, e o login não tem rota de exclusão |
| 14 | O critério do smoke foi marcado com a prova local | O `release.yml` só roda na `main`. A ressalva está no critério e na `VALIDACAO-F18.md` |
| 15 | No fechamento, um token recusado pelo emissor ou pela audiência gera um `Warning` com o nome da configuração a conferir, sem nada do token nem da exceção | R-2 do QA. A biblioteca confere antes a assinatura e o prazo, então um token forjado ou vencido não gera aviso. Se a chave sai do cache no meio da conferência, o `IssuerSigningKeyResolver` lança, porque com a lista vazia a biblioteca conferiria o emissor sem a assinatura |
