# Contrato da API

Para quem consome a API ou quer saber de onde vem cada valor: rotas, regras de cálculo, erros e
exemplos de resposta. A fonte das regras é a [especificação](ESPECIFICACAO.md), que as numera de RN-01
a RN-26; os números citados aqui são os dela. Para subir a API, veja [EXECUCAO.md](EXECUCAO.md).

As rotas da carteira pedem um token de acesso, e cada conta vê só a própria carteira: veja
[Autenticação](#autenticação).

**Índice**

- [Rotas](#rotas)
- [Autenticação](#autenticação)
- [Regras de negócio](#regras-de-negócio)
- [Erros](#erros)
- [Indexadores e cotações](#indexadores-e-cotações)
  - [Dias úteis](#dias-úteis)
  - [Pós-fixado em CDI](#pós-fixado-em-cdi)
  - [IPCA+](#ipca)
  - [IOF e IR](#iof-e-ir)
  - [Arredondamento](#arredondamento)
  - [Consulta de cotações](#consulta-de-cotações)
  - [Variação acumulada de um indexador](#variação-acumulada-de-um-indexador)
  - [Variação mensal de um indexador](#variação-mensal-de-um-indexador)
- [Projeções](#projeções)
  - [Projeção de uma posição](#projeção-de-uma-posição)
  - [Resumo da carteira](#resumo-da-carteira)
  - [Projeção por título](#projeção-por-título)
  - [Ganho líquido, próxima faixa de IR e fim do IOF](#ganho-líquido-próxima-faixa-de-ir-e-fim-do-iof)
  - [Totais por título no resumo](#totais-por-título-no-resumo)
  - [Projeção com data futura](#projeção-com-data-futura)
- [Decisões de implementação](#decisões-de-implementação)

## Rotas

São 13 operações em 9 rotas, todas documentadas no Swagger.

| Operação | Acesso | O que faz |
|---|---|---|
| `POST /api/assets` | token | cadastra um título |
| `GET /api/assets` | token | lista os títulos |
| `GET /api/assets/{id}` | token | consulta um título |
| `PUT /api/assets/{id}` | token | altera um título |
| `DELETE /api/assets/{id}` | token | exclui um título sem aportes |
| `GET /api/assets/{id}/projection` | token | [projeção por título](#projeção-por-título) |
| `POST /api/positions` | token | registra um aporte |
| `GET /api/positions` | token | lista os aportes |
| `GET /api/positions/{id}/projection` | token | [projeção de um aporte](#projeção-de-uma-posição) |
| `GET /api/portfolio/summary` | token | [resumo da carteira](#resumo-da-carteira) |
| `GET /api/indexes/{indexType}` | pública | [cotações de CDI ou IPCA](#consulta-de-cotações) |
| `GET /api/indexes/{indexType}/accumulated` | pública | [variação acumulada](#variação-acumulada-de-um-indexador) |
| `GET /api/indexes/{indexType}/monthly` | pública | [variação mensal](#variação-mensal-de-um-indexador) |

`GET /health` é um health check de liveness, à parte dessa contagem, e é público. Aceita também `HEAD`.
Responde 200 com o texto `Healthy` enquanto o processo está de pé e não consulta o banco: o 200 ali não
garante conexão com o PostgreSQL. Quem prova a conexão é `GET /api/assets`, com um token.

Uma ausência é deliberada:

**Sem remoção de aporte.** Registro de aporte é histórico financeiro, e histórico se
corrige por estorno, não por exclusão. Um endpoint de estorno seria a evolução natural;
um `DELETE` não é.

## Autenticação

A API não tem cadastro nem login. Quem faz isso é o
[renda-fixa-auth](https://github.com/matheuscardosolazzarini/renda-fixa-auth/blob/main/docs/API.md), que
emite o token de acesso. Nas rotas marcadas como "token" em [Rotas](#rotas), ele vai no cabeçalho:

```
Authorization: Bearer <token>
```

Para obter um no ambiente local, veja [Entrar e obter o token](EXECUCAO.md#entrar-e-obter-o-token). No
Swagger, o botão "Authorize" recebe o token sem a palavra `Bearer`. Os exemplos deste documento mostram a
linha da requisição e omitem o cabeçalho.

### Token aceito (RN-23)

Um token vale quando todas estas condições são verdadeiras:

- o cabeçalho dele traz `alg` igual a `ES256`, `typ` igual a `at+jwt` e um `kid` publicado pelo
  `renda-fixa-auth`;
- a assinatura confere com a chave desse `kid`;
- `iss` e `aud` são os configurados (`rende-auth` e `rende-api` por padrão), e `exp` existe e não passou,
  sem tolerância de relógio;
- `sub` aparece uma vez só e é um GUID com hífens, diferente do vazio. Ele é o id da conta.

A API confere o token sozinha, com a chave pública, sem consultar o `renda-fixa-auth` a cada pedido. Um
token vale até vencer, no máximo 15 minutos, mesmo depois de a pessoa sair.

| Situação | Status | `message` | Cabeçalho |
|---|---|---|---|
| Sem token, ou com um token que não vale | 401 | Entre na sua conta para continuar. | `WWW-Authenticate: Bearer` |
| A API não consegue saber se o token vale | 503 | Não conseguimos confirmar o seu acesso agora. Espere um pouco e tente de novo. | `Retry-After: 5` |

Nos dois casos, `fields` vem vazia. O motivo da recusa não sai na resposta, e o token não vai para o log.

O 503 aparece quando a API não tem nenhuma chave, ou quando o `kid` do token não está no cache e a última
busca das chaves falhou. Ele não diz que o token é ruim: quem consome a API não deve encerrar a sessão, e
sim esperar e repetir.

### Chaves públicas (RN-24)

As chaves que conferem a assinatura vêm do JWKS do `renda-fixa-auth` (`Auth:JwksUrl`) e ficam em cache.

- O cache vale 5 minutos. Vencido, a API busca de novo antes de aceitar um token. Se a busca falha, as
  chaves em cache continuam valendo até a primeira busca que der certo.
- Um `kid` que não está no cache provoca uma busca na hora. Entre o fim de uma busca e o começo da seguinte
  passam pelo menos 5 segundos.
- Cada busca tem prazo de 3 segundos e resposta de no máximo 64 KB, e não segue redirecionamento.
- Uma busca que deu certo substitui todas as chaves: a chave que saiu do JWKS deixa de valer.

A API sobe com o `renda-fixa-auth` fora do ar. Até ele responder, as rotas públicas funcionam, um pedido sem
token recebe 401 e um pedido com um token emitido por ele recebe 503. Não é preciso reiniciar a API quando ele
volta.

### Rotas públicas e acesso negado por padrão (RN-25)

Toda rota pede token, a não ser que esteja anotada como pública no código. As públicas são `/health` (`GET`
e `HEAD`) e as três de `/api/indexes`, que só têm dado de mercado. Elas ignoram um token enviado, mesmo que
não valha. O Swagger também é público, e só existe em `Development`.

- Uma rota que não existe, ou um método que a rota não aceita, responde 401 para quem não mandou um token
  válido e 404 ou 405 para quem mandou. Fora de `Development`, `/swagger` se comporta assim.
- As respostas das rotas que pedem token, inclusive os erros, levam `Cache-Control: no-store`. Não levam o
  400 de [`Host` recusado](EXECUCAO.md#hosts-permitidos) nem o que o servidor web recusa antes de a API ver o
  pedido, como o 414 (URL grande demais) e o 431 (cabeçalhos grandes demais).
- O limite de pedidos é conferido antes do token e conta por IP, então um 429 pode sair para quem não
  mandou token.

### Carteira por conta (RN-26)

Todo investimento tem um dono, a conta que o cadastrou, e o aporte é do dono do investimento. O dono vem
sempre do token, não muda e não aparece em nenhuma resposta. Um `ownerId` enviado no corpo ou na URL é
ignorado.

Uma conta só lê, altera, exclui, projeta e soma o que é dela, e só registra aporte em investimento dela. O id
de um investimento ou aporte de outra conta responde exatamente como um id que não existe: o mesmo 404, com o
mesmo texto e os mesmos `fields`. As listas, o resumo e o teto de aportes (RN-22) contam só o que é da conta.

## Regras de negócio

O domínio implementa as regras de cálculo abaixo, todas cobertas por teste.
A lista completa e numerada está na [especificação](ESPECIFICACAO.md#regras-de-negócio).

**Rentabilidade pré-fixada** — capitalização composta sobre dias úteis, base 252, entre a data de aporte
e a data de referência. Os prazos de IR e de IOF continuam em dias corridos. Os indexadores pós-fixados
e o IPCA+ têm regras próprias, descritas em [Indexadores e cotações](#indexadores-e-cotações).

**Limite de vencimento** — data de referência posterior ao vencimento é truncada para a
data de vencimento.

**Tabela regressiva de IR** — alíquota conforme o prazo decorrido: 22,5% até 180 dias,
20% até 360, 17,5% até 720 e 15% acima disso. O imposto incide exclusivamente sobre o
rendimento, nunca sobre o principal.

**Isenção** — LCI e LCA não sofrem incidência de IR para pessoa física, independentemente
do prazo.

**IOF regressivo** — incide sobre o rendimento de resgates com menos de 30 dias, antes do
IR. LCA é isenta de IOF. Detalhes em [IOF e IR](#iof-e-ir).

**Vigência do aporte** — aporte com data anterior à emissão ou posterior ao vencimento do
título é rejeitado.

**Coerência do consolidado (RN-07)** — os totais da carteira somam os valores já arredondados de
cada projeção individual, em vez de arredondar a soma dos valores brutos. A diferença é de
centavos, mas o total precisa fechar exatamente com a lista que o usuário vê; um
consolidado que não bate com as parcelas é lido como erro do sistema.

**Alteração de título com aportes** — um título que já possui aportes não pode ter as datas
de emissão ou vencimento alteradas. Permitir isso tornaria retroativamente inválido um
aporte que era válido no momento do registro. Nome, emissor e taxa seguem alteráveis.

**Teto da taxa (RN-19)** — o limite inclusivo é 100 para `PreFixed`, 100 para `Ipca` e 500 para
`Cdi`. Cadastro ou alteração acima do teto devolve 400. Títulos antigos acima do limite continuam
legíveis em consultas e projeções; para alterá-los, a nova taxa precisa ficar dentro do teto,
mesmo quando a requisição repete a taxa antiga.

**Estouro numérico** — projeção por aporte ou por título, resumo da carteira e acumulado de
indexador devolvem 400 com a mensagem de domínio quando o cálculo excede a faixa numérica.

**Conflito de concorrência (409, RN-06)** — a API recusa a operação concorrente quando uma
alteração de datas disputa com um aporte no mesmo título. Também pode ocorrer em dois aportes
simultâneos no mesmo título, numa alteração simultânea a um aporte, em dois `PUT` simultâneos
ou num `PUT` simultâneo a um `DELETE`. O front deve tratar o 409 repetindo a operação ou
bloqueando o duplo clique.

## Erros

Toda resposta usa o mesmo envelope: `statusCode`, `success`, `message`, `data` e `fields`. Em
sucesso, `message` é `null` e `fields` é `[]`. Num erro de regra, `message` é o texto para a
pessoa, e `fields` traz os campos do pedido que causaram o erro. Exemplo da RN-06 (alterar as
datas de um título com aportes):

```json
{
  "statusCode": 400,
  "success": false,
  "message": "Este investimento tem depósitos, então a emissão e o vencimento não podem mudar.",
  "data": null,
  "fields": ["issueDate", "maturityDate"]
}
```

- `message` pode ser mostrada como está a uma pessoa leiga: em português, com datas em
  `dd/mm/aaaa` e sem nome de campo técnico, GUID ou chave de configuração. O detalhe técnico (id,
  data em ISO, chave de configuração) não sai na resposta: vai para o log da API.
- `fields` traz os nomes que os campos têm no JSON (`rate`, `issueDate`). É uma lista porque um
  erro pode valer para mais de um campo. Quem exibe o erro decide onde mostrá-lo pelo `fields`,
  nunca pelo texto da `message`, que pode mudar.
- A lista vem vazia, nunca `null`, em sucesso e em erro sem campo, como 401, o 404 de um recurso
  pedido pela rota, 409, 429, 503 e corpo ausente ou malformado. O 404 do `POST /api/positions` para um
  investimento que não existe traz `["assetId"]`.
- Nas rotas que pedem token, a falta de um token válido dá 401 com `WWW-Authenticate: Bearer` e a mensagem
  "Entre na sua conta para continuar.". Quando a API não consegue conferir o token, a resposta é 503 com
  `Retry-After: 5` e a mensagem "Não conseguimos confirmar o seu acesso agora. Espere um pouco e tente de
  novo.". Veja [Autenticação](#autenticação).
- Um investimento ou aporte de outra conta dá o mesmo 404 de um id que não existe (RN-26).
- O 415 quer dizer que o corpo não foi enviado como `application/json`. Essa dica saiu da
  mensagem, que só diz que o formato não foi reconhecido: envie o cabeçalho `Content-Type` como
  `application/json`. Um cabeçalho malformado, como
  `application/json; charset=`, também dá 415.
- Campo obrigatório que falta ou vem `null` no `POST` ou no `PUT` dá 400, e a resposta cita todos os
  que faltam: `{}` traz todos os campos do pedido em `fields`. Essa checagem vem antes da busca do
  investimento.
- `assetType` e `indexType` aceitam no corpo um nome por vez, em maiúsculas ou minúsculas. Lista
  (`"Lci,Lca"`) ou número dá 400.
- `name` e `issuer` recusam caractere de controle, quebra de linha e caractere que muda a direção do
  texto. Emojis são aceitos, e investimentos já gravados continuam legíveis.
- Corpo acima de 16 KB (16.384 bytes) dá 413, corpo que para de chegar dá 408, e corpo malformado
  ou com bytes que não batem com o charset declarado dá 400. O envelope é o mesmo. Em
  `Transfer-Encoding: chunked`, a marcação dos pedaços também conta, então o corpo útil aceito é menor
  que 16 KB, e bem menor se os pedaços forem muito pequenos. Nas rotas que pedem token, sem um token válido
  a resposta é 401, e o corpo não é lido.
- Acima do limite de escritas (`POST`, `PUT`, `PATCH` e `DELETE`; hoje não há rota `PATCH`), a resposta
  é 429 com `Retry-After` e a mensagem "Foram muitas alterações em pouco tempo. Espere um minuto e tente
  de novo.". O padrão é de 30 por minuto por IP. O valor é configurável: veja
  [Limite de escritas](EXECUCAO.md#limite-de-escritas).
- Acima do limite de leituras, a resposta é 429 com a mensagem "Foram muitas consultas em pouco tempo.
  Espere um minuto e tente de novo.". `Retry-After` vem quando o limite por minuto o informa. O padrão
  é de 1200 leituras por minuto por IP, e 8 leituras ao mesmo tempo, com fila de 128. `/health` não tem
  limite. Veja [Limite de leituras](EXECUCAO.md#limite-de-leituras).
- Cadastro de depósito com a carteira no teto de 1.000 depósitos dá 400 com a mensagem "Sua carteira
  chegou ao limite de 1.000 depósitos e não aceita novos.", sem campo em `fields`. O teto é de cada conta
  (RN-22): os depósitos de uma não contam para o de outra. Ele é configurável por `Portfolio:MaxPositions`,
  veja [Configuração](EXECUCAO.md#configuração).
- Requisição com um `Host` fora de `AllowedHosts` dá 400 sem corpo. O motivo vai para o log da API. Veja
  [Hosts permitidos](EXECUCAO.md#hosts-permitidos).

## Indexadores e cotações

As cotações vêm da API SGS do Banco Central: a série 12 (CDI, em % ao dia) e a série 433
(IPCA, em % no mês). Um job em segundo plano importa as duas séries ao iniciar a API e depois
a cada 6 horas. As séries publicam no máximo uma vez por dia, então a repetição existe para
recuperar falhas temporárias do provedor sem intervenção manual.

Cada consulta tem 30 s por tentativa e 120 s no total, contando a leitura do corpo. Se o tempo acaba, a
falha vai para o log, e o ciclo seguinte tenta de novo sem reiniciar a API. Desligar a API
no meio da importação cancela a consulta, sem registrar falha. A busca nova e cada período preenchido são
gravados à parte, cada um inteiro.

A resposta do SGS é lida até 1 MB (1.048.576 bytes); acima disso a consulta falha e a falha vai para o log.
Se a série tiver dias faltando, a importação pede só o que falta. Com mais de cinco lacunas, faz um pedido só,
do primeiro ao último dia que falta. Cotação já gravada nunca é alterada.

A cotação precisa estar na faixa plausível: CDI de 0% a 5% ao dia, e IPCA de -10% a 100% no mês. Uma cotação fora
dela recusa a consulta inteira, e nada dessa consulta é gravado. A falha vai para o log, e a série fica parada
enquanto o SGS mantiver o valor.

Para desligar a importação ou trocar o endereço do SGS, veja [Configuração](EXECUCAO.md#configuração).
Sem cotações importadas, a projeção de CDI e de IPCA+ falha; a de PreFixed não depende delas.

### Dias úteis

Dia útil é de segunda a sexta, exceto feriados nacionais da ANBIMA, cadastrados de 2020 a
2050. A base é de 252 dias úteis por ano. Na contagem entre duas datas, a inicial entra e a
final fica de fora: aplicação numa sexta com referência na segunda seguinte conta um dia
útil. Uma data fora do calendário cadastrado gera erro, nunca uma suposição.

### Pós-fixado em CDI

`Rate` é o percentual do CDI: 100 significa 100% do CDI. Para cada dia útil do período, o
fator diário é `1 + CDI do dia × Rate / 100`, com o CDI em fração (série 12 dividida por 100).

As casas decimais seguem a metodologia de DI da B3. A taxa diária tem 8 casas, sem
arredondamento. O acumulado é truncado em 16 casas a cada dia, e o fator final é arredondado
em 8 casas antes de multiplicar pelo principal.

Se faltar cotação de um dia útil anterior à última cotação importada, a projeção não é
calculada, e a resposta informa a primeira data sem cotação. Dias depois da última cotação
seguem [Projeção com data futura](#projeção-com-data-futura).

### IPCA+

O valor bruto é `principal × fator IPCA × (1 + Rate / 100) ^ (DU / 252)`, em que `Rate` é a
taxa real anual e DU é o número de dias úteis do período.

O fator IPCA é o produto de `(1 + IPCA do mês / 100)` de cada mês civil do período. Um mês
inteiro entra com a variação completa. Um mês parcial entra elevado à fração de dias úteis
do período sobre o total de dias úteis do mês civil.

Um mês já encerrado cujo IPCA ainda não foi divulgado usa a última variação publicada. Nesse caso a
projeção sai com `isEstimated: true`. O mês de hoje e os seguintes usam a média geométrica dos 12
meses que terminam no último publicado e saem com `isProjected: true` (ver
[Projeção com data futura](#projeção-com-data-futura)). Quando o IPCA oficial é importado, as
projeções passam a usá-lo, sem nenhuma alteração no cadastro.

**Simplificações do IPCA.** A convenção de mercado usa a data de aniversário do título e
defasagem de um mês no índice, como fazem CDB e NTN-B. Aqui o período é o mês civil, sem
defasagem, então a projeção pode diferir da que o banco informa. Além disso, o fator é o
produto das variações mensais publicadas com duas casas decimais. A B3 usa a razão entre
números-índice, e o resultado difere um pouco dessa razão.

### IOF e IR

O IOF regressivo incide sobre o rendimento de resgates com 1 a 29 dias corridos, pela tabela
do anexo do Decreto 6.306/2007. A partir de 30 dias, a alíquota é zero. O IOF é apurado antes
do IR, e o IR incide sobre o rendimento menos o IOF.

LCA é isenta de IOF (Decreto 6.306/2007, art. 32, § 2º, V). LCI, CDB e Tesouro Direto pagam
IOF normalmente.

Quando o rendimento é menor ou igual a zero, IOF e IR são zero. A alíquota continua a ser a
da tabela para o prazo, e apenas o valor é zerado.

### Arredondamento

Cada projeção arredonda nesta ordem: valor bruto, IOF e IR, com o rendimento sendo a
diferença entre o bruto arredondado e o investido. O líquido é a subtração dos valores já
arredondados, o que faz cada projeção fechar exatamente: `bruto − IOF − IR = líquido`.

### Consulta de cotações

As cotações são consultadas por indexador e período, com `from` e `to` obrigatórios no
formato `yyyy-MM-dd`. O período é fechado nos dois lados.

```
GET /api/indexes/Cdi?from=2026-09-14&to=2026-09-15
```

Resposta, com status 200:

```json
{
  "statusCode": 200,
  "success": true,
  "message": null,
  "data": [
    { "indexType": "Cdi", "referenceDate": "2026-09-14", "value": 0.051660 },
    { "indexType": "Cdi", "referenceDate": "2026-09-15", "value": 0.051660 }
  ],
  "fields": []
}
```

Para IPCA, a data de referência é sempre o dia 1 do mês. Por isso o filtro compara com o
dia 1: `from=2026-01-15` não inclui janeiro. Um período sem cotações devolve 200 com a lista
vazia. Data inicial posterior à final, PreFixed e indexador inexistente devolvem 400. O indexador
vai pelo nome, sem diferenciar maiúsculas; o número do enum (`/api/indexes/1`) também devolve 400.

### Variação acumulada de um indexador

`GET /api/indexes/{indexType}/accumulated?from=&to=` devolve a variação acumulada de CDI ou de
IPCA no período, em `accumulatedPercentage`, com até 6 casas. Usa só cotações publicadas, sem a
estimativa nem a projeção. No CDI, `to` fica de fora, como no intervalo de dias úteis, então
`to` precisa ser posterior a `from`: `from` igual a `to` responde 400 de período vazio. No IPCA,
entram os meses de competência do mês de `from` ao mês de `to`, inclusive, sem pro rata: o mês
de `from` entra inteiro mesmo com `from` no meio dele, e `from` igual a `to` devolve a variação
desse mês.

```
GET /api/indexes/Cdi/accumulated?from=2026-09-01&to=2026-10-01
```

```json
{
  "statusCode": 200,
  "success": true,
  "message": null,
  "data": {
    "indexType": "Cdi",
    "from": "2026-09-01",
    "to": "2026-10-01",
    "effectiveTo": "2026-10-01",
    "accumulatedPercentage": 1.081673
  },
  "fields": []
}
```

`effectiveTo` é a data efetivamente usada. Quando `to` passa da última cotação publicada, o
período termina nela e a resposta não é erro: no CDI, `effectiveTo` é o dia útil seguinte à última
cotação; no IPCA, é o último dia do último mês publicado. Sem esse corte, `effectiveTo` é igual a
`to`. `from` posterior a `to`, ou um período sem nenhuma cotação publicada, responde 400.

O acumulado do CDI fecha com o valor bruto de um título 100% do CDI no mesmo período, quando todos os
dias do período têm cotação publicada. O do IPCA usa meses cheios e por isso não fecha com o bruto de um
IPCA+, que usa pro rata em dias úteis nos meses parciais.

### Variação mensal de um indexador

`GET /api/indexes/{indexType}/monthly?from=&to=` devolve, em `months`, a variação de cada mês do
indexador no período, para quem exibe não precisar compor taxas. Cada item é a variação daquele
mês e é igual ao `/accumulated` chamado com o `from` e o `effectiveTo` do item. Os itens não se
somam: compostos podem diferir na 6ª casa do `/accumulated` do período, que é o acumulado de
referência.

Os percentuais do exemplo abaixo são ilustrativos: vêm de uma série sintética de cotações. Com as
cotações reais, a mesma requisição devolve outros números.

```
GET /api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20
```

```json
{
  "statusCode": 200,
  "success": true,
  "message": null,
  "data": {
    "indexType": "Cdi",
    "from": "2026-09-16",
    "to": "2027-01-20",
    "effectiveTo": "2026-12-15",
    "months": [
      {
        "month": "2026-09-01",
        "from": "2026-09-16",
        "effectiveTo": "2026-10-01",
        "variationPercentage": 0.551377,
        "isPartial": true
      },
      {
        "month": "2026-10-01",
        "from": "2026-10-01",
        "effectiveTo": "2026-11-01",
        "variationPercentage": 1.267589,
        "isPartial": false
      },
      {
        "month": "2026-11-01",
        "from": "2026-11-01",
        "effectiveTo": "2026-12-01",
        "variationPercentage": 0.571542,
        "isPartial": false
      },
      {
        "month": "2026-12-01",
        "from": "2026-12-01",
        "effectiveTo": "2026-12-15",
        "variationPercentage": 0.200180,
        "isPartial": true
      }
    ]
  },
  "fields": []
}
```

Cada item traz `month` (o dia 1 do mês de competência), `from` e `effectiveTo` (início e fim
usados no cálculo), `variationPercentage` (com 6 casas) e `isPartial`. No CDI, `effectiveTo` é
exclusivo: outubro termina em `2026-11-01`. No IPCA, é inclusivo: o último dia do mês, ou o
`to` pedido no mês de `to`; a variação é a do mês cheio mesmo assim.

`isPartial` no CDI é verdadeiro quando algum dia útil do mês fica fora do item, por corte nas
datas pedidas ou na última cotação publicada. No IPCA é sempre falso, porque cada item é o mês de
competência cheio, sem pro rata.

Um pedaço de mês sem dia útil nas pontas do período não vira item, e os meses depois da última
cotação publicada ficam fora da lista. Um período sem nenhuma cotação publicada responde 200 com
`months` vazio e `effectiveTo` `null`. Lista vazia também pode ser importação atrasada: o `from`
caiu depois da última cotação, que aparece em `GET /api/indexes/{indexType}`. Uma lacuna de
cotação anterior à última publicada responde 400 para a resposta toda, nunca com um mês omitido.

Respondem 400: `from` depois de `to`; `from` igual a `to` no CDI; indexador pré-fixado; e período
acima de 120 meses (`to` até `from` + 120 meses, igual para CDI e IPCA).

A série importada começa em 01/2020. Um `from` anterior a essa data responde 400, e não uma
lista que começa na primeira cotação: no CDI, por estar fora da cobertura do calendário (RN-08);
no IPCA, por lacuna.

## Projeções

### Projeção de uma posição

A projeção diz qual data de referência foi usada e a data do aporte. O exemplo é um CDB
prefixado a 10% a.a., R$ 1.000 aplicados em 2025-04-01 e projetados em 2025-04-22. Alíquotas em
pontos percentuais.

```
GET /api/positions/{id}/projection?referenceDate=2025-04-22
```

```json
{
  "statusCode": 200,
  "success": true,
  "message": null,
  "data": {
    "positionId": "7c1f0e52-3a4b-4e0d-9b8a-2d5c6f1a9e01",
    "assetId": "b3d2a6f4-81c7-4a52-8f3e-0c9d7e4b5a12",
    "investedAmount": 1000,
    "grossAmount": 1004.93,
    "grossYield": 4.93,
    "taxRate": 22.5,
    "taxAmount": 0.78,
    "netAmount": 1002.67,
    "elapsedDays": 21,
    "businessDays": 13,
    "iofRate": 30,
    "iofAmount": 1.48,
    "isEstimated": false,
    "referenceDate": "2025-04-22",
    "applicationDate": "2025-04-01",
    "isProjected": false,
    "netYield": 2.67,
    "nextTaxRate": 20.0,
    "nextTaxRateDate": "2025-09-29",
    "iofFreeDate": "2025-05-01"
  },
  "fields": []
}
```

`referenceDate` é a data pedida: a informada ou, se omitida, a padrão (o dia útil seguinte à
última cotação de CDI importada). Numa posição vencida ela continua sendo a data pedida, mas os
valores são os do vencimento; quem exibe compara com o `maturityDate` do título.

Os quatro últimos campos estão em [Ganho líquido, próxima faixa de IR e fim do
IOF](#ganho-líquido-próxima-faixa-de-ir-e-fim-do-iof).

### Resumo da carteira

O resumo traz `referenceDate` na raiz, sempre presente, e `positions`, as posições incluídas no
resumo, da mais recente para a mais antiga. Cada item tem a `projection` (o mesmo formato acima)
e o `asset` (o mesmo formato de `/api/assets`). Os totais são a soma exata dos itens. O exemplo
é a chamada sem `referenceDate`, com duas posições (um CDB e uma LCI aportada em 2025-05-05,
depois da data padrão 2025-04-22); os trechos `…` foram omitidos aqui por brevidade. `byAsset` está
descrito em [Totais por título no resumo](#totais-por-título-no-resumo).

```
GET /api/portfolio/summary
```

```json
{
  "statusCode": 200,
  "success": true,
  "message": null,
  "data": {
    "totalInvestedAmount": 1500,
    "totalGrossAmount": 1504.93,
    "totalGrossYield": 4.93,
    "totalTaxAmount": 0.78,
    "totalIofAmount": 1.48,
    "totalNetAmount": 1502.67,
    "positionCount": 2,
    "byAssetType": [ … ],
    "referenceDate": "2025-04-22",
    "positions": [
      {
        "projection": { "positionId": "…", "assetId": "…", "investedAmount": 500, "…": "…",
                        "referenceDate": "2025-05-05", "applicationDate": "2025-05-05",
                        "isProjected": false },
        "asset": { "id": "…", "name": "LCI Banco Y", "issuer": "Banco Y", "assetType": "Lci",
                   "indexType": "Cdi", "rate": 100, "issueDate": "…", "maturityDate": "…" }
      },
      {
        "projection": { "positionId": "…", "…": "…", "referenceDate": "2025-04-22",
                        "applicationDate": "2025-04-01", "isProjected": false },
        "asset": { "…": "…" }
      }
    ],
    "isProjected": false,
    "totalNetYield": 2.67,
    "byAsset": [ … ]
  },
  "fields": []
}
```

A `referenceDate` da raiz é a data do resumo. A da `projection` de cada item é igual a ela,
exceto na posição aportada depois da data padrão, que é projetada na própria data do aporte
(rendimento zero), como a LCI acima. Para abrir a projeção de um item, passe a
`projection.referenceDate` dele. Com `referenceDate` informada, a posição aportada depois dela
não entra no resumo nem em `positions`. Os totais incluem valores estimados quando algum item
tem `isEstimated: true`.

### Projeção por título

`GET /api/assets/{id}/projection?referenceDate=` soma as projeções de todos os aportes de um
título, com as mesmas regras de data do resumo. Sem `referenceDate`, vale a data padrão; com ela,
os aportes posteriores ficam de fora. Os totais têm os mesmos nomes do resumo e são a soma dos
itens já arredondados. A resposta não tem `isProjected` na raiz: para saber se algum aporte foi
projetado, veja `isProjected` em cada item de `positions`.

```
GET /api/assets/{id}/projection?referenceDate=2025-04-22
```

```json
{
  "statusCode": 200,
  "success": true,
  "message": null,
  "data": {
    "assetId": "…",
    "totalInvestedAmount": 2000,
    "totalGrossAmount": 2009.86,
    "totalGrossYield": 9.86,
    "totalTaxAmount": 1.56,
    "totalIofAmount": 2.96,
    "totalNetAmount": 2005.34,
    "positionCount": 2,
    "referenceDate": "2025-04-22",
    "positions": [ { "positionId": "…", "…": "…", "isProjected": false } ],
    "totalNetYield": 5.34
  },
  "fields": []
}
```

Um título sem aportes incluídos responde 200, com totais zero, lista vazia e `referenceDate`.
Título inexistente responde 404. Nas respostas de erro (400 e 404), `data` é nulo.

### Ganho líquido, próxima faixa de IR e fim do IOF

Estes campos entraram na F13 na projeção de uma posição, no consolidado e na projeção por título. São
só aditivos: nenhum campo existente mudou de nome, tipo ou valor.

- `netYield` (na projeção de uma posição): `netAmount` menos `investedAmount`, com os dois já
  arredondados. Pode ser negativo, num IPCA+ com deflação, e é zero no dia do aporte.
- `totalNetYield` (no consolidado e na projeção por título): a soma dos `netYield` dos itens. É
  sempre igual a `totalNetAmount` menos `totalInvestedAmount`.
- `nextTaxRate` e `nextTaxRateDate` (na projeção de uma posição): a alíquota da próxima faixa de IR
  e a data em que ela passa a valer, aporte + 181 dias (20%), + 361 dias (17,5%) ou + 721 dias
  (15%). Vêm nulos para LCI e LCA, quando a alíquota na data de referência já é 15% e quando a
  data cairia depois do vencimento. Numa data igual ao vencimento, ela é devolvida.
- `iofFreeDate` (na projeção de uma posição): aporte + 30 dias, a data em que o IOF deixa de
  incidir. Vem nulo quando o prazo na data de referência já é de 30 dias ou mais, para LCA e quando
  a data cairia depois do vencimento.

Numa posição de título vencido, os três campos (`nextTaxRate`, `nextTaxRateDate` e `iofFreeDate`)
vêm nulos: a data de cálculo para no vencimento (RN-02), e a posição não alcança mais nenhuma faixa.

As datas são sempre em dias corridos, nunca em meses ou anos, e não têm ajuste para dia útil: podem
cair em fim de semana ou feriado. Os campos nulos saem como `null`, com o campo presente.

Os itens de `positions` do consolidado (`positions[].projection`) e da projeção por título trazem
os mesmos quatro campos de posição (`netYield`, `nextTaxRate`, `nextTaxRateDate` e `iofFreeDate`),
por usarem o mesmo DTO.

No exemplo de [Projeção de uma posição](#projeção-de-uma-posição), com 21 dias corridos,
`nextTaxRateDate` cai numa segunda-feira, e `iofFreeDate` cai num feriado, sem ajuste.

### Totais por título no resumo

No consolidado, `byAsset` traz um item por título com pelo menos uma posição incluída, na ordem em
que cada título aparece pela primeira vez em `positions`. Cada item tem `assetId`, `positionCount`
e os totais com os mesmos nomes da raiz (`totalInvestedAmount`, `totalGrossAmount`,
`totalGrossYield`, `totalTaxAmount`, `totalIofAmount`, `totalNetAmount`), mais `totalNetYield`. Cada
total é a soma dos itens de `positions` daquele título. `byAsset` não traz marca de estimado nem de
projetado: quem exibe olha `isEstimated` e `isProjected` nos itens de `positions` do título. Carteira
vazia devolve lista vazia.

```json
{
  "byAsset": [
    {
      "assetId": "…", "positionCount": 2,
      "totalInvestedAmount": 2000, "totalGrossAmount": 2009.86, "totalGrossYield": 9.86,
      "totalTaxAmount": 1.56, "totalIofAmount": 2.96, "totalNetAmount": 2005.34,
      "totalNetYield": 5.34
    }
  ]
}
```

### Projeção com data futura

Quando o período inclui dias de CDI ainda não publicados (data informada depois da última cotação) ou o
mês de hoje no IPCA, a projeção usa taxas projetadas e sai com `isProjected: true`. Na projeção de uma
posição, o campo fica no próprio objeto. No resumo, fica na raiz (verdadeiro se algum item for
projetado) e em cada `projection` dos itens. Na projeção por título, fica só em cada item.

Taxa projetada não é previsão. É a hipótese de que as taxas recentes se mantêm: no CDI, a última taxa
diária importada; no IPCA, a média geométrica dos 12 últimos meses, com 2 casas decimais. Ela não
considera decisão do Copom já anunciada nem expectativas de mercado, e quem exibe o resultado deve
dizer isso.

A regra, da F12, mudou o resultado de duas situações:

- **IPCA+ no mês de hoje.** O mês de hoje, sem variação publicada, passa a ser projetado, em vez
  de estimado com a última variação. O valor muda. Na consulta sem data e no resumo, um IPCA+ com
  dia útil no mês de hoje sai projetado. Com menos de 12 meses de IPCA no banco, a projeção de
  um IPCA+ que tenha dia útil no mês de hoje ou depois responde 400, dizendo qual mês falta. O
  resumo sem data também responde 400 quando a carteira tem um IPCA+ assim. Antes respondia 200.
  Referência no primeiro dia útil do mês de hoje não tem dia desse mês no intervalo e não muda.
- **CDI com data informada depois da última cotação.** A data passa a ser projetada quando
  nenhum dia útil sem cotação fica antes do dia útil anterior a hoje (Brasília). Isso vale com a
  última cotação de até dois dias úteis antes de hoje. Antes disso, a resposta continua 400.

Com a importação parada há mais de um dia útil, ou se o SGS atrasar um dia inteiro a publicação,
a data informada depois da última cotação responde 400. A mensagem cita o primeiro dia útil sem
cotação do CDI, que pode ser anterior à data informada. A data padrão nunca projeta CDI, porque é o
dia útil seguinte à última cotação. A chave `IndexRatesImport:Enabled` e a data em ISO vão para o
log da API, não para a resposta.

## Decisões de implementação

As decisões principais estão no [README](../README.md#decisões-técnicas). Estas são as demais.

**Entidades que não existem em estado inválido.** Invariantes são validadas no construtor,
com setters privados e `DomainException` em caso de violação. O custo é um construtor
privado adicional para materialização pelo EF Core; o ganho é que nenhuma camada acima
precisa reconfirmar o que o domínio já garantiu.

**Valores em reais arredondados só na saída.** O cálculo intermediário em reais não é arredondado; só os
valores do `PositionProjection` são, com `MidpointRounding.AwayFromZero`. Os fatores são outra coisa: o
do CDI trunca e arredonda no meio do cálculo, porque segue a metodologia da B3 (ver
[Pós-fixado em CDI](#pós-fixado-em-cdi)), e o acumulado do IPCA arredonda o fator em 7 casas.

**Enums persistidos como texto, não como inteiro.** Valor legível diretamente no banco e
imune a reordenação futura do enum. Com o índice gravado, inserir um valor no meio da declaração
mudaria, sem aviso, o significado dos dados existentes.

**Encapsulamento preservado no mapeamento.** `Id` não tem setter público, então o EF Core
não consegue materializá-lo pela propriedade. A saída foi `PropertyAccessMode.Field` na
configuração, e não afrouxar o domínio para acomodar o ORM. O mesmo princípio vale para o
relacionamento: `Position` guarda apenas `AssetId`, sem propriedade de navegação, e a
configuração declara a chave estrangeira sem introduzir uma.

**Exclusão restrita, não em cascata.** A chave estrangeira usa `Restrict`. Remover um
título que possui aportes deve falhar de forma explícita, não apagar o histórico do
investidor em silêncio.

**Cada camada registra as próprias dependências.** `AddApplication` vive em Application e
`AddInfrastructure` em Infrastructure; a API apenas compõe. O ponto de entrada não precisa
conhecer o interior de nenhuma camada para montá-las.

**Consulta ao banco fora do domínio, decisão dentro.** A regra de alteração de título com
aportes precisa saber se existem aportes — informação que só o banco tem. A entidade recebe
isso como parâmetro (`hasPositions`) em vez de consultar um repositório: o dado vem de fora,
a decisão permanece no domínio.

**Middleware de exceção como rede de segurança.** Os casos de uso já convertem
`DomainException` em resposta 400, porque são eles que sabem qual regra foi violada. O
middleware existe para o que escapar, não para substituir esse tratamento.
