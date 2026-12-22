# Spec de execução — F16: Mensagens de erro para a pessoa

Status: aprovada (21/12/2026)

Aprovada pelo Matheus com ajustes na B2, na C7, na C10 e na C11, depois de duas revisões do
`revisor-arquitetura`, a segunda sem bloqueante. Ampliada em 22/12/2026, por decisão dele, com a seção
"Correções do QA" (D-11 a D-17, passos P7 a P14).

Documento de execução para agente. Objetivo: a `message` de toda resposta 4xx passa a ser um texto que
o front mostra como está para uma pessoa leiga, e o envelope ganha `fields`, com os campos do pedido
que causaram o erro (lacuna L-07 do `renda-fixa-web`). Na mesma fase, o endereço do SGS passa a vir da
configuração (lacuna L-06). A fonte é `docs/ESPECIFICACAO.md` (RN-21 e a linha "Endereço do SGS" das
decisões técnicas) e a seção F16 de `docs/ROADMAP.md`.

## Contexto

Linha de base medida em 21/12/2026:

- branch `f16-mensagens-de-erro`, com HEAD igual a `origin/main` (`4a78c19`);
- alterações só em `docs/` e `.claude/`, que são a preparação da fase;
- build sem warning;
- **1135 testes verdes**: Domain 600, Application 221, Infrastructure 180, Api 126 e Architecture 8.

Os testes de Infrastructure e de Api usam Testcontainers, então o Docker precisa estar no ar.

Como o código está hoje:

- `DomainException` só tem `message`. Os casos de uso a convertem com `BadRequest(ex.Message)`, e o
  `ExceptionHandlingMiddleware` faz o mesmo com a que escapa.
- `ApiResponse<T>` tem `StatusCode`, `Success`, `Message` e `Data`. Nenhum caso de uso de requisição tem
  logger.
- `PositionProjector` e `GetPositionProjectionUseCase` reconhecem a cotação ausente por
  `ex.Message.StartsWith("Cotação de CDI ausente")` e acrescentam o id do depósito e a chave
  `IndexRatesImport:Enabled`. **Mudar o texto sem trocar esse mecanismo quebra o tratamento sem erro
  de compilação.**
- O `Program.cs` monta os 400 de model binding, os status sem corpo (404, 405, 415) e o 429.
- `SgsIndexRateProvider.BaseAddress` é fixo no código. O `Program.cs` já valida outras configurações na
  partida, com mensagem em `Console.Error` e `return 1`.
- `ImportIndexRatesUseCase.FirstImportDate` = 2020-01-01 é o início das duas séries. O calendário também
  começa em 2020-01-01.

## Fora de escopo

- Mudança de status HTTP, de regra de negócio ou de validação. Só mudam o texto e o campo novo. Exceção: os
  bugs do QA corrigidos na fase (seção "Correções do QA", decisões do Matheus em 22/12/2026).
- Mudanças no `renda-fixa-web`, inclusive o servidor falso do SGS.
- Valor máximo do depósito por causa da precisão do JSON (QA-W4-05 do front).
- Mensagem de 5xx, textos de log e de falha de inicialização.
- Dizer, no `PUT` de um título antigo, que é a taxa já gravada que passa do teto (pendência da F14).

## Decisões de desenho

**D-1. A exceção carrega os campos e o detalhe técnico.**

```csharp
public class DomainException : Exception
{
    public DomainException(string message, string? detail = null, IReadOnlyList<string>? fields = null)
    public string? Detail { get; }               // só para o log
    public IReadOnlyList<string> Fields { get; } // nunca nulo
    public bool IsMissingRate { get; init; }     // cotação ausente: a Application acrescenta a dica da importação
}
```

- `Fields` usa `nameof` do parâmetro (`nameof(rate)`, `nameof(issueDate)`, `nameof(from)`), como o
  `ParamName` do `ArgumentException`. Os parâmetros das entidades, de `Project` e de `IndexAccumulation`
  já têm o nome do JSON, então não há conversão nem o domínio conhece a API. Os testes de `fields` seguram
  uma renomeação. O calendário não sabe de que campo veio a data: quem o chama informa (D-10).
- Nos casos de uso, onde `nameof(request.AssetId)` daria PascalCase, os três nomes (`assetId`,
  `assetType`, `indexType`) são literais.
- `ToString()` acrescenta o `Detail` quando houver. Assim todo `LogError(ex)` e `LogWarning(ex)` que já
  existe (importação e middleware) mostra o detalhe sem mudar o texto do log.
- `IsMissingRate` substitui o `StartsWith`. É propriedade, e não subclasse, porque o
  `Assert.Throws<DomainException>` do xUnit exige o tipo exato e uma subclasse quebraria os testes de
  lacuna que já existem. No P1 só a lacuna de CDI de `Position` a marca, para nenhum texto mudar; no P3,
  também as de IPCA (B2 a B4).
- `MarketData.TryGetProjectedIpca` passa a devolver a falha como `DomainException?`, e não como texto,
  para levar mensagem e detalhe juntos.

**D-2. O envelope.** `ApiResponse<T>` ganha `Fields` (`IReadOnlyList<string>`, nunca nulo), depois de
`Data`. As fábricas de erro recebem `logDetail` e `fields` opcionais, e há `BadRequest(DomainException)`,
que copia mensagem, campos e detalhe. Os casos de uso trocam `BadRequest(ex.Message)` por
`BadRequest(ex)`.

**D-3. O detalhe vai para o log num ponto só.** Uma classe base não genérica `ApiResponse`, só com
`LogDetail` marcado com `[JsonIgnore]`, permite que um filtro de resultado da Api
(`ErrorDetailLoggingFilter`) registre `Resposta {StatusCode}: {Detail}` em nível Information. A
alternativa, um logger em cada caso de uso, mudaria oito construtores e todos os testes deles. A base
é `abstract`, com construtor protegido, e não declara os campos do envelope para não mudar a ordem do
JSON. O que sai fora do MVC (middleware) já é coberto pelo `ToString()` da D-1. O detalhe só leva id, data, chave de
configuração e número: **nunca texto digitado pela pessoa**, que permitiria forjar linha de log.

**D-4. Datas, meses e números não dependem da cultura do processo.** Um helper público do Domain,
`Common/PtBrText` (público porque a B6 é montada na Application), formata o dia (`dd/MM/yyyy`, cultura invariante), o mês ("junho de 2019", com os doze nomes
numa lista) e o número com ponto de milhar (`NumberFormatInfo` próprio). `new CultureInfo("pt-BR")` não é
usado: num contêiner sem ICU ele devolveria os meses em inglês.

**D-5. Início da série.** A constante 2020-01-01 sai de `ImportIndexRatesUseCase` para
`IndexRate.SeriesStart`, no domínio, usada pelos dois. O texto "Só temos... a partir de" é escolhido
**só nos pontos que hoje já lançam exceção**:

- CDI (C6): `from` anterior a `Calendar.CoverageStart`, logo antes da chamada ao calendário que hoje
  falha, e em `NoPublishedRate`. O mês do texto é o de `CoverageStart`, que em produção é 01/2020.
- IPCA (C7): mês sem cotação anterior a `SeriesStart`, e em `NoPublishedRate` com `from` antes dele.

Não há validação nova. `/monthly` sem nenhuma cotação responde 200 com lista vazia mesmo com `from`
antes de 2020, e IPCA com cotação gravada antes de 2020 continua 200.

**D-6. Erro de um investimento da carteira.** No resumo e na projeção por título, o `PositionProjector`
captura toda `DomainException` de `Project` e a relança com `Não foi possível calcular o investimento
"{nome}".` antes do texto original, mantendo os campos e pondo o id do depósito no detalhe. Vale também
para o estouro numérico, que hoje derruba o consolidado sem dizer qual título o causou. O estouro da soma, em
`PortfolioSummary.Create`, não é de um investimento só e sai sem nome.

**D-7. O que entra em `fields`.** Os campos do pedido que causaram o erro, como diz a RN-21.

- Dado que falta na API não é causado por um campo: cotação ausente (B1 a B4, C8, C9, C12) e calendário
  vazio (B9) têm lista vazia, mesmo quando a mensagem sugere outra data.
- Resultado grande demais, 404 por rota, 409, 429 e erro do corpo inteiro: lista vazia.
- Regra do período (ordem, vazio, limite, sem cotação publicada no período): `from` e `to`.
- Vencimento antes da emissão: só `maturityDate`, que é o campo de que o texto fala e onde o front já
  mostra o erro (DP-1, decidida pelo Matheus em 21/12/2026).
- 404 do `POST /api/positions`: `assetId`, porque o id veio no corpo.
- Parâmetro de rota ou de query também entra (`id`, `indexType`, `referenceDate`, `from`, `to`).

**D-8. Model binding.** A fábrica sai do `Program.cs` para `Api/Errors/InvalidModelStateResponse`. O nome
do campo é a chave do ModelState sem `$.`, em camelCase, e só conta se estiver na tabela de rótulos
abaixo. Uma chave desconhecida vira o texto do corpo inteiro, sem campo. `indexType` tem dois textos: se
for parâmetro da rota (`RouteData.Values`), usa a C1; se vier do corpo, D1 ou D2.

**D-9. `Sgs:BaseUrl`.**

- Lido e validado no `Program.cs`, no molde de `RateLimiting:WritesPerMinute`. Ausente: Banco Central.
  Presente e inválido, inclusive vazio: mensagem em `Console.Error` e exit 1, mesmo com a importação
  desligada.
- Válido é URL absoluta `http` ou `https`. A checagem do esquema é obrigatória: no Linux, `/caminho` vira
  uma URI absoluta `file://`. O valor é normalizado para terminar em `/`, sem query nem fragmento: sem
  isso o `HttpClient` descartaria o último trecho de `http://fake:8080/sgs`.
- Usuário e senha na URL também são descartados: o `HttpClient` não os envia, mas o log Information dele
  grava o endereço inteiro (I-1 da revisão da implementação, 22/12/2026).
- A mensagem de erro não repete o valor recebido, que pode ter credencial.
- `AddInfrastructure` recebe um `Uri?` opcional; nulo usa `SgsIndexRateProvider.BaseAddress`.

**D-10. Data fora do calendário (A17, B7, C6), sem mudar o que é aceito.** O fim do intervalo é
exclusivo: 01/01/2051 é aceito hoje, e uma checagem nova da data daria 400 onde há 200. Por isso:

- o calendário lança a B7 sem campo, com o texto atual no detalhe;
- `Position.Project` envolve a chamada que já existe a `BusinessDaysBetween` e relança com
  `referenceDate` em `fields`;
- `IndexAccumulation` escolhe a C6 antes da chamada, pela mesma condição que hoje falha (D-5);
- `EnsureCovers` recebe o campo no lugar da descrição e lança a A17.

## Inventário das mensagens

"Log" é o detalhe que sai da mensagem. `{...}` é valor variável. Nenhum status muda, salvo nas linhas
A20, A21, D9 e nos casos da seção "Correções do QA".

### A. Cadastro e alteração de investimento e depósito

| # | Status | Texto atual | Texto novo | `fields` | Log |
|---|---|---|---|---|---|
| A1 | 400 | Name deve ser não vazio e ter até 120 caracteres. | Informe um nome com até 120 caracteres. | `name` | |
| A2 | 400 | Issuer deve ser não vazio e ter até 120 caracteres. | Informe um banco ou emissor com até 120 caracteres. | `issuer` | |
| A3 | 400 | Rate deve ser maior que zero. | A taxa precisa ser maior que zero. | `rate` | |
| A4 | 400 | Rate deve ser no máximo 500 para títulos indexados a Cdi. | A taxa pode ser no máximo 500% do CDI. | `rate` | |
| A5 | 400 | Rate deve ser no máximo 100 para títulos indexados a PreFixed. | A taxa pode ser no máximo 100% ao ano. | `rate` | |
| A6 | 400 | Rate deve ser no máximo 100 para títulos indexados a Ipca. | A taxa pode ser no máximo 100% ao ano acima da inflação (IPCA). | `rate` | |
| A7 | 400 | Rate deve ter no máximo 6 casas decimais. | A taxa pode ter no máximo 6 casas decimais. | `rate` | |
| A8 | 400 | MaturityDate deve ser posterior a IssueDate. | O vencimento precisa ser depois da emissão. | `maturityDate` (DP-1) | |
| A9 | 400 | Não é possível alterar IssueDate ou MaturityDate de um título com aportes. | Este investimento tem depósitos, então a emissão e o vencimento não podem mudar. | `issueDate`, `maturityDate` | |
| A10 | 400 | AssetType inválido: {valor}. | Escolha o tipo do investimento: CDB, LCI, LCA ou Tesouro. | `assetType` | |
| A11 | 400 | IndexType inválido: {valor}. | Escolha como o investimento rende: CDI, inflação (IPCA) ou taxa fixa. | `indexType` | |
| A12 | 400 | Título possui aportes e não pode ser removido. | Este investimento tem depósitos e não pode ser excluído. | vazia | |
| A13 | 400 | InvestedAmount deve ser maior que zero. | O valor do depósito precisa ser maior que zero. | `investedAmount` | |
| A14 | 400 | InvestedAmount deve ser menor que 10000000000000000. | O valor do depósito precisa ser menor que R$ 10.000.000.000.000.000. | `investedAmount` | |
| A15 | 400 | InvestedAmount deve ter no máximo 2 casas decimais. | O valor do depósito pode ter no máximo 2 casas decimais. | `investedAmount` | |
| A16 | 400 | ApplicationDate deve estar entre a emissão e o vencimento do título. | A data do depósito precisa estar entre a emissão ({dd/mm/aaaa}) e o vencimento ({dd/mm/aaaa}) do investimento. | `applicationDate` | |
| A17 | 400 | Data de aporte {ISO} fora do período coberto pelo calendário ({ISO} a {ISO}). | A data do depósito precisa estar entre {01/01/2020} e {31/12/2050}. | `applicationDate` | texto atual |
| A18 | 404 | Título com id {guid} não encontrado. | Não encontramos este investimento. | vazia; `assetId` no `POST /api/positions` | texto atual |
| A19 | 409 | O título foi alterado por outra requisição. Consulte-o de novo e repita a operação. | Este investimento mudou enquanto você fazia a alteração. Abra-o de novo e repita. | vazia | |
| A20 | 400 (era 201 ou 500) | | O nome tem um caractere que não pode ser usado. Digite de novo. | `name` | |
| A21 | 400 (era 201 ou 500) | | O banco ou emissor tem um caractere que não pode ser usado. Digite de novo. | `issuer` | |

### B. Projeção e resumo

As linhas B1 a B4, B7 e B8, no resumo e na projeção por título, vêm depois de `Não foi possível calcular o
investimento "{nome}".` (D-6), e o log ganha `Depósito {guid}`.

| # | Status | Texto atual | Texto novo | `fields` | Log |
|---|---|---|---|---|---|
| B1 | 400 | Cotação de CDI ausente para {ISO}. + dica da importação | Não temos a cotação do CDI de {dd/mm/aaaa}. Escolha uma data até esse dia. | vazia | texto atual, com `IndexRatesImport:Enabled` |
| B2 | 400 | Cotação de IPCA ausente para {aaaa-mm}. | Não temos a inflação (IPCA) de {mês de aaaa}. Escolha uma data até {dd/mm/aaaa}: a maior entre o dia 1 do mês que falta e a data do depósito. | vazia | texto atual, com a dica da importação |
| B3 | 400 | Não há cotação de IPCA publicada para estimar a projeção. | Ainda não temos a inflação (IPCA). Tente de novo mais tarde. | vazia | texto atual, com a dica |
| B4 | 400 | A projeção futura do IPCA exige os 12 meses de {aaaa-mm} a {aaaa-mm}; há {n}, falta {aaaa-mm}. | Para estimar a inflação (IPCA) que ainda não saiu, precisamos dos últimos 12 meses, e falta a de {mês de aaaa}. | vazia | texto atual, com a dica |
| B5 | 400 | A data de referência não pode ser anterior à data de aporte. | A data escolhida é anterior ao depósito, feito em {dd/mm/aaaa}. Escolha uma data a partir desse dia. | `referenceDate` | |
| B6 | 400 | A data de referência padrão ({ISO}, {origem}) é anterior à data de aporte ({ISO}). Informe referenceDate. | Este depósito começa em {dd/mm/aaaa}. Escolha uma data a partir desse dia. | `referenceDate` | texto atual |
| B7 | 400 | Data {ISO} fora do período coberto pelo calendário ({ISO} a {ISO}). | Só calculamos datas entre {01/01/2020} e {31/12/2050}. Escolha outra data. | `referenceDate` | texto atual |
| B8 | 400 | O fator de crescimento está fora do intervalo representável. | O resultado é grande demais para ser calculado. | vazia | texto atual |
| B9 | 400 | O calendário precisa de ao menos um feriado para definir o período coberto. | Não conseguimos concluir agora, porque falta o calendário de feriados. Tente de novo mais tarde. | vazia | texto atual |
| B10 | 404 | Posição com id {guid} não encontrada. | Não encontramos este depósito. | vazia | texto atual |
| B11 | 404 | Título vinculado à posição {guid} não encontrado. | Não encontramos o investimento deste depósito. No resumo: Não encontramos o investimento de um dos depósitos. | vazia | texto atual |

B1 e B2 dizem "até" porque o fim é exclusivo: a data que falta (B1), ou o dia 1 do mês que falta (B2),
ainda serve, e qualquer data depois falha. Na B2, se o mês que falta é o do próprio depósito, o dia 1
seria anterior a ele e levaria à B5, então a data mostrada é a do depósito: depósito em 15/04/2026 sem o
IPCA de abril dá "Escolha uma data até 15/04/2026.". B4 não diz "datas futuras" porque também sai com data passada no mês de
hoje. B9 sai também no `POST /api/positions`.

B7 vale quando a data de fim está fora do calendário. O consolidado pode falhar pelo vencimento de um
investimento, e não pela data pedida (L-07, item c): o nome vem na frase da D-6.

### C. CDI e inflação

| # | Status | Texto atual | Texto novo | `fields` | Log |
|---|---|---|---|---|---|
| C1 | 400 | Só há cotação para CDI e IPCA. | Só temos cotações do CDI e da inflação (IPCA). | `indexType` | |
| C2 | 400 | O valor do campo 'indexType' é inválido. | igual à C1 | `indexType` | |
| C3 | 400 | A data inicial não pode ser posterior à data final. | A data inicial não pode ser depois da data final. | `from`, `to` | |
| C4 | 400 | O período de {ISO} a {ISO} está vazio: no CDI a data final não entra no acumulado, então to precisa ser posterior a from. | No CDI, a data final precisa ser depois da data inicial. | `from`, `to` | texto atual |
| C5 | 400 | O período não pode passar de 120 meses: com início em {ISO}, a data final vai até {ISO}. | O período pode ter no máximo 10 anos. Começando em {dd/mm/aaaa}, a data final vai até {dd/mm/aaaa}. | `from`, `to` | texto atual |
| C6 | 400 | Data {ISO} fora do período coberto pelo calendário (...), com `from` antes de 2020 | Só temos o CDI a partir de {janeiro de 2020}. | `from` | texto atual |
| C7 | 400 | Cotação de IPCA ausente para {aaaa-mm}, antes de 2020 | Só temos a inflação (IPCA) a partir de {janeiro de 2020}. | `from` | texto atual |
| C8 | 400 | Cotação de CDI ausente para {ISO}. | Não temos a cotação do CDI de {dd/mm/aaaa}. Escolha outro período. | vazia | texto atual |
| C9 | 400 | Cotação de IPCA ausente para {aaaa-mm}. | Não temos a inflação (IPCA) de {mês de aaaa}. Escolha outro período. | vazia | texto atual |
| C10 | 400 | Não há cotação de CDI publicada no período de {ISO} a {ISO}. | Não há cotação do CDI entre {from} e {to − 1 dia}. Escolha outro período. Se for um dia só: Não há cotação do CDI em {dd/mm/aaaa}. Escolha outro período. | `from`, `to` | texto atual |
| C11 | 400 | Não há cotação de IPCA publicada no período de {ISO} a {ISO}. | Ainda não temos a inflação (IPCA) entre {dd/mm/aaaa} e {dd/mm/aaaa}. Escolha outro período. Se `from` e `to` são do mesmo mês: Ainda não temos a inflação (IPCA) de {mês de aaaa}. Escolha outro período. | `from`, `to` | texto atual |
| C12 | 400 | igual à C10 ou à C11, com o banco sem nenhuma cotação do indexador | Ainda não temos cotações do CDI. Tente de novo mais tarde. / Ainda não temos a inflação (IPCA). Tente de novo mais tarde. | vazia | texto atual |

C10 mostra o último dia incluído, `to` − 1 dia, porque no CDI a data final não entra. As datas saem em
`dd/mm/aaaa`, e com `to` = `from` + 1 dia o texto é o de um dia só. Com `from` antes do início da série, C6 e C7
valem no lugar de C10, C11 e C12. B7, B8 e B9 também saem destas rotas, a B7 sem campo.

### D. Pedido inválido e erros do framework

| # | Status | Texto atual | Texto novo | `fields` |
|---|---|---|---|---|
| D1 | 400 | O campo '{campo}' é obrigatório. | Informe {rótulo}. | o campo |
| D2 | 400 | O valor do campo '{campo}' é inválido. | Confira {rótulo}: o valor enviado não é válido. | o campo |
| D3 | 400 | O corpo da requisição está ausente ou malformado. / Requisição inválida. | Não conseguimos ler os dados enviados. Confira e tente de novo. | vazia |
| D4 | 404 | Recurso não encontrado. | Não encontramos o que você procura. | vazia |
| D5 | 405 | Método HTTP não permitido para este recurso. | Esta operação não está disponível. | vazia |
| D6 | 415 | Tipo de conteúdo não suportado. Envie o corpo como application/json. | Não reconhecemos o formato dos dados enviados. | vazia |
| D7 | outros | Não foi possível processar a requisição. | Não foi possível concluir o pedido. | vazia |
| D8 | 429 | Limite de {n} escritas por minuto atingido. Tente novamente em instantes. | Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo. | vazia |
| D9 | 413 (era 500) | Ocorreu um erro interno. | Os dados enviados são grandes demais. | vazia |

Com mais de um campo errado, as frases são unidas por espaço, como hoje, e `fields` traz todos, sem
repetição. Frases e `fields` saem na ordem da lista de rótulos abaixo, e não na do ASP.NET Core: a data
inicial vem sempre antes da final (decisão do Matheus em 22/12/2026). A `indexType` inválida na rota usa a C1. A dica do `application/json` vai para o README.

Rótulos (D1 e D2): `name` o nome · `issuer` o banco ou emissor · `assetType` o tipo do investimento ·
`indexType` como o investimento rende · `rate` a taxa · `issueDate` a data de emissão · `maturityDate` a
data de vencimento · `assetId` o investimento · `investedAmount` o valor do depósito · `applicationDate`
a data do depósito · `referenceDate` a data · `from` a data inicial · `to` a data final · `id` o código.

### E. Exceções que não chegam a uma resposta 4xx

- Ficam como estão, porque só aparecem no log da importação, na semente ou por erro de programação: as
  de `Holiday` e `IndexRate`, "A base da potência deve ser positiva.", "O prazo decorrido não pode ser
  negativo.", "O título informado não corresponde a esta posição." e "A data final não pode ser anterior
  à data inicial." (calendário).
- Mudam por terem termo em inglês ou data em ISO, para não vazarem se um dia escaparem:
  "Asset é obrigatório." vira "O investimento é obrigatório."; "IndexType não suportado: {x}." vira "Não
  sabemos calcular este tipo de rendimento."; "Cotação duplicada de Cdi para {ISO}." vira "Há uma cotação
  repetida." As duas últimas levam o texto atual no detalhe.

## Contrato resultante

```json
{
  "statusCode": 400,
  "success": false,
  "message": "Este investimento tem depósitos, então a emissão e o vencimento não podem mudar.",
  "data": null,
  "fields": ["issueDate", "maturityDate"]
}
```

## Implementação em passos

Cada passo começa pelo teste. Ao final de cada um: `dotnet build` sem warning e `dotnet test` verde, sem
queda de contagem.

### Testes existentes que mudam

Podem mudar **só** as asserções de texto de mensagem, para o texto do inventário: as que comparam
`message`, `response.Message` ou `exception.Message` com um texto das tabelas A a E, em Domain,
Application, Infrastructure (`AssetConcurrencyTests`) e Api. Mudam também de sentido:

| Teste | Passa a exigir |
|---|---|
| `GetPortfolioSummaryUseCaseTests`, os dois 404 que exigem o id do depósito (linhas 469 e 619) | O texto da B11 e o id no `LogDetail` |
| `Cotacao_de_cdi_ausente_identifica_a_posicao_e_lembra_da_importacao`, `Ultima_cotacao_de_cdi_tres_dias_uteis_antes_de_hoje_retorna_400_com_a_posicao...` (`GetPortfolioSummaryUseCaseTests`), `Cotacao_de_cdi_ausente_retorna_400_citando_a_posicao...` (`GetAssetProjectionUseCaseTests`) e `Cotacao_de_cdi_ausente_lanca_domain_exception_com_a_posicao...` (`PositionProjectorTests`) | O nome do investimento na mensagem; o id e a chave da importação no detalhe |
| `GetPositionProjectionUseCaseTests`, linhas 347 e 369 (data padrão) | O texto da B6; a data padrão e a origem no `LogDetail` |
| `BusinessDayCalendarTests`: `EnsureCovers_fora_do_periodo...` e as duas `Contagem_com_...cita_a_data_enviada...` | A data informada no `Detail` |
| `MarketDataTests`, linhas 317, 337 e 353 (`failure`) e 212 (duplicada); `PositionTests`, linha 298 (o "99") | O texto novo em `Message` e o atual em `Detail` |
| `BusinessDayCalendarTests`, linha 143 (`IsBusinessDay_fora_da_cobertura_cita_a_data_enviada...`) | A data informada no `Detail` |
| `MarketDataLoaderTests`, linhas 202 e 221 (`failure` como mensagem do `Assert.True`) | `failure?.Message`, para compilar |
| `GetPositionProjectionUseCaseTests`, linhas 194 a 211 e 703 a 718 | O texto da B1; a dica da importação no `LogDetail` |
| `IndexAccumulationCdiTests`, linhas 211 a 223, `IndexAccumulationIpcaTests`, linhas 202 a 214, e `IndexAccumulatedEndpointTests`, linhas 99 a 111 | O texto da C12, e não o da C10 ou da C11: o banco está vazio |
| `PositionProjectionFlowTests`, linhas 63 a 72 | O texto da B8 na rota do depósito e, com o nome do investimento na frente, nas outras duas |

O nome de um teste que descreva o texto antigo pode ser ajustado. Asserção de status, de valor ou de
quantidade não muda. Se outra quebrar, o implementador para e reporta.

### Passos

**P1. Campos e detalhe, do domínio ao envelope (Sonnet).** `DomainException`, `ApiResponse`
(D-1 a D-3), o filtro, os casos de uso com `BadRequest(ex)` e os `fields` nas exceções que
já existem. O `StartsWith` é trocado por
`IsMissingRate`. Nenhum texto muda. Os `fields` do
calendário (A17, B7, C6) ficam para o P2 e o P3. Testes 1 a 6.

**P2. Textos de investimento e depósito (Sonnet).** Tabela A, o `PtBrText` (D-4) e a
mudança de `EnsureCovers` (D-10, por causa da A17). Testes 7 e 8.

**P3. Textos de projeção e de indexadores (Sonnet).** Tabelas B, C (menos a C2) e E,
D-5, D-6, o resto da D-10 e a nova assinatura de `TryGetProjectedIpca`. Testes 9 a 13.

**P4. Textos da Api e trava contra regressão (Sonnet).** Tabela D, a C2 (controller e
model binding), D-8 e o verificador. Testes 14 a 18.

**P5. `Sgs:BaseUrl` (Sonnet).** D-9. Testes 19 a 21.

**P6. Documentação (Haiku).** `README.md` (o envelope com `fields`, a regra de não decidir pelo texto, o
detalhe no log, o `application/json` do 415 e `Sgs:BaseUrl`), `FixedIncome.Api.http` (um pedido com erro
de campo e um da RN-06) e a conferência final de que a `ESPECIFICACAO.md` bate com o implementado.

## Testes

1. `DomainException` sem campos tem lista vazia; `ToString()` traz o detalhe quando houver.
2. Sucesso, criação e erro sem campo devolvem `fields` vazia no JSON, nunca `null`.
3. `LogDetail` não aparece no JSON nem no `swagger.json`.
4. O filtro registra o detalhe de uma resposta com ele e nada numa sem ele.
5. A exceção que escapa do caso de uso sai pelo middleware com `fields`, e o log mostra o detalhe.
6. `swagger.json`: todo schema de envelope tem exatamente `statusCode`, `success`, `message`, `data` e
   `fields` (array de string, `nullable: true` como toda referência hoje). Os testes de contrato existentes
   passam sem alteração.
7. Cada linha da tabela A, com texto exato, `fields` e status, por HTTP quando a rota alcança o caso.
8. `PtBrText`: os doze meses e o ponto de milhar, com a cultura do processo em `en-US` e na invariante.
9. Cada linha da tabela B, com texto exato, `fields` e status. A B2 com o mês que falta igual ao do
   depósito e posterior a ele. O id, a data em ISO e a chave de configuração
   aparecem no detalhe registrado, conferido por HTTP em pelo menos B1 e A18.
10. No resumo com dois investimentos, a falha de um cita o nome dele e não o id do depósito.
11. Cada linha da tabela C, com texto exato, `fields` e status. A C10 com período de um dia, de dois e de
    mais dias; a C11 com um dia, com um mês inteiro e com dois meses. Fronteira da D-10: com vencimento depois de
    2051, `referenceDate` = 01/01/2051 continua 200 e 02/01/2051 dá 400 com a B7.
12. Início da série: `from` em 31/12/2019 dá a C6 e a C7; em 01/01/2020 não dá. Com o período inteiro
    antes de 2020, também. `/monthly` sem nenhuma cotação e `from` antes de 2020 continua 200.
13. As mudanças da seção E.
14. Cada linha da tabela D, com texto exato, `fields` e status; dois campos errados no mesmo pedido. A D7
    não tem rota que a alcance: é testada na função que escolhe o texto pelo status.
15. Chave do ModelState em PascalCase, camelCase e com `$.` dá o mesmo nome em `fields`.
16. O verificador, em `tests/FixedIncome.Api.Tests/ErrorMessageRules.cs`, acusa GUID, data ou mês em ISO,
    chave de configuração, nome composto em PascalCase ou camelCase, os nomes simples dos pedidos, dos
    parâmetros das actions e dos enums (`Rate`, `rate`, `Cdi`, `from`, `id`...), lidos por reflexão, e os
    termos "HTTP" e "application/json". Diferencia maiúsculas: "CDI" passa, `Cdi` não. Só o nome em
    `o investimento "…".` da D-6 é ignorado; outro texto entre aspas é verificado.
17. O verificador acusa cada mensagem antiga do inventário com termo técnico, numa lista fechada (`Theory`
    permanente): A1 a A9, A10, A11, A13 a A18, B1, B2, B4, B6, B7, B10, B11, C2, C4 a C11, D1 e D2 com
    campo, D5 e D6. É a prova de que ele falha com uma mensagem antiga. As demais (A12, A19, B3, B5, B8,
    B9, C1, C3, D3, D4, D7 e D8) só tinham jargão e ficam presas pelo texto exato.
18. Os clientes do `ApiTestBase` (`Client` e `CreateClient()`) passam todo 4xx pelo verificador, sem
    consumir o corpo. Qualquer teste da Api, atual ou futuro, que receba uma mensagem técnica falha. Um
    teste prova a ligação com um caso de uso falso que devolve uma mensagem antiga.
19. Sem `Sgs:BaseUrl`, o cliente aponta para `https://api.bcb.gov.br/`. Com ela, com e sem barra final, com
    caminho e com query, a consulta vai para o endereço configurado.
20. Um servidor HTTP local, no papel do SGS, responde às séries 12 e 433; a importação grava as cotações
    dele.
21. Processo real, no molde de `MissingConnectionStringStartupTests`: `abc`, `ftp://x`, `/caminho` e
    vazio terminam com exit 1 e mensagem que cita `Sgs:BaseUrl`, sem pilha.

## Achados da revisão da spec (21/12/2026)

`revisor-arquitetura`: reprovada com 2 bloqueantes, 7 importantes e 8 menores. Todos incorporados:

- B-1: `IsMissingRate` no lugar da subclasse (D-1). B-2 e I-6: a tabela de testes que mudam.
- I-1: D-10. I-2: `PtBrText` público. I-3: os textos de A17, B1, B2, B4, B7, C6, C7 e C10, e a C12.
- I-4: B9 no `POST /api/positions`. I-5: D-7. I-7: testes 16 a 18.
- M-1 a M-8: D-1, D-3, D-6, D-8, D-9 e testes 6, 9, 11, 14 e 16.

Segunda revisão, no mesmo dia: aprovada, 0 bloqueantes, 2 importantes e 4 menores. Incorporados o I-2
(testes que mudam) e os menores M-1, M-2 e M-4. Aprovados pelo Matheus no mesmo dia, por
mudarem texto já aprovado:

- I-1: a data da B2 não pode cair antes do depósito, quando falta o mês do próprio depósito.
- M-3: a C11 com o período num mês só cita o mês, em vez de repetir a data.

## Correções do QA (22/12/2026)

O Matheus decidiu corrigir na própria F16 os seis bugs do `docs/QA-F16.md`, que já existiam na `main`, e
depois o NOVO-2 do `docs/QA-F16-correcoes.md` (D-16) e o cancelamento da importação (D-17). São a única exceção
a "nenhum status muda". Os textos A20, A21 e D9 e o uso da D3 e da D7 abaixo foram aprovados
por ele.

**D-11. O limite de tempo cobre o corpo do SGS (BUG-4).** Hoje o limite por tentativa (10 s) e o total (30 s)
do handler de resiliência só valem até o cabeçalho, porque o corpo é lido sem `CancellationToken` ou depois do
pipeline. `SgsNonJsonResponseHandler` passa a ler o corpo inteiro com o token da tentativa, em **toda** resposta:
um 404 ou 500 que não termina o corpo prende do mesmo jeito. Estourou o tempo, é falha como as outras:
tenta de novo, registra "Falha ao importar as cotações de ..." e o ciclo seguinte roda.

Como os limites passam a cobrir o corpo, sobem para 30 s por tentativa e 120 s no total (decisão do Matheus em
22/12/2026): a importação roda em segundo plano, e uma falha só tenta de novo 6 horas depois. A janela de
amostragem do circuit breaker vai de 30 para 60 s, o mínimo que o handler aceita (o dobro do limite por
tentativa). O resto do handler fica no padrão. Os testes usam limites curtos; um deles confere os valores
configurados, sem esperar.

**D-12. Campo obrigatório ausente (BUG-5, RA4).** Nos três pedidos, os campos de valor (`rate`, `issueDate`,
`maturityDate`, `assetId`, `investedAmount`, `applicationDate`) ficam anuláveis no DTO, com `[Required]` no
parâmetro do record. O model binding junta todos os que faltam e a resposta é a D1 de cada um, na ordem dos
rótulos. `null` conta como ausente. Consequências:

- `{}` cita os sete campos no `POST /api/assets`, os cinco no `PUT` e os três no `POST /api/positions`;
- a checagem vem antes da busca do investimento: pedido incompleto com id que não existe dá 400, e não 404;
- com um valor de tipo errado no corpo, a leitura para nele e os ausentes só aparecem no pedido seguinte, como
  já acontecia com dois tipos errados (O-2 da validação);
- o `swagger.json` não muda. O Swashbuckle não lê o `[Required]` do parâmetro e marcaria os campos como
  `nullable: true`: um filtro de schema os mantém como hoje.

**D-13. Um nome de enum por vez (BUG-6).** `assetType` e `indexType` do corpo só aceitam o nome de um valor do
enum, sem diferenciar maiúsculas, como hoje. Lista (`"Lci,Lca"`) e número em texto (`"1"`, `"+1"`) dão A10 ou
A11. Número JSON (`1`) dá a D2 com o campo, como hoje. Espaço em volta do nome continua aceito, para não mudar
mais do que o pedido. A rota `{indexType}` não muda.

**D-14. Caracteres de `name` e `issuer` (BUG-3, RA2, RA8, RB2).** No domínio, no cadastro e na alteração:

- recusados (A20 e A21): os de controle (categoria Cc, que inclui o nulo, a tabulação e as quebras de linha),
  U+2028 e U+2029, e os que mudam a direção do texto (propriedade Bidi_Control: U+061C, U+200E, U+200F,
  U+202A a U+202E, U+2066 a U+2069);
- texto só com espaços e caracteres invisíveis conta como vazio e dá a A1 ou a A2, como o vazio hoje. São
  invisíveis: os de formato (categoria Cf), os da propriedade Unicode Default_Ignorable_Code_Point (U+034F,
  U+115F, U+1160, U+17B4, U+17B5, U+180B a U+180F, U+2065, U+3164, U+FE00 a U+FE0F, U+FFA0, U+FFF0 a U+FFF8 e
  U+E0000 a U+E0FFF, além dos que já são Cf) e U+2800 (lista completada depois da reexecução do QA, RC-2);
- emoji composto continua aceito: U+200D, U+FE0F e as bandeiras com caracteres de etiqueta não são recusados
  no meio de um texto visível;
- a ordem é vazio ou longo demais (A1, A2) e depois o caractere (A20, A21);
- a regra só vale na entrada. Investimento já gravado é lido, projetado e recebe depósito como antes. Só o
  `PUT` dele pede a correção do nome.

**D-15. Corpo que não dá para ler (BUG-1, BUG-2).** O `ExceptionHandlingMiddleware` trata
`BadHttpRequestException`: 413 com a D9, 408 com a D7 e o resto como 400 com a D3. `DecoderFallbackException`
(bytes que não batem com o charset declarado) dá 400 com a D3. O tamanho de pedaço `chunked` que não cabe num
`int` chega do Kestrel como `IOException` com `OverflowException` por dentro, e não como
`BadHttpRequestException`: também dá 400 com a D3 (NOVO-1 da reexecução do QA). Sempre no envelope, com `fields` vazia. São erros
de quem chama: vão ao log em Information, e não como erro da API. UTF-16 válido continua aceito.

**D-16. `Content-Type` com parâmetro vazio (NOVO-2, decisão do Matheus em 22/12/2026).** Com `charset=`, `x=` ou
`boundary=` no fim do cabeçalho, o ASP.NET Core lança `ArgumentOutOfRangeException` ao procurar o charset, já
dentro da leitura do corpo, e a API respondia 500. Passa a responder 415 com a D6, no envelope e com `fields` vazia.

- O cabeçalho é julgado antes da leitura do corpo, no leitor de JSON, com o mesmo interpretador que falharia
  (`MediaType`), e só com o texto do cabeçalho. O middleware **não** captura `ArgumentOutOfRangeException`: a de
  qualquer outra origem continua 500 e vai ao log como erro.
- Nada que é aceito hoje muda: `charset` sem `=`, `charset=;`, `charset=; x=`, `x=;`, `charset=utf-8; x=` e
  `x=; y=`. Uma regra de texto do tipo "termina em =" recusaria algumas dessas.
- `multipart/form-data; boundary=` continua 400 com a D3, e um `GET` com o cabeçalho malformado continua 200: não
  passam pelo leitor de JSON.
- Sem corpo, o `POST` e o `PUT` com o cabeçalho malformado passam de 400 (D3) para 415 (D6): o cabeçalho é julgado
  antes de se ver que não há corpo.

**D-17. Cancelamento da importação (decisão do Matheus em 22/12/2026).** O `stoppingToken` do job vai ao caso de
uso, ao provedor e à consulta HTTP. Desligar a API no meio encerra logo, inclusive durante a espera entre
tentativas:

- o cancelamento pedido pelo desligamento sobe sem virar "Falha ao importar" nem "Falha inesperada". Estouro do
  limite de tempo do SGS continua sendo falha, com log;
- nada é gravado pela metade: a série só é gravada depois de buscada inteira, num único comando SQL. Se o CDI já
  tinha sido gravado e o cancelamento veio no IPCA, o CDI fica, e a próxima partida busca o que falta.

### Passos das correções

Cada um começa pelo teste, visto falhando.

- **P7 (Sonnet).** D-11. Testes 22 e 23.
- **P8 (Sonnet).** D-12 e D-13. Testes 24 a 26.
- **P9 (Sonnet).** D-14. Testes 27 e 28.
- **P10 (Sonnet).** D-15. Testes 29 e 30.
- **P11.** README, `FixedIncome.Api.http` se citar algum caso, e ROADMAP.
- **P12 (Sonnet).** D-16. Teste 31.
- **P13 (Sonnet).** D-17. Testes 32 e 33.
- **P14.** RN-21, ROADMAP, README e `VALIDACAO-F16.md`.

### Testes das correções

22. O handler, com um corpo que nunca termina, em 200 e em 404 ou 500, para quando o token é cancelado. Pelo
    cliente registrado em `AddInfrastructure`, com limites curtos, a consulta tenta de novo e termina em falha; se
    a segunda tentativa responde bem, devolve as cotações.
23. O job, com um SGS que não termina o corpo no primeiro ciclo: registra a falha e importa no segundo, sem
    reiniciar.
24. Cada campo obrigatório ausente, um a um, no `POST` e no `PUT` de investimento e no `POST` de depósito, e `{}`
    nos três: 400, texto e `fields` exatos. O mesmo com `null`. Pedido incompleto com id inexistente: 400. Nada é
    gravado.
25. O `swagger.json` dos três pedidos é igual ao de antes, campo a campo.
26. `assetType` e `indexType` com lista, lista do mesmo nome, número em texto, com sinal e número JSON: 400 com o
    campo. Cada nome válido, em maiúsculas e minúsculas, continua 201.
27. `name` e `issuer`, no cadastro e na alteração, com cada grupo recusado e as bordas dos intervalos: texto e
    `fields` exatos. Só invisíveis: A1 e A2. Emoji composto (família, bandeira, tom de pele, coração com
    seletor), acento combinado e texto em outro alfabeto: aceitos. Por HTTP, `\u0000` dá 400 e não 500.
28. Investimento gravado por SQL com quebra de linha e U+202E no nome: listado, lido, projetado e com depósito
    aceito.
29. No Kestrel real (o servidor de teste não aplica esses limites): corpo acima de 30 MB dá 413, corpo que para
    de chegar dá 408 e `chunked` malformado dá 400, com texto e envelope exatos.
30. `charset=utf-16` com bytes inválidos dá 400 com a D3 nas três rotas; o mesmo pedido em UTF-16 válido dá
    201. Outra exceção continua dando 500 e indo ao log como erro.

31. Nas três rotas de escrita, `charset=`, `charset= `, `x=`, `boundary=` e `x=1; y=` dão 415 com a D6 e `fields`
    vazia, com e sem corpo. As formas aceitas da D-16 continuam aceitas; `multipart/form-data; boundary=` continua 400 e o `GET`,
    200. `ArgumentOutOfRangeException` de outra origem continua 500 com log de erro.
32. Job parado durante uma consulta que não termina, e durante a espera entre tentativas: encerra em pouco tempo,
    sem log de falha e sem cotação gravada. Com o CDI já gravado e o cancelamento no IPCA, o CDI fica inteiro.
33. Estouro do limite de tempo, sem desligamento, continua registrado como falha.

Testes existentes podem mudar só onde afirmam o comportamento corrigido aqui. Cada um é listado no relatório
do passo.

## Critérios

São os do ROADMAP, seção F16, marcados só com evidência em `docs/VALIDACAO-F16.md`.

## Decisões para o Matheus

Fechadas em 21/12/2026:

- **DP-1.** `fields` do vencimento antes da emissão (A8): só `maturityDate`.
- **DP-2.** Inventário de textos aprovado, com ajuste na C10 (último dia incluído, e texto próprio para um
  dia só), na C7 ("inflação (IPCA)", como nas outras), na B2 (data nunca anterior ao depósito) e na C11
  (texto próprio para um mês só). Em 22/12/2026, a A17 perdeu o final "os limites do calendário", que era
  uma anotação. O exemplo da RN-21 acompanha a C7.
