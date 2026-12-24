# QA da F17 — Parte B: quem sobe a API e a importação

## Veredito

**SEM BUGS BLOQUEANTES.** Nenhum bug, nenhum 500 e nenhum valor diferente da `main`. Ficaram seis riscos
baixos.

## Ambiente

- Data: 23/12/2026 (`T` = 2026-12-23, última cotação de CDI `L` = 2026-12-22).
- Código: branch da fase sobre o commit `3b1820e`, ainda sem commit da F17.
- Imagens: `fixedincome-f17:fase` (`4278335eb5eb`) e `fixedincome-f17:main` (`f426810faafd`).
- Docker Desktop no Windows. PostgreSQL próprio, esquema pela imagem de migração da última release,
  cotações inventadas. Só contêineres e rede `f17qa-b-*`, portas 28421 a 28439.
- O Banco Central não foi consultado: a importação apontou para o SGS falso, o domínio dele foi desviado
  para o próprio contêiner, e nenhum log guardado cita o endereço real.
- A Parte A rodou ao mesmo tempo.

## Cenários

| Cenário | Estado | Resumo |
|---|---|---|
| B00 linha de base e SGS falso | OK | três cotações de 0,035000; `Healthy` na fase e na `main` |
| B01 tamanho do corpo | OK, com o risco R5 | todos os casos como o esperado |
| B02 nomes de host | OK, com os riscos R3 e R6 | todos os casos como o esperado |
| B03 configuração | OK, com o risco R4 | todos os casos como o esperado |
| B04 `EXECUCAO.md` ao pé da letra | OK | a variante do Linux foi feita na máquina virtual do Docker, não num host Linux |
| B05 importação | OK, com os riscos R1 e R2 | todos os casos do roteiro e os extras |
| B06 antes, durante e depois da lacuna | OK | 0 diferenças nos pares que deviam ser iguais |
| B07 varredura | OK | ver os limites em "O que não rodou" |

### B01 — Corpo

- `PUT` e depósito com 16.384 bytes aceitos; com 16.385, 413 "Os dados enviados são grandes demais.", no
  envelope e com `fields: []`. Corpo que para de chegar, 408; tamanho declarado a menos, 400.
- `Expect: 100-continue` acima do limite: 413 sem pedir o corpo.
- `DELETE`, `GET`, rota inexistente, método trocado e `text/plain` com corpo grande: o status normal, sempre
  no envelope. A conexão não ficou presa.
- Extra, em pedaços: um pedaço de 16.370 bytes passa e um de 16.384 dá 413; pedaço malformado, 400.
- A diferença para a `main` está nos casos de 413 e nos que dependem dele.

### B02 — Hosts

- Os quatro nomes da lista, em maiúsculas e com qualquer porta: 200.
- Nomes e IPs de fora, `localhost.`, `api.`, `localhost:`, a forma longa do IPv6 e `127.1`: 400 sem corpo,
  também em `HEAD`, em HTTP/1.0 e em `/health`. O log diz qual nome chegou.
- `X-Forwarded-Host` não muda o resultado.
- HTTP/1.1 sem `Host` ou com dois: 400, igual à `main`.

### B03 — Configuração

- Os dois limites novos aceitam ` 50 `, `+50`, `050` e 2147483647. Recusam vazio, zero, negativo, `1e3`,
  `1.200`, `1 200`, `50.0`, `0x32`, texto e número grande demais: exit 1, chave na mensagem, sem pilha.
- `AllowedHosts` vazio, só com espaço ou só com `;` impede a partida. `*`, `0.0.0.0` e `[::]` liberam tudo.
  Espaços e `;` sobrando não atrapalham.

### B04 — `EXECUCAO.md`

Com a lista padrão, `localhost` funciona e um contêiner vizinho recebe 400 sem corpo, com o nome no log. Com
a variável do exemplo, os dois recebem 200. A porta fica só em `127.0.0.1`. Na variante com
`--network host`, o loopback respondeu 200 e os IPs de rede da máquina virtual recusaram a conexão.

### B05 — Importação

Nos casos do roteiro, nenhuma cotação gravada mudou, a busca nova entrou mesmo com o preenchimento falhando e
uma série não atrapalhou a outra. Destaques:

- Parar a API no meio do preenchimento levou menos de 1 s, sem falha no log. Ao voltar, só as três lacunas
  restantes foram pedidas.
- Duas APIs no mesmo banco: cada lacuna foi pedida duas vezes (houve sobreposição), sem repetição e sem
  `fail:`.
- Véspera com valor implausível: a lacuna é preenchida e a véspera é ignorada (decisão 11: aceito).

Casos extras, fora do roteiro, todos sem gravar nada errado:

| Caso | Obtido |
|---|---|
| Erro 500 no segundo período de três | o primeiro fica gravado; os outros entram na execução seguinte |
| Exatamente 5 períodos | 5 pedidos |
| Período que atravessa fim de semana e feriado | um pedido por período |
| Resposta fora de ordem, data repetida, item fora do período | grava só o que faltava, uma vez |
| `[]` com 200 | aviso, sem falha, pedido de novo |
| `null`, `[null]`, campo ausente, valor com vírgula | a série falha e nada é gravado; `null` é tentado 4 vezes |
| Busca nova falha | o preenchimento não é tentado |

`[null]` aparece no log como `NullReferenceException`. A `main` faz o mesmo na busca nova: é anterior à fase.

### B06 — Lacuna

- 355 leituras: antes contra depois, 0 diferentes (repetido numa segunda rodada).
- Fase contra `main`, durante e depois: 0 diferentes.
- Durante a lacuna, só 200 que viraram 400 citando 12/05/2026 ou junho de 2026, e 7 listagens sem a data que
  falta. Nenhuma projeção, acumulado ou mensal mudou de valor em silêncio.
- Seguindo a data sugerida: por depósito, sempre 200. No resumo e por investimento, às vezes a data leva a
  outro 400 com outra data. Com as duas lacunas deste teste, são até dois passos a mais. Igual na `main`, e é
  o R1 já registrado em `QA-F16-parteA.md`: anterior à fase.

## Bugs

Nenhum.

## Riscos

Todos de severidade baixa.

### R1 — O log da cotação recusada não diz qual data nem qual valor (da fase)

- **Reproduzir:** apagar do banco o CDI de 12/08/2025 e dar ao SGS falso a regra
  `{"troca":{"12|2025-08-12":"5.000001"}}`; subir a API com a importação ligada.
- **Obtido:** `DomainException: O valor do CDI está fora da faixa aceita, de 0% a 5% ao dia.`, seguido de
  "Falha ao importar as cotações de Cdi.". Antes, só o intervalo das lacunas, que pode ter anos.
- **Esperado (bom senso):** quem opera saber qual cotação conferir na fonte.
- **Teste sugerido:** `Valor_fora_da_faixa_registra_a_data_e_o_valor_recusados_no_log`.

### R2 — Uma lacuna antiga com valor implausível segura as lacunas seguintes (da fase, decisão 10)

- **Reproduzir:** apagar o CDI de 11/05/2022, 08/05/2024 e 14/05/2025; regra
  `{"troca":{"12|2022-05-11":"9.9"}}`.
- **Obtido:** só o primeiro período é pedido e falha, a cada execução. As lacunas de 2024 e 2025 ficam
  abertas enquanto a fonte mantiver o valor. A cotação nova e a lacuna de IPCA entram. Corrigida a fonte, tudo
  é preenchido.
- **Consequência:** as projeções que passam por essas datas seguem em 400. Nenhum valor sai errado.

### R3 — Pedido sem nome de host é aceito (da fase, documentação, decisão 8)

- **Reproduzir:** `GET /api/assets HTTP/1.1` com o cabeçalho `Host:` vazio, ou `GET /api/assets HTTP/1.0` sem
  `Host`.
- **Obtido:** 200, como na `main`. **Esperado pelo texto:** o `EXECUCAO.md` diz que `Host` fora da lista
  recebe 400 e não fala desses dois casos. Navegador e Nginx sempre mandam o nome.

### R4 — Lista de hosts digitada errado sobe sem aviso (da fase, decisão 9)

- **Reproduzir:** subir com `AllowedHosts` igual a `localhost,127.0.0.1`, `localhost 127.0.0.1`,
  `localhost:8080`, `http://localhost`, `localhost.` ou com aspas dentro do valor; pedir `GET /health` com
  `Host: localhost`.
- **Obtido:** a API sobe e responde 400 sem corpo. O motivo só aparece no log, a cada pedido.
- **Parecido:** `AllowedHosts__0=minha-api`, no formato de `ForwardedHeaders__KnownNetworks__0`, é ignorada em
  silêncio e vale a lista padrão.
- **Sugestão:** o `EXECUCAO.md` dizer que o nome vai sem porta, sem `http://` e numa variável só.

### R5 — Corpo em pedaços muito pequenos dá 413 bem antes de 16 KB (da fase, decisão 7)

- **Reproduzir:** `PUT /api/assets/{id}` válido, de 4.000 bytes, com `Transfer-Encoding: chunked` e pedaços de
  1 byte.
- **Obtido:** 413; a `main` dá 200. Em pedaços de 100 bytes é aceito. Nenhum cliente conhecido envia assim.
- **Sugestão:** a `API.md` trocar "um pouco menor que 16 KB" por algo como "menor que 16 KB, e bem menor se os
  pedaços forem muito pequenos".

### R6 — Recusa por host não conta no limite de leituras (da fase)

- **Obtido:** o pedido recusado pelo nome de host não gasta o limite de leituras, porque é recusado antes dele.
  Cada recusa gera uma entrada no log.
- **Peso:** baixo no uso local, com a porta só em `127.0.0.1`. Na AWS a lista é `*`, e não há recusa.

## O que não rodou

- A variante do Linux num host Linux de verdade.
- A varredura de `fail:` e de senha cobriu os logs da fase, da `main`, do SGS falso, do B06 e da última
  importação. Os contêineres efêmeros do B03 e do B04 e as importações intermediárias do B05 já tinham sido
  trocados; neles vale o que os scripts imprimiram.

## Ajustes nos scripts (só nas cópias, fora do repositório)

- A função `api` da preparação não funciona como está no roteiro: com `MSYS_NO_PATHCONV=1`, o `curl` do
  Windows não grava em `/dev/null`, e todo contêiner aparece como "NÃO SUBIU". Troquei por
  `curl -s -f ... >/dev/null 2>&1`.
- `conf17.mjs` rodou com dois contêineres por vez, em vez de quatro, por causa da memória.
- Scripts extras: corpo em pedaços, hosts, configuração, datas sugeridas e um SGS falso com mais defeitos.

## Dados criados e limpeza

- Os investimentos `QA-F17*` e seus depósitos só existiram nos bancos do QA, removidos com os contêineres.
- Os contêineres e a rede `f17qa-b-*` foram removidos. Os demais contêineres ficaram iguais aos de antes, e a
  árvore do repositório também. O único volume a mais na máquina é o do banco da Parte A.
