---
name: codex-implementador
description: Delega a implementação de um passo da spec ao Codex (OpenAI) via `codex exec` e revisa o resultado. Use no lugar do agente `implementador` no /executar-fase-codex ou quando o Matheus pedir para o Codex implementar.
---

# Codex como implementador

O Codex escreve o código; você orquestra e revisa. Ele cumpre o papel de
`.claude/agents/implementador.md`, com as mesmas regras, lidas pelo `AGENTS.md`.

## Para cada passo

1. Escreva a tarefa em `.claude/codex/tarefa.md` (sobrescreva a anterior):
   - fase, passo e caminho da spec (ex.: F13, P3, `docs/SPEC-F13-EXECUCAO.md`);
   - o que o passo pede e os casos de referência que valem para ele;
   - o que fica fora deste passo;
   - em correção: cada achado com arquivo, problema e resultado esperado.
2. Na raiz do repositório, rode em segundo plano (`run_in_background`), porque um passo costuma passar dos 10 minutos de limite do Bash:

   ```
   codex exec --sandbox workspace-write "Leia o AGENTS.md e execute a tarefa em .claude/codex/tarefa.md. Termine com o relatório pedido no AGENTS.md."
   ```

   Acompanhe a saída do comando em segundo plano até ele terminar, conferindo de tempos em tempos
   (`git diff --stat` mostra se o Codex está avançando). **Não encerre a sua resposta enquanto o
   Codex estiver rodando**: a fase só continua com você ativo, e o Matheus não está olhando.
   Se passar 30 minutos sem nenhum arquivo alterado, interrompa o processo e PARE com o que a
   saída mostrou.
3. Leia o relatório e confira por conta própria, sem confiar nele:
   - `git status` e `git diff`: só arquivos do passo, nada fora do escopo;
   - convenções do `CLAUDE.md` e direção das dependências entre camadas;
   - valores esperados dos testes vêm dos casos de referência, não da saída do código;
   - `dotnet build` sem warning e `dotnet test` verde, com contagem que não caiu.
4. Achou problema: reescreva `.claude/codex/tarefa.md` com os achados e rode o mesmo comando.
   No máximo duas rodadas de correção por passo. Depois disso, PARE e reporte o impasse.

Passos pequenos rendem mais: se um passo da spec for grande, divida em tarefas menores
(testes primeiro, depois a implementação) e chame o Codex para cada uma.

## Quando o Codex não responde

- Limite de uso, erro de login ou comando não encontrado: PARE e pergunte ao Matheus se
  continua com o agente `implementador` do Claude ou espera a cota voltar. Não troque sozinho.
- Flag rejeitada: rode `codex exec --help`, ajuste o comando e avise o Matheus.

## Limites

- Ajuste trivial (import, formatação) você pode fazer e registra no relatório. Qualquer coisa
  além disso volta para o Codex.
- Nunca rode `git add`, `git commit` nem `git push`.
