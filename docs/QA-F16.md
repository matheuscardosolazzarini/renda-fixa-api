# QA exploratório — F16: Mensagens de erro para a pessoa

Executado em 22/12/2026 pelo roteiro `docs/QA-F16-ROTEIRO.md`, que o Matheus aprovou com as seis "Decisões
antes de executar" como propostas. Foram duas partes em paralelo, cada uma com imagem, banco, rede e portas
próprios, contra a fase (árvore de trabalho) e contra a `main` (`4a78c19`, imagem do GHCR):

- **Parte A** (`docs/QA-F16-parteA.md`), a pessoa que lê a mensagem: cenários A00 a A08.
- **Parte B** (`docs/QA-F16-parteB.md`), o protocolo e quem sobe a API: cenários B00 a B10.

O Banco Central não foi consultado: a importação só rodou contra um SGS falso local.

> **Atualização de 22/12/2026.** O Matheus decidiu corrigir os seis bugs na própria F16, com os riscos RA2, RA4,
> RA8 e RB2. As correções estão na `SPEC-F16-EXECUCAO.md` ("Correções do QA") e a reexecução, em
> `docs/QA-F16-correcoes.md`. O texto abaixo é o do primeiro QA.

## Veredito

**Nenhum bug causado pela F16.** Há 6 bugs anteriores à fase, 3 de severidade alta e 3 média, e 10 riscos
baixos. Os 500 anteriores à fase não bloqueiam (decisão 5 do roteiro).

| Parte | Cenários | OK | Com BUG | Só RISCO | Não executado |
|---|---|---|---|---|---|
| A | 9 | 3 | 1 (A01) | 5 | 0 |
| B | 11 | 7 | 4 (B03 a B06) | 0 | 0 |

Evidência principal:

- **Seguir a mensagem funciona:** dos 1078 casos do A02, 982 chegam ao 200 em até 3 passos, sem
  laço. Os outros 96 são da B4, que não sugere data. Com vários depósitos sem cotação há mais passos (RA1).
- **`fields` corrige o erro:** trocar só o campo apontado resolveu cada erro da jornada de cadastro.
- **Nada técnico na resposta:** 2319 pedidos e 57 mensagens distintas na Parte A, sem GUID, data ISO ou chave
  de configuração.
- **Igual à `main`:** 48 casos de protocolo e 81 valores adversários, sem diferença de status.
- **`Sgs__BaseUrl` em Linux:** a importação completa pelo SGS falso gravou as mesmas cotações da semente, e a
  credencial não apareceu em log nem resposta.
- **409 e 429 reais:** a instrução da mensagem funciona nos dois. Nenhum depósito ficou fora da vigência.
- **Imagem Docker da fase:** monta e roda. A validação não tinha coberto isso.

## Bugs

Todos reproduzidos pelo coordenador em ambiente separado, na fase e na `main`, salvo onde indicado.

| Id | Severidade | Problema | Na `main` |
|---|---|---|---|
| BUG-1 (B2 da parte B) | alta | Corpo com `Content-Type: application/json; charset=utf-16` e bytes inválidos (`{ }`) dá 500 em `POST /api/assets`, `POST /api/positions` e `PUT /api/assets/{id}`. Esperado: 400 com a D3 | igual |
| BUG-2 (B3 da parte B) | alta | Corpo acima de 30 MB, corpo que para de chegar e `chunked` malformado dão 500: o middleware ignora o status da `BadHttpRequestException`. Esperado: 413, 408 e 400 no envelope | igual |
| BUG-3 (B4 da parte B) | alta | `\u0000` em `name` ou `issuer` dá 500: o PostgreSQL recusa o caractere. Esperado: 400 com o campo | igual |
| BUG-4 (B1 da parte B) | média | Se o SGS manda o cabeçalho e não termina o corpo, a importação fica presa, sem timeout, retry nem log de falha, até a API reiniciar. A API segue atendendo e nada errado é gravado, mas as cotações param em silêncio. Na triagem, continuava presa depois de 200 s | não executado: a `main` não troca o endereço. Pelo diff, a F16 só mudou o `BaseAddress` desse cliente |
| BUG-5 (B1 da parte A, B5 da parte B) | média | `POST /api/assets` sem `issueDate` dá 201 e grava `0001-01-01`. Esperado: 400 pedindo a data | igual |
| BUG-6 (RISCO-1 da parte B) | média | Lista em `assetType` grava outro tipo: `"Lci,Lca"` dá 201 como `TreasuryBond`, `"Cdb,Lci"` como `Lci`. **Subiu de risco baixo para bug médio na triagem:** o tipo define a isenção de IR, então o título gravado é tributado de forma diferente da enviada | igual |

Os três altos não perdem dados nem alteram valores. Os bugs 1, 2, 5 e 6 pedem chamada direta à API: o front
manda JSON em UTF-8, exige a data de emissão e usa lista fechada de tipos.

Corrigir os bugs 1 a 3, 5 e 6 muda status de resposta, o que a F16 não permite ("os status são os mesmos de
antes"). O 4 é da importação, fora do escopo da fase. Ficam como pendências no ROADMAP, para decisão do
Matheus.

## Riscos (todos de severidade baixa)

| Id | Origem | Descrição |
|---|---|---|
| RA1 (R1 da parte A) | sequência da `main`; a sugestão é nova | Com a importação parada e vários depósitos sem cotação de CDI, "Escolha uma data até esse dia" leva a outra lacuna: um passo por depósito, 5 no teste. Termina sempre |
| RA2 | texto novo | Nome com U+202E inverte na tela o resto da mensagem |
| RA3 | texto novo, para o front | O cartão "No vencimento" pede para escolher uma data onde não há campo de data (decisão 3) |
| RA4 | `main` | `rate`, `issueDate` e `maturityDate` ausentes não são pedidos com "Informe": `{}` cita 4 dos 7 campos |
| RA5 | `main` | Investimento inteiro antes de 2020: as mensagens da vigência e do calendário se contradizem (decisão 1) |
| RA6 | texto novo | O limite de 10 anos do `/monthly` pode sugerir data final antes de 2020 (decisão 2) |
| RA7 | texto novo | Sem cotações, a única data sugerida é a do depósito, com rendimento zero |
| RA8 | `main` aceita o nome | Quebra de linha no nome sai dentro da `message`. No log ela não aparece: o nome não vai para lá |
| RB2 | `main` | Nome só com espaço de largura zero (`\u200b`) é aceito |
| RB3 | `main` | Nome com 61 emojis é recusado com "até 120 caracteres" |

Correção ao roteiro: nas linhas 5 e 6 do A03, o limite de 10 anos é só do `/monthly` (RN-20). O `/accumulated`
não tem esse limite.

## Dados criados durante o QA

Tudo existiu só em `qaf16a-db`, `qaf16b-db` e `qaf16c-db` (triagem), removidos com os volumes anônimos, as
redes e as imagens `qaf16*`. `fixedincome-api`, `fixedincome-db` e `freellmapi-freellmapi-1` não foram
tocados.
