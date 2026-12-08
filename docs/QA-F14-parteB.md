# QA exploratório da F14, Parte B (estouro numérico, limite de escritas, configuração)

Execução do roteiro `docs/QA-F14-ROTEIRO.md` (aprovado pelo Matheus em 08/12/2026, todas as "Decisões
antes de executar" aceitas como propostas, inclusive as classificações dos itens 4 e 5), cenários
**QA14-X01 a X05, QA14-L01 a L09 e QA14-K01 e K02**. Caixa-preta: nenhum arquivo de `src/` foi aberto;
só os stack traces dos logs dos contêineres, para explicar o único 500 reproduzido. Nada foi corrigido.
Scripts e saídas brutas ficam no scratchpad da sessão (`.../scratchpad/qaf14/js`, `.../scratchpad/qaf14/out`:
`x01.txt` a `x05.txt`, `l01.txt`, `l02.txt`, `l05.txt`, `l06.txt`, `l08.txt`, `k01.txt`, `k02-full.txt`;
`b-funcs.sh`, `k01.sh`, `k02.sh`, `l06.sh`, `l08.sh`), não no repositório.

## Ambiente

| Item | Valor |
|---|---|
| Data e hora | 08/12/2026 (terça), de 03h58 a 04h25 em Brasília (06h58 a 07h25 UTC); cabeçalho `Date` da API: `Tue, 08 Dec 2026 07:03:44 GMT` |
| Commit base | `4dcd63a` (HEAD = origin/main); fase só na árvore de trabalho, `git diff` sha256 `e5d051df...`, igual ao registrado na Parte A |
| Imagens | `qaf14-fase:latest` (fase), `qaf14-main:latest` (`origin/main`); `curlimages/curl:latest` no `qaf14-proxy` (IP `172.18.0.7`, `$PIP`) |
| Pilha usada | `qaf14-x` (28145, banco `qaf14x`, limite 100000): X; `qaf14-l30` (28142, banco `qaf14`, padrão 30): L01 a L07; `qaf14-fwd` (28146, limite 3, `KnownNetworks__0=172.18.0.7/32`) e `qaf14-proxy`: L08; `qaf14-cfg` (28144, efêmero, criado e removido por mim): K; `qaf14-v6` (`[::1]:28147`, criado e removido): L09; `qaf14-main-x` (28148, `main` contra `qaf14x`, criado e removido): comparação do X03 e do X05 |
| Escritas no banco `qaf14` | só duas, por necessidade da L: o título `QA-F14 L01` (L01, PUT 30 vezes) e o título `QA-F14 L03 minusculo` (L03). Nenhuma outra (as demais escritas do L usam corpo inválido: 400, 404 ou 405, sem gravar) |
| Banco `qaf14x` | cotações manipuladas só aqui; `restaura` ao fim: `1820|60137f7eaa8b33249a0ab4112ec50e65`, igual a `out/index-rate-qaf14x.txt` |
| Coordenação com a Parte A | o arquivo `$QA/out/A-C-done` existia (criado às 04h03 em Brasília) quando cheguei ao L05; L05, L06 e L08 rodaram depois dele, com o `docker stats` de todos os contêineres em cerca de 1% de CPU. A X04 (4.500 aportes) rodou em `qaf14x` às 04h03, sem concorrer com o bloco L |
| Calendário e cotações do banco | `holiday` de 2020-01-01 a 2050-12-25; IPCA de 2020-01 a 2026-10 (82 meses); CDI até 2026-12-04 |

Classificações usadas (as decisões 4 e 5 do roteiro): ver cada item. Os valores `0`, `-1` e `abc` etc. de
configuração já tinham testes automatizados; aqui foram exercitados ponta a ponta no contêiner.

## Veredito parcial

**SEM BUGS BLOQUEANTES.** Nenhum BUG de severidade alta. Dois BUGs de severidade média e um de baixa
(listados em "Lista de bugs"):

- **média, anterior à fase:** o acumulado de IPCA responde **500** quando o produto dos fatores estoura
  o `decimal` (X03). A `main` faz o mesmo com os mesmos dados. A D-2 da spec não listou esta rota, a frase
  geral da RN-19 ("nunca 500") cobre.
- **média:** `ForwardedHeaders__KnownNetworks__0` com máscara com espaço (`10.0.0.0/ 8`) ou na forma
  `[::1]/128` sobe em vez de falhar (K02). O efeito é benigno (os dois viram o CIDR equivalente), mas o
  roteiro os lista como inválidos.
- **baixa:** o README diz que o limite abrange `POST`, `PUT` e `DELETE`, e o limite também conta `PATCH`.

Alto (alta severidade) não apareceu em nenhum cenário: nenhum 500 nas três rotas de projeção, no resumo
nem no acumulado de CDI; nenhuma escrita escapou do limite; nenhuma leitura com 429; nenhum valor
inválido de `RateLimiting__WritesPerMinute` subiu.

| Cenário | Resultado |
|---|---|
| QA14-X01 CDI legado de 1.000.000% | **OK** (com RISCO média da decisão 4: título legado estourado leva o resumo inteiro a 400) |
| QA14-X02 Acumulado de CDI manipulado | **OK** |
| QA14-X03 IPCA manipulado | **BUG** (média, anterior à fase): acumulado de IPCA devolve 500. Projeções e resumo: OK |
| QA14-X04 Consolidado estourado | **OK** (resumo de 4.500 aportes em 0,4 s a 1,0 s) |
| QA14-X05 Datas extremas | **OK** |
| QA14-L01 Contagem exata e 429 | **OK** (RISCO baixa: `Retry-After` constante, ver L06) |
| QA14-L02 O que conta | **OK** |
| QA14-L03 Métodos | **OK**, com BUG baixa de documentação (README sem `PATCH`) |
| QA14-L04 Variações de caminho | **OK** |
| QA14-L05 Rajada simultânea | **OK** |
| QA14-L06 Virada da janela e `Retry-After` | **OK** com RISCO (baixa): `Retry-After` fixo em 60, a janela já pela metade |
| QA14-L07 `X-Forwarded-For` forjado direto | **OK** |
| QA14-L08 Proxy confiável de verdade | **OK**, com 2 RISCOs (baixa): IPv6 por endereço e IPv4 mapeado em partição própria |
| QA14-L09 IPv6 direto | **OK** (com ressalva do Docker Desktop) |
| QA14-K01 `RateLimiting__WritesPerMinute` | **OK** (RISCO baixa: a mensagem não traz o valor recusado) |
| QA14-K02 `ForwardedHeaders__KnownNetworks` | **BUG** (média): `10.0.0.0/ 8` e `[::1]/128` sobem; **RISCO** (média): forma escalar ignorada em silêncio; mais RISCOs de baixa |

## QA14-X01, CDI legado de 1.000.000% com CDI real: OK

Passos (`B=$BX`): título gravado por SQL (sem a RN-19) `QA-F14 X01 LEGADO CDI 1E6` (Cdb, Cdi, taxa
1000000, 2025-01-01 a 2027-01-04) e um aporte de 1000 em 2025-03-05, pela API (201). Para cada data de
2025-03-15 a 2025-04-08: status de `GET /api/positions/{id}/projection?referenceDate=r`,
`GET /api/assets/{id}/projection?referenceDate=r` e `GET /api/portfolio/summary?referenceDate=r`.

Resultado (`out/x01.txt`): **uma única virada de 200 para 400, na mesma data nas três rotas**: 200 até
2025-03-27 (13 linhas) e 400 de 2025-03-28 em diante (12 linhas, até 2025-04-08). Entre o aporte e o
último 200 passam 16 dias úteis, como a spec prevê. Nenhum 500, nenhum 200 depois de um 400.

```
GET /api/positions/{id}/projection?referenceDate=2025-04-08
-> 400 {"statusCode":400,"success":false,"message":"O fator de crescimento está fora do intervalo representável.","data":null}
GET /api/positions/{id}/projection?referenceDate=2025-03-27 -> "grossAmount":2902979405967489.21   (≈ 2,9e15, a ordem esperada de 1000 × 6^16)
```

**RISCO (média, decisão 4 do roteiro):** com um segundo título normal (`QA-F14 X01 OK PRE10`, PreFixed 10%,
aporte 1000, projeção do título 200), `GET /api/portfolio/summary?referenceDate=2025-04-08` responde **400**
com a mensagem de estouro: **um único título legado estourado derruba o resumo inteiro**, mesmo havendo
títulos válidos. Foi como a spec decidiu (a soma estoura sem poder isolar um título), a classificação é
a da decisão 4; só registro a evidência. Se o front depender do resumo, o usuário com um título legado
absurdo perde a tela inteira até a data baixar.

## QA14-X02, Acumulado de CDI com CDI manipulado (RN-13): OK

`index_rate` de `qaf14x` alterada, `restaura` antes e depois de cada bloco (`1820|60137f7e...` ao fim).
`GET /api/indexes/Cdi/accumulated?from=2024-01-02&to=...` (`out/x02.txt`):

| CDI diário manipulado | Resultado |
|---|---|
| 20% (todo 2024) | 200 até `to=2024-08-15` (`accumulatedPercentage` 270057118523014,35); **400 em `to=2024-08-30`** e depois (2024-09-30, 2024-12-31), com "O fator de crescimento está fora do intervalo representável." e `data` nulo. A virada fica em agosto de 2024, como previsto |
| 999.999,999999% (janeiro de 2024) | 200 em `to=2024-01-04` e `2024-01-05` (valores de 1e10 e 1e14); 400 em `2024-01-10` e `2024-01-31` |
| −100% | 200, `accumulatedPercentage` = −100 |
| −999.999,999999% | 400 (mensagem de estouro) |

Nunca 500. O RISCO baixa de "200 com valor negativo absurdo" (−100% dá −100, que é o resultado matemático
de fator zero) não se confirma como problema: o resultado é coerente.

## QA14-X03, IPCA manipulado: BUG (média, anterior à fase) no acumulado; projeções e resumo OK

**Desvio do roteiro:** o calendário de feriados (e as cotações de IPCA) começam em 2020-01-01, então o
período 2015 a 2024 do roteiro não existe: o acumulado de 2015 responde 400 "Cotação de IPCA ausente
para 2015-01." (esperado, não é achado). Para obter o estouro do acumulado inseri, só em `qaf14x`, 120
cotações sintéticas de IPCA de 2010-01 a 2019-12 (valor 100) e pus 100 em 2010-01 a 2024-12; os títulos
IPCA+ foram criados de 2020-01-02 em diante (a API recusa fora do calendário).

**Acumulado de IPCA, 100% ao mês de 2010-01 em diante** (`out/x03.txt`):

```
GET /api/indexes/Ipca/accumulated?from=2010-01-01&to=2017-05-31
-> 200 ... "accumulatedPercentage":61897001964269013744956211100
GET /api/indexes/Ipca/accumulated?from=2010-01-01&to=2017-06-30
-> 500 {"statusCode":500,"success":false,"message":"Ocorreu um erro interno. Tente novamente mais tarde.","data":null}
```

O 500 aparece no mês 90 (2^90 × 100 ultrapassa o `decimal`, 7,9e28), como o roteiro antecipou, e continua em
`to=2018-01-31`, `2019-01-31` e `2020-06-30`. O log do `qaf14-x` mostra `System.OverflowException: Value was
either too large or too small for a Decimal` em `IndexAccumulation.ToPercentage` (a conversão
`(fator − 1) × 100`, linha 127) e em `IndexAccumulation.Ipca` (o produto dos fatores, linha 91; dois dos
doze registros vêm da linha 94 pela chamada de `ToPercentage`), chamados por
`GetIndexAccumulationUseCase.ExecuteAsync`, ou seja, **a F14 não tratou o estouro nesta rota**.
**A `main` dá o mesmo 500** (`qaf14-main-x` contra `qaf14x`, mesmas cotações: 200 em `to=2017-05-31`, 500 em
`2017-06-30` e `2018-01-31`): marcar **anterior à fase**. Segundo caso: IPCA de −999.999,999999% em 2020-01 a
2020-12 também dá 500 no acumulado. Os 12 `fail:` do log de `qaf14-x` são todos desta rota.

Sem cotações sintéticas, o mesmo 500 também se reproduz só com a carteira do banco: com
`update index_rate set value = 10000 where index_type='Ipca'` (82 meses reais), `GET
/api/indexes/Ipca/accumulated?from=2020-01-01&to=2026-09-30` responde 500; com `to=2020-12-31` responde 200.

**Projeção IPCA+ no teto e no mínimo, e resumo (pontos (b) e (c) da spec): OK.** Títulos `QA-F14 X03 LCA IPCA no
teto` (Lca, Ipca, taxa 100) e `QA-F14 X03 LCA IPCA minimo` (taxa 0,000001), aporte de 0,01 em 2020-01-02.
Com IPCA de 100% ao mês, as projeções cabem (bruto de 1,2e18 em 2026-09-01, 200). Com IPCA de 10.000% ao mês
(2020-01 a 2026-10): título, aporte e resumo dão 200 até 2021-03-01 e **400 de 2021-04-01 em diante** nas
três rotas, sempre na mesma data; mensagem "O fator de crescimento está fora do intervalo representável.".
Com IPCA de −100% em 2020: acumulado 200 (−100) e as projeções e o resumo 400 com "A base da potência
deve ser positiva." (400 com mensagem de domínio, não 500). Nenhum 500 em projeção ou resumo.

## QA14-X04, Consolidado estourado com dados válidos: OK

Título `QA-F14 X04 PRE100` (Cdb, PreFixed, taxa 100, 2020-01-02 a 2050-12-30); o aporte do **principal máximo
pela API** (`9999999999999999.99` em 2020-01-02) devolveu um id (aceito). Mais 4.499 aportes iguais por SQL
(4.500 no total), como a spec manda (`out/x04.txt`):

| `referenceDate` | resumo | projeção do título | projeção de 1 aporte |
|---|---|---|---|
| 2021-01-04 | 200, 0,37 s, 3.524.428 B | 200, 0,34 s | 200 |
| 2035-01-02 | 200, 0,97 s, 3.596.483 B | 200, 0,52 s | 200 |
| 2050-12-29 | **400**, 0,83 s, 121 B | **400**, 1,22 s | 200 |

2050 com 400 nas rotas de soma (resumo e título) e 200 no aporte sozinho, como previsto. A mensagem do 400 é
a de estouro, `data` nulo. Nenhum 500, resposta nunca cortada. `docker stats --no-stream` depois: `qaf14-x`
1,2% de CPU, 128 MiB; `qaf14-db` 0,7% e 80 MiB. **Desempenho com volume: bom** (o RISCO de peso do
consolidado da F12/F13 não aparece com 4.500 aportes de um único título; o pior caso foi o resumo de 3,6 MB
a 1 s). Os 4.500 aportes e o título foram removidos (`delete from position`, depois `DELETE` do título: 204).

## QA14-X05, Datas extremas: OK

`out/x05.txt`, na fase (`qaf14-x`, com um título PreFixed 10% e um aporte) e na `main` (`qaf14`):

| Rota | Fase | `main` |
|---|---|---|
| `summary?referenceDate=9999-12-31` | 200, 0,23 s | 200, 0,73 s (outra carteira) |
| `summary?referenceDate=0001-01-01` | 200 (carteira vazia na data, `positionCount` 0) | 200 |
| projeção do título e do aporte em 9999-12-31 | 200 (vencimento limita o cálculo: bruto 1162,89) | 404 (o id não existe no `qaf14`, previsto) |
| `Cdi/accumulated?from=0001-01-01&to=9999-12-31` | 400 "Data 0001-01-01 fora do período coberto pelo calendário (2020-01-01 a 2050-12-31)." | idêntico |
| `Ipca/accumulated?from=0001-01-01&to=9999-12-31` | 400 "Cotação de IPCA ausente para 0001-01." | idêntico |
| `Cdi/accumulated?from=1900-01-01&to=2100-01-01` | 400 (calendário) | idêntico |
| `Cdi?from=0001-01-01&to=9999-12-31` | 200 (toda a série) | 200 |

Nenhum 500, nenhum tempo esgotado (todas as respostas em menos de 1 s).

## QA14-L01, Contagem exata e a resposta 429: OK

`reset_l30` leva **3 s** (menos de 15 s). `POST /api/assets` com `{}`, 35 vezes em sequência: `{"400":30,"429":5}`,
primeira 429 na 31ª. Corpo e cabeçalhos da 429:

```
HTTP/1.1 429 Too Many Requests
Content-Type: application/json; charset=utf-8
Retry-After: 60
{"statusCode":429,"success":false,"message":"Limite de 30 escritas por minuto atingido. Tente novamente em instantes.","data":null}
```

Exatamente o texto da spec e do roteiro; `Content-Type` JSON; `Retry-After` inteiro. Depois do limite, 40 `GET`
em cada uma de `/api/assets`, `/api/positions`, `/health`, `/swagger/v1/swagger.json` e
`/api/portfolio/summary`: 40 de 40 com 200, nenhum 429. 31 `PUT /api/assets/{id}` válidos: 30 com 200 e o 31º
com 429, o título termina com o nome da 30ª escrita (`QA-F14 L01 30`).

## QA14-L02, O que conta no limite: OK

Em cada linha, `reset_l30`, 31 requisições (`out/l02.txt`): **30 não-429 e a 31ª com 429, com o mesmo
envelope**, em todos os casos:

| Requisição | Status das 30 aceitas |
|---|---|
| `POST /api/assets` `{}` | 400 (envelope) |
| `POST /api/nada` | 404 (`"Recurso não encontrado."`, envelope) |
| `PUT /api/positions` | 405 (envelope) |
| `DELETE /api/assets/{0000...}` | 404 (envelope) |
| `DELETE /api/assets/abc` | 400 (envelope) |
| `POST /health` | 405 (envelope) |
| `POST /swagger/v1/swagger.json` | 404 (envelope) |
| `POST /api/assets` com `text/plain` | 415 (envelope) |

Escritas em rotas diferentes somam a mesma partição: 20 `POST /api/nada` (404) e 10 `POST /api/assets`
(400) aceitas e a 11ª com 429. Os 404, 405 e 415 contam no limite (decisão 4: OK).

## QA14-L03, Métodos: OK

- `PATCH /api/assets/{id}` 31 vezes: 30 com 405 e a 31ª com **429**: `PATCH` conta no limite.
- `HEAD`, `OPTIONS`, `PROPFIND` e `PURGE` em `/api/assets`, 40 vezes cada: sempre **405**, nenhum 429
  (`HEAD` e `OPTIONS` nunca limitados; `PROPFIND` e `PURGE` fora do limite, decisão 4: OK). Com o limite
  esgotado por 31 `POST`: `HEAD` 405, `OPTIONS` 405 (e o preflight com `Origin: http://localhost:4200`
  também 405, igual à `main`), `GET` 200, `POST` 429.
- Métodos em minúsculas ou mistos: `post` 40 vezes: **30 não-429**, a 31ª e as seguintes 429; `Post`, `pOsT`,
  `put` e `Delete` (35 vezes cada): **30 não-429** cada. O método escrito de outro jeito **conta no limite**,
  não escapa. `-X post` com um corpo válido **executou a action e criou o título** `QA-F14 L03 minusculo`
  (201, id `6f26d314-2037-4c1e-9964-cffc1cadd8f4`), contado no limite.
- `GET` com `X-HTTP-Method-Override: POST` e corpo: 35 de 35 com 200, nenhum 429 e nenhum efeito (o cabeçalho é
  ignorado).

**BUG (baixa, documentação):** `README.md` (seção do Compose) diz "O limite de escritas abrange `POST`, `PUT` e
`DELETE`", mas o limite também conta `PATCH` (a `docs/SPEC-F14-EXECUCAO.md`, linha 94, lista os quatro, e foi
provado: `PATCH` 31 vezes dá 429 na 31ª). Ver B3.

## QA14-L04, Variações de caminho: OK

`reset_l30`; 4 `POST` com `{}` em cada variação, na ordem do roteiro (`out`: terminal): `/api/assets`,
`/API/ASSETS`, `/api/assets/`, `/api/assets?x=1`, `/api/%61ssets`, `/api/assets/.` deram 400 nas 4 (24
aceitas), `//api//assets` deu 404 nas 4 (28 aceitas) e `/Api/Assets` deu 2 com 400 e **2 com 429**: 30 não-429 no
total, a 31ª em diante com 429, somando as variações na mesma partição.

## QA14-L05, Rajada simultânea: OK

Rodado depois de `A-C-done`, com a máquina ociosa (todos os contêineres em cerca de 1% de CPU). `limite.mjs
--paralelo` (`out/l05.txt`):

```
POST /api/assets x100 em paralelo: {"400":30,"429":70}; não-429 = 30
POST /api/positions x60 em paralelo: {"404":30,"429":30}; não-429 = 30
```

Exatamente 30 não-429 nas duas, nenhum 500.

## QA14-L06, A virada da janela e o `Retry-After`: OK, com RISCO (baixa)

`janela.mjs` duas vezes (`out/l06.txt`); a segunda espera 25 s depois do reinício antes da primeira escrita.

| | Execução 1 | Execução 2 (25 s depois do reinício) |
|---|---|---|
| Janela 1 | 30 aceitas em 0,5 s; a 31ª: 429, `Retry-After 60` | idem |
| `Retry-After` lido em t = 20 s | **60** (prometeria liberar em t = 80 s) | **60** (idem) |
| Liberação real | **t = 60,7 s** (status 400, ou seja, passou) | **t = 60,7 s** |
| Diferença para o prometido | o cliente que obedece espera 19,3 s a mais | 19,4 s a mais |
| `Retry-After` vistos | só 60 | só 60 |
| Janela 2 | 30 aceitas de 35 tentativas | 30 aceitas de 35 |

- A janela **começa na primeira escrita da partição**, e não no relógio do processo (a execução 2 liberou em
  60,7 s contados da primeira escrita, mesmo com 25 s de espera antes dela).
- As 429 entre t = 20 s e a liberação **não adiaram a janela** (liberou em ~60 s); a janela 2 aceitou exatamente 30.
- **RISCO (baixa, decisão 4):** `Retry-After` é constante em 60 mesmo com a janela já pela metade (t = 20 s:
  prometido 80 s, real 60,7 s): conservador, nunca menor que a espera real. O front que obedece espera até
  60 s onde 40 bastariam. Não é BUG.

## QA14-L07, `X-Forwarded-For` forjado direto na porta: OK

Sem `ForwardedHeaders:KnownNetworks`, 35 `POST /api/assets` `{}` por linha, `reset_l30` entre elas:

| Cabeçalho forjado | Não-429 |
|---|---|
| `X-Forwarded-For: 198.51.100.{i}` (IP diferente a cada requisição) | 30 |
| `X-Forwarded-For: 127.0.0.1` | 30 |
| `X-Forwarded-For: 198.51.100.{i}, 127.0.0.1` | 30 |
| `X-Forwarded-For: ::1` | 30 |
| `Forwarded: for=198.51.100.{i}` e `X-Real-IP: 198.51.100.{i}` | 30 |

Em todas as linhas, 30 não-429 e o resto 429: o cabeçalho de origem não confiável é ignorado (D-5).

## QA14-L08, Proxy confiável de verdade: OK, com 2 RISCOs (baixa)

`qaf14-proxy` (curl na mesma rede, IP 172.18.0.7), `qaf14-fwd` com limite 3 e
`ForwardedHeaders__KnownNetworks__0=172.18.0.7/32` (conferido por `docker inspect`). Tudo numa passada de
14 s, dentro da mesma janela de 60 s da partição do proxy (`out/l08.txt`):

| Linha | Obtido | Esperado | |
|---|---|---|---|
| a sem XFF | `400 400 400 429` | idem | OK |
| b `198.51.100.1` e `198.51.100.2` | `400 400 400 429` nas duas | idem | OK |
| c esquerda varia (`203.0.113.i, 198.51.100.3`) | `400 400 400 429` | idem (só o último valor conta) | OK |
| d direita varia (`198.51.100.1i`) | `400 400 400 400` | idem | OK |
| e duas linhas de XFF | `400 400 400 429` | idem | OK |
| f lixo: `abc`, `unknown`, `1.2.3.999`, `1.2.3.4:abc`, `' '`, `,`, `198.51.100.6 198.51.100.7` | **`429 429` em todos** | cair na partição do proxy (já esgotada) | OK: nenhum lixo cria partição nova, nenhum 500 |
| g porta | `4444`: `400 400`; `5555`: `400 429` | idem | OK (a porta não muda o cliente) |
| h IPv6 | `2001:db8::1`: `400 400 400 429`; `2001:db8::2`: `400 400 400 429`; `2001:DB8:0:0::1`: `429`; `[2001:db8::5]:443`: `400 400 400 429` | `...::1` e `DB8:0:0::1` na mesma partição; `::2` numa nova | OK |
| i `198.51.100.9` e `::ffff:198.51.100.9` | `400 400 400` e depois `::ffff:198.51.100.9` **`400`** | registrar | RISCO baixa |
| j direto do host (não confiável) | `{"400":3,"429":3}` | idem | OK |
| k `Forwarded: for=198.51.100.99` | `429 429` | idem | OK |

- **RISCO (baixa, decisão 4):** `2001:db8::1` e `2001:db8::2` são partições diferentes: um cliente IPv6 que troque
  de endereço dentro do próprio /64 multiplica o limite (só vale com ALB em pilha dupla). O texto do endereço é
  normalizado (`2001:DB8:0:0::1` cai na partição de `2001:db8::1`).
- **RISCO (baixa, decisão 4):** `::ffff:198.51.100.9` cai numa partição **própria**, diferente de
  `198.51.100.9` (que já estava esgotada): o mesmo cliente IPv4, escrito mapeado em IPv6, ganha mais um limite.
  Só vale se o ALB repassar o IP nesse formato.

## QA14-L09, IPv6 direto na porta: OK (com ressalva do ambiente)

`docker run -p '[::1]:28147:8080'` foi aceito; a primeira tentativa de `/health` deu `000` (partida da API) e
a segunda, 200. 35 `POST /api/assets` `{}` por `http://[::1]:28147`: 30 com 400 e 5 com 429, com envelope e
`Retry-After: 60`. 5 `POST` com `X-Forwarded-For: 2001:db8::{i}` na sequência já deram 429 (a mesma partição). **Ressalva:** o
Docker Desktop encaminha `[::1]` para o contêiner por IPv4 (o contêiner vê o IP da ponte, não um IPv6), então
isto prova que o limite vale pelo caminho IPv6 do host, e não o particionamento de um IPv6 real (já provado
por teste automatizado e pela linha h da L08, com o XFF). `qaf14-v6` removido.

## QA14-K01, `RateLimiting__WritesPerMinute`: OK

Cada valor num `qaf14-cfg` efêmero (`out/k01.txt`; a função `cfg` com `sleep` trocado por `node`):

| Valor | Resultado |
|---|---|
| `5`, `' 5'`, `'5 '`, `' 5 '`, `+5`, `05`, `00000000000005`, `5\n` (quebra de linha no fim) | sobe; limite 5 (6ª escrita com 429, mensagem "Limite de 5 escritas por minuto..."). Aceitos como 5 (decisão 4: OK) |
| `0`, `-0`, `-1`, `' -5 '`, `++5`, `abc`, `5.0`, `5,0`, `1e3`, `1_000`, `1,000`, `1.000`, `0x10`, `2147483648`, `99999999999`, `٥`, `５`, `' '` (só espaço) | `estado=exited exit=1`; stderr (só stderr; stdout vazio): `Configuração inválida para RateLimiting:WritesPerMinute: informe um inteiro positivo.` Sem stack trace |
| `''` (presente e vazio) | `exit=1`, a mesma mensagem (tratado como presente e inválido; registrar: decisão 4 aceita as duas formas) |
| `2147483647` | sobe; 7 escritas aceitas (nenhum 429) |
| `ratelimiting__writesperminute=5` (minúsculas) | sobe com 5 (6ª com 429) |
| `RateLimiting:WritesPerMinute=5` (dois-pontos) | sobe com 5 |
| linha de comando `--RateLimiting:WritesPerMinute=0` | o `ENTRYPOINT` repassa o argumento: `exit=1`, mesma mensagem; `...=5` sobe com 5 |

`1.000` e `1,000` não dependem de cultura: recusados. Nenhum valor inválido subiu e nenhum subiu com outro
limite. **RISCO (baixa):** a mensagem cita a chave mas **não o valor recusado** (o roteiro esperava "a chave e o
valor"; a spec só pede "mensagem clara"); quem passa uma variável errada não vê o que a API leu. O
`KnownNetworks` mostra o valor (`'10.0.0.5' não é um CIDR válido`), então o limite poderia fazer igual.

## QA14-K02, `ForwardedHeaders__KnownNetworks`: BUG (média) em dois valores; RISCO (média) na forma escalar

`ForwardedHeaders__KnownNetworks__0=<valor>` por contêiner (`out/k02-full.txt`):

| Valor | Resultado |
|---|---|
| `10.0.0.0/8`, `::1/128`, `2001:db8::/32` | sobe |
| `10.0.0.0/33`, `10.0.0.0/-1`, `abc`, `' 10.0.0.0/8'` (espaço antes), `'10.0.0.0/8,172.16.0.0/12'` (lista numa string) | `exit=1`, stderr `Configuração inválida para ForwardedHeaders:KnownNetworks: '<valor>' não é um CIDR válido.` (cita chave e valor) |
| **`10.0.0.0/ 8`** (espaço na máscara) | **sobe** (exit 0 / running) |
| **`[::1]/128`** | **sobe** |
| `10.0.0.5` (IP sem máscara) | **recusado** (exit 1, mesma mensagem) |
| `''` (vazio) | `exit=1`, "'' não é um CIDR válido" |
| `10.0.0.1/8` (bits de host) | sobe |
| `'10.0.0.0/8 '` (espaço no fim) | sobe (espaço antes recusado, depois aceito: inconsistente, ver R8) |
| `10.0.0.0/08`, `010.0.0.0/8` | sobem |
| `0.0.0.0/0` | sobe, sem aviso (qualquer cliente forja o IP, mas só se vier por um proxy dentro dessa rede: vale para o IP do ALB) |
| `__0=10.0.0.0/8` e `__1=lixo` | `exit=1` (cita `'lixo'`): o `__1` inválido **não** é ignorado |
| as duas chaves inválidas (`KnownNetworks__0=abc` e `WritesPerMinute=0`) | `exit=1`, a mensagem é a do `RateLimiting` (a que foi validada primeiro), sem stack trace |
| **escalar sem índice**: `ForwardedHeaders__KnownNetworks=10.0.0.0/8` | **sobe**, e o escalar com lixo (`...KnownNetworks=abc`) também **sobe** |

**Efeito provado com o proxy** (`qaf14-cfg` com limite 3 e `KnownNetworks` mudando; a `qaf14-fwd` não foi
mexida; `a` sem XFF, `b` com XFF 198.51.100.31; 4 requisições cada):

| Configuração | a | b | Leitura |
|---|---|---|---|
| `__0=172.18.0.7/32` | `400 400 400 429` | `400 400 400 429` | XFF honrado (controle) |
| **`KnownNetworks=172.18.0.7/32`** (escalar) | `400 400 400 429` | **`429 429 429 429`** | **XFF ignorado**: a configuração foi descartada em silêncio |
| `__0=172.18.0.7/ 32` | idem | `400 400 400 429` | o espaço na máscara é aceito e vale como /32 |
| `__0=172.18.0.7/24` | idem | `400 400 400 429` | honrado |
| `__0=172.18.0.7/32 ` | idem | `400 400 400 429` | o espaço no fim é aparado |
| **`__0=0172.18.0.7/32`** | idem | **`429 429 429 429`** | sobe, mas o octeto `0172` é lido como **octal** (122.18.0.7): o proxy real não é confiável. Falha na direção segura, mas a rede não é a que foi escrita |
| `__0=172.018.0.007/032` | `exit=1` | | `018` com dígito inválido para octal é recusado (inconsistência com `010.0.0.0/8` que sobe) |
| `__0=0.0.0.0/0` | idem | `400 400 400 429` | honrado para qualquer origem |

Classificação pelo roteiro:

- **BUG (média):** `10.0.0.0/ 8` e `[::1]/128` são listados no roteiro como CIDR inválido que "não sobe, com exit
  1", e sobem. O efeito observado é benigno: o primeiro vira o CIDR 172.18.0.7/32 equivalente (testei com o IP do
  proxy), e `[::1]/128` é o loopback. A proposta é padronizar o analisador (rejeitar espaço e colchetes) ou
  então reclassificar o item no roteiro como "aceito". Ver B2.
- **RISCO (média, decisão 4):** a forma escalar (`ForwardedHeaders__KnownNetworks=...`) é aceita e **ignorada em
  silêncio**; um escalar inválido (`abc`) sobe sem aviso. Atrás do ALB, quem escreve a chave sem índice faz
  todos os clientes caírem na partição do IP do ALB e dividirem 30 escritas por minuto. O Terraform usa
  `__0`; o risco é de quem configura à mão. O README só cita `ForwardedHeaders:KnownNetworks` (sem dizer que
  precisa do índice).
- **RISCO (baixa):** `10.0.0.5` sem máscara é **recusado** (decisão 4 previa "aceito como /32: OK"; recusar é
  `RISCO (baixa)`: o operador espera /32). A mensagem diz "não é um CIDR válido", que é clara.
- **RISCO (baixa):** `0.0.0.0/0` aceito sem aviso; octal e zeros à esquerda (`0172.18.0.7/32` lido como
  122.18.0.7, `010.0.0.0/8` sobe, `172.018.0.007/032` recusado) e bits de host (`10.0.0.1/8`) sobem sem aviso;
  espaço antes recusado e depois aceito.

## Lista de bugs

### B1, média, anterior à fase. `GET /api/indexes/Ipca/accumulated` responde 500 quando o produto dos fatores estoura o `decimal`

- **Reproduzir** (banco de teste `qaf14x`, ou qualquer banco com cotações de IPCA absurdas; API da fase em
  `localhost:28145`):

  ```sql
  update index_rate set value = 10000 where index_type = 'Ipca';        -- 10.000% ao mês, os 82 meses reais
  ```

  ```
  GET /api/indexes/Ipca/accumulated?from=2020-01-01&to=2026-09-30
  ```

  Variante com 100% ao mês: inserir IPCA de 100 de 2010-01 a 2019-12 e pôr 100 de 2010-01 a 2024-12; então
  `GET ...?from=2010-01-01&to=2017-05-31` dá 200 e `...&to=2017-06-30` dá 500.
- **Esperado:** 400 no envelope, `data` nulo e mensagem de domínio, como no CDI (X02:
  "O fator de crescimento está fora do intervalo representável."). Fonte: RN-19 ("Se um cálculo ainda assim
  ultrapassar a capacidade numérica do `decimal`, a API responde 400 com mensagem de domínio, nunca 500") e o
  critério de severidade do roteiro (500 no acumulado de IPCA: média, marcar "anterior à fase").
- **Obtido:** `500 {"statusCode":500,"success":false,"message":"Ocorreu um erro interno. Tente novamente mais
  tarde.","data":null}`; log: `System.OverflowException` em `IndexAccumulation.ToPercentage` (linha 127) e em
  `IndexAccumulation.Ipca` (linha 91), via `GetIndexAccumulationUseCase`. A `main` responde o mesmo 500 com os
  mesmos dados.
- **Teste sugerido (xUnit, padrão da skill `testes-xunit`):**
  `Acumulado_de_ipca_com_produto_acima_do_decimal_vira_erro_de_dominio` (Domain) e
  `Acumulado_de_ipca_estourado_responde_400_e_nao_500` (API, no `FixedIncome.Api.Tests`).

### B2, média. `ForwardedHeaders__KnownNetworks__0` com `10.0.0.0/ 8` ou `[::1]/128` sobe

- **Reproduzir:**

  ```
  docker run -d --name qaf14-cfg --network qaf14-net -p 127.0.0.1:28144:8080 -e ASPNETCORE_ENVIRONMENT=Development \
    -e IndexRatesImport__Enabled=false -e ConnectionStrings__DefaultConnection="..." \
    -e 'ForwardedHeaders__KnownNetworks__0=10.0.0.0/ 8' qaf14-fase:latest        # e também '[::1]/128'
  ```

- **Esperado:** `exit 1` com a mensagem da chave e do valor (o roteiro lista a máscara com espaço e `[::1]/128`
  como CIDR inválido; README: "Um CIDR inválido em `ForwardedHeaders:KnownNetworks` impede a API de subir").
- **Obtido:** o contêiner sobe (`running`, `/health` 200); o espaço na máscara vale como a máscara (provado com o
  IP do proxy: `172.18.0.7/ 32` honra o `X-Forwarded-For`). Efeito benigno; severidade média pelo roteiro. O
  coordenador pode rebaixar se aceitar a leitura permissiva.
- **Teste sugerido:** `Rede_conhecida_com_espaco_na_mascara_ou_colchetes_impede_a_api_de_subir`
  (`FixedIncome.Api.Tests`, junto dos testes de configuração de `ForwardedHeaders`).

### B3, baixa (documentação). O README diz que o limite abrange `POST`, `PUT` e `DELETE`, e conta também `PATCH`

- **Reproduzir:** `README.md`, parágrafo depois de "docker compose up --build -d": "O limite de escritas
  abrange `POST`, `PUT` e `DELETE`". E `PATCH /api/assets/00000000-0000-0000-0000-000000000000` com `{}`,
  31 vezes na `qaf14-l30`: 30 com 405 e a 31ª com 429 (L03).
- **Esperado:** a documentação dizer os quatro métodos (a `docs/SPEC-F14-EXECUCAO.md`, linha 94, lista `POST`,
  `PUT`, `PATCH` e `DELETE`); o README e o `docs/ESPECIFICACAO.md` (linha 406) dizem três.
- **Obtido:** README com três métodos.
- **Teste sugerido:** não é de código; conferir na revisão do README. Se quiser um teste, no
  `FixedIncome.Api.Tests`: `Patch_conta_no_limite_de_escritas`.

## RISCOs (não bloqueiam)

| # | Cenário | Severidade | Resumo |
|---|---|---|---|
| R1 | X01 | média (decisão 4) | um título legado estourado leva o resumo inteiro a 400 |
| R2 | K02 | média (decisão 4) | `ForwardedHeaders__KnownNetworks` na forma escalar (sem índice) é ignorado em silêncio, inclusive com lixo |
| R3 | L06 (L01 a L08) | baixa (decisão 4) | `Retry-After` é sempre 60, mesmo com a janela pela metade (o cliente espera até 19 s a mais que o necessário) |
| R4 | L08h | baixa (decisão 4) | IPv6 particionado por endereço (`2001:db8::1` e `::2` têm limites separados) |
| R5 | L08i | baixa (decisão 4) | `::ffff:198.51.100.9` em partição própria, separada de `198.51.100.9` |
| R6 | K02 | baixa | `10.0.0.5` (sem máscara) recusado, o operador espera /32 |
| R7 | K02 | baixa | `0.0.0.0/0`, octal e zeros à esquerda (`0172.18.0.7/32` lido como 122.18.0.7) e bits de host aceitos sem aviso; espaço antes recusado e depois aceito |
| R8 | K01 | baixa | a mensagem de `RateLimiting__WritesPerMinute` inválido não traz o valor recusado |

## Observações sem severidade

- `HEAD` e `OPTIONS` (inclusive o preflight de CORS com `Origin: http://localhost:4200`) respondem 405 na fase e
  na `main`: anterior à fase. Nunca 429. O front com origem diferente da API precisaria de CORS, mas CORS está
  fora da F14.
- O calendário e as cotações só começam em 2020-01: quem tentar IPCA+ ou acumulado com data anterior a 2020
  recebe 400 de calendário ou "Cotação de IPCA ausente".
- `DELETE /api/assets/{id}` de título com aportes devolve 400 "Título possui aportes e não pode ser removido." (RN
  anterior, não é da F14); o QA removeu os aportes por SQL antes de remover os títulos de teste.
- O `qaf14-x` terminou com 12 registros `fail:` no log, todos do acumulado de IPCA (B1); `qaf14-l30` e
  `qaf14-fwd`: nenhum `fail:`.

## Dados criados durante o QA

Banco `qaf14x` (some com o `qaf14-db`; nada no banco do Compose). Dos dados abaixo, só o título e o aporte
da X05 continuam no banco; os outros foram removidos ao fim de cada cenário:

- X01: `QA-F14 X01 LEGADO CDI 1E6` `67da92b7-a7fe-499d-bcc6-588f95bbe67a` (aporte `244d48d9-3292-4eba-acf9-c105aabfa168`),
  `QA-F14 X01 OK PRE10` `197d3f76-6367-4581-b63a-923495548dbb` (aporte `000e3552-bfe7-46df-8bb6-ae31aa8029b6`): removidos.
- X03: `QA-F14 X03 LCA IPCA no teto` `a01f6ddc-707e-4e08-9c06-683d8bba125c` (aporte `21576f65-eab1-4ae8-a614-3509d0dde27a`),
  `QA-F14 X03 LCA IPCA minimo` `b4aee2a3-655a-448a-a124-6c793d540b14` (aporte `2a1dcb43-52f0-4a7b-964b-db07bf26484a`): removidos.
  As 120 cotações sintéticas de IPCA (2010-01 a 2019-12) e as demais alterações de `index_rate` foram desfeitas por `restaura`.
- X04: `QA-F14 X04 PRE100` `d63530bc-7418-47de-86ba-5c6b3b394197` (aporte pela API `ebd7583e-ea29-44ec-8872-12429bedc7cb` mais 4.499
  por SQL): removidos.
- X05: `QA-F14 X05 PRE10` `41c80b38-0d5f-448d-ad69-dcfddad41591` (aporte `f6210dde-c083-4755-b591-fc4400f6fee0`): **ainda no `qaf14x`**.

Banco `qaf14` (a cópia da carteira, some com o `qaf14-db`):

- L01: `QA-F14 L01` `809ad9d0-6960-4cbf-a4f7-1eaa07b47c21` (nome final `QA-F14 L01 30`).
- L03: `QA-F14 L03 minusculo` `6f26d314-2037-4c1e-9964-cffc1cadd8f4` (criado por `POST` em minúsculas).

Os ids estão também em `$QA/out/ids.txt` (formato `nome id banco`).

Contêineres meus removidos: `qaf14-cfg`, `qaf14-v6`, `qaf14-main-x`. **Não removi** `qaf14-x`, `qaf14-l30`, `qaf14-fwd`,
`qaf14-proxy` nem a imagem; a limpeza final é do coordenador. O banco e o volume do Compose não receberam
escrita desta parte.

## Restauração das cotações

Último `restaura` em `qaf14x` depois da X03, e as X04 e X05 não tocaram `index_rate`. No fim: 1820 linhas,
`md5` `60137f7eaa8b33249a0ab4112ec50e65`, igual à linha de referência de `out/index-rate-qaf14x.txt`.

## Reexecução após a correção (08/12/2026)

Só o QA14-X03, depois da correção do BUG B-1 (estouro do acumulado de IPCA), contra o código atual da árvore de
trabalho (sem commit; `git diff | sha256sum` `3bb177c9...e310`, o mesmo no início e no fim). Mesma pilha da
reexecução da Parte A: `qaf14-fase:latest` (id `25415f3f6`) como `qaf14-x` (28145, limite 100000), banco `qaf14x`
com o esquema pelas migrations e o mercado copiado do volume do Compose lido em `:ro` e sem rede (1820 cotações,
`md5` `60137f7e...`), tabela `qa_index_rate_bkp` e `restaura` como no roteiro.

**1. O caso do pedido: IPCA de 10.000% ao mês em todos os 82 meses reais** (`update index_rate set value = 10000
where index_type='Ipca'`).

```
GET /api/indexes/Ipca/accumulated?from=2020-01-01&to=2020-12-31
-> 200 {"...","accumulatedPercentage":112682503013196972066120000.00}
GET /api/indexes/Ipca/accumulated?from=2020-01-01&to=2026-09-30
-> 400 {"statusCode":400,"success":false,"message":"O fator de crescimento está fora do intervalo representável.","data":null}
```

Virada por data (`from=2020-01-01`): `to=2020-06-30` 200; `2021-06-30`, `2022-06-30`, `2023-06-30`, `2024-06-30` e
`2025-06-30` 400. Antes da correção o 2026-09-30 dava 500.

**2. Projeções IPCA+ e resumo, com o IPCA em 10.000%** (títulos `QA-F14 X03 LCA IPCA no teto`, Lca, Ipca, taxa
100, e `QA-F14 X03 LCA IPCA minimo`, taxa 0,000001, ambos 2020-01-02 a 2030-01-02, aporte de 0,01 em 2020-01-02):

| `referenceDate` | aporte, título e resumo (teto e mínimo) |
|---|---|
| 2020-12-01, 2021-03-01 | 200 em todas as rotas |
| 2021-04-01, 2022-06-01, 2026-09-01 | 400 em todas as rotas, com "O fator de crescimento está fora do intervalo representável." e `data` nulo |

A virada continua entre 2021-03 e 2021-04, igual à da Parte B original: nada regrediu.

**3. IPCA de 100% ao mês** (120 cotações sintéticas de 2010-01 a 2019-12, só em `qaf14x`, e valor 100 em todo o
IPCA, 202 linhas):

```
accumulated 2010-01-01..2017-05-31 -> 200 (accumulatedPercentage 61897001964269013744956211100)
accumulated 2010-01-01..2017-06-30 -> 400 "O fator de crescimento está fora do intervalo representável."
accumulated 2010-01-01..2018-01-31 -> 400 (mesma mensagem)
accumulated 2010-01-01..2020-06-30 -> 400 (mesma mensagem)
```

Mesma fronteira de antes (mês 90: 200 em 2017-05, o 500 virou 400 em 2017-06). Projeções (aporte, título, resumo,
teto e mínimo) em 2020-12-01, 2022-06-01 e 2026-09-01: 200 em todas.

**4. Valores extremos negativos** (2020-01 a 2020-12). IPCA de -999.999,999999%: acumulado 2020 **400** com a mesma
mensagem (antes: 500). IPCA de -100%: acumulado 200 (`-100.000000`); projeção do aporte, do título e resumo em
2021-01-04: 400 com "A base da potência deve ser positiva." (inalterado, 400 de domínio).

**5. Log do servidor.** Zero `OverflowException` no log do `qaf14-x` durante todo o X03; as únicas linhas `fail:` do
processo (149) são as 23503 da C06 desta mesma reexecução, nenhuma do X03 (a contagem de `fail:` ficou em 149 antes
e depois do X03).

**6. Restauração.** `restaura` entre os cenários e no fim: 1820 linhas, `md5` `60137f7eaa8b33249a0ab4112ec50e65`
(igual à referência; as 120 cotações sintéticas saíram com o `restaura`). Os dois títulos e os aportes do X03 só
existiram no `qaf14x`, removido com o `qaf14-db`. Limpeza geral e prova de que o volume do Compose ficou intacto:
ver a seção "Reexecução" de `docs/QA-F14-parteA.md`.

**Resultado: X03 = OK (BUG B-1 corrigido).** O acumulado de IPCA estourado responde 400 com mensagem de domínio nos
três casos (10.000%, 100% e -999.999,999999%), nunca 500; as projeções IPCA+ e o resumo mantêm as viradas de 200
para 400 nas mesmas datas e sem 500.
