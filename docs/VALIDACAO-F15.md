# Validação da F15 — Variação mensal dos indexadores

Verificação independente da F15, feita em 15/12/2026. Cada afirmação vem de comando rodado ou arquivo
lido nesta verificação. Nenhum código foi alterado, nada foi commitado nem adicionado ao índice. O
único arquivo criado no repositório é este.

- Data: 2026-12-15
- Commit-base: `f79aaa5` (branch `f15-variacao-mensal-indexadores`). A árvore tinha alterações não
  commitadas, esperado porque a fase não foi commitada: **20 entradas** em `git status --short` antes
  deste arquivo (21 com ele). `git diff --cached --name-only` vazio (nada no índice).
- Fontes: seção F15 de `docs/ROADMAP.md` (7 critérios), `docs/SPEC-F15-EXECUCAO.md` (aprovada,
  casos de referência na mesma spec), RN-20 em `docs/ESPECIFICACAO.md`, `CLAUDE.md`, definição de
  pronto do ROADMAP.
- Ambiente: Windows 11, .NET SDK 8.0.x, Docker em execução (Testcontainers), `dotnet-stryker` 4.16.0.

## Baseline e execução

| Verificação | Comando | Resultado |
|---|---|---|
| Build | `dotnet build --no-incremental` | `0 Warning(s)  0 Error(s)` |
| Testes | `dotnet test --no-build` (solution, Docker em execução) | Architecture 8, Domain 600, Application 221, Infrastructure 180, Api 126 = **1135**, 0 falhas, 0 ignorados |
| Skip | `grep -rnE "Skip\s*=\|\[Fact\(Skip\|Skip:" tests --include=*.cs` (fora de `obj`) | 1 ocorrência, é um comentário em `tests/Shared/PostgreSqlFixture.cs:35` ("Nada de Skip..."); nenhum teste ignorado |

Contagem contra a linha de base de 1045 informada pelo orquestrador: **1045 antes, 1135 depois**
(+90). Nenhum projeto caiu:

| Projeto | Antes | Depois | Diferença |
|---|---|---|---|
| Domain | 538 | 600 | +62 |
| Application | 211 | 221 | +10 |
| Infrastructure | 180 | 180 | 0 |
| Api | 108 | 126 | +18 |
| Architecture | 8 | 8 | 0 |
| **Total** | **1045** | **1135** | **+90** |

Testes existentes alterados (`git diff HEAD -U0 -- tests | grep "^-[^-]"`): **nenhuma linha removida**.
A única mudança em teste existente é aditiva: `SwaggerContractTests` ganhou duas asserções de
anulabilidade para os schemas novos.

## Cobertura

Método do `ci.yml`: `dotnet test --collect:"XPlat Code Coverage" --settings coverlet.runsettings`,
lendo `line-rate` e `branch-rate` do `<package>` da própria camada no `coverage.cobertura.xml`.

| Camada | Testes | Linha | Branch |
|---|---|---|---|
| Domain | 600 | **98,01%** (`0.9801`) | **100%** (`1`) |
| Application | 221 | **95,28%** (`0.9528`) | **99,07%** (`0.9907`) |

Meta (Domain e Application acima de 80%): **atendida** (F14: 97,6% e 95,05%).

Observação (não bloqueia, O-1): ao rodar a solution inteira com `--collect:"XPlat Code Coverage"`,
os dois testes de `FixedIncome.Architecture.Tests` que carregam os assemblies de Domain e Application
(`Assembly_do_domain_tem_tipos_para_avaliar`, `Assembly_da_application_tem_tipos_para_avaliar`) falham
com `System.TypeLoadException ... Coverlet.Core.Instrumentation.Tracker...`, porque o Coverlet
instrumenta os assemblies que eles inspecionam por reflexão. Sem coleta de cobertura os 8 passam
(1135 verdes acima). O `ci.yml` (linha 43) roda o Architecture sem cobertura, então o pipeline não é
afetado; reproduzi também com `dotnet test tests/FixedIncome.Architecture.Tests --collect:...` isolado.
Não tem relação com a F15 (nenhum arquivo do projeto de arquitetura mudou).

## Mutation testing do Domain

`dotnet tool restore` e, em `tests/FixedIncome.Domain.Tests`, `dotnet stryker` (config
`stryker-config.json`, `break: 80`). Saída: `The final mutation score is 94.48 %`, código de saída 0,
2 min 33 s, 453 mutantes testados (417 mortos, 11 timeout, 25 sobreviventes; 125 ignorados e 100 com
erro de compilação, não contam). Relatório em
`tests/FixedIncome.Domain.Tests/StrykerOutput/2026-12-15.20-45-14/reports/` (ignorado pelo Git).

Veredito do critério: 94,48% é maior que 80% (era 96,64% na F14: a queda vem dos 12 mutantes
sobreviventes do código novo, quase todos equivalentes, listados abaixo). **ATENDIDO.**

Pontuação por arquivo com sobreviventes, lida de `mutation-report.json` (mortos + timeout sobre válidos):

| Arquivo | Sobreviventes | Score |
|---|---|---|
| `ValueObjects/IndexAccumulation.cs` | 19 (7 preexistentes, 12 do código novo) | 84,9% |
| `Common/DecimalMath.cs` | 2 (L72, L78, preexistentes) | 96,7% |
| `Entities/FixedIncomeAsset.cs` | 1 (L114, mutante equivalente da F14) | 98,0% |
| `Entities/Position.cs` | 2 (L200, L217, preexistentes) | 96,9% |
| `ValueObjects/MarketData.cs` | 1 (L125, preexistente) | 97,1% |

Sobreviventes preexistentes em `IndexAccumulation.cs` (os 7 da F14, iguais): L28 e L72
(`ArgumentNullException.ThrowIfNull`), L41 (`to < cutoff` → `<=`), L45 (duas mutações em
`from < effectiveTo`), L85 (`toMonth < last.Month` → `<=`) e L226 (`ThrowIfNull(dailyRates)`).

**Sobreviventes no código novo (12), por método:**

| Método | Linha | Mutação | Classificação |
|---|---|---|---|
| `EnsureMonthlyPeriod` | L116 | texto do `ArgumentOutOfRangeException` ("Só CDI e IPCA têm variação mensal.") → `""` | Mensagem de erro de uso do programador (o caso de uso recusa o pré-fixado antes); não afeta resposta HTTP. A exceção em si é testada (`Pre_fixado_nao_tem_serie_e_lanca_argument_out_of_range`) |
| `EnsureMonthlyPeriod` | L128 | `from <= MaxValue.AddMonths(-120)` → `<` | Equivalente: com `from` exatamente no corte, `from.AddMonths(120)` é `DateOnly.MaxValue` e nenhum `to` válido o passa |
| `EnsureMonthlyPeriod` | L135 | texto da mensagem do limite de 120 meses → `$""` | Lacuna pequena: nenhum teste de Domain fixa o texto. O texto é fixado nos testes de Application (`Periodo_acima_de_120_meses_retorna_400_sem_consultar_os_repositorios`) e de Api (`Variacao_mensal_de_periodo_acima_de_120_meses_retorna_400`), e vi a mensagem real no smoke. Severidade baixa |
| `CdiMonthly` | L145 | remoção de `ArgumentNullException.ThrowIfNull(market)` | Guarda de nulo, mesmo padrão dos sobreviventes L28/L72 já aceitos |
| `CdiMonthly` | L155 | `to < cutoff` → `<=` | Equivalente: com `to == cutoff` as duas ramificações dão o mesmo `effectiveTo` |
| `CdiMonthly` | L157 | `from >= effectiveTo` → `>` | Equivalente: com `from == effectiveTo` o laço só gera pedaço sem dia útil, que é pulado, e cai em `EmptyMonthly()` |
| `CdiMonthly` | L163 | `month < effectiveTo` → `<=` | Equivalente: com `month == effectiveTo` o pedaço `[month, effectiveTo)` é vazio, sem dia útil, e é pulado |
| `CdiMonthly` | L166 | `from > month` → `>=` | Equivalente: com `from == month` os dois lados dão a mesma data |
| `CdiMonthly` | L167 | `effectiveTo < nextMonth` → `<=` | Equivalente: mesma data nos dois lados na igualdade |
| `IpcaMonthly` | L192 | remoção de `ThrowIfNull(market)` | Guarda de nulo, idem |
| `IpcaMonthly` | L207 | `from > month` → `>=` | Equivalente, idem L166 |
| `IpcaMonthly` | L208 | `to < lastDay` → `<=` | Equivalente, idem L167 |

Nenhum sobrevivente aponta para regra de negócio sem teste. Nenhum `// Stryker disable` novo foi
adicionado (`git diff HEAD -U0 -- src | grep -i stryker` não imprime nada).

## Smoke contra a API em execução

A porta 8080 do host estava ocupada por um processo alheio (o `docker compose up` no mapeamento padrão
não era possível, o mesmo que a F14 registrou), então não usei o Compose. Subi um contêiner PostgreSQL 16 só
para a verificação (`f15verif-db`, porta 55432, banco `f15verif`), apliquei as migrations
(`dotnet ef database update`, 4 migrations, calendário ANBIMA com 399 feriados), semeei cotações por SQL
e subi a API com `dotnet run --no-build` (`IndexRatesImport__Enabled=false`, porta 5124). Para comparar
o contrato, subi o código do `HEAD` (`git worktree` em pasta temporária) na porta 5200 contra o mesmo
banco. No fim parei só os processos que subi (por PID), removi o contêiner `f15verif-db`, removi o
worktree (`git worktree list` mostra só o repositório) e deixei intactos `fixedincome-db` e
`fixedincome-api` (contêineres que já existiam, parados).

Dados semeados:

- CDI: o S1 da spec, todo dia útil de 03/08 a 14/12/2026 (92 cotações), taxas 0,04 / 0,05 / 0,06 / 0,03 /
  0,02 % ao dia em agosto a dezembro. Última cotação 14/12, corte 15/12. `SELECT count(*)` = 92.
- IPCA: série 433 de 01/2026 a 09/2026 (0,33; 0,70; 0,88; 0,67; 0,58; 0,16; 0,07; −0,32; 0,82) e os
  meses 06 a 10/2022 do caso 12 (0,67; −0,68; −0,36; −0,29; 0,59).

### Casos 22 e 23 da spec

```
GET /api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20  -> 200, effectiveTo "2026-12-15"
 2026-09-01 from 2026-09-16 effectiveTo 2026-10-01 0.551377 isPartial true
 2026-10-01 from 2026-10-01 effectiveTo 2026-11-01 1.267589 isPartial false
 2026-11-01 from 2026-11-01 effectiveTo 2026-12-01 0.571542 isPartial false
 2026-12-01 from 2026-12-01 effectiveTo 2026-12-15 0.200180 isPartial true

GET /api/indexes/Ipca/monthly?from=2026-06-10&to=2026-09-20 -> 200, effectiveTo "2026-09-20"
 2026-06-01 2026-06-10..2026-06-30  0.160000
 2026-07-01 2026-07-01..2026-07-31  0.070000
 2026-08-01 2026-08-01..2026-08-31 -0.320000
 2026-09-01 2026-09-01..2026-09-20  0.820000   (isPartial false nos quatro)
```

Iguais, valor a valor, ao caso 22 (inclusive o literal `0.200180`, escala 6) e ao caso 23 da spec.

### `/monthly` contra `/accumulated`, item a item

Para cada item de cada resposta, chamei `GET /api/indexes/{indexType}/accumulated?from=<item.from>&to=<item.effectiveTo>`
e comparei o percentual e o `effectiveTo`. **42 itens conferidos, 0 divergentes** (percentual e
`effectiveTo` iguais em todos). Períodos cobertos (todos 200):

| Indexador | Períodos | Itens |
|---|---|---|
| CDI | 2026-09-01..11-01; 08-17..10-16; 11-01..12-01; 11-03..12-01; 11-04..12-01; 10-01..10-30; 10-01..10-31; 10-01..11-01; 11-01..2027-01-20; 09-16..2027-01-20; 08-03..12-31 | 1 a 5 por chamada |
| IPCA | 2026-06-10..09-20; 2022-06-15..2022-10-10; 2026-01-01..12-31; 2026-08-20..11-26 | 2 a 9 por chamada |

Valores de referência da spec reproduzidos: 1,055267 e 1,267589 (caso 1), 0,440881 / 1,055267 /
0,601623 com `isPartial` true/false/true (caso 2), 0,571542 `false` com `from` 11-01 e 11-03 e
0,541379 `true` com `from` 11-04 (caso 3), 1,206865 `true` com `to` 10-30 e 1,267589 `false` com `to`
10-31 e 11-01 (caso 4), 0,571542 / 0,200180 com `effectiveTo` 2026-12-15 (caso 5), IPCA 2022 com
−0,68, −0,36, −0,29 (caso 12) e `effectiveTo` 2026-09-30 para o IPCA com `to` depois do último publicado
(caso 13).

`effectiveTo` da resposta contra o da RN-13 (`/accumulated` do período inteiro):

```
Cdi  from=2026-09-16&to=2027-01-20  monthly.effectiveTo 2026-12-15  accumulated.effectiveTo 2026-12-15
Cdi  from=2026-10-01&to=2026-12-31  monthly.effectiveTo 2026-12-15  (accumulated: mesmo corte)
Ipca from=2026-08-20&to=2026-11-26  monthly.effectiveTo 2026-09-30  (itens agosto e setembro; outubro e novembro fora)
```

### Período sem cotação, fronteiras e erros (HTTP real)

```
Cdi  /monthly?from=2027-02-01&to=2027-03-31 -> 200 {"effectiveTo":null,"months":[]}
Ipca /monthly?from=2026-11-01&to=2026-12-31 -> 200 {"effectiveTo":null,"months":[]}
Cdi  /monthly?from=2026-12-15&to=2027-03-31 -> 200 {"effectiveTo":null,"months":[]}   (from igual ao corte)
Cdi  /monthly?from=2026-12-14&to=2027-03-31 -> 200 effectiveTo "2026-12-15", 1 item 0.0200 isPartial true
Ipca /monthly?from=2026-10-01&to=2026-10-01 -> 200 {"effectiveTo":null,"months":[]}
Cdi  /monthly?from=2026-10-10&to=2026-10-01 -> 400 "A data inicial não pode ser posterior à data final."
Ipca /monthly?from=2026-10-10&to=2026-10-01 -> 400 (mesma mensagem)
Cdi  /monthly?from=2026-10-01&to=2026-10-01 -> 400 "O período de 2026-10-01 a 2026-10-01 está vazio: no CDI a data final não entra no acumulado, ..."
Cdi  /monthly?from=2016-01-01&to=2026-01-02 -> 400 "O período não pode passar de 120 meses: com início em 2016-01-01, a data final vai até 2026-01-01."
Ipca /monthly?from=2016-01-01&to=2026-01-02 -> 400 (mesma mensagem)
Cdi  /monthly?from=2020-01-01&to=2030-01-02 -> 400 120 meses (início em 2020-01-01, até 2030-01-01)
Ipca /monthly?from=2020-01-31&to=2030-02-01 -> 400 120 meses (até 2030-01-31)
Ipca /monthly?from=2020-02-29&to=2030-03-01 -> 400 120 meses (até 2030-02-28, ano bissexto)
Ipca /monthly?from=2016-01-01&to=2026-01-01 -> 400 "Cotação de IPCA ausente para 2016-01." (passou o limite; a recusa é da lacuna)
Cdi  /monthly?from=2020-01-01&to=2030-01-01 -> 400 "Cotação de CDI ausente para 2020-01-02." (idem)
Cdi  /monthly?from=9999-01-01&to=9999-12-31 -> 200 {"effectiveTo":null,"months":[]}
Ipca /monthly?from=9999-01-01&to=9999-12-31 -> 200 {"effectiveTo":null,"months":[]}
Ipca /monthly?from=9990-01-01&to=9999-12-31 -> 200 {"effectiveTo":null,"months":[]}
Cdi  /monthly?from=9990-02-01&to=9999-12-31 -> 200 {"effectiveTo":null,"months":[]}
Cdi  /monthly?from=0001-01-01&to=9999-12-31 -> 400 120 meses (início em 0001-01-01, até 0011-01-01)
Cdi  /monthly?from=2026-10-01               -> 400 "O campo 'to' é obrigatório."
Cdi  /monthly?from=abc&to=2026-10-01        -> 400 "O valor do campo 'from' é inválido."
PreFixed/monthly?...                         -> 400 "Só há cotação para CDI e IPCA."
Foo/monthly?... e 1/monthly?...              -> 400 "O valor do campo 'indexType' é inválido."
```

Nenhuma chamada respondeu 500, e o log da API não tem `fail:` nem exceção não tratada
(`grep -c "fail:"` = 0). O limite de 120 meses é contado pelas datas pedidas: exatamente 120 meses passa
pela validação (a recusa seguinte é a de lacuna, porque minhas cotações não cobrem o intervalo), e um dia
a mais dá 400.

Duas notas sobre o comportamento observado, ambas por desenho (D-3 da spec: lacuna antes da última
cotação recusa a resposta toda) e iguais ao `/accumulated`:

- Período inteiro antes do começo da série, havendo cotações depois, devolve 400 de lacuna (`Cdi
  /monthly?from=2020-01-01&to=2020-06-30` e o `/accumulated` do mesmo período respondem a mesma mensagem), e
  não 200 vazio. O 200 vazio vale para período sem nenhuma cotação (tabela vazia, teste de Api
  `Variacao_mensal_sem_cotacao_retorna_200_com_months_vazio_e_effective_to_nulo`) e para período depois
  do corte.
- Itens de um dia saem com a escala natural do `decimal` (`0.0200`), e a escala 6 vale a partir do
  percentual calculado com 6 casas (`0.200180`). O número JSON é o mesmo.

## Swagger

`GET /swagger/v1/swagger.json` da árvore atual (50 994 bytes) contra o do `HEAD` servido por um worktree
(46 886 bytes), comparados como JSON:

| Verificação | Resultado |
|---|---|
| `openapi` e `info` | iguais |
| Rotas (`paths`) | 8 no `HEAD`, 9 agora; adicionada só `/api/Indexes/{indexType}/monthly` |
| Rotas existentes alteradas | **0** (cada uma serializada e comparada com a do `HEAD`) |
| Schemas | 25 no `HEAD`, 28 agora; adicionados `IndexMonthlyItemResponse`, `IndexMonthlyVariationResponse`, `IndexMonthlyVariationResponseApiResponse` |
| Schemas existentes alterados | **0** |
| Rota nova no `HEAD` | `GET .../monthly` responde 404 |
| Parâmetros da rota nova | `indexType` (path, `IndexType`), `from` e `to` (query, `date`, `required: true`); respostas 200 e 400 com `IndexMonthlyVariationResponseApiResponse` |
| `IndexMonthlyVariationResponse` | `indexType`, `from`, `to`, `effectiveTo` (`date`, `nullable: true`), `months` (array de `IndexMonthlyItemResponse`, `nullable: true`) |
| `IndexMonthlyItemResponse` | `month`, `from`, `effectiveTo` (`date`), `variationPercentage` (`double`), `isPartial` (`boolean`), sem `nullable` |

`IndexMonthlySwaggerTests.Swagger_descreve_a_rota_da_variacao_mensal_com_from_e_to_obrigatorios_e_os_schemas_da_resposta`
e `SwaggerContractTests` (asserções novas: `effectiveTo` e `months` anuláveis em
`IndexMonthlyVariationResponse`, nenhuma em `IndexMonthlyItemResponse`) passam dentro dos 126 de Api.
O `effectiveTo` anulável existe só no schema novo; `IndexAccumulationResponse.effectiveTo` continua
sem `nullable` (confirmado no JSON).

## Critérios do ROADMAP

| Critério | Evidência | Resultado |
|---|---|---|
| A variação de cada item é igual à do `/accumulated` com o início e o fim daquele item, em CDI e IPCA, nos casos de referência do `especialista-renda-fixa` | Smoke: 42 itens conferidos contra `/accumulated?from=<item.from>&to=<item.effectiveTo>`, 0 divergências, e os valores dos casos 1 a 5, 12, 13, 22 e 23 da spec reproduzidos. Testes de Api `Cada_item_mensal_do_cdi_e_igual_ao_acumulado_do_mesmo_periodo`, `Cada_item_mensal_do_ipca_e_igual_ao_acumulado_do_mesmo_periodo`; Domain `Dois_meses_cheios_devolvem_dois_itens_nao_parciais_de_dia_1_a_dia_1`, `Dois_meses_cheios_com_a_serie_real_do_sgs_devolvem_setembro_e_outubro_da_calculadora`, `Outubro_de_2026_real_devolve_um_item_de_1_071982_nao_parcial`, `Periodo_de_varios_meses_devolve_um_item_por_mes_de_competencia_com_negativos_e_sem_parcial` | ATENDIDO |
| O corte do primeiro e do último mês no CDI e o `isPartial` batem nas fronteiras: período começando no dia 1 e no meio do mês, terminando no último dia útil e no meio do mês, e mês corrente incompleto | Smoke: `from` 09-01 (não parcial) e 08-17 (parcial 0,440881); `to` 10-30 (último dia útil, parcial 1,206865), 10-31 e 11-01 (não parciais 1,267589), 10-16 (parcial 0,601623); `from` 11-01, 11-03 (não parciais) e 11-04 (parcial); mês corrente dezembro com `effectiveTo` 12-15 (parcial 0,200180). Testes de Domain `Periodo_no_meio_do_mes_nas_duas_pontas_corta_o_primeiro_e_o_ultimo_item_e_os_marca_parciais`, `Inicio_em_novembro_so_e_parcial_quando_deixa_dia_util_de_fora`, `Fim_em_outubro_so_e_parcial_quando_deixa_dia_util_de_fora`, `Mes_corrente_incompleto_termina_no_dia_util_seguinte_a_ultima_cotacao_e_e_parcial`, `Mes_so_cortado_nas_duas_pontas_devolve_um_item_parcial_do_from_ao_to` | ATENDIDO |
| Os meses depois da última cotação ficam fora da lista e o `effectiveTo` bate com o da RN-13 | Smoke: CDI `to` 2027-01-20 devolve só até dezembro, `effectiveTo` 2026-12-15 igual ao do `/accumulated`; IPCA `to` 2026-11-26 devolve agosto e setembro, `effectiveTo` 2026-09-30. Testes de Domain `Ultima_cotacao_na_sexta_30_10_omite_novembro_e_o_effective_to_vai_ao_corte`, `Corte_no_dia_1_nao_gera_item_para_o_mes_do_corte`, `To_depois_do_ultimo_mes_publicado_deixa_os_meses_seguintes_fora_e_termina_no_ultimo_dia_dele`, `To_depois_do_ultimo_mes_publicado_na_serie_ate_setembro_termina_em_30_09`; Application `Cdi_com_to_depois_da_ultima_cotacao_retorna_200_com_os_campos_do_dominio_no_dto`, `Ipca_com_to_depois_do_ultimo_mes_publicado_retorna_um_item_por_mes_e_effective_to_no_ultimo_dia_dele` | ATENDIDO |
| Período sem cotação responde 200 com lista vazia; `from` depois de `to` e período acima de 120 meses respondem 400 | Smoke: 200 com `months: []` e `effectiveTo: null` depois do corte (CDI e IPCA) e em 9999; 400 para `from` > `to`; 400 para 120 meses + 1 dia no CDI e no IPCA, inclusive 31/01 e 29/02. Testes de Api `Variacao_mensal_sem_cotacao_retorna_200_com_months_vazio_e_effective_to_nulo`, `Variacao_mensal_em_9999_retorna_200_com_months_vazio_e_nunca_500`, `Variacao_mensal_com_from_depois_de_to_retorna_400`, `Variacao_mensal_de_periodo_acima_de_120_meses_retorna_400`; Domain `Periodo_de_ate_120_meses_pelas_datas_pedidas_e_aceito`, `Periodo_acima_de_120_meses_pelas_datas_pedidas_e_rejeitado`, `Sem_nenhuma_cotacao_devolve_lista_vazia_sem_consultar_o_calendario`, `Periodo_perto_de_date_only_max_value_devolve_lista_vazia_sem_estourar` | ATENDIDO |
| Só aditivo: o teste do `swagger.json` mostra a rota nova e nenhum campo existente alterado | Seção Swagger: 8 rotas e 25 schemas do `HEAD` idênticos, 1 rota e 3 schemas novos; teste `Swagger_descreve_a_rota_da_variacao_mensal_...` e `SwaggerContractTests` verdes | ATENDIDO |
| `dotnet build` sem warning e `dotnet test` verde, com 1045 testes ou mais | `0 Warning(s) 0 Error(s)`; 1135 testes, 0 falhas, 0 ignorados | ATENDIDO |
| Mutation score do Domain continua em 80% ou mais | `The final mutation score is 94.48 %`, saída 0 | ATENDIDO |

Itens de "Passos" e definição de pronto conferidos nesta verificação: RN-20 na `ESPECIFICACAO.md`
(linha 294, rota na tabela da linha 339); controller, caso de uso e DI registrados
(`IndexesController.GetMonthly`, `GetIndexMonthlyVariationUseCase`, `DependencyInjection.cs`);
`FixedIncome.Api.http` com duas chamadas novas; README com a seção do endpoint (linhas 411 a 418);
Domain sem referência nova (`Architecture.Tests` 8 de 8 verdes). O PR e o CI no GitHub Actions ficam
com o orquestrador (a fase não foi commitada; não consultei `gh run`).

## Regras de negócio da fase e os testes que as cobrem

| Regra (RN-20) | Testes |
|---|---|
| CDI: pedaço de cada mês de `[from, effectiveTo)`, último mês é o de `effectiveTo`, fim exclusivo | Domain `IndexMonthlyVariationCdiTests`: `Dois_meses_cheios_devolvem_dois_itens_nao_parciais_de_dia_1_a_dia_1`, `Periodo_no_meio_do_mes_nas_duas_pontas_corta_o_primeiro_e_o_ultimo_item_e_os_marca_parciais`, `Mes_corrente_incompleto_termina_no_dia_util_seguinte_a_ultima_cotacao_e_e_parcial`, `Corte_no_dia_1_nao_gera_item_para_o_mes_do_corte` |
| CDI: pedaço sem dia útil só nas pontas e não vira item | `From_no_ultimo_fim_de_semana_do_mes_nao_gera_item_para_esse_mes`, `To_antes_do_primeiro_dia_util_do_mes_nao_gera_item_para_esse_mes`, `Corte_antes_do_primeiro_dia_util_do_mes_omite_o_mes_e_mantem_o_inicio_parcial_do_anterior`, `Ultima_cotacao_na_sexta_30_10_omite_novembro_e_o_effective_to_vai_ao_corte` |
| CDI: `isPartial` pela variação (dias úteis fora do item), nas fronteiras | `Inicio_em_novembro_so_e_parcial_quando_deixa_dia_util_de_fora`, `Fim_em_outubro_so_e_parcial_quando_deixa_dia_util_de_fora`, `Mes_so_cortado_nas_duas_pontas_devolve_um_item_parcial_do_from_ao_to` |
| CDI: série real do SGS e outubro de 2026 contra a Calculadora do Cidadão | `Dois_meses_cheios_com_a_serie_real_do_sgs_devolvem_setembro_e_outubro_da_calculadora`, `Outubro_de_2026_real_devolve_um_item_de_1_071982_nao_parcial` |
| CDI: sem cotação ou `from` a partir do corte devolve lista vazia, `effectiveTo` nulo | `Sem_nenhuma_cotacao_devolve_lista_vazia_sem_consultar_o_calendario`, `From_a_partir_do_corte_devolve_lista_vazia_com_effective_to_nulo`, `Periodo_so_de_fim_de_semana_devolve_lista_vazia_com_effective_to_nulo`, `Periodo_perto_de_date_only_max_value_devolve_lista_vazia_sem_estourar` |
| CDI: lacuna antes da última cotação recusa a resposta toda (D-3) | `Dia_sem_cotacao_antes_da_ultima_e_lacuna_e_recusa_a_resposta_toda`, `Mes_do_meio_inteiro_sem_cotacao_e_lacuna_e_nunca_uma_lista_sem_o_mes`, `From_fora_da_cobertura_do_calendario_havendo_cotacao_e_rejeitado`; Application `Cdi_com_lacuna_antes_da_ultima_cotacao_retorna_400_com_a_data_ausente` |
| CDI: período vazio (`from` = `to`) igual à RN-13; datas invertidas | `From_igual_a_to_e_rejeitado_com_a_mensagem_de_periodo_vazio_do_cdi`, `From_igual_a_to_sem_nenhuma_cotacao_tambem_e_rejeitado`, `From_posterior_a_to_e_rejeitado_com_a_mensagem_de_datas_invertidas` (CDI, IPCA e `EnsureMonthlyPeriod`), `Cdi_com_from_igual_a_to_e_rejeitado_com_a_mesma_mensagem_da_rn_13`, `Ordem_das_datas_vem_antes_do_periodo_vazio_e_antes_do_limite` |
| IPCA: um item por mês de competência, até o menor entre o mês de `to` e o último publicado, sem pro rata, `isPartial` sempre falso | `IndexMonthlyVariationIpcaTests`: `Periodo_de_varios_meses_devolve_um_item_por_mes_de_competencia_com_negativos_e_sem_parcial`, `To_depois_do_ultimo_mes_publicado_deixa_os_meses_seguintes_fora_e_termina_no_ultimo_dia_dele`, `To_depois_do_ultimo_mes_publicado_na_serie_ate_setembro_termina_em_30_09`, `From_igual_a_to_devolve_um_item_com_a_variacao_do_mes`, `Ipca_com_from_igual_a_to_e_aceito` |
| IPCA: sem cotação, mês de `from` depois do último publicado, lacuna | `Sem_nenhuma_cotacao_de_ipca_devolve_lista_vazia_com_effective_to_nulo`, `Mes_de_from_posterior_ao_ultimo_publicado_devolve_lista_vazia_com_effective_to_nulo`, `Faltar_o_mes_de_from_antes_do_ultimo_publicado_e_lacuna`, `Faltar_um_mes_do_meio_antes_do_ultimo_publicado_e_lacuna_e_nunca_uma_lista_sem_o_mes`, `Periodo_perto_de_date_only_max_value_devolve_lista_vazia_sem_estourar` |
| Limite de 120 meses pelas datas pedidas (D-6), sem estourar `DateOnly` | `IndexMonthlyPeriodTests`: `Periodo_de_ate_120_meses_pelas_datas_pedidas_e_aceito`, `Periodo_acima_de_120_meses_pelas_datas_pedidas_e_rejeitado`; CDI e IPCA `Periodo_acima_de_120_meses_e_rejeitado`; Api `Variacao_mensal_em_9999_retorna_200_com_months_vazio_e_nunca_500` |
| Pré-fixado sem série | Domain `Pre_fixado_nao_tem_serie_e_lanca_argument_out_of_range`; Application `Indexador_pre_fixado_retorna_400_sem_consultar_os_repositorios`; Api `Variacao_mensal_do_indexador_pre_fixado_retorna_400` |
| Estouro vira `DomainException` (400), nunca overflow | `Taxa_extrema_num_item_estoura_com_excecao_de_dominio_e_nao_com_overflow` (CDI e IPCA) |
| Caso de uso: recusa antes de carregar o mercado, mapeia o domínio para o DTO | Application `GetIndexMonthlyVariationUseCaseTests`: `Data_inicial_posterior_a_data_final_retorna_400_sem_consultar_os_repositorios`, `Cdi_com_from_igual_a_to_retorna_400_de_periodo_vazio_sem_consultar_os_repositorios`, `Periodo_sem_cotacao_retorna_200_com_lista_vazia_e_effective_to_nulo` |
| Contrato HTTP (casos 22 e 23), campos obrigatórios, indexador numérico, nomes dos campos | Api `Variacao_mensal_do_cdi_retorna_200_com_o_contrato_e_o_percentual_com_6_casas`, `Variacao_mensal_do_ipca_retorna_200_com_um_item_por_mes_e_is_partial_falso`, `Variacao_mensal_sem_from_retorna_400_informando_o_campo_obrigatorio`, `Variacao_mensal_sem_to_retorna_400_informando_o_campo_obrigatorio`, `Variacao_mensal_com_indexador_numerico_na_rota_retorna_400` |
| Cada item igual ao `/accumulated` do mesmo período | Api `Cada_item_mensal_do_cdi_e_igual_ao_acumulado_do_mesmo_periodo`, `Cada_item_mensal_do_ipca_e_igual_ao_acumulado_do_mesmo_periodo` |
| Contrato só aditivo | Api `IndexMonthlySwaggerTests`, `SwaggerContractTests` |

## Desvios aceitos e observações

- **O-1 (informativo):** com coleta de cobertura na solution inteira, dois testes do Architecture falham
  por instrumentação do Coverlet (ver "Cobertura"). O CI não coleta cobertura nesse projeto, então não
  afeta o pipeline. Vale um ajuste futuro (rodar o Architecture fora da coleta), fora do escopo da F15.
- **O-2 (menor, documentação, não bloqueia):** `README.md` linha 1153 ainda diz "1040 testes"; agora são
  1135. A atualização do número e a marcação do ROADMAP ficam com o orquestrador.
- **O-3 (informativo):** a lacuna de Domain no L135 (texto da mensagem dos 120 meses não é fixado nos
  testes de Domain) está coberta nos testes de Application e Api; não afeta o score nem o comportamento.
- **O-4 (informativo):** o comportamento de período anterior ao início da série (400 de lacuna, igual ao
  `/accumulated`) é por desenho (D-3) e vale para o front tratar: 200 vazio só aparece com a tabela sem
  cotações ou com `from` a partir do corte.
- **O-5 (informativo):** a porta 8080 do host continua ocupada por processo alheio (`PID 5020` no
  `netstat`), o que impediu o `docker compose up` no mapeamento padrão; a verificação usou contêiner
  e porta próprios.

## Veredito

**APROVADA.** Os sete critérios da F15 têm evidência: build sem warning, 1135 testes verdes (linha de
base 1045, nenhum projeto caiu, 0 ignorados), cobertura de Domain (98,01%) e Application (95,28%) acima
de 80%, mutation score do Domain em 94,48% (limite 80%; 12 sobreviventes no código novo: 8 equivalentes,
2 guardas de nulo e 2 textos de mensagem, um deles coberto fora do Domain), variação de cada item igual à do `/accumulated`
em 42 itens de CDI e IPCA e nos valores dos casos de referência, fronteiras de corte e `isPartial` no CDI,
meses depois da última cotação fora com `effectiveTo` da RN-13, 200 vazio sem cotação, 400 para
`from` depois de `to` e para mais de 120 meses (inclusive 31/01 e 29/02), nenhum 500 nem em 9999, e
`swagger.json` só aditivo (1 rota e 3 schemas novos, 0 rotas e 0 schemas existentes alterados, contra o
`HEAD` servido).
