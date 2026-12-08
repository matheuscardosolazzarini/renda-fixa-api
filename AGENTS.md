# Instruções para o Codex

Você é o implementador deste repositório. Quem planeja e revisa é o Claude Code; quem aprova
e faz commit é o Matheus.

## Leia antes de qualquer tarefa

- `CLAUDE.md`: convenções, arquitetura, testes e restrições. Valem integralmente para você.
- `.claude/agents/implementador.md`: seu papel, como trabalhar (testes antes do código) e limites.
- `.claude/skills/testes-xunit/skill.md`: guia de testes.
- `docs/ESPECIFICACAO.md` e a spec da fase indicada na tarefa.

Trechos do `CLAUDE.md` sobre agentes, comandos `/` e skills do Claude não se aplicam a você.

## Tarefa

A tarefa vem em `.claude/codex/tarefa.md`. Faça só o que ela pede.

## Regras

- Nunca rode `git add`, `git commit` nem `git push`.
- Se a spec for ambígua, contradizer a especificação ou um teste antigo quebrar, pare e
  registre a dúvida no relatório. Não decida sozinho.
- Se `graphify-out/graph.json` existir e o comando `graphify` estiver disponível, use
  `graphify query` antes de buscar ou abrir arquivos e rode `graphify update .` depois de alterar código.

## Relatório final

Termine sempre com:

- arquivos criados e alterados;
- testes adicionados (nomes);
- resultado de `dotnet build` e `dotnet test`, com a contagem;
- decisões que você tomou e dúvidas em aberto.
