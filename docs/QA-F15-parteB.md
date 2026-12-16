# QA exploratório da F15, Parte B (cotações manipuladas, carga, limite de escritas e importação)

Execução da Parte B do roteiro `docs/QA-F15-ROTEIRO.md` (aprovado pelo Matheus em 15/12/2026, com as
cinco "Decisões antes de executar" como propostas, inclusive a classificação do item 4):
cenários **QA15-B00 a QA15-B10**, pilha `qaf15b`. Caixa-preta: nenhum arquivo de `src/` foi aberto.
Nada foi corrigido. Scripts e saídas brutas ficam no scratchpad da sessão
(`.../scratchpad/qaf15/js`, `.../qaf15/b`: `b01.txt`, `b02.txt`, `b06.txt`, `b07.txt`, `b08.txt`,
`b04-s0..s4.json`, `b08-base.json`, `b08-fim.json`, `funcs.sh`), não no repositório.

## Ambiente

| Item | Valor |
|---|---|
| Data e hora | 15/12/2026 (terça), de 21h24 a 21h50 em Brasília (00h24 a 00h50 UTC de 16/12); cabeçalho `Date` da API: `Wed, 16 Dec 2026 00:24:26 GMT`, `Server: Kestrel`, `application/json; charset=utf-8` |
| Commit | `f79aaa5` (HEAD = origin/main); fase só na árvore de trabalho, `git diff` sha256 `819d2e2e...`, igual antes e depois |
| Símbolos (cópia do Compose) | T = 2026-12-15, L = 2026-12-08, C = 2026-12-09, M = 2026-10, F = 2020-01-02; CDI 1740 cotações, IPCA 82; `holiday` 399 linhas (2020 a 2050-12-25) |
| Pilha | `qaf15b-db` (`postgres:16-alpine`, bancos `qaf15b` e `qaf15i`); `qaf15b-fase` (28153, limite 100000, importação desligada); `qaf15b-l30` (28154, limite padrão 30); `qaf15b-imp` (28155, importação ligada, efêmero). Imagem `qaf15-fase:latest` (`e6b8bae61c02`). Sem `qaf15b-main`: a Parte B não compara com a `main` |
| Banco | `qaf15b` com `restaura` (tabelas `qa_index_rate_bkp` e `qa_holiday_bkp`); toda saída `restaurado` abaixo é o `diff` da foto de base (`Cdi\|1740\|2020-01-02\|2026-12-08`, `Ipca\|82\|2020-01-01\|2026-10-01`, 399 feriados) vazio |
| Concorrência com a Parte A | a Parte A rodava ao mesmo tempo no começo (B01 e B02 da 1ª rodada tiveram `qaf15a-fase` a 5 a 10% de CPU). Ela terminou durante a sessão (contêineres `qaf15a*` removidos). **Repeti B01 e B02 com a máquina sem outra carga** e registro as duas rodadas |
| Dado fora do roteiro | o SGS já publicou mais que a cópia do Compose (CDI até 2026-12-14, IPCA de 2026-11 = 0.36), o que aparece no B08 |

Desvios do roteiro, sem efeito sobre a API:

- No Git Bash com `MSYS_NO_PATHCONV=1`, `curl.exe` não grava em `-o /c/Users/...` (grava 0 B, sem erro). Os
  `curl -o "$QA/..."` do `cmp15` e do B01 precisam do caminho `C:/...` (`$QAW`). Corrigi o `cmp15` na minha
  cópia de funções; vale corrigir o roteiro.
- `curl -X HEAD` (sem `-I`) fica esperando corpo e trava: usei `-I`, ou o `carga15.mjs ... HEAD`.
- O tempo do `curl` (`%{time_total}`, cerca de 0,22 s em qualquer rota, até no `/health`) é custo de conexão
  do Windows, não da API. Os tempos que valem são os do `carga15.mjs` (Node).

## Veredito parcial

**SEM BUGS BLOQUEANTES.** Nenhum BUG, de nenhuma severidade, na Parte B. Nenhum 500, nenhum 429 em leitura,
nenhum corpo misturado, nenhum cache, nenhum estado que volta. Quatro RISCOs de baixa severidade (listados
em "Riscos e observações"), todos anteriores à fase ou por desenho.

| Cenário | Resultado |
|---|---|
| QA15-B00 Preparação e estados | **OK** |
| QA15-B01 Custo perto de 120 meses | **OK** (121 itens, 14,5 KB, p95 sequencial 29 a 48 ms) |
| QA15-B02 Leituras concorrentes | **OK**, com RISCO (baixa, anterior à fase): pool e memória com 100 ou mais simultâneas |
| QA15-B03 Limite de escritas não alcança leitura | **OK** |
| QA15-B04 Cotação nova chegando | **OK** |
| QA15-B05 IPCA novo publicado e mês removido | **OK** |
| QA15-B06 Lacuna ao vivo | **OK** |
| QA15-B07 Leituras durante a escrita | **OK** (2 corpos, exatamente os dois esperados) |
| QA15-B08 Importação real do SGS | **OK** |
| QA15-B09 Tabela vazia, calendário vazio e limite do calendário | **OK**, com 2 RISCOs (baixa, anteriores à fase) |
| QA15-B10 Dados sujos e estouro | **OK**, com 1 RISCO (baixa, por desenho) |

Contagem: 11 `OK`, 0 `BUG`, 0 `NÃO EXECUTADO`, 0 `NÃO CONCLUSIVO`, 4 `RISCO (baixa)`.

## QA15-B00, Preparação e estados: OK

```
restaura; mensal Cdi 2026-09-01 2026-11-01 --quieto; mensal Ipca 2026-01-01 2026-06-30 --quieto
Cdi 2026-09-01..2026-11-01 -> 200 389 B application/json; charset=utf-8
  acumulado do período 2.165250; composição − acumulado = 3.40e-7 p.p.; em 2 casas 2.17 x 2.17
  OK (2 itens, effectiveTo 2026-11-01)
Ipca 2026-01-01..2026-06-30 -> 200 866 B application/json; charset=utf-8
  acumulado do período 3.364490; composição − acumulado = 1.42e-6 p.p.; em 2 casas 3.36 x 3.36
  OK (6 itens, effectiveTo 2026-06-30)
```

Itens do CDI 2026-09 `1.081673` e 2026-10 `1.071982`, as âncoras do roteiro. A `carga_longa` gravou
`Cdi|2758|2030-01-02|2040-12-31` e `Ipca|132|2030-01-01|2040-12-01`; `GET /api/indexes/Cdi?from=2040-12-20&to=2040-12-31`
terminou em `{"referenceDate":"2040-12-31","value":0.042000}]}`. `restaura` voltou à base (`restaurado`).

## QA15-B01, Custo perto de 120 meses: OK

Série sintética 2030 a 2040 (`carga_longa`), `from=2030-01-15&to=2040-01-15`, `carga15.mjs` sequencial.

**1ª rodada** (50 leituras por linha, `qaf15a-fase` ainda ativa a 5 a 10% de CPU):

| Rota | p50 | p95 | máx | Tamanho |
|---|---|---|---|---|
| CDI `/monthly` (121 itens) | 32 ms | 48 ms | 122 ms | 14.548 B |
| CDI `/accumulated` | 28 ms | 45 ms | 134 ms | 175 B |
| IPCA `/monthly` (121 itens) | 27 ms | 50 ms | 95 ms | 14.571 B |
| IPCA `/accumulated` | 26 ms | 44 ms | 137 ms | 175 B |

**2ª rodada** (100 leituras por linha, máquina sem outra carga, API recém-reiniciada, então a primeira linha
inclui o JIT: máx 2717 ms na primeira requisição):

| Rota | p50 | p95 | máx | Tamanho |
|---|---|---|---|---|
| CDI `/monthly` (121 itens) | 67 ms (JIT frio) | 124 ms | 2717 ms | 14.548 B |
| CDI `/accumulated` | 27 ms | 48 ms | 179 ms | 175 B |
| IPCA `/monthly` (121 itens) | 24 ms | 29 ms | 158 ms | 14.571 B |
| IPCA `/accumulated` | 23 ms | 31 ms | 145 ms | 175 B |
| `GET /api/indexes/Cdi` (10 anos, 2.600 cotações) | 14 ms | 22 ms | 144 ms | 165.651 B |

Razão p95 `/monthly` contra `/accumulated`: 1,1 (1ª rodada, CDI), 0,9 a 1,1 (IPCA), 2,6 só na linha fria da 2ª
rodada (124 contra 48 ms, ambos longe dos 2 s). Limites do roteiro (p95 abaixo de 2 s e no máximo 10 vezes o
`/accumulated`): cumpridos com folga.

**Série real** (`from=2020-01-01&to=2030-01-01`, 30 leituras, banco restaurado):

| Rota | p50 | p95 | Tamanho |
|---|---|---|---|
| CDI `/monthly` (84 itens) | 22 ms | 36 ms | 10.146 B |
| CDI `/accumulated` | 21 ms | 30 ms | 174 B |
| IPCA `/monthly` (82 itens) | 24 ms | 34 ms | 9.919 B |
| IPCA `/accumulated` | 23 ms | 37 ms | 175 B |
| `GET /api/indexes/Cdi` (série inteira) | 12 ms | 30 ms | 114.897 B |

**Itens conferidos** (`mensal ... --cotacoes`, recálculo RN-09, `/accumulated` por item, publicado do IPCA):

```
Cdi  2030-01-15..2040-01-15 -> 200 14548 B   OK (121 itens, effectiveTo 2040-01-15)  composição − acumulado 2.94e-6 p.p.; 2 casas 150.05 x 150.05
Ipca 2030-01-15..2040-01-15 -> 200 14571 B   OK (121 itens, effectiveTo 2040-01-15)  composição − acumulado 8.56e-7 p.p.
Cdi  2030-01-01..2040-01-01 -> 200 14431 B   OK (120 itens, effectiveTo 2040-01-01)  composição − acumulado 4.81e-6 p.p.
Ipca 2030-01-01..2040-01-01 -> 200 14571 B   OK (121 itens, effectiveTo 2040-01-01)  composição − acumulado 8.56e-7 p.p.
```

121 itens com `from` no meio do mês, 120 (CDI) e 121 (IPCA) com `from` no dia 1, como o roteiro e a D-6
esperam. A composição dos itens fica a menos de 5e-6 p.p. do acumulado em 120 meses (limite da D-1: 1e-4).

**Memória** de `qaf15b-fase` (`docker stats`): 78 MiB (1ª rodada, depois do aquecimento) e 116 MiB depois de 500
leituras com 4 simultâneas (`p50 39 ms, p95 67 ms, máx 204 ms`, 500 respostas 200, um único corpo); na 2ª
rodada, 113 MiB antes e 118 MiB depois das mesmas 500 leituras, e 116 MiB cinco minutos depois. Estável.

## QA15-B02, Leituras concorrentes: OK, com RISCO (baixa, anterior à fase)

`carga_longa`, `U = .../Cdi/monthly?from=2030-01-15&to=2040-01-15`. Só `200` em todas as chamadas, **um único
corpo distinto por URL** (hash igual ao da chamada isolada do B01: `70300a457a` no CDI, `970d2e6378` no
IPCA, `94f6e4b095` no `/accumulated`), zero `ERR` de conexão e zero `fail:` ou `Exception` no log
(`docker logs ... | grep -c`, antes e depois dos reinícios).

| Simultâneas | Requisições | 1ª rodada: p50 / p95 / máx | 2ª rodada (sem outra carga) p50 / p95 / máx |
|---|---|---|---|
| 10 | 40 | 92 / 211 / 286 ms | 103 / 216 / 216 ms |
| 50 | 200 | 450 / 1.175 / 1.538 ms (2,3 s) | 425 / 1.022 / 1.259 ms (2,2 s) |
| 100 | 400 | 943 / 2.053 / 2.754 ms (4,5 s) | 823 / 1.881 / 2.731 ms (4,0 s) |
| 200 | 800 | 1.495 / 2.290 / 2.773 ms (6,5 s) | 1.439 / 2.541 / 3.045 ms (6,6 s) |
| `/accumulated`, 50 | 200 | n/d | 339 / 540 / 616 ms (1,6 s) |
| `/accumulated`, 200 | 800 | n/d | 1.084 / 1.795 / 2.082 ms (5,0 s) |

A vazão do `/monthly` fica em cerca de 90 a 120 req/s e a do `/accumulated` em cerca de 125 a 160 req/s. O
tempo cresce menos que linear com a concorrência (20 vezes mais simultâneas, cerca de 12 vezes o p95).

Três cargas ao mesmo tempo (50 simultâneas cada: CDI `/monthly`, IPCA `/monthly`, CDI `/accumulated`):
p95 de 1.384, 1.492 e 1.511 ms, todas 200, um corpo por URL.

**RISCO (baixa, anterior à fase): pool e memória com 100 ou mais simultâneas.** Depois de 400 ou 800 leituras
com 100 ou 200 simultâneas, o `psql` no mesmo PostgreSQL passou a falhar com `FATAL: sorry, too many clients
already` por cerca de 5 minutos (o pool padrão do Npgsql, 100 conexões, é igual ao `max_connections` padrão do
PostgreSQL, 100, e as conexões ociosas só são fechadas depois de 300 s), e o processo da API ficou em
580 a 680 MiB (de 30 a 113 MiB) sem devolver a memória no mesmo intervalo. Nenhum 500. **O `/accumulated`
sozinho reproduz o mesmo** (reinício, 800 leituras com 200 simultâneas: 682 MiB, `too many clients`, 0 `fail:`),
então é anterior à fase. Efeito prático: um pico de 100 leitores esgota as conexões do banco para qualquer
outro cliente (por exemplo, um script de manutenção) por alguns minutos. Em produção, com o banco gerenciado,
vale conferir `Maximum Pool Size` contra o limite do servidor.

## QA15-B03, Limite de escritas não alcança leitura: OK

`qaf15b-l30` (limite padrão de 30 escritas por minuto), cópia restaurada, `U = $BL/api/indexes/Cdi/monthly?from=2026-01-01&to=2026-12-15`.

| Passo | Resultado |
|---|---|
| 120 `GET` (4 simultâneas) | `{"200":120}`, `p50 44 ms`, um corpo |
| 40 `HEAD` e 40 `OPTIONS` | `{"405":40}` cada, nenhum 429 |
| 31 `POST /api/assets` com `{}` | `400` × 30 e **`429`** na 31ª |
| `GET /monthly` depois do limite | `200` |
| `HEAD /monthly` depois do limite | `405` |
| `POST /monthly` depois do limite | `429` com `Retry-After: 60` |
| 60 `GET` (10 simultâneas) depois do limite | `{"200":60}` |
| 40 `HEAD` e 40 `OPTIONS` depois do limite | `{"405":40}` cada |
| `GET /accumulated` depois do limite | `200` |
| `docker restart`, depois 30 × `POST /monthly` | `405` × 30 |
| `POST /api/assets` depois dos 30 × 405 | **`429`** (os 405 contam, regra da F14) |
| `GET /monthly` nesse estado | `200` |
| `GET /api/assets` | `títulos 0`: nada gravado (nenhum 201 em todo o bloco) |

Zero 429 em `GET`, `HEAD` e `OPTIONS` da rota nova, antes e depois de esgotar o limite. Observação:
`HEAD` e `OPTIONS` na rota dão 405 com `Allow: GET` (corpo no envelope em português, "Método HTTP não permitido
para este recurso."), igual ao `/accumulated` (`HEAD` 405, `OPTIONS` 405, `POST` 405 nas duas rotas); o A04
do roteiro esperava `HEAD` 200, isso é assunto da Parte A e não da rota nova (as duas rotas se comportam
igual).

## QA15-B04, Cotação nova chegando: OK

`restaura; cdi_ate 2026-11-26`; sem reiniciar a API entre os passos. L = 2026-12-08 (≥ 2026-12-02), então as
datas padrão do roteiro valem.

| Passo | Última cotação (`GET /api/indexes/Cdi`) | Itens e `effectiveTo` observados | `mensal15` |
|---|---|---|---|
| s0 | 2026-11-26 | out `1.071982` cheio; nov `[11-01, 11-27)` `0.866913` **parcial**; `effectiveTo` 2026-11-27 | OK |
| s1 | 2026-11-27 | nov `[11-01, 11-30)` `0.918141` **parcial**; `effectiveTo` 2026-11-30 | OK |
| s2 | 2026-11-30 | nov `[11-01, 12-01)` `0.969396` **não parcial**; nenhum item de dezembro; `effectiveTo` 2026-12-01 | OK |
| s3 | 2026-12-01 | dez `[12-01, 12-02)` `0.050788` **parcial** (= `value` do CDI de 01/12, literal `0.050788`); `effectiveTo` 2026-12-02 | OK |
| s4 (restaurado) | 2026-12-08 | out `1.071982`, nov `0.969396`, dez `[12-01, 12-09)` `0.305115` parcial; `effectiveTo` 2026-12-09 (= C) | OK |

Corpo do s3 na íntegra:

```
{"statusCode":200,"success":true,"message":null,"data":{"indexType":"Cdi","from":"2026-10-01","to":"2027-01-20","effectiveTo":"2026-12-02","months":[{"month":"2026-10-01","from":"2026-10-01","effectiveTo":"2026-11-01","variationPercentage":1.071982,"isPartial":false},{"month":"2026-11-01","from":"2026-11-01","effectiveTo":"2026-12-01","variationPercentage":0.969396,"isPartial":false},{"month":"2026-12-01","from":"2026-12-01","effectiveTo":"2026-12-02","variationPercentage":0.050788,"isPartial":true}]}}
```

O item de outubro é byte a byte igual nos quatro primeiros passos (`uniq -c`: `4 {"month":"2026-10-01",...}`).
Cada `insert` mudou a resposta na requisição seguinte, sem reinício: nenhum cache. Nenhum literal em notação
científica.

## QA15-B05, IPCA novo publicado e mês removido: OK

M = 2026-10, M−1 = 2026-09, M−2 = 2026-08. `restaura` antes e depois.

| Estado | Pedido | Resultado |
|---|---|---|
| sem M | `Ipca 2026-08-10 → 2027-02-13` | 200, 2 itens: ago `[08-10, 08-31]` `-0.320000`, set `0.820000`; `effectiveTo` 2026-09-30; `OK` |
| sem M | `Ipca 2026-10-01 → 2027-02-13` | 200 `months: []`, `effectiveTo: null` (145 B) |
| M de volta | `Ipca 2026-08-10 → 2027-02-13` | 3 itens, out `0.140000`; `effectiveTo` 2026-10-31; `OK` |
| sem M−1 (2026-09) | `Ipca 2026-08-10 → 2027-02-13` | **400** "Cotação de IPCA ausente para 2026-09." (nas duas rotas, igual) |
| sem M−1 | `Ipca 2026-10-05 → 2027-02-13` | 200, 1 item, out `[10-05, 10-31]` `0.140000`; `OK` |

Nenhuma lista sem M−1 devolvida com 200, e nenhum item de M com M removido.

## QA15-B06, Lacuna ao vivo: OK

`restaura; tira Cdi 2026-11-10` (`out/b06.txt` tem a saída inteira do `cmp15`, três rotas por pedido):

| Pedido | `/monthly` | `/accumulated` |
|---|---|---|
| `2026-10-01 → 2027-01-20` | 400 "Cotação de CDI ausente para 2026-11-10." | idem |
| `2026-11-11 → 2027-01-20` | 200 (`effectiveTo` 2026-12-09, nov a partir de 11-11) | 200 |
| `2026-10-01 → 2026-11-10` | 200 (o fim é exclusivo, exclui o dia) | 200 |
| `2026-10-01 → 2026-11-11` | 400 mesma mensagem | idem |
| `2026-11-10 → 2026-11-11` | 400 mesma mensagem | idem |

Com `2026-11-03` removido (1º DU de novembro, 02/11 é Finados e 01/11 domingo):
`2026-11-01 → 12-01` 400 "ausente para 2026-11-03." (novembro não é omitido como ponta sem dia útil);
`2026-11-04 → 12-01` 200; `2026-10-01 → 11-03` 200; `2026-10-01 → 11-04` 400.

Com novembro inteiro removido (19 linhas) e dezembro presente: `2026-10-01 → 12-31` **400** "ausente para 2026-11-03."
(D-3: nunca outubro e dezembro sem novembro); `2026-12-01 → 12-31` 200 só dezembro (`effectiveTo` 2026-12-09);
`2026-10-01 → 11-01` 200; `2026-10-15 → 11-15` 400. Mensagens e status iguais aos do `/accumulated` em todas as
linhas. Nenhum 200 com mês faltando.

## QA15-B07, Leituras durante a escrita de cotações: OK

Estado s2 (`cdi_ate 2026-11-30`), 32 alternâncias `poe`/`tira` da cotação de 01/12 em 30 s, 600 leituras com 10
simultâneas:

```
GET x600, 10 simultâneas, 4.0 s: {"200":600}; p50 61 ms, p95 106 ms, máx 254 ms; 389 B;
corpos 200 distintos {"f0e38f0424":308,"f3e2fd8f8d":292}
tira Cdi 2026-12-01 -> sha1 f0e38f0424   (estado sem 01/12, 389 B)
poe  Cdi 2026-12-01 -> sha1 f3e2fd8f8d   (estado com 01/12)
```

Só 200, **exatamente dois corpos distintos, iguais aos dois hashes do estado final** (e nenhum com
`effectiveTo` 2026-12-02 sem item de dezembro). As duas variantes apareceram (308 e 292 vezes): o cenário
produziu a situação que queria provar.

## QA15-B08, Importação real do SGS: OK

Preparação em `qaf15i` (cópia): `Lr` = 2026-12-08, `Mr` = 2026-10-01, `Lc` = 2026-12-01 (6ª cotação mais
recente); apaguei as 5 cotações de CDI depois de `Lc` e o IPCA de `Mr` (`Cdi|2026-12-01|1735`,
`Ipca|2026-09-01|81`). `qaf15b-imp` subiu com a importação ligada (porta 28155), sem proxy. Sequência observada
do `/monthly` (poll a cada 300 ms por 3 minutos, `out/b08.txt`):

```
00:38:41 200 2026-12-02 3 itens      (banco desfalcado: último CDI 2026-12-01, corte C = 2026-12-02)
00:38:42 200 2026-12-15 3 itens      (importação concluída)
```

Log do contêiner: `Importação de cotações concluída: 9 de CDI, 0 de CDI descartadas e 2 de IPCA.` Chamadas só às
URLs públicas `api.bcb.gov.br/dados/serie/bcdata.sgs.12` e `.sgs.433`. Nenhum `fail:` e nenhuma exceção (só o
aviso conhecido "Failed to determine the https port for redirect"). `effectiveTo` nunca voltou e o número de
itens nunca diminuiu. Depois da importação: `Cdi|2026-12-14|1744` e `Ipca|2026-11-01|83` (voltou a pelo menos
`Lr` e `Mr`, e o SGS trouxe mais: CDI até 14/12 e o IPCA de novembro); a consulta de duplicadas
(`group by ... having count(*) > 1`) não devolveu linha.

`mensal Cdi 2026-10-01 2027-01-20 --cotacoes` em `$BI`: `OK` com 3 itens, dez `[12-01, 12-15)` `0.509042`
parcial (10 DU de `0.050788`), `effectiveTo` 2026-12-15 (C, porque L passou a 2026-12-14). `mensal Ipca
2026-08-01 2026-12-31 --cotacoes`: `OK` com 4 itens, nov `0.360000`, `effectiveTo` 2026-11-30.

Comparação com a Parte B restaurada (`b08-base.json` contra `b08-fim.json`): `cmp` difere, **como o roteiro
prevê quando o SGS é mais novo que a cópia**: outubro e novembro são idênticos nos dois, e só mudam o item de
dezembro (`[12-01, 12-09)` `0.305115` para `[12-01, 12-15)` `0.509042`) e o `effectiveTo` (12-09 para 12-15). A
comparação "igual à Parte A" do roteiro não se aplica por isso, e registro este fato: **a cópia do Compose está
atrás do SGS** (L 12-08 contra 12-14; M 2026-10 contra 2026-11). Contêiner removido (`docker rm -f qaf15b-imp`).

## QA15-B09, Tabela vazia, calendário vazio e limite do calendário: OK, com 2 RISCOs (baixa, anteriores à fase)

**(a) Nenhuma cotação** (`delete from index_rate`):

```
Cdi  2026-09-01..2026-11-01 -> 200 144 B   OK (0 itens, effectiveTo null)
Ipca 2026-01-01..2026-06-30 -> 200 145 B   OK (0 itens, effectiveTo null)
Cdi  2019-01-01..2019-06-01 -> 200 144 B   OK (0 itens, effectiveTo null)    (antes da cobertura do calendário)
Cdi  0001-01-01..0001-01-02 -> 200 144 B   OK (0 itens, effectiveTo null)
GET /api/indexes/Cdi/monthly?from=2026-10-01&to=2026-10-01      -> 400 "O período de 2026-10-01 a 2026-10-01 está vazio: no CDI a data final não entra no acumulado, então to precisa ser posterior a from."  (igual ao /accumulated)
GET /api/indexes/Ipca/monthly?from=2026-10-01&to=2026-10-01      -> 200 {"effectiveTo":null,"months":[]}   (/accumulated: 400 "Não há cotação de IPCA publicada no período de 2026-10-01 a 2026-10-01."; lista de cotações: 200 [])
```

Como a D-3 manda: sem cotação, lista vazia antes de consultar o calendário. `from == to` no CDI continua 400.

**(b) Calendário vazio** (`delete from holiday`, cotações presentes). Nas duas rotas, o mesmo 400, sem 500 e sem `fail:`:

```
GET /api/indexes/Cdi/monthly?from=2026-09-01&to=2026-11-01
-> 400 {"statusCode":400,"success":false,"message":"O calendário precisa de ao menos um feriado para definir o período coberto.","data":null}
GET /api/indexes/Ipca/monthly?from=2026-01-01&to=2026-06-30
-> 400 (a mesma mensagem; o /accumulated também)
```

- O 400 apareceu na primeira requisição, **sem reiniciar a API**: o calendário não está em cache. Depois do
  `docker restart` o resultado é o mesmo. Depois de `restaura` e novo reinício, 200 (`effectiveTo` 2026-11-01).
- **RISCO (baixa, anterior à fase): o IPCA também depende do calendário.** O roteiro esperava 200 para o IPCA,
  que não usa dia útil, mas ele cai no mesmo guarda de calendário (`/monthly` e `/accumulated` iguais). Só
  afeta o caso patológico de tabela de feriados vazia, mas um IPCA que depende da tabela de feriados é um
  acoplamento que o usuário não espera.

**(c) Última cotação no fim da cobertura** (CDI só em dezembro de 2050, última cotação 2050-12-30, `holiday` até
2050-12-25):

| Pedido | `/monthly` | `/accumulated` |
|---|---|---|
| `2050-12-01 → 2051-02-01` | 400 "Data 2051-01-01 fora do período coberto pelo calendário (2020-01-01 a 2050-12-31)." | idem |
| `2050-12-01 → 2050-12-31` | 400, a mesma mensagem | idem |
| `2050-12-01 → 2050-12-30` | 400, a mesma mensagem | idem |
| `2050-11-15 → 2050-12-31` | 400, a mesma mensagem | idem |

Nunca 500, mesmo status e mesma mensagem nas duas rotas, que é o mínimo aceitável do roteiro.
**RISCO (baixa, anterior à fase)**: `to = 2050-12-30` e `to = 2050-12-31` (ambos dentro da cobertura) falham por
"2051-01-01 fora do período": o corte da RN-13 é calculado sem necessidade antes de comparar com `to`. O ideal do
roteiro (200 parcial em 12-30, 200 em 12-31) não ocorre. As duas rotas fazem igual, então não é regressão. Só
afeta quem consulta os últimos dias de 2050.

## QA15-B10, Dados sujos e estouro: OK, com 1 RISCO (baixa, por desenho)

| Dado semeado | Resultado |
|---|---|
| CDI de 9,99 em sábado 2026-11-07 | `mensal Cdi 2026-11-01 2026-12-01`: corpo **byte a byte igual** ao do estado limpo (`sábado ignorado`); item `0.969396`. (Com `--cotacoes`, que o roteiro não pede neste passo, o script avisa "1 cotações em dia não útil": é a cotação suja que ele vê na lista, e não do item) |
| IPCA 9,99 em 2026-05-15 (mês já publicado) | `Ipca 2026-04-01 → 2026-06-30`: 200, abr `0.670000`, mai `0.580000`, jun `0.160000`; `/accumulated` 200 `1.415890`; a lista de cotações mostra a linha do dia 15, mas **vence a do dia 1**. `OK` com `--cotacoes` |
| (extra) IPCA só no dia 15, sem o do dia 1 | 400 "Cotação de IPCA ausente para 2026-05." nas duas rotas |
| CDI = 0 em todo outubro | item `{"variationPercentage":0,"isPartial":false}` (literal `0`, sem casas, sem `-0`; `isPartial: true` e `0` no pedido de 1 dia) e `OK` |
| CDI = 999999,999999 em janeiro de 2024 | `2023-12-01 → 2024-03-01`: **400** "O fator de crescimento está fora do intervalo representável." nas duas rotas; `2024-02-01 → 2024-03-01`: 200 (`0.800200`) nas duas |
| CDI = -100 em janeiro de 2024 | `2023-12-01 → 2024-03-01`: 200 nas duas rotas (`/accumulated` `-100`) |
| IPCA = -150 em 2024-01 | `2023-12-01 → 2024-03-01`: 200 nas duas rotas (`/accumulated` `-150.778440`) |
| IPCA = 999999,99 em 2023-01 a 2024-12 | `2023-01-01 → 2024-12-31`: `/monthly` **200** (24 itens, cada um igual ao publicado) e `/accumulated` **400** estouro |
| (extra) CDI = 20 em todo 2024 | `2024-01-01 → 2025-01-01`: `/monthly` **200**, `/accumulated` **400** estouro; `2024-01-01 → 2024-03-01` `OK` (`176272.588156`) |

Nenhum 500 em nenhuma linha.

**RISCO (baixa, por desenho): o `/monthly` pode dar 200 com itens onde o `/accumulated` dá 400 de estouro.** A
D-2 (item 17 da spec: "estouro numérico num item vira `DomainException`") trata o estouro por item, e o
`/monthly` não compõe os meses. Quando cada mês cabe mas a composição de 24 meses não cabe (IPCA de 999999,99%
por mês, ou CDI de 20% ao dia), o `/monthly` devolve as 24 barras e o `/accumulated` do mesmo período devolve
400. Só ocorre com cotação absurda. Registro porque o roteiro (B10 e o fuzz do A10) lê "estouro igual ao
`/accumulated`" e o front, na tela W5, mostraria barras ao lado de um acumulado que falha.

## Riscos e observações

Nenhum BUG. Os quatro RISCOs de baixa severidade, mais uma observação de dado:

1. **RISCO (baixa, anterior à fase), B02:** com 100 ou mais leituras simultâneas, o pool de conexões (100) ocupa
   todas as conexões do PostgreSQL (`max_connections` 100) por cerca de 5 minutos e o processo fica em
   580 a 680 MiB sem devolver memória. O `/accumulated` faz o mesmo. Nenhum 500.
2. **RISCO (baixa, anterior à fase), B09b:** IPCA devolve 400 de calendário quando a tabela `holiday` está vazia,
   embora não use dia útil.
3. **RISCO (baixa, anterior à fase), B09c:** `to` de 2050-12-30 e 2050-12-31 dá 400 de calendário porque o corte
   cai em 2051-01-02, fora da cobertura.
4. **RISCO (baixa, por desenho), B10:** `/monthly` 200 com itens onde o `/accumulated` dá 400 de estouro.
5. **Observação (sem severidade), B08, de dado e não de código:** a cópia do Compose está atrás do SGS (CDI até 12-08 contra
   12-14; IPCA até 2026-10 contra 2026-11), então a resposta da Parte B é menor que a de um banco atualizado.
   Não é achado da API.

Observações sem severidade: o calendário de feriados não fica em cache (muda na requisição seguinte ao `delete`,
sem reinício); `HEAD` e `OPTIONS` em `/monthly` dão 405 com `Allow: GET`, igual ao `/accumulated`; as leituras
de `GET /api/indexes/{indexType}` com 10 anos de CDI (165 KB) são ainda mais baratas (p50 14 ms) que o
`/monthly`; o 400 de calendário vazio vem com mensagem em português e `data` nulo.

## Lista de bugs

Nenhum bug encontrado na Parte B. Nada a corrigir, e por isso nenhum nome de teste automatizado sugerido.

Sugestão de teste, só se o Matheus quiser transformar um dos RISCOs em regra:
`MonthlyVariation_QuandoHolidayVazio_NaoDependeDoCalendarioNoIpca` (RISCO 2) e
`MonthlyVariation_ToDentroDaCoberturaMasCorteFora_NaoRecusaPeloCalendario` (RISCO 3).

## Dados criados durante o QA

- Nenhum título nem aporte criado pela API (o B03 confirma `GET /api/assets` com 0 títulos; todos os `POST` tinham
  corpo `{}` ou eram 405 e não gravaram). Nenhum 201 em todo o bloco.
- As cotações sintéticas, a carga longa e as manipulações de `index_rate` e `holiday` existiram só em `qaf15b-db`
  (bancos `qaf15b` e `qaf15i`) e somem com o contêiner. A foto final de `qaf15b` voltou à base (`restaurado`).
- O banco do Compose (`fixedincome-db`) não foi tocado nesta parte (a Parte B nem o usa); o `fixedincome-db`
  continua parado como a Parte A o deixou. A porta 8080 e o `fixedincome-api` não foram tocados.

## Limpeza feita ao fim da Parte B

Removidos só os contêineres e volumes `qaf15b*` que criei: `qaf15b-fase`, `qaf15b-l30`, `qaf15b-db` (`docker rm -f -v`)
e o efêmero `qaf15b-imp` (já removido no B08). **Mantidos**: a rede `qaf15-net` e as imagens `qaf15-fase:latest` e
`qaf15-main:latest`, para a Parte A e o coordenador. `git status` e o sha256 do `git diff` iguais aos do início,
exceto o relatório novo.
