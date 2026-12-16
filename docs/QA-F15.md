# QA exploratório — F15: Variação mensal dos indexadores

Executado em 15/12/2026 (terça), à noite em Brasília, pelo roteiro `docs/QA-F15-ROTEIRO.md`, que o
Matheus aprovou com as cinco "Decisões antes de executar" como propostas. A execução teve três etapas:

- **Preparação comum, sequencial.** Montou as imagens `qaf15-fase`, da árvore de trabalho, e
  `qaf15-main`, de `origin/main` (`f79aaa5`). Fez uma cópia só de leitura do mercado do
  `fixedincome-db` com `pg_dump` de `holiday`, `index_rate` e migrations, sem a carteira. O
  contêiner foi iniciado com `docker start` e parado de novo no fim.
- **Duas partes em paralelo**, cada uma com pilha e banco próprios, em `127.0.0.1:28151` a `28155`:
  - **Parte A** (`docs/QA-F15-parteA.md`): cenários A00 a A15, com cotações reais e só leitura.
    Cobriu entrada malformada, a série real inteira item a item, o oráculo SGS 4391 e 433, viradas de
    ano e feriados, fuzz diferencial, o que o front vê, datas extremas, a regressão contra a `main` e
    a documentação.
  - **Parte B** (`docs/QA-F15-parteB.md`): cenários B00 a B10, com cotações manipuladas por SQL.
    Cobriu custo com 121 itens, leituras concorrentes, limite de escritas, importação simulada e real,
    lacunas ao vivo, calendário e dados sujos.

A cópia do mercado tinha a última cotação de CDI (L) em 2026-12-08, o corte (C) em 2026-12-09 e o
último IPCA (M) em 2026-10. O passo 3 do roteiro, de atualização das cotações, não rodou, porque L
estava a menos de 10 dias da data de execução. A internet foi usada só para as URLs públicas do SGS,
nos cenários A07 e B08.

## Veredito

**Sem bug de valor, de 500 ou de dados.** Há 2 bugs de severidade baixa, ambos no README escrito pela
fase, e 6 riscos de severidade baixa. Desses riscos, 4 já existiam na `main` e 2 são por desenho.

| Parte | Cenários | OK | BUG | RISCO | Não executado |
|---|---|---|---|---|---|
| A | 16 (A00–A15) | 13 | 1 cenário (A15), com 2 bugs baixos | 2 baixos | 0 |
| B | 11 (B00–B10) | 11 | 0 | 4 baixos | 0 |

Nenhum dos 27 cenários teve 500 ou `fail:` no log.

Evidência principal:

- **Série real:** 84 meses de CDI (2020-01 a 2026-12) e 82 de IPCA (2020-01 a 2026-10), sem nenhuma
  divergência contra o `/accumulated`, contra o recálculo da RN-09 a partir das cotações e contra o
  IPCA publicado. A comparação com o oráculo SGS deu 83 de 83 meses cheios de CDI iguais em 2 casas e
  82 de 82 meses de IPCA iguais.
- **Fuzz:** 400 períodos por indexador, sem divergência. Nenhuma lacuna virou lista vazia.
- **Regressão contra a `main`:** 1214 requisições ao `/accumulated` e a `GET /api/indexes`, mais 332
  da Parte A, todas iguais byte a byte. O `swagger.json` mudou só por adição.
- **Custo:** com 121 itens, o p95 ficou entre 29 e 50 ms, cerca de 1 vez o `/accumulated`, e a resposta
  teve cerca de 14,5 KB. Com 200 leituras simultâneas, o p95 foi de 2,5 s, só com respostas 200 e um
  único corpo por URL.
- **Importação:** a cotação nova muda o último item e o `effectiveTo` sem reinício, e outubro fica
  idêntico byte a byte. Durante as escritas, as leituras devolvem só os dois corpos possíveis.

## Bugs

| Id | Severidade | Onde | Problema | Situação |
|---|---|---|---|---|
| A15-1 | baixa | `README.md`, seção "Variação mensal de um indexador" | O exemplo de resposta usa os valores da série sintética S1 da spec (`0.551377`…) sem dizer que são ilustrativos. Com dados reais, `GET /api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20` dá outros números | Corrigido no fechamento: o exemplo passa a dizer que é ilustrativo |
| A15-2 | baixa | `README.md`, seção nova, e a nota do contrato em `SPEC-F15-EXECUCAO.md` | A frase "no IPCA de um mês só o JSON pode sair com 4 casas (`0.8200`)" não vale com dados do banco. `index_rate.value` é `numeric(12,6)` (`IndexRateConfiguration.cs:29`), e `GET /api/indexes/Ipca/monthly?from=2026-09-01&to=2026-09-01` devolve `0.820000`; os 213 literais conferidos saíram com 6 casas. As 4 casas só aparecem com cotações em memória nos testes, que foi a origem da nota da F12 | Corrigido no fechamento: a frase sai do README, e a nota da spec é corrigida |

Na triagem, os dois se reproduzem com a requisição registrada e pela leitura do código.

## Riscos (todos de severidade baixa)

| Id | Origem | Descrição |
|---|---|---|
| A09 | `main` | A lacuna do IPCA antes de 2020 responde "Cotação de IPCA ausente para 2019-12." sem dizer que a série começa em 01/2020. É igual ao `/accumulated` |
| A11 | por desenho (D-6) | O atalho "10 anos" (2016-12-15 a 2026-12-15) passa no limite e depois dá 400, por lacuna no IPCA ou por calendário no CDI, porque a série começa em 2020. O front deve limitar `from` a 2020-01-01. O README já diz isso |
| B02 | `main` | Com 100 ou mais leituras simultâneas, o pool do Npgsql ocupa as 100 conexões do PostgreSQL por cerca de 5 minutos, e o processo fica entre 580 e 680 MiB. O `/accumulated` sozinho reproduz o mesmo. Não houve 500 |
| B09b | `main` | Com `holiday` vazia, o IPCA também devolve 400 de calendário, embora não use dia útil. O `/accumulated` faz igual |
| B09c | `main` | `to` igual a 2050-12-30 ou 2050-12-31, ainda dentro da cobertura, dá 400 "Data 2051-01-01 fora do período coberto", porque o corte da RN-13 é calculado antes. As duas rotas fazem igual |
| B10 | por desenho (D-1) | Quando cada mês cabe no `decimal` mas a composição não cabe, o `/monthly` responde 200 com os itens e o `/accumulated` responde 400 de estouro. Só ocorre com dados absurdos semeados por SQL, como um IPCA de 999999,99% ao mês. Cada item continua igual ao `/accumulated` com as datas dele, que é o que a RN-20 garante |

Observações sem severidade:

- `HEAD` e `OPTIONS` respondem 405 com `Allow: GET` na API inteira.
- `Cdi%00` e uma query acima de cerca de 16 KB são recusados pelo Kestrel antes da aplicação.
- O Swagger marca `months` com `nullable: true`, mas ele nunca vem `null`. É a convenção do
  Swashbuckle, registrada na spec.
- O snapshot `../renda-fixa-web/openapi/renda-fixa-api.json` do front ainda não tem a rota: o front
  precisa regenerá-lo.
- Continuam valendo, com o mesmo comportamento nas duas rotas, as pendências herdadas da F12: formatos
  de data alternativos, `indexType` com espaço e parâmetro repetido, em que o primeiro vence.

## Dados criados durante o QA

- Nenhum título nem aporte foi criado; o B03 confirma 0 títulos.
- As cotações sintéticas e as manipulações existiram só em `qaf15b-db` e foram removidas com o
  contêiner.
- O banco do Compose não recebeu escrita: as fotos de `index_rate` antes e depois são iguais, e
  `fixedincome-db` e `fixedincome-api` voltaram ao estado `exited` em que estavam.
- Os contêineres `qaf15*`, a rede `qaf15-net` e as imagens `qaf15-*` foram removidos no fim. A lista
  de volumes é igual à foto inicial.
