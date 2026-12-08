# QA exploratório F14, Parte A (pilha `qaf14-*`, `QA-F14`), completa (T01 a T04, R, C)

Executor: agente `qa-exploratorio`. Roteiro: `docs/QA-F14-ROTEIRO.md` (aprovado pelo Matheus em
08/12/2026, todas as "Decisões antes de executar" aceitas como propostas). Nada foi corrigido. Os
scripts e as saídas brutas ficam no scratchpad da sessão (`.../scratchpad/qaf14/js`,
`.../scratchpad/qaf14/out`), não no repositório.

Este arquivo cobre toda a Parte A: preparação, QA14-00 e T01 (primeira frente) e T02, T03, R01 a R05, C01 a C10 e T04 (segunda frente, 08/12/2026, por volta das 04h em Brasília). A Parte B (X, L, K, W) fica em `docs/QA-F14-parteB.md`. A segunda frente rodou na ordem T02, T03, R01, R02, R04, R05, R03, C01 a C07 (o arquivo `$QA/out/A-C-done` foi criado ao fim do C07), C08 a C10 e T04.

## Ambiente

| Item | Valor |
|---|---|
| Data e hora | 08/12/2026 (terça), 03h50 a 03h58 em Brasília (06h50 a 06h58 UTC); cabeçalho `Date` da API: `Tue, 08 Dec 2026 06:55:11 GMT` |
| Commit base | `4dcd63a` (HEAD = origin/main); fase só na árvore de trabalho (`git status --short`: 78 entradas; `git diff` sha256 `e5d051df...b53c`, igual no início e no fim) |
| Docker | 29.10.1; Node v26.13.1; Git Bash |
| Imagem da fase | `qaf14-fase:latest` (id `1e30df542`), `docker build -q .` na árvore de trabalho (1,7 s: camadas em cache, o conteúdo é o da árvore); só `appsettings.json` em `/app` (sem `appsettings.Development.json`) |
| Imagem da `main` | `qaf14-main:latest` (id `09636d3e4`), `git archive origin/main` em `scratchpad/qaf14/main` |
| Proxy | `curlimages/curl:latest` (id `3fb7e13e5`), baixada do Docker Hub (decisão 3) |
| Banco | `qaf14-db` (`postgres:16-alpine`), bancos `qaf14` (mercado + carteira copiada) e `qaf14x` (só mercado, mais a tabela `qa_index_rate_bkp`) |
| Compose (`8080`) | **contêineres `fixedincome-db` e `fixedincome-api` não existem** (ver Desvio D1); só o volume `renda-fixa-api_fixedincome-db-data`. A porta 8080 é do `httpd.exe` (O-3 da validação), como previsto |
| **T** (hoje em Brasília) | 2026-12-08 (terça) |
| **L** (última cotação de CDI) | **2026-12-04** (sexta), valor 0.050788 (nenhuma cotação de 07/12 no banco) |
| **M** (último IPCA) | 2026-10-01 (0.14) |
| **D** (data padrão, lida em `GET /api/portfolio/summary`, `referenceDate`) | **2026-12-07** (segunda, dia útil seguinte a L), igual na fase e na `main` |
| **H** | `HEAD` = `origin/main` = `4dcd63ac67b29168bacff30cd7080a2252e8af36` |
| Migrações no banco copiado | 4: `20260818070004_InitialCreate`, `20261030222641_AddHolidaysAndIndexRates`, `20261112203900_ExtendAnbimaHolidaysTo2050`, `20261208051345_F14AssetConcurrencyToken` (a da F14 já estava no volume do Compose: efeito da validação) |

## Preparação

Passos 0 a 5 do roteiro, sequenciais.

- **Passo 0 (foto do estado).** `HEAD = origin/main = 4dcd63a`. `docker ps -a` vazio no início (nenhum
  contêiner, nem do Compose), 4 volumes (o do Compose e três anônimos); a rede `qaf14-net` não existia.
  Portas `28141` a `28146` livres; `8080` ocupada (`httpd.exe`, não é do projeto).
- **Passo 1 (imagens).** As duas montadas sem passar pelo Compose; `appsettings`: só `appsettings.json`.
  `docker pull curlimages/curl:latest` funcionou (a L08 usa o `curl` e não o `wget`).
- **Passo 2 (cópia do Compose).** Ver o Desvio D1: o `fixedincome-db` não existia, então a cópia saiu de
  uma cópia do volume. Foto da carteira lida na cópia, que o banco `qaf14` reproduziu exatamente
  (`diff` vazio, "cópia igual ao Compose"):

  ```
  asset|101|bdef23006739420bd580e7e8bb99eb34
  position|355|8cfc7cfca6861abfecb534ccc43655e5
  index_rate|1820|60137f7eaa8b33249a0ab4112ec50e65
  ```

  Os três `pg_dump` (esquema, mercado, carteira) funcionaram. A `index_rate` de `qaf14x` tem a mesma
  linha de referência (`1820|60137f7e...`, `index-rate-qaf14x.txt`); `restaura` roda sem erro.
- **Passo 3 (pilha).** `qaf14-net`, `qaf14-db`, os dois bancos, e as APIs abaixo. Todas sobem em 1 s
  (as migrações já estavam aplicadas na cópia). `Server: Kestrel` na primeira resposta de cada uma.
  `swagger.json`: 4 ocorrências de `"429"` na fase, 0 na `main`.
- **Passo 4 (funções).** Gravadas em `scratchpad/qaf14/vars.sh` (ver "Instruções para as frentes
  seguintes").
- **Passo 5 (scripts).** `limite.mjs`, `janela.mjs`, `corrida.mjs`, `taxas.mjs`, `compara14.mjs`,
  `urls14.mjs` e `swdiff14.mjs`, exatamente como no roteiro, em `scratchpad/qaf14/js` (mais `t01-extra.mjs` e
  `t01-400.mjs`, que só leem). O `urls14.mjs` gerou 462 rotas.

### Pilha no fim desta etapa

| Contêiner | Porta no host | Imagem | Banco | Configuração |
|---|---|---|---|---|
| `qaf14-db` | nenhuma (5432 só na rede) | `postgres:16-alpine` | `qaf14`, `qaf14x` | usuário `qaf14`, senha `QaF14Senha123` |
| `qaf14-fase` | `127.0.0.1:28141` | `qaf14-fase:latest` | `qaf14` | `RateLimiting__WritesPerMinute=100000` |
| `qaf14-l30` | `127.0.0.1:28142` | `qaf14-fase:latest` | `qaf14` | **sem** `RateLimiting__WritesPerMinute` |
| `qaf14-main` | `127.0.0.1:28143` | `qaf14-main:latest` | `qaf14` | — |
| `qaf14-x` | `127.0.0.1:28145` | `qaf14-fase:latest` | `qaf14x` | `RateLimiting__WritesPerMinute=100000` |
| `qaf14-fwd` | `127.0.0.1:28146` | `qaf14-fase:latest` | `qaf14` | limite 3, `ForwardedHeaders__KnownNetworks__0=172.18.0.7/32` |
| `qaf14-proxy` | nenhuma | `curlimages/curl:latest` | — | `sleep infinity`, IP `172.18.0.7` na `qaf14-net` |
| `qaf14-cfg` | (28144, **não criado**) | fase | `qaf14` | efêmero, do bloco K |

Todas as APIs com `ASPNETCORE_ENVIRONMENT=Development` e `IndexRatesImport__Enabled=false` (log:
"Importação de cotações desligada"). Logs de partida: nenhum `fail:`; só o aviso `warn:
HttpsRedirectionMiddleware[3] Failed to determine the https port for redirect.`, que a `main` também
dá (ver O1).

## Veredito parcial

**COM BUGS BLOQUEANTES** (Parte A): **1 BUG de severidade alta** (C06, 500 no aporte que disputa com o `DELETE` do mesmo
título), anterior à fase (a `main` também dá 500) mas que a RN-06 ("Em todos os casos, repetir a operação resolve", 409 para a
disputa) e o critério do roteiro ("qualquer 500") tornam bloqueante. Todo o resto da Parte A está OK. O veredito final é do
relatório consolidado.

| Cenário | Resultado |
|---|---|
| Preparação | OK, com desvio D1 (cópia do volume, não do contêiner) e D2 (consulta da foto corrigida) |
| QA14-00 Preparação e linha de base | OK |
| QA14-T01 Leituras byte a byte, `main` contra fase | **OK** (462 de 462 idênticas) |
| QA14-T02 Respostas de escrita | **OK** (23 de 24 idênticas; a 24ª é a prevista) |
| QA14-T03 Swagger | **OK**; RISCO baixa: `Retry-After` não documentado |
| QA14-R01 Notação e escala da taxa | **OK**; RISCO baixa: literal de 29 dígitos arredondado e aceito |
| QA14-R02 Teto na alteração | **OK**; RISCO baixa: `indexType` do corpo do PUT ignorado sem aviso |
| QA14-R05 Legados reais | **OK**; RISCO média (previsto): um legado estourado leva o resumo a 400 |
| QA14-R03 Título legado | **OK**; RISCO média (do roteiro): a mensagem não diz que a taxa já gravada é a que excede |
| QA14-R04 `indexType` | **OK** |
| QA14-C01 a C05, C08, C09 | **OK** |
| QA14-C06 DELETE e aporte | **BUG (alta)** |
| QA14-C07 Rajada | **OK**; RISCO baixa: 83% de 409 na rajada paralela |
| QA14-C10 Servidor | RISCO baixa (só o log do BUG 1) |
| QA14-T04 `.http`, README, Compose, front | **OK**; sem BUG; um ponto do README (`PATCH`) depende do L03 (Parte B) |

Contagem (20 cenários numerados executados: 00, T01 a T04, R01 a R05, C01 a C10): **OK 18** (alguns com RISCO anexo), **RISCO 1** (C10, só reflexo do BUG 1), **BUG 1** (C06), **NÃO EXECUTADO 0**. RISCOs registrados: 8 (Retry-After não documentado, literal de 29 dígitos arredondado, `indexType` do PUT ignorado, mensagem do PUT em legado, um legado estourado leva o resumo a 400, 83% de 409 na rajada, log do BUG 1, README sem `PATCH` a confirmar na Parte B).

## Cenários

### QA14-00, Preparação e linha de base: OK

- `GET /api/assets` na fase: **101 títulos**; `GET /api/positions`: **355 aportes**. Os mesmos números da
  foto do Compose (`asset|101`, `position|355`).
- **L**: `GET /api/indexes/Cdi?from=2026-11-18&to=2026-12-08` termina em
  `{"indexType":"Cdi","referenceDate":"2026-12-04","value":0.050788}`; confirmado por SQL
  (`max(reference_date)` Cdi = 2026-12-04, Ipca = 2026-10-01).
- `GET /api/portfolio/summary` na fase e na `main`: **200** nas duas, **268526 bytes** nas duas,
  **idênticos byte a byte** (`cmp`); 0,26 s cada (a primeira chamada de cada contêiner levou 0,42 s e
  1,76 s, partida a frio). `referenceDate` padrão = 2026-12-07 nas duas, 355 itens, 87 títulos em
  `byAsset`. Nenhum caso de a `main` dar 500 e a fase 400.
- Log de `qaf14-fase`: nenhum `fail:` nem `exception`; `Hosting environment: Development`,
  `Now listening on: http://[::]:8080`.
- Cabeçalhos de `GET /api/assets` na fase: `Content-Type: application/json; charset=utf-8`, `Date`,
  `Server: Kestrel`, `Transfer-Encoding: chunked` (nada de `X-RateLimit-*` nem `Retry-After`).
- O mesmo SQL das EF mostra `xmin` na lista de colunas de `fixed_income_asset` (`SELECT ... f.rate,
  f.xmin`): o token de concorrência da F14 é a coluna de sistema, sem coluna nova no esquema (o esquema
  copiado não tem coluna extra; é consistente com a migração `F14AssetConcurrencyToken`).

Fotografia dos legados acima do teto na carteira copiada (para a R05 e o R03):

| Nome | Id | Indexador | Taxa | Aportes |
|---|---|---|---|---|
| QA-X bigrate3 | `d9176dcc-f07f-4611-99df-d07124a440ac` | PreFixed | 999999999999 | 0 |
| QA-X bigrate4 | `5b3f7506-8b51-4c04-92ed-6a0bb7acf000` | PreFixed | 100000000000 | 0 |

Nenhum título da carteira copiada está acima do teto de CDI (500; o maior dos 5 CDIs acima de 100 é 120)
nem de IPCA (o maior é 6). Os dois legados de PreFixed não têm aportes, e a projeção por título deles
é **200** nas duas APIs (resposta com totais zero).

### QA14-T01, Leituras byte a byte, `main` contra fase: OK

Rodado antes de qualquer escrita no `qaf14` (`select count(*)` antes e depois: 101 títulos e 355
aportes; `foto.sql` do banco igual à foto do Compose depois do T01).

```
node urls14.mjs $BF > urls-t01.txt            # 462 linhas
node compara14.mjs $BM $BF < urls-t01.txt
-> 462 rotas: 462 idênticas (status, corpo e nomes de cabeçalho), 0 diferentes
```

Composição das 462 rotas (fase): 202 `projection` de título (101 títulos, sem data e com
`referenceDate=2026-06-30`), 142 `projection` de aporte (71 amostras, mesmos dois formatos), 102
`GET /api/assets/{id}` (101 + o id zerado e `abc`), cinco resumos (sem data, 2025-12-31, 2030-01-02,
2050-12-30 e a data inválida `31-12-2025`), as quatro rotas de índice (CDI e IPCA, listagem e
acumulado, mais `PreFixed`), `/api/assets`, `/api/positions`, `/health`, `/swagger/index.html` e
`/api/nada`.

- Status na fase: **200 = 425, 400 = 35, 404 = 2, nenhum 5xx.** Os 400 e 404 são os mesmos da `main`
  (corpo idêntico): 30 projeções de aporte com `referenceDate=2026-06-30` anterior ao aporte ("A data de
  referência não pode ser anterior à data de aporte."), 2 projeções de aporte sem data com a data
  padrão (2026-12-07) anterior ao aporte (aportes em 2026-12-15 e 2030-12-31, "Informe referenceDate."),
  `PreFixed` no índice ("Só há cotação para CDI e IPCA."), `abc` ("O valor do campo 'id' é inválido."), a
  data `31-12-2025` ("O valor do campo 'referenceDate' é inválido."), o id zerado (404), `/api/nada`
  (404 "Recurso não encontrado.").
- **Nenhum estouro, em nenhuma das duas APIs.** Não há na carteira copiada título legado com aporte e
  taxa acima do teto, então a exceção prevista pela spec ("`main` 500 e fase 400 com 'O fator de
  crescimento está fora do intervalo representável.'") **não ocorreu**: nada a levar para a R05 vindo do
  T01.
- Cabeçalhos: o `compara14` compara só os nomes; um passo extra (`t01-extra.mjs`) comparou também os
  **valores** de todos os cabeçalhos (fora `Date`) nas 462 rotas: **0 diferenças**, e **nenhum
  cabeçalho** `X-RateLimit-*`, `Retry-After` ou `Forwarded` apareceu em leitura. `HEAD /api/assets` nas
  duas APIs: `diff` só na linha `Date` (um segundo de diferença entre as duas chamadas).

Sem BUG e sem RISCO.

### QA14-T02, Respostas de escrita, `main` contra fase: OK

`compara14.mjs $BM $BF < urls-t02.txt` (24 escritas inválidas, nenhuma grava): **24 rotas, 23 idênticas
(status, corpo e nomes de cabeçalho), 1 diferente**, a prevista pela spec:

```
POST /api/assets {... "rate":2000000000000 ...}   status main 400, fase 400
   main  "Rate deve ser menor que 1000000000000."
   fase  "Rate deve ser no máximo 100 para títulos indexados a PreFixed."
```

Status das 24 na fase: 400 (corpo vazio, `[]`, `null`, texto, nome vazio, datas invertidas, `Xyz`, `Selic`, taxa 0,
-1, 10.1234567, 2e12, `PUT {}`, id `abc` em PUT e DELETE), 404 (aporte, PUT e DELETE com id zerado, `/api/nada`), 405
(`PUT /api/positions`). Todos no envelope. `text/plain` no `POST /api/assets`: **415 nas duas** (sem corpo de envelope, anterior à
fase). Válidas, nas duas APIs: `POST` 201, `PUT` 200 com `{id,name,issuer,assetType,indexType,rate,issueDate,maturityDate}`
(chaves iguais), aporte 201, `DELETE` do título com aporte 400 (iguais na `main` e na fase). Sem BUG. A mensagem da RN-19 para
`2000000000000` deixa de dizer "menor que 1000000000000": é o previsto; observação para o front (RISCO baixo da lista do
roteiro, sem ação).

### QA14-T03, Swagger: `main` contra fase, e o 429 documentado contra o real: OK (com um RISCO baixo)

`swdiff14.mjs $BM $BF`: **"Swagger: só aditivo, 429 em toda escrita e 409 nas três rotas"**. 429 em `POST /api/Assets`,
`PUT` e `DELETE /api/Assets/{id}`, `POST /api/Positions` (4 operações, nenhuma leitura); 409 em `PUT` e `DELETE
/api/Assets/{id}` e `POST /api/Positions`. Códigos por rota: POST assets 201,400,429; PUT 200,400,404,409,429; DELETE
204,400,404,409,429; POST positions 201,400,404,409,429. O schema do 409 e o do 429 é **o mesmo do 400 da mesma rota**
(`AssetResponseApiResponse`, `ObjectApiResponse`, `PositionResponseApiResponse`: `statusCode`, `success`, `message`,
`data`). O corpo real do 409 (C01, abaixo) tem exatamente essas quatro chaves; o do 429 é da Parte B (L01).

- **RISCO (baixa):** o 429 não documenta o cabeçalho `Retry-After` (`headers: -` nos quatro 429): o cliente gerado a
  partir do OpenAPI não o enxerga. É o RISCO que o roteiro previu.

### QA14-R01, Notação e escala da taxa no cadastro: OK

`taxas.mjs` com os 47 literais do roteiro (34 em PreFixed, 9 em Cdi, 4 em Ipca), fase e `main`
sobre o mesmo banco; saída em `out/r01.txt`. **Nenhum 5xx (`grep -c -- '-> 5'` = 0).** Resultado na fase:

| Literal | Fase | `main` |
|---|---|---|
| `100`, `100.0`, `100.000000`, `100.0000000`, `1e2`, `1E2`, `1e+2`, `10e1`, `0.1e3` (PreFixed) | 201, `GET` mostra `100.000000` | igual |
| `500`, `500.0`, `500.000000`, `500.0000000`, `5e2`, `5E+2`, `0.0000005e9` (Cdi) | 201, `GET` mostra `500.000000` | igual |
| `100`, `1e2`, `100.0000000` (Ipca) | 201 | igual |
| `100.000001`, `100.0000001` (PreFixed), `100.000001` (Ipca), `500.000001`, `500.0000001` (Cdi) | **400 "Rate deve ser no máximo 100 (500) para títulos indexados a PreFixed (Ipca, Cdi)."**, teto formatado `100`/`500` | `main`: 201 em `100.000001`, `500.000001`; 400 de casas decimais nos de 7 casas |
| `100.00000000000000000000000001` (PreFixed) | 400 RN-19 | 400 de casas decimais |
| `99.99999999999999999999999999999` | **201**, resposta com `100.00000000000000000000000000`, `GET` `100.000000` (a desserialização arredondou para o teto) | igual |
| `99.9999999`, `1e-7` | 400 "no máximo 6 casas decimais" | igual |
| `99.999999`, `1e-6`, `0.000001` | 201 | igual |
| `0`, `-0`, `0.0`, `-0.0`, `-0.000001`, `-100` | 400 "maior que zero" | igual |
| `1e12`, `1e28` | 400 RN-19 | 400 "menor que 1000000000000" |
| `1e29`, `79228162514264337593543950336`, `1e400` | 400 "O valor do campo 'rate' é inválido." | igual |
| `null`, `true`, `[100]`, `{}` | 400 "O valor do campo 'rate' é inválido." | igual |
| `"100"` (texto) | **201** (`100`) | igual |

- A taxa no teto é aceita em toda notação e escala testada, e o teto + 0,000001 é recusado nos três indexadores,
  como a RN-19 manda. A mensagem é a da RN-19 com o teto como `100` e `500`, e o indexador certo.
- O 201 devolve o `rate` com a **escala do literal** (`100.0000000`, `500.0`) e o `GET` com a da coluna
  (`100.000000`): comportamento igual ao da `main`, anterior à fase.
- **RISCO (baixa):** `99.99999999999999999999999999999` é arredondado em silêncio para 100 e aceito (o roteiro previu
  este RISCO; a `main` faz igual). `"100"` como texto é aceito na fase e na `main` (o roteiro esperava 400 "igual à `main`":
  a igualdade vale, o 201 também é da `main`; anterior à fase, sem ação para a F14).
- Os 51 ids criados estão em `ids.txt` (prefixo `R01-taxa`).

### QA14-R02, Teto na alteração: OK

`PUT` no título PreFixed sem aporte (`RA`) e no Cdi com aporte (`RB`); saída em `out/r02.txt`.

| Requisição | Resultado |
|---|---|
| PreFixed `100`, `1e2`, `100.0000000` | **200** (a resposta repete a escala do literal) |
| PreFixed `100.000001` | **400** "Rate deve ser no máximo 100 para títulos indexados a PreFixed." |
| PreFixed `0`, `-0`, `1e400` | 400 "maior que zero" (os dois primeiros), 400 "O valor do campo 'rate' é inválido." |
| Cdi com aporte `500` e `5e2` | **200** (taxa alterável com aportes, RN-06) |
| Cdi com aporte `500.000001`, `501` | **400** "... no máximo 500 para títulos indexados a Cdi." |
| `indexType:"Cdi"` no corpo do PUT de um PreFixed, taxa 500 | **400** "... no máximo 100 para títulos indexados a PreFixed." (o `indexType` do corpo é ignorado) |
| datas alteradas (2025-02-01) e taxa 501 juntas, título com aporte | 400 só com "Não é possível alterar IssueDate ou MaturityDate de um título com aportes." (a regra das datas vem antes do teto) |

Os dois `GET` finais mostram o estado da última alteração aceita (`100.000000` e `500.000000`): nenhum PUT recusado alterou o
título. **RISCO (baixa):** o `indexType` enviado no corpo do `PUT` é ignorado sem aviso (o 400 acima não diz que ele foi
ignorado); a mensagem cita o indexador gravado, o que é coerente.

### QA14-R05, Legados reais na carteira copiada: OK (executado antes do R03, como pedido)

A carteira copiada tinha **2** títulos acima do teto, `QA-X bigrate3` (PreFixed 999999999999) e `QA-X bigrate4` (PreFixed
100000000000), ambos sem aporte (nenhum de Cdi ou Ipca). O R01 e o R04 (rodados na `main` contra o mesmo banco) gravaram
mais **13** títulos acima do teto (CDI 501 e 1000000, IPCA 500 e 1000000, PreFixed e IPCA 100.000001, CDI 500.000001), que
são, na prática, legados pós-fase. `out/r05-legados.txt` lista os 15. Em todos: `GET` 200, projeção do título **200 na
fase e na `main`** (sem aportes, totais zero), resumo da carteira 200 nas duas.

Extras que o roteiro não pede e que fecham a prova (o R03 e o R03b repetem a ideia com aporte):

- `PUT` só de nome em `QA-X bigrate4` (taxa 100000000000 repetida): **fase 400** "Rate deve ser no máximo 100 para títulos
  indexados a PreFixed." (a RN-19, "mesmo quando a requisição repete a taxa antiga"), `GET` depois igual ao de antes;
  `main` 200. Nota: esse `PUT` foi dado também na `main` (200, nome mudou para `QA-X bigrate4 x`); o nome foi
  **restaurado** por SQL (`update fixed_income_asset set name='QA-X bigrate4'`). A carteira copiada (`qaf14`) tem essa
  única alteração; o banco do Compose não foi tocado.
- **Título legado com aporte e taxa 999999999999,999999 (PreFixed) até 2050** (R03b, SQL; ver abaixo): a `main` **e** a
  fase respondem 400 "O fator de crescimento está fora do intervalo representável." nas duas projeções e no resumo com
  `referenceDate` a partir de 2030; sem `referenceDate`, 200 nas duas. Não houve 500 em nenhuma. Isto confirma que a `main`
  já devolvia 400 com esta mensagem; a exceção prevista pela spec ("`main` 500 e fase 400") **não foi observada** neste dado.
- **RISCO (média), como previsto:** um único título legado estourado (aporte + taxa gigantesca + vencimento longe) leva o
  **resumo inteiro** com `referenceDate` no futuro a 400. Sem `referenceDate` (data padrão, 2026-12-07) o resumo ficou 200
  nos dois casos testados. Na carteira copiada não há aporte em título acima do teto (QA-X bigrate3 e 4 não têm), então o
  resumo da carteira real continua 200; não há título na carteira do Matheus que cause isto hoje.

### QA14-R03, Título legado acima do teto: OK

Três títulos gravados por SQL (`qaf14`): PreFixed 150, Ipca 100.5, Cdi 999999999999.999999. Saída em `out/r03.txt`.

- `GET /api/assets/{id}` **200** nos três; o id aparece em `GET /api/assets` (1 vez cada).
- **Aporte no PreFixed 150: 201** (a RN-19 fala em alterar o título, não em aportar nele); o `GET` do título é
  **idêntico antes e depois do aporte** (a "toca" interna não muda dado nenhum).
- Projeção do aporte, do título e resumo (`2025-12-31` e `2026-06-30`): **200 nas seis**.
- `PUT` só de nome com `rate:150`: **400** "Rate deve ser no máximo 100 para títulos indexados a PreFixed." (RN-19). `PUT` Cdi
  com `rate:999999999999.999999` só de nome: **400** "... no máximo 500 ... Cdi.". `PUT` que baixa o PreFixed para `100`:
  **200**. `DELETE` do Ipca legado sem aporte: **204** (o mesmo de um título normal).
- **RISCO (média) do roteiro, a avaliar pelo Matheus:** a mensagem do PUT recusado ("Rate deve ser no máximo 100...") não diz
  que é a taxa **já gravada** que está acima do teto. Como o front reenvia o formulário inteiro, o usuário vê no campo a taxa
  que está enviando; a mensagem não é falsa, mas não ajuda quem só queria renomear. Sem BUG.

Ids em `ids.txt` (`R03`). O legado PreFixed ficou com taxa 100 e um aporte; o Cdi legado ficou intacto.

### QA14-R04, `indexType` fora do comum: OK

Fase e `main`, taxas 500, 501 (e 1000000 na segunda rodada); saída em `out/r04.txt` e `out/r04b.txt`. **Nenhum 500.**

| `indexType` | Fase | `main` |
|---|---|---|
| `2`, `1`, `0`, `99`, `-1` (número) | 400 "O valor do campo 'indexType' é inválido." | igual |
| `"cdi"`, `"CDI"`, `" Cdi"`, `"Cdi "` | 500 -> **201**; 501 -> **400** "... no máximo 500 para títulos indexados a Cdi." | 500 e 501 aceitos |
| `"PreFixed,Cdi"` | resolvido como Cdi (`GET` mostra `"indexType":"Cdi"`): 500 -> 201, 501 -> 400 (Cdi) | igual, sem teto |
| `"Cdi,Ipca"`, `"Ipca,Cdi"`, `"3"`, `"99"`, `"-1"` | 400 "IndexType inválido: ..." (nenhum nome inventado) | igual |
| `"2"` (texto, Ipca) | 500 -> 400 "... no máximo 100 para títulos indexados a Ipca." | 201 |
| `"1"` (texto, Cdi) | 500 -> 201, 501 e 1000000 -> 400 | 201 |
| `null` | 400 "O campo 'IndexType' é obrigatório." | igual |

O teto segue o indexador resolvido (maiúsculas, espaços, lista de flags, número em texto) e nunca o nome errado. Nenhum
`indexType` fora do enum chega à gravação.

### QA14-C01, Duplo aporte no mesmo título: OK

`corrida.mjs $BF aporte-aporte 30` (`out/c01.txt`): **`POST:201 + POST:409` em 29 rodadas, `POST:201 + POST:201` em 1**;
nenhum 409+409, nenhum 500, contagem no banco igual às respostas 201, "sem achados". Um 409 inteiro (`out/c01-409.txt`):

```
HTTP 409
content-type: application/json; charset=utf-8
{"statusCode":409,"success":false,"message":"O título foi alterado por outra requisição. Consulte-o de novo e repita a operação.","data":null}
```

Envelope e mensagem iguais aos da spec (o `corrida.mjs` conferiu os 29 pelo texto exato). O 409 de 29 em 30 rodadas é o
esperado em requisições disparadas no mesmo instante, sem 409+409.

### QA14-C02, Alteração de datas e aporte: OK

`datas-aporte`, 30 rodadas: **`POST:409 + PUT:200` 27, `POST:201 + PUT:409` 3**. Nenhum `200+201`, nenhum
aporte fora da vigência, nenhum `ACHADO (RN-06)`. Nas 3 rodadas em que o aporte foi aceito, o PUT que movia a emissão para
depois do aporte levou 409 (o aporte ficou antes da nova emissão só porque o PUT não foi aplicado). RN-06 mantida.

### QA14-C03, Alteração só de nome e taxa simultânea a um aporte: OK

`nome-aporte`, 30 rodadas: **`POST:409 + PUT:200` 29, `POST:201 + PUT:409` 1**. 409 em **30 de 30 rodadas** (a chance de o
usuário ver o erro numa alteração inocente, quando as duas chegam juntas, é de 100% neste teste de disparo simultâneo; num
uso humano as duas dificilmente chegam em milissegundos). Combinações aceitáveis, nenhum achado.

### QA14-C04, Dois PUT no mesmo título: OK

`put-put`, 30 rodadas: **`PUT:200 + PUT:409` em todas as 30**. O nome final foi sempre o do PUT que respondeu 200.

### QA14-C05, DELETE e PUT: OK

`delete-put`, 30 rodadas: **`DELETE:204 + PUT:409` 24, `DELETE:409 + PUT:200` 6**. Nunca os dois aceitos; DELETE aceito
implicou título 404; nenhum 500. Na `main` (extra, 10 rodadas): `DELETE:204 + PUT:500` 9 vezes e `DELETE:204 + PUT:200` 1: a fase
corrigiu o 500 que a `main` dava neste par.

### QA14-C06, DELETE e aporte: **BUG (alta)**

`delete-aporte`, 50 rodadas (`out/c06.txt`): **`DELETE:204 + POST:500` em 48 rodadas, `DELETE:409 + POST:201` em 2.** Em
nenhuma rodada houve os dois aceitos nem aporte órfão (a chave estrangeira protege o banco: 0 posições sem título depois), mas
**o `POST /api/positions` que perde a corrida contra o `DELETE` responde 500** em vez de 404 ou 409. Log do contêiner
(`docker logs qaf14-fase | grep -iE '23503|foreign key'`): **48** `fail: ExceptionHandlingMiddleware` e **48** `fail: EF Update[10000]`,
todos `Npgsql.PostgresException 23503: insert or update on table "position" violates foreign key constraint
"FK_position_fixed_income_asset_asset_id"`, via `DbUpdateException` (não `DbUpdateConcurrencyException`). Detalhes no BUG 1
abaixo. Na `main` (extra, 20 rodadas, `out/c06-main.txt`): `DELETE:204 + POST:500` 18 e `DELETE:500 + POST:201` 2: o 500 é
**anterior à fase**; a F14 só fechou a variante `DELETE:500` (agora `DELETE:409`), não a `POST:500`.

### QA14-C07, Rajada de 10 aportes e a repetição: OK, com RISCO (baixa)

`rajada`, 20 rodadas (`out/c07.txt`): por rodada **1, 2 ou 3 dos 10 aportes foram aceitos** (1: 9 rodadas, 2: 9, 3: 2) e 7 a 9
levaram 409 (167 de 200 = 83%). **Todas as repetições, em sequência, depois do 409 deram 201** e o banco terminou com 10
aportes por título (nenhum achado). **RISCO (baixa):** mais da metade da rajada com 409 (83%): um front que importa vários
aportes do mesmo título **em paralelo** falha quase sempre na primeira tentativa; em sequência ou com repetição funciona.
O arquivo `$QA/out/A-C-done` foi criado ao fim deste cenário.

### QA14-C08, Títulos diferentes não disputam: OK

`independentes`, 30 rodadas: **`POST:201 + POST:201` em 30 de 30**, zero 409. O script imprimiu 30 `ACHADO ... 1 aportes no
banco, 2 respostas 201`, que é **falso positivo do `corrida.mjs`** (D6, abaixo): nesse cenário ele conta as duas respostas
201 mas só lê os aportes de um dos dois títulos. Conferência por SQL: dos 60 títulos `QA-F14 C independentes%`, **60 têm
exatamente 1 aporte**.

### QA14-C09, Fluxo sequencial sem disputa: OK

Saída em `out/c09.txt`. 3 `PUT` 200; 3 vezes (aporte -> id, PUT 200); `PUT` das datas com aportes **400** "Não é possível
alterar IssueDate ou MaturityDate de um título com aportes."; `DELETE` com aporte **400**; `PUT` e `DELETE` em sequência
**204**; depois de uma disputa real (`[201, 409]`) os **5 aportes sequenciais deram 201** (o token de versão não fica velho).
Nenhum 409 em fluxo sem disputa.

### QA14-C10, O servidor durante as corridas: RISCO (baixa), derivado do BUG 1

`out/c10-log.txt`. O log tem 1056 linhas com `fail:` ou `exception`, **todas das 48 falhas do C06**
(`DbUpdateException ... 23503`, 144 repetições por contexto de pilha): **nenhuma** vem de 409 (os 409 **não** são
registrados como `fail:`, e não há stack trace de conflito: bom). Fora isso: 13124 linhas `info: EF Command` (Development),
1 `warn: HttpsRedirectionMiddleware[3]` da partida (O1). Memória `qaf14-fase` 134,6 MiB, CPU 1,2%; `qaf14-db` 79,9 MiB.
`pg_stat_activity` do banco `qaf14`: **12** conexões para as 4 APIs que o usam (fase, l30, main, fwd): sem vazamento.

### QA14-T04, `.http`, README, Compose e o front: OK (sem BUG; um ponto do README depende da Parte B)

- **`.http`**: o exemplo novo ("Cadastro rejeitado: taxa CDI acima do teto de 500%") reproduzido por `curl`: **400** com
  "Rate deve ser no máximo 500 para títulos indexados a Cdi." OK. O `.http` não cita 409 nem 429 (nenhum exemplo novo
  para eles: aceitável, a spec só pediu o do teto).
- **Compose** (`docker compose config`, só lê o arquivo): portas `8080` e `5432` com `host_ip: 127.0.0.1`;
  `RateLimiting__WritesPerMinute: "1000"`. OK.
- **Front**: `renda-fixa-web/e2e/compose.yml` **não tem** `RateLimiting`, e `openapi/renda-fixa-api.json` tem **0**
  ocorrências de `"429"`: é a pendência O-4 da validação (observação, sem severidade). O README já avisa do `e2e/compose.yml`.
- **README, afirmação por afirmação** (a Parte B prova as marcadas "B"):

| Afirmação | Cenário | Situação |
|---|---|---|
| teto 100 PreFixed, 100 Ipca, 500 Cdi, inclusivo; 400 acima, na criação e na alteração | R01, R02, R04 | **confere** |
| "Títulos antigos acima do limite continuam legíveis em consultas e projeções" | R03, R05 | **confere** (GET, lista, projeção, resumo: 200) |
| "para alterá-los, a nova taxa precisa ficar dentro do teto, mesmo quando repete a taxa antiga" | R03, R05 | **confere** |
| Estouro: "projeção por aporte ou por título, resumo da carteira ... devolvem 400" | R03b (neste relatório), X (B) | confere para projeção e resumo; "acumulado de indexador" é da Parte B |
| 409 em "datas x aporte", "dois aportes", "nome/taxa x aporte", "dois PUT", "PUT x DELETE" | C01 a C05 | **confere**; `repetir a operação` resolve (C07, C09) |
| 409 / "recusa a operação concorrente" no **DELETE x aporte** | C06 | **não confere**: o README não menciona este caso e a API devolve **500** (BUG 1) |
| "30 por minuto por IP por padrão", "429 com `Retry-After`", "leituras e `/health` não têm limite", "abrange `POST`, `PUT` e `DELETE`", "valor inválido impede de subir", "CIDR inválido: exit code 1" | L01, L03, K01, K02 (B) | **B** (a spec inclui `PATCH`; o README só cita três métodos: BUG de baixa a confirmar no L03) |

Sem BUG em `.http`, README (nas partes que este lado prova) e Compose.

## Desvios do roteiro

**D1. `fixedincome-db` não existia (só o volume).** O roteiro previa o contêiner parado e a decisão 2
(`docker start`). `docker ps -a` estava vazio e `docker inspect fixedincome-db fixedincome-api` deu
"no such object" (os contêineres do Compose foram removidos, sem `-v`, provavelmente pela própria
validação). Não havia o que iniciar. O que foi feito, sem tocar o volume original:

1. `docker volume create qaf14-compose-copy` e cópia do volume com `alpine` montando o original em
   **somente leitura** (`-v renda-fixa-api_fixedincome-db-data:/from:ro`), 63,1 MB; o `PG_VERSION` é 16 e
   não havia `postmaster.pid` (desligamento limpo, `database system was shut down at 2026-12-08 06:28:00
   UTC`);
2. `postgres:16-alpine` temporário (`qaf14-dump`, sem porta, sem rede) sobre a **cópia**, só para foto e
   `pg_dump`;
3. contêiner e volume de cópia removidos; `docker volume ls` depois: **igual ao início**. O volume do
   Compose nunca foi montado em escrita nem aberto por um Postgres.

É a mesma intenção da decisão 2 (ler o banco do Compose só para o `pg_dump`) por um caminho que não
precisa do contêiner. Se o Matheus preferir recriar o contêiner do Compose, é decisão dele; o QA não o
fez (nada de `docker compose up`). Na limpeza, o passo "parar o `fixedincome-db`" **não se aplica**
(nada foi iniciado); o estado final do Compose é o encontrado (nenhum contêiner).

**D2. Consulta da foto (`FOTO`) do roteiro não roda.** `id||asset_id` dá `operator does not exist:
uuid || uuid`, e `rate`, datas e `value` também precisam de conversão. Troquei por casts `::text`
(arquivo `scratchpad/qaf14/foto.sql`), e as fotos de "antes" e da cópia usam a mesma consulta. A foto
do Compose do T01 e a da limpeza usam **`foto.sql`** (`docker exec -i qaf14-db psql ... < foto.sql`), não
a variável `$FOTO` do roteiro. Para a limpeza, sem o contêiner `fixedincome-db`, a prova de "Compose
intacto" é o `diff` de volumes e a ausência de contêineres.

**D3. `curl -o` com caminho.** O `curl` do Git Bash é o `curl.exe` do Windows: com
`MSYS_NO_PATHCONV=1`, `-o /c/Users/...` falha. Use `$QAW` (`C:/...`) em `-o`. O `wc`, `cmp` e `diff` usam
`$QA`.

**D4. `git -C "$REPO"` com `MSYS_NO_PATHCONV=1` falha** (o Git for Windows não entende `/c/...`):
use `cd "$REPO"` antes do `git archive`.

**D6. `corrida.mjs`, cenário `independentes`: falso positivo.** O script soma como "aceitos" os 201 dos dois títulos do par, mas lê os aportes só de um (`ps.length !== aceitos`): imprime `1 aportes no banco, 2 respostas 201` em todas as rodadas. Conferido por SQL (60 títulos, 60 com 1 aporte): não é defeito da API. Corrigir o script do roteiro para contar por título.

**D5. Variáveis e funções em arquivo.** Em vez de repetir os passos 0, 3 e 4 em cada
terminal, os dados e as funções estão em `scratchpad/qaf14/vars.sh` (`source` basta).

## Instruções para as frentes seguintes

`source "C:/Users/matheuss/AppData/Local/Temp/claude/s/715323892077/scratchpad/qaf14/vars.sh"` no Git
Bash define `REPO`, `WEB`, `QA`, `QAW`, `PG`, `CS`, `CSX`, `BF`, `BL`, `BM`, `BC`, `BX`, `BW`, `PIP`, as
funções `sq`, `sqx`, `restaura`, `reset_l30`, `api`, `post`, `put`, `del`, `st`, `id`, `titulo`,
`aporte`, `legado` (todas como no roteiro) e `B=$BF`. Nenhuma porta foi trocada (28141 a 28146 estavam
livres). O `cfg()` e o `px()` da K e da L08 ainda são os do roteiro (copiar de lá).

- `$QA/out/ids.txt` ainda não existe: ninguém escreveu no `qaf14` nem no `qaf14x`. Crie ao primeiro
  dado e use o formato `nome id banco`.
- **Nunca rode L05, L06 e L08 junto com C01 a C07 ou X04** (medem tempo).
- `qaf14-x`: `qaf14x` tem 0 títulos e 0 aportes, e a `index_rate` está restaurada (1820 linhas,
  `60137f7e...`); cada cenário X entre dois `restaura`.
- `qaf14-fwd` e `qaf14-proxy`: o IP do proxy é `172.18.0.7` (`$PIP`); se o proxy for recriado o IP pode
  mudar e a `qaf14-fwd` precisa subir de novo com o IP novo. O limitador da `qaf14-fwd` nunca recebeu
  escrita (só `GET /health`, que não conta).
- `qaf14-l30` e `qaf14-fwd` também não receberam escritas: janela de 30 e de 3 intactas.
- `qaf14-cfg` não existe; a K cria e remove.
- A fase e a `main` leem o **mesmo** banco `qaf14`: uma escrita em `qaf14-fase` aparece na `main`; para
  comparar leituras depois de escritas, as duas ainda dão o mesmo resultado, mas o T01 só vale para o
  estado inicial (que ficou registrado: 101/355, foto no passo 2).
- **Limpeza (roteiro, final):** o passo `docker stop fixedincome-db` e o `foto` do Compose não se
  aplicam (ver D1 e D2). O resto vale: `docker rm -f qaf14-fase qaf14-l30 qaf14-main qaf14-x qaf14-fwd
  qaf14-cfg qaf14-proxy qaf14-db`, `docker network rm qaf14-net`, `docker rmi qaf14-fase:latest
  qaf14-main:latest` e conferir `docker volume ls -q | sort | diff - $QA/antes-volumes.txt`. **Atenção:** o `qaf14-db` criou um volume anônimo (`fabab731f205...`, `/var/lib/postgresql/data`); `docker rm -f` o deixa para trás e o `diff` de volumes falha. Use `docker rm -fv qaf14-db` (ou `docker volume rm fabab731f2051fd71e652b0b8c3297f64eb63e5ac95c20980931a00cf680a580`).

## Lista de bugs

Ordenada por severidade. Nenhum bug de média ou baixa na Parte A. A Parte B soma os dela no consolidado.

### BUG 1 (alta): `POST /api/positions` que perde a corrida contra o `DELETE` do mesmo título responde 500

Anterior à fase em parte (a `main` também responde 500 neste par), mas a RN-06 e o critério do roteiro ("qualquer 500") o
tornam bloqueante: a F14 trata a disputa com 409 e deixou escapar justamente a combinação em que o `DELETE` grava antes.

**Passos (C06).** Reproduz-se só com requisições simultâneas; o script do roteiro faz a rodada:

```
node js/corrida.mjs http://localhost:28141 delete-aporte 50
# por rodada: POST /api/assets (QA-F14 C delete-aporte N); depois, ao mesmo tempo:
#   DELETE /api/assets/{id}
#   POST   /api/positions  {"assetId":"{id}","investedAmount":1000,"applicationDate":"2025-06-02"}
```

**Obtido (`out/c06.txt`).** 50 rodadas: `{"DELETE:204 + POST:500":48, "DELETE:409 + POST:201":2}`.

```
POST /api/positions -> 500
{"statusCode":500,"success":false,"message":"Ocorreu um erro interno. Tente novamente mais tarde.","data":null}
```

Log do contêiner (48 vezes `fail: FixedIncome.Api.Middleware.ExceptionHandlingMiddleware[0]`, causa):

```
Microsoft.EntityFrameworkCore.DbUpdateException: An error occurred while saving the entity changes.
 ---> Npgsql.PostgresException (0x80004005): 23503: insert or update on table "position" violates foreign key
      constraint "FK_position_fixed_income_asset_asset_id"
```

Estado final lido depois: título 404, nenhuma posição órfã (a chave estrangeira protege o banco), nenhum aporte fora da
vigência. O dano é só o status e o ruído no log: o front vê "Ocorreu um erro interno" onde deveria ver 404 ("título não
encontrado") ou 409 ("repita a operação").

**Esperado.** 404 "Título com id ... não encontrado." (o título já foi removido quando o aporte grava) ou 409 com a mensagem
da spec; nunca 500. Fonte: RN-06 ("repetir a operação resolve" e a tradução da disputa para 409), a regra do agente de QA
("entrada inválida deve virar 4xx; 500 é sempre achado") e o critério de severidade do roteiro ("qualquer 500", alta). A
causa, olhando o código só depois de reproduzir: `PositionRepository.AddAsync` traduz só `DbUpdateConcurrencyException` em
`ConcurrencyConflictException` (linhas 56 a 61), e a violação de chave estrangeira chega como `DbUpdateException`, que o caso de
uso não captura; o `INSERT` da posição acontece antes de o EF perceber a disputa na linha do título.

**`main`, para o "anterior à fase"** (`out/c06-main.txt`, 20 rodadas): `{"DELETE:204 + POST:500":18, "DELETE:500 +
POST:201":2}`: o mesmo 500 no POST e, além dele, um 500 no DELETE que a fase já corrigiu (agora 409).

**Teste automatizado que provaria a correção** (padrão `testes-xunit`, no projeto de repositório com PostgreSQL real):
`Aporte_em_titulo_removido_durante_a_gravacao_retorna_conflito_ou_nao_encontrado_e_nunca_500()` em
`PositionRepositoryTests`, com dois `DbContext`: o segundo remove o título entre a leitura e o `SaveChanges` do primeiro;
mais, em `CreatePositionUseCaseTests`, `Violacao_de_chave_estrangeira_ao_gravar_o_aporte_retorna_409()` com um stub do
repositório que lança `DbUpdateException` com `PostgresException` `SqlState 23503`.


## Observações

- **O1 (sem severidade, anterior à fase):** `warn: HttpsRedirectionMiddleware[3] Failed to determine the
  https port for redirect.` na partida de todas as APIs, inclusive a `main`. Ruído de log por rodar sem
  HTTPS no contêiner; o roteiro procura `fail:`, que não aparece.
- **O2:** a carteira do Compose tem 101 títulos, dos quais 2 PreFixed (`QA-X bigrate3`, `QA-X bigrate4`)
  são legados acima do teto de 100 (de QAs anteriores), sem aportes; serviram à R05 (leitura, projeção, `PUT` só de
  nome).
- **O3:** o `corrida.mjs` do roteiro dá falso positivo no cenário `independentes` (D6).
- **O4:** o log do contêiner em `Development` imprime cada comando SQL (`info: EF Command`, 13124 linhas nas corridas); no Compose isto é o mesmo ambiente. Sem relação com a fase.
- **O5:** `POST /api/assets` com `text/plain` responde 415 sem envelope, e `"rate":"100"` (texto) é aceito: iguais na `main`, anteriores à fase.

## Dados criados durante o QA

Todos no banco `qaf14` (nome com o prefixo `QA-F14`, emissor `QA-F14 Banco`), criados pela API da fase ou da `main`, salvo onde
está "SQL". A lista completa, com `nome id banco`, está em `scratchpad/qaf14/out/ids.txt` (compartilhada com a Parte B, que
também escreve nela). A carteira copiada (`qaf14`) saiu de 101 títulos e 355 aportes para 395 títulos e 668 aportes ao fim
destes cenários (inclui dados da Parte B); a verificação por SQL depois das corridas: 0 aportes sem título e 0 aportes fora da
vigência.

| Cenário | Dados | Observação |
|---|---|---|
| T02 | `QA-F14 T02 base` `5a8efafb-e32e-4899-abc3-f4ac73d8b8fc`; um título por API (`...T02 http://localhost:28141` e `...28143`) | os dois com aporte, o `DELETE` deu 400 (RN-06); ficaram |
| R01 | 51 títulos (um por literal aceito, na fase e na `main`), prefixo `R01-taxa` em `ids.txt` | 13 deles estão acima do teto (criados pela `main`): ver R05 |
| R02 | `RA` `dd7c16d7-d6b9-432e-8c8d-77c062f3229e`, `RB` `280ef8fb-ba13-415d-87c7-2135fb4627b8`, aporte `e5917641-4bd7-4e88-92d2-155517c9241b` | |
| R03 (SQL) | PreFixed 150 `975ec625-0c7d-4683-96ac-3c67a7a3b86b` (hoje taxa 100, com aporte `6576e285-77f3-480e-8e86-2da1b329be5f`); Cdi 999999999999.999999 `3291c26b-f06a-49d6-9981-5c953a4268df`; o Ipca `209f4211-bde0-42a8-be96-def791ed42b0` foi removido pelo `DELETE` do cenário | |
| R03b (SQL) | título PreFixed 1e12 até 2027 e até 2050, com seus aportes | **já removidos por SQL** ao fim do cenário |
| R04 | 22 títulos (`taxas.mjs` com `indexType` fora do comum), prefixo `R04` | |
| C01 a C09 | 30 rodadas por cenário (50 no C06, 20 na rajada), dois títulos por rodada em `independentes` (60), mais `C09 sequencial`, `C09 remove` (removido pelo cenário), `C09 depois do 409` e `C01 409 exemplo` | nome `QA-F14 C <cenário> <rodada>`; ao fim do C10, 210 títulos `QA-F14 C %` e 299 aportes no `qaf14` (os ids de cada cenário estão na linha `ids` de `out/c0N.txt`) |
| C05, C06 na `main` | rodadas extras de `delete-put` (10) e `delete-aporte` (20) | nomes `QA-F14 C delete-put N`, `QA-F14 C delete-aporte N` (a mesma convenção) |
| Alterações em dado existente | `QA-X bigrate4` (`5b3f7506-8b51-4c04-92ed-6a0bb7acf000`): renomeado por um `PUT` na `main` e **restaurado por SQL** | única alteração em dado que não é do QA |

Limpeza (feita pelo coordenador, depois das duas partes): `delete from position where asset_id in (select id from
fixed_income_asset where issuer like 'QA-F14%')` e o `delete` dos títulos, ou, mais simples, o `docker rm -fv qaf14-db` (os
bancos `qaf14` e `qaf14x` são da pilha de teste). O banco e o volume do Compose não receberam escrita.

## Reexecução após a correção (08/12/2026)

Só o QA14-C06, depois da correção do BUG 1 (tradução da violação de chave estrangeira em 409), contra o código
atual da árvore de trabalho (branch `f14-endurecimento-pos-auditoria`, sem commit; `git diff | sha256sum`
`3bb177c9...e310`, 83 entradas em `git status --short`, iguais no início e no fim desta reexecução).

**Ambiente.** Imagem nova `qaf14-fase:latest` (id `25415f3f6`, `docker build -q .` na árvore; só `appsettings.json`
em `/app`), `qaf14-db` (`postgres:16-alpine`) com o banco `qaf14x` e `qaf14-x` em `127.0.0.1:28145`
(`ASPNETCORE_ENVIRONMENT=Development`, `IndexRatesImport__Enabled=false`, `RateLimiting__WritesPerMinute=100000`).
Esquema pelas migrations (`dotnet ef migrations script --idempotent`, 4 migrações, a F14 inclusa) aplicado ao
`qaf14x`; mercado copiado como no D1: o volume `renda-fixa-api_fixedincome-db-data` foi copiado com `alpine`
montando o original em `:ro` e sem rede, e o `pg_dump` saiu de um Postgres temporário sobre a **cópia**
(`qaf14-dump`, sem rede). `index_rate`: 1820 linhas, `md5` `60137f7e...` (igual ao de referência); `holiday`: 399
linhas, `md5` `6729397e...` (igual ao do Compose). A `qaf14x` não tem carteira copiada (as corridas criam os
próprios títulos `QA-F14 C delete-aporte N`).

**Requisições** (`corrida.mjs` do roteiro, sem alteração). Cada rodada cria um título e dispara, em paralelo,
`DELETE /api/assets/{id}` e `POST /api/positions` (`{"assetId":"{id}","investedAmount":1000,"applicationDate":"2025-06-02"}`).

```
node js/corrida.mjs http://localhost:28145 delete-aporte 50
delete-aporte, 50 rodadas: {"DELETE:204 + POST:409":50}; 409 = 50
sem achados

node js/corrida.mjs http://localhost:28145 delete-aporte 100        (rodada extra, para ver o outro lado da disputa)
delete-aporte, 100 rodadas: {"DELETE:204 + POST:409":99,"DELETE:409 + POST:201":1}; 409 = 100
sem achados
```

O script confere, por rodada: nenhum status >= 500; todo 409 no envelope (`statusCode` 409, `success` false,
mensagem "O título foi alterado por outra requisição. Consulte-o de novo e repita a operação.", `data` nulo,
`application/json`); número de aportes no banco igual ao de 201; nenhum aporte órfão; nenhum aporte fora da
vigência; DELETE e aporte nunca aceitos juntos. Conferência por SQL no fim: 0 posições sem título; sobrou 1 título
`QA-F14 C delete-aporte%` com 1 aporte (a rodada em que o aporte venceu: o DELETE deu 409 e o título ficou com o
aporte, coerente). Sequencial: aporte 201 e depois `DELETE` do mesmo título: 400 "Título possui
aportes e não pode ser removido." (RN, inalterado).

**Resultado: C06 = OK (BUG 1 corrigido).** 150 rodadas, zero 500, o aporte perdedor sempre 409 (149 vezes) e o
DELETE perdedor 409 (1 vez, o aporte ficou e o título também). Nenhum 23503 chega ao cliente.

**Ponto de atenção (RISCO baixo, não é o BUG 1): o log ainda tem `fail:`.** O pedido esperava "log sem `fail:`".
O log do `qaf14-x` tem exatamente **149 linhas `fail: Microsoft.EntityFrameworkCore.Update[10000]`**, uma por
aporte que perdeu para o DELETE (99 + 50), cada uma com `DbUpdateException` e `PostgresException 23503` (violação
de `FK_position_fixed_income_asset_asset_id`) e a pilha. É o próprio EF Core que registra o erro ao falhar o
`SaveChanges`, antes de o repositório traduzir em 409; o cliente recebe 409, o servidor registra nível erro.
Nenhuma outra linha `fail:`/`crit:` (nem `Unhandled`, nem 500) no log. Se o critério for "log sem `fail:`" ao pé
da letra, não é atendido; se for "sem erro inesperado", é. Sugestão (a critério de quem decidir): filtrar a
categoria `Microsoft.EntityFrameworkCore.Update` para `Critical`/`None` em `appsettings.json`, ou verificar a
existência do título antes de gravar. Teste que provaria: `Aporte_de_titulo_removido_concorrentemente_nao_registra_erro_no_log`
(integração, com um `ILoggerProvider` stub que coleta o nível das entradas).

**Limpeza desta reexecução.** `docker rm -fv qaf14-x qaf14-db`, `docker network rm qaf14-net`,
`docker rmi qaf14-fase:latest`; os contêineres e o volume temporários da cópia (`qaf14-dump`,
`qaf14-compose-copy`) já foram removidos antes. Depois: nenhum contêiner `qaf14*`; `docker ps -a`, `docker
volume ls`, `docker network ls` e `docker image ls` iguais à foto de antes (`diff` vazio); o volume
`renda-fixa-api_fixedincome-db-data` com `docker volume inspect` idêntico e hash do conteúdo (`find | md5sum`,
lido com `:ro` e sem rede) idêntico ao de antes (`a04fe06b...`, 1294 arquivos, 64.580 kB). Os títulos `QA-F14 C
delete-aporte N` e o `QA-F14 C06 seq` (152 ao todo) existiram só no banco `qaf14x`, que deixou de existir com o
`qaf14-db`.
