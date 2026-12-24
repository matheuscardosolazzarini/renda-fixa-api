# QA exploratório — F17: Correções da auditoria de segurança

Executado em 23/12/2026 pelo roteiro `docs/QA-F17-ROTEIRO.md`, em duas partes em paralelo, cada uma com banco, rede e
portas próprios, contra a fase (árvore de trabalho) e contra a `main` (`3b1820e`):

- **Parte A** (`docs/QA-F17-parteA.md`), quem usa a API e o painel: cenários A00 a A07.
- **Parte B** (`docs/QA-F17-parteB.md`), quem sobe a API e a importação: cenários B00 a B07.

O Banco Central não foi consultado: a importação só rodou contra um SGS falso local. O Matheus autorizou seguir com as
recomendações do roteiro.

## Veredito

**Um bug causado pela F17, de severidade média, corrigido na própria fase.** Nenhum bug anterior à fase, nenhum
500 e nenhum valor diferente da `main`.

| Parte | Cenários | OK | Com BUG | Não executado |
|---|---|---|---|---|
| A | 8 | 7 | 1 (A03) | 0 |
| B | 8 | 8 | 0 | 0 |

Evidência principal:

- **Valores:** 1714 conferências entre resumo, título e depósito, também sob carga, sem diferença. Antes e depois de
  preencher uma lacuna, e fase contra `main`: 355 leituras sem diferença.
- **Limite de leituras:** volta sozinho depois de um minuto, e obedecer ao `Retry-After` funciona.
- **Desistência em massa:** depois de 90 resumos abandonados, a API responde no tempo de antes, sem consulta presa no
  banco.
- **Importação:** resposta parcial, 404, valor implausível, queda no meio e duas APIs no mesmo banco não alteraram
  cotação gravada.

## Bug

| # | Severidade | Origem | Descrição | Situação |
|---|---|---|---|---|
| B1 | média | F17 | Projeção abandonada enquanto a API ainda abre a conexão com o banco deixa no log um erro de banco que não houve. Só afeta o log | Corrigido, com o teste `Projecao_abandonada_enquanto_abre_a_conexao_nao_registra_erro_no_log`, visto falhando antes. As duas reproduções não dão mais erro |

## Riscos

Todos de severidade baixa e da fase. A letra diz a parte.

| # | Risco | Situação |
|---|---|---|
| A-R1 | Leitura de cotações abandonada ocupa a vaga até a consulta terminar: só as projeções são canceladas (D-10) | Aceito |
| A-R2 | Quanto o teto passa depende de quantos depósitos chegam juntos: trinta ao mesmo tempo passaram dele em até 14 | Texto da RN-22 ajustado |
| A-R3 | Com teto configurado em 1, a mensagem diz "1 depósitos" | Aceito |
| B-R1 | O log da cotação recusada pela faixa não diz a data nem o valor | Corrigido em 23/12/2026: diz a série, a data e o valor |
| B-R2 | Uma lacuna antiga com valor implausível na fonte segura as lacunas seguintes da mesma série até a fonte corrigir. As cotações novas continuam entrando (D-5) | Aceito |
| B-R3 | Pedido sem nome de host é aceito, como na `main` | Documentado no `EXECUCAO.md` |
| B-R4 | Nome digitado errado em `AllowedHosts` sobe sem aviso, e a API recusa os pedidos | Documentado no `EXECUCAO.md` |
| B-R5 | Corpo em pedaços muito pequenos dá 413 bem antes de 16 KB | Documentado na `API.md` |
| B-R6 | A recusa por `Host` não conta no limite de leituras | Aceito: no uso local a porta só abre em `127.0.0.1`, e na AWS a lista é `*` |

Observação: cada cancelamento vai para o log em `Information` com a pilha inteira, o que deixa o log longo.

## Anterior à fase

- Uma resposta `[null]` do SGS vira `NullReferenceException` no log, igual na `main`. Nada é gravado. Corrigido em
  23/12/2026: a série falha com uma mensagem que diz o que veio.
- Seguir a data sugerida numa mensagem de erro às vezes leva a outro 400. Já registrado no QA da F16 (RA1).

## Do front

- Com a carteira cheia, o cadastro de investimento com o primeiro depósito pede "Registre o depósito de novo.", e
  repetir não funciona.
- Quando só o gráfico do Detalhe é recusado pelo limite, o texto não diz para esperar.
