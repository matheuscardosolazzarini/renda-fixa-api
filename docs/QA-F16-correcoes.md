# QA exploratório da F16: correções do QA

Reexecução dos cenários afetados pelas correções (D-11 a D-15): **QA16-A01, B03, B04, B05 e B06** de
`docs/QA-F16-ROTEIRO.md`, mais os riscos de nome e emissor (RA2, RA8, RB2 e a parte de nomes do A06). O
esperado é o da seção "Correções do QA (22/12/2026)" de `docs/SPEC-F16-EXECUCAO.md`, das linhas A20, A21 e
D9 do inventário e da RN-21. Caixa-preta: `src/` não foi aberto. Nada foi corrigido.

Scripts e saídas brutas:
`C:/Users/matheuss/AppData/Local/Temp/claude/s/325850775458/scratchpad/qaf16r` (`funcs.sh`, `sgs.sh`,
`js/`, `out/`).

## Ambiente

| Item | Valor |
|---|---|
| Data | 22/12/2026, cerca de 05h40 a 06h00 UTC (02h40 a 03h00 em Brasília) |
| Commit | `27eecda31cca360d13ad212a2dd9791ac8b45e4f`, com as correções na árvore, sem commit |
| `git diff HEAD -- src` | `git hash-object`: `1cc4259ba45e955f703966b3d19bd0506a2916f9`, **igual no início e no fim** |
| O mesmo, com os dois arquivos novos de `src/` | sha256 `fd5f4927c3ca7701c1951ca89080d3a71207d63b6b93308120257b2f9d8fae5b`, igual no início e no fim |
| Fase | `docker build` da árvore (`qaf16b-fase:latest`), porta 28171 |
| `main` | `ghcr.io/matheuscardosolazzarini/renda-fixa-api:4a78c19...`, porta 28172 |
| Banco | `postgres:16-alpine` em 55462 |
| SGS | falso, `node`, só em `127.0.0.1:28179`. Nenhum pedido ao Banco Central |
| Cotações | CDI até 21/12/2026 (1749), IPCA até 11/2026 (83) |

Diferenças em relação ao roteiro: o `sgs-falso.mjs` (cópia no scratchpad) ganhou os modos `semcab`, `mudo`,
`mudo404`, `mudo500`, `goteja404`, `goteja500` e `volta`, escolhidos pelo prefixo do caminho. Cada modo rodou
em um contêiner efêmero `qaf16b-imp-<modo>`, sem porta publicada, com banco próprio, em três lotes
paralelos. "Fora do ar" foi um `Sgs:BaseUrl` numa porta sem ninguém (28189).

## Veredito

**Dos seis bugs, cinco estão corrigidos e um está corrigido em parte** (BUG-2). Restam dois caminhos de 500,
ambos de chamada direta à API e **ambos iguais na `main`**. Nenhuma regressão: os pedidos dos B04 e B06 só
diferem da `main` nos casos das correções.

| Cenário | Estado |
|---|---|
| QA16-A01 Jornada guiada pelas mensagens | **OK**, com uma observação |
| QA16-A06 Nomes na mensagem e no log (parte de nomes) | **OK** |
| QA16-B03 SGS com defeito | **OK** |
| QA16-B04 Erros fora do controller | **BUG** (alta, anterior à fase): parâmetro vazio no `Content-Type` dá 500 |
| QA16-B05 Corpo enorme e cortado | **BUG** (alta, anterior à fase): tamanho de pedaço `chunked` grande demais dá 500 |
| QA16-B06 Valores adversários | **OK** |

### Os seis bugs do `QA-F16.md`

| Bug | Situação | Evidência |
|---|---|---|
| BUG-1 500 com UTF-16 inválido | **Corrigido** | 400 com a D3 nas três rotas (`{ }`, 1 byte, surrogado solto, `utf-16le` ímpar, caixa e aspas); `main` dá 500. UTF-16 válido (LE, com BOM) continua 201 ou 200 |
| BUG-2 500 em corpo grande, parado ou `chunked` ruim | **Corrigido em parte** | 413 com a D9, 408 com a D7 e 400 com a D3, no envelope. Falta um caso de `chunked` malformado (NOVO-1) |
| BUG-3 500 com `\u0000` | **Corrigido** | 400 A20 ou A21 com o campo, no `POST` e no `PUT`; `main` dá 500 |
| BUG-4 importação presa | **Corrigido** | todos os modos que não terminam o corpo ou o cabeçalho desistem em 120 s por série e registram a falha |
| BUG-5 emissão ausente gravada | **Corrigido** | 400 "Informe a data de emissão." `["issueDate"]`; nenhuma linha com ano 0001 por campo ausente |
| BUG-6 lista em `assetType` | **Corrigido** | lista, lista repetida e número em texto dão A10 ou A11; número JSON dá a D2 |

### Riscos de nome

| Risco | Situação |
|---|---|
| RA2 (U+202E) | **Corrigido na entrada** (400 A20 ou A21). Nome já gravado continua saindo invertido na mensagem, como a D-14 prevê |
| RA8 (quebra de linha) | **Corrigido na entrada**. Mesma ressalva para o dado antigo |
| RB2 (nome invisível) | **Corrigido** para a lista da D-14. Ver RC-2 |

## Achados novos

### NOVO-1 (alta, anterior à fase): 500 com tamanho de pedaço `chunked` acima de `int`

Resto do BUG-2: a D-15 e o passo 5 pedem 400 para corpo malformado.

```bash
node -e 'const s=require("net").connect(28171,"127.0.0.1",()=>s.write("POST /api/assets HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nConnection: close\r\nTransfer-Encoding: chunked\r\n\r\n80000000\r\n{}\r\n0\r\n\r\n"));s.on("data",d=>process.stdout.write(d))'
```

**Obtido.** `500 {"statusCode":500,"success":false,"message":"Ocorreu um erro interno. Tente novamente mais
tarde.","data":null,"fields":[]}`; no log, `fail:` com `System.IO.IOException: Bad chunk size data.` e
`System.OverflowException` por dentro (não é `BadHttpRequestException`).
Vale para `80000000`, `FFFFFFFF`, `100000000`, `7FFFFFFFF` e `FFFFFFFFFF`, em `POST /api/assets`,
`POST /api/positions` e `PUT /api/assets/{id}`. `7FFFFFFF` dá 408 e `ZZ` ou `-1` dão 400, como esperado.
**Esperado.** 400 com a D3 e `[]` (ou 413 com a D9). *Fonte: D-15, regra do 500.*
**`main`:** 500 igual.
**Teste sugerido.** `Corpo_ChunkedComTamanhoQueEstouraInteiro_Retorna400NoEnvelope`.

### NOVO-2 (alta, anterior à fase): 500 com parâmetro vazio no fim do `Content-Type`

Não é um dos seis; apareceu ao explorar em volta do BUG-1.

```bash
curl -i http://127.0.0.1:28171/api/assets -H 'Content-Type: application/json; charset=' -d '{}'
```

**Obtido.** `500` com o envelope genérico; no log, `fail:` com `System.ArgumentOutOfRangeException ...
(Parameter 'index')` em `ReadOnlyMediaTypeHeaderValue.MediaTypeParameterParser`. Vale para `charset=`,
`CHARSET=`, `charset= `, `x=` e `boundary=`, com `application/json` ou `text/json`, nas três rotas de escrita.
`charset=""` e `text/plain; charset=` dão 415; `charset` (sem `=`) e `charset=;` são ignorados.
**Esperado.** 415 com a D6 (ou 400 com a D3). *Fonte: regra do 500; RN-21.*
**`main`:** 500 igual.
**Teste sugerido.** `ContentType_ComParametroVazio_Retorna4xxNoEnvelope`.

Os 19 `fail:` do log da fase são só destes dois achados (11 do NOVO-2 e 8 do NOVO-1).

## Riscos (severidade baixa)

**RC-1: campo ausente não é citado quando outro tem tipo errado.** `PUT /api/assets/{id}` com
`{"name":null,"issuer":"QA","rate":"x","issueDate":"2025-01-02","maturityDate":"2030-01-02"}` dá 400 "Confira a
taxa: o valor enviado não é válido." `["rate"]`, sem o nome. A RN-21 diz que todo campo ausente entra em
`fields`. A pessoa descobre o nome no pedido seguinte. Parente do já conhecido "só o primeiro tipo errado é
apontado" (O-2). `main`: mesma leitura do corpo, um erro de tipo por vez.

**RC-2: alguns nomes sem nada visível ainda são aceitos.** `name` igual a `\u17b5` (ou `\u17b4`), `\u2065`,
`\udb40\udc00` (U+E0000) ou U+E0080 dá 201. Nenhum está na lista de invisíveis da D-14, então o código segue a
spec. `main`: também 201. Só por chamada direta, de propósito.

## Observações (sem severidade)

- **Nome vazio junto de campos ausentes.** `POST /api/assets` com `{"name":""}` cita os outros seis campos, e
  não o nome; a A1 só aparece no pedido seguinte. O campo não está ausente, e a jornada termina.
- **Data escrita como `0001-01-01`** em `issueDate` continua dando 201, como na `main`. O BUG-5 era o campo
  ausente.
- **Quebra de linha ou tabulação na ponta do nome** (`"QA\n"`) agora dá A20 (antes 201), como a D-14 manda.
- **61 emojis** (RB3) continua recusado com "até 120 caracteres". Fora das correções.
- **Dois campos com caractere recusado** são apontados um por vez (nome, depois emissor), como as outras regras
  do domínio.

## QA16-A01: OK

- `{}`: `POST /api/assets` cita os sete campos, na ordem dos rótulos; `PUT` cita os cinco (com depósito e em id
  inexistente); `POST /api/positions` cita os três.
- Corrigindo só o que `fields` aponta, a partir de `{}` e com valores ruins (nome com espaços, emissor de 121
  letras, "Poupanca", "Selic", taxa 0, vencimento igual à emissão): sete recusas, cada campo uma vez, e 201.
- Tetos: 500, 100, 100 e 10,123456 aceitos; os valores acima recusados. Depósito nas pontas da vigência: 201.
- Campo ausente, `null`, vazio e tipo errado combinados: status, texto e `fields` coerentes. `rate` ausente ou
  `null` dá "Informe a taxa."; `""` dá "Confira a taxa".
- `PUT` incompleto em investimento com depósito e em id inexistente: 400, antes do 404 (D-12). Completo em id
  inexistente: 404 A18. `PUT /api/assets/abc` com `{}` cita os cinco campos e o código.
- Depois de todos os `PUT` incompletos o investimento continuou igual.
- Edição com depósito: A9 nas mudanças de data; nome e taxa dão 200. Exclusão: A12, 204 e A18, como antes.
- Nenhum `fail:` durante a jornada.

## Nomes e emissor (A06, RA2, RA8, RB2): OK

- **Recusados:** U+0000 a U+001F, U+007F, U+0080, U+0085, U+009F, U+2028, U+2029, U+061C, U+200E, U+200F,
  U+202A a U+202E e U+2066 a U+2069, no `name` e no `issuer`, no `POST` e no `PUT`, no meio do texto: texto
  A20 ou A21 e `fields` exatos em todos. No começo e no fim do nome, idem.
- **Só invisíveis:** A1 e A2 (`\u200b`, `\u200d`, `\ufe0f`, `\ufe00`, U+E0100, U+180B a U+180F, U+034F, U+115F,
  U+1160, U+3164, U+FFA0, U+2800, U+00AD, U+2060, U+FEFF, U+1BCA0, U+1D173, etiquetas, espaços Unicode).
  `\u0000` sozinho ou com `\u200b` dá A20 ou A21.
- **Aceitos e gravados como enviados:** vizinhos dos intervalos (U+061B, U+061D, U+200B a U+200D, U+2010,
  U+2027, U+202F, U+2065, U+206A e outros), família, bandeiras (inclusive de etiquetas), tom de pele, coração
  com seletor, arco-íris, keycap, acento combinado, árabe, hebraico, japonês, híndi, persa, cirílico, HTML e
  aspas, 120 letras e 60 emojis.
- **Tamanho:** 121, 61 emojis e 121 com caractere recusado dão A1 ou A2 (a ordem da D-14).
- `nomes16.mjs`: quebra de linha, cor de terminal, texto invertido e tabulação **RECUSADOS** com A20; os demais
  `ok`, iguais caractere por caractere na mensagem. `CANARIO16` 0 e `fail:` 0 no log.
- **Dado antigo, gravado por SQL** (quebra de linha, U+202E, `\r\n` e U+2066 no emissor, só `\u200b`,
  tabulação e U+0001): lista, leitura, projeções, resumo e depósito novo dão 2xx. Com lacuna de CDI, a
  mensagem cita o nome como está gravado. `PUT` reenviando o nome dá A20; corrigindo só o nome, A21;
  corrigindo os dois, 200. `DELETE` com depósito dá a A12.

## QA16-B03: OK

| Modo | Resultado |
|---|---|
| normal (`qaf16b-imp`) | 1749 de CDI e 83 de IPCA, md5 igual ao da semente (`21c294e6...`, `a60e92ed...`) |
| `500`, `html`, `cortado`, fora do ar | 4 tentativas por série, falha em 8 a 25 s, 0 linhas |
| `forma` | 1 tentativa por série, falha registrada, 0 linhas |
| `ipca500` | CDI inteiro (md5 igual), IPCA vazio, falha registrada |
| `lento1` | a primeira tentativa estoura em 30 s, a segunda grava tudo (67 s no total) |
| `desvio` | segue o 302 e grava tudo |
| `lento`, `gotejando`, `mudo`, `mudo404`, `mudo500`, `goteja404`, `goteja500`, `semcab` | 4 tentativas por série, `TimeoutRejectedException` de `00:02:00` aos 120 s de cada série (240 s no total), "Importação de cotações terminou com falha", 0 linhas |
| `volta` (duas tentativas gotejando, a terceira normal) | recupera dentro da mesma série e grava tudo (146 s) |

- A segunda série é pedida depois que a primeira falha.
- Durante o `gotejando`: `/health` 200, `/api/assets` 200, cadastro 201 e `/accumulated` 400, sem espera
  perceptível. No `mudo`, `/accumulated` de CDI e de IPCA dá a C12.
- `CANARIO-URL` 0 nos logs da API; nenhum pedido no SGS falso levou `Authorization` ou `token`.
- **Volta no ciclo seguinte:** não dá para provar por caixa-preta (6 horas, sem configuração). O que se provou
  é a falha registrada depois das tentativas, a segunda série pedida e a API atendendo. O segundo ciclo é o
  teste automatizado 23 da spec, que este QA não executou.

## QA16-B04: BUG (NOVO-2)

48 casos do roteiro, **1 diferente da `main`**: `charset=utf-16` com corpo ímpar, agora 400 com a D3 (a `main`
dá 500). O resto igual em status, `Content-Type` e `Allow`.

Charsets nas três rotas de escrita: `utf-8`, `utf-16` e `utf-16le` válidos gravam; inválidos dão 400 com a D3
ou a D2; `utf-16be`, `utf-32`, `utf-7`, `us-ascii` e desconhecido dão 415 com a D6, como na `main`. UTF-16 BE
com BOM declarado `utf-16` dá 400, também como na `main`. O único 500 é o do NOVO-2.

## QA16-B05: BUG (NOVO-1)

| Pedido | Fase | `main` |
|---|---|---|
| 29.000.000 bytes, três `Expect` | 400 A1 `["name"]` | 400 |
| 30.000.000 bytes | 400 A1; em `chunked`, 413 (o enquadramento conta no limite) | 400; em `chunked`, 500 |
| 30.000.001 e 31.000.000 bytes | 413 "Os dados enviados são grandes demais." `[]`, também no `PUT` e no depósito | 500 |
| `Content-Length: 31000000` sem corpo | 413 | 500 |
| corpo parado, ausente, gotejando 1 B/s, `chunked` parado | 408 "Não foi possível concluir o pedido." `[]`, em cerca de 6 s | 500 |
| `chunked` com `ZZ`, `-1`, sem terminador | 400 D3 `[]` | 500 |
| `chunked` com tamanho acima de `int` | **500** (NOVO-1) | 500 |
| cliente fecha no meio do corpo | sem resposta; log em `info` "Corpo do pedido recusado com 400." | `fail:` |

31 MB em rota inexistente dá 404, com `text/plain` 415 e com `PATCH` 405, no envelope. Erro de quem chama vai
ao log em `info`; o único `fail:` de corpo é o do NOVO-1. `CANARIO16` 0 vezes no log.

## QA16-B06: OK

81 casos, **6 diferentes da `main`**, todos das correções: `\u0000` no nome (500 para 400), `\u200b` no nome,
`assetType` `"1"` e `"Cdb,Lci"`, `indexType` `"2"` (201 para 400) e depósito `{}` (404 para 400). Os outros 75
têm o mesmo status, e nenhum 500.

Enum, além do roteiro: nomes em qualquer caixa e com espaço, tabulação, quebra de linha ou NBSP em volta
continuam 201; `"Cdb, Lci"`, `"Cdb,"`, `"+1"`, `"-0"`, `" 1 "`, `"01"`, `"99"`, `"Lci\u0000"` dão A10 ou A11;
número, booleano, lista e objeto em JSON dão a D2 com o campo; `null` dá "Informe". A rota `{indexType}` não
mudou. Os schemas `CreateAssetRequest`, `UpdateAssetRequest` e `CreatePositionRequest` do `swagger.json` são
iguais aos da `main`.

## Não executado

- O segundo ciclo da importação (ver B03).
- Cenários fora do pedido (A00, A02 a A05, A07, A08, B00 a B02, B07 a B10).

## Dados criados durante o QA

Investimentos `QA-*`, depósitos e cotações sintéticas existiram só em `qaf16b-db`, removido com o contêiner e
o volume anônimo dele. Não há ids a limpar.

## Limpeza ao fim

- Removidos: `qaf16b-fase`, `qaf16b-main`, `qaf16b-imp`, `qaf16b-imp-<modo>`, `qaf16b-db` (com o volume), rede
  `qaf16b-net` e imagem `qaf16b-fase:latest`. O SGS falso foi encerrado; portas 2817x, 28189 e 55462 livres.
- `fixedincome-api`, `fixedincome-db` e `freellmapi-freellmapi-1` iguais ao início. Os `f16v2-*` são do
  verificador e não foram tocados.
- Volumes: a única diferença para o início é um volume anônimo que sumiu e outro que surgiu, o do `f16v2-db`.
- No repositório, só este arquivo foi criado.

## Triagem do coordenador (22/12/2026)

Os dois achados novos se reproduziram no Kestrel, com a requisição registrada.

- **NOVO-1: corrigido.** É o resto do BUG-2 ("malformado dá 400"). O middleware passou a tratar também a
  `IOException` com `OverflowException` por dentro, com teste no Kestrel real visto falhando antes.
- **NOVO-2: corrigido depois, por decisão do Matheus em 22/12/2026.** Severidade alta, anterior à fase. Agora dá
  415 com a D6 (D-16 da spec).
- **RC-1: limite aceito.** O leitor de JSON para no primeiro valor de tipo errado, como na O-2 da validação. Está
  escrito na D-12.
- **RC-2: corrigido.** A lista de invisíveis da D-14 estava incompleta e passou a seguir a propriedade Unicode
  Default_Ignorable_Code_Point.

Esta reexecução rodou antes dessas três correções. O que mudou depois foi conferido na revalidação e,
no caso do NOVO-2, na última rodada (`docs/VALIDACAO-F16.md`).
