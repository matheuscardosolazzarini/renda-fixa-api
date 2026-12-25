# Roadmap v2 — renda-fixa-api

Atualizado em 25/12/2026.

## Objetivo

A v1 (F1 a F6) entregou a API com taxas fixas no `appsettings.json`. A v2 dá o próximo passo: o sistema passa a usar dados de mercado reais, publica sozinho uma imagem testada e ganha testes que provam que os cálculos estão certos. A numeração continua a da v1. A ordem é F7, depois F8, depois F9. A F10 é opcional. A F11 (nuvem na AWS) vem depois da F9 e não depende da F10. A F12 (contrato v2 para o front) também depende só da F9, a F13 (contrato v3) depende da F12, a F14 (endurecimento pós-auditoria) depende da F13, a F15 (variação mensal) da F14, a F16 (mensagens de erro) da F15, a F17 (correções da auditoria de segurança) da F16 e a F18 (login e carteira por pessoa) da F17.

Como usar este roadmap:

- Uma fase por vez, como já manda o `CLAUDE.md`. A próxima só começa quando todos os critérios de conclusão da anterior estiverem marcados.
- Toda fase segue o mesmo fluxo das anteriores: `docs/SPEC-Fx-EXECUCAO.md`, depois os testes, depois o código, depois a skill `revisao-de-fase`.
- Cada fase fechada rende um post no LinkedIn e uma história para contar em entrevista.

## Como executar uma fase

No Claude Code, rode `/executar-fase` com a fase como argumento (ex.: `/executar-fase F16`). O comando, em `.claude/commands/executar-fase.md`, coordena seis agentes de `.claude/agents/`:

| Agente | Papel |
|---|---|
| `especialista-renda-fixa` | revisa a spec contra as convenções de mercado, escreve os casos de referência dos testes e audita o cálculo implementado |
| `revisor-arquitetura` | confere camadas, pacotes, escopo, convenções do `CLAUDE.md` e qualidade dos testes |
| `revisor-seguranca` | em fase de autenticação ou acesso, confere a validação do token e se uma pessoa alcança os dados de outra |
| `implementador` | implementa passo a passo, sempre com o teste antes do código |
| `verificador-de-fase` | roda build, testes, cobertura e smoke test e registra cada critério com evidência em `docs/VALIDACAO-Fx.md` |
| `qa-exploratorio` | usa a API rodando como caixa-preta, procura o que quebra fora da spec e registra os bugs em `docs/QA-Fx.md` |

O comando para em dois pontos para você decidir: na aprovação da spec com os casos de referência e no fechamento da fase, antes do commit. Um critério só é marcado aqui quando o `VALIDACAO-Fx.md` traz a evidência. O QA também pode rodar sozinho, sobre uma fase já fechada, com `/qa-fase F7`.

## Visão geral

```mermaid
flowchart TD
    F7["<b>F7 · Indexadores reais e dias úteis</b><br/>CDI e IPCA do BC, base 252, IPCA+ e IOF"]
    F8["<b>F8 · Entrega contínua da imagem</b><br/>/health, pendências da F7 e imagem testada no GHCR"]
    F9["<b>F9 · Qualidade</b><br/>Testcontainers, NetArchTest e Stryker.NET"]
    F10["<b>F10 · Observabilidade, cache, eventos</b><br/>Opcional: OpenTelemetry, Redis e outbox"]
    F11["<b>F11 · Nuvem na AWS</b><br/>Terraform, ambiente efêmero e Floci"]
    F12["<b>F12 · Contrato v2 para o front</b><br/>projeção futura, acumulado e projeção por título"]
    F13["<b>F13 · Contrato v3 para o front</b><br/>ganho líquido, próxima faixa de IR, fim do IOF e totais por título"]
    F7 -- "CDB 100% CDI bate com a Calculadora do Cidadão (± R$ 0,01)" --> F8
    F8 -- "merge na main publica imagem testada sem passo manual" --> F9
    F9 -- "integração no CI e mutation score do Domain ≥ 80%" --> F10
    F9 --> F11
    F9 --> F12
    F14["<b>F14 · Endurecimento pós-auditoria</b><br/>teto de taxa, RN-06 sob concorrência e limite de escritas"]
    F12 --> F13
    F13 --> F14
    F15["<b>F15 · Variação mensal</b><br/>CDI e IPCA de cada mês do período"]
    F16["<b>F16 · Mensagens de erro</b><br/>texto para a pessoa, fields e endereço do SGS"]
    F17["<b>F17 · Correções da auditoria de segurança</b><br/>limites de uso, hosts permitidos e importação mais robusta"]
    F18["<b>F18 · Login e carteira por pessoa</b><br/>token do renda-fixa-auth e dados separados por conta"]
    F14 --> F15
    F15 --> F16
    F16 --> F17
    F17 --> F18
    style F10 stroke-dasharray: 5 5
```

As fases F7 a F9 são o núcleo da v2. A F10 só entra se as vagas que você está mirando pedirem.

## Antes de começar: atualizar a fonte de verdade

O `docs/ESPECIFICACAO.md` coloca fora do escopo da v1 justamente o IOF e a integração com API de mercado. Como o `CLAUDE.md` proíbe inventar requisitos que não estejam na especificação, ela precisa mudar antes da F7.

- [x] Criar uma seção "Escopo v2" em `ESPECIFICACAO.md`, tirando de "Fora do escopo" o IOF e a integração com API de mercado. Marcação a mercado do Tesouro continua fora.
- [x] Adicionar as regras RN-08 a RN-11 em "Regras de negócio".
- [x] Adicionar F7 a F10 em "Fases" e registrar as novas escolhas em "Decisões técnicas".
- [x] Atualizar o `CLAUDE.md` onde a convenção muda: os testes de repositório saem do InMemory e passam para o Testcontainers na F9.
- [x] Fechar as decisões que travavam a F7: PreFixed em base 252, IPCA não divulgado estimado pela última variação publicada e taxas fixas do `appsettings.json` removidas.
- [x] Commitar a especificação v2, o `CLAUDE.md`, o ROADMAP e a orquestração em `.claude/` (commit 8d9c389).

## F7 — Indexadores reais e dias úteis

Comece pelo calendário de dias úteis. CDI acumulado, IPCA+ e IOF dependem de contar os dias úteis do jeito certo, então um erro ali contamina todo o resto.

### Passos

1. Escrever `docs/SPEC-F7-EXECUCAO.md` com as regras novas: RN-08 contagem de dias úteis (base 252), RN-09 pós-fixado em % do CDI, RN-10 IPCA+ e RN-11 IOF regressivo.
2. Montar o calendário no Domain: entidade `Holiday` com seed dos feriados nacionais da ANBIMA e uma classe `BusinessDayCalendar` com `CountBusinessDays(start, end)` e `NextBusinessDay(date)`. Ela não precisa de interface, porque não cruza camada.
3. Criar a série de indexadores: entidade `IndexRate (IndexType, ReferenceDate, Value)`, interface `IIndexRateProvider` no Application e implementação no Infrastructure chamando a API SGS do Banco Central (CDI série 12, IPCA série 433). A Selic ficou de fora porque nenhum `IndexType` usa.
4. Adicionar retry com `Microsoft.Extensions.Http.Resilience`, justificando o pacote novo na spec, como pede o `CLAUDE.md`.
5. Implementar um BackgroundService diário que busca a cotação do último dia útil. Ele precisa ser idempotente (upsert por data) e, na primeira execução, carregar o histórico.
6. Calcular o pós-fixado: fator diário = 1 + (CDI do dia × percentual contratado), acumulado por produtório. Definir na spec as casas decimais do fator diário e do acumulado seguindo a convenção da B3.
7. Calcular o IPCA+: taxa prefixada composta com a inflação do período. No mês sem IPCA divulgado, repetir a última variação publicada e marcar a projeção como estimada.
8. Aplicar o IOF regressivo: tabela de 30 dias (96% no dia 1, zero a partir do dia 30) cobrada sobre o rendimento antes do IR. O IR passa a incidir sobre o rendimento já sem o IOF, e o consolidado da RN-07 ganha `TotalIofAmount`.
9. Migrar o PreFixed para base 252 em dias úteis (RN-01) e remover a seção `IndexRates` do `appsettings.json` junto com o `IndexRatesOptions`. Os testes da v1 afetados recebem valores novos, conferidos à mão pelo especialista.
10. Expor `GET /api/indexes/{indexType}?from=&to=` e atualizar a projeção e o consolidado para usar os índices reais.

### Critérios de conclusão

- [x] `SPEC-F7-EXECUCAO.md` commitada antes do primeiro commit de código da fase (commit `9353869`, antes do código em `bd85c61`; CI #4 verde no PR #1)
- [x] `CountBusinessDays` confere em três casos verificados à mão: um período com feriado nacional, a virada de ano e o Carnaval
- [x] O job grava CDI e IPCA, e rodar duas vezes no mesmo dia não duplica registros
- [x] Se a API do BC cair, a aplicação continua de pé: retry com backoff e erro registrado no log
- [x] Um CDB 100% do CDI num período real bate com a Calculadora do Cidadão do BC, com diferença de no máximo R$ 0,01 sobre R$ 1.000
- [x] Testes da v1 do PreFixed atualizados para base 252, com valores conferidos à mão e nenhum teste antigo removido sem substituto
- [x] IOF testado nos dias 1, 15, 29 e 30, e LCI pagando IOF mesmo isenta de IR (LCA tem IOF zero pelo Decreto 6.306/2007, art. 32, § 2º, V; ver RN-11)
- [x] Cada RN nova tem testes (skill `testes-xunit`), com o cliente HTTP testado por um `HttpMessageHandler` stub `private sealed`, sem biblioteca de mock
- [x] README explica as regras novas e traz um exemplo de chamada

Status: **concluída** em 02/11/2026 (PRs #1 e #2). Spec, revisão, validação e QA em `docs/SPEC-F7-EXECUCAO.md`, `docs/REVISAO-ESPECIALISTA-F7.md`, `docs/VALIDACAO-F7.md` e `docs/QA-F7.md`.

### Pendências herdadas da F7

Achados da revisão do PR #2, nenhum bloqueante. Os dois primeiros entram na F8, que já mexe em retry, logs e alertas.

- [x] **CDI descartado buscado de novo para sempre.** Cotação de CDI em dia não útil é descartada, mas a última data importada não avança: toda execução busca a mesma data e registra o mesmo aviso. Tratar antes de criar alertas sobre o log do job. Resolvida na F8: a busca parte do próximo dia útil após a última cotação (`VALIDACAO-F8.md`).
- [x] **JSON truncado sem retry.** O `SgsNonJsonResponseHandler` só trata como falha transitória o corpo que não começa com `{` ou `[`; um JSON truncado que começa com `{` falha sem nova tentativa. Resolvida na F8: o corpo precisa ser JSON bem formado por inteiro (`VALIDACAO-F8.md`).
- [x] **R-01 ao vivo.** Repetir entre 21h e 24h de Brasília o cenário do `QA-F7.md` (tabela de cotações vazia, projeção sem data) para confirmar fora do teste de unidade que "hoje" é a data de Brasília. Executado em 09/11/2026 às 22h de Brasília (01h UTC de 10/11): projeção e resumo sem data deram `elapsedDays 12` e bruto R$ 1003,15, iguais aos de 2026-11-09 e diferentes dos de 2026-11-10 (seção "R-01 ao vivo" do `QA-F7.md`). Repetido na imagem do Dockerfile com o contêiner em UTC (`docker exec date` = UTC), mesmos valores.

## Manutenção

- [x] **Calendário ANBIMA só até 2030.** A partir de 2031 a importação de CDI falha (data fora da cobertura) e projeções com data posterior devolvem 400. Estender o seed com os feriados publicados pela ANBIMA (planilha até 2078) antes do fim de 2030, de preferência já até 2050. Feito em 12/11/2026: o seed cobre 2020 a 2050 (399 datas, 260 novas), inseridas pela migration nova `ExtendAnbimaHolidaysTo2050`, com a `AddHolidaysAndIndexRates` intacta. As datas foram geradas por algoritmo (Páscoa gregoriana de Meeus/Jones/Butcher, com fixos e móveis), e o mesmo gerador reproduz exatamente as 139 datas de 2020 a 2030 já semeadas (`AnbimaHolidaySeedAlgorithmTests`). O `especialista-renda-fixa` conferiu as 13 datas de cada ano de 2031 a 2050 nas páginas anuais `fer_nacionais/AAAA.asp` da ANBIMA e conferiu Páscoa, Carnaval, Paixão e Corpus Christi de 2035, 2038, 2043, 2044 e 2049 contra a tabela de Páscoa do US Census. A planilha `feriados_nacionais.xls` continuou ilegível. Novos testes de contagem por ano, de datas de referência, de dias úteis (2035: 249; 2038: 251; 2043: 249; 2044: 251), de projeção em 2035 (200) e após 2050 (400 citando 2020-01-01 a 2050-12-31), e de importação de CDI em 2035 sem erro de cobertura. Total: 683 testes verdes, antes 659.
- [x] **Contrato para o front (L-01 e L-03).** A projeção e o resumo da carteira passam a dizer qual data de referência foi usada, e o resumo passa a devolver as posições incluídas. A projeção ganha `referenceDate` (a data pedida) e `applicationDate` (a data do aporte). O resumo ganha `referenceDate` na raiz, sempre presente (inclusive com a carteira vazia, caso em que a data padrão passa a ser resolvida e uma falha de calendário responde 400), e `positions`, cada item com `projection` e `asset`, saídos da mesma lista de projeções que alimenta os totais. Só aditivo: nenhum campo existente mudou, o Domain ficou intocado, sem migration e sem pacote novo. Feito em 16/11/2026, conforme `docs/SPEC-CONTRATO-FRONT.md`. Total: 712 testes verdes, antes 683.

## F8 — Entrega contínua da imagem e pendências da F7

Decisão de 08/11/2026: a publicação em nuvem ficou adiada (ver "Adiado: publicação em nuvem com Terraform"). Terraform que nunca rodou contra um ambiente real não prova nada, então a F8 entrega o que dá para provar sem nuvem: a cada merge, uma imagem versionada, validada contra um PostgreSQL de verdade no próprio pipeline e publicada no GitHub Container Registry, que é gratuito.

### Passos

1. Escrever `docs/SPEC-F8-EXECUCAO.md` com o escopo desta seção.
2. Resolver as duas primeiras "Pendências herdadas da F7" (CDI descartado buscado de novo e JSON truncado sem retry), com o teste antes da correção.
3. Criar `GET /health`, respondendo 200 quando o processo está de pé, com teste.
4. Criar o workflow `release.yml`: em push na `main`, depois do CI verde, faz o build da imagem e o push no GHCR (`ghcr.io/matheuscardosolazzarini/renda-fixa-api`) com a tag do SHA do commit, usando só o `GITHUB_TOKEN` (permissão `packages: write`).
5. Gerar o migration bundle do EF Core (`dotnet ef migrations bundle`) no pipeline e anexá-lo como artefato da execução.
6. Smoke test no runner: um PostgreSQL 16 como service container, o bundle aplicando as migrations nele, a imagem publicada subindo com `IndexRatesImport:Enabled=false` e respondendo 200 em `/health` e em `GET /api/assets`. Só depois disso a imagem recebe a tag `latest`; se o smoke falhar, a execução falha e `latest` continua apontando para a versão anterior.
7. README: badge do `release.yml`, como rodar a imagem publicada com o bundle e por que a publicação em nuvem está adiada.

### Critérios de conclusão

- [x] As duas pendências herdadas da F7 resolvidas, cada uma com teste escrito antes da correção
- [x] `GET /health` responde 200, com teste
- [x] Um merge na `main` publica no GHCR uma imagem com a tag do SHA, sem nenhum passo manual (execução [42567411650](https://github.com/matheuscardosolazzarini/renda-fixa-api/actions/runs/42567411650), merge `081c5d5`)
- [x] O smoke test aplica o bundle num PostgreSQL limpo e a imagem responde 200 em `/health` e `/api/assets`; um smoke que falha marca a execução como falha e não move a tag `latest` (smoke aprovado e `latest` movida na execução 42567411650; fora da `main`, `latest` não se move na execução [42566999125](https://github.com/matheuscardosolazzarini/renda-fixa-api/actions/runs/42566999125); o smoke reprovado foi provado localmente, ver `VALIDACAO-F8.md`)
- [x] Nenhum segredo novo no repositório nem nos logs do Actions (só o `GITHUB_TOKEN`)
- [x] README com o badge, as instruções para rodar a imagem e o motivo do adiamento da nuvem

Status: **concluída** em 09/11/2026 (PR #3, merge `081c5d5`; 591 testes; `docs/SPEC-F8-EXECUCAO.md`, `docs/VALIDACAO-F8.md`, `docs/QA-F8.md`). Os três critérios do pipeline foram fechados pelas execuções reais do `release.yml` descritas em `VALIDACAO-F8.md`. O pacote do GHCR nasce privado e só o Matheus o torna público nas configurações do pacote.

### Riscos do QA da F8

O QA exploratório (`docs/QA-F8.md`) deixou 17 riscos e 3 bugs de documentação. Decisão de 09/11/2026 (emenda pós-QA da `docs/SPEC-F8-EXECUCAO.md`): nenhum fica pendente. Cada um foi corrigido ou aceito com o motivo abaixo.

**Aceitos:**

| Risco | Motivo |
|---|---|
| R-08: banco fora do ar responde 500 em vez de 503 | Tratado no `/health/ready` da F10, que passa a checar o PostgreSQL. |
| R-09: banco congelado leva até 45 s para a primeira requisição falhar | Tratado no `/health/ready` da F10. O `/health` atual não consulta o banco e não é afetado. |
| R-11: o bundle cria o banco quando o nome na connection string está errado | Comportamento do EF, que cria o banco ao aplicar as migrations. Documentado no README, com o aviso de conferir o nome do banco antes de rodar o bundle. |
| R-16: o provedor recua um dia quando `from == to` | Efeito nulo: a janela recuada cai num dia sem dados. O contorno é mantido porque o 400 do SGS para `dataInicial == dataFinal` pode voltar; o comentário do provedor foi atualizado com o que o QA observou. |
| CI rodando duas vezes por merge | Decisão da spec: mantém o badge do `ci.yml` válido e o `workflow_call`. O repositório é gratuito para Actions. |
| R-15: as tags de candidatas se acumulam no GHCR | A limpeza fica para quando o volume de imagens importar. Na F11, a imagem `-migrator` dobra o acúmulo de tags candidatas (uma por SHA); sem custo. |
| Digest do `postgres` do smoke não é atualizado pelo Dependabot | O Dependabot não atualiza imagem de `services:` de workflow; o `docker` em `/` cobre só o Dockerfile. A troca do digest é manual e está dita em comentário no `release.yml` e no `dependabot.yml`. |

**Corrigidos na emenda:** R-01 a R-07, R-10, R-12 a R-15, R-17 e B-01 a B-03. O R-15 do smoke com o arquivo do workspace também foi corrigido, e não aceito: o bundle passou a um job próprio (`contents: read`) e o smoke aplica o artefato baixado. As correções e a evidência estão em `docs/VALIDACAO-F8.md`, na seção de correções pós-QA.

Não há item pendente do QA da F8. Os três critérios de pipeline foram fechados pelas execuções reais do `release.yml`, como diz o status da fase.

## Adiado: publicação em nuvem com Terraform

Retomado em 19/11/2026 como **F11 — Nuvem na AWS** (ver abaixo). O texto desta seção fica como histórico da decisão sobre o Azure.

Em 08/11/2026 a assinatura "Azure subscription 1" estava `Disabled` (fim do crédito de avaliação): ela aceita leitura, mas não escrita, e por isso o PostgreSQL está parado e o Container App quebrado. Não há orçamento para reativá-la. Terraform continua sendo a escolha de IaC (decisão de 02/11/2026); a fase volta quando houver um destino. Dois caminhos avaliados:

- **Azure por uso, só com franquias gratuitas:** Container Apps (franquia mensal por assinatura), PostgreSQL no Neon (plano gratuito), imagem no GHCR, logs sem Log Analytics e alerta de orçamento. Exige cartão; o alerta avisa, mas não bloqueia gasto. Antes de reativar, apagar os recursos antigos, senão o PostgreSQL volta a cobrar.
- **Plataforma gratuita sem cartão** (Render, Koyeb) com Neon: custo zero garantido, sem Azure no currículo.

O rascunho da spec para o Azure, já revisado pelo `revisor-arquitetura` (3 bloqueantes e 13 achados importantes incorporados), está em `docs/RASCUNHO-IAC-AZURE.md` e serve de ponto de partida. Recursos existentes em `rg-renda-fixa`, conferidos em 08/11/2026:

| Recurso | Tipo |
|---|---|
| `pg-renda-fixa` | PostgreSQL Flexible Server |
| `workspace-rgrendafixa2ZEb` | Log Analytics workspace |
| `renda-fixa-api-env` | Container Apps Environment |
| `cab1c9c07832acr` | Container Registry |
| `renda-fixa-api` | Container App |

## F9 — Qualidade: Testcontainers, NetArchTest e Stryker

Comece pelo Testcontainers. É o que mais aumenta a confiança nos repositórios e no job de indexadores da F7, que hoje só são testados contra o InMemory.

### Passos

1. Escrever `docs/SPEC-F9-EXECUCAO.md`, justificando os pacotes novos (`Testcontainers.PostgreSql`, `NetArchTest.Rules`) e a ferramenta Stryker.NET.
2. Migrar os testes de repositório para `Testcontainers.PostgreSql`. O banco sobe por coleção de testes e as migrations rodam no setup. Usar o `WebApplicationFactory` que já está no projeto de testes da API para os testes de ponta a ponta.
3. Cobrir os repositórios, os endpoints principais e o job de indexadores, com a API do BC simulada por stub de `HttpMessageHandler`.
4. Escrever as regras de camada do `CLAUDE.md` com NetArchTest: o Domain não referencia nenhum outro projeto, o Application não referencia Infrastructure e os controllers não acessam o `DbContext`.
5. Rodar o Stryker.NET no projeto Domain, onde ficam os cálculos, e escrever testes que matem os mutantes sobreviventes.
6. Colocar os testes de integração no `ci.yml` (o runner Ubuntu já vem com Docker). O Stryker é lento, então fica num workflow separado, manual ou semanal.

### Critérios de conclusão

- [x] Os testes de integração rodam com `dotnet test`, local e no CI, sem PostgreSQL instalado na máquina (local: 659 testes verdes com Docker; CI: provado no PR #11, execução [42725508992](https://github.com/matheuscardosolazzarini/renda-fixa-api/actions/runs/42725508992), e de novo na `main` depois do merge `699aa29`, com CI e Release verdes)
- [x] Violar uma regra de arquitetura de propósito quebra o build (testar uma vez e desfazer) (prova do P5 e reprodução independente do QA, `docs/QA-F9-parteA.md`, QA9-17)
- [x] Mutation score do Domain em pelo menos 80% (99,33%, `docs/VALIDACAO-F9.md`)
- [x] O relatório do Stryker fica salvo como artifact do workflow (artefato `stryker-report` publicado pela execução manual do `mutation.yml`, [42727252936](https://github.com/matheuscardosolazzarini/renda-fixa-api/actions/runs/42727252936))
- [x] Nenhum teste depende da ordem de execução ou dos dados de outro teste (banco por teste; limitação do xUnit 2 na inversão de ordem registrada em `docs/VALIDACAO-F9.md`)

Status: **concluída** em 09/11/2026 (PR #11, merge `699aa29`; 659 testes, antes 591; `docs/SPEC-F9-EXECUCAO.md`, `docs/VALIDACAO-F9.md`, `docs/QA-F9.md`). Os dois critérios que dependiam do GitHub foram fechados pelas execuções reais descritas em `VALIDACAO-F9.md`.

### Riscos do QA da F9

O QA exploratório (`docs/QA-F9.md` e `docs/QA-F9-parteA.md`) não achou nenhum bug. Decisão de 09/11/2026: cada risco termina corrigido ou aceito com o motivo abaixo. A evidência das correções está em `docs/VALIDACAO-F9.md`, seção "Correções pós-QA".

**Corrigidos**

| Risco | Correção |
|---|---|
| R9-04: a fixture só traduzia `DockerUnavailableException` | `PostgreSqlFixture` traduz qualquer falha ao subir o contêiner na mensagem em português, agora citando `DOCKER_HOST`, com a exceção original como `InnerException`. Dois testes novos. Conferido com um `DOCKER_HOST` malformado de verdade |
| A-R1 e A-R2: a regra 3 só olhava o namespace dos controllers | Teste novo: nenhum tipo do Domain, da Application ou da Api depende de `DbContext`, do contexto da Infrastructure nem de Npgsql. Provado com duas violações descartáveis fora de `Controllers` (vermelho com os dois tipos nomeados; removidas, verde) |
| A-R4: o teste de arquitetura era o último passo do `ci.yml` | Passa a rodar logo depois do build, antes de qualquer passo com Docker |
| A-R5: commit só de testes gerava release completo | `release.yml` ganhou `paths-ignore` para `tests/**` (que inclui o `stryker-config.json`) e `.github/workflows/mutation.yml`. O `ci.yml` continua rodando no push à `main` |
| A-R7: sem `global.json` | `global.json` fixa o SDK 8.0.100 com `rollForward: latestFeature` |
| R9-02: `StrykerOutput/` no contexto do `docker build` | Entrou no `.dockerignore`; o README ensina a apagar a pasta |
| R9-01: `dotnet stryker` fora do diretório certo | README diz para rodar sempre de dentro de `tests/FixedIncome.Domain.Tests` e explica o que acontece nos outros lugares |
| A-R6 e A-R8: README sem o aviso do `schedule`, sem o SDK 8 e sem o motivo das duas imagens | README corrigido. A imagem ficou `postgres:16` nos testes (a mesma do smoke do `release.yml`) e `postgres:16-alpine` no Compose, com o motivo escrito |
| A-R9: `ESPECIFICACAO.md` e `CLAUDE.md` discordavam sobre o `graphify-out/` | Vale o `.gitignore`: o grafo é local e não é versionado. A linha do `CLAUDE.md` foi corrigida |

**Aceitos**

| Risco | Motivo |
|---|---|
| R9-03: um Apache na porta 8080 da máquina do Matheus | Ambiente da máquina, não do projeto. O Compose sobe sem erro; `localhost` cai na API e `127.0.0.1` no Apache |
| R9-05: a mensagem de "sem Docker" repetida por teste | Comportamento do xUnit: a fixture falha uma vez por teste da coleção. O README avisa e manda ler a primeira mensagem |
| R9-06: duas suítes ao mesmo tempo ficam mais lentas | Rodar duas execuções da solução em paralelo na mesma máquina divide o Docker e a CPU. O teto de 60 s vale para uma execução (31 s medidos) |
| QA9-03c: engine do Docker pausada | O Docker Desktop 29.7.2 não tem comando de pausa na CLI; o caso fica coberto pelo Docker parado de verdade (QA9-03b) |
| QA9-09c: `dotnet stryker` sem o pacote no cache do NuGet | Exigiria limpar o cache do NuGet do Matheus. Só a metade que roda sem restaurar foi observada |
| QA9-05b: Ctrl+C manual | Decisão do Matheus: só a morte forçada (QA9-05a) |
| `ci.yml` rodando duas vezes por push na `main` | Já aceito na F8 (ver "Riscos do QA da F8") |

## F10 — Observabilidade, cache e eventos (opcional)

Entre nesta fase só se as vagas que você estiver mirando pedirem esses itens. Cada um pode ser feito de forma independente.

- **Observabilidade:** OpenTelemetry com traces, métricas e logs indo para o Application Insights. O `/health` da F8 se divide em `/health/live` e `/health/ready`, com o ready checando o PostgreSQL.
- **Redis:** cache das séries de indexadores. Como o dado muda uma vez por dia, o TTL vai até o próximo dia útil.
- **Eventos:** publicar `ContributionMade` e `PositionMatured` usando outbox no PostgreSQL e um worker que envia para o Service Bus ou o RabbitMQ.

### Critérios de conclusão

- [ ] Uma requisição aparece como trace de ponta a ponta no Application Insights, da API até o banco
- [ ] A segunda consulta de indexador no mesmo dia não chega ao banco (conferido no trace)
- [ ] Com o broker fora do ar, o evento não se perde: fica no outbox e é enviado quando o broker volta

## F11 — Nuvem na AWS

Decisão de 19/11/2026: a publicação em nuvem volta com destino na AWS, num ambiente **efêmero**. Nada que cobre por hora fica ligado fora de uma demo. Antes de existir conta, a configuração é validada no emulador Floci. O detalhamento, as decisões D1 a D6 e a revisão do `revisor-arquitetura` estão em `docs/SPEC-F11-EXECUCAO.md` (aprovada em 19/11/2026).

A regra mais importante da fase é de custo: a conta fica no Free account plan e nunca recebe upgrade, e o ambiente tem prazo de validade com destruição automática, verificação de que nada sobrou, orçamento com alerta e travas que reprovam recurso caro.

### Passos

0. Criar a conta (cadastro "advanced", Free account plan, MFA no root) e confirmar plano, região e serviços disponíveis.
1. Esqueleto do Terraform em `infra/aws/`, com override do Floci fora do versionamento.
2. Rede e banco (RDS sem acesso público, senha fora do state por escrita única).
3. Aplicação: ECS Fargate, ALB, logs e secret.
4. Imagem de migração (`Dockerfile.migrator`) publicada pelo `release.yml` junto com a da API.
5. Travas: verificação de zerado e trava de custo sobre o plano.
6. Workflow `infra-aws.yml` (validar, subir, destruir, limpar e agendado) e bootstrap no CloudShell.
7. README.
8. Validação ao vivo com o Matheus.

### Critérios de conclusão

Sem conta na AWS:

- [x] `fmt -check -recursive`, `validate` e `terraform test` verdes (57 runs, `VALIDACAO-F11.md`, 23/11/2026)
- [ ] Ciclo no Floci (`apply` com `service_desired_count = 0` e `destroy`) verde no PR (provado localmente em `VALIDACAO-F11.md`; falta a execução no PR)
- [x] A trava de custo reprova planos com NAT, Multi-AZ e `desired_count = 2` (69 casos e plano real do Floci, `VALIDACAO-F11.md`)
- [x] A verificação de zerado reprova um ambiente com recurso sobrando e aprova um vazio (Floci: 22 achados, depois aprovada; 19 casos, `VALIDACAO-F11.md`)
- [x] A imagem de migração aplica as migrations num PostgreSQL limpo e a API sobe em seguida (`VALIDACAO-F11.md`)
- [x] Senha e connection string fora do state (prova local) (`VALIDACAO-F11.md`)
- [x] Nenhum segredo, state ou `*.tfvars` com segredo no repositório (busca em 317 arquivos, `VALIDACAO-F11.md`)
- [x] `actionlint` e `zizmor` sem achado no `infra-aws.yml` e no `release.yml` (zizmor 1.32.0 nas duas personas; no `release.yml`, `self-repository` suprimido com comentário por decisão do Matheus de 20/11/2026, `VALIDACAO-F11.md`)
- [x] `dotnet build` sem warning e `dotnet test` verde, com 712 testes ou mais (712, `VALIDACAO-F11.md`)

Ao vivo (só marcados com evidência):

- [ ] `subir` publica a API pelo DNS do ALB, com smoke verde e `plan` seguinte sem diferença
- [ ] A importação do BC termina sem erro no primeiro ciclo
- [ ] O TTL vencido destrói tudo sem passo manual, e a verificação de zerado passa
- [ ] `subir` cancelado é limpo pelo `limpar`; `destruir` manual termina com zerado verde
- [ ] Nenhuma senha ou connection string nos logs do Actions
- [ ] Custo bruto das subidas conferido no Cost Explorer e registrado
- [ ] A conta continua no Free account plan ao fim da fase

### Pendências da auditoria de segurança (06/12/2026)

Pistas da auditoria que dependem da AWS e ficaram fora da F14 (decisão de 07/12/2026). Entram junto
com a validação ao vivo da F11. Relatório em `security-audits/renda-fixa-api/run-1`, fora do
repositório.

- [ ] **Deploy por digest (pista 4).** O deploy pega a imagem do GHCR pela tag SHA, que pode ser
  sobrescrita, e o `release.yml` publica a tag antes do smoke passar. Implantar pelo digest e
  publicar só depois do smoke.
- [ ] **Usuário próprio no RDS.** A API usa o usuário master; criar um usuário só com as permissões
  de que ela precisa.
- [ ] **SSL na conexão com o RDS.** Usar `SSL Mode=VerifyFull` com o certificado da AWS.

## F12 — Contrato v2 para o front

Decisão de 26/11/2026: o front `renda-fixa-web` foi redesenhado para um público leigo e passou a
mostrar o valor no vencimento, o CDI e a inflação acumulados e o total de cada título. Sem
mudança na API, o front teria de calcular dinheiro, o que a D-07 da arquitetura dele proíbe. A
F12 entrega esses dados prontos. A validação ao vivo da F11 fica adiada e não bloqueia esta
fase.

### Antes de começar

- [x] RN-12 a RN-14, os dois endpoints novos e a F12 registrados em `ESPECIFICACAO.md`, com a
  decisão da projeção futura na tabela de decisões técnicas
- [x] `/executar-fase` aceita a F12 com a F9 como fase anterior

### Passos

1. RN-12: carregamento de mercado com taxas projetadas depois da última cotação (CDI constante e
   IPCA pela média geométrica de 12 meses) e `isProjected` na projeção, no consolidado e nos
   itens do consolidado.
2. RN-13: `GET /api/indexes/{indexType}/accumulated`, com `effectiveTo`.
3. RN-14: `GET /api/assets/{id}/projection`, com totais pela RN-07 e a lista de aportes.
4. Swagger, teste do `swagger.json`, `FixedIncome.Api.http` e README.

### Critérios de conclusão

- [x] A projeção de um CDB 100% do CDI com data futura bate com o caso de referência do
  `especialista-renda-fixa`, calculado com a última taxa diária (casos 1, 1-bis, 2, 3, 3-bis e
  3-ter em `PositionCdiFutureProjectionTests`; smoke com bruto recalculado por fora)
- [x] A projeção de um IPCA+ com data futura usa a média geométrica de 12 meses e bate com o caso
  de referência; mês encerrado e não divulgado continua com `isEstimated` (casos 6 e 6-bis,
  1.025,42 e 1.030,01, com as duas marcas verdadeiras)
- [x] Lacuna de cotação anterior à última cotação continua 400, e data posterior à cobertura do
  calendário também (testes de Domain, Application e Api; smoke com lacuna, importação parada e
  data em 2051)
- [x] O CDI acumulado de um período bate com a Calculadora do Cidadão do Banco Central, com
  diferença de no máximo R$ 0,01 sobre R$ 1.000 (01/09 a 01/10/2026: 1,01081673 e R$ 1.010,82,
  diferença R$ 0,00; outros cinco períodos na validação e no QA, todos com R$ 0,00)
- [x] Acumulado com `to` posterior à última cotação devolve `effectiveTo` em vez de erro
- [x] Na projeção por título, os totais são iguais à soma dos itens; título sem aportes responde
  200 com zeros, e título inexistente responde 404
- [x] Só aditivo: o teste do `swagger.json` mostra os campos e endpoints novos e nenhum campo
  existente alterado (lista fechada com tipo e formato da projeção e do resumo)
- [x] `dotnet build` sem warning e `dotnet test` verde, com 712 testes ou mais (863)
- [x] Mutation score do Domain continua em 80% ou mais (96,96%)

Status: **concluída** em 27/11/2026 (PR #20, merge `9174345`; 863 testes, antes 712;
`docs/SPEC-F12-EXECUCAO.md`, `docs/VALIDACAO-F12.md`, `docs/QA-F12.md`). A regra de 7 casas do
fator do IPCA no acumulado (D-10) reproduziu a Calculadora do Cidadão em 17 de 17 períodos, mas
segue inferida das saídas dela, não de metodologia publicada pelo BC. O QA não achou bug; dos 11
riscos, todos de severidade baixa, os riscos 4, 5 e 7 foram corrigidos antes do commit e os outros oito
ficam registrados em `docs/QA-F12.md`.

### Pendências herdadas da F12

Riscos da triagem do `docs/QA-F12.md`, todos de severidade baixa e nenhum bloqueante. Os riscos 4 (mensagem de `from == to` no acumulado de CDI), 5 (README do acumulado do IPCA) e 7 (prefixo e aviso de banco no `.http`) já foram corrigidos na própria F12.

- [ ] **Datas em formatos ambíguos aceitas (risco 1).** `01/09/2026` é lido como `MM/dd` (9 de janeiro), e `2026-9-1`, `2026/09/01` e data com hora também são aceitos em `from`, `to` e `referenceDate`. A correção recusa formatos fora de `yyyy-MM-dd` e muda o contrato também das rotas antigas, por isso fica fora da F12. QA: A01, A12.
- [ ] **Parâmetro repetido sem aviso (risco 2).** Com o mesmo parâmetro de query repetido, a API usa o primeiro valor e ignora os demais sem avisar. QA: A01, A12.
- [ ] **`indexType` com espaços aceito (risco 3).** `%20Cdi%20` é aceito nas duas rotas, a de cotações e a do acumulado. QA: A02.
- [x] **Mensagens de IPCA sem identificar posição ou título (risco 8).** Resolvida na F16: toda falha no resumo e na projeção por título cita o nome do investimento. No resumo e na projeção por título, as mensagens de IPCA não dizem a qual posição ou título se referem, ao contrário das de CDI (a spec só manda identificar no CDI). QA: B07a, B08.
- [ ] **Acumulado de CDI com lacuna sem o aviso da importação (risco 9).** A lacuna antes da última cotação responde 400 de cotação ausente, sem o aviso da importação que a projeção traz. QA: B03.
- [ ] **Mensagens diferentes para a mesma lacuna de IPCA (risco 10).** A mesma lacuna gera a mensagem da janela de 12 meses para um aporte e a de cotação ausente para outro; as duas citam o mês. QA: B07c.
- [ ] **Projeções longas lentas (risco 11).** Com centenas de aportes e data distante, a resposta passa de 1 s: o resumo de 262 posições em 2050-12-30 levou de 2,7 a 3,0 s; com a data padrão, fica abaixo de 0,15 s. QA: B10.
- [ ] **Fora da F12: `PreFixed` no enum do Swagger.** O enum `IndexType` do Swagger lista `PreFixed`, que as rotas de cotação recusam com 400. QA: A28.
- [ ] **Fora da F12: escala da taxa no `PUT` de título.** `PUT /api/assets/{id}` devolve `"rate":13` e o `GET` do mesmo título devolve `12.000000`, formato diferente entre respostas do mesmo recurso. QA: A29.

## F13 — Contrato v3 para o front

Decisão de 27/11/2026: a análise do `DESIGN.md` do front mostrou quatro dados que as telas usam e
que o front só conseguiria calculando, o que a D-07 dele proíbe: o ganho líquido, a data em que o
imposto de cada depósito cai, a data em que o IOF zera e os totais de cada título na lista. A F13
entrega os quatro prontos, sem mudar nenhum campo existente. A liquidez do título ficou de fora: o
front deixou de mostrá-la.

### Antes de começar

- [x] RN-15 a RN-18 e a F13 registradas em `ESPECIFICACAO.md`
- [x] `/executar-fase` aceita a F13

### Passos

1. RN-15: `netYield` na projeção e `totalNetYield` no consolidado e na projeção por título.
2. RN-16 e RN-17: `nextTaxRate`, `nextTaxRateDate` e `iofFreeDate` na projeção da posição, também
   nos itens do consolidado e da projeção por título.
3. RN-18: `byAsset` no consolidado.
4. Swagger, teste do `swagger.json`, `FixedIncome.Api.http` e README.

### Critérios de conclusão

- [x] `netYield` e `totalNetYield` fecham com `líquido − investido` em todos os casos de referência,
  inclusive com IOF
- [x] As fronteiras da RN-16 batem com os casos de referência do `especialista-renda-fixa`: dias 180,
  181, 360, 361, 720 e 721, título isento e faixa depois do vencimento
- [x] As fronteiras da RN-17 batem: dias 29 e 30, LCA, LCI e data depois do vencimento
- [x] Em `byAsset`, os totais de cada título são iguais à soma dos itens de `positions` dele e iguais
  aos da projeção por título na mesma data
- [x] Só aditivo: o teste do `swagger.json` mostra os campos novos e nenhum campo existente alterado
- [x] `dotnet build` sem warning e `dotnet test` verde, com 863 testes ou mais (975)
- [x] Mutation score do Domain continua em 80% ou mais (97,15%)

Status: **concluída** em 27/11/2026 e mergeada na `main` (PR #21; 975 testes, antes 863;
`docs/SPEC-F13-EXECUCAO.md`, `docs/VALIDACAO-F13.md`, `docs/QA-F13.md`). O QA comparou a fase com a
`main` em 1793 rotas, sobre a cópia da carteira, e não achou nenhum campo antigo diferente. Não
houve bug; dos três riscos, todos de severidade baixa, o risco 1 foi corrigido antes do commit e os
riscos 2 e 3 ficam em "Pendências herdadas da F13".

### Pendências herdadas da F13

Riscos da triagem do `docs/QA-F13.md`, todos de severidade baixa e nenhum bloqueante. O risco 1 (o README não dizia que título vencido devolve `nextTaxRate`, `nextTaxRateDate` e `iofFreeDate` nulos) já foi corrigido na própria F13.

- [ ] **Zero em duas formas (risco 2).** `netYield` zero sai `0.00` nos itens e `totalNetYield` sai `0` com carteira vazia ou título sem aporte, como `taxAmount` e `iofAmount` já saíam antes da fase. QA: A08, A14, B00.
- [ ] **Consolidado mais pesado (risco 3).** Com `byAsset` e os campos novos, a resposta de 907 itens cresce 23% e o tempo sobe de 8% a 12% contra a `main`; agrava o risco 11 da F12 sem mudar a ordem de grandeza. QA: B04.

## F14 — Endurecimento pós-auditoria

Decisão de 07/12/2026: a auditoria de segurança de 06/12/2026 (skill da Cloudflare, run-1) não
confirmou nenhum achado, mas deixou cinco pistas e alguns ajustes de configuração. A F14 corrige o
que dá para testar localmente. O que depende da AWS ficou em "Pendências da auditoria de segurança"
da F11, e a paginação das listas ficou para uma fase junto com o front, porque muda o contrato.

### Antes de começar

- [x] RN-19, o complemento da RN-06 e a decisão do limite de escritas registrados em `ESPECIFICACAO.md`
- [x] `/executar-fase` aceita a F14

### Passos

1. RN-19: teto da taxa por indexador no domínio, e estouro de `decimal` no cálculo do CDI
   (`IndexAccumulation.CdiFactor`) convertido em erro de domínio, como no `DecimalMath.Pow`.
2. RN-06 sob concorrência: a alteração de datas do título e o registro de aporte não podem gravar
   uma posição fora da vigência, com teste de integração contra PostgreSQL real.
3. Limite de escritas: RateLimiter nas rotas de escrita, com forwarded headers para o ALB.
4. Docker Compose: portas 5432 e 8080 publicadas só em `127.0.0.1`.
5. Repositório: `.claude/settings.local.json` fora do versionamento, `appsettings.Development.json`
   fora da imagem e `packages.lock.json` do NuGet com restore travado no CI e no Dockerfile.
6. Swagger, teste do `swagger.json` (429 nas escritas), `FixedIncome.Api.http` e README.

### Critérios de conclusão

- [x] Taxa acima do teto da RN-19 é rejeitada com 400 no cadastro e na alteração, nas fronteiras de
  cada indexador (no teto aceita, acima rejeita)
- [x] Nenhuma combinação de taxa e período no cálculo do CDI responde 500: o estouro vira 400 com
  mensagem de domínio
- [x] O teste de concorrência da RN-06 contra PostgreSQL real não grava posição fora da vigência
- [x] A 31ª escrita do mesmo IP no mesmo minuto recebe 429; leituras não são limitadas
- [x] `docker compose config` mostra as portas ligadas só a `127.0.0.1`
- [x] `.claude/settings.local.json` fora do git, a imagem sem `appsettings.Development.json` e o
  restore com `--locked-mode` verde (imagem e restore travado aprovados na validação; arquivo retirado do índice
  com `git rm --cached` no commit da fase e coberto pelo `.gitignore`)
- [x] `dotnet build` sem warning e `dotnet test` verde, com 975 testes ou mais (1045)
- [x] Mutation score do Domain continua em 80% ou mais (96,64%)

Status: **concluída** em 08/12/2026 e mergeada na `main` (PR #23; 1045 testes, antes 975;
`docs/SPEC-F14-EXECUCAO.md`, `docs/VALIDACAO-F14.md`, `docs/QA-F14.md`). Primeira fase implementada pelo
Codex (`/executar-fase-codex`). O QA achou dois 500 que vinham da `main` (aporte contra `DELETE`
simultâneo e acumulado de IPCA estourado), corrigidos e reexecutados antes do commit.

### Pendências herdadas da F14

Da triagem do `docs/QA-F14.md`, nenhuma de severidade alta.

- [ ] **Front: limite de escritas no e2e.** O `e2e/compose.yml` do `renda-fixa-web` precisa de
  `RateLimiting__WritesPerMinute` alto (ex.: 1000), como o `docker-compose.yml` da API; não foi
  alterado daqui (D-01 do front).
- [ ] **Título legado estourado derruba o consolidado (risco médio).** Um título acima do teto que
  estoure leva o resumo inteiro a 400, mesmo com títulos válidos. QA: R05, X01.
- [ ] **`KnownNetworks` escalar ignorado (risco médio).** `ForwardedHeaders__KnownNetworks=...` sem
  índice é ignorado em silêncio; a forma `__0`, usada no Terraform, funciona. QA: K02.
- [ ] **Mensagem do PUT em título legado (risco médio).** Não diz que é a taxa já gravada que excede o
  teto. QA: R03.
- [ ] **Baixa severidade.** CIDR com espaço ou colchetes aceito (B-2); `Retry-After` sempre 60; 429
  sem `Retry-After` documentado no Swagger; erro de FK registrado como `fail:` pelo EF antes do 409;
  IPv6 e IPv4 mapeado em partições próprias; `indexType` ignorado no PUT. QA: K02, L06, T03, C06, L08,
  R02.

## F15 — Variação mensal dos indexadores

Decisão de 15/12/2026: a tela de CDI e inflação do front (W5) mostra barras mensais com tabela
equivalente, e a variação de cada mês só sairia no front compondo as taxas diárias do CDI, o que a
D-07 dele proíbe, ou com uma chamada ao acumulado por mês (lacuna L-05 do `renda-fixa-web`). A F15
entrega a variação mensal pronta, num endpoint novo. Nenhum campo existente muda.

### Antes de começar

- [x] RN-20 e a F15 registradas em `ESPECIFICACAO.md`
- [x] `/executar-fase` aceita a F15

### Passos

1. RN-20 no domínio: a divisão do período em meses, para CDI e IPCA, reaproveitando o cálculo da
   RN-13.
2. Caso de uso e `GET /api/indexes/{indexType}/monthly?from=&to=`, com o limite de 120 meses.
3. Swagger, teste do `swagger.json`, `FixedIncome.Api.http` e README.

### Critérios de conclusão

- [x] A variação de cada item é igual à do `/accumulated` com o início e o fim daquele item, em CDI
  e IPCA, nos casos de referência do `especialista-renda-fixa`
- [x] O corte do primeiro e do último mês no CDI e o `isPartial` batem nas fronteiras: período
  começando no dia 1 e no meio do mês, terminando no último dia útil e no meio do mês, e mês corrente
  incompleto
- [x] Os meses depois da última cotação ficam fora da lista e o `effectiveTo` bate com o da RN-13
- [x] Período sem cotação responde 200 com lista vazia; `from` depois de `to` e período acima de 120
  meses respondem 400
- [x] Só aditivo: o teste do `swagger.json` mostra a rota nova e nenhum campo existente alterado
- [x] `dotnet build` sem warning e `dotnet test` verde, com 1045 testes ou mais (1135)
- [x] Mutation score do Domain continua em 80% ou mais (94,48%)

Status: **concluída** em 15/12/2026 e mergeada na `main` (PR #24; 1135 testes, antes 1045;
`docs/SPEC-F15-EXECUCAO.md`, `docs/VALIDACAO-F15.md`, `docs/QA-F15.md`). O Matheus decidiu o
`isPartial` pela variação (no IPCA, sempre falso) e o limite de 120 meses pelas datas pedidas; as
duas decisões estão na RN-20. As revisões acharam um 500 com `from` perto de `DateOnly.MaxValue`,
corrigido antes do QA. O QA não achou bug de valor nem 500; os dois bugs de README que ele achou
foram corrigidos no fechamento.

### Pendências herdadas da F15

Da triagem do `docs/QA-F15.md`, todas de severidade baixa e nenhuma criada pela fase, exceto as duas
por desenho.

- [ ] **Front: snapshot do OpenAPI.** `renda-fixa-web/openapi/renda-fixa-api.json` precisa ser
  regenerado para ter a rota `/monthly`. O atalho "10 anos" do front deve limitar `from` a
  2020-01-01, porque a série começa em 2020 (A11).
- [ ] **Preset de 10 anos em 29/02.** Com `to` = 29/02/2028, um `from` = 28/02/2018 (10 anos para
  trás) é recusado, porque o limite conta `from` + 120 meses. Decidir se o limite também aceita
  `to − 120 meses ≤ from` (auditoria do `especialista-renda-fixa`).
- [ ] **Vindas da `main`.** O pool do Npgsql esgota as 100 conexões do PostgreSQL com 100 ou mais
  leituras simultâneas (B02). O IPCA dá 400 de calendário com `holiday` vazia (B09b). `to` em
  30/12/2050 ou 31/12/2050 dá 400 por causa do corte da RN-13 (B09c). A mensagem de lacuna antes de
  2020, que não dizia quando a série começa (A09), foi resolvida na F16.

## F16 — Mensagens de erro para a pessoa

Decisão de 21/12/2026: o front mostra as mensagens de 400 como a API manda, e elas têm nome de campo
em inglês ("Rate deve ser maior que zero."), id de posição, chave de configuração e data em ISO
("Cotação de IPCA ausente para 2019-06."). É a lacuna L-07 do `renda-fixa-web`. A F16 reescreve as
mensagens e separa o campo do texto. Entra junto o endereço do SGS configurável, para a L-06: em
21/12/2026 a importação do Banco Central não terminou a tempo e derrubou o CI do PR #7 do front.

**Cuidado com o front.** Hoje ele descobre o campo do erro pelo começo da mensagem ("Rate ",
"InvestedAmount ", "Não é possível alterar IssueDate"), em `investment-field-errors.ts` e
`deposit-field-errors.ts`. Com as mensagens novas, até o front passar a ler `fields`, o erro deixa de
aparecer junto do campo. O CI do front não quebra, porque usa a imagem da API por SHA fixo. A
rodada do front vem logo depois do merge da F16, no fluxo dele.

### Antes de começar

- [x] RN-21, a decisão do endereço do SGS e a F16 registradas em `ESPECIFICACAO.md`
- [x] `/executar-fase` aceita a F16

### Fora de escopo

- Mudança de status HTTP, de regra de negócio ou de validação: só mudam o texto e o campo novo. A
  exceção são os bugs do QA corrigidos na fase (decisões de 22/12/2026).
- Mudanças no `renda-fixa-web`, inclusive o servidor falso do SGS.
- Valor máximo do depósito por causa da precisão do JSON (QA-W4-05 do front): é regra nova.

### Passos

1. Inventário das mensagens de 4xx (domínio, casos de uso, controllers, model binding, middleware,
   rate limiter e status sem corpo), com o texto atual, o novo e os campos de cada uma. Entra na spec
   e é aprovado pelo Matheus antes do código.
2. `fields` no envelope, do domínio até a resposta.
3. Mensagens novas, com o detalhe técnico no log.
4. Teste que impede a volta das mensagens antigas.
5. `Sgs:BaseUrl`.
6. Swagger, teste do `swagger.json`, `FixedIncome.Api.http` e README.

### Critérios de conclusão

- [x] Toda mensagem do inventário tem um teste com o texto exato e os `fields` da RN-21
- [x] Um teste automático falha se uma mensagem de 4xx tiver identificador em inglês, GUID, chave de
  configuração ou data em ISO, e foi visto falhando com uma mensagem antiga
- [x] A RN-06 devolve `fields` com `issueDate` e `maturityDate`; erro sem campo e sucesso devolvem a
  lista vazia
- [x] Um período antes de 2020 diz a partir de quando há cotação, em CDI e IPCA
- [x] O detalhe técnico que saiu da mensagem aparece no log
- [x] Os status são os mesmos de antes em todos os casos do inventário, com a exceção dos bugs do
  QA corrigidos na fase (decisões de 22/12/2026; seção "Correções do QA" da spec)
- [x] Os bugs do QA corrigidos na fase têm teste que foi visto falhando antes da correção
- [x] Sem `Sgs:BaseUrl` a API usa o Banco Central; com ela, a importação lê do endereço configurado;
  valor inválido impede a API de subir com mensagem clara
- [x] Só aditivo no contrato: o teste do `swagger.json` mostra `fields` e nenhum campo existente
  alterado
- [x] `dotnet build` sem warning e `dotnet test` verde, com 1135 testes ou mais (1677)
- [x] Mutation score do Domain continua em 80% ou mais (96,22%)

Status: **concluída** em 22/12/2026 e mergeada na `main` (PR #25; 1677 testes, antes 1135;
`docs/SPEC-F16-EXECUCAO.md`, `docs/VALIDACAO-F16.md`, `docs/QA-F16.md`, `docs/QA-F16-correcoes.md`). A revisão achou que uma
credencial em `Sgs:BaseUrl` ia para o log, corrigido antes do QA. O QA não achou bug causado pela fase; os
seis que achou já existiam na `main`, e o Matheus decidiu corrigi-los na própria fase, junto com o 500 do
`Content-Type` malformado e o cancelamento da importação no desligamento.

### Pendências herdadas da F16

Da triagem do `docs/QA-F16.md`. Os seis bugs dele, os riscos RA2, RA4, RA8 e RB2, o 500 do
`Content-Type` malformado (NOVO-2) e o desligamento durante a importação foram resolvidos na própria F16
(decisões de 22/12/2026).

- [ ] **Front: ler `fields`.** Rodada do `renda-fixa-web` logo depois do merge. Até lá o erro aparece no
  aviso da página, e não junto do campo. Na mesma rodada: o cartão "No vencimento" mostra "Escolha uma data"
  onde não há campo de data (RA3), e o ponta a ponta pode usar `Sgs:BaseUrl` com um servidor falso (L-06).
- [ ] **Tipo errado esconde campo ausente (baixa).** Com um valor de tipo errado no corpo, os campos que faltam
  só são citados no pedido seguinte (RC-1).
- [ ] **Datas sugeridas que não bastam (baixa).** Com a importação parada e vários depósitos sem cotação, a
  mensagem sugere uma data por vez (RA1). O limite de 10 anos pode sugerir data antes de 2020 (RA6), e um
  investimento inteiro antes de 2020 não aceita nenhuma data de depósito (RA5).
- [ ] **Emoji conta como dois caracteres (baixa).** Um nome com 61 emojis é recusado com "até 120
  caracteres" (RB3).

## F17 — Correções da auditoria de segurança

Decisão de 23/12/2026: a auditoria de segurança de dezembro (skill da Cloudflare, run-4, sobre a
`c3c72b2`) não achou nada crítico nem alto. Deixou quatro achados médios, seis baixos e três fraquezas
que dependem de uma resposta errada do Banco Central. A F17 corrige os itens abaixo e registra os outros
como risco aceito. O relatório fica fora do repositório, em `security-audits/renda-fixa-api/run-4`: aqui
entram só as correções, sem roteiro de ataque.

| Item | Correção |
|---|---|
| M1 | A última cotação de CDI é calculada uma vez por projeção de carteira, e não a cada dia futuro |
| M2 | Limite de leituras por cliente e teto de depósitos na carteira |
| M3 | Limite do corpo do pedido compatível com o que a API recebe |
| M4 | A API só responde aos nomes de host configurados |
| B4 | Pedido abandonado pelo cliente para de ser calculado |
| B6 | Texto vindo do Banco Central entra no log sem caractere de controle |
| D1 | A importação preenche lacunas da série |
| D2 | Cotação fora de uma faixa plausível é recusada |
| D3 | Resposta do Banco Central com tamanho máximo |
| Documentação | O `docker run` do `EXECUCAO.md` publica a porta só em `127.0.0.1` |

### Antes de começar

- [x] As decisões da F17 e a RN-22 registradas em `ESPECIFICACAO.md`
- [x] `/executar-fase` aceita a F17
- [x] `SPEC-F17-EXECUCAO.md` aprovada pelo Matheus em 23/12/2026, com teto de 1000 depósitos (RN-22) e limite de
  leituras de 1200 por minuto e 8 ao mesmo tempo, com fila de 128. Os números aprovados estão na
  `ESPECIFICACAO.md`

### Fora de escopo

- Mudança em qualquer valor calculado.
- Autenticação, TLS e paginação das listas.
- Mudanças no `renda-fixa-web`.
- Pendências da auditoria anterior que dependem da AWS (seção F11).

### Passos

1. M1: última cotação guardada em `MarketData`.
2. D2: faixa plausível em `IndexRate`.
3. D3 e B6: tamanho máximo da resposta do SGS e texto limpo no log.
4. D1: preenchimento de lacunas na importação.
5. B4: cancelamento da rota até o laço de projeção.
6. M2: teto de depósitos (RN-22).
7. M2 e M3: limite de leituras e limite do corpo.
8. M4: `AllowedHosts`, com a variável na tarefa da AWS.
9. Documentação, Swagger, teste do `swagger.json` e `FixedIncome.Api.http`.

### Critérios de conclusão

- [x] Nenhum valor calculado muda: os testes de cálculo existentes passam sem alteração de valor esperado,
  e a comparação com a imagem da `main`, sobre o mesmo banco, não acha diferença de valor
- [x] A projeção de um depósito em CDI até 2050 (`Position.Project`) leva pelo menos dez vezes menos tempo que na
  `main`, na mesma máquina, pela mediana de 5 rodadas
- [x] A leitura acima do limite recebe 429 no envelope, com texto próprio; `/health` nunca é limitado
- [x] Oito telas de Detalhe abertas ao mesmo tempo, com 17 leituras cada e o mesmo IP, não recebem 429
- [x] O depósito que passaria do teto da RN-22 recebe 400, e a carteira que já está acima dele continua
  legível
- [x] Corpo acima do limite dá 413 no envelope, com "Os dados enviados são grandes demais."; no limite
  exato, com `Content-Length`, é aceito, e em pedaços o limite conta também a marcação deles
- [x] `Host` fora da lista dá 400; `localhost`, `127.0.0.1`, `[::1]` e `api:8080` funcionam sem
  configuração, lista vazia impede a API de subir, e a tarefa da AWS responde ao health check do ALB
- [x] O ponta a ponta do front, rodado numa cópia e sem mudar nada nele, passa com a imagem da fase
- [x] Pedido cancelado no meio do resumo interrompe a projeção e não é registrado como erro
- [x] Uma lacuna de CDI e uma de IPCA são preenchidas na importação seguinte, pedindo ao Banco Central só o
  período que falta (com mais de cinco lacunas, um pedido só, da primeira à última), e uma série completa não gera
  pedido extra
- [x] Os limites do D2 aceitam os extremos das séries 12 e 433 desde o início delas e recusam o primeiro
  valor fora da faixa
- [x] Resposta do SGS acima do limite falha sem ser lida até o fim, e o log não tem caractere de controle
  vindo dela, inclusive em erro de data ou de número
- [x] `docs/EXECUCAO.md` não tem comando que publique a API para a rede, nem na variante do Linux
- [x] Só aditivo no contrato: o teste do `swagger.json` mostra o 429 nas leituras e nenhum campo alterado
- [x] `dotnet build` sem warning e `dotnet test` verde, com 1677 testes ou mais
- [x] Mutation score do Domain continua em 80% ou mais

### Riscos aceitos

Decisão de 23/12/2026. Revisar todos se a API for publicada de forma permanente.

| Item | Risco | Motivo |
|---|---|---|
| B1 | Um depósito sem cotação leva o resumo inteiro a 400 | Um total sem um dos depósitos seria um total errado. A mensagem diz qual investimento falhou (F16), e o D1 reduz a causa, porque a lacuna passa a ser preenchida. Com a importação parada, continua 400 |
| B2 | A soma de depósitos no valor máximo pode passar da capacidade numérica em datas distantes | Responde 400 com mensagem, nunca 500 (F14), e não afeta a data padrão. O teto da RN-22 limita a quantidade |
| B3 | O limite por IP usa o endereço IPv6 completo | Nenhum ambiente suportado recebe IPv6: o Compose só escuta no loopback e o ALB só aceita IPv4 |
| B5 | O balanceador da AWS não limita tráfego | O ambiente fica no ar só durante uma demo e é destruído sozinho. Um WAF tem custo fixo, e o limite de leituras da API cobre os pedidos que chegam a ela |

### Pendências da F17

- [ ] **Front: nomes de host no Nginx.** O Nginx do `renda-fixa-web` aceita qualquer `Host`. Configurar a lista de
  nomes no repositório do front, numa rodada própria (não dá para resolver na API).
- [ ] **Front: snapshot do OpenAPI.** Regenerar para ter o 429 das leituras.
- [ ] **Front: carteira cheia.** No cadastro de investimento com o primeiro depósito, a tela junta "Registre o
  depósito de novo." à mensagem do teto, e repetir não funciona (QA-F17).
- [ ] **Front: gráfico do Detalhe recusado pelo limite.** O texto não diz para esperar (QA-F17).
- [x] **API: log da cotação recusada pela faixa.** Diz a série, a data e o valor (23/12/2026).
- [x] **API: resposta `[null]` do SGS, anterior à fase.** Falha a série com uma mensagem clara, no lugar da
  `NullReferenceException` (23/12/2026).
- [ ] **API: outros riscos baixos do QA.** Estão em `QA-F17.md`, "Riscos".

## F18 — Login e carteira por pessoa

Decisão de 24/12/2026: a API passa a exigir o token emitido pelo `renda-fixa-auth` (fase A1 dele, concluída), e cada conta
vê só a própria carteira. As regras são a RN-23 (token), a RN-24 (chaves públicas), a RN-25 (acesso negado por padrão) e a
RN-26 (carteira por conta) da `ESPECIFICACAO.md`. A RN-22 passa a valer por conta.

### Antes de começar

- [x] RN-23 a RN-26, a mudança da RN-22 e a F18 registradas em `ESPECIFICACAO.md`
- [x] `/executar-fase` aceita a F18 e chama o `revisor-seguranca`
- [x] As imagens `3764ab4adb2431aeadfa6afaa70ede52a4a607da` do `renda-fixa-auth` (serviço e `-migrator`) existem no GHCR e
  baixam sem login
- [x] `SPEC-F18-EXECUCAO.md` aprovada pelo Matheus em 24/12/2026, com as decisões DP-1 a DP-4 como propostas: números do
  cache de chaves, 503 também para `kid` desconhecido depois de uma busca que falhou, 401 em rota inexistente sem token e os
  textos do 401 e do 503

### Fora de escopo

- **Telas de login e proxy no `renda-fixa-web`.** São uma rodada do front. Até lá ele fica preso ao SHA atual da API
  (`36a1f78`), e o workflow agendado `e2e-latest.yml`, que usa a `latest`, vai falhar.
- **AWS.** O Terraform da F11 não tem o `renda-fixa-auth`. Com esta versão a API não sobe lá, por falta de
  `Auth:JwksUrl`, e o smoke do `infra-aws.yml` chama `/api/assets` sem token.
- Exclusão dos dados quando uma conta é apagada, papéis e carteira compartilhada.
- Mudança em qualquer valor calculado e qualquer mudança no `renda-fixa-auth`.

### Passos

1. Configuração do `renda-fixa-auth` e cache das chaves públicas.
2. Validação do token, acesso negado por padrão e testes com cliente autenticado.
3. Dono do investimento: domínio, coluna e migração.
4. Leituras por conta nos repositórios e casos de uso, e RN-22 por conta.
5. `Cache-Control`, Swagger com o token e `FixedIncome.Api.http`.
6. Compose com o `renda-fixa-auth` e smoke do `release.yml` com token de verdade.
7. Documentação.

### Critérios de conclusão

- [x] Um teste percorre todas as rotas registradas: as públicas são exatamente as da RN-25, e as outras respondem 401 sem
  token. Foi visto falhando com uma rota aberta a mais
- [x] Com duas contas, cada rota que recebe id é tentada com o id da outra, em leitura, projeção, alteração, exclusão e
  registro de depósito: a resposta é idêntica à de um id que não existe, e os dados da outra conta não mudam
- [x] Listas, resumo e contagem do teto só enxergam a própria conta
- [x] Token vencido, alterado, de outro emissor, outra audiência, outro algoritmo, outro `typ`, sem `kid` e com `sub` que não
  é GUID recebem 401 com o texto da RN-23
- [x] JWKS fora do ar, lento, grande demais e com a chave trocada se comportam como a RN-24, e a API sobe com ele fora
- [x] `Auth:JwksUrl`, `Auth:Issuer` ou `Auth:Audience` ausente ou inválido impede a partida com mensagem direta, e o bundle de
  migração continua rodando só com a connection string
- [x] A migração passa num banco vazio, para num banco com investimentos sem mudar nada nele, e a coluna fica obrigatória,
  indexada e sem valor padrão
- [x] O dono não aparece em nenhuma resposta nem no `swagger.json`, e um dono enviado no corpo é ignorado
- [x] O token não aparece no log, no nível mais detalhado
- [x] Nenhum valor calculado muda: os testes de cálculo passam sem mudança de valor esperado, e a comparação com a imagem da
  `main`, com os mesmos dados cadastrados nas duas versões, não acha diferença
- [x] `docker compose up` sobe a API e o login, e o roteiro do `FixedIncome.Api.http` funciona do login ao resumo
- [x] O smoke do `release.yml` exige 401 sem token e 200 com token emitido pela imagem do `renda-fixa-auth`
  (Release #17 verde no GitHub Actions, no merge do PR #29)
- [x] `dotnet build` sem warning e `dotnet test` verde, com 1827 testes ou mais
- [x] Mutation score do Domain continua em 80% ou mais

Status: **concluída** em 24/12/2026 e mergeada na `main` em 25/12/2026 (PR #29; 2113 testes, antes 1827; mutation score do
Domain 96,30%). A Release #17, com o smoke novo, ficou verde no GitHub Actions. Spec, validação e QA em
`docs/SPEC-F18-EXECUCAO.md`, `docs/VALIDACAO-F18.md` e `docs/QA-F18.md`.

### Riscos aceitos

| Risco | Motivo |
|---|---|
| O .NET 8 não recebe correção de segurança desde 10/11/2026 | Decisão do Matheus de 24/12/2026. A API roda só em `127.0.0.1`. **Rever antes de publicar em nuvem** |

Os outros estão em "Riscos aceitos" da `SPEC-F18-EXECUCAO.md`.

### Pendências da F18

- [ ] **Front: login.** Telas, proxy para o `renda-fixa-auth`, token nas chamadas, tratamento do 401 e do 503, e troca do SHA
  da API. A stack `rende` precisa ter a carteira apagada antes de receber a migração desta fase.
- [ ] **AWS: incluir o `renda-fixa-auth`** no Terraform da F11 e no smoke do `infra-aws.yml`.
- [ ] **Conta apagada.** Os investimentos dela continuam no banco, sem ninguém que os alcance.
- [x] **Primeira execução do `release.yml` no GitHub Actions.** Release #17 verde no merge do PR #29, com o smoke novo.
- [x] **Achados baixos do QA** (A1, B1, R-1 e R-2 do `QA-F18.md`). Resolvidos na rodada de fechamento, em 25/12/2026: o log
  aponta `Auth:Issuer` ou `Auth:Audience` quando o 401 vem dela, e o `EXECUCAO.md` explica a migration no Git Bash, os
  avisos de DataProtection e o de contêineres órfãos.
- [ ] **Teste instável de causa desconhecida.** `Leitura_que_esperou_na_fila_conta_uma_vez_no_limite_por_minuto` recebeu um 500 uma
  única vez durante a fase, e não se repetiu. O teste agora mostra a exceção se voltar a acontecer.

## Definição de pronto (vale para toda tarefa)

Uma tarefa só está concluída quando passa nos sete pontos abaixo, além dos critérios da fase.

1. A `ESPECIFICACAO.md` e a `SPEC-Fx-EXECUCAO.md` da fase estão atualizadas e batem com o que foi implementado.
2. `dotnet build` e `dotnet test` passam.
3. As regras novas têm testes, incluindo os casos de fronteira, e o CI está verde.
4. A `revisao-de-fase` rodou sem pendências.
5. A documentação está atualizada no arquivo certo: contrato em `API.md`, execução e configuração em `EXECUCAO.md`, AWS em `NUVEM-AWS.md`, testes em `TESTES.md`. No README, os números da seção "Qualidade em números".
6. Existe um PR descrevendo o que mudou e por quê, mesmo trabalhando sozinho.
7. A partir da F8, a imagem da versão foi publicada no GHCR e passou no smoke test do pipeline.

## Próximo passo

O núcleo da v2 está entregue: F7, F8 e F9 concluídas, com as pendências herdadas da F7 resolvidas e o calendário ANBIMA estendido até 2050 (seção "Manutenção"). As opções seguintes são independentes entre si:

- **F10 — Observabilidade, cache e eventos (opcional).** Continua valendo o critério de entrar só se as vagas pedirem. Como a nuvem está adiada, o Application Insights não tem onde rodar: antes de começar, trocar o destino da telemetria por algo que rode local (um coletor OpenTelemetry com visualizador em contêiner no Compose) e reescrever o primeiro e o segundo critérios de conclusão da F10 para esse destino. A troca entra como item de "Decisões em aberto" da `ESPECIFICACAO.md` e precisa estar fechada antes de rodar `/executar-fase F10`.
- **Teste de segurança.** Avaliar a API rodando, do lado de fora, além das auditorias de workflow (`actionlint` e `zizmor`) que já existem.
- **F11 — Nuvem na AWS.** Implementada e mergeada (PR #19). Falta criar a conta (P0) e a validação ao vivo (P8), adiadas pelo Matheus em 26/11/2026.
- **F12 — Contrato v2 para o front.** Concluída e mergeada em 27/11/2026 (PR #20). Pendências de severidade baixa em "Pendências herdadas da F12".
- **F13 — Contrato v3 para o front.** Concluída e mergeada em 27/11/2026 (PR #21). Pendências de severidade baixa em "Pendências herdadas da F13".
- **F14 — Endurecimento pós-auditoria.** Concluída e mergeada (PR #23). Pendências em "Pendências herdadas da F14".
- **F15 — Variação mensal dos indexadores.** Concluída e mergeada em 15/12/2026 (PR #24), usada na W5 do front. Pendências em "Pendências herdadas da F15".
- **F16 — Mensagens de erro para a pessoa.** Concluída em 22/12/2026 e mergeada na `main` (PR #25). Pendências em "Pendências herdadas da F16", a começar pela rodada do front para ler `fields`.
- **F17 — Correções da auditoria de segurança.** Concluída em 23/12/2026 e mergeada na `main` (PR #28). Pendências em "Pendências da F17".
- **F18 — Login e carteira por pessoa.** Concluída em 24/12/2026 e mergeada na `main` (PR #29). Pendências em "Pendências da F18", a começar pela rodada de login do front.
