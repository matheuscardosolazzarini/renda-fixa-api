# Spec de execução — F17: Correções da auditoria de segurança

Status: aprovada (23/12/2026)

Revisada pelo `especialista-renda-fixa` (nenhum bloqueante) e pelo `revisor-arquitetura` (2 bloqueantes). Os
achados bloqueantes e importantes dos dois foram incorporados, e a segunda revisão do `revisor-arquitetura`
aprovou.

Documento de execução para agente. Objetivo: corrigir os achados M1, M2, M3, M4, B4, B6, D1, D2 e D3 da
auditoria de segurança de dezembro de 2026 e o `docker run` da documentação, sem mudar nenhum valor
calculado. A fonte é `docs/ESPECIFICACAO.md` (RN-21, RN-22, as linhas "Limite de leituras", "Limite do
corpo" e "Hosts permitidos" das decisões técnicas e "Importação das cotações") e a seção F17 de
`docs/ROADMAP.md`. O relatório fica fora do repositório, que é público: nenhum documento, teste, comentário
ou mensagem de commit da fase traz roteiro de ataque.

## Decisões fechadas na aprovação

Decisões do Matheus em 23/12/2026.

- **DP-1. Teto de depósitos (RN-22).** 1000 (a proposta era 500). Ver a conta em D-6.
- **DP-2. Limite de leituras.** 1200 por minuto e 8 ao mesmo tempo, com fila de 128, por IP. Ver a conta em
  D-7.

Os outros números foram aprovados como propostos: faixas de cotação (D-2), 1 MB de resposta do SGS
(D-3) e 16 KB de corpo (D-8). Todos estão também na
`ESPECIFICACAO.md`.

## Contexto

Linha de base medida em 23/12/2026:

- branch `f17-seguranca`, criada da `main` em `3b1820e`, igual a `origin/main`;
- alterações só em `docs/`, que são a preparação da fase;
- build sem erro;
- **1677 testes verdes**: Domain 813, Application 229, Infrastructure 193, Api 434 e Architecture 8. A
  contagem de nenhum projeto pode cair.

Os testes de Infrastructure e de Api usam Testcontainers, então o Docker precisa estar no ar.

Como o código está hoje:

- `MarketData.LastCdi` percorre todas as cotações a cada leitura, e `Position.CdiFactor` a lê uma vez por dia
  útil sem cotação. `LastPublishedIpca` faz o mesmo, uma vez por mês.
- `Program.cs` limita só as escritas, por IP, com um `GlobalLimiter`; as leituras caem em `GetNoLimiter`. O
  `OnRejected` tem um texto só, o das alterações.
- `CreatePositionUseCase` não conta os depósitos. Não há rota que exclua um depósito.
- O Kestrel usa o limite padrão de 30.000.000 de bytes. O `ExceptionHandlingMiddleware` já transforma o
  `BadHttpRequestException` de 413 no envelope da F16.
- `appsettings.json` tem `"AllowedHosts": "*"`.
- Nenhum `CancellationToken` sai dos controllers.
- `ImportIndexRatesUseCase` busca a partir da última data gravada. Um buraco antes dela nunca é pedido.
- `IndexRate` só recusa CDI negativo e IPCA fora do dia 1.
- `SgsNonJsonResponseHandler` lê o corpo inteiro, sem limite. Ele e o `SgsIndexRateProvider` põem trechos do
  corpo na mensagem da exceção, que vai para o log. O `FormatException` de `DateOnly.ParseExact` e de
  `decimal.Parse` também repete o texto recebido.

Medições de 23/12/2026, com as séries reais do SGS (1750 cotações de CDI, de 02/01/2020 a 22/12/2026) e um
título de 02/01/2020 a 30/12/2050. Tempo de `Position.Project` por aporte, aplicando a D-1 numa cópia do
domínio fora do repositório:

| Aporte e data de referência | Notebook, antes | Notebook, depois | 0,25 vCPU, antes | 0,25 vCPU, depois |
|---|---|---|---|---|
| CDI, 23/12/2026 | 0,7 ms | 0,7 ms | 3,0 ms | 3,7 ms |
| CDI, 30/12/2050 | 48,7 ms | 2,7 ms | 115,8 ms | 11,0 ms |
| IPCA+, 30/12/2050 | 1,2 ms | 1,2 ms | 4,8 ms | 6,5 ms |
| Prefixado, 30/12/2050 | 0,2 ms | 0,2 ms | 0,6 ms | 0,5 ms |

As diferenças pequenas são ruído. Bruto e líquido saíram iguais, ao centavo, nas duas versões.

## Fora de escopo

- Qualquer mudança de valor calculado, de arredondamento ou de campo de resposta.
- B1, B2, B3 e B5, registrados no ROADMAP como risco aceito.
- Autenticação, TLS, paginação e teto de investimentos. Um investimento sem depósito não é projetado e pode
  ser excluído.
- Restringir o `Host` no Nginx do front: pendência, no repositório dele. **Nada em `../renda-fixa-web` é
  alterado.**
- Pacote NuGet novo: nenhum é necessário.

## Mudanças de comportamento

- Leitura acima do limite recebe 429. `/health` não tem limite.
- `POST /api/positions` com a carteira no teto recebe 400.
- Corpo acima de 16 KB recebe 413; antes, acima de 30 MB.
- `Host` fora da lista recebe 400.
- Depois que uma lacuna é preenchida, a projeção, o acumulado e a variação mensal que davam 400 por causa dela
  passam a 200, e `GET /api/indexes/{indexType}` passa a listar as datas que faltavam. Nenhum valor que já saía
  muda: a lacuna é sempre anterior à última cotação, e quem dependia dela já recebia erro.

## Decisões de desenho

**D-1. M1: última cotação guardada.** O construtor de `MarketData` já percorre as cotações. Ele passa a
guardar a última cotação de cada série (data e valor juntos, anulável, sem data mínima como sentinela), e
`LastCdi` e `LastPublishedIpca` viram leitura simples. A série não muda depois do construtor. Assinaturas e
resultados ficam iguais, inclusive nulo com a série vazia. O mutante `>` para `>=` é equivalente, porque data
repetida já lança exceção: leva a anotação do Stryker, como nos outros casos do projeto.

**D-2. D2: faixa plausível em `IndexRate`.** Limites inclusivos, no construtor, em constantes públicas:

| Série | Mínimo aceito | Máximo aceito | Menor valor real | Maior valor real |
|---|---|---|---|---|
| CDI, % ao dia | 0 | 5 | 0,007469 (06/08/2020) | 3,970667 (11/02/1994, ver nota) |
| IPCA, % no mês | -10 | 100 | -0,68 (julho de 2022) | 82,39 (março de 1990) |

Os extremos vêm das séries inteiras do SGS, baixadas em 23/12/2026: a 12 desde 06/03/1986 (10.208 cotações) e
a 433 desde janeiro de 1980 (563 meses). A API só importa desde 2020, mas a faixa cobre tudo. Nota: a cotação de
11/02/1994 acumula dois dias úteis, porque o SGS não tem a de 16/02; o maior valor de um dia só é 3,545222 (20/02/1990).

- 5% ao dia já é cerca de 22 milhões % ao ano. O máximo menor também recusa a taxa anual publicada no lugar da
  diária sempre que ela passar de 5.
- **A faixa barra o absurdo, não todo erro.** Uma taxa anual abaixo de 5, ou uma vírgula deslocada no IPCA dentro
  de -10 a 100, passa.
- CDI 0 continua aceito, como a especificação já permite.
- Fora da faixa, `DomainException`. A mensagem só aparece no log da importação, como as outras de `IndexRate`
  (F16, tabela E): "O valor do CDI está fora da faixa aceita, de 0% a 5% ao dia." e "O valor do IPCA está fora
  da faixa aceita, de -10% a 100% no mês.". O CDI negativo mantém a mensagem atual. O detalhe do log diz a série, a
  data e o valor recusados (ajuste depois do QA).
- A consulta com um valor fora da faixa falha inteira e nada dela é gravado, como já acontece com CDI negativo.
  Enquanto a fonte mantiver o valor errado, a série para, e a projeção com data futura volta a dar 400 (RN-12). É o comportamento seguro.
- Cotação já gravada continua legível: o EF usa o construtor privado.

**D-3. D3: tamanho máximo da resposta do SGS.** 1 MB (1.048.576 bytes), em constante do
`SgsNonJsonResponseHandler`. A maior consulta possível, 10 anos de CDI, tem hoje 103 KB.

- `Content-Length` acima do limite falha sem ler o corpo. Sem ele, a leitura para no primeiro bloco que passa do
  limite.
- A leitura é `response.Content.CopyToAsync(destino, token)`, com o token da tentativa e um `Stream` de destino,
  `private sealed`, que lança `InvalidDataException` ao passar do limite. O conteúdo lido volta para a resposta com
  os mesmos cabeçalhos. **Não use `ReadAsStreamAsync`**: nele, a conexão cortada no meio do corpo vira
  `HttpIOException`, que o retry não reconhece, e o token é ignorado por um `HttpContent` próprio, como o dos
  testes. `LoadIntoBufferAsync(limite)` não recebe token no .NET 8. Com `CopyToAsync`, o corte continua
  `HttpRequestException` e é tentado de novo (medido em 23/12/2026).
- O limite vale para qualquer status. `InvalidDataException` não é transitória para o retry, de propósito, para não
  baixar o excesso de novo a cada tentativa. A importação já registra qualquer exceção e segue para a outra série.

**D-4. B6: texto do SGS limpo no log.** Uma classe `internal static` em `Infrastructure/Providers` recebe o
texto e o tamanho máximo e troca por espaço todo caractere de controle, de formatação (categoria Unicode `Cf`)
e separador de linha ou de parágrafo. É usada nos três pontos em que o texto do SGS vira mensagem:

1. o trecho do corpo em `SgsNonJsonResponseHandler`;
2. o corpo do erro em `SgsIndexRateProvider`;
3. data e valor que não dá para ler: `TryParseExact` e `TryParse` no lugar das versões que lançam, com
   `FormatException` própria e o valor limpo e cortado em 100 caracteres. O formato continua explícito:
   `NumberStyles.Float` e `CultureInfo.InvariantCulture`. A sobrecarga curta usaria a cultura do processo, e em
   pt-BR "0.36" viraria 36, dentro da faixa do IPCA.

A `JsonException` do `Deserialize` não repete valor do corpo e fica como está. O teste confere isso.

Uma cotação nula na lista (`[null]`) falha a série com `FormatException`, dizendo a série e o período (ajuste depois
do QA).

**D-5. D1: lacunas da série.** Em `ImportIndexRatesUseCase`, depois da busca incremental de cada série.

*O que é lacuna.*

- `última` é a última data gravada antes desta execução. Sem nenhuma, não há lacuna: a incremental já pede tudo.
- No CDI, as datas esperadas são os dias úteis de `[início, última)`, em que `início` é `IndexRate.SeriesStart` ou
  o começo da cobertura do calendário, o que for posterior.
- No IPCA, são os dias 1 de cada mês de `[IndexRate.SeriesStart, última)`. **O IPCA não usa o calendário**: ele é
  importado mesmo sem feriado cadastrado.
- As gravadas vêm de `GetByIndexTypeAndPeriodAsync`, que já existe: uma leitura do banco a cada 6 horas, de menos
  de 2 mil linhas. O que não pode ser relido a cada importação é o Banco Central.
- A regra vale porque a série começa em 2020: antes disso há dias úteis sem cotação, com a taxa acumulada no dia
  anterior. Se `SeriesStart` recuar, esta decisão precisa ser revista.

*O que é pedido.*

- As datas que faltam são agrupadas em períodos contínuos na sequência esperada: sexta e segunda são vizinhas.
  Cada período é um pedido ao SGS.
- **Com mais de 5 períodos, um pedido só, do primeiro ao último dia que falta.** É a única situação em que cotação
  já gravada é pedida de novo, e evita centenas de pedidos numa série muito furada, que assim se recupera de uma
  vez. Só se repetiria com mais de 5 lacunas que a fonte nunca preenche, e a série real não tem nenhuma desde 2020.
- Só as datas que faltam são gravadas. O que vier a mais é ignorado, então uma cotação já gravada nunca muda.

*Ordem e falhas.*

- O preenchimento roda sempre que há `última`, **também quando a incremental não tem o que pedir ou volta vazia**.
  Hoje os dois métodos retornam cedo nesses casos, que são os mais comuns.
- A incremental é gravada antes. Se ela falha, o preenchimento não é tentado: a fonte é a mesma, e a próxima execução
  tenta os dois.
- Cada período é gravado assim que chega. Se um falha, os seguintes ficam para a próxima execução, e o que já foi
  gravado fica.
- Falha no preenchimento conta como falha da série, com o erro no log e o 500 de hoje no resultado do caso de uso,
  mesmo com a incremental gravada.
- Cancelamento no preenchimento sobe como hoje, sem virar falha.
- Período que volta incompleto não é falha: a lacuna continua e é pedida de novo na execução seguinte. Um feriado
  novo que ainda não está no calendário cai aqui, e a correção é atualizar o calendário.
- Log: `Information` ao achar lacuna, com a quantidade e o período, e `Warning` se sobrar. As recuperadas entram em
  `CdiImported` e `IpcaImported`.

**D-6. M2: teto de depósitos (RN-22).**

- `IPositionRepository.CountAsync()`. `CreatePositionUseCase` confere o teto depois do 404 do investimento e das
  validações do depósito, imediatamente antes de gravar: `count >= teto` é 400.
- O teto vem de `Portfolio:MaxPositions`, lido e validado no `Program.cs` como `RateLimiting:WritesPerMinute`
  (inteiro positivo, senão exit 1), e chega ao caso de uso por um `record PortfolioLimits(int MaxPositions)` da
  Application, registrado como singleton. É configurável porque o uso local e o QA podem precisar de mais que
  um servidor aberto.
- Sem trava: registros simultâneos podem passar do teto em poucas unidades (RN-22).
- Mensagem: "Sua carteira chegou ao limite de {1.000} depósitos e não aceita novos.", com `PtBrText.Number`,
  `fields` vazia. Detalhe para o log: a contagem e a chave.

Conta do teto, no pior caso (todos os depósitos em CDI desde 02/01/2020 e resumo em 30/12/2050), só a projeção:

| Teto | Pior caso, notebook | Pior caso, 0,25 vCPU | Data padrão, 0,25 vCPU |
|---|---|---|---|
| 300 | 0,8 s | 3,3 s | 1,1 s |
| 500 | 1,4 s | 5,5 s | 1,8 s |
| **1000** | 2,7 s | 11,0 s | 3,7 s |
| 2000 | 5,4 s | 22,1 s | 7,3 s |

A conta é de um pedido sozinho. Com o limite de 8 leituras ao mesmo tempo (D-7), 8 resumos no pior caso levam 8
vezes esse tempo para terminar.

O front desiste em 15 s. Com 1000, um resumo sozinho no pior caso ainda cabe nesse tempo num servidor de 0,25 vCPU,
mas com pouca folga para o banco e o JSON, e resumos simultâneos no pior caso não cabem. Na data padrão, a que o
painel abre, sobra folga. O teto equivale a mais de 16 anos com 5 depósitos por mês. Contrapartida, qualquer que
seja o número: como um depósito não pode ser excluído, uma carteira que chega ao teto só volta a aceitar depósitos
com a configuração mudada. No Compose do front, que não repassa a variável, isso exige editar aquele arquivo.

**D-7. M2: limite de leituras.** Leitura é todo método que não é de escrita. `/health` sai do
limitador com `.DisableRateLimiting()` no `MapHealthChecks`. Dois limites por IP, no mesmo `GlobalLimiter`, unidos
por `PartitionedRateLimiter.CreateChained`:

| Limite | Valor | Conta |
|---|---|---|
| Ao mesmo tempo | 8, com fila de 128 | O Detalhe faz 17 leituras em paralelo (investimento, hoje, vencimento e 14 pontos do gráfico). 8 + 128 = 136 = 8 Detalhes abertos no mesmo instante |
| Por minuto | 1200, janela fixa | 1200 / 17 = 70 Detalhes por minuto, somando todos que estão atrás do Nginx |

- O limite simultâneo é o que protege a CPU: um cliente ocupa no máximo 8 execuções. A fila faz a leitura
  esperar em vez de falhar. Um navegador em HTTP/1.1, como no Nginx do front, abre no máximo 6 conexões, então
  uma pessoa sozinha nem chega à fila.
- O limite por minuto não pode ser apertado: atrás do Nginx, todos têm o mesmo IP, e o ponta a ponta do front faz
  centenas de leituras por minuto sem poder ser configurado daqui. Por isso o critério de rodá-lo.
- **O simultâneo vem primeiro no `CreateChained`.** O middleware tenta sem espera e depois tenta com espera. Com
  o limite por minuto na frente, cada leitura que passa pela fila conta duas vezes. Medido em 23/12/2026: 20
  leituras em paralelo com limite 20 dão dez 429 numa ordem e nenhum na outra. O teste fixa a ordem.
- `RateLimiting:ReadsPerMinute` configura o limite por minuto, com a mesma validação do de escritas. O
  simultâneo e a fila são constantes.
- 429 no envelope: "Foram muitas consultas em pouco tempo. Espere um minuto e tente de novo.", `fields` vazia,
  com `Retry-After` quando o limite por minuto o informa. O texto das escritas não muda.
- As escritas continuam só com o limite delas. **A chave da partição leva o tipo, além do IP**: com a mesma chave no
  mesmo limitador, o primeiro pedido cria o limite que vale para os dois tipos.
- Quem desiste enquanto espera na fila libera o lugar, sem 429 e sem erro no log. O filtro nativo encerra o pedido
  sem mudar o status, então ele fica como 200 para o servidor, e ninguém o recebe.
- Limite por IP não substitui autenticação, que continua fora do escopo.

**D-8. M3: limite do corpo.** `MaxRequestBodySize` de 16 KB (16.384 bytes) no Kestrel, para a API inteira. O
maior pedido válido, com nome e emissor de 120 caracteres todos em `\uXXXX`, tem menos de 2 KB. O 413 e a
mensagem são os da F16, sem código novo. Em `Transfer-Encoding: chunked`, o Kestrel conta também os bytes de
marcação dos pedaços, então o corpo útil aceito é um pouco menor que 16.384: num pedaço só, 16.370 bytes passam
e 16.384 não (medido).

**D-9. M4: `AllowedHosts`.** `appsettings.json` passa a `localhost;127.0.0.1;[::1];api`, com o filtro nativo do
ASP.NET Core, que ignora a porta. Quem chama a API, e com que `Host`:

| Quem | `Host` | Situação |
|---|---|---|
| Nginx do front (`proxy_pass http://api:8080`) | `api:8080` | na lista |
| `ng serve` e servidor estático do front | `localhost:8080`, `127.0.0.1:18080` | na lista |
| Compose, `dotnet run`, testes, smoke do `release.yml` | `localhost`, `127.0.0.1` | na lista |
| Health check do ALB | IP da tarefa, que muda a cada subida | `AllowedHosts=*` na tarefa |
| Cliente do ALB | DNS do ALB | `AllowedHosts=*` na tarefa |

- `api` fica no padrão porque o Compose do front não é alterado e não passaria a variável. É um nome sem ponto,
  que não existe na internet.
- Na AWS, `infra/aws/modules/app/main.tf` ganha `AllowedHosts` com `*` e um comentário com o motivo. Num endereço
  público a restrição não protege nada: quem alcança a API por um nome a alcança direto.
- A recusa acontece antes de todo o resto da API, e o filtro nativo responde uma página HTML em inglês. Com
  `HostFilteringOptions.IncludeFailureMessage = false` o 400 sai sem corpo. É uma exceção à RN-21, registrada
  nela: a resposta não chega ao front, e escrever o envelope ali exigiria trocar o filtro nativo por um próprio.
- Para quem opera descobrir a causa, `Microsoft.AspNetCore.HostFiltering` fica em `Information` no log, porque
  `Microsoft.AspNetCore` está em `Warning`.
- **Lista vazia ou chave ausente impede a partida** (exit 1, com mensagem). Aqui a ausência não tem padrão no
  código, ao contrário de `RateLimiting:WritesPerMinute`: quem traz o padrão é o `appsettings.json`.
  O filtro nativo trata `""` e `";"` como "qualquer host", sem avisar, e uma variável vazia num Compose desligaria a
  proteção em silêncio. Quem quer aceitar todos escreve `*`. Um nome que não bate não derruba a partida: a API
  recusa e o log diz o que chegou.
- **A checagem fica depois do `Build()`.** O pacote de migrations do EF executa o `Program.cs` até ali, numa pasta sem
  `appsettings.json`, e mostraria um erro falso em toda migração (achado da revisão). A lista vai para o filtro sem
  espaços em volta dos nomes e fica fixa enquanto a API roda.

**D-10. B4: cancelamento.** As três rotas de projeção (`/api/portfolio/summary`,
`/api/assets/{id}/projection`, `/api/positions/{id}/projection`) recebem o `CancellationToken` da requisição e o
repassam ao caso de uso, ao `MarketDataLoader`, ao `PositionProjector` e aos métodos de repositório que eles
usam, como último parâmetro opcional.

- `PositionProjector` confere o token a cada aporte. O domínio não muda: um aporte custa milissegundos.
- **Escritas não recebem o token**: cancelar no meio deixaria o cliente sem saber se gravou.
- O `ExceptionHandlingMiddleware` ganha um `catch` de `OperationCanceledException` só quando
  `RequestAborted` foi cancelado: status 499, se a resposta ainda não começou, sem corpo, log
  `Information`. Ele vem antes do `catch (Exception)`. Sem isso, cada aba fechada viraria "Exceção não tratada" no
  log. Um cancelamento que o cliente não pediu continua 500.
- **O EF Core registra `ConnectionError` em `Information`** (correção do QA, B1). O EF Core 8 não separa, nesse
  evento, a abertura de conexão cancelada pelo cliente de uma falha, e punha um erro falso no log. O nível vale para
  toda falha de abertura registrada pelo EF. A falha real continua no log como `Error`, com a exceção, pelo
  middleware e pela importação.

**D-11. Documentação.** Em `docs/EXECUCAO.md`, os dois `docker run` passam a `-p 127.0.0.1:8080:8080`. A variante
do Linux, com `--network host`, também abre a porta para a rede, porque a imagem escuta em todas as interfaces:
ela ganha `-e ASPNETCORE_URLS=http://127.0.0.1:8080`. As chaves novas entram na tabela de configuração.

## Mensagens novas (RN-21)

| # | Status | Texto | `fields` | Log |
|---|---|---|---|---|
| F1 | 400 | Sua carteira chegou ao limite de {1.000} depósitos e não aceita novos. | vazia | contagem e `Portfolio:MaxPositions` |
| F2 | 429, leitura | Foram muitas consultas em pouco tempo. Espere um minuto e tente de novo. | vazia | |

## Casos de referência

Produzidos pelo `especialista-renda-fixa` em modo oráculo, à mão. As cotações dos grupos A e B são inventadas,
salvo as marcadas como reais.

### A. Faixa plausível de `IndexRate` (D-2)

| # | Série | Valor | Resultado |
|---|---|---|---|
| A1 | CDI | -0,000001 | recusado, com a mensagem atual de CDI negativo |
| A2 | CDI | 0 | aceito |
| A3 | CDI | 0,007469 (real, 06/08/2020) | aceito |
| A4 | CDI | 3,970667 (real, 11/02/1994) | aceito |
| A5 | CDI | 5 | aceito |
| A6 | CDI | 5,000001 | recusado, com a mensagem da faixa |
| A7 | IPCA | -10,000001 | recusado, com a mensagem da faixa |
| A8 | IPCA | -10 | aceito |
| A9 | IPCA | -0,68 (real, julho de 2022) | aceito |
| A10 | IPCA | 0 (real, junho de 2010) | aceito |
| A11 | IPCA | 82,39 (real, março de 1990) | aceito |
| A12 | IPCA | 100 | aceito |
| A13 | IPCA | 100,000001 | recusado, com a mensagem da faixa |

As datas do IPCA são sempre o dia 1 do mês. Fonte dos valores reais: séries 12 e 433 do SGS.

### B. Projeção com a última cotação fora da ordem da lista (D-1)

Nos dois mercados, a última cotação pela data fica no meio da lista e não é o maior nem o menor valor. Pegar o
primeiro item, o último item, o maior ou o menor valor dá outro resultado.

**Mercado do CDI (B1 e B2).** Hoje = 08/04/2025, terça. Cotações, nesta ordem na lista:

| Posição na lista | Data | CDI, % ao dia |
|---|---|---|
| 1 | 03/04/2025 | 0,04 |
| 2 | 07/04/2025 (última) | 0,05 |
| 3 | 04/04/2025 | 0,06 |

CDB a 100% do CDI, emissão em 03/04/2025 e vencimento em 05/04/2027. Depósito de R$ 10.000,00 em 03/04/2025.

**B1. Com dias futuros.** Referência em 11/04/2025: 6 dias úteis (3, 4, 7, 8, 9 e 10) e 8 dias corridos. Os
dias 8, 9 e 10 são projetados com 0,05, a cotação de 07/04 (RN-12).

| Dia | CDI | Fator diário | Acumulado, truncado em 16 casas (RN-09) |
|---|---|---|---|
| 03/04 | 0,04 | 1,0004 | 1,0004 |
| 04/04 | 0,06 | 1,0006 | 1,00100024 |
| 07/04 | 0,05 | 1,0005 | 1,00150074012 |
| 08/04 | 0,05, projetado | 1,0005 | 1,00200149049006 |
| 09/04 | 0,05, projetado | 1,0005 | 1,0025024912353050 (cortado de 1,00250249123530503) |
| 10/04 | 0,05, projetado | 1,0005 | 1,0030037424809226 (cortado de 1,0030037424809226525) |

| Passo | Conta | Valor |
|---|---|---|
| Fator final, 8 casas | | 1,00300374 |
| Bruto | 10.000 × 1,00300374 = 10.030,0374 | **R$ 10.030,04** |
| Rendimento bruto | 10.030,04 − 10.000,00 | R$ 30,04 |
| IOF, dia 8, 73% (RN-11) | 30,04 × 0,73 = 21,9292 | **R$ 21,93** |
| IR, 22,5% (RN-03) | (30,04 − 21,93) × 0,225 = 8,11 × 0,225 = 1,82475 | **R$ 1,82** |
| Líquido | 10.030,04 − 21,93 − 1,82 | **R$ 10.006,29** |
| Marcas | | `isProjected` verdadeiro, `isEstimated` falso |

Com a cotação errada nos dias projetados, o bruto seria R$ 10.027,03 (0,04) ou R$ 10.033,05 (0,06).

**B2. Sem dia futuro.** Mesmo depósito, referência em 08/04/2025, a data padrão deste mercado: 3 dias úteis e
5 dias corridos.

| Passo | Conta | Valor |
|---|---|---|
| Fator final, 8 casas | 1,0004 × 1,0006 × 1,0005 = 1,00150074012 | 1,00150074 |
| Bruto | 10.000 × 1,00150074 = 10.015,0074 | **R$ 10.015,01** |
| IOF, dia 5, 83% | 15,01 × 0,83 = 12,4583 | **R$ 12,46** |
| IR, 22,5% | (15,01 − 12,46) × 0,225 = 2,55 × 0,225 = 0,57375 | **R$ 0,57** |
| Líquido | 10.015,01 − 12,46 − 0,57 | **R$ 10.001,98** |
| Marcas | | `isProjected` e `isEstimated` falsos |

**B3. IPCA+ com mês estimado (RN-10).** Hoje = 05/05/2025, segunda. IPCA, nesta ordem na lista: 01/02/2025 =
1,00; 01/03/2025 = 0,50 (último publicado); 01/01/2025 = 0,20. Abril já encerrou e não tem variação: usa 0,50.

CDB IPCA + 6% ao ano, emissão em 01/04/2025 e vencimento em 01/04/2027. Depósito de R$ 10.000,00 em 01/04/2025
e referência em 01/05/2025: 20 dias úteis, todos os de abril, e 30 dias corridos. O mês cheio dá expoente 1 no
IPCA, e nenhum dia cai no mês de hoje, então não há projeção nem exigência dos 12 meses.

| Passo | Conta | Valor |
|---|---|---|
| Fator IPCA | (1 + 0,50 / 100) ^ (20 / 20) | 1,005 |
| Fator da taxa real | 1,06 ^ (20 / 252) = exp(0,0582689081 × 20 / 252) = exp(0,0046245165) | 1,0046352261 |
| Fator total | 1,005 × 1,0046352261 | 1,0096584022 |
| Bruto | 10.000 × 1,0096584022 = 10.096,5840 | **R$ 10.096,58** |
| IOF, dia 30, 0% | | **R$ 0,00** |
| IR, 22,5% | 96,58 × 0,225 = 21,7305 | **R$ 21,73** |
| Líquido | 10.096,58 − 21,73 | **R$ 10.074,85** |
| Marcas | | `isEstimated` verdadeiro, `isProjected` falso |

Com a variação errada, o bruto seria R$ 10.146,82 (1,00) ou R$ 10.066,44 (0,20).

### C. Pedidos de preenchimento (D-5)

Hoje = 30/04/2025, quarta, com os feriados ANBIMA. Antes da execução, a última cotação gravada é 29/04/2025 no
CDI e 01/03/2025 no IPCA, e a série está completa desde 2020, menos as datas da coluna "Faltam". Feriados de
abril de 2025: 18/04 (Paixão de Cristo) e 21/04 (Tiradentes).

Os pedidos são os que chegam a `IIndexRateProvider.FetchAsync`, em ordem crescente e com as duas pontas
inclusivas. Fora da tabela fica o da incremental, que vem antes: de 30/04/2025 a 30/04/2025 no CDI e de
01/04/2025 a 30/04/2025 no IPCA. Datas sem ano são de 2025.

| # | Série | Situação | Faltam | Pedidos (de, até) |
|---|---|---|---|---|
| C1 | CDI | um dia | 09/04 | (09/04, 09/04) |
| C2 | CDI | dias seguidos | 08/04, 09/04, 10/04 | (08/04, 10/04) |
| C3 | CDI | atravessa fim de semana | 11/04 (sexta), 14/04 (segunda) | (11/04, 14/04) |
| C4 | CDI | atravessa Paixão, fim de semana e Tiradentes | 17/04 (quinta), 22/04 (terça) | (17/04, 22/04) |
| C5 | CDI | duas lacunas, com um só dia gravado entre elas | 08/04, 10/04 | (08/04, 08/04) e (10/04, 10/04) |
| C6 | CDI | 5 períodos, com 6 datas | 01/04, 03/04, 07/04, 09/04, 11/04, 14/04 | (01/04, 01/04), (03/04, 03/04), (07/04, 07/04), (09/04, 09/04) e (11/04, 14/04) |
| C7 | CDI | 6 períodos | 01/04, 03/04, 07/04, 09/04, 11/04, 15/04 | (01/04, 15/04), um só |
| C8 | CDI | primeiro dia útil da série | 02/01/2020 | (02/01/2020, 02/01/2020) |
| C9 | CDI | encostada na última cotação | 28/04 | (28/04, 28/04) |
| C10 | CDI | série completa | nenhuma | nenhum |
| C11 | IPCA | um mês | 08/2024 | (01/08/2024, 01/08/2024) |
| C12 | IPCA | dois meses não vizinhos | 06/2024, 09/2024 | (01/06/2024, 01/06/2024) e (01/09/2024, 01/09/2024) |
| C13 | IPCA | dois meses vizinhos, na virada do ano | 12/2024, 01/2025 | (01/12/2024, 01/01/2025) |
| C14 | IPCA | encostada no último publicado | 02/2025 | (01/02/2025, 01/02/2025) |
| C15 | IPCA | série completa | nenhuma | nenhum |

- C6 mostra que o limite conta períodos, e não datas: 11/04 e 14/04 são um período só.
- Em C7, o intervalo tem 11 dias úteis. As 6 datas que faltavam são gravadas, e as outras 5 (02, 04, 08, 10 e
  14/04) são ignoradas, mesmo que venham com outro valor.
- Num pedido de um dia só, o `SgsIndexRateProvider` consulta o SGS desde a véspera e filtra a resposta. Isso
  aparece na URL, e não nos argumentos de `FetchAsync`.
- Os casos C1 a C10 precisam do calendário completo desde 2020. O `TestMarket` da Application só cobre de 2025 em
  diante: o teste monta a cobertura de que precisa.

## Implementação em passos

Cada passo começa pelo teste, visto falhando. Ao final de cada um: `dotnet build` sem warning e `dotnet test`
verde, sem queda de contagem.

**P1. M1 (Sonnet).** D-1, em `MarketData`. Testes: `LastCdi` e `LastPublishedIpca` com a série fora de ordem, de
um item e vazia; os casos de referência de projeção. O ganho de tempo é medido na validação, e não em teste, que
oscilaria.

**P2. D2 (Sonnet).** D-2, em `IndexRate`. Testes: os dois limites e o primeiro valor de 6 casas fora de cada um;
os extremos reais da tabela; o CDI negativo com a mensagem atual; cotação fora da faixa gravada direto no banco
continua legível (Infrastructure); cotação fora da faixa na resposta do SGS falha a série sem gravar nada e a
outra série é importada.

**P3. D3 e B6 (Sonnet).** D-3 e D-4. Testes: resposta no limite aceita e um byte acima recusada, com e sem
`Content-Length`; status de erro acima do limite; uma tentativa só; conexão cortada no meio do corpo é tentada de
novo; corpo que não termina continua parando no
limite de tempo; ESC, quebra de linha, U+2028 e U+202E no corpo de erro, no corpo que não é JSON, na data e no
valor não aparecem em `exception.ToString()`; acentos ficam; "0.36" e "0.050788" são lidos certo com o processo em
pt-BR.

**P4. D1 (Sonnet).** D-5, em `ImportIndexRatesUseCase`. Testes: lacuna de um dia, de vários seguidos, atravessando
fim de semana e feriado; duas lacunas, dois pedidos; 5 períodos, cinco pedidos, e 6, um só; série completa,
nenhum pedido a mais; resposta com data já gravada e valor diferente não altera o gravado; lacuna que continua
gera um aviso e novo pedido na execução seguinte; lacuna antiga preenchida com
a série em dia (incremental sem nada a pedir) e com a incremental vazia; incremental que falha não tenta o
preenchimento; falha no segundo período mantém o primeiro e a incremental e conta como falha da série; mês de IPCA
faltando, também com a tabela de feriados vazia; cancelamento no preenchimento não vira falha. Em
Infrastructure, com PostgreSQL: lacuna preenchida e
projeção que dava 400 passando a 200; a data padrão, uma projeção de CDI que não passa pela lacuna e uma de IPCA+ com
os 12 meses completos saem iguais antes e depois.

**P5. B4 (Haiku para as assinaturas e os dublês, Sonnet para o projetor e o middleware).** D-10. Testes: token
cancelado depois do primeiro aporte para antes do segundo; as três rotas repassam o token; o middleware não
registra erro nem escreve corpo; cancelamento sem `RequestAborted` continua 500; o `POST` conclui a gravação;
com PostgreSQL, cancelar durante a consulta não gera log `Error`; cancelar enquanto a conexão abre também não
(correção do QA); banco inalcançável de verdade continua gerando `Error` com a exceção, nas rotas e na importação.

**P6. Teto de depósitos (Sonnet).** D-6, com o teto de 1000. Testes: teto − 1 aceita, teto recusa, acima do teto
recusa; carteira acima do teto continua com resumo e projeções; erro de validação e 404 saem antes; F1 com texto
exato; chave inválida impede a partida; `CountAsync` contra PostgreSQL.

**P7. Leituras e corpo (Sonnet).** D-7 e D-8, com os valores da DP-2. Testes de leitura: a leitura acima do limite
recebe a F2 com `Retry-After`; `/health` nunca; escritas e leituras não gastam o limite uma da outra; 136
leituras no mesmo instante, com um dublê que as segura, não dão 429, e a 137ª dá; leitura que esperou na fila
conta uma vez; chave inválida impede a partida; IPs diferentes têm limites separados. Testes de corpo em
`RejectedBodyKestrelTests`, com processo real e corpo que é recusado com 400 antes do banco, porque aquele processo
não tem banco: com `Content-Length`, 16.384 bytes não dão 413 e 16.385 dão; num pedaço só, 16.370 não dão e 16.384
dão. O maior cadastro válido, todo em `\uXXXX`, é testado no `ApiTestBase`: 201, e corpo menor que 16.384 bytes.

**P8. Hosts (Sonnet).** D-9. Testes: os quatro nomes da lista, com porta; um nome de fora e um IP de fora dão 400
sem corpo, e o motivo aparece no log; `AllowedHosts=*` aceita o IP em `/health`; vazio e `;` impedem a partida.
Os de 400 usam
processo real, porque o `Client` do `ApiTestBase` falha com 4xx sem envelope. **O `ErrorMessageRulesHandler` não
muda.** No Terraform, asserção nova em
`infra/aws/tests/aplicacao.tftest.hcl`, rodada com `terraform test`.

**P9. Contrato e documentação (Haiku).** 429 em todas as leituras no Swagger e em `SwaggerContractTests`;
`FixedIncome.Api.http`; `EXECUCAO.md` (D-11, chaves novas, "Limite de leituras", "Hosts permitidos", com o aviso
de que um contêiner que chama a API por outro nome precisa da variável); `API.md` (os limites de "Erros" e a
importação); `NUVEM-AWS.md`, se citar variáveis da tarefa. A frase do `EXECUCAO.md` "valor inválido nas três
últimas" depende da
ordem da tabela: passa a citar as chaves. Os números de "Qualidade em números", no `README.md`, entram no
fechamento, a partir do `VALIDACAO-F17.md`.

### Testes existentes que mudam

Nenhum valor esperado de cálculo muda. Só estes mudam, e nenhum é removido sem substituto:

| Teste | Mudança |
|---|---|
| Com cotação fora da D-2 para provar o estouro: `PositionTests` (42 e 43 dias úteis de CDI a 20%), `IndexAccumulationIpcaTests` (3), `IndexMonthlyVariationCdiTests` (1), `IndexMonthlyVariationIpcaTests` (1) e `IndexAccumulatedEndpointTests.Acumulado_de_ipca_com_produto_estourado_...`. Para provar o limite da coluna: `IndexRateRepositoryTests.Cotacao_faz_ida_e_volta_pelo_banco_sem_perder_valor_e_data`, cujo valor não deve ser reduzido | A cotação é materializada sem o construtor público, como `MaterializarAsset` já faz com a taxa. Entrada e esperado iguais: a proteção contra estouro continua valendo para dado já gravado |
| `ImportIndexRatesUseCaseTests` e `IndexRatesImportIntegrationTests` com a série gravada só em parte | O Arrange grava a série completa até a última data quando o teste confere a lista exata de pedidos ou a contagem de avisos. As asserções não mudam, salvo em dois testes de `IndexRatesImportIntegrationTests` que conferem todas as linhas do banco: o esperado soma as do Arrange, e as linhas originais ficam iguais (ajuste feito no P4) |
| `WriteRateLimitTests.Leitura_e_health_nao_sao_limitados` | Vira dois: a leitura não gasta o limite de escritas, e `/health` não tem limite |
| `SwaggerContractTests.Swagger_documenta_429_em_todas_as_escritas_...` | Passa a exigir o 429 também nas leituras |
| Dublês de repositório e de caso de uso | Só a assinatura (D-10 e `CountAsync`) |
| Montagem: `AssetConcurrencyTests` (registra `PortfolioLimits`), `RejectedBodyKestrelTests.ApiProcess` (reaproveitada pelos testes de host) e `InvalidRateLimitStartupTests` (a variável sai da própria chave) | Só o Arrange, sem asserção alterada |

## Verificação além dos testes

1. **Valores.** Imagem da `main` e imagem da fase sobre cópias do mesmo banco de teste, com CDI, IPCA+ e
   prefixado nos quatro tipos: as respostas de resumo, projeção por título e por depósito, acumulado e mensal
   são comparadas campo a campo, em datas passadas, na padrão e em futuras até 2050. Nunca com a carteira real.
2. **Tempo.** `Position.Project` de um aporte em CDI de 02/01/2020 com data 30/12/2050, na mesma máquina, `main` e
   fase alternadas, mediana de 5 rodadas: é o número do critério. Só como informação, o resumo com o teto cheio
   de depósitos em
   CDI até 2050, em contêiner com 0,25 vCPU e 512 MB.
3. **Front.** Cópia do `renda-fixa-web` fora do repositório, sem alteração, rodando `npm run e2e:api` e
   `npm run smoke` com a imagem da fase. O segundo passa pelo Nginx.
4. **AWS.** `terraform test` e, no contêiner, `/health` com um IP no `Host` e `AllowedHosts=*`.
5. **Mutação.** `dotnet stryker` no Domain, 80% ou mais.
6. O QA chama a API por `localhost` ou `127.0.0.1`. Por nome de contêiner, precisa da variável.

## Critérios

Os da seção F17 do ROADMAP.
