# Spec de execução — F15: Variação mensal dos indexadores

Status: aprovada (15/12/2026)

Aprovada pelo Matheus com a D-4 pela variação (resolve o B1 do especialista) e a D-6 pelo limite das
datas. A RN-20 da `ESPECIFICACAO.md` foi reescrita com D-2 a D-6 antes do P1.

Documento de execução para agente. Objetivo: entregar ao front `renda-fixa-web` a variação de cada
mês de um período, para as barras mensais da tela de CDI e inflação (W5). Sem isso, o front só
conseguiria esse número compondo as taxas diárias do CDI, o que a D-07 da arquitetura dele proíbe,
ou chamando o `/accumulated` uma vez por mês (lacuna L-05 do front). A fonte é `docs/ESPECIFICACAO.md`
(RN-08, RN-09, RN-13, RN-20 e a seção "Endpoints") e a seção F15 de `docs/ROADMAP.md`. O contrato
muda só por adição: uma rota e três schemas (os dois DTOs e o envelope). Nenhum campo existente muda.

## Contexto

A especificação funcional está em `docs/ESPECIFICACAO.md`. As convenções de código estão em
`CLAUDE.md`. Ambas prevalecem sobre qualquer suposição. A RN-20 e a linha nova de "Endpoints" foram
escritas na `ESPECIFICACAO.md` na preparação da fase. As decisões D-3 a D-6 entram no texto da RN-20
depois da aprovação e antes do P1 (ver "Achados das revisões da spec").

Estado de partida, linha de base medida em 15/12/2026:

- branch `f15-variacao-mensal-indexadores`, com HEAD igual a `origin/main` (`f79aaa5`);
- alterações só em `docs/` e `.claude/`, que são a preparação da fase;
- build sem warning;
- **1045 testes verdes**: Domain 538, Application 211, Infrastructure 180, Api 108 e Architecture 8.

Os testes de Infrastructure e de Api usam Testcontainers, então o Docker precisa estar no ar.

Como o código está hoje:

- `IndexAccumulation` (Domain/ValueObjects, estática) implementa a RN-13 em `Cdi(market, from, to)`
  e `Ipca(market, from, to)`. Os dois devolvem `IndexAccumulationResult(decimal
  AccumulatedPercentage, DateOnly EffectiveTo)`.
  - `Cdi` recusa `from > to` e também `from == to`, com mensagem própria escrita inline.
  - `Cdi` calcula `effectiveTo = min(to, NextBusinessDay(LastCdi))` antes de percorrer os dias.
  - `Cdi` lança `DomainException` quando não há cotação, ou seja, sem `LastCdi` ou sem nenhum dia
    útil em `[from, effectiveTo)`. Também lança quando há lacuna.
  - `Ipca` compara por mês de competência e lança quando o mês de `from` é posterior ao último
    publicado.
  - `Ipca` corta o `effectiveTo` no último dia do último mês publicado.
  - Os helpers `FirstOfMonth`, `EnsureOrdered`, `NoPublishedRate` e `ToPercentage` são privados.
- `GetIndexAccumulationUseCase` (Application) recusa o indexador sem série (pré-fixado) e
  `from > to` antes de carregar o mercado. Depois carrega o `MarketData` com
  `MarketDataLoader.LoadAsync(from, to)` e converte `DomainException` em 400.
- `IndexesController` tem `GetRates` e `GetAccumulated`. As duas ações recebem `from` e `to` como
  `[Required] DateOnly?` e recusam o indexador informado por número (`IsNotInformedByName`).
- O Swagger é o Swashbuckle 6.6.2 (OpenAPI 3.0.1), sem `SupportNonNullableReferenceTypes`. O
  `revisor-arquitetura` conferiu no `openapi/renda-fixa-api.json` do front como cada tipo sai:

  | Tipo | Como sai no swagger |
  |---|---|
  | `DateOnly?` | `nullable: true` |
  | `IEnumerable<T>` e `IReadOnlyList<T>` | `array` com `nullable: true` |
  | Enum | só `$ref`, sem `type` |
  | `DateOnly`, `decimal` e `bool` não anuláveis | sem `nullable` |

- A importação de cotações começa em `ImportIndexRatesUseCase.FirstImportDate` = 2020-01-01. Um
  `from` anterior a isso dá 400, por lacuna (RN-13) ou por estar fora do calendário (RN-08).

Esta fase toca:

- `src/FixedIncome.Domain`: `IndexAccumulation` e um arquivo novo com os records do resultado mensal;
- `src/FixedIncome.Application`: um caso de uso novo, dois DTOs novos e o registro em DI;
- `src/FixedIncome.Api`: uma ação nova em `IndexesController` e o `FixedIncome.Api.http`;
- testes de Domain, Application e Api, e o `README.md`.

## Fora de escopo

- Qualquer mudança no `/accumulated`, no `/api/indexes/{indexType}` ou em outro campo existente.
- Variação mensal do pré-fixado, que não tem série (como no `/accumulated`).
- Estimativa da RN-10 ou projeção da RN-12 para os meses sem cotação. A RN-20 é a RN-13 por mês, só
  com cotações publicadas.
- Pro rata no IPCA. Como na RN-13, cada item é o mês de competência cheio.
- Cortar o início do período na primeira cotação importada. Seria regra nova, diferente da RN-13: um
  `from` anterior a 2020-01 continua dando 400 por lacuna.
- Garantir que a composição dos itens feche com o acumulado do período. Ver D-1: não fecha na 6ª
  casa, e nenhum teste afirma isso.
- Paginação ou agregação anual. O limite de 120 meses resolve o tamanho da resposta.
- Mudanças no `renda-fixa-web`.

## Mudanças de comportamento

Nenhuma: só aditivo.

## Regras novas

A RN-20, como está na `ESPECIFICACAO.md`. As decisões abaixo (D-1 a D-7) fixam o que a RN-20 deixa em
aberto. D-3 a D-6 detalham o contrato e, depois da aprovação, entram no texto da RN-20 antes do P1.

## Decisões de desenho

**D-1. O cálculo fica em `IndexAccumulation`, e cada item chama o método da RN-13.**

Dois métodos novos, `CdiMonthly(market, from, to)` e `IpcaMonthly(market, from, to)`, ficam na mesma
classe estática, para reaproveitar os helpers privados. Cada item é calculado chamando `Cdi(market,
item.From, item.EffectiveTo)` ou `Ipca(market, item.From, item.EffectiveTo)`. Assim a igualdade com o
`/accumulated` (critério 1) vale por construção, em vez de depender de um segundo cálculo mantido
igual.

Os dois métodos devolvem:

```csharp
// Arquivo novo: src/FixedIncome.Domain/ValueObjects/IndexMonthlyVariation.cs
public readonly record struct IndexMonthlyItem(
    DateOnly Month, DateOnly From, DateOnly EffectiveTo, decimal VariationPercentage, bool IsPartial);

public sealed record IndexMonthlyVariation(IReadOnlyList<IndexMonthlyItem> Months, DateOnly? EffectiveTo);
```

- `Month` é o dia 1 do mês.
- `From` e `EffectiveTo` são o início e o fim passados ao método da RN-13 para aquele item. No CDI o
  fim é exclusivo: outubro termina em `2026-11-01`. No IPCA o fim é inclusivo, como na RN-13.

Os itens não se somam. Compostos, também não fecham com o `/accumulated` do período: cada item
arredonda o próprio fator (8 casas no CDI, 7 no IPCA). A diferença aparece na 6ª casa do percentual,
algo como 6e-5 ponto percentual em 120 meses de CDI. O acumulado de referência é sempre o
`/accumulated`. Nenhum teste afirma `∏ itens == acumulado do período`.

**D-2. Divisão do CDI.**

1. Calcula-se `effectiveTo = min(to, NextBusinessDay(LastCdi))`, como na RN-13.
2. Cada mês m com `FirstOfMonth(from) ≤ m < effectiveTo` gera o pedaço `[max(from, m), min(effectiveTo,
   m + 1 mês))`.

O que decide o último mês é o `effectiveTo`, não o `to`. Com `to` = 20/01/2027 e `effectiveTo` =
15/12/2026, o último pedaço é `[01/12, 15/12)`. Com `effectiveTo` no dia 1, o mês dele não gera
pedaço.

**D-2b. Divisão do IPCA.**

1. Cada mês m de `FirstOfMonth(from)` até `min(FirstOfMonth(to), último mês publicado)` gera um
   item, com `From = max(from, m)` e `EffectiveTo = min(to, último dia de m)`.
2. O `EffectiveTo` da resposta é o da RN-13: `to`, ou o último dia do último mês publicado quando
   `to` passa dele.

**D-3. Pedaço do CDI sem dia útil não vira item, e o vazio nunca esconde lacuna.**

Um pedaço sem nenhum dia útil, pelo calendário, é omitido. A RN-13 recusaria esse pedaço com "não há
cotação", e ele não tem variação para mostrar. Isso só acontece nas pontas:

- `from` no último fim de semana do mês: `from` = 31/10/2026, um sábado, dá o pedaço `[31/10, 01/11)`.
- O corte cai antes do primeiro dia útil do mês: última cotação na sexta 30/10/2026, corte em 03/11
  (02/11 é feriado), pedaço `[01/11, 03/11)`.
- `to` cai antes do primeiro dia útil do mês: `to` = 03/11/2026 dá o mesmo pedaço `[01/11, 03/11)`.

O vazio é decidido antes de chamar a RN-13, e a `DomainException` dela nunca é capturada para omitir
um mês. A ordem dentro de `CdiMonthly` é esta:

1. `EnsureMonthlyPeriod` (D-6).
2. Sem `LastCdi`: lista vazia, antes de consultar o calendário.
3. Com `from ≥ effectiveTo`: lista vazia.
4. Pedaço sem dia útil pelo calendário: omitido.
5. Os demais pedaços vão à RN-13. Um mês inteiro sem cotação antes da última cotação é lacuna e dá
   400 para a resposta toda, nunca uma lista sem aquele mês.
6. Um `from` anterior à cobertura do calendário, havendo cotação, continua 400 (RN-08). Um `from` posterior ao corte é o passo 3: lista vazia.

No IPCA a ordem é: `EnsureMonthlyPeriod`, depois sem `LastPublishedIpca` ou mês de `from` posterior
ao último publicado dá lista vazia, e todo mês restante vai à RN-13. A falta do mês de `from`, ou de
um mês do meio, é lacuna e dá 400.

**D-4. `isPartial` diz se a variação do item é a do mês inteiro.**

A leitura proposta é pela variação. O `especialista-renda-fixa` concorda com ela e não achou
convenção oficial que defina uma marca de "mês parcial". O indício mais próximo é a série 4391 do
SGS, que mostra o mês corrente com o acumulado até a data e sem marca nenhuma.

- **CDI:** verdadeiro quando algum dia útil do mês fica fora do item, antes de `From` ou a partir de
  `EffectiveTo`, seja por corte nas datas pedidas ou na última cotação.
  - `from` no dia 1 que é domingo (01/11/2026) e `from` no primeiro dia útil (03/11) dão a mesma
    variação, não parcial.
  - `to` no último dia útil dá parcial, porque o fim é exclusivo e esse dia fica de fora.
  - `to` no sábado seguinte ou no dia 1 do mês seguinte não dá parcial.
- **IPCA:** sempre falso. Sem pro rata, a variação do item é a do mês de competência inteiro, qualquer
  que seja o dia de `from` ou de `to`. O corte pela última cotação só tira meses inteiros da lista. O
  `From` e o `EffectiveTo` do item continuam mostrando as datas pedidas.

A alternativa é a leitura literal da RN-20, que marca o item pelas datas, nos dois indexadores:
`From > dia 1` ou `EffectiveTo < dia 1 do mês seguinte`. Esta é a condição corrigida pelo
especialista: com `EffectiveTo < fim do mês`, um `to` = 31/03 que é dia útil não sairia parcial. O
ponto fraco da alternativa é marcar como parcial um item que tem a mesma variação do mês cheio. No
IPCA, cujo fim é inclusivo, a condição literal precisaria ser `From > dia 1` ou `EffectiveTo <
último dia do mês`, senão todo item sairia parcial (A CONFIRMAR 3 do oráculo).

**D-5. Período sem cotação: 200, lista vazia e `effectiveTo` nulo.**

A RN-20 manda devolver lista vazia onde a RN-13 daria 400:

- sem nenhuma cotação do indexador;
- no CDI, `from` a partir do corte;
- no CDI, nenhum dia útil em `[from, effectiveTo)`, como num fim de semana;
- no IPCA, o mês de `from` posterior ao último publicado.

Nesses casos não houve período coberto, então o `effectiveTo` da resposta é `null`. Esse campo só é
anulável nesta rota. Devolver o corte no lugar daria `effectiveTo < from`.

Com a lista não vazia, o `effectiveTo` da resposta é o da RN-13 para `(from, to)`. Ele pode ser
posterior ao `EffectiveTo` do último item quando a D-3 omite o último pedaço: com a última cotação em
30/10, o `effectiveTo` da resposta é 03/11 e o último item termina em 01/11.

Continuam 400, como na RN-13:

- `from > to`;
- `from == to` no CDI, com a mesma mensagem;
- lacuna anterior à última cotação;
- estouro numérico.

**D-6. Validação do período e limite de 120 meses.**

Proposta: o limite vale sobre as datas pedidas, igual para CDI e IPCA. `to` pode ir até
`from.AddMonths(120)`; depois disso a resposta é 400.

- Um período de exatamente dez anos passa nos dois indexadores, inclusive o preset "últimos 10 anos"
  (15/12/2016 a 15/12/2026). O dia seguinte já não passa.
- A resposta pode ter até 121 itens: dez anos começando no meio do mês tocam 121 meses.
- A conta usa as datas pedidas, não as cortadas pela última cotação. O limite protege o tamanho da
  consulta.

A alternativa, levantada na primeira versão desta spec, conta os itens: no máximo 120 meses tocados.
Ela recusa o preset de dez anos (121 meses) e trata CDI e IPCA de forma diferente com as mesmas
datas. Por exemplo, 01/01/2016 a 01/01/2026 passa no CDI e falha no IPCA.

As validações do período ficam no domínio, num método público `IndexAccumulation.EnsureMonthlyPeriod(
IndexType indexType, DateOnly from, DateOnly to)`, com a constante `MaxMonths = 120`. Ele faz, nesta
ordem:

1. `EnsureOrdered` (`from > to`).
2. A recusa de `from == to` no CDI.
3. O limite.

Detalhes:

- A mensagem de período vazio do CDI sai de `Cdi` para um helper privado usado pelos dois métodos,
  para não ser copiada.
- Com `PreFixed`, o método lança `ArgumentOutOfRangeException`, porque o caso de uso recusa o
  pré-fixado antes.
- `CdiMonthly` e `IpcaMonthly` chamam o método. Sem a recusa explícita, `from == to` no CDI produziria
  zero pedaços e devolveria 200 com lista vazia.
- O caso de uso também chama o método, dentro do `try` e antes do `LoadAsync`, para recusar sem
  carregar o mercado, como já faz com `from > to`. É o mesmo método do domínio: nenhuma regra é
  copiada.

**D-7. Caso de uso, DTOs e rota.**

O caso de uso é `GetIndexMonthlyVariationUseCase`, com a interface `IGetIndexMonthlyVariationUseCase`,
no molde do `GetIndexAccumulationUseCase`:

- carrega o mercado com um único `MarketDataLoader.LoadAsync(from, to)` para o período todo;
- recusa o pré-fixado;
- converte `DomainException` em 400.

DTOs em `Application/DTOs`:

```csharp
public record IndexMonthlyVariationResponse(
    IndexType IndexType, DateOnly From, DateOnly To, DateOnly? EffectiveTo,
    IReadOnlyList<IndexMonthlyItemResponse> Months);

public record IndexMonthlyItemResponse(
    DateOnly Month, DateOnly From, DateOnly EffectiveTo, decimal VariationPercentage, bool IsPartial);
```

A ação é `GetMonthly` em `IndexesController`, com `[HttpGet("{indexType}/monthly")]`, no mesmo molde
de `GetAccumulated`: mesmo `IsNotInformedByName` e mesmos `ProducesResponseType` de 200 e 400. É
leitura, então não entra no limite de escritas.

### Contrato resultante

`GET /api/indexes/{indexType}/monthly?from=&to=` é novo. Os percentuais abaixo são ilustrativos, não
são casos de referência:

```json
{
  "success": true,
  "data": {
    "indexType": "Cdi",
    "from": "2026-09-17",
    "to": "2027-01-20",
    "effectiveTo": "2026-12-15",
    "months": [
      { "month": "2026-09-01", "from": "2026-09-17", "effectiveTo": "2026-10-01", "variationPercentage": 0.508547, "isPartial": true },
      { "month": "2026-10-01", "from": "2026-10-01", "effectiveTo": "2026-11-01", "variationPercentage": 1.070000, "isPartial": false },
      { "month": "2026-11-01", "from": "2026-11-01", "effectiveTo": "2026-12-01", "variationPercentage": 0.970000, "isPartial": false },
      { "month": "2026-12-01", "from": "2026-12-01", "effectiveTo": "2026-12-15", "variationPercentage": 0.510000, "isPartial": true }
    ]
  }
}
```

No CDI o percentual sai com 6 casas no JSON. No IPCA de um mês só, com cotações em memória (stubs de
teste), a escala do `decimal` pode sair com 4 casas (`0.8200`), como na nota dos casos 17b e 18 da
F12. Com cotações lidas do banco (`index_rate.value` é `numeric(12,6)`), o JSON sai com 6 casas
(`0.820000`), como o QA confirmou (A15-2 de `docs/QA-F15.md`). O valor numérico é o mesmo.

### Achados das revisões da spec (15/12/2026)

**`especialista-renda-fixa`.** Um bloqueante:

- B1: a D-4 se afasta do texto literal da RN-20. Fica para a decisão do Matheus, e a RN-20 é
  reescrita antes do P1.

Incorporados:

- I1: limite pelas datas na D-6, com a alternativa registrada, e o README falando da série desde
  01/2020;
- I2: o vazio decidido antes da RN-13 (D-3), com os testes 10 e 14 estendidos;
- I3: D-2b e o teste 22 cobrindo o IPCA;
- I4: o pedido dos casos de referência;
- I5: a composição dos itens, na D-1 e no README;
- os menores M1 a M8.

**`revisor-arquitetura`.** Aprovada com ressalvas, sem bloqueante. Incorporados:

- importante 1: o último mês da D-2 vem do `effectiveTo`;
- importante 2: D-3 a D-6 entram na RN-20 antes do P1, e o P3 só confere;
- importante 3: `EnsureMonthlyPeriod` no domínio, sem copiar a mensagem;
- importante 4: o teste 26 vai para o P2, num arquivo próprio, conferindo o `indexType` pelo `$ref`;
- os menores 1 a 9.

O menor 10 (conferir a D-2 e a D-4 contra os números do oráculo) fica para a etapa 3.

Não incorporado: nada.

## Implementação em passos

Cada passo começa pelo teste, antes do código. Ao final de cada um: `dotnet build` sem warning e
`dotnet test` verde, sem queda de contagem. As asserções do `swagger.json` nascem no passo que cria a
rota (P2), como na F13.

### Testes existentes que mudam

Só este. Se qualquer outro teste existente quebrar, o implementador para e reporta.

| Teste | Por quê | Adaptação |
|---|---|---|
| `SwaggerContractTests.Swagger_mantem_fechado_o_conjunto_de_propriedades_anulaveis_de_cada_schema` | Extensão voluntária: o conjunto fechado passa a cobrir os schemas novos | Duas asserções novas no fim (P2): `["effectiveTo", "months"]` em `IndexMonthlyVariationResponse` e nenhum em `IndexMonthlyItemResponse`. As existentes ficam iguais |

### Passos

**P1. RN-20 no domínio (Sonnet).**

- `IndexMonthlyVariation.cs` com os dois records (D-1).
- `MaxMonths` e `EnsureMonthlyPeriod` (D-6), com a mensagem do `from == to` extraída de `Cdi` para um
  helper.
- `CdiMonthly` (D-2, D-3, D-4, D-5) e `IpcaMonthly` (D-2b, D-3, D-4, D-5).
- Testes de Domain 1 a 17.

**P2. Caso de uso, rota e swagger (Sonnet).**

- `IGetIndexMonthlyVariationUseCase` e `GetIndexMonthlyVariationUseCase`.
- Os dois DTOs.
- O registro em `Application/DependencyInjection.cs`.
- A ação `GetMonthly` (D-7).
- Testes de Application 18 a 21, de Api 22 a 26 e de Swagger 27, mais a adaptação da tabela acima.

**P3. Documentação (Haiku).**

- `FixedIncome.Api.http`: duas chamadas, uma de CDI e outra de IPCA, ao lado das do `/accumulated`.
- `README.md`, na seção do acumulado, com a rota nova e:
  - o que é `isPartial` em cada indexador;
  - que o `effectiveTo` de um item do CDI é exclusivo (outubro termina em `2026-11-01`);
  - a lista vazia com `effectiveTo` nulo;
  - o limite de 120 meses;
  - que a série importada começa em 01/2020 e que um `from` anterior dá 400 por lacuna;
  - que cada item é igual ao `/accumulated` com as datas dele, e que os itens não se somam nem,
    compostos, fecham na 6ª casa com o acumulado do período.
- A conferência final de que a `ESPECIFICACAO.md` bate com o implementado.

## Testes

Seguem o padrão do `CLAUDE.md` e da skill `testes-xunit`. Os valores esperados dos casos marcados com
**(ref)** são os da seção "Casos de referência".

Todo teste que devolve itens confere, além do valor de referência:

- que cada item é igual a `IndexAccumulation.Cdi` (ou `Ipca`) chamado com o `From` e o `EffectiveTo`
  dele;
- que o `EffectiveTo` da resposta é o da RN-13 para `(from, to)`.

Nenhum teste afirma que a composição dos itens fecha com o acumulado do período.

**Domain, CDI (P1)**

1. **(ref)** Dois meses cheios: dois itens, nenhum parcial, com `From` no dia 1 e `EffectiveTo` no
   dia 1 do mês seguinte.
2. **(ref)** `from` e `to` no meio do mês, com um mês cheio entre eles: o primeiro e o último itens
   são cortados nas datas pedidas e são parciais; o do meio não é.
3. **(ref)** `from` no dia 1 não útil (domingo 01/11/2026) e `from` no primeiro dia útil (03/11, com
   02/11 feriado) dão a mesma variação e `isPartial` falso (D-4). O `From` do item é a data pedida.
   `from` no segundo dia útil dá parcial.
4. **(ref)** Fim do mês: `to` no último dia útil dá parcial. `to` no sábado seguinte e `to` no dia 1
   do mês seguinte não dão, e têm a mesma variação (D-4).
5. **(ref)** Mês corrente incompleto: última cotação no meio do mês e `to` num mês posterior. O
   último item termina no dia útil seguinte à última cotação e é parcial; os meses seguintes ficam
   fora.
6. **(ref)** Última cotação na sexta 30/10/2026: outubro sai cheio e não parcial, novembro é omitido
   (`[01/11, 03/11)` não tem dia útil) e o `EffectiveTo` da resposta é 03/11 (D-3, D-5).
7. Pedaço sem dia útil nas pontas (D-3), cada um sem gerar item para o mês:
   - `from` = 31/10/2026, sábado;
   - `to` = 03/11/2026;
   - o corte antes do primeiro dia útil do mês.
8. Lista vazia com `EffectiveTo` nulo (D-5):
   - sem nenhuma cotação de CDI, sem consultar o calendário;
   - `from` no dia do corte e depois dele;
   - período só de fim de semana.
9. `from == to` lança `DomainException` com a mesma mensagem de `Cdi`. `from > to` lança a mensagem
   de datas invertidas.
10. Lacuna lança `DomainException` e nunca devolve lista sem o mês (D-3), em dois cenários:
    - um dia sem cotação;
    - um mês do meio inteiro sem cotação, com cotações antes e depois.
11. `from` anterior à cobertura do calendário, havendo cotação, lança `DomainException` (RN-08).

**Domain, IPCA (P1)**

12. **(ref)** Período de vários meses, com `from` e `to` no meio do mês: um item por mês de
    competência. O primeiro tem `From` = `from`, o último tem `EffectiveTo` = `to`, e todos são não
    parciais (D-4). Inclui pelo menos um mês negativo.
13. **(ref)** `to` depois do último mês publicado: os meses seguintes ficam fora, e o último item e a
    resposta terminam no último dia do último mês publicado, como na RN-13.
14. `from == to` devolve um item com a variação do mês. `from > to` lança `DomainException`.
15. Lista vazia com `EffectiveTo` nulo nos casos sem nenhuma cotação de IPCA e com o mês de `from`
    posterior ao último publicado. Faltar o mês de `from`, ou um mês do meio, antes do último
    publicado lança `DomainException`.

**Domain, validação e estouro (P1)**

16. `EnsureMonthlyPeriod` nas fronteiras da D-6, num `Theory`:
    - nos dois indexadores, 2016-12-15 a 2026-12-15 é aceito e 2016-12-15 a 2026-12-16 é recusado;
    - de 2016-01-31 a 2026-01-31 é aceito;
    - a conta usa as datas pedidas, não as cortadas;
    - os dois métodos mensais recusam acima do limite;
    - `PreFixed` lança `ArgumentOutOfRangeException`;
    - `from == to` no CDI dá a mesma mensagem de `Cdi`.
17. Estouro numérico num item, com taxa extrema, vira `DomainException` com
    `DecimalMath.OverflowMessage`, nunca `OverflowException`.

**Application (P2)**, com stubs `private sealed` dos repositórios

18. Respondem 400 sem consultar os repositórios (o stub conta as chamadas): pré-fixado, `from > to`,
    `from == to` no CDI e período acima do limite.
19. Sucesso: os campos do domínio chegam ao DTO na ordem, com `IndexType`, `From` e `To` pedidos.
20. Período sem cotação: 200, `Months` vazio e `EffectiveTo` nulo.
21. A `DomainException` do domínio, como a lacuna, vira 400 com a mensagem.

**Api (P2)**, contra PostgreSQL real, com as cotações gravadas como em `IndexAccumulatedEndpointTests`

22. **(ref)** `GET /api/indexes/Cdi/monthly` com cotações gravadas responde 200, com:
    - camelCase;
    - datas `yyyy-MM-dd`;
    - `months` com os campos da D-7 na ordem;
    - `variationPercentage` conferido no literal do JSON, com 6 casas.
23. **(ref)** `GET /api/indexes/Ipca/monthly` com cotações gravadas responde 200, com um item por mês
    e `isPartial` falso.
24. Para cada item das respostas dos testes 22 e 23, `GET /accumulated` com o `from` e o
    `effectiveTo` do item devolve o mesmo `accumulatedPercentage` (critério 1, ponta a ponta, CDI e
    IPCA).
25. Sem cotação: 200, `months` vazio e `effectiveTo` `null` presente no JSON.
26. Respondem 400:
    - sem `from` ou sem `to`;
    - indexador por número;
    - `PreFixed`;
    - `from` depois de `to`;
    - período acima do limite.

**Swagger (P2)**, num arquivo novo `IndexMonthlySwaggerTests.cs`, no molde do
`IndexAccumulatedSwaggerTests`

27. O `swagger.json` tem `/api/Indexes/{indexType}/monthly`:
    - `from` e `to` obrigatórios, em formato `date`;
    - respostas 200 e 400;
    - os schemas `IndexMonthlyVariationResponse` e `IndexMonthlyItemResponse` com a lista fechada de
      propriedades, na ordem da D-7;
    - `indexType` conferido pelo `$ref` para `IndexType`, porque o enum sai sem `type` e o helper
      `Describe` do `SwaggerContractTests` não serve;
    - o resto conferido por tipo e formato;
    - `months` como `array` de `IndexMonthlyItemResponse`.

    Os anuláveis ficam só na extensão do teste da tabela acima. O teste existente do
    `IndexAccumulationResponse` continua passando sem alteração.

## Casos de referência

Produzidos pelo `especialista-renda-fixa` (modo oráculo) em 15/12/2026, à mão em decimal, por
expansão binomial com uma segunda via (`(1+a)^20 = ((1+a)^10)²` e semelhantes). O coordenador
recalculou em `decimal` (PowerShell), de forma independente, as 11 potências e as contagens de dias
úteis, com o algoritmo da RN-09 (truncamento em 16 casas por dia), e todas bateram. Nenhum
arredondamento final fica perto do ponto médio: a menor distância é 0,073 unidade da 8ª casa.

Premissas: D-4 pela variação e D-6 pelo limite das datas. A coluna **Alt.** traz o `IsPartial` sob a
leitura literal da D-4. Nenhum caso depende da D-6.

### Convenções

| Id | Convenção | Fonte |
|---|---|---|
| R1 | Dias úteis pela RN-08 (inclui a inicial, exclui a final). Feriados: 07/09, 12/10, 02/11, 20/11 e 25/12/2026; 01/01/2027. 15/11/2026 é domingo | RN-08; ANBIMA; Lei 14.759/2023 |
| R2 | CDI: fator diário `1 + CDI/100` exato, acumulado truncado em 16 casas a cada dia, fator final em 8 casas (AwayFromZero) | RN-09, RN-13; B3, Caderno de Fórmulas do DI |
| R3 | IPCA: produto de `1 + IPCA/100`, fator em 7 casas. Num item de um mês só o fator é exato e o arredondamento não age | RN-13, D-10 da F12 |
| R4 | Percentual: `round((fator − 1) × 100, 6)`. No CDI já é exato com 6 casas | RN-13 |
| R5 | `IsPartial` pela D-4: no CDI, algum dia útil do mês fora de `[From, EffectiveTo)`; no IPCA, sempre falso | D-4 |
| R6 | **Alt.** no CDI: `From > dia 1` ou `EffectiveTo < dia 1 do mês seguinte`. No IPCA (fim inclusivo) a condição literal marcaria todo item como parcial; a coluna mostra `literal / fim inclusivo`, este com `From > dia 1` ou `EffectiveTo < último dia do mês` | D-4 |
| R7 | Prova da RN-13 por item: todo `EffectiveTo` de item do CDI é ≤ corte, então `Cdi(market, From, EffectiveTo)` percorre os mesmos DU e devolve o mesmo percentual, com `effectiveTo` igual ao do item. No IPCA, `Ipca(market, From, EffectiveTo)` cobre o mês do item | D-1 |

### Séries dos stubs

**CDI sintético**, uma taxa por mês, em % ao dia (formato da série 12):

| Mês | Taxa (% a.d.) | Dias úteis do mês | DU |
|---|---|---|---|
| 08/2026 | 0,040000 | 03–07, 10–14, 17–21, 24–28, 31 | 21 |
| 09/2026 | 0,050000 | 01–04, 08–11, 14–18, 21–25, 28–30 (07 feriado) | 21 |
| 10/2026 | 0,060000 | 01–02, 05–09, 13–16, 19–23, 26–30 (12 feriado) | 21 |
| 11/2026 | 0,030000 | 03–06, 09–13, 16–19, 23–27, 30 (02 e 20 feriados) | 19 |
| 12/2026 | 0,020000 | 01–04, 07–11, 14 (no stub; o mês tem 22 DU) | 10 no stub |

- **S1:** todo dia útil de 03/08 a 14/12/2026 (92 cotações). Última cotação 14/12, corte **15/12**.
- **S2:** S1 cortado em 30/10/2026 (sexta). Corte **03/11** (31/10 e 01/11 fim de semana, 02/11
  feriado).
- **S3:** S1 cortado em 30/11/2026 (segunda). Corte **01/12**.

**CDI real (SR)**, série 12 do SGS: 0,051660 em 01–04, 08–11 e 14–16/09/2026; 0,050788 de 17/09 a
30/09, nos 21 DU de outubro e em 03, 04 e 05/11/2026. Última cotação 05/11, corte 06/11.

**IPCA**, série 433 (% no mês):

- **I-2022:** 01/2022 a 12/2022; usados 06 = 0,67, 07 = −0,68, 08 = −0,36, 09 = −0,29, 10 = 0,59.
- **I-2026a:** 01/2026 a 11/2026, último publicado **11/2026**; usados 08 = −0,32, 09 = 0,82,
  10 = 0,14, 11 = 0,36.
- **I-2026b:** 01/2026 a 09/2026, último publicado **09/2026** (stub da F12): 0,33; 0,70; 0,88; 0,67;
  0,58; 0,16; 0,07; −0,32; 0,82.

### Potências do CDI usadas nos casos

"Dist." é a distância do resto até o ponto médio, em unidades da 8ª casa.

| Id | a | n | Produto exato | Fator (8 casas) | Percentual | Dist. |
|---|---|---|---|---|---|---|
| P-Ago11 | 0,0004 | 11 | 1,0044088105684527 | 1,00440881 | **0,440881** | 0,443 |
| P-Set21 | 0,0005 | 21 | 1,0105526666246993 | 1,01055267 | **1,055267** | 0,163 |
| P-Set11 | 0,0005 | 11 | 1,0055137706456394 | 1,00551377 | **0,551377** | 0,435 |
| P-Out21 | 0,0006 | 21 | 1,0126758880572409 | 1,01267589 | **1,267589** | 0,306 |
| P-Out20 | 0,0006 | 20 | 1,0120686468691194 | 1,01206865 | **1,206865** | 0,187 |
| P-Out10 | 0,0006 | 10 | 1,0060162259472356 | 1,00601623 | **0,601623** | 0,095 |
| P-Nov19 | 0,0003 | 19 | 1,0057154161944239 | 1,00571542 | **0,571542** | 0,119 |
| P-Nov18 | 0,0003 | 18 | 1,0054137920568068 | 1,00541379 | **0,541379** | 0,294 |
| P-Dez10 | 0,0002 | 10 | 1,0020018009603361 | 1,00200180 | **0,200180** | 0,404 |
| P-RSet | real | 21 | 1,0108167257286023 (truncado, caso 14 da F12) | 1,01081673 | **1,081673** | 0,073 |
| P-ROut | 0,00050788 | 21 | ≈ 1,01071982247355 | 1,01071982 | **1,071982** | 0,253 |

### 1. Dois meses cheios (teste 1)

Stub S1, `from` 2026-09-01, `to` 2026-11-01 (domingo). `effectiveTo` da resposta **2026-11-01**, sem
corte; novembro não gera pedaço (D-2).

| Month | From | EffectiveTo | DU | % | IsPartial | Alt. |
|---|---|---|---|---|---|---|
| 2026-09-01 | 2026-09-01 | 2026-10-01 | 21 | **1,055267** | false | false |
| 2026-10-01 | 2026-10-01 | 2026-11-01 | 21 | **1,267589** | false | false |

**1-real.** Stub SR, mesmas datas, `effectiveTo` 2026-11-01: setembro **1,081673** e outubro
**1,071982**, ambos não parciais (Alt. igual).

### 2. Pontas no meio do mês, com um mês cheio entre elas (teste 2)

Stub S1, `from` 2026-08-17, `to` 2026-10-16. `effectiveTo` da resposta **2026-10-16**, sem corte.

| Month | From | EffectiveTo | DU | % | IsPartial | Alt. |
|---|---|---|---|---|---|---|
| 2026-08-01 | 2026-08-17 | 2026-09-01 | 11 (17–21, 24–28, 31) | **0,440881** | **true** | true |
| 2026-09-01 | 2026-09-01 | 2026-10-01 | 21 | **1,055267** | false | false |
| 2026-10-01 | 2026-10-01 | 2026-10-16 | 10 (01, 02, 05–09, 13–15) | **0,601623** | **true** | true |

### 3. Início em novembro: dia 1 não útil, primeiro e segundo dias úteis (teste 3)

Stub S1, `to` 2026-12-01 nas três linhas, `effectiveTo` da resposta **2026-12-01**, um item
(`Month` 2026-11-01).

| `from` | Item From | EffectiveTo | DU | % | IsPartial | Alt. |
|---|---|---|---|---|---|---|
| 2026-11-01 (domingo) | 2026-11-01 | 2026-12-01 | 19 | **0,571542** | false | false |
| 2026-11-03 (1º DU) | 2026-11-03 | 2026-12-01 | 19 | **0,571542** | false | **true** (muda) |
| 2026-11-04 (2º DU) | 2026-11-04 | 2026-12-01 | 18 | **0,541379** | **true** | true |

### 4. Fim de outubro: último dia útil, sábado seguinte e dia 1 (teste 4)

Stub S1, `from` 2026-10-01, um item (`Month` e `From` 2026-10-01).

| `to` | Item EffectiveTo e da resposta | DU | % | IsPartial | Alt. |
|---|---|---|---|---|---|
| 2026-10-30 (sexta, último DU) | 2026-10-30 | 20 | **1,206865** | **true** | true |
| 2026-10-31 (sábado) | 2026-10-31 | 21 | **1,267589** | false | **true** (muda) |
| 2026-11-01 (domingo, dia 1) | 2026-11-01 | 21 | **1,267589** | false | false |

### 5 e 5-bis. Mês corrente incompleto (teste 5)

**5.** Stub S1 (corte 15/12), `from` 2026-11-01, `to` 2027-01-20. `effectiveTo` da resposta
**2026-12-15**, por corte; janeiro fica fora.

| Month | From | EffectiveTo | DU | % | IsPartial | Alt. |
|---|---|---|---|---|---|---|
| 2026-11-01 | 2026-11-01 | 2026-12-01 | 19 | **0,571542** | false | false |
| 2026-12-01 | 2026-12-01 | **2026-12-15** | 10 | **0,200180** | **true** | true |

**5-bis.** Stub S3 (corte 01/12), mesmas datas: um item, novembro, de 2026-11-01 a 2026-12-01,
**0,571542**, não parcial (Alt. igual); dezembro não gera pedaço; `effectiveTo` da resposta
**2026-12-01**.

### 6. Última cotação na sexta 30/10 (teste 6)

Stub S2 (corte 03/11), `from` 2026-10-01, `to` 2026-12-31. `effectiveTo` da resposta **2026-11-03**
(RN-13 dá 1,267589, os mesmos 21 DU).

| Month | From | EffectiveTo | DU | % | IsPartial | Alt. |
|---|---|---|---|---|---|---|
| 2026-10-01 | 2026-10-01 | 2026-11-01 | 21 | **1,267589** | false | false |
| novembro | — | — | 0 (`[01/11, 03/11)`) | omitido (D-3) | — | — |

O `effectiveTo` da resposta (03/11) é posterior ao do último item (01/11), como diz a D-5.

### 22. API, CDI com cotações gravadas (teste 22)

Cotações do S1 de 16/09 a 14/12/2026 (ou o S1 inteiro).
`GET /api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20`, `effectiveTo` **"2026-12-15"**.

| month | from | effectiveTo | DU | variationPercentage (literal) | isPartial |
|---|---|---|---|---|---|
| "2026-09-01" | "2026-09-16" | "2026-10-01" | 11 | `0.551377` | `true` |
| "2026-10-01" | "2026-10-01" | "2026-11-01" | 21 | `1.267589` | `false` |
| "2026-11-01" | "2026-11-01" | "2026-12-01" | 19 | `0.571542` | `false` |
| "2026-12-01" | "2026-12-01" | "2026-12-15" | 10 | `0.200180` | `true` |

Alt. igual nas quatro linhas. O `0.200180` prova a escala 6 (zero à direita). Teste 24: o
`/accumulated` com o `from` e o `effectiveTo` de cada linha devolve o mesmo literal.

### R. Outubro de 2026 real (linha real do teste 1)

Stub SR, `from` 2026-10-01, `to` 2026-11-01, 21 DU a 0,050788. Um item, **1,071982**, não parcial,
`effectiveTo` 2026-11-01. Fator 1,01071982; R$ 1.000 → R$ 1.010,72. SGS 4391 de 10/2026: 1,07 (bate
em 2 casas). Setembro real (P-RSet) bate com a Calculadora do Cidadão desde a F12 (1,01081673).

### 12. IPCA, vários meses com negativos (teste 12)

Stub I-2022, `from` 2022-06-15, `to` 2022-10-10, `effectiveTo` da resposta **2022-10-10**.

| Month | From | EffectiveTo | Fator | % | IsPartial | Alt. (literal / fim inclusivo) |
|---|---|---|---|---|---|---|
| 2022-06-01 | 2022-06-15 | 2022-06-30 | 1,0067 | **0,67** | false | true / true |
| 2022-07-01 | 2022-07-01 | 2022-07-31 | 0,9932 | **−0,68** | false | true / false |
| 2022-08-01 | 2022-08-01 | 2022-08-31 | 0,9964 | **−0,36** | false | true / false |
| 2022-09-01 | 2022-09-01 | 2022-09-30 | 0,9971 | **−0,29** | false | true / false |
| 2022-10-01 | 2022-10-01 | 2022-10-10 | 1,0059 | **0,59** | false | true / true |

### 13. IPCA com `to` depois do último publicado (teste 13)

**13a.** Stub I-2026a, `from` 2026-08-20, `to` 2027-02-10. `effectiveTo` da resposta **2026-11-30**;
dezembro/2026 a fevereiro/2027 ficam fora.

| Month | From | EffectiveTo | % | IsPartial | Alt. (literal / fim inclusivo) |
|---|---|---|---|---|---|
| 2026-08-01 | 2026-08-20 | 2026-08-31 | **−0,32** | false | true / true |
| 2026-09-01 | 2026-09-01 | 2026-09-30 | **0,82** | false | true / false |
| 2026-10-01 | 2026-10-01 | 2026-10-31 | **0,14** | false | true / false |
| 2026-11-01 | 2026-11-01 | **2026-11-30** | **0,36** | false | true / false |

**13b.** Stub I-2026b (como o 17b da F12), `from` 2026-08-20, `to` 2026-11-26: agosto (2026-08-20 a
2026-08-31, −0,32) e setembro (2026-09-01 a **2026-09-30**, 0,82); `effectiveTo` da resposta
**2026-09-30**.

### 23. API, IPCA com cotações gravadas (teste 23)

Cotações I-2026b (ao menos 06 a 09/2026). `GET /api/indexes/Ipca/monthly?from=2026-06-10&to=2026-09-20`,
`effectiveTo` **"2026-09-20"**.

| month | from | effectiveTo | Valor | Literal provável | isPartial |
|---|---|---|---|---|---|
| "2026-06-01" | "2026-06-10" | "2026-06-30" | 0,16 | `0.1600` | `false` |
| "2026-07-01" | "2026-07-01" | "2026-07-31" | 0,07 | `0.0700` | `false` |
| "2026-08-01" | "2026-08-01" | "2026-08-31" | −0,32 | `-0.3200` | `false` |
| "2026-09-01" | "2026-09-01" | "2026-09-20" | 0,82 | `0.8200` | `false` |

No teste 23 a comparação é por valor; o literal de 6 casas fica só no teste 22. A coluna "Literal
provável" vale para cotações em memória; lidas do banco, saem com 6 casas (A15-2 de `docs/QA-F15.md`).

### Fontes

- SGS 12 (CDI diário): https://api.bcb.gov.br/dados/serie/bcdata.sgs.12/dados?formato=json&dataInicial=25/09/2026&dataFinal=05/11/2026
- SGS 4391 (CDI acumulado no mês): https://api.bcb.gov.br/dados/serie/bcdata.sgs.4391/dados?formato=json&dataInicial=01/08/2026&dataFinal=01/12/2026
- SGS 433 (IPCA): https://api.bcb.gov.br/dados/serie/bcdata.sgs.433/dados?formato=json&dataInicial=01/01/2022&dataFinal=01/12/2026
- ANBIMA, feriados: https://www.anbima.com.br/feriados/feriados.asp; Lei 14.759/2023 (20/11)
- B3, Caderno de Fórmulas do DI (R2 da F12)

### A confirmar

1. Calculadora do Cidadão para outubro de 2026 (aba CDI, 01/10/2026 a 03/11/2026, 100%, R$ 1.000):
   **conferido pelo Matheus em 15/12/2026: 1,01071982 / 1,071982 % / R$ 1.010,72, igual ao esperado.**
2. A regra das 7 casas do IPCA continua inferida (F12), mas não afeta nenhum valor desta seção.

## Critérios

São os do ROADMAP, seção F15, marcados só com evidência em `docs/VALIDACAO-F15.md`:

- [ ] A variação de cada item é igual à do `/accumulated` com o início e o fim daquele item, em CDI
  e IPCA, nos casos de referência do `especialista-renda-fixa`
- [ ] O corte do primeiro e do último mês no CDI e o `isPartial` batem nas fronteiras: período
  começando no dia 1 e no meio do mês, terminando no último dia útil e no meio do mês, e mês corrente
  incompleto
- [ ] Os meses depois da última cotação ficam fora da lista e o `effectiveTo` bate com o da RN-13
- [ ] Período sem cotação responde 200 com lista vazia; `from` depois de `to` e período acima de 120
  meses respondem 400
- [ ] Só aditivo: o teste do `swagger.json` mostra a rota nova e nenhum campo existente alterado
- [ ] `dotnet build` sem warning e `dotnet test` verde, com 1045 testes ou mais
- [ ] Mutation score do Domain continua em 80% ou mais
