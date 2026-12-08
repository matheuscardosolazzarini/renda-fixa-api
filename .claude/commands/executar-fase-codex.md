---
description: Igual ao /executar-fase, com o Codex no papel de implementador.
argument-hint: F13
---

# Executar a fase $ARGUMENTS com o Codex

Siga `.claude/commands/executar-fase.md` para $ARGUMENTS, etapa por etapa, com uma única
diferença: sempre que ele mandar chamar o agente `implementador` (passos da etapa 4 e
correções das etapas 5, 6 e 6b), use a skill `codex-implementador` no lugar do agente.
Especialista, revisores, verificador e QA continuam sendo os agentes do Claude.

Na etapa 0, confirme também que `codex --version` responde. Se não responder, PARE.
