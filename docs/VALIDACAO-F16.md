# Validação da F16 — Mensagens de erro para a pessoa

Verificação independente da F16, feita em 22/12/2026. Cada afirmação vem de comando rodado ou arquivo
lido nesta verificação. Nenhum código do repositório foi alterado, nada foi commitado nem adicionado
ao índice. O único arquivo criado no repositório é este.

**Veredito: APROVADA.** Vale a seção "Revalidação depois das correções do QA (22/12/2026)", no fim
deste arquivo. O texto entre este parágrafo e ela é a validação anterior (commit `27eecda`, antes das
correções), mantida como registro: contagens, cobertura, Stryker e a comparação de status dela foram
superados.

- Data: 2026-12-22
- Commit-base: `4a78c19` (branch `f16-mensagens-de-erro`). A árvore tinha alterações não commitadas,
  esperado porque a fase não foi commitada: **88 entradas** em `git status --short` antes deste arquivo.
  `git diff --cached --name-only` vazio.
- Fontes: seção F16 de `docs/ROADMAP.md` (10 critérios), `docs/SPEC-F16-EXECUCAO.md` (aprovada), RN-21 e
  linha "Endereço do SGS" de `docs/ESPECIFICACAO.md`, `CLAUDE.md`.
- Ambiente: Windows 11, .NET SDK 8.0.428, Docker em execução.

## Baseline e execução

| Verificação | Comando | Resultado |
|---|---|---|
| Build | `dotnet build --no-incremental` | `0 Warning(s)  0 Error(s)` |
| Testes | os cinco projetos, `dotnet test <projeto> --no-build`, em paralelo | **1391**, 0 falhas, 0 ignorados |
| Skip | `grep -rnE "Skip\s*=\|Skip:" tests --include=*.cs` | 1 ocorrência, comentário em `tests/Shared/PostgreSqlFixture.cs:35` |

| Projeto | Antes | Depois | Diferença |
|---|---|---|---|
| Domain | 600 | 662 | +62 |
| Application | 221 | 222 | +1 |
| Infrastructure | 180 | 180 | 0 |
| Api | 126 | 319 | +193 |
| Architecture | 8 | 8 | 0 |
| **Total** | **1135** | **1391** | **+256** |

A contagem é a mesma que a implementação relatou. Nenhum projeto caiu.

Testes existentes alterados (`git diff HEAD -U0 -- tests | grep "^-[^-]"`): as linhas removidas são
asserções de texto de mensagem (e, nos 404 e na cotação ausente, o id e a chave de configuração, que
passaram para `LogDetail`), a assinatura de `EnsureCovers` e de `TryGetProjectedIpca`, e a criação do
cliente no `ApiTestBase` (agora com o verificador de mensagens). Todas previstas na tabela "Testes
existentes que mudam" da spec.

## Cobertura

`dotnet test --collect:"XPlat Code Coverage" --settings coverlet.runsettings`, lendo o `<package>` da
própria camada em cada `coverage.cobertura.xml`. Architecture rodou sem cobertura, como no `ci.yml`.

| Camada (projeto de teste) | Testes | Linha | Ramo |
|---|---|---|---|
| Domain | 662 | **98,27%** | **100%** |
| Application | 222 | **95,54%** | **98,24%** |
| Infrastructure | 180 | **99,12%** | **98,48%** |
| Api | 319 | **99,43%** | **95,55%** |

Meta (Domain e Application acima de 80%): atendida.

## Mutation testing do Domain

`dotnet tool restore` e `dotnet stryker` em `tests/FixedIncome.Domain.Tests`, sem testes rodando junto:
`The final mutation score is 95.47 %`, saída 0 (516 mortos, 11 timeout, 25 sobreviventes; 132
ignorados e 111 com erro de compilação não contam). Na F15 eram 94,48%.

Sobreviventes em linhas tocadas pela F16 (diff contra o `HEAD`):

| Local | Mutação | Classificação |
|---|---|---|
| `Entities/Position.cs:46` | segunda metade do texto da A16 vira `""` | O texto inteiro é fixado na Api (`Deposito_fora_da_vida_do_investimento_cita_a_emissao_e_o_vencimento`); só o teste de Domain usa `Contains` do começo |
| `ValueObjects/IndexAccumulation.cs:49` | `from < effectiveTo` → `<=` (guarda de `EnsureCdiSeriesStarted`) | Praticamente equivalente: só difere com `from` igual ao corte e anterior a 2020 |
| `ValueObjects/IndexAccumulation.cs:323` | `from < calendar.CoverageStart` → `<=` | **Lacuna de fronteira (O-1)** |
| `ValueObjects/IndexAccumulation.cs:347` | `from < IndexRate.SeriesStart` → `<=` | **Lacuna de fronteira (O-1)** |

Os outros 21 sobreviventes estão em linhas não alteradas (guardas de nulo e comparações equivalentes já
registradas na F14 e na F15). O `StrykerOutput` criado nesta verificação foi apagado.

## Observações (não bloqueiam)

- **O-1 (baixa).** Nenhum teste cobre `from` = 01/01/2020 no caminho "sem cotação publicada no período"
  (C10, C11, C12). Apliquei os dois mutantes (`<=`) numa cópia do código fora do repositório: os 222
  testes de Application passaram e, na Api, as únicas 2 falhas foram da mensagem antiga que injetei
  junto (ver critério 2). O comportamento real está certo: no smoke, `from=2020-01-01` deu "Não há
  cotação do CDI em 01/01/2020." e, com o banco vazio, "Ainda não temos cotações do CDI..." e "Ainda não
  temos a inflação (IPCA)...", nunca "a partir de janeiro de 2020". Sugestão: um caso com `from` =
  2020-01-01 em `Periodo_sem_cotacao_de_cdi_...` e em `Banco_sem_cotacao_do_indexador_...`.
- **O-2 (informativa, anterior à fase).** No corpo JSON com dois valores de tipo errado (`rate: "abc"` e
  `issueDate: "zzz"`), só o primeiro é apontado, porque o desserializador para nele. Dois campos
  ausentes ou dois parâmetros de query saem juntos.

## Smoke contra a API em execução

`fixedincome-api` (porta 8080) e `fixedincome-db` já estavam rodando e não são meus: não usei o Compose
nem toquei neles. Subi `f16verif-db` (`postgres:16`, porta 55432), apliquei as 4 migrations, semeei CDI
(240 dias úteis de 2026, sem 10/03/2026) e IPCA (01/2025 a 10/2026, sem 04/2026) e subi a API da árvore
(porta 5124) e, para comparar, a API do `HEAD` extraída com `git archive` para fora do repositório
(porta 5200), com dados iguais. No fim parei só os meus processos e o meu contêiner.

**128 pedidos iguais nas duas versões: 0 diferenças de status e 0 diferenças em `data`** (ids
normalizados). Todas as respostas no envelope `statusCode, success, message, data, fields`; sucesso com
`message: null` e `fields: []`.

Trechos (status novo/HEAD, mensagem, `fields`):

```
A2   400/400 "Informe um banco ou emissor com até 120 caracteres." ["issuer"]
A3   400/400 "A taxa precisa ser maior que zero." ["rate"]
A8   400/400 "O vencimento precisa ser depois da emissão." ["maturityDate"]
A9   400/400 "Este investimento tem depósitos, então a emissão e o vencimento não podem mudar." ["issueDate","maturityDate"]
A17  400/400 "A data do depósito precisa estar entre 01/01/2020 e 31/12/2050." ["applicationDate"]
A18  404/404 (GET, PUT, DELETE, projection) "Não encontramos este investimento." []
     404/404 (POST /api/positions)          "Não encontramos este investimento." ["assetId"]
B10  404/404 "Não encontramos este depósito." []
D4   404/404 "Não encontramos o que você procura." []
C4   400/400 "No CDI, a data final precisa ser depois da data inicial." ["from","to"]
C5   400/400 "O período pode ter no máximo 10 anos. Começando em 01/01/2016, a data final vai até 01/01/2026." ["from","to"]
C11  400/400 "Ainda não temos a inflação (IPCA) de janeiro de 2027. Escolha outro período." ["from","to"]
     400/400 "Ainda não temos a inflação (IPCA) entre 01/01/2027 e 15/02/2027. Escolha outro período." ["from","to"]
C6   400/400 "Só temos o CDI a partir de janeiro de 2020." ["from"]
C7   400/400 "Só temos a inflação (IPCA) a partir de janeiro de 2020." ["from"]
sem from/to  400/400 "Informe a data inicial. Informe a data final." ["from","to"]
corpo "{ not json", vazio e "[]"  400/400 "Não conseguimos ler os dados enviados. Confira e tente de novo." []
D5   405/405 "Esta operação não está disponível." []
D6   415/415 "Não reconhecemos o formato dos dados enviados." []
B1 no resumo 400/400 "Não foi possível calcular o investimento \"CDI Longo\". Não temos a cotação do CDI de 10/03/2026. Escolha uma data até esse dia." []
B2   400/400 "Não temos a inflação (IPCA) de abril de 2026. Escolha uma data até 01/04/2026." []
```

A data sugerida pela B2 é mesmo o limite: `referenceDate=2026-04-01` deu 200 e `2026-04-02`, 400.
Fronteira do calendário: `referenceDate=2051-01-01` 200, `2051-01-02` 400.

429 (limite padrão, outra instância): 30 respostas 400 e depois
`429 "Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo." fields []`.

**Log e resposta.** 47 linhas `Resposta {status}: {detalhe}` no log, nenhuma linha `fail:`. Exemplos:
`Resposta 400: Data de aporte 2019-06-03 fora do período coberto pelo calendário (...)`,
`Resposta 400: Depósito 12c362d3-...: Cotação de CDI ausente para 2026-03-10. A importação de cotações
pode estar desligada (IndexRatesImport:Enabled) ...`, `Resposta 404: Título com id 1111...`. Nenhum
desses textos apareceu nas respostas. Os acentos saem trocados no console redirecionado do Windows.

**`Sgs:BaseUrl`** (o Banco Central não foi consultado):

| Caso | Resultado |
|---|---|
| Ausente, importação ligada, `HTTPS_PROXY` apontando para um servidor local que recusa | 8 `CONNECT api.bcb.gov.br:443` no servidor local; log com `GET https://api.bcb.gov.br/dados/serie/...` |
| `http://usuario:segredo-123@127.0.0.1:5300/sgs?x=1`, importação ligada | O servidor local recebeu `/sgs/dados/serie/bcdata.sgs.12/dados?...` e `.433`, sem `Authorization`; "Importação de cotações concluída: 2 de CDI, 0 de CDI descartadas e 1 de IPCA"; linhas gravadas; `segredo-123` 0 vezes no log |
| vazio, `abc`, `ftp://x`, `/caminho`, `file:///c:/x`, `ftp://usuario:segredo-123@sgs.invalid` | exit 1, só a linha "Configuração inválida para Sgs:BaseUrl: informe uma URL absoluta http ou https.", sem repetir o valor |

## Contrato (Swagger)

`swagger.json` da árvore contra o do `HEAD`: `paths` idênticos (9 rotas); 28 schemas nos dois; 11
envelopes ganharam só `fields` (`array` de `string`, `nullable`, `readOnly`); nenhum outro schema
alterado ou removido; nenhum envelope sem `fields`; `LogDetail` não aparece.

## Comparação com o HEAD

- `git diff HEAD --name-only` sobre `*.csproj`, `packages.lock.json`, `Directory.*`, `global.json`,
  `.github`, `docker-compose.yml`, `Dockerfile` e `.config`: **vazio**. Nenhum pacote novo.
- Diff de `src` lido por inteiro: mudam textos, `Detail`, `Fields`, `IsMissingRate`, o filtro de log, a
  mudança de lugar da fábrica de model binding, `IndexRate.SeriesStart` (antes `FirstImportDate`) e
  `Sgs:BaseUrl`. Nenhuma fábrica de status trocada, nenhuma fórmula alterada. Os 128 pedidos acima
  confirmam status e valores.
- Mudanças de comportamento além do texto, ambas na spec: o `PositionProjector` agora prefixa o nome do
  investimento em qualquer `DomainException` de cálculo (D-6) e a dica da importação vale também para o
  IPCA, só no log (D-1).

## Critérios do ROADMAP

| Critério | Evidência | Resultado |
|---|---|---|
| Toda mensagem do inventário tem um teste com o texto exato e os `fields` | Cruzei os textos das tabelas A a E com os testes (script de busca) e li as asserções: `AssetAndDepositMessagesTests` (A1 a A19), `ProjectionAndIndexMessagesTests` de Domain (`AssertError` compara texto, detalhe e `fields`) e de Api, testes de Application para B4, B6 e B11, `FrameworkAndBindingMessagesTests` (D1 a D8; a D7 não tem rota e é testada na função). Verdes nos 1391 | ATENDIDO |
| Um teste falha com identificador em inglês, GUID, chave de configuração ou data em ISO, e foi visto falhando com mensagem antiga | `ErrorMessageRules` ligado aos clientes do `ApiTestBase`; `Mensagem_antiga_do_inventario_e_acusada` (lista fechada). Vi falhar: numa cópia fora do repositório troquei a A3 por "Rate deve ser maior que zero." e a Api deu 2 falhas com `Mensagem técnica em POST .../api/assets: "Rate deve ser maior que zero." (nome do contrato: Rate)` | ATENDIDO |
| RN-06 com `issueDate` e `maturityDate`; erro sem campo e sucesso com lista vazia | Smoke A9, A12, B10 e sucessos; `Alterar_datas_de_investimento_com_depositos_aponta_emissao_e_vencimento`, `Sucesso_criacao_e_erro_sem_campo_devolvem_fields_vazia_no_json` | ATENDIDO |
| Período antes de 2020 diz a partir de quando há cotação, em CDI e IPCA | Smoke C6 e C7 em `/accumulated` e `/monthly`; `Cdi_antes_do_inicio_da_serie_cita_o_mes_inicial`, `Ipca_antes_do_inicio_da_serie_cita_o_mes_inicial` (ressalva de fronteira em O-1) | ATENDIDO |
| O detalhe que saiu da mensagem aparece no log | 47 linhas no log do smoke; `Resposta_com_detalhe_o_registra_em_information_e_nao_o_envia_no_json`, `Excecao_que_escapa_sai_com_fields_pelo_middleware_e_o_log_mostra_o_detalhe` | ATENDIDO |
| Status iguais aos de antes em todos os casos do inventário | 128 pedidos contra o `HEAD`, 0 diferenças. Os casos que o HTTP não alcança aqui (A19, B3, B8, B9, B11, D7) não tiveram a fábrica de status alterada no diff, e os testes de status existentes passam | ATENDIDO |
| Sem `Sgs:BaseUrl` usa o Banco Central; com ela, lê do configurado; inválido impede a subida com mensagem clara | Tabela de `Sgs:BaseUrl` acima; `SgsBaseUrlTests`, `SgsBaseUrlStartupTests` | ATENDIDO |
| Só aditivo no contrato | Seção Swagger; `Swagger_descreve_todo_envelope_com_os_cinco_campos_e_fields_como_lista_de_texto` | ATENDIDO |
| `dotnet build` sem warning e `dotnet test` verde, com 1135 testes ou mais | 0 warnings; 1391 verdes (local; o CI depende de commit) | ATENDIDO |
| Mutation score do Domain em 80% ou mais | 95,47% | ATENDIDO |

## Regras da fase e os testes que as cobrem

| Regra | Testes |
|---|---|
| RN-21, texto em português sem termo técnico | `ErrorMessageRulesTests`, `ErrorMessageRulesClientTests` e o verificador em todo 4xx da Api |
| RN-21, datas, meses e números em pt-BR | `PtBrTextTests` (`Os_doze_meses_saem_por_extenso_em_portugues`, `O_dia_sai_em_dia_mes_e_ano`, `O_numero_sai_com_ponto_de_milhar`) |
| RN-21, `fields` | `DomainExceptionFieldsTests`, `ErrorEnvelopeTests`, os testes `*MessagesTests` |
| RN-21, detalhe no log | `DomainExceptionTests`, `ErrorEnvelopeTests`, `Tipos_digitados_pela_pessoa_nao_vao_para_o_log` |
| RN-21, cita o nome do investimento | `Resumo_com_dois_investimentos_cita_o_nome_do_que_falhou` |
| Endereço do SGS | `SgsBaseUrlTests`, `SgsBaseUrlStartupTests` |

## O que não foi verificado ou depende de commit

- CI no GitHub Actions, PR e imagem no GHCR (definição de pronto, itens 3, 6 e 7): não há commit. Não
  consultei `gh run`.
- Build da imagem Docker e `docker compose up`: não rodei, para não mexer nos contêineres existentes.
  `Dockerfile` e projetos não mudaram.
- Build em Release (o `ci.yml` usa Release; aqui foi Debug).
- README: a contagem de testes (linha 1198, "1135") e a tabela abaixo continuam antigas, já previsto
  para o fechamento. Use os números de "Baseline e execução" e "Cobertura".

## Adendo do orquestrador (22/12/2026, depois da validação)

- **O-1 fechada.** Três casos com `from` = 01/01/2020 em `ProjectionAndIndexMessagesTests` do Domain. Os
  dois mutantes (`<=`) foram aplicados, e os testes novos falharam. Nenhum código de produção mudou.
- **Suíte repetida:** 1394 testes verdes (Domain 665, Application 222, Infrastructure 180, Api 319,
  Architecture 8), 0 warnings em Debug e em Release. Cobertura e Stryker não foram medidos de novo.
- **Imagem Docker:** montada da árvore e exercitada no QA (`docs/QA-F16.md`), sem `docker compose`.
- **README:** contagens e cobertura atualizadas com os números deste arquivo e os 3 testes novos.

## Revalidação depois das correções do QA (22/12/2026)

Verificação independente da árvore com as correções dos seis bugs e da rodada seguinte de correção (revisão e
reexecução do QA). Tudo foi medido numa cópia fora do repositório, com `git ls-files -co --exclude-standard`.

**Veredito: APROVADA.** Os 11 critérios do ROADMAP têm evidência. Fica pendente, fora dos seis casos, o
NOVO-2 (500 com parâmetro vazio no `Content-Type`, anterior à fase), que espera decisão do Matheus.

- Data: 2026-12-22. Commit: `27eecda`, branch `f16-mensagens-de-erro`, **com alterações não commitadas** (34
  entradas em `git status --short`; nada no índice).
- Versão medida: a final, depois da rodada de correção. `git diff HEAD -- src tests` e os hashes dos arquivos
  novos de `src/` e `tests/` ficaram iguais do momento da atualização da cópia até o fim.
- Uma primeira passada mediu a versão anterior à rodada (1565 testes, Stryker 96,17%). Só o smoke do BUG-4 é
  reaproveitado dela: `DependencyInjection` e `SgsNonJsonResponseHandler` não mudaram depois.

### Execução

| Verificação | Resultado |
|---|---|
| `dotnet build --no-incremental`, Debug e Release | 0 warnings e 0 erros nas duas |
| Cinco projetos, um de cada vez | **1639** verdes, 0 falhas, 0 ignorados. Nenhum teste falhou por lentidão |
| `Skip` em `tests/` | só o comentário de `tests/Shared/PostgreSqlFixture.cs:35` |
| Pacotes, projetos, `.github`, `Dockerfile`, Compose | sem diferença contra o `27eecda` e a `main` |

| Projeto | Antes da fase | `27eecda` | Agora | Linha | Ramo |
|---|---|---|---|---|---|
| Domain | 600 | 665 | **813** | 98,30% | 100% |
| Application | 221 | 222 | **226** | 95,60% | 98,24% |
| Infrastructure | 180 | 180 | **189** | 99,14% | 98,48% |
| Api | 126 | 319 | **403** | 99,49% | 96,42% |
| Architecture | 8 | 8 | **8** | sem cobertura | sem cobertura |
| **Total** | **1135** | **1394** | **1639** | | |

Testes já existentes: as únicas linhas removidas são dois `InlineData` de corpo sem campo obrigatório (agora
cobertos pelo comportamento novo) e o auxiliar de espera do teste de importação.

**Stryker no Domain:** 96,22% (574 mortos, 11 timeout, 23 sobreviventes; antes 95,47%). Nenhum sobrevivente
em `FixedIncomeAsset.cs`, o único arquivo do Domain mudado pelas correções. Os 23 estão em
`IndexAccumulation.cs` (18), `Position.cs` (3) e `DecimalMath.cs` (2), em código que as correções não tocaram.

### Os seis bugs: o teste falha sem a correção

Na cópia da versão final, desfiz cada correção (versão do `27eecda` ou remoção do `catch`), rodei os testes do
bug e restaurei. No fim, `src/` da cópia era idêntico ao do repositório.

| Bug | O que foi desfeito | Falhas observadas |
|---|---|---|
| BUG-4, leitura do corpo | `SgsNonJsonResponseHandler` | 8 de 49 em Infrastructure, entre elas `Corpo_que_nunca_termina_...`, `Segunda_tentativa_devolve_as_cotacoes_...` e `Corpo_que_nao_termina_falha_o_primeiro_ciclo_...` (`No exception was thrown`) |
| BUG-4, limites | `DependencyInjection` | `Cliente_do_sgs_espera_30_s_por_tentativa_e_120_s_no_total_...` (`Expected: 00:00:30`) |
| BUG-5 | DTOs anuláveis e `.Value` nos casos de uso | 22 de 34 em `RequiredFieldMessagesTests` |
| BUG-6 | `Enum.TryParse` de volta | 7 de 19 em `EnumNameMessagesTests`, 3 de 17 em `CreateAssetUseCaseTests` |
| BUG-3 | `FixedIncomeAsset` | 101 de 148 em `FixedIncomeAssetCharacterTests`, 9 de 12 em `AssetTextCharacterTests` |
| BUG-2 | `catch (BadHttpRequestException)` | 7 de 12 (`Expected: 413`, `Expected: 408`) |
| BUG-2, NOVO-1 | `catch (IOException)` | `Tamanho_de_pedaco_que_nao_cabe_em_int_...` e `Corpo_chunked_com_tamanho_de_pedaco_grande_demais_da_400` |
| BUG-1 | `catch (DecoderFallbackException)` | 3 de 4 em `BodyCharsetTests` |

### Smoke

PostgreSQL próprio (`f16v2-db`, porta 55470), um banco por versão com a mesma semente, migrations pela imagem
`-migrator`. Imagem montada da árvore (porta 28200), API do `27eecda` publicada de `git archive` (28202) e
imagem do GHCR da `main` `4a78c19` (28201). O Banco Central não foi consultado.

**283 pedidos iguais nas três.** Só mudam de status os casos dos seis bugs. Nos pedidos de controle não houve
diferença de status nem de `data` (ids normalizados); a única mensagem diferente do `27eecda` é
`"rate": null`, que passou de "Confira a taxa..." para "Informe a taxa.", como pede a D-12.

| Bug | `27eecda` e `main` | Agora (envelope, `fields`) |
|---|---|---|
| BUG-1, UTF-16 inválido nas três rotas | 500 | 400, D3, `[]`; UTF-16 válido continua 201 |
| BUG-2, acima de 30 MB / corpo parado | 500 | 413 "Os dados enviados são grandes demais." / 408 D7, `[]` |
| BUG-2, `chunked` com `ZZ`, `80000000`, `FFFFFFFF`, `100000000` | 500 | 400, D3, `[]` |
| BUG-3, nulo em `name`/`issuer` | 500 | 400 com o campo |
| BUG-3, controle, quebra de linha, direção do texto | 201 ou 200 | 400 "... tem um caractere que não pode ser usado. Digite de novo." |
| Só invisíveis (27 pontos de código, inclusive U+17B4, U+2065, U+FFF0, U+E0000, U+E0FFF) | 201 ou 200 | 400 "Informe um nome com até 120 caracteres." (ou emissor) |
| Visível com invisível no meio, emoji composto, grego | 201 | 201 |
| BUG-5, sem `issueDate` | 201 ou 200 | 400 "Informe a data de emissão." |
| BUG-5, `{}` de depósito ou sem `assetId` | 404 | 400, citando os campos |
| BUG-6, `"Lci,Lca"`, `"1"`, `"+1"`, `"0"` | 201 | 400 com `assetType` ou `indexType` |

- **Gravados antes das correções** (banco do `27eecda`, 61 investimentos com caracteres hoje recusados ou
  emissão 0001): `GET` 200, depósito 201 e projeção por título 200 em todos; lista e resumo 200. O `PUT` que
  mantém o nome com quebra de linha dá 400 no campo; com nome corrigido, 200.
- **BUG-4 ao vivo**, com um SGS falso local que manda o cabeçalho e não termina o corpo: cada tentativa é
  abortada em 30 s, há nova tentativa, e a falha "Falha ao importar as cotações de Cdi." sai no log depois de
  cerca de 120 s. Com o corpo bom na segunda tentativa, a importação conclui (1 de CDI e 1 de IPCA). O
  `27eecda` ficou mais de 190 s no primeiro pedido, sem retry nem log. As três APIs seguiram em `/health`.
- **Log:** nenhuma linha `fail:` ou `crit:` na API depois dos 283 pedidos; 9 linhas "Corpo do pedido
  recusado", uma por pedido de BUG-1 e BUG-2; o detalhe técnico aparece nas linhas `Resposta 400:`.
- **Contrato:** `swagger.json` idêntico ao do `27eecda`. Contra a `main`: mesmas 9 rotas, 28 schemas, e 11
  envelopes ganharam só `fields`.

### Critérios do ROADMAP

| Critério | Evidência | Resultado |
|---|---|---|
| Toda mensagem do inventário tem um teste com o texto exato e os `fields` | Script que procura em `tests/` o texto de cada linha A a E, inclusive A20, A21 e D9; as linhas com textos alternativos (B2, B11, C2, C10 a C12) conferidas por busca literal. Todos verdes | ATENDIDO |
| Teste falha com identificador em inglês, GUID, chave ou ISO, e foi visto falhando com mensagem antiga | Troquei a A3 por "Rate deve ser maior que zero." na cópia: 2 falhas de 403, `Mensagem técnica em POST .../api/assets`; restaurado | ATENDIDO |
| RN-06 com `issueDate` e `maturityDate`; erro sem campo e sucesso com lista vazia | `PUT` ao vivo: `fields ["issueDate","maturityDate"]`; 404, 413 e 201 com `[]` | ATENDIDO |
| Período antes de 2020 diz a partir de quando há cotação | `from=2019-01-02` em `accumulated` e `monthly`: "Só temos o CDI a partir de janeiro de 2020." e o mesmo para a inflação (IPCA), `["from"]` | ATENDIDO |
| O detalhe técnico aparece no log | `Resposta 400: Cotação de CDI ausente para 2026-05-12. A importação de cotações pode estar desligada (IndexRatesImport:Enabled) ...` | ATENDIDO |
| Status iguais aos de antes, com a exceção dos seis bugs | Comparação dos 283 pedidos contra `27eecda` e `main` | ATENDIDO |
| Os seis bugs têm teste visto falhando antes da correção | Tabela "Os seis bugs: o teste falha sem a correção" | ATENDIDO |
| `Sgs:BaseUrl` | Vazio, `abc`, `ftp://` com senha e `/caminho`: exit 1 com "Configuração inválida para Sgs:BaseUrl: ...", sem a senha no log. Ausente: o log mostra `https://api.bcb.gov.br/...` (nome apontado para 127.0.0.1 no contêiner). Com o valor: importação pelo SGS falso | ATENDIDO |
| Só aditivo no contrato | Seção "Smoke", item Contrato; `SwaggerContractTests` verdes | ATENDIDO |
| Build sem warning e testes verdes, 1135 ou mais | 0 warnings; 1639 verdes (local) | ATENDIDO |
| Mutation score do Domain em 80% ou mais | 96,22% | ATENDIDO |

### Regras novas e os testes que as cobrem

| Regra (RN-21 e "Importação das cotações") | Testes |
|---|---|
| Campo obrigatório ausente ou `null` | `RequiredFieldMessagesTests`, `SwaggerContractTests` |
| Um nome de enum por vez | `EnumNameMessagesTests`, `CreateAssetUseCaseTests` |
| Caracteres de `name` e `issuer`; gravados continuam legíveis | `FixedIncomeAssetCharacterTests`, `AssetTextCharacterTests` |
| Corpo grande, parado, malformado ou com charset que não bate | `RejectedBodyKestrelTests`, `ExceptionHandlingMiddlewareRejectedBodyTests`, `BodyCharsetTests` |
| Limite de tempo cobre o corpo do SGS; 30 s e 120 s | `SgsNonJsonResponseHandlerTests`, `IndexRatesImportIntegrationTests`, `DependencyInjectionTests` |

### Pendências e o que não foi verificado

- **NOVO-2** (`Content-Type` com parâmetro vazio dá 500): anterior à fase, fora dos seis casos, registrado no
  ROADMAP para decisão. Não o reproduzi nesta revalidação.
- Os demais limites estão nas "Pendências herdadas da F16" do ROADMAP.
- "O ciclo seguinte roda sem reiniciar" não foi visto ao vivo (são 6 horas); quem cobre é o teste do job, que
  falhou sem a correção.
- CI, PR e imagem no GHCR: não há push. `docker compose` não foi usado, para não tomar os contêineres
  existentes; a imagem foi montada e executada com nomes próprios.
- Ao fechar a fase: o README e o parágrafo "Status" da F16 no ROADMAP ainda citam 1394 testes e 95,47%.

## `Content-Type` malformado e cancelamento da importação (22/12/2026)

Última rodada da fase, sobre o commit `a8a7185`: decisões D-16 e D-17 da spec, pedidas pelo Matheus. Conferida
pelo coordenador, com o `revisor-arquitetura` só neste diff. O `verificador-de-fase` e o QA não rodaram de novo.
Com ela, o NOVO-2 deixa de estar pendente.

| Verificação | Resultado |
|---|---|
| Build Debug e Release, sem incremental | 0 warnings, 0 erros |
| Domain | 813 de 813 |
| Application | 229 de 229 (eram 226) |
| Infrastructure | 193 de 193 (eram 189) |
| Api | 434 de 434 (eram 403) |
| Architecture | 8 de 8 |
| Total | **1677** (eram 1639) |
| Stryker | não rodou: o Domain não mudou. Vale o de antes, 96,22% |
| Revisão de arquitetura | aprovada, sem bloqueante nem importante |

Na primeira execução, o Architecture deu 2 falhas porque rodou com o coletor de cobertura, que injeta nas DLLs um
tipo que o NetArchTest não carrega. O CI roda esse projeto sem cobertura; assim, passa inteiro.

### Os testes falham sem a correção

| Caso | Antes | Depois |
|---|---|---|
| 8 cabeçalhos com parâmetro vazio no fim (`charset=`, `x=`, `boundary=`...), nas três rotas de escrita | 500 | 415, D6, `fields` vazia |
| Desligar durante a leitura de um corpo que não termina | o job não parou em 10 s | para, sem falha no log e sem cotação |
| Desligar durante a espera entre tentativas | o job não parou em 10 s | idem |
| Desligar na consulta do IPCA, com o CDI gravado | o job não parou em 10 s | para; o CDI fica inteiro |
| Caso de uso com o token cancelado | registrava a falha e seguia | o cancelamento sobe, sem gravar a série |

O que não podia mudar: 12 formas aceitas continuam gravando nas três rotas; `charset=xyz`, `charset=""` e
`text/plain` continuam 415; `multipart/form-data; boundary=` continua 400; o `GET` continua 200;
`ArgumentOutOfRangeException` de outra origem continua 500 com log de erro; estouro do limite de tempo do SGS
continua registrado como falha. O revisor comparou o leitor antigo e o novo em cerca de 3 milhões de cabeçalhos
gerados: nenhum aceito passou a ser recusado. O `swagger.json` ficou idêntico.

### Limites

- Sem corpo, o `POST` e o `PUT` com o cabeçalho malformado passaram de 400 para 415, porque o cabeçalho é
  julgado primeiro.
- Se a conexão com o SGS cair no mesmo instante do desligamento, a falha ainda é registrada. É proposital:
  ignorar qualquer erro durante a parada esconderia falha real.
- CI: só roda no PR.
