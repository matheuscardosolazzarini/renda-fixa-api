---
description: Conduz uma fase do ROADMAP do início ao fim, com spec revisada por especialista, testes antes do código, revisões e verificação independente.
argument-hint: F7
---

# Executar a fase $ARGUMENTS

Você é o orquestrador: delega os passos aos agentes de `.claude/agents/`, confere o que
voltou e decide se a fase avança. Correção trivial (import, formatação) você faz direto e
registra no relatório; qualquer coisa além disso vai para o `implementador`. Siga as etapas
na ordem. Uma etapa com `PARE` só continua depois da resposta do Matheus.

## Quem faz o quê

| Agente | Modelo | Papel | Quando |
|---|---|---|---|
| `especialista-renda-fixa` | Opus | regra de mercado correta, casos de referência, auditoria de cálculo | specs e implementação com cálculo (F7, e qualquer fase que toque cálculo) |
| `revisor-arquitetura` | Opus | camadas, convenções, escopo, qualidade dos testes | toda fase, depois da implementação; da F8 em diante, também na spec |
| `revisor-seguranca` | Opus | validação de token, acesso de uma pessoa aos dados de outra, vazamento de informação | fase de autenticação ou acesso (F18), na spec e depois da implementação |
| `implementador` | Sonnet (Haiku em passo mecânico) | testes primeiro, depois código, um passo por vez | cada passo e cada correção |
| `verificador-de-fase` | Sonnet | build, testes, cobertura, smoke, critério a critério | fim da fase |
| `qa-exploratorio` | Opus no roteiro, Sonnet na execução | uso da API como caixa-preta, bugs fora da spec | depois da verificação |

Raciocínio e revisão ficam com o Opus; execução fica com Sonnet ou Haiku. Passo mecânico é
aquele sem regra de negócio: DTO, registro em DI, configuração de EF Core, migration,
controller que só repassa. Nesses, chame o `implementador` com o modelo Haiku. Passo com
cálculo, regra ou decisão de desenho fica com o Sonnet. Nada que toque token, chave, dono dos
dados ou permissão de rota é mecânico.

Ao chamar um agente que vai explorar código, inclua no prompt: "use `graphify query` antes
de buscar ou abrir arquivos, quando `graphify-out/graph.json` existir". O
`especialista-renda-fixa` e o `revisor-seguranca` não têm Bash: para eles, indique os arquivos a ler.

O `../renda-fixa-auth` também tem um `revisor-seguranca`, com foco em senha e sessão. Se a descrição
do agente disponível na sessão falar em "serviço de login", ou se ele não estiver disponível, chame
um agente geral com as instruções de `.claude/agents/revisor-seguranca.md` deste repositório.

## Etapa 0 — Pré-condições (se alguma falhar, PARE e explique)

1. `$ARGUMENTS` é uma fase de `docs/ROADMAP.md`.
2. A fase anterior está com todos os critérios marcados no ROADMAP. A F10 (opcional) e a F11
   (validação ao vivo adiada pelo Matheus em 26/11/2026) não bloqueiam.
3. Nenhum item de "Decisões em aberto" em `docs/ESPECIFICACAO.md` está pendente para esta
   fase.
4. A árvore está atualizada com o remoto (`git fetch` e `git status -sb`) e não tem
   alterações fora de `docs/`, `.claude/` e `.gitignore`. Alterações nesses lugares são a
   preparação da fase (spec, revisão, ajustes de agentes) e entram no commit da fase.
5. Linha de base: `dotnet build` e `dotnet test` verdes. Anote a contagem de testes.
6. Se `graphify-out/graph.json` não existir ou estiver desatualizado, rode `graphify update .`.

## Etapa 1 — Spec de execução

Se a spec já existir com `Status: aprovada` no cabeçalho, as etapas 1 a 3 já foram feitas:
confirme com o Matheus e vá direto para a etapa 4.

Se `docs/SPEC-$ARGUMENTS-EXECUCAO.md` não existir, escreva-a no mesmo formato das
`SPEC-F1` a `SPEC-F6`: Contexto, Fora de escopo, Regras novas, Implementação em passos
P1..Pn, Testes e Critérios. A fonte é a especificação e o ROADMAP. Nada de requisito que não
esteja neles.

## Etapa 2 — Revisão da spec

- Fase com cálculo: `especialista-renda-fixa` em modo revisão.
- Da F8 em diante: `revisor-arquitetura` revisando a spec.
- Fase de autenticação ou acesso: `revisor-seguranca` em modo spec.

Incorpore os achados `bloqueante` e `importante`. Os que você não incorporar, liste com o
motivo.

## Etapa 3 — Casos de referência (só fases com cálculo)

`especialista-renda-fixa` em modo oráculo devolve a seção "Casos de referência" e você a
grava na spec, sem mudar os valores. Eles são os esperados dos testes.

**PARE.** Mostre ao Matheus o resumo da spec, os achados não incorporados e os casos de
referência. Só continue com a aprovação dele.

## Etapa 4 — Implementação

Para cada passo P1..Pn, nesta ordem:

1. `implementador` com o passo indicado.
2. Confira o relatório: build sem warning, testes verdes, contagem não caiu.
3. Se o mesmo passo falhar duas vezes, PARE e reporte o impasse em vez de tentar de novo.

## Etapa 5 — Revisões em paralelo

Chame juntos `revisor-arquitetura`, em fase com cálculo o `especialista-renda-fixa` em
modo auditoria e, em fase de autenticação ou acesso, o `revisor-seguranca` em modo implementação. Repasse os achados `bloqueante` e `importante` ao `implementador`. No máximo
duas rodadas de correção; se ainda houver bloqueante, PARE e reporte.

## Etapa 6 — Verificação independente

`verificador-de-fase`, informando a contagem de testes da linha de base. Se o veredito for
`REPROVADA`, volte à etapa 5 (uma rodada) e verifique de novo. Reprovada outra vez: PARE e
reporte.

## Etapa 6b — QA exploratório

Siga `.claude/commands/qa-fase.md` para esta fase, até a etapa 4 dele (triagem). Bugs de
severidade alta ou média voltam para a etapa 5 deste comando como uma rodada de correção, com o
teste automatizado antes da correção, e o roteiro afetado é executado de novo. Bugs de severidade
baixa ficam registrados no `QA-$ARGUMENTS.md` e entram no relatório de fechamento.

## Etapa 7 — Revisão de fase

Rode a skill `revisao-de-fase` e anexe o relatório, sem repetir o que as etapas 5 e 6 já
conferiram: escopo, camadas, pacotes e resíduos vêm do relatório do `revisor-arquitetura`; build,
testes e regras cobertas, do `verificador-de-fase`. Se o código mudou depois de um desses
relatórios, refaça só os itens afetados.

Confira você mesmo o que nenhum dos dois cobre: arquivo de template não removido, comentário que
só repete o nome do identificador, decisões tomadas durante a fase que não estavam na spec e a
sugestão de mensagem de commit.

## Etapa 8 — Fechamento

1. Marque no `docs/ROADMAP.md` os critérios da fase que o `VALIDACAO-$ARGUMENTS.md` aprovou.
   Nenhum critério é marcado sem evidência no arquivo de validação.
2. Atualize a especificação se a fase fechou alguma decisão.
3. `graphify update .`.
4. **PARE.** Entregue ao Matheus: o que foi feito, a contagem de testes antes e depois, o
   veredito da validação, o relatório da revisão de fase e a mensagem de commit sugerida no
   formato `$ARGUMENTS: <descrição>`. Não faça `git add` nem `git commit`.
