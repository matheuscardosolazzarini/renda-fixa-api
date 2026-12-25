# Validação da F18 — Login e carteira por pessoa

Verificação independente da F18, feita em 24/12/2026. Cada afirmação vem de comando rodado ou arquivo
lido nesta verificação. Nenhum código foi alterado, nada foi commitado nem adicionado ao índice. O único
arquivo criado no repositório é este.

**Veredito: APROVADA.** Os 14 critérios da seção F18 do `ROADMAP.md` têm evidência. Uma ressalva: o
`release.yml` não rodou no GitHub Actions, porque só dispara na `main` ou à mão. O smoke novo foi executado
localmente, com as trocas descritas em "Smoke do `release.yml`". O que só o Actions prova está em "Não
verificado".

- Data: 2026-12-24
- Commit-base: `9a2f73f` (branch `f18-login`; a `main` está em `36a1f78`). A árvore tinha alterações não
  commitadas, esperado porque a fase não foi commitada: **105 entradas** em `git status --porcelain` antes
  deste arquivo, iguais no começo e no fim da verificação. `git diff --cached --name-only` vazio.
- Fontes: seção F18 de `docs/ROADMAP.md`, `docs/SPEC-F18-EXECUCAO.md` (aprovada), `docs/ESPECIFICACAO.md`
  (RN-22 a RN-26) e `CLAUDE.md`.
- Ambiente: Windows 11, Docker Desktop, SDK 8.0.428. Todos os bancos e contêineres usados eram de teste.

## Baseline e execução

| Verificação | Comando | Resultado |
|---|---|---|
| Pacotes | `dotnet restore --locked-mode` | restaurado sem erro |
| Build | `dotnet build --no-incremental`, em Debug e em Release | `0 Aviso(s)  0 Erro(s)` nas duas |
| Testes | os cinco projetos, `dotnet test <projeto> --no-build`, em paralelo | **2113**, 0 falhas, 0 ignorados |
| Skip | busca por `Skip =`, `Skip:`, `Assert.Skip` e `SkippableFact` em `tests/` | 1 ocorrência, num comentário de `tests/Shared/PostgreSqlFixture.cs` |

| Projeto | Antes | Depois | Diferença |
|---|---|---|---|
| Domain | 836 | 840 | +4 |
| Application | 264 | 267 | +3 |
| Infrastructure | 231 | 245 | +14 |
| Api | 488 | 753 | +265 |
| Architecture | 8 | 8 | 0 |
| **Total** | **1827** | **2113** | **+286** |

Nenhum projeto caiu.

## Cobertura

`dotnet test --collect:"XPlat Code Coverage" --settings coverlet.runsettings`, lendo o `<package>` da própria
camada em cada `coverage.cobertura.xml`. Architecture rodou sem cobertura, como no `ci.yml`.

| Camada (projeto de teste) | Testes | Linha | Ramo |
|---|---|---|---|
| Domain | 840 | **98,64%** | **100%** |
| Application | 267 | **96,04%** | **97,33%** |
| Infrastructure | 245 | **97,38%** | **97,61%** |
| Api | 753 | **99,74%** | **97,76%** |

Meta (Domain e Application acima de 80%): atendida.

## Mutation testing do Domain

`dotnet tool restore` e `dotnet stryker` em `tests/FixedIncome.Domain.Tests`:
`The final mutation score is 96.30 %`, saída 0 (585 mortos, 13 timeout, **23 sobreviventes**; 139 ignorados e
116 com erro de compilação não contam). Na F17 eram 96,28%. Os sobreviventes estão em `DecimalMath.cs`,
`Position.cs` e `IndexAccumulation.cs`, e nenhum em `FixedIncomeAsset.cs`, o único arquivo do `Domain` que a
F18 mudou. A pasta do `StrykerOutput` criada nesta execução foi apagada; as anteriores ficaram.

## Critérios do ROADMAP

| Critério | Evidência | Resultado |
|---|---|---|
| Um teste percorre todas as rotas registradas; visto falhando com uma rota aberta a mais | `DenyByDefaultTests.So_as_rotas_...` verde na árvore. Numa cópia do repositório, três quebras, todas com `exit=1`: (a) `app.MapGet("/api/aberta").AllowAnonymous()`: `Collections differ`, `GET /api/aberta` a mais; (b) `[AllowAnonymous]` no resumo da carteira: `GET /api/portfolio/summary` a mais; (c) sem a `FallbackPolicy`: o teste das rotas e outros 14 do arquivo falham. Na stack de teste, sem token: as 10 operações de carteira e uma rota inexistente em 401; `/health` (`GET` e `HEAD`) e as três de `/api/indexes` em 200 | Atendido |
| Com duas contas, id da outra em leitura, projeção, alteração, exclusão e depósito responde como id inexistente, sem mudar dados | `AccountIsolationTests`, 23 casos verdes. Na stack de teste, com contas novas A e B: `GET`, `PUT`, `DELETE /api/assets/{id}`, as projeções de investimento e de depósito (com e sem data) e `POST /api/positions`, com o id de B usado por A: 404 com corpo e cabeçalhos (menos `Date`) idênticos aos de um id aleatório, inclusive `fields` e `no-store`. Linhas de B no banco e contagens das duas tabelas iguais depois | Atendido |
| Listas, resumo e contagem do teto só enxergam a própria conta | Na stack de teste, nas duas direções: `/api/assets`, `/api/positions` e o resumo só trazem os ids da própria conta, também com `?ownerId=` da outra. Teto: `DepositCapTests.Conta_no_teto_nao_impede_a_outra_de_depositar` e `RepositoryOwnerFilterTests.Contagem_de_aportes_e_a_da_conta` | Atendido |
| Token vencido, alterado, de outro emissor, audiência, algoritmo, `typ`, sem `kid` e `sub` não GUID recebem 401 com o texto da RN-23 | `TokenValidationTests`, 45 casos. Na stack de teste, com tokens assinados pela chave do login descartável e um controle sem defeito em 200: vencido há 1 s, sem `exp`, assinatura alterada, corpo alterado, outra chave, outro `iss`, outra `aud`, `alg` `none`, `HS256` com o JWKS, `typ` `JWT`, sem `typ`, sem `kid`, sem `sub`, `sub` texto, vazio, sem hífens, em lista, repetido e texto qualquer: todos 401, "Entre na sua conta para continuar.", `fields: []`, `WWW-Authenticate: Bearer`, `no-store` | Atendido |
| JWKS fora do ar, lento, grande demais e com a chave trocada como a RN-24; a API sobe com ele fora | `SigningKeyCacheTests` (74) e `SigningKeyHttpTests` (36), com os casos fora do ar, lento, pingando, grande com e sem `Content-Length`, HTML, lista vazia e redirecionamento. Na stack de teste: `auth` parado e API reiniciada: `/health` 200, índices com token 200, sem token 401, com token **503** com `Retry-After: 5` e o texto da RN-24; `auth` de volta: 200 sem reiniciar a API; `auth` parado com chave em cache: 200; chave apagada e `auth` reiniciado: token novo 200, token antigo 401 | Atendido |
| `Auth:JwksUrl`, `Issuer` ou `Audience` ausente ou inválido impede a partida; o bundle roda só com a connection string | Imagem da fase, 12 casos (JWKS ausente, vazio, relativo, sem esquema, `ftp`, com usuário e senha; `Issuer` e `Audience` vazios, só espaços e ausentes): todos `exit=1`, mensagem com o nome da chave e sem o valor. Bundle gerado com o comando do `release.yml` e rodado pela imagem de `Dockerfile.migrator` só com `ConnectionStrings__DefaultConnection`: exit 0; sem ela, exit 1 com a mensagem | Atendido |
| A migração passa em banco vazio, para em banco com investimentos sem mudar nada, e a coluna fica obrigatória, indexada e sem padrão | PostgreSQL 16 descartável, com o bundle. Vazio: 5 migrations, exit 0; catálogo `owner_id, uuid, NO, <sem padrão>` e `IX_fixed_income_asset_owner_id`. No esquema da F14 com investimento e depósito: exit 1, mensagem da trava, e o retrato (colunas, índices, histórico, linhas e contagens) igual antes e depois. Só investimento, sem depósito: também recusa. Depois do comando de limpeza do `EXECUCAO.md`: passa, com 1 cotação e 399 feriados preservados. Volta para a F14: some a coluna e o índice. `has-pending-model-changes`: nenhuma. `F18AssetOwnerMigrationTests` verde | Atendido |
| O dono não aparece em resposta nem no `swagger.json`; dono no corpo é ignorado | Na stack de teste: nenhuma resposta de lista ou resumo contém `owner` nem o `sub`; `swagger.json` (72.778 bytes) sem `owner`; cadastro de A com `ownerId` de B no corpo grava o `sub` de A no banco. `AssetOwnerTests` e `SwaggerSecurityTests` verdes | Atendido |
| O token não aparece no log, no nível mais detalhado | Contêiner da fase com todos os níveis em `Trace` (685 linhas, 54 `trce`, 165 `dbug`), com token bom, vencido, alterado, de outro emissor e de `kid` desconhecido com marcador e quebra de linha: nenhum dos 24 tokens ou partes, nenhum `eyJ` e nenhum marcador do `kid` | Atendido |
| Nenhum valor calculado muda: testes de cálculo sem mudança de esperado e comparação com a imagem da `main` sem diferença | Testes: das linhas removidas de `tests/`, as que não reaparecem iguais sem o argumento do dono são assinaturas de dublês, chamadas, `INSERT` sem `owner_id` e envio cru de HTTP; nenhuma de `Domain.Tests` e nenhum `Assert` de valor. Comparação: ver abaixo, `comparadas 1546, diferentes 0, so na ordem 0` | Atendido |
| `docker compose up` sobe a API e o login, e o `.http` funciona do login ao resumo | `docker compose -p f18-teste ... up -d --build`: cinco serviços, migrators com exit 0. Migração da API pelo comando do `EXECUCAO.md`, na rede de `f18-teste-db-1`, e reinício. As 31 requisições do `FixedIncome.Api.http`, na ordem, só com as portas trocadas: login 200, cadastros e depósitos 201, projeções e resumos 200; os 400 são os cinco que o arquivo anuncia. Os trechos de login em bash e em PowerShell do `EXECUCAO.md` funcionam | Atendido |
| O smoke do `release.yml` exige 401 sem token e 200 com token do `renda-fixa-auth` | Ver "Smoke do `release.yml`": os passos do arquivo, executados localmente, dão `401` sem token, `cadastro -> 201` e `/api/assets com token -> 200`. `actionlint` 1.7.7 (`release.yml` e `ci.yml`) e `zizmor` 1.16.3 `--offline` (`release.yml`) sem achado, antes e depois | Atendido (no Actions: não executado) |
| `dotnet build` sem warning e `dotnet test` verde, com 1827 testes ou mais | 0 warnings; 2113 verdes | Atendido |
| Mutation score do Domain em 80% ou mais | 96,30% | Atendido |

## Comparação de valores com a imagem da `main`

- Imagem da `main`: `ghcr.io/matheuscardosolazzarini/renda-fixa-api:36a1f788764cc1136bfcec919a319b4b096fac01`
  (rótulo `revision` igual ao SHA). Imagem da fase: construída da árvore nesta verificação.
- Dois bancos descartáveis, cada um migrado pelo migrator da sua versão. As 1834 cotações vieram do banco da
  stack de teste (importadas nesta verificação) por `COPY`; nos dois, `count` e `md5` iguais para `index_rate`
  e `holiday`. Importação desligada nas duas APIs.
- Mesmo cadastro pela API nas duas: 12 investimentos (CDB, LCI, LCA e Tesouro em PreFixed, Cdi e Ipca, com
  vencimentos em sábado, domingo, feriado e já vencidos) e 43 depósitos. Na versão nova, uma segunda conta
  tinha carteira própria, que não podia aparecer.
- Projeções por depósito e por investimento, resumo, listas e índices, em muitas datas: fronteiras de IOF e de
  faixa de IR, vencimento e depois dele, fim de semana, feriado, antes da aplicação, além do calendário e sem
  data. Apareceram as alíquotas 0, 15, 17,5, 20 e 22,5 e 28 projeções com IOF.
- Resultado: `comparadas 1546 (2xx 1491; por status {"200":1436,"201":55,"400":55}), diferentes 0, so na
  ordem 0`. A comparação é do texto da resposta, com os ids trocados por rótulos.

## Smoke do `release.yml`

Os blocos `run:` dos passos "Smoke" foram extraídos do arquivo e executados com um PostgreSQL 16 descartável.
Trocas feitas: `--network host` pela rede do contêiner do banco, nomes de contêiner de teste, imagem local da
fase no lugar da baixada do GHCR (sem `image rm` e `pull`), e a imagem de migração local, gerada com o bundle.

| Passo | Resultado |
|---|---|
| Migração da API | 5 migrations aplicadas |
| Subir o login (SHA lido do `docker-compose.yml`) | migrator e serviço no ar |
| Esperar API e login | os dois em 200 |
| `/health` e `/api/assets` sem token | `Healthy` e `401` |
| Conta nova e `/api/assets` com o token | `201` e `200` |

A trava do SHA foi testada com o Compose alterado: nenhum SHA, dois SHAs diferentes e `latest` dão `exit=1`
com a mensagem.

## Outras verificações

| Item | Evidência |
|---|---|
| Pacotes | Só `Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.34, no `.csproj` da Api; os três `packages.lock.json` que mudam são o da Api e o de dois projetos de teste, só com ele e o IdentityModel que ele traz |
| Rotas públicas no código | `AllowAnonymous` só no `IndexesController` e no `/health` |
| Camadas | `LayerDependencyTests` passa a proibir `Microsoft.IdentityModel` em `Domain` e `Application`; 8 verdes |
| `README.md` | 192 linhas |
| Documentação da nuvem | `infra/aws/tests/readme/rodar.sh`: `21 casos ok` |

## Regras novas e os testes que as cobrem

| Regra | Testes |
|---|---|
| RN-22 por conta | `DepositCapTests.Conta_no_teto_nao_impede_a_outra_de_depositar`; `RepositoryOwnerFilterTests.Contagem_de_aportes_e_a_da_conta` |
| RN-23, token | `TokenValidationTests` (cada recusa ao lado do caso válido, `bearer` em outra grafia, mais de um `Authorization`); `ClaimsPrincipalExtensionsTests`; `EnvironmentBearerOptionsTests` |
| RN-24, chaves | `SigningKeyCacheTests` (5 min e 5 s dos dois lados, 3 s, 64 KB, chave trocada, buscas simultâneas, `kid` inventado); `SigningKeyHttpTests` (503 e 200 com cache em cada falha) |
| RN-25, negado por padrão | `DenyByDefaultTests`, `UnannotatedControllerTests`, `CacheControlTests`, `ProductionSwaggerTests`, `RateLimitBeforeAuthenticationTests` |
| RN-26, carteira por conta | `AccountIsolationTests`, `AssetOwnerTests`, `RepositoryOwnerFilterTests`, `RepositoryOwnerSignatureTests`, `FixedIncomeAssetTests` (dono obrigatório e imutável), `F18AssetOwnerMigrationTests` |
| Configuração e contrato | `AuthConfigurationStartupTests`, `AuthenticationCompositionTests` (relógio de Brasília), `SwaggerSecurityTests` |

## Stacks e volumes do Matheus

Retrato tirado antes e depois. Contêineres, ids, `StartedAt`, contagem de reinícios, redes e volumes iguais.

| Contêiner | `StartedAt` antes e depois |
|---|---|
| `fixedincome-api` | 2026-12-22T00:42:25Z |
| `fixedincome-db` | 2026-12-21T20:04:44Z |
| `rende-api-1` | 2026-12-24T02:48:00Z |
| `rende-web-1` | 2026-12-24T02:47:54Z |
| `rende-db-1` | 2026-12-23T04:48:39Z |
| `rende-migrator-1` | 2026-12-24T05:01:45Z (parado, exit 0) |

`/health` em 8080 e 8090 respondeu 200 no fim. Nenhum comando desta verificação leu ou gravou nos bancos
deles. Foi removido só o que a verificação criou: a stack `f18-teste` com os três volumes dela, os
contêineres `f18-verif-*`, a imagem `f18-verif-migrator` e os três volumes anônimos que os PostgreSQL
descartáveis deixaram. A imagem `f18-teste-api`, que já existia antes, foi reconstruída e ficou.

## Não verificado

- **`release.yml` e `ci.yml` no GitHub Actions.** O código da fase não foi commitado, e o `gh` não está
  autenticado neste terminal. Ficam sem prova: `--network host` no runner Linux, `::add-mask::`, o bundle
  passando como artefato, o `push` e o `pull` das imagens no GHCR, e o CI verde que a "Definição de pronto"
  pede. O smoke só roda depois do merge na `main` (ou por `workflow_dispatch`); se falhar, a `latest` não se
  move.
- **Front.** Segue preso ao SHA anterior; o `e2e-latest.yml` dele vai falhar com esta versão, como o
  `ROADMAP.md` registra.
- **AWS.** O ambiente não sobe com esta versão, fora de escopo.
- **QA exploratório** da fase: não faz parte desta verificação.

## Pendência de documentação (não é critério)

Em "Qualidade em números" do `README.md`, a Api está com 748 testes e o total com 2108; a medição desta
verificação é 753 e 2113. Cobertura e mutation score ali ainda são os da F17; os da F18 estão acima.
