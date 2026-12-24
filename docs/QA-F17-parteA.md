# QA exploratório — F17, Parte A: limites, teto, painel e coerência

Roteiro: `docs/QA-F17-ROTEIRO.md`, cenários A00 a A07.

**Veredito da parte:** SEM BUGS BLOQUEANTES. Há um bug de severidade média, da fase, no log.

## Ambiente

- 23/12/2026. Commit `3b1820e`, com a F17 ainda não commitada.
- Imagens já montadas: `fixedincome-f17:fase` (`sha256:4278335eb5eb`) e `fixedincome-f17:main` (`sha256:f426810faafd`).
- PostgreSQL 16 próprio do QA (`f17qa-a-*`, portas 28401 a 28410), esquema pelo migration bundle da última
  release, cotações inventadas. CDI até 22/12/2026 e IPCA até 11/2026.
- Importação desligada em todas as APIs. O Banco Central não foi consultado.
- Painel: imagem publicada do front, aberta no Chromium pelo Playwright.

## Cenários

| Cenário | Estado | Resumo |
|---|---|---|
| A00 Linha de base | OK | 200 na fase e na `main`, carteira vazia |
| A01 Janela de um minuto | OK | A 21ª foi a primeira recusada; quem insiste volta aos 61 s; quem obedece ao `Retry-After` recebe vinte 200 |
| A02 Leituras lentas e fila | OK, com um RISCO | Os seis passos conferem; a leitura de cotações abandonada segura a vaga (R1) |
| A03 Desistência em massa | BUG | O serviço volta ao normal, mas há desistência registrada como erro (B1) |
| A04 Painel | OK | Mensagens da API aparecem como vieram; um achado do front (F1) |
| A05 Teto | OK, com riscos | Teto respeitado na sequência; ultrapassagem sob disputa (R2) e "1 depósitos" (R3) |
| A06 Coerência | OK | 1714 conferências, com e sem carga, 0 diferenças; resumo igual ao da `main` byte a byte |
| A07 Varredura | OK, fora o B1 | 2052 pedidos registrados, nenhum 5xx, nenhum fora do envelope, senha em nenhum log |

## Bugs

### B1 — Desistência enquanto a API abre a conexão com o banco vai para o log como erro

**Severidade:** média. **Origem:** da fase (a `main` não registra nada no mesmo caso).

**Requisição:** `GET /api/portfolio/summary`, sem corpo, `Host: 127.0.0.1`, com o cliente desistindo antes da
resposta. Vale também para `GET /api/assets/{id}/projection` e `GET /api/positions/{id}/projection`.

**Como reproduzir, de duas formas:**

1. Subir a API e, como primeiro pedido, chamar o resumo desistindo em 0,5 s
   (`curl --max-time 0.5 http://127.0.0.1:<porta>/api/portfolio/summary`). Deu erro no log com desistência em
   0,2 s, 0,5 s e 1 s; com 1,5 s, não.
2. Subir a API, pausar o contêiner do banco, chamar uma das três projeções desistindo em 2 s e retomar o banco.
   Deu uma linha `fail:` por rota, nas três.

**Esperado:** só o registro em `Information`, sem `fail:`. Fonte: SPEC-F17, D-10, e roteiro, A03 (`fail:` e
`crit:` em 0).

**Obtido:** além do `Pedido cancelado pelo cliente.`, sai uma entrada de erro do EF Core por pedido abandonado:

```
fail: Microsoft.EntityFrameworkCore.Database.Connection[20004]
      An error occurred using the connection to database '<banco>' on server '<servidor>'.
```

**Alcance:** ninguém recebe resposta errada; o efeito é só no log, que passa a acusar falha de banco que não
houve. Acontece quando a conexão ainda está sendo aberta: logo depois de subir ou com o banco lento para
conectar. Numa subida com pouca CPU e vários pedidos abandonados, saíram 8 linhas de uma vez. Com a conexão já
aberta não aconteceu: a rodada do A03 teve 42 cancelamentos e 0 `fail:`.

**Comparação:** na `main`, com o banco pausado, as três projeções abandonadas deram 0 `fail:`. Na fase,
`GET /api/assets`, que não recebe o token de cancelamento, também deu 0.

**Teste sugerido:** `Projecao_abandonada_enquanto_abre_a_conexao_nao_registra_erro_no_log`. Precisa do
PostgreSQL real e de capturar o log de todas as categorias: o teste do middleware, com dublê de logger, não vê a
linha que é do EF Core.

## Riscos

### R1 — Cotações abandonadas seguram a vaga até a consulta terminar (baixa, da fase)

Com a tabela travada, oito `GET /api/indexes/Cdi?from=2026-01-05&to=2026-01-09` abandonados continuaram
ocupando as 8 vagas, e a leitura seguinte do mesmo IP só saiu quando a trava caiu. Com o resumo, a vaga foi
liberada na hora. É o que a D-10 pede (só as três projeções) e a decisão 2 do roteiro.

### R2 — Quanto o teto passa depende de quantos pedidos chegam juntos (baixa, da fase)

Teto 5, faltando dois, em investimentos diferentes:

- dez pedidos juntos, cinco rodadas: o banco terminou com 9 a 13 depósitos (até 8 a mais, dentro da decisão 4);
- trinta juntos, três rodadas: 6, 11 e 19 depósitos (até 14 a mais).

O pedido seguinte, sozinho, foi sempre recusado. A RN-22 diz "algumas unidades"; na prática, o que limita a
ultrapassagem é o número de escritas simultâneas, contido pelo limite de escritas por minuto (30 por IP no
padrão). Sugestão, sem mudança de código: dizer isso na RN-22.

### R3 — "limite de 1 depósitos" (baixa, da fase)

`POST /api/positions` com `Portfolio__MaxPositions=1` responde "Sua carteira chegou ao limite de 1 depósitos e
não aceita novos.". Só aparece com teto 1 (decisão 5).

## Achado do front

### F1 — "Registre o depósito de novo" com a carteira cheia (do front)

No cadastro de investimento com o primeiro depósito, a tela mostra: "O investimento foi salvo, mas o depósito
não. Sua carteira chegou ao limite de 10 depósitos e não aceita novos. Registre o depósito de novo.". Repetir
não funciona. A mensagem da API está certa; a última frase é do front (decisão 3). O investimento que sobrou
pode ser aberto e excluído em "Editar", e isso foi conferido até o fim.

## Observações

- **Fila cheia:** a 137ª leitura recebe 429 sem `Retry-After`, e uma leitura nova, assim que as lentas terminam,
  dá 200. A mensagem pede mais espera que a necessária, nunca menos.
- **Gráfico do Detalhe:** quando só ele é recusado, o painel mostra o texto próprio, "Não conseguimos carregar o
  gráfico.", e não diz para esperar. Os cartões continuam certos, "Tentar de novo" na hora falha de novo e,
  depois de um minuto, carrega sem recarregar a página. É do front.
- **Carteira cheia e campo errado:** com data ou valor inválido, a API responde primeiro o erro do campo; o
  aviso do teto só vem depois de corrigido.
- **Volume do log:** cada cancelamento sai em `Information` com a pilha inteira. No A03, 42 cancelamentos
  somaram 1223 linhas de pilha num log de 3056 linhas. Não contraria a D-10, mas atrapalha quem lê.

## Evidência por cenário

- **A01:** com o limite esgotado, `HEAD` (sem corpo), `OPTIONS`, método desconhecido, `/`, `/api/nada` e a lista
  deram 429 com `Retry-After: 60`; `/health` (`GET`, `HEAD`, barra no fim, maiúsculas) deu 200; a escrita
  inválida deu 400 de validação. Voltou a 200 aos 61,2 s, com 20 leituras aceitas na janela nova.
- **A02:** 8 lentas e a rápida esperando, depois 200; 128 na fila sem 429 e a 137ª recusada em 23 ms; com 100
  desistências na fila, 100 novas entraram e a seguinte foi recusada; 136 juntas deram 200 no fim; 0 `fail:`.
  Atrás de um proxy conhecido, outro cliente respondeu em 45 ms enquanto o primeiro esperava as 8 lentas, e os
  limites por minuto de leitura e escrita contaram por cliente.
- **A03:** API com 0,25 vCPU e 200 depósitos em CDI. Resumo até 2050 sozinho em 3,2 s; depois de cada uma das
  três rodadas de 30 desistências, 3,4 s, 2,6 s e 2,4 s. Dez F5 seguidos sem erro, nenhuma consulta ativa no
  banco, depósito abandonado gravado uma vez, CPU de volta a cerca de 1%, sem reinício nem falta de memória.
- **A04:** com a carteira cheia, o depósito avulso mostra a mensagem do teto e mantém o que foi digitado. Com o
  limite de leituras esgotado, Início, Detalhe, Meus investimentos, Depósitos, Registrar depósito e os cartões de
  CDI e inflação mostram a mensagem da API com "Tentar de novo", sem tela em branco nem carregamento eterno. Com
  o painel apontado para um nome não aceito, a tela diz "Ocorreu um erro inesperado. Tente de novo.", a API
  responde 400 sem corpo e o log diz qual nome chegou.
- **A05:** dez depósitos no mesmo investimento, repetindo a cada 409, terminaram em 201 ou no 400 do teto (25
  repetições). Subir o teto para 6 aceitou um depósito; subir de novo para o mesmo valor recusou. Com teto 1 e 6
  depósitos, leituras, troca de nome e exclusão de investimento sem depósito funcionaram, e excluir com depósito
  manteve a mensagem da RN-06.

## O que não rodou como o roteiro previa

- **A02, passo 6:** o script acusou "outro cliente: esperando". Era falso alarme: o contêiner tinha acabado de
  subir, e o primeiro pedido levou cerca de 4 s, mais que o 1,5 s que o script espera. Refeito à mão com o
  contêiner já em uso, passou.
- **Scripts ajustados, só na cópia temporária:** a espera de subida usava uma saída que o `curl` não aceitava
  neste shell; o `painel17.mjs` fotografava a tela antes de a resposta chegar (ganhou 3 s de espera); e foram
  criados scripts curtos para excluir o investimento que sobrou, abrir o painel já bloqueado, disputar o teto com
  trinta pedidos e medir a CPU.
- Nenhum cenário de A00 a A07 ficou sem executar. O painel foi visto só no Chromium.

## Dados criados e limpeza

Os investimentos e depósitos `QA-F17*` só existiram nos bancos do QA (`f17base`, `f17qa`, `f17pesado`,
`f17teto`), removidos com os contêineres. Contêineres e rede `f17qa-a-*` removidos; os demais contêineres, os
volumes e a árvore do repositório ficaram como antes, fora este relatório. O repositório do front não mudou.
