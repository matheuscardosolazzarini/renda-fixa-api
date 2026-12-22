# QA exploratório F16, Parte A (a pessoa que lê a mensagem, pilha `qaf16a`)

Executor: agente `qa-exploratorio`. Roteiro: `docs/QA-F16-ROTEIRO.md` (aprovado pelo Matheus em
22/12/2026, com as seis propostas de "Decisões antes de executar"). Escopo: QA16-A00 a A08. A Parte B
rodou ao mesmo tempo, em outra instância. Nada foi corrigido. Scripts e saídas ficam no scratchpad
(`C:/Users/matheuss/AppData/Local/Temp/claude/s/325850775458/scratchpad/qaf16a`).

## Veredito da Parte A: SEM BUGS BLOQUEANTES

- 9 cenários: **3 OK** (A00, A02, A08), **5 RISCO** (A03 a A07), **1 BUG** (A01, anterior à fase), 0
  `NÃO EXECUTADO`, 0 `NÃO CONCLUSIVO`.
- Nenhum 500. Nenhuma linha `!!` no verificador próprio (2319 pedidos, 57 mensagens distintas) nas
  respostas da fase. Zero `fail:` no log.
- Nos pontos comparados com a `main`, mesmos status e mesmos `data`.

| # | Severidade | Tipo | Resumo | Na `main`? |
|---|---|---|---|---|
| B1 | média | BUG | Cadastro sem `issueDate` dá 201 e grava emissão `0001-01-01` | igual (anterior à fase) |
| R1 | baixa | RISCO | Com vários depósitos sem cotação, a data sugerida não serve e são até 5 passos | mesma sequência de erros; a sugestão é nova |
| R2 | baixa | RISCO | Nome com U+202E inverte na tela o resto da mensagem | nome é aceito; a mensagem com o nome é nova |
| R3 | baixa | RISCO | Cartão "No vencimento" manda escolher data onde não há o que escolher | cartão já falhava; o texto é novo |
| R4 | baixa | RISCO | `rate`, `issueDate` e `maturityDate` ausentes não são pedidos como ausentes | igual |
| R5 | baixa | RISCO | Investimento inteiro antes de 2020: A16 e A17 se contradizem (decisão 1) | o investimento é aceito igual |
| R6 | baixa | RISCO | C5 sugere data final anterior a 2020 (decisão 2) | mesmo status; texto novo |
| R7 | baixa | RISCO | "Escolha uma data até esse dia" no dia do próprio depósito dá rendimento zero | mesmo cálculo |
| R8 | baixa | RISCO | Nome com quebra de linha é aceito e a `message` sai com a quebra | nome é aceito igual |

## Ambiente

| Item | Valor |
|---|---|
| Data | 22/12/2026. `T` = `C` = 2026-12-22, `L` = 2026-12-21, IPCA até 11/2026 |
| Commit base | `4a78c1924e4f7742b2d4b613d4d1dc92fce30b08`; fase só na árvore (`git diff` sha256 `d49ba761c6ff21b6...`, igual no início e no fim) |
| API | `qaf16a-fase` (imagem `qaf16a-fase:latest`, da árvore) em `127.0.0.1:28161`; `qaf16a-main` (GHCR do `HEAD`) em `127.0.0.1:28162`; mesmo banco `qaf16` em `qaf16a-db` (55461); `Development`, importação desligada, limite 100000 |
| Front (A07) | `dist` de `renda-fixa-web` por `serve-static.mjs` em `127.0.0.1:28163`, com proxy para 28161. `git log b55bb98..HEAD -- src` vazio |
| Banco | 1749 cotações de CDI (2020-01-02 a 2026-12-21), 83 de IPCA (2020-01 a 2026-11), 399 feriados |

Os scripts do roteiro rodaram sem alteração. Os demais (`a00` a `a08b`, `front16e`) são complementos
desta execução.

## Como reproduzir (base comum)

Preparação do roteiro (banco, migrations e o `insert` de cotações), API em `$B`. `sq` é o `psql` do
banco do QA. "Restaurar" é voltar `index_rate` e `holiday` às cópias `qa_rate` e `qa_holiday`. Todos os
`POST` e `PUT` usam `Content-Type: application/json`, sem outros cabeçalhos.

## Cenários

### QA16-A00, linha de base: OK

Um investimento de cada `indexType` com depósito em 02/03/2026. `GET /api/assets`, detalhe, projeções
sem data e em 30/11/2026, resumo, `/accumulated`, `/monthly` e `/api/indexes/Cdi`: todos 200 com
`message: null`, `fields: []` e `data` idêntico ao da `main` (que não tem a chave `fields`, como
esperado).

### QA16-A01, cadastro guiado pelas mensagens: BUG (B1) e RISCO (R4, R5 no A04)

Seguiu como o esperado:

- Corrigindo só o primeiro campo de `fields`: A10, A11, A1, A2, A3, A8 e 201. Nenhuma mensagem voltou e
  nenhum campo certo foi apontado.
- Tetos: 500, 100 (PreFixed), 100 (Ipca) e 10,123456 dão 201; 500,000001, 101, 100,01 e 10,1234567 dão
  A4, A5, A6 e A7. Datas trocadas dão A8.
- Depósito: A13, A15, A14, A16 (um dia antes e um depois); emissão e vencimento exatos dão 201.
- Edição com depósito: só emissão, só vencimento, os dois, invertidos e iguais dão A9 com
  `["issueDate","maturityDate"]`; nome e taxa dão 200.
- Exclusão: A12 com `[]`; sem depósito 204; depois A18 com `[]` nas rotas com id e `["assetId"]` no
  depósito.

#### B1 (média, anterior à fase): cadastro sem `issueDate` é aceito com a data 0001-01-01

```http
POST /api/assets
{"name":"QA-F16 sem emissao","issuer":"QA-Banco","assetType":"Cdb","indexType":"PreFixed","rate":10,"maturityDate":"2030-01-02"}
```

- **Obtido:** `201`, `"issueDate":"0001-01-01"`. Depois, um depósito em 2031-01-04 responde "A data do
  depósito precisa estar entre a emissão (01/01/0001) e o vencimento (02/01/2030) do investimento."
- **Esperado:** `400` "Informe a data de emissão.", `fields: ["issueDate"]`.
- **Fonte:** tabela D e rótulos da `SPEC-F16` (D1), cenário A01 passo 1, bom senso.
- **`main`:** igual (201).
- **Alcance:** o formulário do front exige a data; acontece por chamada direta à API.
- **Teste sugerido:** `Cadastro_sem_data_de_emissao_retorna_400_pedindo_a_data`.

#### R4 (baixa): campos numéricos e de data ausentes não entram no "Informe"

`POST /api/assets` com `{}` responde "Informe o nome. Informe o banco ou emissor. Informe o tipo do
investimento. Informe como o investimento rende.", com quatro campos, e não os sete. Faltando só um:

| Omitido | Resposta | Esperado |
|---|---|---|
| `rate` | 400 "A taxa precisa ser maior que zero." `["rate"]` | "Informe a taxa." |
| `maturityDate` | 400 "O vencimento precisa ser depois da emissão." `["maturityDate"]` | "Informe a data de vencimento." |
| `issueDate` | 201 | ver B1 |

No depósito (`POST /api/positions`): sem `applicationDate`, A17 ("precisa estar entre 01/01/2020 e
31/12/2050"); sem `assetId` ou com `{}`, 404 "Não encontramos este investimento." `["assetId"]`; sem
`investedAmount`, A13. A `main` tem os mesmos status. Fonte: A01, "todos os campos ausentes juntos";
bom senso. Parente do já conhecido `"rate": null`.

### QA16-A02, obedecer à data sugerida: OK

`segue16.mjs 40` com as três lacunas: 295 casos em 0 passo, 647 em 1, 26 em 2, 14 em 3 e 96 sem data
sugerida (todos B4, de junho de 2026). `LAÇO` = 0, nenhum `STATUS`. No resumo, o terceiro passo cita o
nome do outro investimento ("QA-F16 S0 Cdi"). À mão: depósito IPCA+ de 20/06/2026 com
`referenceDate=2026-08-03` sugere 20/06/2026 e dá 200; depósito em CDI de 12/05/2026 sugere 12/05/2026 e
dá 200 com rendimento zero.

A carteira do script tem poucos depósitos sem cotação. Com mais, o limite de 3 passos estoura (R1).

### QA16-A03, bordas de período: RISCO (R6)

As linhas 1 a 4 e 7 a 11 saíram como o roteiro diz, com o mesmo status da `main` em todas. Seguindo as
sugestões: `from=2020-01-01` dá 200; a linha 7 com 28/02/2030 dá 200 com `effectiveTo` cortado; de 2050
em diante só C10 e C11, nunca C6 ou C7. `/monthly` sem cotação no período: 200 com `months: []`.
`/api/indexes/{Foo|1|PreFixed}`: C1 com `["indexType"]`.

Correção ao roteiro (não é achado): nas linhas 5 e 6, o `/accumulated` não tem o limite de 10 anos
(RN-20 é do `/monthly`), então responde direto C6 ou C7. A C5 só aparece no `/monthly`.

#### R6 (baixa, decisão 2): a C5 sugere data anterior a 2020

`GET /api/indexes/Cdi/monthly?from=2009-01-01&to=2026-12-01` responde "O período pode ter no máximo 10
anos. Começando em 01/01/2009, a data final vai até 01/01/2019." Seguindo (`to=2019-01-01`): "Só temos o
CDI a partir de janeiro de 2020." Trocando só `from`, como `fields` pede (`from=2020-01-01`): "A data
inicial não pode ser depois da data final." Só então a pessoa muda o `to`. Igual para IPCA. Com
`from=2015-06-15` (sugere 15/06/2025), trocar o `from` já dá 200. Fonte: bom senso. Texto aprovado.

### QA16-A04, bordas de calendário: RISCO (R5)

Linhas 1 a 7 como o esperado, e o mesmo nas linhas 1 e 3 com investimento em CDI. Projeção em
9999-12-31 dá 200 com `referenceDate` ecoada como `9999-12-31` e valores limitados ao vencimento
(iguais aos de 2030-01-01 e aos da `main`). Resumo em 01/01/2060 cita o investimento de 2049 a 2060, e não
o outro.

#### R5 (baixa, decisão 1): investimento inteiro antes de 2020 não aceita depósito e ninguém avisa

`POST /api/assets` com `issueDate` 2015-01-01 e `maturityDate` 2019-12-31 (PreFixed, taxa 10): 201.
`POST /api/positions` com `applicationDate` 2018-06-01: "A data do depósito precisa estar entre
01/01/2020 e 31/12/2050." Com 2020-01-01: "... entre a emissão (01/01/2015) e o vencimento (31/12/2019)
do investimento." Nenhuma data serve.

### QA16-A05, sem cotações, série curta e série parada: RISCO (R1, R7)

| Estado | Resultado |
|---|---|
| Sem cotações | CDI: B1 com 02/03/2026, seguida dá 200; IPCA: B3; prefixado 200; resumo 400 com o nome; `/accumulated` C12, `/monthly` 200 vazio. OK |
| 11 meses de IPCA | B4 "falta a de dezembro de 2025" sem data e em `T`; 01/12/2026 dá 200. OK |
| 1 mês de IPCA | B2 de março de 2026, "até 02/03/2026", seguida dá 200. OK |
| CDI parado há 10 dias úteis (`P` = 2026-12-07) | Em `T`, B1 com 08/12/2026; sem data 200. Depósito em 14/12: sem data B6, na data 200, em 15/12 B1 com 14/12. OK com um depósito; ver R1 |
| Sem feriados | B9 no `POST /api/positions`, nas projeções, no resumo, no `/accumulated` e no `/monthly` dos dois indexadores. OK |
| Grande demais (taxa 999999) | B8, com o nome no resumo e na projeção por título, sem nome na projeção do depósito, `[]`. OK |

#### R1 (baixa): a data sugerida não serve quando há vários depósitos sem cotação

É a situação comum de importação parada com depósitos registrados depois.

```sql
delete from index_rate where index_type='Cdi' and reference_date > '2026-12-07';
```

Um investimento CDI (100, 2025-01-02 a 2030-01-02) e cinco depósitos de 1000 em 2026-12-09, 10, 11, 14 e
15. `GET /api/portfolio/summary?referenceDate=2026-12-22`, obedecendo à data de cada resposta:

| `referenceDate` | `message` |
|---|---|
| 2026-12-22 | "... Não temos a cotação do CDI de 15/12/2026. Escolha uma data até esse dia." |
| 2026-12-15 | "... de 14/12/2026. ..." |
| 2026-12-14 | "... de 11/12/2026. ..." |
| 2026-12-11 | "... de 10/12/2026. ..." |
| 2026-12-10 | "... de 09/12/2026. ..." |
| 2026-12-09 | 200 |

- **Obtido:** 5 passos; cada data sugerida dá outro 400. Um passo a mais por depósito. A ordem de
  cadastro dos depósitos não muda nada. O mesmo na projeção por título. No IPCA, o A02 mostrou a forma
  curta (20/06, 15/06, 01/06).
- **Esperado:** uma data que sirva no primeiro passo (a menor entre as que faltam).
- **Fonte:** nota da B1 na `SPEC-F16` ("a data que falta ainda serve"); A02 e tabela de severidade
  ("mais de 3 passos é `RISCO (baixa)`"). Não é laço: termina. O coordenador pode querer subir a
  severidade, porque a frase promete algo que não se cumpre.
- **`main`:** mesma sequência de cotações ausentes (conferida passo a passo), sem sugerir data.
- **Teste sugerido:** `Resumo_com_varios_depositos_sem_cotacao_sugere_uma_data_que_serve`.

#### R7 (baixa): a única data sugerida é o dia do depósito

Com `delete from index_rate`, a B1 sugere 02/03/2026, dia do depósito: 200 com rendimento zero. A pessoa
segue a instrução e não vê rendimento nenhum. Fonte: bom senso, previsto no roteiro.

### QA16-A06, nome estranho na mensagem e no log: RISCO (R8, e R2 no A07)

`nomes16.mjs`: 15 de 15 `ok`, nome igual caractere por caractere, JSON válido, `{0}` e `%s` como texto,
nenhum nome recusado. Log: `CANARIO16` = 0, `fail:` = 0, e a linha `Resposta 400` traz o id do depósito e
a data em ISO, sem o nome.

Observações sem severidade:

- Dois investimentos com o mesmo nome, um com lacuna: o resumo diz só `o investimento "QA-F16 gemeo"` e a
  pessoa não sabe qual é.
- O nome `QA-". Escolha uma data até 01/01/2030.` imita a mensagem. É o texto da própria pessoa.

#### R8 (baixa): quebra de linha no nome aparece na `message`

```http
POST /api/assets
{"name":"QA-linha\nfail: CANARIO16 linha forjada","issuer":"QA-Banco","assetType":"Cdb","indexType":"Cdi","rate":100,"issueDate":"2025-01-02","maturityDate":"2030-01-02"}
POST /api/positions
{"assetId":"<id>","investedAmount":1000,"applicationDate":"2026-03-02"}
GET /api/assets/<id>/projection?referenceDate=2026-06-30      (antes: delete da cotação de CDI de 2026-05-12)
```

201 e, depois, `message` com `\n` dentro do nome. Esperado: a regra não existe; o roteiro pede
`RISCO (baixa)`. O log não é afetado. A `main` aceita o mesmo nome.

### QA16-A07, front atual com a API da fase: RISCO (R2, R3)

- `/inicio`, `/investimentos`, `/investimentos/{id}`, `/depositos` e `/cdi-e-inflacao` com tudo certo:
  valores na tela, sem `ERRO DE PÁGINA`.
- Lacuna com o nome `QA-<img src=x onerror=alert(16)>`: mensagem inteira, nome como texto, nenhum
  `DIÁLOGO`, com "Escolher outra data".
- Edição do vencimento com depósito: a A9 aparece no aviso e o que foi digitado continua no campo.
- Sem cotações: `/inicio` e o detalhe mostram a B1, com seletor de data. `/cdi-e-inflacao` **não** mostra a
  C12: o front troca o 400 do período pelo estado vazio dele ("Não há CDI publicado neste período..." e
  "A inflação deste período ainda não saiu..."). É desenho do front (CA-23, `emptyText`), e não efeito da
  fase. Fica anotado para a rodada do front, porque com o banco vazio essas frases não ajudam.

#### R2 (baixa): nome com U+202E torna a mensagem ilegível na tela

Nome `"QA-\u202eodartnoc"` (CDI), depósito em 2026-03-02, cotação de CDI de 2026-05-12 apagada,
`GET /api/portfolio/summary` e a tela `/inicio`.

- **Obtido:** a API devolve o nome intacto, e o navegador exibe o resto da frase de trás para a frente:
  `"QA-ed IDC od oãçatoc a somet oãN ."contrado .aid esse éta atad amu ahlocsE .6202/50/21`.
- **Esperado:** o texto da mensagem legível, com o nome isolado (U+2068 e U+2069) ou sem caracteres de
  controle de direção.
- **Fonte:** RN-21, "texto que quem exibe pode mostrar como está"; bom senso. Exige que a própria pessoa
  digite o caractere.
- **`main`:** aceita o nome; a `message` não o citava.
- **Teste sugerido:** `Mensagem_com_nome_do_investimento_neutraliza_controles_de_direcao`.

#### R3 (baixa, decisão 3, para o front): pedido de data no cartão "No vencimento"

- Investimento prefixado de 2025-01-02 a 2060-01-02, depósito em 2026-03-02, tela `/investimentos/{id}`.
  `GET /api/assets/{id}/projection?referenceDate=2060-01-02` dá 400 B7, e o cartão mostra "... Só
  calculamos datas entre 01/01/2020 e 31/12/2050. Escolha outra data.". A data é o vencimento: não há o
  que escolher.
- Investimento CDI até 2030, cotação de 2026-05-12 apagada, `/investimentos/{id}?data=2026-05-01`: a parte
  de cima mostra os valores e o cartão do vencimento diz "Não temos a cotação do CDI de 12/05/2026.
  Escolha uma data até esse dia."

### QA16-A08, README, `.http` e varredura: OK

- Seção "Erros" do README: confere com o visto nesta parte (envelope, `fields` nunca nulo, 404 do
  `POST /api/positions` com `["assetId"]`, sem GUID nem chave na resposta). 409, 429, 415 e o
  `Sgs:BaseUrl` são da Parte B.
- `.http`: a RN-06 responde 400 com a A9 e `["issueDate","maturityDate"]`; a taxa zero, 400 com a A3 e
  `["rate"]`.
- `varre16.mjs`: nenhuma linha `!!`, todas as mensagens são do inventário.
- Log da `qaf16a-fase`: 648 linhas `Resposta {status}: {detalhe}`, nenhum detalhe repetido em resposta;
  sem `fail:`, `Exception`, senha ou `CANARIO`. O único `warn:` é o do redirecionamento HTTPS.

## Dados criados

Investimentos e depósitos `QA-*` (e um `EXEMPLO-` do `.http`) só existiram no banco `qaf16` do
`qaf16a-db`, removido com o contêiner. Não sobrou nada. No scratchpad ficam scripts, fotos de tela e logs.

## Limpeza

Removidos `qaf16a-fase`, `qaf16a-main`, `qaf16a-db` (com o volume anônimo), `qaf16a-net`,
`qaf16a-fase:latest` e o servidor do front (pelo PID). Contêineres alheios iguais à foto inicial e
`git diff` com o mesmo sha256. O único volume a mais na lista é o do `qaf16b-db`, da Parte B, em execução.
