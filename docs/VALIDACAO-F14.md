# Validação da F14 — Endurecimento pós-auditoria

Verificação independente da F14, feita em 08/12/2026. Cada afirmação vem de comando rodado ou arquivo
lido nesta verificação. Nenhum código foi alterado, nada foi commitado nem adicionado ao índice. O
único arquivo criado no repositório é este.

- Data: 2026-12-08
- Commit-base: `4dcd63a` (branch `f14-endurecimento-pos-auditoria`). A árvore tinha alterações não
  commitadas, esperado porque a fase não foi commitada: **76 entradas** em `git status --short` antes
  deste arquivo (77 com ele). `git diff --cached --name-only` vazio (nada no índice).
- Fontes: seção F14 de `docs/ROADMAP.md` (8 critérios), `docs/SPEC-F14-EXECUCAO.md` (aprovada em
  08/12/2026), `docs/ESPECIFICACAO.md` (RN-06, RN-19, "Limite de escritas"), `CLAUDE.md`.
- Ambiente: Windows 11, .NET SDK 8.0.x, Docker 29.10.1 em execução, Terraform 1.17.0.

## Baseline e execução

| Verificação | Comando | Resultado |
|---|---|---|
| Build | `dotnet build --no-incremental` | `0 Warning(s)  0 Error(s)` |
| Testes | `dotnet test --no-build` (solution, Docker em execução) | Architecture 8, Domain 535, Application 211, Infrastructure 179, Api 107 = **1040**, 0 falhas, 0 ignorados |
| Skip | `grep -rnE "Skip\s*=\|\[Fact\(Skip\|Skip:" tests --include=*.cs` (fora de `obj`) | 1 ocorrência, é um comentário em `tests/Shared/PostgreSqlFixture.cs:35` ("Nada de Skip..."); nenhum teste ignorado |

Contagem contra a linha de base de 975 informada pelo orquestrador: **975 antes, 1040 depois**
(+65). Nenhum projeto caiu:

| Projeto | Antes | Depois | Diferença |
|---|---|---|---|
| Domain | 505 | 535 | +30 |
| Application | 196 | 211 | +15 |
| Infrastructure | 173 | 179 | +6 |
| Api | 93 | 107 | +14 |
| Architecture | 8 | 8 | 0 |
| **Total** | **975** | **1040** | **+65** |

Testes existentes alterados (`git diff -U0 -- tests | grep "^-[^-]"`): só as substituições da seção
"Testes existentes que mudam" da spec: o aceite em `999999999999.999999`/`999999999999` virou aceite no
teto de cada indexador (Domain, `CreateAssetUseCaseTests`, `UpdateAssetUseCaseTests`), a mensagem
"Rate deve ser menor que 1000000000000" virou a da RN-19, os stubs de `IPositionRepository.AddAsync`
ganharam o parâmetro `asset`, a ida e volta de `999_999_999_999.123456` mudou de forma (ver "Regras
de negócio", linha da trava técnica) e os repositórios passaram a ler o título no mesmo contexto da
gravação. Nenhum teste foi apagado sem substituto: a contagem de cada projeto subiu ou ficou igual.

## Cobertura

Método do `ci.yml`: Release, um projeto por vez, `coverlet.runsettings`, lendo `line-rate` e
`branch-rate` do `<package>` da própria camada no `coverage.cobertura.xml`.

| Camada | Testes | Linha | Branch | Antes (VALIDACAO-F13) |
|---|---|---|---|---|
| Domain | 535 | **97,6%** (`0.9761`) | **100%** (`1`) | 97,5% / 100% |
| Application | 211 | **95,05%** (`0.9505`) | **99,0%** (`0.9901`) | 95,0% / 99,0% |

Meta (Domain e Application acima de 80%): **atendida**.

## Mutation testing do Domain

`dotnet tool restore` e, em `tests/FixedIncome.Domain.Tests`, `dotnet stryker` (config
`stryker-config.json`, `break: 80`). Saída: `The final mutation score is 96.63 %`, código de saída 0,
1 min 57 s, 386 mutantes testados. Relatório em
`tests/FixedIncome.Domain.Tests/StrykerOutput/2026-12-08.03-19-06/` (ignorado pelo Git).

Pontuação por arquivo, lida de `reports/mutation-report.json` (mortos + timeout sobre válidos):

| Arquivo | Sobreviventes | Score |
|---|---|---|
| `Entities/FixedIncomeAsset.cs` (F14, RN-19) | 1 (L114, mutação de `String`) | 98,0% |
| `ValueObjects/PortfolioSummary.cs` (F14, captura do estouro) | 0 | 100% |
| `Entities/Position.cs` | 2 (L200 e L217, `Equality`, projeção de CDI da F12) | 96,9% |
| `ValueObjects/IndexAccumulation.cs` | 7 (laço do `CdiFactor` ficou intacto; os demais são da F12) | 88,1% |
| `Common/DecimalMath.cs` | 2 (L72 e L78, preexistentes) | 96,7% |
| `ValueObjects/MarketData.cs` | 1 (F12) | 97,1% |

Sobrevivente no código novo da F14: **um**. `FixedIncomeAsset.cs` L114 é o formato
`ToString("0", CultureInfo.InvariantCulture)` da mensagem da RN-19. Os tetos (100 e 500) têm escala 0, então
`"0"` e `""` produzem o mesmo texto: é um mutante equivalente, o mesmo caso do `// Stryker disable once String`
que a fase removeu junto com a constante `RateLimit` (`git diff -U0 -- src | grep -i stryker`). Não há
comentário `disable` novo e não é preciso um, pois o score está folgado. Os sobreviventes de
`Position.cs`, `IndexAccumulation.cs`, `DecimalMath.cs` e `MarketData.cs` já constavam na
VALIDACAO-F13 como da F12 ou anteriores.

Veredito do critério: 96,63% é maior que 80% (era 97,15% na F13). **ATENDIDO.**

## Repositório e imagem

| Verificação | Comando | Resultado |
|---|---|---|
| Portas só em loopback | `docker compose config` | `host_ip: 127.0.0.1` para `8080` (api) e `5432` (db); `RateLimiting__WritesPerMinute: "1000"` no ambiente da api |
| `settings.local.json` no `.gitignore` | `git check-ignore --no-index -v .claude/settings.local.json` | `.gitignore:514:.claude/settings.local.json` |
| `settings.local.json` ainda no índice | `git ls-files .claude/settings.local.json` | imprime o caminho (arquivo ainda rastreado) |
| Restore travado | `dotnet restore --locked-mode` (solution) | restaurou os 9 projetos, 0 erros, nenhum `NU1004` |
| Locks versionáveis | `git status --short` | 9 `packages.lock.json` novos (4 de `src/`, 5 de `tests/`); `Directory.Build.props` novo com `RestorePackagesWithLockFile=true` |
| Publish sem arquivo de desenvolvimento | `dotnet publish src/FixedIncome.Api -c Release -o <tmp>` e `ls <tmp> \| grep appsettings` | só `appsettings.json`; `src/FixedIncome.Api/` tem os dois arquivos |
| Imagem | `docker build --no-cache .` | passo `RUN dotnet restore src/FixedIncome.Api/FixedIncome.Api.csproj --locked-mode` verde; `docker build` concluído |
| Conteúdo da imagem | `MSYS_NO_PATHCONV=1 docker run --rm --entrypoint ls <imagem> /app` | só `appsettings.json` (sem `appsettings.Development.json`); a lista inclui também `packages.lock.json` |
| Bundle de migrations não muda o lock | `dotnet ef migrations bundle ... --self-contained --target-runtime linux-x64 --force` (mesmos argumentos do `release.yml`), `sha256sum` dos 9 locks antes e depois | `Build succeeded`, bundle de 125 MB gerado, locks idênticos (`LOCKS_UNCHANGED`); a fase declarou `RuntimeIdentifiers` `linux-x64` no `FixedIncome.Api.csproj` |
| `ci.yml` | `git diff -- .github/workflows/ci.yml` | `dotnet restore` virou `dotnet restore --locked-mode` |
| Migration | `dotnet ef migrations script --idempotent` | a F14 aparece só como `INSERT` no `__EFMigrationsHistory` (nenhum `ALTER TABLE` para a coluna de sistema `xmin`); a migration `20261208051345_F14AssetConcurrencyToken` tem `AddColumn<uint>` de `xmin` tipo `xid` com `rowVersion: true`, igual à spec |
| Terraform | `terraform init -backend=false`, `terraform validate`, `terraform test` em `infra/aws` | `The configuration is valid`; `58 passed, 0 failed`; `vpc_cidr` na saída do módulo `network`, repassado ao módulo `app`, que passa `ForwardedHeaders__KnownNetworks__0` |

`.claude/settings.local.json`: o `.gitignore` já tem a regra e o arquivo ainda está no índice, como a
spec (D-7) prevê. Tirar o arquivo do índice é `git rm --cached`, **pendente da ação do Matheus no commit**.
Não reprova a fase.

## Smoke contra a API em execução

A porta 8080 do host estava ocupada por um processo alheio (`httpd.exe`, PID 4384), o que impediu o
`docker compose up` no mapeamento padrão. Usei um arquivo de override fora do repositório
(`ports: !override` para `127.0.0.1:8090:8080`) e o `docker-compose.yml` sem mudança. Para o limite
padrão, subi a mesma imagem construída (`docker build .`) à parte, sem `RateLimiting__WritesPerMinute`, na
porta 8091, contra um banco `f14verif` criado no PostgreSQL do Compose e migrado com o script idempotente.
Depois removi o contêiner, o banco `f14verif`, os títulos de teste do banco `fixedincome` (101 títulos antes
e depois) e rodei `docker compose down`. Efeito colateral: a migration F14 ficou aplicada no banco
`fixedincome` do volume do Compose.

### Teto da taxa (RN-19), POST e PUT, API com `docker compose up -d --build` (porta 8090)

Título criado com a taxa no teto, depois `PUT` no mesmo título com o teto e com o teto + 0,000001:

```
PreFixed cap 100 | POST cap 201 | POST cap+1e-6 400 "Rate deve ser no máximo 100 para títulos indexados a PreFixed." | PUT cap 200 | PUT cap+1e-6 400 "..."
Ipca     cap 100 | POST cap 201 | POST cap+1e-6 400 "Rate deve ser no máximo 100 para títulos indexados a Ipca."     | PUT cap 200 | PUT cap+1e-6 400 "..."
Cdi      cap 500 | POST cap 201 | POST cap+1e-6 400 "Rate deve ser no máximo 500 para títulos indexados a Cdi."      | PUT cap 200 | PUT cap+1e-6 400 "..."
```

### Limite de escritas, limite padrão (porta 8091, sem a variável)

```
60 GET /api/assets {"200":60} | 60 GET /health {"200":60}
POST 1..31 status: 201 (30 vezes) 429
31a: status 429 Retry-After 60 body {"statusCode":429,"success":false,"message":"Limite de 30 escritas por minuto atingido. Tente novamente em instantes.","data":null}
PUT apos limite 429
DELETE apos limite 429
GET depois do limite 200 /health 200
```

A 31ª escrita recebe 429 com envelope `ApiResponse`, `Retry-After` e mensagem da spec; `PUT` e `DELETE`
contam na mesma partição; leituras e `/health` não são limitados, nem antes nem depois do limite.

### Estouro do CDI vira 400 (porta 8091)

Título CDB Cdi 500, aporte de 1.000,00 em 2025-01-02, cotação de CDI de 20% ao dia em todos os dias úteis
de jan a abr/2025 (gravada no banco de verificação):

```
ref 2025-01-31  position projection 200 | asset projection 200 | portfolio summary 200 (totalGrossAmount 2097152000.00)
ref 2025-03-31  position projection 400 | asset projection 400 | portfolio summary 400
                {"statusCode":400,"success":false,"message":"O fator de crescimento está fora do intervalo representável.","data":null}
```

2^21 cabe (200) e 2^43 ou mais estoura (400, com a mensagem do `Pow`), nunca 500, nas três rotas. O
`GET /api/indexes/{indexType}/accumulated` usa 100% do CDI e só estoura com cerca de 160 dias a 20%
ao dia, fora do que o smoke cobriu: está nos testes de Domain
(`CDI_acumulado_que_ultrapassa_o_limite_lanca_excecao_de_dominio`, `CDI_com_taxa_no_teto_e_11896_dias_uteis_estoura_...`).

### 409

Sem smoke, como combinado: coberto por `AssetConcurrencyTests` (Infrastructure, PostgreSQL real com
Testcontainers) e pelos testes de Application e Api listados abaixo.

## Critérios do ROADMAP

| Critério | Evidência | Resultado |
|---|---|---|
| Taxa acima do teto da RN-19 é rejeitada com 400 no cadastro e na alteração, nas fronteiras de cada indexador | Smoke acima: PreFixed e Ipca em 100, Cdi em 500, aceita no teto (201/200) e rejeita em teto + 0,000001 (400) no POST e no PUT, com a mensagem da RN-19. Testes: Domain `Taxa_no_teto_do_indexador_e_aceita_no_cadastro`, `Taxa_acima_do_teto_do_indexador_e_rejeitada_no_cadastro`, `Update_aceita_taxa_no_teto_do_indexador`, `Update_rejeita_taxa_acima_do_teto_do_indexador`; Application e Api `Taxa_no_teto_...` e `Taxa_acima_do_teto_...` | ATENDIDO |
| Nenhuma combinação de taxa e período no cálculo do CDI responde 500: o estouro vira 400 com mensagem de domínio | Smoke: `ref 2025-03-31` devolve 400 nas três rotas de projeção com "O fator de crescimento está fora do intervalo representável."; teste de Api `Estouro_de_CDI_devolve_status_esperado_nas_tres_rotas_de_projecao` (200 e 400); Domain casos A a F da spec (`Projecao_CDI_500_com_42_dias_uteis_cabe_...`/`..._43_dias_uteis_estoura_...`, `CDI_com_taxa_no_teto_e_11895/11896_dias_uteis_...`, `Projecao_prefixada_*`, `Projecao_IPCA_*`, `Consolidado_cuja_soma_*`); Application `Consolidado_devolve_400_...`, `Projecao_do_titulo_devolve_400_...` | ATENDIDO |
| O teste de concorrência da RN-06 contra PostgreSQL real não grava posição fora da vigência | `dotnet test tests/FixedIncome.Infrastructure.Tests --filter AssetConcurrencyTests`: 6 de 6 passaram, entre eles os cinco cenários determinísticos e `Disputas_paralelas_preservam_a_vigencia_em_vinte_rodadas` (invariante conferida a cada rodada); o fixture `tests/Shared/PostgreSqlFixture.cs` usa Testcontainers | ATENDIDO |
| A 31ª escrita do mesmo IP no mesmo minuto recebe 429; leituras não são limitadas | Smoke acima (31ª = 429, `Retry-After: 60`, 60 GETs e 60 `/health` com 200); Api `Trigesimo_primeiro_post_retorna_429_com_envelope_e_retry_after`, `Put_e_delete_compartilham_a_particao_com_post`, `Leitura_e_health_nao_sao_limitados`, `Limite_configurado_e_aplicado` | ATENDIDO |
| `docker compose config` mostra as portas ligadas só a `127.0.0.1` | `host_ip: 127.0.0.1` para as portas 8080 e 5432 | ATENDIDO |
| `.claude/settings.local.json` fora do git, a imagem sem `appsettings.Development.json` e o restore com `--locked-mode` verde | Imagem: `ls /app` sem o arquivo de desenvolvimento. Restore: `dotnet restore --locked-mode` e o passo do `Dockerfile` verdes; bundle com os mesmos argumentos do `release.yml` não muda o lock. `.gitignore` tem a regra (`git check-ignore --no-index` confirma), o arquivo continua no índice | ATENDIDO, com a parte `git rm --cached` pendente da ação do Matheus no commit (spec D-7) |
| `dotnet build` sem warning e `dotnet test` verde, com 975 testes ou mais | `0 Warning(s) 0 Error(s)`; 1040 testes, 0 falhas, 0 ignorados | ATENDIDO |
| Mutation score do Domain continua em 80% ou mais | `The final mutation score is 96.63 %`, saída 0 | ATENDIDO |

## Regras de negócio da fase e os testes que as cobrem

| Regra | Testes |
|---|---|
| RN-19, fronteira do teto por indexador no cadastro e na alteração | Domain `FixedIncomeAssetTests`: `Taxa_no_teto_do_indexador_e_aceita_no_cadastro`, `Taxa_acima_do_teto_do_indexador_e_rejeitada_no_cadastro`, `Update_aceita_taxa_no_teto_do_indexador`, `Update_rejeita_taxa_acima_do_teto_do_indexador` |
| RN-19, ordem e formato da mensagem (teto antes das casas decimais, `100` e não `100,0`) | `Taxa_acima_do_teto_e_com_mais_de_seis_casas_informa_primeiro_o_teto`, `Taxa_a_partir_de_1e12_e_rejeitada_pelo_teto_da_RN_19`, `Update_com_taxa_acima_do_teto_da_RN_19_e_rejeitado_sem_alterar_o_titulo`, `Update_com_taxa_no_teto_do_indexador_e_aceito` |
| RN-19, título gravado acima do teto segue legível e projetável, e recusa alteração que repete a taxa | `Titulo_materializado_acima_do_teto_continua_projetavel`, `Update_de_titulo_materializado_acima_do_teto_rejeita_a_mesma_taxa` |
| RN-19, 400 sem gravar no cadastro e na alteração | Application `Taxa_acima_do_teto_do_indexador_retorna_400_sem_gravar` (create e update), `Taxa_no_teto_do_indexador_cria_o_titulo_e_retorna_201`, `Taxa_no_teto_do_indexador_atualiza_e_retorna_200`; Api `ColumnLimitsTests` ajustado e smoke |
| Estouro do `CdiFactor` e de `Position.Project` vira `DomainException` com a mensagem do `Pow` | Domain casos A a E (nomes na seção de critérios); Api `Estouro_de_CDI_devolve_status_esperado_nas_tres_rotas_de_projecao` |
| Estouro das somas do consolidado vira 400 | Domain `Consolidado_cuja_soma_dos_brutos_e_decimal_maximo_e_aceito`, `Consolidado_cuja_soma_ultrapassa_decimal_maximo_lanca_excecao_de_dominio`; Application `Consolidado_devolve_400_quando_a_soma_das_posicoes_estoura`, `Projecao_do_titulo_devolve_400_quando_a_soma_dos_aportes_estoura` |
| RN-06 sob concorrência, 5 cenários determinísticos (PostgreSQL real) | `AssetConcurrencyTests`: `Aporte_gravado_antes_faz_com_que_alteracao_concorrente_seja_recusada`, `Alteracao_gravada_antes_recusa_aporte_lido_com_versao_anterior`, `Segundo_aporte_com_versao_antiga_e_recusado`, `Aporte_com_titulo_nao_rastreado_e_rejeitado`, `Remocao_de_titulo_lido_no_mesmo_contexto_funciona` |
| RN-06, disputa paralela com invariante | `Disputas_paralelas_preservam_a_vigencia_em_vinte_rodadas` |
| RN-06, 409 com a mensagem da spec | Application `Alteracao_concorrente_retorna_409_com_mensagem_exata`, `Remocao_concorrente_retorna_409_com_mensagem_exata`, `Disputa_de_concorrencia_retorna_409_com_mensagem_e_nao_altera_a_operacao`; o stub confere que o `asset` de `AddAsync` é o mesmo de `GetByIdAsync` |
| Limite de escritas, 31ª com 429, envelope e `Retry-After`; PUT e DELETE na mesma partição; leituras e `/health` livres; configuração por chave | Api `WriteRateLimitTests`: `Trigesimo_primeiro_post_retorna_429_com_envelope_e_retry_after`, `Put_e_delete_compartilham_a_particao_com_post`, `Leitura_e_health_nao_sao_limitados`, `Limite_configurado_e_aplicado` |
| Valor inválido de `RateLimiting:WritesPerMinute` impede a subida com exit code 1 | `Configuracao_invalida_impede_a_partida_com_exit_code_1` (teoria) |
| Forwarded headers só de rede confiável, `ForwardLimit = 1` | `Ips_encaminhados_de_clientes_diferentes_criam_particoes_diferentes`, `ForwardLimit_um_usa_o_primeiro_ip_depois_do_remoto_confiavel`, `Cabecalho_encaminhado_de_origem_nao_confiavel_e_ignorado` |
| Trava técnica da coluna `numeric(18,6)` (12 dígitos inteiros) | `FixedIncomeAssetRepositoryTests` (ida e volta de `999_999_999_999.123456` por SQL cru, `Titulo_faz_ida_e_volta_pelo_banco_...`) |
| Contrato só aditivo: 429 em toda escrita, 409 em PUT, DELETE e POST de aporte, nenhuma leitura com 429 | Api `Swagger_documenta_429_em_todas_as_escritas_e_409_nas_rotas_com_conflito_sem_alterar_leituras`, `SwaggerContractTests`. `grep` em `Controllers`: 429 em `AssetsController` (POST, PUT, DELETE) e `PositionsController` (POST) |

## Desvios aceitos e observações

- **O-1 (menor, documentação, não bloqueia):** `README.md` linha 1073 diz "975 testes", e agora são 1040. A
  atualização dos números do README e a marcação do ROADMAP ficam com o orquestrador.
- **O-2 (informativo):** `packages.lock.json` do `FixedIncome.Api` é copiado para `/app` na imagem (apareceu
  no `ls /app`). Não afeta a execução, só o conteúdo da imagem.
- **O-3 (informativo):** a porta 8080 do host estava ocupada por um `httpd.exe` que não é do projeto, então
  o smoke do Compose usou um override de porta fora do repositório. O `docker compose config` do repositório
  está certo.
- **O-4 (informativo):** como a spec prevê, o `e2e/compose.yml` do front não foi alterado daqui; o README
  registra o aviso (linha 545) e o limite padrão de 30 escritas por minuto afeta o front até esse ajuste.
- **O-5:** um mutante sobrevivente no código novo (`FixedIncomeAsset.cs` L114), equivalente, sem efeito no
  critério de 80%.

## Veredito

**APROVADA.** Os oito critérios da F14 têm evidência: build sem warning, 1040 testes verdes (linha de
base 975, nenhum projeto caiu, 0 ignorados), cobertura de Domain (97,6%) e Application (95,05%) acima de
80%, mutation score do Domain em 96,63%, teto da RN-19 aceito no limite e recusado acima nos três
indexadores no POST e no PUT, estouro do CDI como 400 nas três rotas de projeção, os testes de
concorrência da RN-06 verdes contra PostgreSQL real, 31ª escrita com 429 e leituras livres com o limite
padrão, portas só em `127.0.0.1`, imagem sem `appsettings.Development.json`, restore e `docker build` com
`--locked-mode` verdes, bundle sem alterar o lock, e `terraform validate` e `terraform test` (58 de 58)
verdes. Pendente só da ação do Matheus no commit: `git rm --cached .claude/settings.local.json`, que
a spec (D-7) não trata como motivo de reprovação.
