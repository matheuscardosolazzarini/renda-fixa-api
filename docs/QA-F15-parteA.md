# QA exploratório F15, Parte A (pilha `qaf15a`, cotações reais, só leitura)

Executor: agente `qa-exploratorio`. Roteiro: `docs/QA-F15-ROTEIRO.md` (aprovado pelo Matheus em
15/12/2026, as cinco "Decisões antes de executar" aceitas como propostas, inclusive a classificação do
item 4). Escopo: cenários A00 a A15. A Parte B (manipulação de cotações, carga, limite de escritas,
importação) fica em `docs/QA-F15-parteB.md` e rodou ao mesmo tempo, em outra instância, com a pilha
`qaf15b`. Nada foi corrigido. Scripts e saídas brutas ficam no scratchpad
(`.../scratchpad/qaf15/js`, `.../a`, `.../out`), não no repositório.

## Veredito da Parte A: SEM BUGS BLOQUEANTES

- 16 cenários: **13 OK**, **2 RISCO (baixa)** (A09, A11), **1 BUG (baixa)** (A15, documentação),
  0 `NÃO EXECUTADO`. Um subcaso do A12 ficou `NÃO CONCLUSIVO` (ver o cenário).
- Nenhum 500 em nenhuma requisição da Parte A (zero `fail:` e zero `Exception` no log da `qaf15a-fase`).
- Nenhuma divergência de valor: 84 itens de CDI e 82 de IPCA da série real conferidos contra o
  `/accumulated`, contra o recálculo independente da RN-09 a partir das cotações listadas, contra a
  variação publicada (IPCA) e contra o SGS 4391 e 433 do Banco Central (83 de 83 e 82 de 82 meses cheios
  iguais).
- Regressão do `/accumulated` e de `GET /api/indexes/{indexType}`: 1214 + 332 requisições, fase contra
  `main`, byte a byte iguais.
- Os dois achados são de documentação (README) e de severidade baixa.

## Ambiente

| Item | Valor |
|---|---|
| Data e hora | 15/12/2026 (terça), 21h24 a 21h40 em Brasília (00h24 a 00h40 UTC de 16/12); cabeçalho `Date` da API: `Wed, 16 Dec 2026 00:24:29 GMT`. **T** = 2026-12-15 |
| Commit base | `HEAD` = `origin/main` = `f79aaa58c3c2e2dd00a2cc90b4810627b2d18d36`; fase só na árvore de trabalho (`git status --short`: 22 entradas; `git diff` sha256 `819d2e2ed64806a5...`, igual no início e no fim) |
| Docker / Node | Docker Desktop; Node v26.13.1; Git Bash |
| Imagens | `qaf15-fase:latest` (`e6b8bae61c02`, `docker build .` da árvore de trabalho) e `qaf15-main:latest` (`fc2ad9510d28`, `git archive origin/main`); prontas da preparação comum |
| Pilha | `qaf15a-db` (`postgres:16-alpine`, banco `qaf15`), `qaf15a-fase` em `127.0.0.1:28151` e `qaf15a-main` em `127.0.0.1:28152`; `ASPNETCORE_ENVIRONMENT=Development`, importação desligada, `HTTPS_PROXY` morto, `RateLimiting__WritesPerMinute=100000`; `Server: Kestrel` confirmado nas duas |
| Banco (cópia do mercado do Compose) | `index_rate`: CDI 1740 cotações de 2020-01-02 a 2026-12-08; IPCA 82 de 2020-01-01 a 2026-10-01. `holiday`: 399 datas, 2020-01-01 a 2050-12-25. Cópia igual ao Compose (`diff` vazio contra a foto). **Nunca alterada**: a foto do fim é igual à do início |
| **L** | 2026-12-08 (terça), valor 0.050788 |
| **C** (corte, dia útil seguinte a L) | 2026-12-09 (quarta) |
| **M** | 2026-10 |
| **F** | 2020-01-02 |
| Passo 3 (atualizar cotações) | não rodou: L (12-08) não é anterior a T − 10 dias (12-05) |
| Internet | só `api.bcb.gov.br` (SGS 4391 e 433), no A07 |

L, C e M iguais no início e no fim (conferidos de novo ao final).

## Desvios do roteiro (nada muda o resultado)

- **D1.** O `curl.exe` é nativo do Windows: o `-o "$QA/out/c.json"` do `cmp15` gravava num caminho
  que ele não entende, e a primeira execução do A01 saiu sem corpo. Troquei por `$QAW/out/c.json`
  (caminho `C:/...`) e refiz o A01 inteiro.
- **D2.** Para os blocos de entrada (A01 a A04, A09, A13) escrevi `cmpq.mjs`, que roda `/monthly` e
  `/accumulated` com a mesma entrada e compara status, `Content-Type` e mensagem, uma linha por caso.
  Equivale ao `cmp15`, só mais compacto. Para o A05, `env15.mjs` confere o envelope de cada corpo de
  erro (chaves, ordem, `statusCode`, `data` nulo, UTF-8, português, sem pilha).
- **D3.** `curl -X HEAD` pendura esperando corpo; usei `curl -I`. Mesma informação.
- **D4.** O `grep -iE 'fail'` do A00 casa a linha `Failed to determine the https port for redirect`
  (aviso `warn:` do Kestrel em contêiner HTTP, sem relação com a fase). Não há `fail:` no log.
- **D5.** No A12 o caso "entre L e C" não tem data: L é terça e C é quarta, então não existe dia
  entre os dois.

## Cenários

### QA15-A00, Reconhecimento e linha de base: OK

```
sqa "$FOTO"
Cdi|1740|2020-01-02|2026-12-08|e512fece342e4132f604af7588b2de59
Ipca|82|2020-01-01|2026-10-01|66fcca300c66e3602ff7be8e5e788ab9
holiday: 2020-01-01 | 2050-12-25 | 399
T=2026-12-15 L=2026-12-08 C=2026-12-09 M=2026-10      (salvo em $QA/a/simbolos.txt)

GET /api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20
HTTP/1.1 200 OK | Content-Type: application/json; charset=utf-8 | Server: Kestrel | Date: Wed, 16 Dec 2026 00:24:29 GMT
log: "Hosting environment: Development", "Now listening on: http://[::]:8080"; nenhum `fail:`
```

Fase: `/monthly` 200. `main`: `/monthly` 404 (rota nova, como esperado).

### QA15-A01, `indexType` na rota: OK

42 valores, cada um nas três rotas (`monthly`, `accumulated`, lista de cotações), `?from=2026-09-16&to=2027-01-20`.
Saída em `$QA/a/a01.txt`. `/monthly` e `/accumulated` com o mesmo status, `Content-Type` e mensagem em
todas as linhas.

| Entrada | `/monthly` | `/accumulated` |
|---|---|---|
| `Cdi`, `cdi`, `CDI`, `cDi` | 200, `"indexType":"Cdi"`, corpo idêntico (md5 igual nas 4 caixas) | igual |
| `Ipca`, `ipca`, `IPCA` | 200, `"indexType":"Ipca"`, corpo idêntico | igual |
| `PreFixed`, `prefixed`, `PREFIXED` | 400 `Só há cotação para CDI e IPCA.` | igual |
| `1`, `2`, `0`, `-1`, `+1`, `%2B1`, `01`, `1.0`, `%201`, `1%20`, `0x1`, `3`, `99999999999` | 400 `O valor do campo 'indexType' é inválido.` | igual |
| `Cdi,Ipca`, `Ipca,Cdi`, `Cdi,PreFixed`, `Cdi%2CIpca`, `Cdi|Ipca`, `Cdi;Ipca`, `Cdi,1` | 400 `O valor do campo 'indexType' é inválido.` (nenhum chegou ao caso de uso como valor 3) | igual |
| `%20Cdi`, `Cdi%20`, `%20Cdi%20`, `Cdi%09`, `Cdi%0A` | 200, `"indexType":"Cdi"`, corpo idêntico ao de `Cdi` | igual (herdado, risco 3 da F12) |
| `Cdi%00` | 400 sem corpo e sem `Content-Type` (recusa do Kestrel antes da aplicação) | igual |
| `Cd%C4%B1` (ı turco), `CD%C4%B0` (İ), `%EF%BC%A3di` (fullwidth), `Cdi%E2%80%8B` (espaço de largura zero) | 400 `O valor do campo 'indexType' é inválido.` | igual |
| `Foo` | 400 `O valor do campo 'indexType' é inválido.` | igual |
| segmento vazio (`/api/indexes//monthly`) | 404 `Recurso não encontrado.` | igual |
| 5000 `C`, `Cdi%2F`, `Cdi%5C`, `%C0%AF`, `Cdi%FF`, `Cdi%EF%BF%BD` | 400 `O valor do campo 'indexType' é inválido.` | igual |

Nenhum 500. `+1`, `01` e `1.0` dão 400 (não são aceitos como `Cdi`), então o RISCO do roteiro não se aplica.
Observação herdada: `Cdi%00` responde 400 vazio (Kestrel), nas duas rotas e na lista de cotações.

### QA15-A02, Datas malformadas e formatos alternativos: OK (aceitos listados, herdados)

84 casos (42 valores em `from`, os mesmos em `to`), mais `Accept-Language` e valores gigantes. Saída em
`$QA/a/a02.txt`. **Zero diferenças entre `/monthly` e `/accumulated`**, nenhum 500.

- **Aceitos com 200 nas duas rotas** (herdado, risco 1 da F12; é a lista do que o `/monthly` aceita, para a
  correção futura): `2026-9-16`, `2026/09/16`, `09/16/2026` (lido como MM/dd, cultura invariante),
  `01/02/2026` (2 de janeiro, não 1 de fevereiro), `Sep 16 2026`, `2026-09-16T00:00:00` (só meia-noite),
  ` 2026-09-16` e `2026-09-16 ` (espaços), `2026-09-16%0A`, `2026-09-16%00`. Os campos `from` e `to` são
  ecoados em `yyyy-MM-dd` (por exemplo, `from=2026-9-16` volta `"from":"2026-09-16"`).
- **Recusados com 400** `O valor do campo 'from' é inválido.` (ou `'to'`), no envelope: `20260916`,
  `16/09/2026`, `16-09-2026`, `16.09.2026`, `2026-09-16T12:00:00Z`, `...-03:00`, `2026-09-16 00:00`,
  `2026-09-16Z`, `16 set 2026`, `+2026-09-16`, datas inexistentes (`2026-02-29`, `2026-02-30`,
  `2026-04-31`, `2026-13-01`, `2026-00-10`, `2026-09-00`, `0000-01-01`, `10000-01-01`, `-2026-01-01`),
  dígitos fullwidth e arábico-índicos, lista `2026-09-16,2026-09-17`, `null`, `undefined`, `NaN`, `true`,
  `1`, `0`, `{}`, `[]`. `2024-02-29` é aceito (válida). `null`, `undefined` e `NaN` dão a mensagem de
  "inválido", então o RISCO do roteiro não se aplica.
- **`Accept-Language`** `pt-BR`, `en-US` e `tr-TR` com `from=01/02/2026`, `16/09/2026` e `2026-9-16`:
  corpos idênticos entre os idiomas (md5 igual). A leitura não depende da cultura da requisição.
- **Gigantes**: 5000 caracteres em `from` dá 400 `O valor do campo 'from' é inválido.`; 20000, 40000 e
  200000 dão 414 sem corpo (Kestrel), nas duas rotas. Nunca 500.

### QA15-A03, Parâmetros ausentes, vazios, repetidos, extras e com outra caixa: OK

23 casos (`$QA/a/a03.txt`), zero diferenças entre as rotas.

- Sem nenhum parâmetro, `from&to` e `from=&to=`: 400 `O campo 'to' é obrigatório. O campo 'from' é obrigatório.`
  (a mensagem lista `to` antes de `from`, igual ao `/accumulated`). Só `to` ausente ou vazio: `O campo 'to' é obrigatório.`;
  só `from`: `O campo 'from' é obrigatório.`
- `FROM`/`TO`, `From`/`To`, `from=...&TO=...&to=2026-10-01` (o primeiro vence): 200, corpo idêntico ao da forma
  minúscula (md5 igual).
- `indexType=Ipca` na query: continua `"indexType":"Cdi"`, mesmo corpo. Parâmetros extras (`months`, `page`,
  `pageSize`, `format`): ignorados, mesmo corpo. `from%2D...` codificado: 200, mesmo corpo. `&&from=...&&to=...&`: 200.
- Repetido, o primeiro valor vence nas duas rotas, inclusive quando o primeiro é inválido e o segundo válido
  (`from=abc&from=2026-09-16` dá 400 `'from' é inválido`) e o contrário (`from=2026-09-16&from=abc` dá 200).
  Herdado (risco 2 da F12), igual nas duas rotas.
- `from[]=...`, `from[0]=...`: 400 `O campo 'from' é obrigatório.`. `from=...;to=...`: 400 com as duas mensagens
  concatenadas (`O campo 'to' é obrigatório. O valor do campo 'from' é inválido.`).
- `GET` com corpo JSON: ignorado, corpo de resposta idêntico ao sem corpo.

### QA15-A04, Caminho e método: OK

- Caminho: `Cdi/monthly`, `Cdi/monthly/` (barra final), `Cdi/Monthly`, `CDI/MONTHLY`, `/API/INDEXES/cdi/MONTHLY`,
  `Cdi/./monthly` e `Cdi/../Cdi/monthly`: 200, corpo idêntico (md5 igual com e sem a barra final).
  `Cdi/monthly/x`, `Cdi/monthly.json`, `Cdi/monthly%20`, `Cdi//monthly` e `/api/indexes//monthly`: 404 `Recurso não encontrado.`.
  `Cdi%2Fmonthly` e `/api/indexes/monthly`: 400 `O valor do campo 'indexType' é inválido.` (efeito de rota, como o roteiro previu).
- Método (`/monthly` e `/accumulated`, linha a linha): `OPTIONS`, `POST`, `PUT`, `PATCH`, `DELETE` e `TRACE` dão
  **405** com `Allow: GET` e `Content-Type: application/json; charset=utf-8`, idêntico nas duas rotas.
- `Accept: application/xml` e `text/plain`: 200 `application/json; charset=utf-8` nas duas rotas.
- **Observação (sem severidade):** `HEAD` responde **405** com `Allow: GET` e `Content-Type: application/json`, e
  não 200 sem corpo como o roteiro esperava. É igual ao `/accumulated` (fase e `main`) e a `HEAD /api/assets`
  (405 com `Allow: GET, POST`): a API inteira só atende `GET`, não é efeito da F15. Registro para quem
  testar a rota com uma sonda de `HEAD`.

### QA15-A05, Envelope e mensagens de erro: OK

`env15.mjs` sobre 15 URLs de `/monthly` e 5 de `/accumulated` (`$QA/a/a05.txt`). Todas: `Content-Type:
application/json; charset=utf-8`; chaves `statusCode, success, message, data` nessa ordem; `statusCode` igual ao
status HTTP; `success` falso; `data` nulo; acentos em UTF-8 correto; português; sem pilha, sem nome de classe,
sem `errors`.

| Entrada | Mensagem |
|---|---|
| `Cdi from=2026-10-10 to=2026-10-01` (e `Ipca`) | `A data inicial não pode ser posterior à data final.` |
| `Cdi from=to=2026-10-01` | `O período de 2026-10-01 a 2026-10-01 está vazio: no CDI a data final não entra no acumulado, então to precisa ser posterior a from.` (texto inteiro igual ao do `/accumulated`) |
| `Cdi 2016-01-01 a 2026-01-02` | `O período não pode passar de 120 meses: com início em 2016-01-01, a data final vai até 2026-01-01.` (o `/accumulated`, que não tem esse limite, responde a mensagem do calendário: por desenho) |
| `PreFixed`, mesmo com `from > to` | `Só há cotação para CDI e IPCA.` (a ordem das validações é a do `/accumulated`: indexador antes das datas) |
| `1`, `Foo` | `O valor do campo 'indexType' é inválido.` |
| `to` ausente / `from` ausente / ambos | `O campo 'to' é obrigatório.` / `O campo 'from' é obrigatório.` / as duas, `to` primeiro |
| `Foo?from=abc` | `O campo 'to' é obrigatório. O valor do campo 'from' é inválido. O valor do campo 'indexType' é inválido.` (igual ao `/accumulated`) |
| `from=2016-01-01&to=2026-01-02&from=2026-10-10` | 120 meses com o primeiro `from` (o primeiro vence) |

Ordem com duas causas juntas: `PreFixed` + `from > to` dá a mensagem de `PreFixed`; `indexType` inválido sem datas
junta as três mensagens; 120 meses com `from` repetido usa o primeiro. Idêntico ao `/accumulated` onde a causa
existe nos dois.

### QA15-A06, Varredura completa com dados reais: OK

`mensal15.mjs ... --cotacoes` (saídas em `$QA/a/a06-*.txt`, séries em `$QA/a/cdi-serie.json` e `ipca-serie.json`).

| Chamada | Resultado |
|---|---|
| `Cdi 2020-01-01 → 2030-01-01` | 200, 10146 B, **84 itens** (2020-01 a 2026-12), `effectiveTo` 2026-12-09 (= C). **0 `DIVERGE`**. Composição − acumulado = **−3,04e-6 p.p.** (acumulado 95.470933; em 2 casas 95.47 x 95.47) |
| `Ipca 2020-01-01 → 2030-01-01` | 200, 9919 B, **82 itens** (2020-01 a 2026-10), `effectiveTo` 2026-10-31. **0 `DIVERGE`**. Composição − acumulado = **+1,59e-6 p.p.** (44.853610; 44.85 x 44.85) |
| 12 janelas `y-03-17 → (y+1)-02-11`, 2020 a 2025, CDI e IPCA | 12 itens cada, todas `OK`; composição − acumulado entre −3,04e-6 e +3,82e-6 p.p., sempre igual em 2 casas |
| `Cdi 2026-09-01 → 2026-11-01` | `OK`, setembro **1.081673** e outubro **1.071982** (âncoras da Calculadora do Cidadão) |

- Janeiro/2020 do CDI começa em 2020-01-01, **não parcial**, 0.376633. Só o último item (2026-12-01, 0.305115,
  `[12-01, 12-09)`, 6 dias úteis) é parcial.
- Âncoras do IPCA: 2020-01 `0.21`, 2020-05 `-0.38`, 2022-07 `-0.68`, 2022-08 `-0.36`, 2022-09 `-0.29` (literais
  `0.210000`, `-0.380000` etc.), iguais ao esperado.
- Cada item de CDI bate com o recálculo da RN-09 (fator diário exato, 16 casas, fator em 8 casas) sobre as
  cotações de `GET /api/indexes/Cdi` do pedaço; cada item de IPCA com o valor publicado do mês. Nenhum item sem
  dia útil, nenhum mês omitido com dia útil, `isPartial` conforme a regra da D-4 em todos.
- Composição dos itens dentro de 1e-4 p.p. (D-1) em todas as medidas (maior módulo: 5,0e-6 p.p., no A08 linha 11).

### QA15-A07, Oráculo externo: SGS 4391 e 433: OK

`api.bcb.gov.br` respondeu 200 nas duas séries (`sgs.4391`, `sgs.433`, 01/01/2020 a 15/12/2026). Nenhum dado do
projeto foi enviado.

```
Cdi 83 de 83 meses cheios iguais ao SGS
Ipca 82 de 82 meses cheios iguais ao SGS
```

CDI comparado em 2 casas contra a série 4391, IPCA exatamente contra a 433. Dezembro/2026 do CDI ficou de fora por
ser parcial (a API termina em 12-09; o SGS já mostra `0.51` para o mês até 14/12, que não é comparável). Zero
diferenças, inclusive nos meses com feriado de 20/11 antes e depois da Lei 14.759/2023.

### QA15-A08, Virada de ano, feriado no dia 1, Carnaval, Semana Santa e 20/11: OK

27 execuções (as 21 linhas, com as linhas 12, 18, 20 e 21 desdobradas), todas com `--cotacoes`; todas `OK`,
saída em `$QA/a/a08.txt`.

| Linha | from → to | Resultado |
|---|---|---|
| 1 | CDI 2024-12-02 → 2025-01-02 | 1 item (dez/2024 até 2025-01-01, 0.931431, não parcial); janeiro omitido; `effectiveTo` 2025-01-02 |
| 2 | 2024-12-02 → 2025-01-03 | 2 itens; janeiro `[01-01, 01-03)` 0.045513, parcial |
| 3 | 2024-12-02 → 2024-12-31 | dezembro parcial (31/12 é dia útil e fica de fora), 0.885515 |
| 4 | 2025-01-01 → 2025-01-02 | 200, `months: []`, `effectiveTo: null` (o `/accumulated` dá 400, D-5) |
| 5 | 2025-12-31 → 2026-01-02 | dez/2025 `[12-31, 01-01)` 1 DU, parcial, 0.055131; janeiro omitido |
| 6 a 9 | viradas 2021/22, 2022/23, 2023/24, 2020/21 | todos os casos de 01/01 em sábado, domingo, segunda e sexta como a coluna "Esperado" |
| 10, 11 | IPCA 2025-12-15 → 2026-01-10; 2020-12-31 → 2021-01-01 | 2 itens cada, não parciais, iguais ao publicado |
| 12 | 2025-05-01 e 2025-05-02 → 2025-06-01 | mesma variação 1.138776, os dois não parciais |
| 13 | 2025-04-30 → 2025-05-02 | abril `[04-30, 05-01)` parcial, maio omitido |
| 14, 15 | 2025-03-01 → 03-05 e 03-06 | vazio (Carnaval 03 e 04/03); `[03-01, 03-06)` 1 DU (05/03), parcial |
| 16 | 2025-03-04 → 2025-04-01 | março não parcial (0.964030) |
| 17 | 2025-04-18 → 2025-04-22 | 200 vazio |
| 18 | 2023-11-01 → 12-01 e 2024-11-01 → 12-01 | cotações = dias úteis nos dois (20/11/2023 DU com cotação, 20/11/2024 feriado sem cotação) |
| 19 | 2025-05-31 → 2025-07-01 | maio omitido, junho cheio não parcial |
| 20 | 2026-11-01, 11-03 e 11-04 → 12-01 | 11-01 e 11-03 iguais (0.969396), não parciais; 11-04 parcial (0.918141) |
| 21 | 2026-10-01 → 10-30, 10-31 e 11-01 | 10-30 parcial (1.020676); 10-31 e 11-01 iguais (1.071982), não parciais |

Nenhum 400 de lacuna nas vésperas de feriado.

### QA15-A09, Começo da série e cobertura do calendário: OK, com RISCO (baixa)

`mensal15` (`$QA/a/a09.txt`) e comparação com o `/accumulated` (mesma mensagem em todos os 400).

| Tipo | from → to | Resultado |
|---|---|---|
| Cdi | 2020-01-01 → 2020-02-01 | 200, 1 item jan/2020, 0.376633, não parcial |
| Cdi | 2020-01-01 → 2020-01-02 | 200 vazio, `effectiveTo` `null` (acumulado: 400 `Não há cotação de CDI publicada no período de 2020-01-01 a 2020-01-02.`, D-5) |
| Cdi | 2020-01-01 → 2020-01-03 | 200, 1 item parcial, 0.017089 |
| Cdi | 2019-12-31 → 2020-02-01; 2019-01-01 → 2019-06-01; 2016-12-15 → 2026-12-15 | 400 `Data <from> fora do período coberto pelo calendário (2020-01-01 a 2050-12-31).`, igual ao `/accumulated` |
| Ipca | 2019-12-01 → 2020-03-01; 2019-12-31 → 2020-01-31 | 400 `Cotação de IPCA ausente para 2019-12.`, igual ao `/accumulated` |
| Ipca | 2020-01-01 → 2020-01-01 | 200, 1 item `0.210000` |
| Ipca | 2016-12-15 → 2026-12-15 | 400 `Cotação de IPCA ausente para 2016-12.` |
| Cdi | 2020-01-02 → 2020-01-02 | 400 de período vazio |

**RISCO (baixa):** a mensagem de lacuna do IPCA antes de 2020 (`Cotação de IPCA ausente para 2019-12.`) não diz
que a série começa em 01/2020. O README diz (`A série importada começa em 01/2020`), a resposta não. Igual ao
`/accumulated` (herdado).

### QA15-A10, Fuzz diferencial `/monthly` contra `/accumulated`: OK

Semente 15, 400 períodos por indexador, intervalo `2019-11-01` a `2027-03-31` (`$QA/a/a10.txt`):

| Indexador | acumulado 200 / mensal com itens | acumulado 400 / mensal 400 (mesma mensagem) | acumulado 400 / mensal 200 vazio | Divergências |
|---|---|---|---|---|
| Cdi | 287 | 105 | 8 | **0** |
| Ipca | 332 | 53 | 15 | **0** |

- Em todos os 200 do acumulado, o mensal tem itens e o mesmo `effectiveTo`. Zero 500.
- Em todos os 23 casos de "400 no acumulado, 200 vazio no mensal", a mensagem do acumulado é **só** `Não há cotação
  de CDI|IPCA publicada no período de ...` (períodos depois do corte ou de M); nenhuma de lacuna (`ausente para`)
  nem de calendário.
- Amostra de 20 períodos por indexador (40 no total, `shuf` com fonte fixa) com `--cotacoes`: **40 `OK`**, 0 `DIVERGE`, nenhum `CA-21 DIFERE`.

### QA15-A11, O que o front vê: OK, com RISCO (baixa)

T12 = 2025-12-15, ano atual = 2026-01-01, T10 = 2016-12-15 (`$QA/a/a11.txt`).

| Atalho | CDI | IPCA |
|---|---|---|
| 12 meses (`2025-12-15 → 2026-12-15`) | 200, **13 itens**, primeiro `2025-12-01 [12-15, 01-01)` parcial 0.663582, último `2026-12-01` parcial até 12-09; `effectiveTo` 2026-12-09 (= min(T, C)); `OK`, CA-21 13.87 x 13.87 | 200, 11 itens (2025-12 a 2026-10), nenhum parcial, `effectiveTo` 2026-10-31; `OK`, CA-21 4.44 x 4.44 |
| Ano atual (`2026-01-01 → 2026-12-15`) | 200, 12 itens (jan a dez, dezembro parcial); CA-21 13.12 x 13.12 | 200, 10 itens; CA-21 4.1 x 4.1 |
| 10 anos (`2016-12-15 → 2026-12-15`) | 400 do calendário | 400 `Cotação de IPCA ausente para 2016-12.` |

- `from = L` (2026-12-08 → 2027-01-08): 1 item `[12-08, 12-09)` com variação **0.050788**, igual ao `value` de L em
  `GET /api/indexes/Cdi`. `from = C` (2026-12-09 → 2027-03-31): 200 com `"effectiveTo":null,"months":[]` literal.
- `indexType` canônico (`"Cdi"`) com a rota em `cdi` ou `CDI`; meses em ordem crescente (o `mensal15` confere).
- **Literais:** em 213 de 213 `variationPercentage` das séries inteiras e dos atalhos, **6 casas** (84 de CDI e 82 de
  IPCA nas séries, mais os atalhos). Zero expoente (`E-06`), zero `-0`. Itens de 1 dia útil (`0.050788`) e IPCA de um mês
  (`0.820000`) também saem com 6 casas: a mistura de escalas (`0.0200` ao lado de `0.200180`) **não acontece** com
  este banco (a coluna é `numeric(12,6)`). Ver o BUG 2 de documentação.
- **RISCO (baixa):** o atalho "10 anos" dá 400 nos dois indexadores porque a série começa em 2020. É por
  desenho (D-6, "Fora de escopo"), mas o front precisa limitar o `from` a 2020-01-01.

### QA15-A12, Coerência com `GET /api/indexes/{indexType}`: OK (um subcaso NÃO CONCLUSIVO)

(`$QA/a/a12.txt`)

- `GET /api/indexes/Cdi?from=2026-12-08&to=2026-12-08` → `value` 0.050788.
- `Cdi 2026-09-29 → 2027-02-13` (L − 70 dias até T + 60): `OK` (4 itens), `effectiveTo` **2026-12-09 = C**.
- `Cdi 2026-12-08 → 2027-01-08`: 1 item `[12-08, 12-09)`, `0.050788` parcial, variação = CDI de L; `OK`.
- `Cdi 2026-12-09 → 2027-01-08` (`from = C`): 200, `months: []`, `effectiveTo: null`.
- `Ipca 2026-10-01 → 2027-03-15`: 1 item M (2026-10), `effectiveTo` **2026-10-31**, `0.140000` = `value` publicado; `OK`.
- `Ipca 2026-11-01 → 2027-03-15` (mês seguinte a M): 200 vazio, `null`.
- `Ipca 2026-10-31 → 2027-03-15` (último dia de M): 1 item com `from` = 2026-10-31, `0.140000`.
- **NÃO CONCLUSIVO** (subcaso "entre L e C"): L é terça e C é quarta, não existe data entre os dois, então o caso não
  produz a situação. O comportamento análogo (`from` depois da última cotação, antes do corte) é coberto pelo B04.

### QA15-A13, Datas extremas com dados reais: OK

16 casos, nunca 500 (`$QA/a/a13.txt`, comparação com o `/accumulated`). Todos como o roteiro previu:

- `0001-01-01`: CDI 400 do calendário (`... fora do período coberto pelo calendário (2020-01-01 a 2050-12-31).`); IPCA 400
  `Cotação de IPCA ausente para 0001-01.`; `Cdi 0001-01-01 → 0001-01-01` 400 de período vazio.
- `9989-12-31 → 9999-12-31` (120 meses exatos até `DateOnly.MaxValue`): 200 vazio nos dois indexadores. `9989-12-30`:
  400 `O período não pode passar de 120 meses: com início em 9989-12-30, a data final vai até 9999-12-30.`
- `Cdi 2050-12-30 → 2051-01-31` e `2050-12-31 → 2060-12-31` (depois do corte): 200 vazio.
- `Cdi 2026-12-01 → 2036-12-01`: 200, só dezembro até C (0.305115); `→ 2036-12-02`: 400 de 120 meses.
- `Ipca 2026-12-31 → 9999-12-31`: 400 de 120 meses. `Cdi 9999-12-31 → 9999-12-31`: 400 de período vazio;
  `Ipca` igual: 200 vazio.
- As nove diferenças em relação ao `/accumulated` são as de desenho: D-5 (200 vazio onde o acumulado dá 400 `Não há
  cotação ... publicada`) e o limite de 120 meses (que o acumulado não tem).

### QA15-A14, Regressão: `/accumulated` e `GET /api/indexes`, fase contra `main`: OK

```
node regressao15.mjs $BA $BM 300 15 2019-11-01 2027-03-31
1214 requisições: 1214 iguais, 0 diferentes
```

(14 fixas, mais 300 períodos × 2 indexadores × 2 rotas; cobrem 200, 400 de datas, de período vazio, de
calendário, de lacuna, `PreFixed`, numérico e espaço, inclusive o texto do período vazio do CDI que a fase moveu
para um helper.) Mais 332 requisições minhas, os itens das séries reais do A06 nas duas rotas (`/accumulated` e lista
de cotações), todas 200: **0 diferenças**.

`swagger.json` da fase contra o da `main`: 1 rota nova (`/api/Indexes/{indexType}/monthly`), 3 schemas novos
(`IndexMonthlyItemResponse`, `IndexMonthlyVariationResponse`, `IndexMonthlyVariationResponseApiResponse`), **nada
removido e nada antigo alterado**.

### QA15-A15, Swagger, `.http` e README contra a resposta real: **BUG (baixa)** (documentação)

1. **Swagger contra a resposta.** Parâmetros `indexType` (path, `IndexType`), `from` e `to` (query, `date`, obrigatórios),
   respostas 200 e 400 (como o `/accumulated`). Chaves de `data` no schema e na resposta: `indexType, from, to,
   effectiveTo (date, nullable), months`; do item: `month, from, effectiveTo (date, não nulo), variationPercentage
   (number, double), isPartial`. Batem nos dois sentidos e na ordem da D-7. Observação (sem severidade, convenção do
   Swashbuckle já registrada na spec): `months` sai `nullable: true` no schema e nunca vem `null`; o gerador de tipos do
   front vai tipar como opcional. `IndexType` continua listando `PreFixed` (herdado, F12). Swagger UI: 200.
2. **`.http`.** As duas chamadas novas (linhas 99 e 104) respondem 200 contra a fase, com os dados reais:
   `Cdi 2026-09-16 → 2027-01-20` dá 0.560965 (parcial), 1.071982, 0.969396 e 0.305115 (parcial), `effectiveTo`
   2026-12-09; `Ipca 2026-06-10 → 2026-09-20` dá 0.160000, 0.070000, -0.320000 e 0.820000. O `.http` não traz números
   de resposta.
3. **README, frase a frase** (seção "Variação mensal de um indexador"):
   - "Cada item é igual ao `/accumulated` com o `from` e o `effectiveTo` do item": confirmado (A06, A10).
   - "Compostos podem diferir na 6ª casa": medido ≤ 5,0e-6 p.p.: confirmado.
   - "Lista vazia também pode ser importação atrasada ... `GET /api/indexes/{indexType}`": confirmado (A12).
   - "Um `from` anterior (a 01/2020) responde 400, no CDI por estar fora da cobertura do calendário, no IPCA por
     lacuna": confirmado (A09).
   - "`variationPercentage` (com até 6 casas)": confirmado (A11).
   - Respondem 400: `from` > `to`, `from` = `to` no CDI, pré-fixado, mais de 120 meses: confirmado (A05, A13).
   - **Divergências:** os dois BUGs de documentação abaixo.
4. **Snapshot do front.** `../renda-fixa-web/openapi/renda-fixa-api.json` ainda não tem a rota (`grep -c` dá 0). Não é
   bug da API: o front precisa regenerar o snapshot.

## Lista de bugs

Nenhum bug de severidade alta ou média. Ordenados por severidade:

### BUG 1 (baixa): o exemplo do README da rota `/monthly` traz números que a resposta real não devolve

- **Requisição:** `GET /api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20` (a mesma do README, linha 418).
- **Esperado** (README, fonte de verdade para quem integra; o exemplo do `/accumulated` logo acima usa o valor real
  `1.081673`): o JSON do exemplo é o que a rota devolve para esses parâmetros, ou o README diz que é ilustrativo.
- **Obtido** (cópia real do mercado, L = 2026-12-08):

  ```json
  "effectiveTo":"2026-12-09","months":[
   {"month":"2026-09-01","from":"2026-09-16","effectiveTo":"2026-10-01","variationPercentage":0.560965,"isPartial":true},
   {"month":"2026-10-01","from":"2026-10-01","effectiveTo":"2026-11-01","variationPercentage":1.071982,"isPartial":false},
   {"month":"2026-11-01","from":"2026-11-01","effectiveTo":"2026-12-01","variationPercentage":0.969396,"isPartial":false},
   {"month":"2026-12-01","from":"2026-12-01","effectiveTo":"2026-12-09","variationPercentage":0.305115,"isPartial":true}]
  ```

  O README mostra `0.551377`, `1.267589`, `0.571542` e `0.200180`, com `effectiveTo` `2026-12-15`. São os valores da série
  sintética S1 da spec, apresentados sem aviso de que são ilustrativos. Outubro/2026 do CDI real é 1.071982 (SGS 4391:
  1.07), não 1.267589.
- **Teste que provaria a correção:** não é teste de unidade. Se o exemplo ficar como está, acrescentar ao README
  "valores ilustrativos"; ou, para travar, um teste de documentação no padrão `ReadmeExample_...`
  (por exemplo `ReadmeMonthlyExample_DeveTerOsMesmosCamposDaResposta`), que valida só chaves e ordem.

### BUG 2 (baixa): o README diz que o IPCA de um mês pode sair com 4 casas (`0.8200`), e nenhuma resposta sai assim

- **Requisição:** `GET /api/indexes/Ipca/monthly?from=2026-09-01&to=2026-09-01` (e as variações do A11).
- **Esperado** (README, linhas 468 a 469: "No IPCA de um mês só, o JSON pode sair com 4 casas (`0.8200`)"): ou a frase
  vale, ou não está lá.
- **Obtido:** `"variationPercentage":0.820000`, 6 casas. Em 213 de 213 literais da Parte A (CDI e IPCA, séries inteiras e
  atalhos, itens de 1 dia útil e IPCA de um mês) a escala é sempre 6. O `/accumulated` do mesmo mês também sai `0.820000`
  e `GET /api/indexes/Ipca?from=2026-09-01&to=2026-09-01` devolve `"value":0.820000`. A coluna é `index_rate.value
  numeric(12,6)`, então com PostgreSQL a escala é sempre 6.
- **Impacto:** nenhum no valor; só induz o front a tratar uma variação de escala que não ocorre. O README redige a frase
  como possibilidade ("pode sair"), por isso a severidade é baixa.
- **Teste que provaria a correção:** o contrato de escala na camada da API, por exemplo
  `Monthly_Ipca_DeveSerializarVariacaoComSeisCasas` em `FixedIncome.Api.Tests` (rodando contra PostgreSQL, que é o
  ambiente que o README descreve).

## Riscos e observações

| Id | Severidade | Descrição |
|---|---|---|
| R1 | RISCO (baixa) | A mensagem de lacuna do IPCA antes de 2020 não diz que a série começa em 01/2020 (A09). Igual ao `/accumulated`. |
| R2 | RISCO (baixa) | O atalho "10 anos" dá 400 nos dois indexadores (calendário no CDI, lacuna 2016-12 no IPCA). Por desenho; o front precisa limitar `from` a 2020-01-01 (A11). |
| O1 | observação | `HEAD` responde 405 com `Allow: GET` na rota nova, no `/accumulated` e em toda a API (A04). |
| O2 | observação | `Cdi%00` (NUL no caminho) e query de mais de ~16 KB recusadas pelo Kestrel (400/414 sem corpo e sem `Content-Type`), antes da aplicação, nas três rotas de cotação (A01, A02). |
| O3 | observação | `months` com `nullable: true` no Swagger sem nunca vir `null` (A15, convenção do Swashbuckle). |
| O4 | observação | `../renda-fixa-web/openapi/renda-fixa-api.json` ainda não tem a rota `/monthly` (A15). |
| Herdados | sem severidade | Formatos de data alternativos (`2026-9-16`, `2026/09/16`, `09/16/2026`, `01/02/2026` como 2 de janeiro, `T00:00:00`, espaços e `%0A`/`%00` no fim), `%20Cdi%20`, parâmetro repetido (primeiro vence), mensagem de várias causas com `to` antes de `from`, mensagens com data ISO e nome de campo (L-07). Todos iguais nas duas rotas. |

## Dados criados durante o QA

- **Nenhum título e nenhum aporte** criado pela API (a F15 é só leitura; nenhum `POST`, `PUT` ou `DELETE` com efeito foi
  enviado: os métodos de escrita do A04 deram 405).
- **Nenhuma escrita no banco `qaf15`** (Parte A): foto de `index_rate` e de `holiday` igual no fim (`banco A inalterado`).
- **Nenhuma escrita no banco do Compose**: `fixedincome-db` seguiu parado como encontrado (`estado do Compose igual`).
- Arquivos só no scratchpad: `.../scratchpad/qaf15/a` (séries reais salvas, SGS, saídas dos cenários), `.../out`, `.../js`.

## Limpeza da Parte A

Removidos: contêineres `qaf15a-fase`, `qaf15a-main` e `qaf15a-db` (este com `-v`, só o volume anônimo dele). Mantidos, por
serem compartilhados com a Parte B: as imagens `qaf15-fase:latest` e `qaf15-main:latest` e a rede `qaf15-net`.

Conferido ao fim: nenhum `qaf15a*` restante (`docker ps -a`); `fixedincome-db` e `fixedincome-api` no estado em que
estavam (`Exited`, `diff` igual a `compose-antes.txt`); contêineres alheios iguais à foto inicial; `git status --short`
sem nenhuma alteração além das 22 entradas do início (o único arquivo novo desta Parte é este relatório). A lista
de volumes tem a diferença do volume anônimo do `qaf15b-db` (Parte B, ainda em execução), nenhum volume nomeado novo ou
removido.
