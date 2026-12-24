# Validação da F17 — Correções da auditoria de segurança

Verificação independente da F17, feita em 23/12/2026. Cada afirmação vem de comando rodado ou arquivo
lido nesta verificação. Nenhum código foi alterado, nada foi commitado nem adicionado ao índice. O único
arquivo criado no repositório é este.

**Veredito: APROVADA.** Os 16 critérios da seção F17 do `ROADMAP.md` têm evidência. O que ficou fora do
alcance local está em "Não verificado". Depois do QA o código mudou (bug B1 do `QA-F17.md`): o que a mudança
afeta foi refeito e está em "Depois do QA". Os números abaixo são os dessa rodada; os finais, com os quatro
ajustes feitos depois do commit da fase, estão em "Ajustes na importação e no log".

- Data: 2026-12-23
- Commit-base: `3b1820e` (branch `f17-seguranca`, igual à `main`). A árvore tinha alterações não commitadas,
  esperado porque a fase não foi commitada: **77 entradas** em `git status --porcelain` antes deste arquivo.
  Na revalidação depois do QA eram 83 entradas, contando este arquivo e os relatórios do QA.
  `git diff --cached --name-only` vazio nas duas vezes.
- Fontes: seção F17 de `docs/ROADMAP.md`, `docs/SPEC-F17-EXECUCAO.md` (aprovada), `docs/ESPECIFICACAO.md`
  (RN-21, RN-22 e decisões técnicas) e `CLAUDE.md`.
- Ambiente: Windows 11, Docker Desktop. Todos os bancos e contêineres usados eram de teste.

## Baseline e execução

| Verificação | Comando | Resultado |
|---|---|---|
| Build | `dotnet build --no-incremental` | `0 Warning(s)  0 Error(s)` |
| Testes | os cinco projetos, `dotnet test <projeto> --no-build`, em paralelo | **1820**, 0 falhas, 0 ignorados |
| Skip | busca por `Skip =` e `Skip:` em `tests/` | 1 ocorrência, num comentário de `tests/Shared/PostgreSqlFixture.cs` |

| Projeto | Antes | Depois | Diferença |
|---|---|---|---|
| Domain | 813 | 833 | +20 |
| Application | 229 | 263 | +34 |
| Infrastructure | 193 | 228 | +35 |
| Api | 434 | 488 | +54 |
| Architecture | 8 | 8 | 0 |
| **Total** | **1677** | **1820** | **+143** |

Nenhum projeto caiu. Linhas removidas dos testes existentes (`git diff -U0 -- tests`): assinaturas de dublês
(token de cancelamento e `CountAsync`), montagem com cotação fora da faixa agora feita sem o construtor
público, série gravada completa antes da importação, o teste de leitura sem limite dividido em dois, o teste
do Swagger e a montagem do processo real. Nenhum valor esperado de cálculo mudou. São as mudanças previstas
na tabela "Testes existentes que mudam" da spec.

## Cobertura

`dotnet test --collect:"XPlat Code Coverage" --settings coverlet.runsettings`, lendo o `<package>` da própria
camada em cada `coverage.cobertura.xml`. Architecture rodou sem cobertura, como no `ci.yml`.

| Camada (projeto de teste) | Testes | Linha | Ramo |
|---|---|---|---|
| Domain | 833 | **98,63%** | **100%** |
| Application | 263 | **96,03%** | **97,33%** |
| Infrastructure | 228 | **97,35%** | **97,56%** |
| Api | 488 | **99,56%** | **97,10%** |

Meta (Domain e Application acima de 80%): atendida.

## Mutation testing do Domain

`dotnet tool restore` e `dotnet stryker` em `tests/FixedIncome.Domain.Tests`, sem outra carga junto:
`The final mutation score is 96.28 %`, saída 0 (584 mortos, 11 timeout, 23 sobreviventes; 138 ignorados e 115
com erro de compilação não contam). Na F16 eram 96,22%. O `Domain` não mudou depois do QA, e o score
continua valendo. Nenhum sobrevivente está em linha alterada pela F17
(`IndexRate.cs` e `MarketData.cs`). O `StrykerOutput` desta execução foi apagado.

## Imagens usadas nas comparações

As imagens da `main` e da fase foram reconstruídas nesta verificação (`docker build`, com todas as camadas
de compilação em cache) e o resumo SHA-256 das DLLs e do `appsettings.json` de cada uma é igual ao da imagem
em uso nas comparações. A da fase correspondia, portanto, ao código da árvore antes do QA. A imagem posterior
à correção foi conferida do mesmo jeito (ver "Depois do QA").

## Critérios do ROADMAP

| Critério | Evidência | Resultado |
|---|---|---|
| Nenhum valor calculado muda: testes de cálculo sem alteração de esperado e comparação com a imagem da `main` sem diferença | Testes: ver "Baseline e execução". Comparação sobre o mesmo banco (72 investimentos nos 3 indexadores e 4 tipos, 168 depósitos, séries reais de 2020 a 2026): roteiro da fase, `urls 2677 diferencas 0`; roteiro ampliado nesta verificação (40 datas, com fim de semana, feriado, vencimento, fora do calendário e inválidas, rotas por id, ids inexistentes, 13 períodos de indexador), `urls 9836 com valor liquido 7429 429 0 diferencas 0`, comparando status, corpo e tipo de conteúdo | Atendido |
| `Position.Project` em CDI até 2050 pelo menos 10 vezes mais rápido, mediana de 5 rodadas | Programa descartável contra o `Domain` de cada lado, depósito de 02/01/2020 com referência 30/12/2050, `main` e fase alternadas: `mediana main 24.9457 fase 1.6977 razao 14.7` (ms). Bruto 41677.00 e líquido 35575.45 iguais nos dois | Atendido |
| Leitura acima do limite recebe 429 no envelope, com texto próprio; `/health` nunca é limitado | Contêiner da fase com os limites padrão: depois de exatamente 1200 leituras atendidas no minuto, `429` `"Foram muitas consultas em pouco tempo. Espere um minuto e tente de novo."`, `fields: []`, `Retry-After: 60`. Com o limite esgotado, `/health` 300 de 300 em 200, e a escrita ainda é atendida (400 de validação, sem 429) | Atendido |
| Oito Detalhes abertos ao mesmo tempo, 17 leituras cada, mesmo IP, sem 429 | 136 leituras simultâneas, limites padrão: `{"200":136}`. Numa rajada de 220, 136 atendidas e 84 recusadas, o que confirma 8 em execução mais 128 na fila | Atendido |
| Depósito acima do teto recebe 400, e a carteira acima dele continua legível | `Portfolio__MaxPositions=170` com 168 depósitos: dois 201 e depois 400 `"Sua carteira chegou ao limite de 170 depósitos e não aceita novos."`. Com teto 10 e 170 depósitos: 400 no registro; lista, resumo (padrão e 2050) e projeções em 200. Investimento inexistente continua 404 e valor inválido continua com a mensagem de validação. Teto padrão: 1000 depósitos gravados, o seguinte dá 400 com "1.000" | Atendido |
| Corpo acima do limite dá 413 no envelope; no limite exato, com `Content-Length`, é aceito; em pedaços o limite conta a marcação | Contêiner da fase: 16.384 bytes dá 201; 16.385 e 2.000.000 dão 413 `"Os dados enviados são grandes demais."`, também em `PUT` e em `/api/positions`. Num pedaço só: 16.370 dá 201 e 16.384 dá 413 | Atendido |
| `Host` fora da lista dá 400; os quatro nomes funcionam sem configuração; lista vazia impede a partida; a tarefa da AWS responde ao health check | Sem configuração: `localhost`, `127.0.0.1`, `[::1]` e `api`, com e sem porta, dão 200; outros nomes e IPs dão 400 com 0 byte, e o motivo aparece no log em `Information`. `AllowedHosts` vazio, `;` e ` ; ` dão exit 1 com a mensagem. Com `AllowedHosts=*`, `/health` com IP no `Host` dá 200. `terraform test` confere a variável na tarefa | Atendido (AWS: só em teste, ver "Não verificado") |
| Ponta a ponta do front, numa cópia e sem mudar nada, passa com a imagem da fase | Cópia do front com o índice do git idêntico ao original e árvore limpa, app recompilado. `npm run e2e:api` com a imagem da fase: `163 passed`, conferido que a API da stack era a imagem da fase. `npm run smoke` com a imagem do front construída da cópia: `20 passed`, `13 passed`, `3 passed` e a API recriada reencontrada (passa pelo Nginx, que chama `api:8080`) | Atendido |
| Pedido cancelado no meio do resumo interrompe a projeção e não é registrado como erro | Contêiner com 0,25 vCPU e 1000 depósitos em CDI: o cliente desiste em 2 s; o log mostra `Pedido cancelado pelo cliente.` em `Information` e `Request finished ... 499 ... 2154.8577ms`, contra cerca de 9,2 s do mesmo resumo completo. Nenhuma linha `fail` ou `crit` | Atendido |
| Lacuna de CDI e de IPCA preenchida na importação seguinte, pedindo só o que falta; mais de cinco, um pedido só; série completa sem pedido extra | Contêiner da fase contra um SGS falso, com pedidos registrados. Lacunas de 3 dias, 1 dia e 1 mês: além da busca incremental, `serie 12 03/06/2024 a 05/06/2024`, `08/04/2025 a 09/04/2025` (um dia, desde a véspera) e `serie 433 31/07/2024 a 01/08/2024`; o resumo do banco volta a ser idêntico ao original. Segunda execução: só os dois pedidos incrementais. Seis lacunas: um pedido `01/04/2025 a 15/04/2025`, as 6 datas gravadas e as já existentes intactas, mesmo com a fonte devolvendo outro valor para elas | Atendido |
| Os limites do D2 aceitam os extremos das séries e recusam o primeiro valor fora | `IndexRateTests.Cotacao_dentro_da_faixa_plausivel_e_aceita` (0.007469, 3.970667, 5, -10, -0.68, 0, 82.39, 100) e `Cotacao_fora_da_faixa_plausivel_e_rejeitada` (-0.000001, 5.000001, -10.000001, 100.000001), com as mensagens | Atendido |
| Resposta do SGS acima do limite falha sem ser lida até o fim; log sem caractere de controle vindo dela | `SgsNonJsonResponseHandlerTests` (1 MB aceito, um byte acima recusado, parada no primeiro bloco, uma tentativa) e `SgsIndexRateProviderTests` (erro, data e valor sem caractere de controle). No contêiner, contra o SGS falso: resposta muito acima do limite interrompida depois de cerca de 3 MB de 200 MB, `InvalidDataException`, um pedido só; corpo não JSON com caracteres de controle entra no log com eles trocados por espaço (0 caracteres de controle no log) | Atendido |
| `docs/EXECUCAO.md` sem comando que publique a API para a rede, nem no Linux | Os dois `docker run` usam `-p 127.0.0.1:8080:8080`; a variante do Linux acrescenta `ASPNETCORE_URLS=http://127.0.0.1:8080`. No contêiner com essa variável, a porta 8080 escuta só em `127.0.0.1` (`/proc/net/tcp`). O `docker-compose.yml` também publica só no loopback | Atendido |
| Só aditivo no contrato | `swagger.json` das duas imagens, em Development: a única diferença são 9 respostas `429` adicionadas, uma por leitura; as 13 operações passam a ter 429; nada removido nem alterado. `SwaggerContractTests` verde | Atendido |
| `dotnet build` sem warning e `dotnet test` verde, com 1677 testes ou mais | 0 warnings; 1820 verdes | Atendido |
| Mutation score do Domain em 80% ou mais | 96,28% | Atendido |

## Outras verificações da spec

| Item | Evidência |
|---|---|
| Terraform | Em cópia de `infra/aws`: `init -backend=false`, `fmt -check -recursive`, `validate` e `test` (`58 passed, 0 failed`). Controle: sem a variável `AllowedHosts` na tarefa, o teste falha com a mensagem da asserção. Nada foi chamado na AWS |
| Documentação da nuvem | `infra/aws/tests/readme/rodar.sh`: `21 casos ok` |
| Migration bundle | Gerado com o mesmo comando do `release.yml` e montado pelo `Dockerfile.migrator`, numa pasta só com o `efbundle`: exit 0, as 4 migrations aplicadas num banco vazio e nenhuma menção a `AllowedHosts` na saída |
| Sem migration nova | Nada em `Migrations/` no `git status`; `dotnet ef migrations has-pending-model-changes`: `No changes have been made to the model` |
| Valores de configuração inválidos | `RateLimiting__ReadsPerMinute` 0 e `abc`, `Portfolio__MaxPositions` -1 e 1.5: exit 1 com a chave na mensagem |
| Pacotes | Nenhum `.csproj` nem `packages.lock.json` alterado |
| Resumo com o teto cheio (informativo) | 1000 depósitos em CDI, contêiner com 0,25 vCPU e 512 MB: data padrão cerca de 1,9 s; 30/12/2050 cerca de 9,2 a 9,6 s (12,4 s na primeira); cerca de 85 MB de memória, sem reinício |

## Regras novas e os testes que as cobrem

| Regra | Testes |
|---|---|
| RN-22, teto de depósitos | `CreatePositionUseCaseTests.Deposito_com_a_carteira_um_abaixo_do_teto_e_aceito`, `..._no_teto_ou_acima_dele_e_recusado`, `Recusa_pelo_teto_fala_em_depositos_sem_apontar_campo_...`, `Deposito_invalido_...`, `..._inexistente_..._404`; `DepositCapTests` (carteira acima do teto legível, padrão 1000); `PositionRepositoryTests.Contagem_de_aportes_*` |
| Faixa plausível de cotação | `IndexRateTests.Cotacao_dentro_*` e `Cotacao_fora_*`; `IndexRatesImportIntegrationTests.Cotacao_fora_da_faixa_na_resposta_do_sgs_falha_a_serie_...`; `IndexRateRepositoryTests.Cotacao_fora_da_faixa_gravada_direto_no_banco_continua_legivel` |
| Limite de leituras | `ReadRateLimitTests` (429 com texto, `/health`, IPs separados, 136 e a 137ª, leitura na fila contada uma vez, padrão 1200, desistência na fila); `WriteRateLimitTests.Leitura_nao_gasta_o_limite_de_escritas` |
| Limite do corpo | `RejectedBodyKestrelTests` (16.384 e 16.385 declarados, 16.370 e 16.384 num pedaço); `ColumnLimitsTests.Maior_cadastro_valido_todo_em_escapes_unicode_...` |
| Hosts permitidos e exceção da RN-21 (400 sem corpo) | `HostFilteringTests`, `AllowedHostsStartupTests` |
| Lacunas na importação | `ImportIndexRatesUseCaseTests` (períodos, cinco e seis, não sobrescrever, falha parcial, cancelamento, IPCA sem feriado); `IndexRatesImportIntegrationTests.Lacuna_preenchida_*` e `Preenchimento_nao_muda_*` |
| Resposta do SGS até 1 MB e texto limpo no log | `SgsNonJsonResponseHandlerTests`, `SgsIndexRateProviderTests` |
| Cancelamento de pedido abandonado | `PositionProjectorTests.Token_cancelado_depois_do_primeiro_aporte_...`, `RequestCancellationTests` (com `Projecao_abandonada_enquanto_abre_a_conexao_nao_registra_erro_no_log`, nas três rotas) |
| Falha de banco de verdade continua como erro no log | `RequestCancellationTests.Banco_inalcancavel_responde_500_e_vai_ao_log_como_erro_com_a_excecao`; `IndexRatesImportIntegrationTests.Banco_inalcancavel_durante_a_importacao_registra_erro_com_a_excecao_nas_duas_series` |
| Última cotação guardada (M1) | `MarketDataTests.Ultima_cotacao_*`, `PositionLastRateProjectionTests` |

## Depois do QA

O bug B1 (média, da fase): uma projeção abandonada enquanto a API abria a conexão com o banco deixava no log um
erro de banco que não houve. A correção é um `ConfigureWarnings` no `AddDbContext`
(`Infrastructure/DependencyInjection.cs`), que registra o evento de erro de conexão do EF Core em
`Information`, com 5 testes novos. Nenhum outro arquivo de `src/` mudou.

| Verificação refeita | Resultado |
|---|---|
| `dotnet build --no-incremental` e testes com cobertura | 0 warnings; **1820** verdes (833, 263, 228, 488 e 8), 0 ignorados |
| Imagem da fase | `6770b9be2832`, com as DLLs iguais às de um `docker build` feito agora da árvore; é a mesma do contêiner de comparação |
| Reproduções do B1, imagem anterior (controle) | Banco pausado: 1 `fail` em cada uma das três rotas. Primeiro pedido abandonado com 0,25 vCPU (0,2, 0,5 e 1 s): 3 das 9 tentativas com `fail` |
| Reproduções do B1, imagem nova | **0 `fail` e 0 `crit`** nas 9 tentativas e nas três rotas com o banco pausado. O evento do EF apareceu em `Information` em 8 das 12 (3 das 3 com o banco pausado) |
| Banco parado de verdade | As três projeções e a lista respondem 500 no envelope e o log tem entradas `fail` com a exceção do Npgsql. A importação com o banco fora registra `fail` nas duas séries |
| Cenário A03 do `QA-F17-ROTEIRO.md` (0,25 vCPU, 200 depósitos, 3 rodadas de 30 desistências) | Duas execuções: 0 `fail`, 42 e 44 cancelamentos, nenhuma consulta ativa no banco, depósito abandonado gravado uma vez, sem reinício |
| Comparação de valores, uma rodada | `urls 2677 diferencas 0` |
| Migration bundle em pasta vazia, banco descartável | exit 0, 4 migrations, nenhuma menção a `AllowedHosts`. Com o banco inalcançável, exit 1 com a exceção na saída |
| `npm run smoke` do front, numa cópia | `20 passed`, `13 passed`, `3 passed` e a API recriada reencontrada, com a imagem nova |

**Tempos do A03.** A expectativa do roteiro é o resumo, depois de cada rodada, levar até o dobro do tempo dele
sozinho. Na primeira execução a terceira rodada passou disso (6,6 s contra 5,6 s); na segunda, as três ficaram
dentro (sozinho 3,0 s; depois 3,6, 5,4 e 4,7 s), com uma resposta da lista em 7,2 s. A imagem anterior à
correção, na mesma máquina, mostrou a mesma oscilação (sozinho 3,1 s; depois 3,4, 4,5 e 5,3 s): é variação do
contêiner limitado a 0,25 vCPU, e não efeito da correção.

**Não repetido.** `npm run e2e:api`, o roteiro ampliado de comparação, Terraform, limites, hosts e importação
contra o SGS falso: a mudança só altera o nível de um registro de log, e o `smoke` já exercita a imagem nova
pelo Nginx. Os documentos alterados no QA (`API.md`, `ESPECIFICACAO.md`, `EXECUCAO.md` e `ROADMAP.md`) não
acrescentam comando que publique a API para a rede.

## Ajustes na importação e no log

Feitos em 23/12/2026, depois do commit da fase (`579c271`), a pedido do Matheus. Esta seção foi escrita por quem
fez os ajustes, e não pelo verificador independente.

| Ajuste | Teste, visto falhando antes |
|---|---|
| Resposta `[null]` do SGS falha a série com mensagem clara, no lugar da `NullReferenceException` | `SgsIndexRateProviderTests.Cotacao_nula_na_resposta_falha_dizendo_a_serie_e_o_periodo` (2 casos) |
| O log da cotação recusada pela faixa diz a série, a data e o valor | `IndexRateTests.Recusa_pela_faixa_leva_a_serie_a_data_e_o_valor_ao_log_em_qualquer_cultura` (3 casos) e `IndexRatesImportIntegrationTests.Valor_fora_da_faixa_registra_a_serie_a_data_e_o_valor_recusados_no_log` |
| O-1: a leitura das datas já gravadas recebe o token de cancelamento | `ImportIndexRatesUseCaseTests.Cancelamento_na_leitura_das_cotacoes_ja_gravadas_sobe_sem_virar_falha` |
| Acentuação de um comentário em `GetPortfolioSummaryUseCase` e em `GetAssetProjectionUseCase` | Não se aplica: só texto |

| Verificação | Resultado |
|---|---|
| `dotnet build` | 0 warnings, 0 erros |
| Suíte completa | **1827** verdes: Domain 836, Application 264, Infrastructure 231, Api 488 e Architecture 8 |
| Cobertura, linha e ramo | Domain 98,63% e 100%; Application 96,04% e 97,33%; Infrastructure 97,36% e 97,61%; Api 99,56% e 97,10% |
| Mutation score do Domain | **96,28%** (582 mortos, 13 timeout, 23 sobreviventes), nenhum sobrevivente em linha alterada |

Nenhum valor calculado muda: nenhum cálculo foi tocado. A comparação com a `main`, os contêineres e o front não
foram repetidos.

## Observações (não bloqueiam)

- **O-1 (baixa).** Em `ImportIndexRatesUseCase.FillGapsAsync`, a leitura das datas já gravadas não recebe o
  token de cancelamento, embora o repositório o aceite. É uma consulta curta, na importação em segundo plano.
  Corrigida depois ("Ajustes na importação e no log").
- **O-2 (informativa).** Com 1000 depósitos e 0,25 vCPU, o resumo em 2050 fica abaixo dos 15 s do front para
  um pedido sozinho, com pouca folga. Está previsto na spec (conta do teto).

## Não verificado

- **GitHub Actions.** Quando a validação foi feita, a fase não tinha sido commitada nem enviada.
- **AWS de verdade.** O health check do ALB foi conferido só por `terraform test` e por um contêiner local
  com `AllowedHosts=*` e IP no `Host`.
- **SGS de verdade.** A importação de ponta a ponta usou um servidor falso.
- **Linux com `--network host`.** Conferido o endereço de escuta dentro de um contêiner, e não num host Linux.
- **`npm run e2e:rnf05`** do front não foi rodado: fica fora do CI dele e do critério.
