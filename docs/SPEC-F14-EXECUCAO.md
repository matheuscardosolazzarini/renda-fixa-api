# Spec de execução — F14: Endurecimento pós-auditoria

Status: aprovada (08/12/2026), implementada e validada em 08/12/2026

Aprovada pelo Matheus com duas mudanças: o limite de escritas passa a ser configurável
(`RateLimiting:WritesPerMinute`, padrão 30), e os 409 além da disputa da RN-06 ficam aceitos e
registrados na RN-06 da `ESPECIFICACAO.md`, com orientação ao front no README.

Documento de execução para agente. Objetivo: corrigir as pistas da auditoria de segurança de
06/12/2026 que dá para testar localmente, sem mudar nenhum campo do contrato de resposta. A fonte é
`docs/ESPECIFICACAO.md` (RN-05, RN-06 com o complemento da F14, RN-19 e a linha "Limite de escritas"
da tabela de decisões técnicas) e a seção F14 de `docs/ROADMAP.md`.

## Contexto

A especificação funcional está em `docs/ESPECIFICACAO.md`. As convenções de código estão em
`CLAUDE.md`. Ambas prevalecem sobre qualquer suposição.

Estado de partida (linha de base medida em 08/12/2026): branch `main`, igual a `origin/main`
(`4dcd63a`), alterações só em `docs/`, `.claude/`, `AGENTS.md` e `.gitignore` (preparação da fase),
build sem warning, **975 testes verdes** (Domain 505, Application 196, Infrastructure 173, Api 93,
Architecture 8). A contagem de nenhum projeto pode cair.

Como o código está hoje:

- `FixedIncomeAsset.EnsureValid` (Domain) recusa `rate <= 0`, `rate >= RateLimit` (1 trilhão, limite
  da coluna `numeric(18,6)`) e mais de 6 casas. Não há teto por indexador.
- `IndexAccumulation.CdiFactor` calcula `accumulated * dailyFactor * CdiScale` antes do `Truncate`.
  Como `CdiScale` é 1e16, ele estoura quando `accumulated × dailyFactor` passa de
  `decimal.MaxValue / 1e16 ≈ 7,9228e12`, e não de 7,9e28. Um `OverflowException` escapa do caso de
  uso, que só captura `DomainException`, e o `ExceptionHandlingMiddleware` responde 500.
  `DecimalMath.Pow` já converte `OverflowException` e `DivideByZeroException` em `DomainException`
  ("O fator de crescimento está fora do intervalo representável."): é esse o comportamento a
  reproduzir.
- Pontos que hoje deixam escapar `OverflowException` (levantamento do especialista):
  (a) laço de `IndexAccumulation.CdiFactor`; (b) `ipcaFactor *= …` no laço de `Position.IpcaFactor`;
  (c) `ipcaFactor * PreFixedFactor(…)`; (d) `InvestedAmount * growthFactor`; (e) `grossYield * iofRate`;
  (f) `(grossYield - iofAmount) * taxRate`; (g) as somas de `PortfolioSummary` (totais e
  `byAssetType`, e os totais por título). Com os tetos da RN-19, (g) continua alcançável com dados
  válidos (cerca de 4.100 posições de principal máximo em PreFixed 100% de 2020 a 2050), então o
  tratamento ali não é só defensivo.
- `PortfolioSummary.Create` é chamado fora do `try` em `GetPortfolioSummaryUseCase` e
  `GetAssetProjectionUseCase`.
- `UpdateAssetUseCase` lê os aportes do título, chama `asset.Update(..., hasPositions)` e grava.
  `CreatePositionUseCase` lê o título, valida a data do aporte (RN-05) e grava. Com as duas
  requisições ao mesmo tempo, o banco pode ficar com um aporte fora da vigência nova. Os
  repositórios leem com `AsNoTracking` e o título não tem token de concorrência.
- `Program.cs` não tem limite de requisições nem forwarded headers.
- `docker-compose.yml` publica `5432:5432` e `8080:8080` em todas as interfaces.
- `.claude/settings.local.json` está versionado. O `dotnet publish` copia o
  `appsettings.Development.json`. Não há `packages.lock.json`.

## Fora de escopo

- Tudo o que depende da AWS em funcionamento: deploy por digest, usuário próprio no RDS e SSL na
  conexão (pendências da F11). A variável de ambiente do P4 no Terraform entra, a validação ao vivo
  não.
- Paginação das listas (decisão de 07/12/2026).
- Autenticação, CORS e qualquer limite de leitura.
- Aceitar IPCA+ com taxa real zero ou negativa (`rate <= 0` continua recusado; observação do
  especialista registrada para o Matheus, fora da F14).
- Mudar campos de resposta existentes. A F14 só acrescenta os códigos 409 e 429 às rotas de escrita.

## Regras novas

**RN-19 — Teto da taxa.** Teto inclusivo por indexador, validado no domínio no cadastro e na
alteração:

| `IndexType` | Teto (inclusivo) | Significado |
|---|---|---|
| `PreFixed` | 100 | 100% ao ano |
| `Ipca` | 100 | 100% ao ano de taxa real |
| `Cdi` | 500 | 500% do CDI |

`rate == teto` é aceito; `rate == teto + 0,000001` é recusado com 400. A checagem do teto vem antes
da de casas decimais (então `100.0000001` em PreFixed sai com a mensagem da RN-19). Mensagem:
`Rate deve ser no máximo {teto} para títulos indexados a {IndexType}.`, com o teto formatado por
`ToString("0", CultureInfo.InvariantCulture)` (sai `100`, não `100,0`). No `Update`, o `IndexType` é o
da própria entidade. Título já gravado acima do teto continua legível (`GET`, projeção e consolidado
não validam a taxa gravada); para alterá-lo, a nova taxa precisa respeitar o teto, inclusive quando
a requisição repete a taxa antiga.

**Estouro numérico vira 400.** Qualquer `OverflowException` nos pontos (a) a (g) vira
`DomainException` com a mesma mensagem do `DecimalMath.Pow`. A API responde 400, nunca 500, em
`GET /api/positions/{id}/projection`, `GET /api/portfolio/summary`, `GET /api/assets/{id}/projection`
e, por usar o mesmo `CdiFactor`, `GET /api/indexes/{indexType}/accumulated` (só alcançável com CDI
absurdo, porque usa 100%).

**RN-06 sob concorrência.** Alteração de datas de um título e registro de aporte no mesmo título,
simultâneos, nunca deixam no banco um aporte fora da vigência. A operação que gravar por último é
recusada com **409** e mensagem
`O título foi alterado por outra requisição. Consulte-o de novo e repita a operação.`.

**Limite de escritas.** Métodos de escrita (`POST`, `PUT`, `PATCH` e `DELETE`; hoje só existem os
três primeiros) têm limite de N requisições por minuto por IP do cliente, janela fixa, sem fila. N
vem de `RateLimiting:WritesPerMinute`, com **30** quando não houver configuração. A (N+1)-ésima
recebe **429** no envelope `ApiResponse`, com cabeçalho `Retry-After` em segundos, e mensagem
`Limite de {N} escritas por minuto atingido. Tente novamente em instantes.`. Valor configurado
inválido (zero, negativo ou não inteiro) impede a API de subir, com mensagem clara no stderr e exit
code 1, como já acontece com a connection string ausente. `GET`, `HEAD`,
`OPTIONS` e `/health` não são limitados.

## Mudanças de comportamento

- Cadastro e alteração de título com taxa acima do teto passam de 201/200 para 400.
- Projeção, consolidado e acumulado que estouravam com 500 passam a 400.
- **409 além da disputa da RN-06** (consequência do D-3, sem como evitar sem transação explícita):
  como todo aporte "toca" o título, também recebem 409 dois aportes simultâneos no mesmo título (ex.:
  duplo clique no front), uma alteração só de nome ou taxa simultânea a um aporte, dois `PUT`
  simultâneos no mesmo título e um `DELETE` simultâneo a um `PUT`. Em todos, repetir a operação
  resolve. Aceito pelo Matheus em 08/12/2026: entra na RN-06 da `ESPECIFICACAO.md` e no README.

## Decisões de desenho

**D-1. Teto no domínio, junto da validação existente.** `FixedIncomeAsset` ganha o teto por
`IndexType` (constantes públicas, usadas nos testes e na mensagem) e `EnsureValid` passa a receber o
`IndexType`. A checagem de `RateLimit` (1 trilhão) ficaria inalcançável, porque todos os tetos são
menores, e seria mutante sobrevivente no Stryker: ela sai de `EnsureValid`, e a constante
`RateLimit`, que ficaria sem uso, é removida (ajuste o comentário da `FixedIncomeAssetConfiguration`
se ele a citar). A "trava técnica" que a ESPECIFICACAO mantém é a coluna `numeric(18,6)`, e quem a
prova é o teste de ida e volta de Infrastructure (ver "Testes existentes que mudam").

**D-2. Estouro capturado em três lugares.** Um `catch (OverflowException)` em cada um, lançando
`DomainException` com a mensagem do `DecimalMath.Pow` (extraia a mensagem para uma constante
`internal` ou `public` em `DecimalMath`, sem classe nova):

1. no laço de `IndexAccumulation.CdiFactor` (cobre (a), a projeção e a RN-13);
2. em `Position.Project`, um único bloco cobrindo do cálculo do fator (IPCA, prefixado) até o
   `taxAmount` (cobre (b) a (f));
3. em `PortfolioSummary.Create` (cobre (g)).

Não capture `Exception` genérica. A ordem das operações não muda: `accumulated * dailyFactor *
CdiScale` e as linhas de bruto, IOF e IR ficam exatamente como estão, porque reordenar mexe no
arredondamento da mantissa e pode mudar valores. `GetPortfolioSummaryUseCase` e
`GetAssetProjectionUseCase` passam a chamar `PortfolioSummary.Create` dentro do `try`, para devolver
`ApiResponse` 400 sem depender do middleware.

**D-3. Concorrência otimista com o `xmin` do PostgreSQL.**

- O título ganha um token de concorrência como propriedade de sombra `xmin` (`uint`, `IsRowVersion()`)
  em `FixedIncomeAssetConfiguration`; o Domain não muda.
- Migration: o `Up` traz o `AddColumn` de `xmin` do tipo `xid` que o Npgsql 8 gera para coluna de
  sistema, e `dotnet ef migrations script` não gera nenhum `ALTER TABLE` para ela. Confira os dois.
- `FixedIncomeAssetRepository.GetByIdAsync` deixa de usar `AsNoTracking`, para que o token lido
  acompanhe a entidade até a gravação (o contexto é scoped; listas continuam em `GetAllAsync` com
  `AsNoTracking`). Comente na interface por que a leitura por id é rastreada. Isso mantém
  `UpdateAsync` e `DeleteAsync` corretos: sem rastreamento, o EF anexaria o título com `xmin = 0` e
  todo `PUT` e `DELETE` falharia.
- `IPositionRepository.AddAsync(Position position, FixedIncomeAsset asset)`: grava o aporte e, no
  mesmo `SaveChangesAsync` (mesma transação), marca o título como modificado, o que gera
  `UPDATE ... WHERE id = @id AND xmin = @lido`. Como a FK de `position` só pega `FOR KEY SHARE` na
  linha do título, que não conflita com o `UPDATE` de colunas comuns, esse "toque" é o que fecha a
  corrida. Se `Entry(asset).State == Detached`, o repositório lança `InvalidOperationException` com
  mensagem clara (o título precisa ter sido lido pelo mesmo contexto), em vez de anexá-lo com
  `xmin = 0` e gerar 409 falso.
- `FixedIncomeAssetRepository.UpdateAsync`, `FixedIncomeAssetRepository.DeleteAsync` e
  `PositionRepository.AddAsync` traduzem `DbUpdateConcurrencyException` para
  `ConcurrencyConflictException`, declarada em `Application/Common` (o Application não referencia o
  EF Core). `UpdateAssetUseCase`, `CreatePositionUseCase` e `DeleteAssetUseCase` capturam essa
  exceção e devolvem 409.
- `ApiResponse<T>` ganha a fábrica `Conflict(string message)`, no padrão de `BadRequest` e
  `NotFound`. O 429 sai do `Program.cs` (fora dos casos de uso) com o `Error(429, ...)` existente.
- Por que não trava pessimista (`SELECT ... FOR UPDATE`): exigiria unidade de trabalho com transação
  explícita exposta ao Application, abstração que a especificação não pede. Uma condição
  `NOT EXISTS` no `UPDATE` também não basta: a subconsulta usa o snapshot do início do comando e não
  enxerga o aporte não gravado.

**D-4. Limite de escritas com o RateLimiter nativo.** `builder.Services.AddRateLimiter` com
`GlobalLimiter` particionado: método de escrita → partição pelo IP remoto com
`FixedWindowRateLimiter` (`PermitLimit` 30, `Window` 1 min, `QueueLimit` 0); demais métodos →
`RateLimitPartition.GetNoLimiter`. Limitador global, e não atributo por action, para que uma rota de
escrita nova já nasça limitada. O `PermitLimit` vem de `RateLimiting:WritesPerMinute` (padrão 30
sem configuração; o `appsettings.json` não define a chave, para o padrão ficar no código). Motivo da
configuração (decisão do Matheus, 08/12/2026): os testes ponta a ponta do front (`e2e/rnf-05` e
`e2e/api-dados`) cadastram dezenas de títulos e aportes do mesmo IP em menos de um minuto, e a W4 terá
ainda mais escritas. A validação do valor fica no `Program.cs`, antes do `builder.Build()`, no
mesmo padrão da connection string (R-17): valor presente que não seja inteiro positivo escreve a
mensagem no stderr e retorna 1. Quando
`RemoteIpAddress` é nulo (caso do `TestServer`), a chave de partição é a reserva fixa `"unknown"`.
`OnRejected` escreve o envelope 429 e o `Retry-After` (do metadado do lease). Sem pacote novo: o
RateLimiter e o HttpOverrides fazem parte do ASP.NET Core 8.

**D-5. Forwarded headers só de rede confiável.** `UseForwardedHeaders` com
`ForwardedHeaders.XForwardedFor` e `ForwardLimit = 1`: o ALB acrescenta o IP real no fim do
cabeçalho, e só esse último valor é usado, então o cliente não forja o IP com valores à esquerda. As
redes confiáveis vêm de `ForwardedHeaders:KnownNetworks` (lista de CIDR, convertida com
`IPNetwork.Parse` do ASP.NET Core, `Microsoft.AspNetCore.HttpOverrides.IPNetwork`); sem configuração,
vale o padrão (só loopback). No Terraform, o módulo `network` ganha a saída `vpc_cidr` em
`infra/aws/modules/network/outputs.tf`, a raiz a repassa ao módulo `app`, que recebe a variável e
passa `ForwardedHeaders__KnownNetworks__0` ao contêiner da API. `terraform validate` e os
`terraform test` dos módulos afetados precisam passar.

**D-6. Ordem do pipeline.** `UseForwardedHeaders` primeiro, antes também do `UseSwagger`, depois
`ExceptionHandlingMiddleware` → `UseStatusCodePages` → `UseRateLimiter` → `UseHttpsRedirection` →
... A resposta 429 já sai com corpo, então o `UseStatusCodePages` não a sobrescreve.

**D-7. Repositório e imagem.**

- `.claude/settings.local.json` entra no `.gitignore`. Tirá-lo do índice (`git rm --cached`) é ação
  de git e fica com o Matheus no commit da fase; o verificador registra esse critério como pendente
  dessa ação, sem reprovar a fase por isso.
- `appsettings.Development.json` sai do publish por `CopyToPublishDirectory="Never"` no
  `FixedIncome.Api.csproj`, o que vale para o `Dockerfile` e para o `release.yml`. O `dotnet run`
  local continua lendo o arquivo.
- `Directory.Build.props` na raiz com `RestorePackagesWithLockFile=true`; `packages.lock.json`
  gerado e versionado em todos os projetos de `src/` e `tests/` (inclusive `tests/Shared`, se for
  projeto). CI: `dotnet restore --locked-mode`. `Dockerfile`: copia `Directory.Build.props`,
  `global.json` e os `packages.lock.json` dos quatro projetos de `src/` junto dos `.csproj`, e roda
  `dotnet restore --locked-mode`. O `Dockerfile.migrator` não restaura e não muda.
- Bundle de migrations: `release.yml` roda `dotnet ef migrations bundle --self-contained
  --target-runtime linux-x64`, que restaura para `linux-x64`. Gere o bundle localmente com os mesmos
  argumentos e rode `git diff --exit-code -- '**/packages.lock.json'` logo depois. Se o lock mudar,
  declare `RuntimeIdentifiers` (`linux-x64`) nos `.csproj` envolvidos para que o lock já traga esse
  runtime, e registre a decisão no relatório.

## Implementação em passos

Cada passo começa pelos testes, que falham antes do código.

### Testes existentes que mudam

Taxa no limite da coluna (hoje aceita, passa a 400 — muda o status, não só a mensagem):

- `tests/FixedIncome.Domain.Tests/Entities/FixedIncomeAssetTests.cs` (teoria de aceite com
  `999999999999.999999` e `999999999999`, e o teste do `Update`): viram aceite no teto de cada
  indexador.
- `tests/FixedIncome.Application.Tests/UseCases/CreateAssetUseCaseTests.cs`
  (`Taxa_no_ultimo_valor_que_cabe_na_coluna_cria_o_titulo_e_retorna_201`) e
  `UpdateAssetUseCaseTests.cs` (o equivalente da alteração): viram aceite no teto.
- `tests/FixedIncome.Infrastructure.Tests/Repositories/FixedIncomeAssetRepositoryTests.cs` (ida e volta
  de `999_999_999_999.123456`): mantêm a prova de `numeric(18,6)` com 12 dígitos inteiros, inserindo a
  linha por SQL cru, porque o construtor passa a recusar a taxa. Esse é o teste da trava técnica.

Taxa acima de 1 trilhão (continua 400, muda a mensagem): os testes de Domain, Application e Api
(`Taxa_acima_do_limite_da_coluna_retorna_400_e_nao_grava`, `ColumnLimitsTests`) ajustam a asserção
da mensagem para a da RN-19.

Concorrência (D-3):

- `FixedIncomeAssetRepositoryTests.Remover_titulo_faz_com_que_deixe_de_ser_recuperado` e
  `PositionRepositoryTests` (o que espera `PostgresException` de FK ao remover título com aporte, e os
  que gravam o título num contexto e o aporte em outro): ajustam a leitura do título para o mesmo
  contexto da gravação. A asserção de cada um continua a mesma.
- Todos os chamadores de `IPositionRepository.AddAsync(position)` e os stubs `private sealed` de
  `IPositionRepository`: nova assinatura.

Nenhum teste é apagado. A contagem de nenhum projeto cai.

### Passos

- **P1 — RN-19.** D-1. Testes de Domain nas fronteiras de cada indexador, no construtor e no `Update`
  (no teto aceita; teto + 0,000001 recusa; `100.0000001` em PreFixed sai com a mensagem da RN-19),
  título materializado acima do teto segue projetável e recusa alteração que repete a taxa. Para
  materializar sem validação no Domain, use o construtor privado sem parâmetros e defina as
  propriedades por reflexão num método auxiliar do próprio arquivo de teste (é o que o EF faz).
  Testes de Application (`CreateAssetUseCase` e `UpdateAssetUseCase` devolvem 400 e não gravam) e de
  Api (`POST` e `PUT` com 400). Ajustes da seção "Testes existentes que mudam" ligados à taxa.
- **P2 — Estouro vira 400.** D-2. Testes de Domain com os casos A, B, C, D, E e F de "Casos de
  referência": o lado que cabe devolve o valor esperado e o lado que estoura lança `DomainException`
  com a mensagem do `Pow`, nunca `OverflowException`. Testes de Application: consolidado e projeção
  por título devolvem `ApiResponse` 400 no estouro (caso F via stub). Teste de Api com o caso G nas
  três rotas de projeção (título inserido por SQL cru, CDI do intervalo gravado no banco do teste).
- **P3 — RN-06 sob concorrência.** D-3. Testes:
  - Infrastructure, PostgreSQL real (Testcontainers), determinístico — é a prova da regra:
    1. dois `DbContext`; o primeiro lê o título, o segundo lê o mesmo título e grava um aporte; o
       primeiro altera as datas e grava → `ConcurrencyConflictException`, e o banco não tem aporte
       fora da vigência;
    2. ordem inversa: a alteração de datas grava primeiro, e o aporte lido antes dela é recusado
       sem gravar;
    3. dois aportes do mesmo título lidos antes de qualquer gravação: o primeiro grava, o segundo
       recebe `ConcurrencyConflictException`;
    4. `AddAsync` com título não rastreado lança `InvalidOperationException`;
    5. `DELETE` de título lido no mesmo contexto continua funcionando.
  - Infrastructure, PostgreSQL real, disputa paralela — verificação de fumaça (pode passar mesmo
    sem a correção; a prova é o determinístico): 20 rodadas disparando em paralelo, cada uma num
    escopo próprio montado com `AddApplication` + `AddInfrastructure` (job de importação desligado) e
    os casos de uso reais, a alteração de datas que exclui a data do aporte e o aporte; a invariante
    "nenhuma posição fora da vigência" é conferida a cada rodada.
  - Application: `UpdateAssetUseCase`, `CreatePositionUseCase` e `DeleteAssetUseCase` devolvem 409
    quando o repositório lança `ConcurrencyConflictException`; o stub confere que o `asset` passado a
    `AddAsync` é a mesma instância devolvida por `GetByIdAsync`.
  - Caminho sem disputa inalterado: aporte, alteração e remoção sequenciais seguem com os códigos de
    antes.
- **P4 — Limite de escritas e forwarded headers.** D-4, D-5 e D-6. Testes de Api: 30 `POST` aceitos e
  o 31º com 429, envelope `ApiResponse` e `Retry-After`; `PUT` e `DELETE` contam na mesma partição;
  `GET` repetido mais de 30 vezes nunca recebe 429; `/health` idem. Para os testes de partição e de
  forwarded headers, fixe o IP remoto com um `IStartupFilter` registrado em `ConfigureTestServices`
  (roda antes do pipeline do `Program`) e configure `ForwardedHeaders:KnownNetworks` no teste (ex.:
  `10.0.0.0/8`): com IP remoto `10.0.0.5`, `X-Forwarded-For` com IPs diferentes dá partições
  diferentes; com IP remoto `203.0.113.9` (fora da rede), o cabeçalho é ignorado e as requisições
  caem na mesma partição. Configuração: com `RateLimiting:WritesPerMinute` = 5 no teste, 5 escritas
  aceitas e a 6ª com 429 e mensagem citando 5; sem a chave, vale 30 (o teste do 31º acima). Valor
  inválido (`0`, `-1`, `abc`): a API não sobe, com mensagem clara e exit code 1, no mesmo padrão de
  `MissingConnectionStringStartupTests`. Terraform: saída, variável e variável de ambiente (D-5), com os testes do
  módulo ajustados.
- **P5 — Docker Compose.** Portas `127.0.0.1:5432:5432` e `127.0.0.1:8080:8080`, e
  `RateLimiting__WritesPerMinute: "1000"` no ambiente do serviço `api`, para o uso local. Conferência:
  `docker compose config`. O `e2e/compose.yml` do front (`renda-fixa-web`) precisa do mesmo ajuste,
  mas não é alterado daqui (D-01 do front): fica registrado no README e no relatório de fechamento
  como pendência do front.
- **P6 — Repositório e imagem.** D-7. Conferência: `git check-ignore .claude/settings.local.json`;
  `dotnet publish src/FixedIncome.Api -c Release -o <tmp>` sem `appsettings.Development.json`;
  `dotnet restore --locked-mode` verde; bundle de migrations sem mudar lock; `docker build .` verde.
- **P7 — Documentação do contrato.** `[ProducesResponseType]` de 429 em toda action de escrita e de
  409 em `PUT /api/assets/{id}`, `DELETE /api/assets/{id}` e `POST /api/positions`; teste do
  `swagger.json` mostrando 429 em todas as escritas, 409 nas três, nenhuma leitura com 429 e nenhum
  campo de resposta existente alterado; `FixedIncome.Api.http` com um exemplo de taxa acima do teto;
  README com a RN-19, o estouro como 400, o limite de escritas e a chave
  `RateLimiting:WritesPerMinute` (padrão 30, 1000 no `docker-compose.yml`, valor inválido impede a
  subida, e o aviso de que o `e2e/compose.yml` do front precisa do mesmo ajuste), os casos de 409
  (inclusive os da seção "Mudanças de comportamento"), com a orientação de que o front trate o 409
  repetindo a operação ou bloqueando o duplo clique, e as portas locais.

## Testes

| # | Regra | Projeto | O que prova |
|---|---|---|---|
| 1 | RN-19 | Domain | fronteira do teto de cada indexador no cadastro e na alteração, ordem e formato da mensagem |
| 2 | RN-19 | Domain | título gravado acima do teto: projeta, mas não aceita alteração com a mesma taxa |
| 3 | RN-19 | Application, Api | 400 sem gravar no cadastro e na alteração |
| 4 | Estouro | Domain | casos A a F: valor certo de um lado, `DomainException` do outro |
| 5 | Estouro | Application, Api | `ApiResponse` 400 no consolidado e nas três rotas de projeção (caso G) |
| 6 | RN-06 | Infrastructure | cinco cenários determinísticos, PostgreSQL real |
| 7 | RN-06 | Infrastructure | disputa paralela, invariante a cada rodada |
| 8 | RN-06 | Application | 409 nos três casos de uso |
| 9 | Limite | Api | 31ª escrita com 429 no padrão, 6ª com limite 5 configurado, leituras e `/health` livres, partição por IP, valor inválido impede a subida |
| 10 | Limite | Api | `X-Forwarded-For` só de rede confiável |
| 11 | Trava técnica | Infrastructure | ida e volta `numeric(18,6)` com 12 dígitos inteiros por SQL cru |
| 12 | Contrato | Api | `swagger.json` com 429 e 409 onde devem estar e só aditivo |

## Achados das revisões da spec (08/12/2026)

Revisor de arquitetura: 1 bloqueante (B1, o token de concorrência quebraria o `DELETE` com leitura
sem rastreamento) e 7 importantes (I1 testes que mudam de status, I2 IP nulo no `TestServer`, I3
409 além da RN-06, I4 título não rastreado em `AddAsync`, I5 configuração sem uso, I6 constante sem
uso, I7 lock e bundle). Especialista: 4 importantes (I-1 testes que mudam, I-2 limite real do
`CdiFactor`, I-3 pontos de estouro, I-4 estouro do consolidado alcançável). Todos incorporados; B1
pela variante S1 do revisor (leitura por id rastreada). Sugestões incorporadas: fábrica `Conflict`,
técnica de materialização, ordem e formato da mensagem, `ForwardLimit`, saída `vpc_cidr`, cópias no
`Dockerfile`, critério do `git rm --cached`, `PATCH`, natureza do teste paralelo, migration,
`PortfolioSummary.Create` dentro do `try`, rota da RN-13. Não incorporado: a troca do `Truncate`
por `Math.Round(..., ToZero)` no `CdiFactor` (o próprio especialista não recomenda na F14).

## Casos de referência

Calculados pelo `especialista-renda-fixa` em 08/12/2026. Limite: `decimal.MaxValue` =
79.228.162.514.264.337.593.543.950.335 (2^96 − 1). "Estoura" significa `DomainException` com a
mensagem do `Pow`, nunca `OverflowException`. Nos casos de "título acima do teto", o título é
materializado sem validação (P1). Use `MarketData` de teste com as taxas indicadas em todos os dias
ou meses do intervalo.

**A. `IndexAccumulation.CdiFactor` direto.** Limite efetivo: `accumulated × dailyFactor` ≤ 7,9228e12.

| # | Taxa diária (%) | % do CDI | Dias | Fator diário | Resultado |
|---|---|---|---|---|---|
| A1 | 20 | 500 | 42 | 2 | 2^42 = 4.398.046.511.104 exatamente |
| A2 | 20 | 500 | 43 | 2 | estoura |
| A3 | 0,05 | 500 | 11.895 | 1,0025 | não estoura |
| A4 | 0,05 | 500 | 11.896 | 1,0025 | estoura |

A3/A4 mostram que, com taxa realista no teto, o estouro precisaria de cerca de 47 anos.

**B. `Position.Project`, ponto (a).** LCA, Cdi 500, CDI 20% a.d., principal 1,00. B1: 42 dias úteis →
bruto 4.398.046.511.104,00, sem erro. B2: 43 dias úteis → estoura.

**C. Ponto (e), IOF.** CDB, Cdi 1.000.000 (acima do teto), CDI 0,05% a.d. (fator diário 6). Aporte
2026-07-06, referência 2026-07-27: 21 dias corridos, 15 dias úteis, IOF 30%, IR 22,5%, fator
6^15 = 470.184.984.576. C1: principal 2.000.000.000.000.000,00 → cabe. C2: principal
9.999.999.999.999.999,99 → estoura na linha do IOF.

**D. Pontos (d) e (f), PreFixed 25.500 (base 256).** Prazo acima de 720 dias corridos (IR 15%, IOF 0).

| # | Tipo | Principal | Dias úteis | Fator | Resultado |
|---|---|---|---|---|---|
| D1 | LCA | 1.000,00 | 2.520 | 2^80 | bruto 1.208.925.819.614.629.174.706.176.000, cabe |
| D2 | LCA | 1.000,00 | 2.772 | 2^88 | estoura na multiplicação pelo principal |
| D3 | CDB | 4.000,00 | 2.520 | 2^80 | cabe |
| D4 | CDB | 5.000,00 | 2.520 | 2^80 | estoura na linha do IR |

Escolha as datas pelo calendário do teste para ter exatamente 2.520 e 2.772 dias úteis.

**E. Pontos (b) e (c), IPCA.** LCA, principal 0,01, IPCA de 100% em todos os meses (todos com
cotação, nenhum estimado ou projetado), aporte em 2020-01-02.

| # | Taxa | Referência | Meses cheios | Resultado |
|---|---|---|---|---|
| E1 | 0,000001 | 2027-12-01 | 95 | cabe (2^95 ≈ 3,96e28) |
| E2 | 0,000001 | 2028-01-01 | 96 | estoura no `ipcaFactor *=` |
| E3 | 100 | 2027-12-01 | 95 | estoura em `ipcaFactor * PreFixedFactor` |

**F. Ponto (g), consolidado.** F1: `PortfolioSummary.Create` com dois itens de 2^95 e 2^95 − 1 em
bruto, rendimento e líquido → soma = `decimal.MaxValue`, cabe. F2: dois itens de 2^95 → estoura.
F3/F4 (via `Project`, opcionais): 16 posições do caso D3 cabem, 17 estouram no `TotalGrossAmount`.

**G. Api (P2).** Título CDB Cdi 1.000.000 inserido por SQL cru, aporte de 1.000,00, CDI 0,05% a.d. em
todos os dias do intervalo. G1: 16 dias úteis (fator 6^16 = 2.821.109.907.456) → 200 nas três rotas.
G2: 17 dias úteis → 400 nas três rotas, com a mensagem do `Pow`. Não use título PreFixed perto de 1
trilhão: ele estoura dentro do `Pow`, que já devolve 400 hoje, e não provaria a D-2.

## Critérios

Os do ROADMAP, seção F14:

- [ ] Taxa acima do teto da RN-19 é rejeitada com 400 no cadastro e na alteração, nas fronteiras de
  cada indexador (no teto aceita, acima rejeita)
- [ ] Nenhuma combinação de taxa e período no cálculo do CDI responde 500: o estouro vira 400 com
  mensagem de domínio
- [ ] O teste de concorrência da RN-06 contra PostgreSQL real não grava posição fora da vigência
- [ ] A 31ª escrita do mesmo IP no mesmo minuto recebe 429; leituras não são limitadas
- [ ] `docker compose config` mostra as portas ligadas só a `127.0.0.1`
- [ ] `.claude/settings.local.json` fora do git, a imagem sem `appsettings.Development.json` e o
  restore com `--locked-mode` verde
- [ ] `dotnet build` sem warning e `dotnet test` verde, com 975 testes ou mais
- [ ] Mutation score do Domain continua em 80% ou mais
