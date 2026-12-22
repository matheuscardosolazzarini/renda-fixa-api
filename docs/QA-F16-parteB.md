# QA exploratório da F16, Parte B (protocolo e quem sobe a API)

Execução da Parte B do roteiro `docs/QA-F16-ROTEIRO.md` (aprovado pelo Matheus em 22/12/2026, com as seis
propostas de "Decisões antes de executar"): cenários **QA16-B00 a QA16-B10**, pilha `qaf16b`. Caixa-preta:
`src/` só foi aberto depois de reproduzidos o travamento da importação (B03) e os 500. Nada foi corrigido.
Scripts e saídas brutas estão em
`C:/Users/matheuss/AppData/Local/Temp/claude/s/325850775458/scratchpad/qaf16b` (`funcs.sh`, `js/`, `out/`).

## Ambiente

| Item | Valor |
|---|---|
| Data | 22/12/2026, cerca de 04h20 a 04h46 UTC (01h20 a 01h46 em Brasília) |
| Commit | `4a78c1924e4f7742b2d4b613d4d1dc92fce30b08` (HEAD); a fase está só na árvore de trabalho, `git diff` sha256 `d49ba761...`, igual antes e depois |
| Símbolos | T = C = 2026-12-22, L = 2026-12-21; CDI 1749 cotações, IPCA 83 (até 11/2026), `holiday` 399 linhas |
| Fase | `docker build` da árvore (`qaf16b-fase:latest`), portas 28171 (`fase`), 28173 (`l30`), 28174 (`imp`) |
| `main` | `ghcr.io/matheuscardosolazzarini/renda-fixa-api:4a78c19...`, porta 28172 |
| Banco | `postgres:16-alpine` em 55462, bancos `qaf16` e `qaf16i`, migrations pela imagem `-migrator` do mesmo SHA |
| SGS | falso, `node`, só em `127.0.0.1:28179`. Nenhum pedido ao Banco Central |
| Em paralelo | a Parte A (`qaf16a-*`) rodava na mesma máquina; nada dela foi tocado |

Alterações em relação ao roteiro (nenhum script dele tinha defeito):

- `sgs-falso.mjs` (só a cópia no scratchpad) ganhou o modo `mudo`: responde 200 `application/json`, envia o
  cabeçalho e não manda mais nada.
- B01, B05 e B07 ganharam casos extras, descritos em cada seção.
- O B04 rodou enquanto o modo `gotejando` do B03 esperava (não grava dado nem usa a `imp`), e o B05, B06 e
  B07 rodaram enquanto a conexão presa era medida.

## Veredito parcial

**COM BUGS, nenhum introduzido pela F16.** Três caminhos de 500 (severidade alta) e um travamento da
importação (média), todos anteriores à fase. Pela decisão 5 do roteiro, não bloqueiam a F16.

| Cenário | Estado |
|---|---|
| QA16-B00 Imagem e linha de base | **OK** |
| QA16-B01 `Sgs__BaseUrl` ao subir | **OK** |
| QA16-B02 Importação completa | **OK** |
| QA16-B03 SGS com defeito | **BUG** (média, anterior à fase): `gotejando` e corpo mudo não desistem |
| QA16-B04 Erros fora do controller | **BUG** (alta, anterior à fase): 500 com `charset=utf-16` |
| QA16-B05 Corpo enorme e cortado | **BUG** (alta, anterior à fase): 500 |
| QA16-B06 Valores adversários | **BUG** (alta, anterior à fase): 500 com `\u0000`; mais riscos |
| QA16-B07 409 de verdade | **OK** |
| QA16-B08 429 e a espera | **OK** |
| QA16-B09 Banco fora do ar | **OK** |
| QA16-B10 Varredura final | **OK**: todo `!!` e todo `fail:` têm explicação nesta lista |

## QA16-B00: OK

- Build com o restore travado passou. `User` `appuser` e porta 8080 nas duas imagens; 338.051.821 B (fase)
  contra 338.069.434 B (`main`). `/app` só tem `appsettings.json`.
- Um investimento de cada `indexType` com depósito em 02/03/2026: lista, resumo e projeções (sem data e em
  30/11/2026) dão 200 nas duas, com `data` idêntico, `message: null` e `fields: []`.
- Em Linux: `400 "Só temos o CDI a partir de janeiro de 2020." ["from"]`; o log mostra os acentos certos
  (`Resposta 400: Data 2019-12-31 fora do período coberto pelo calendário (...)`).

## QA16-B01: OK

Os 11 primeiros valores (`''`, `' '`, `/caminho`, `//servidor/x`, `file:///etc/passwd`, `abc`,
`localhost:28179`, `api.bcb.gov.br`, `ftp://u:CANARIO-URL@x`, `http://`, `http://h:99999`) saem com exit 1
e só a linha `Configuração inválida para Sgs:BaseUrl: informe uma URL absoluta http ou https.`. Os três
últimos sobem. Extras: `http:/x`, `http:x`, `http:///x`, `https://[::`, `http://ex ample`, `http://u@`,
`?a=1` e `/c:/x` também são recusados; `' https://sgs.invalid '` e `http:\\x` sobem (o .NET normaliza os
dois, sem efeito observado).

## QA16-B02: OK

- `foto` de `qaf16i` idêntica à base: `Cdi|1749|...|21c294e6c2b944f82ca2a08aa24f96b7`,
  `Ipca|83|...|a60e92ede4e1e1133e1cd5e593df6f1a`.
- `sgs.log`: os dois pedidos em `/prefixo/sgs/dados/serie/...`, `auth: null`, sem `token`. `CANARIO-URL` 0
  vezes no log da API; o endereço logado é `http://host.docker.internal:28179/prefixo/sgs/...`.
- Resumo, projeções, `/accumulated` e `/monthly` dão 200. No reinício só o período que falta é pedido
  (21/12 a 22/12 e 01/12 a 22/12), o 404 do IPCA vira aviso "sem cotações", e a tabela continua com
  1832 linhas, sem duplicata.
- Observação (sem severidade): a query e a credencial do `Sgs:BaseUrl` são descartadas sem aviso. Quem
  apontar para um espelho que exige token não é informado de que ele não vai.

## QA16-B03: BUG (média, anterior à fase)

| Modo | Resultado |
|---|---|
| `500`, `html`, `cortado` | OK: 4 tentativas por série (13 a 19 s), falha registrada, 0 linhas, `/health` 200 |
| fora do ar | OK: 4 tentativas por série no log da API (`Network is unreachable`), 0 linhas, API de pé |
| `forma` | OK: `FormatException` (`'32/13/2026'`), 1 tentativa por série, 0 linhas |
| `ipca500` | OK: CDI inteiro, IPCA vazio, "Ainda não temos a inflação (IPCA). Tente de novo mais tarde." |
| `lento1` | OK: a primeira estoura em 10 s, a segunda grava tudo (foto igual) |
| `lento` | OK: desiste em 48 s; leituras em menos de 0,3 s e cadastro 201 durante a espera; `/accumulated` C12 |
| `gotejando` | **BUG**: sem retry nem falha depois de 7 min 38 s; só terminou quando derrubei o SGS falso |
| `mudo` (extra) | **BUG**: idem, ainda aberto 4 min depois; só terminou com o reinício da API |
| `desvio` | OK: segue o 302 para `/outro/...` sem aviso e importa tudo (registro, sem regra escrita) |
| `normal` | OK: foto igual à do B02 |

`CANARIO-URL` 0 nos `imp-*.txt`; nenhuma resposta da API cita o SGS. `CANARIO-SGS` aparece só no log.

### BUG-B1 (média, anterior à fase): a importação fica presa para sempre se o corpo do SGS não termina

**Reproduzir** (sem depender do meu ambiente):

1. Servidor que manda o cabeçalho e não termina o corpo:

```bash
node -e "require('http').createServer((q,r)=>{r.writeHead(200,{'content-type':'application/json'});r.flushHeaders()}).listen(28179,'127.0.0.1')"
```

2. Banco migrado e vazio de cotações (`delete from index_rate;`), API com
   `IndexRatesImport__Enabled=true` e `Sgs__BaseUrl=http://host.docker.internal:28179`.
3. Espere. Para o gotejamento, acrescente `setInterval(()=>r.write(' '),1000)` dentro do tratador.

**Obtido.** O log para em `Received HTTP response headers after ... - 200`. Nenhum `OnTimeout`, retry,
"Falha ao importar" nem "Importação de cotações concluída"; a série seguinte não é pedida; 0 linhas.
A conexão fica `ESTABLISHED`. A API atende as demais rotas normalmente e responde "Ainda não temos
cotações do CDI. Tente de novo mais tarde.".

**Esperado.** Desistir em até 150 s e registrar a falha. *Fonte: roteiro B03; spec "Importação das
cotações"; SPEC-F7 P7.*

**Por que (visto no código depois de reproduzir).** O timeout por tentativa e o total do
`AddStandardResilienceHandler` cobrem só até o cabeçalho; o corpo é bufferizado fora deles (no
`SgsNonJsonResponseHandler` e no `GetAsync`), sem `CancellationToken` no `GetAsync`. O job espera a
execução terminar antes do próximo tique do `PeriodicTimer`, então não há nova importação até reiniciar.

**Na `main`.** Não executado: a `main` não deixa trocar o endereço. Pelo `git diff`, a F16 só mudou o
`BaseAddress` neste cliente, então o comportamento é o mesmo.

**Severidade proposta.** Média: a API não trava e nada errado é gravado, mas as cotações param de ser
atualizadas em silêncio. A tabela do roteiro põe "importação que trava a API" em alta; a API não trava.

**Teste sugerido.** `Importacao_QuandoCorpoDoSgsNaoTermina_DesisteERegistraFalha`.

## QA16-B04: BUG (alta, anterior à fase)

48 casos, **0 diferentes da `main`** em status, `Content-Type` e `Allow`. 404 com a D4, 405 com a D5 e
`Allow`, 415 com a D6, `Accept` não altera a resposta, `Accept-Language: en-US` continua em português,
`HEAD` sem corpo, todos no envelope. `multipart/form-data` dá 400 com a D3, não 415 (igual à `main`).
`GET /api/assets/abc` dá 400 com `["id"]`. Método inventado dá 405 no envelope. Falha um caso:

### BUG-B2 (alta, anterior à fase): 500 com `charset=utf-16` e corpo de tamanho ímpar

```bash
curl -i -X POST http://127.0.0.1:28171/api/assets -H 'Content-Type: application/json; charset=utf-16' --data-binary '{ }'
```

**Obtido.** `500 {"statusCode":500,"success":false,"message":"Ocorreu um erro interno. Tente novamente
mais tarde.","data":null,"fields":[]}`; no log, `System.Text.DecoderFallbackException: Unable to
translate bytes [7D] at index -1 from specified code page to Unicode.`. Vale também para
`POST /api/positions` e `PUT /api/assets/{id}` (com id inexistente). Com `{}` (2 bytes) dá 400 com a D3.
Não precisa de dado no banco.
**Esperado.** 400 com a D3, "Não conseguimos ler os dados enviados. Confira e tente de novo.", `[]`.
*Fonte: regra do 500.* **`main`:** 500 igual, nas três rotas.
**Teste sugerido.** `Corpo_ComBytesInvalidosParaOCharsetDeclarado_Retorna400`.

## QA16-B05: BUG (alta, anterior à fase)

29 MB (com `100-continue`, sem `Expect` e `chunked`): 400 "Informe um nome com até 120 caracteres."
`["name"]`. `CANARIO16` 0 vezes no log.

### BUG-B3 (alta, anterior à fase): corpo que o Kestrel recusa durante a leitura vira 500

Três gatilhos, mesma origem (`BadHttpRequestException` cai no tratador genérico do
`ExceptionHandlingMiddleware`, que ignora o `StatusCode` da exceção). Nenhum precisa de dado no banco.

**a) Corpo acima de 30.000.000 bytes:**

```bash
node -e "require('fs').writeFileSync('g31.json',JSON.stringify({name:'x'.repeat(31e6)}))"
curl -i -H 'Content-Type: application/json' --data-binary @g31.json http://127.0.0.1:28171/api/assets
```

Obtido: `500`, `Connection: close`, envelope genérico; log `Request body too large. The max request body
size is 30000000 bytes.`. Esperado: 413 com a D7 ou 400 com a D3 (decisão 4). Igual com os três `Expect`.

**b) Corpo que para de chegar** (conexão aberta):

```js
const s=require('net').connect(28171,'127.0.0.1',()=>s.write('POST /api/assets HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nContent-Length: 500\r\nConnection: close\r\n\r\n{"name":"a"'));s.on('data',d=>process.stdout.write(d))
```

Obtido: `500` depois de cerca de 5 s; log `Reading the request body timed out due to data arriving too
slowly.`. Esperado: 408 (ou 400) no envelope.

**c) `chunked` malformado:**

```js
const s=require('net').connect(28171,'127.0.0.1',()=>s.write('POST /api/assets HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\nZZ\r\n{}\r\n0\r\n\r\n'));s.on('data',d=>process.stdout.write(d))
```

Obtido: `500`; log `Bad chunk size data.`. Esperado: 400 com a D3.

*Fonte: regra do 500; RN-21.* **`main`:** 500 nos três.
**Teste sugerido.** `Corpo_RecusadoPeloServidor_PreservaOStatus4xxNoEnvelope`.

Observação (sem severidade): quando o cliente fecha a conexão no meio do corpo (`Content-Length` maior que
o enviado, `end` ou `destroy`), ninguém recebe resposta, mas o log ganha
`fail: ... Unexpected end of request content.`, nas duas. A mesma correção calaria.

## QA16-B06: BUG (alta, anterior à fase)

81 casos, **0 diferentes da `main`** em status. `fields` certo em cada caso (inclusive chaves em
maiúsculas), corpo `null`, `[]`, `{`, texto solto e 200 níveis dão a D3 ou a D2, nenhuma mensagem repete o
valor enviado, `1e29` e `1e400` dão 400, `referenceDate=` vazio dá 200. Um 500:

### BUG-B4 (alta, anterior à fase): `\u0000` em `name` ou `issuer` dá 500

```bash
curl -i -H 'Content-Type: application/json' http://127.0.0.1:28171/api/assets \
  -d '{"name":"QA-\u0000fim","issuer":"QA","assetType":"Cdb","indexType":"PreFixed","rate":10,"issueDate":"2025-01-02","maturityDate":"2030-01-02"}'
```

**Obtido.** `500` com o envelope genérico; log `Npgsql.PostgresException: 22021: invalid byte sequence for
encoding "UTF8": 0x00`. Igual com o `\u0000` em `issuer`, e no `PUT /api/assets/{id}` de um investimento
existente.
**Esperado.** 400 com `["name"]` ou `["issuer"]`. *Fonte: regra do 500.* **`main`:** 500 igual.
**Teste sugerido.** `Investimento_ComCaractereNuloNoNomeOuEmissor_Retorna400ComOCampo`.

### BUG-B5 (média, anterior à fase; visto de passagem, consolidar com o A01): data de emissão ausente é aceita

```bash
curl -i -H 'Content-Type: application/json' http://127.0.0.1:28171/api/assets \
  -d '{"name":"QA-F16 sem emissao","issuer":"QA","assetType":"Cdb","indexType":"PreFixed","rate":10,"maturityDate":"2030-01-02"}'
```

**Obtido.** `201`, com `"issueDate":"0001-01-01"` gravado.
**Esperado.** 400 "Informe a data de emissão." `["issueDate"]`. Da mesma origem: `{}` pede só `name`,
`issuer`, `assetType` e `indexType`; a taxa ausente vira "A taxa precisa ser maior que zero." e o
vencimento ausente vira "O vencimento precisa ser depois da emissão."; `POST /api/positions` com `{}` dá
404 "Não encontramos este investimento." `["assetId"]`. *Fonte: `SPEC-F16`, tabela D (D1) e lista de
rótulos; bom senso.* **`main`:** mesmo 201 e mesmas lacunas.
**Teste sugerido.** `Investimento_SemDataDeEmissao_Retorna400PedindoOCampo`.

### Riscos do B06

**RISCO-1 (baixa, anterior à fase): lista separada por vírgula em `assetType` grava outro tipo.**
`POST /api/assets` com `"assetType":"Cdb,Lci"` dá 201 gravado como `Lci`; `"Lci,Lca"` dá 201 gravado como
`TreasuryBond`, um tipo que não foi enviado; `"+1"` vira `Lci`; `"1"` é aceito; em `indexType`, `"2"` e
`"cdi,cdi"` são aceitos. Corpo completo:
`{"name":"QA","issuer":"QA","assetType":"Lci,Lca","indexType":"PreFixed","rate":10,"issueDate":"2025-01-02","maturityDate":"2030-01-02"}`.
Esperado: a A10, "Escolha o tipo do investimento: CDB, LCI, LCA ou Tesouro." `["assetType"]`. *Fonte:
roteiro B06.* `main`: igual (201 `TreasuryBond`). O front usa lista fechada, por isso baixa. Teste
sugerido: `Investimento_ComListaDeTiposNoAssetType_Retorna400`.

**RISCO-2 (baixa, anterior à fase): nome só com `\u200b` é aceito** (201), e o investimento fica sem nome
visível. `main`: igual. *Bom senso.*

**RISCO-3 (baixa, anterior à fase): nome com 61 emojis é recusado** com "Informe um nome com até 120
caracteres.", embora a pessoa conte 61. `main`: também 400. *Bom senso.*

## QA16-B07: OK

40 rodadas por grupo, todo 409 com "Este investimento mudou enquanto você fazia a alteração. Abra-o de novo
e repita.", `[]` e os cinco campos.

| Grupo | 409 | Depois de abrir e repetir |
|---|---|---|
| depósitos x5 | 159 | 201 em todos |
| alterações x4 | 120 | 200 em todos |
| datas contra depósito | 40 | 38 vezes a A da data fora da vigência `["applicationDate"]`, 2 vezes a A9 `["issueDate","maturityDate"]` |
| exclusão contra depósito | 39 | 38 vezes 404 na abertura e na repetição; 1 vez 400 "tem depósitos" |

Nenhum 500; depósitos fora da vigência no banco: **0**. Leitura leiga: quem só registrou um depósito não
"alterou o investimento", mas o que fazer (abrir e repetir) é claro e funciona. Observação (sem
severidade): em 5 depósitos simultâneos no mesmo investimento, cerca de 4 recebem 409 (desenho da RN-06 sob
concorrência, F14).

## QA16-B08: OK

31º pedido: `429`, "Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo.", `[]`,
`Retry-After: 60`. Com o limite esgotado, `POST`, `PUT`, `DELETE`, `PATCH` e `POST` em rota inexistente dão
429 no envelope; `GET`, `HEAD`, `OPTIONS` e `/health` seguem como sem limite. Depois de 60 s o mesmo pedido
volta a dar 400.

## QA16-B09: OK

Com o banco parado, fase e `main` dão 500 em `GET /api/assets`, resumo, `/accumulated` e `POST` válido
(envelope de cinco campos com `fields: []` na fase; quatro campos na `main`), "Ocorreu um erro interno.
Tente novamente mais tarde.", sem host, senha nem tabela. Taxa zero continua 400; `/health` 200. Com o banco
de volta tudo responde sem reiniciar a API. O log da fase traz o detalhe (e o nome do host do banco), sem a
senha. Este é o 500 esperado pelo cenário, não um bug.

## QA16-B10: OK

`varre16.mjs`: 1611 pedidos, 37 mensagens distintas. `!!` apenas em: 500 do B04 e do B06 (BUG-B2 e BUG-B4),
500 do B09, e `/health` fora do envelope no sucesso (spec). Os 500 do BUG-B3 foram feitos por `curl` e
`node:net`, fora do registro.

| Log | `CANARIO16` | `CANARIO-URL` | senha e `Password=` | `fail:` |
|---|---|---|---|---|
| `qaf16b-fase` | 0 | 0 | 0 | 64: EF Core dos 409 (B07), 500 de B04, B05, B06 e B09 |
| `qaf16b-l30` | 0 | 0 | 0 | 0 |
| `qaf16b-imp` | 0 | 0 | 0 | 31: falhas e timeouts provocados no B03 |

## Lista de bugs, por severidade

| # | Severidade | Resumo | Fase ou anterior | Teste sugerido |
|---|---|---|---|---|
| BUG-B2 | alta | 500 com `charset=utf-16` e bytes inválidos | anterior (`main` igual) | `Corpo_ComBytesInvalidosParaOCharsetDeclarado_Retorna400` |
| BUG-B3 | alta | 500 para corpo acima de 30 MB, parado ou `chunked` malformado | anterior (`main` igual) | `Corpo_RecusadoPeloServidor_PreservaOStatus4xxNoEnvelope` |
| BUG-B4 | alta | 500 com `\u0000` em `name` ou `issuer` | anterior (`main` igual) | `Investimento_ComCaractereNuloNoNomeOuEmissor_Retorna400ComOCampo` |
| BUG-B1 | média | importação presa quando o corpo do SGS não termina | anterior (por `git diff`) | `Importacao_QuandoCorpoDoSgsNaoTermina_DesisteERegistraFalha` |
| BUG-B5 | média | `issueDate` ausente gravada como 01/01/0001 | anterior (`main` igual) | `Investimento_SemDataDeEmissao_Retorna400PedindoOCampo` |

Riscos (baixa): RISCO-1 (tipo gravado diferente do enviado), RISCO-2 (nome invisível), RISCO-3 (61 emojis).

Nada ficou como `NÃO EXECUTADO` ou `NÃO CONCLUSIVO`, fora a confirmação do BUG-B1 na `main`, impossível
por configuração.

## Dados criados durante o QA

Investimentos `QA-F16*`, `QA-valor` e semelhantes, depósitos e cotações sintéticas existiram só em
`qaf16b-db` (bancos `qaf16` e `qaf16i`), removido com o contêiner e o volume anônimo dele. Não há ids a
limpar fora disso.

## Limpeza ao fim

- Removidos: `qaf16b-imp`, `qaf16b-main`, `qaf16b-fase`, `qaf16b-db` (com o volume anônimo), rede
  `qaf16b-net`, imagem `qaf16b-fase:latest`; o SGS falso foi encerrado. `qaf16b-l30` saiu no fim do B08, e
  os `qaf16b-sobe` a cada caso do B01. A `alpine:3.21`, usada no teste de alcance do B02, já estava na máquina.
- Contêineres alheios e volumes iguais aos do início; portas 2817x e 55462 livres.
- `git diff` com o mesmo sha256. `git status` difere só por `docs/QA-F16-parteA.md` (Parte A) e, agora,
  por este relatório.
