# Roteiro de QA — F18: Login e carteira por pessoa

Roteiro exploratório para o agente `qa-exploratorio`, em duas partes independentes que rodam em paralelo: a Parte A
escreve em `docs/QA-F18-parteA.md` e a Parte B em `docs/QA-F18-parteB.md`. O coordenador consolida em `docs/QA-F18.md`.
**Status: escrito em 24/12/2026, ainda não executado.** Este arquivo não traz resultado nenhum.

A F18 faz a API pedir o token do `renda-fixa-auth` e separa a carteira por conta. O "usuário" tem quatro caras: quem usa
a própria carteira, quem tem conta e tenta alcançar a de outra pessoa, quem não tem conta, e quem atualiza um ambiente
que já tinha carteira.

A pergunta que guia cada cenário: **existe algum jeito de ver, mudar ou perceber o que é de outra conta? E existe algum
momento em que a dona perde o acesso, um depósito ou um valor certo?**

## PROIBIDO, nas duas partes

- **Parar, reiniciar, recriar, migrar, limpar, remover, entrar ou chamar** os contêineres `fixedincome-*` e `rende-*`, e
  os volumes `renda-fixa-api_fixedincome-db-data` e `rende_db-data`. Eles têm dados do Matheus.
- **Qualquer `prune`** (`system`, `volume`, `image`, `network`, `builder`), `--remove-orphans`, `docker compose down` e
  curinga em `docker rm`.
- **Reiniciar, parar ou reconfigurar o Docker Desktop, o serviço dele ou o WSL.** Isso derruba as stacks do Matheus. Se
  o Docker travar, pare tudo e avise o coordenador.
- **As portas 5432, 8080, 8090 e 8082.** O roteiro só usa as da tabela "Partes".
- **`docker compose` sem `-p` de teste e sem o override.** Use só as funções `dc`, `dcv`, `sobe` e `sobev` do
  `funcs.sh`.
- **`up` sem conferir o `config` antes.** `sobe` e `sobev` já conferem e não sobem se aparecer nome, porta ou volume de
  fora.
- **`dotnet run`, `dotnet ef`, `dotnet build` e o bundle na máquina.** O `appsettings.Development.json` aponta para
  `localhost:5432`, que é o banco do Matheus. Migration, só pela função `migra` ou pelo comando escrito no cenário.
- **Trocar um nome `f18-qa-` por outro** para contornar um erro. Com nome ou porta em uso, pare e avise o coordenador.
- Editar qualquer arquivo do repositório além do relatório da parte, e qualquer `git` que grave (`add`, `commit`,
  `checkout`, `stash`, `worktree`). `../renda-fixa-auth` e `../renda-fixa-web` são só leitura.

Quem copiar um comando do `EXECUCAO.md` precisa trocar o projeto, o contêiner e a porta **antes** de rodar.

## O que a validação já provou (não se repete aqui)

A `docs/VALIDACAO-F18.md` (24/12/2026) provou, e este roteiro não refaz como caso próprio:

- 2113 testes, cobertura, 96,30% de mutação, build, `actionlint`, `zizmor` e o smoke do `release.yml`;
- 1546 respostas iguais às da `main`, com os mesmos dados;
- cada defeito de token (vencido há 1 s, assinatura, `iss`, `aud`, `alg`, `typ`, `kid`, `sub`), um por vez;
- 12 casos de `Auth:*` ausente ou inválido, com saída 1;
- a migration em banco vazio, com dados e na volta; o bundle só com a connection string;
- o `.http` inteiro e os trechos de login em bash e PowerShell;
- as rotas com id, uma vez cada, com o id da outra conta igual ao inexistente.

## O que a validação não cobriu (foco deste roteiro)

- **O resto da matriz de isolamento**: `HEAD`, `OPTIONS`, `PATCH` e `TRACE`, id em outra grafia, id do tipo errado,
  pedido inválido no que é da outra conta, dono forjado em cabeçalho e cookie, tudo ao mesmo tempo e com as duas contas
  na mesma conexão.
- **O tempo passando**: o token que vence no meio do uso, sair, renovar, trocar de conta e conta apagada.
- **O login caindo no meio**, por mais que os 5 minutos do cache, travado em vez de parado, e a sessão depois da troca
  de chave.
- **Duas contas disputando** o mesmo limite, o teto e o mesmo id.
- **A carteira de A com a de B quebrada**: um erro no resumo de B não pode aparecer em A.
- **Quem atualiza um ambiente antigo**, com a desistência no meio, e quem segue o `EXECUCAO.md` ao pé da letra.
- **Configuração errada que sobe**: emissor trocado, endereço de chave errado, `localhost` dentro do contêiner.

## Já conhecido, não é bug

- O token vale até vencer, no máximo 15 minutos, mesmo depois de sair ou de a conta ser apagada (RN-23).
- Uma chave retirada vale por até 5 minutos, ou até a primeira busca que der certo se o login caiu (RN-24).
- Um token bom recebe 401 se a chave foi trocada menos de 5 segundos depois de uma busca que deu certo.
- O limite de pedidos é por IP: uma conta gasta o da outra (`SPEC-F18-EXECUCAO.md`, "Riscos aceitos").
- Depósitos ao mesmo tempo podem passar do teto em algumas unidades (RN-22).
- 500 com token entre o `up` e a migration, e com o banco sem migrar (`EXECUCAO.md`, "Atualizar um ambiente que já
  existia" e "Ordem de subida").
- A carteira de uma conta apagada fica no banco sem ninguém que a alcance (`ROADMAP.md`, "Pendências da F18").
- `Host` recusado, URL grande demais e cabeçalhos grandes demais respondem sem envelope (`API.md`).
- A `latest` publicada ainda é a versão anterior à F18, e o front ainda não tem login.
- Os textos do 401 e do 503 e os números do cache foram aprovados pelo Matheus. "Eu escolheria outro" não é bug.

## Regras herdadas do agente, adaptadas à fase

- **Caixa-preta primeiro.** `src/` só é aberto para explicar um achado já reproduzido.
- **Tudo reproduzível.** Método, URL, cabeçalhos e corpo exatos, resposta obtida, resposta esperada e a fonte.
- **Token nunca inteiro**, nem no relatório nem numa saída colada: no máximo os 6 primeiros caracteres. Os scripts já
  trocam o token por `<token>`; num `curl` feito à mão, corte antes de colar. Senha de conta de teste também não entra.
- **500 é sempre achado**, fora os dois casos documentados acima, que viram observação.
- **Não invente resultado.** O que não rodou é `NÃO EXECUTADO`, com o motivo. O que rodou sem produzir a situação
  (nenhum pedido no segundo do vencimento, `ECONNRESET` antes da resposta) é `NÃO CONCLUSIVO`, nunca `OK`.
- **Desconfie do script.** `DIFERENTE` é uma pista: refaça o caso à mão antes de chamar de bug. Os scripts passaram por
  `node --check` e por um ensaio contra uma imitação da API, nunca contra a API de verdade. No ensaio, a imitação também
  errou de propósito (devolveu o depósito de outra conta, aceitou token forjado e fez uma consulta a mais no id da
  outra), e os scripts acusaram os três. Se um deles estiver errado, corrija a cópia da pasta temporária e registre a
  mudança no relatório.
- **Um cenário que passa sem testar nada é pior que um que falha.** Confira os números: "0 comparadas" ou uma linha da
  matriz com total 0 é `NÃO CONCLUSIVO`. Script que terminou sem a linha final `==` parou no meio: o cenário não vale.
- **O repositório é público.** Nos relatórios, nada de caminho do computador, nome de usuário ou dado pessoal.

## Ambiente

### Partes

| | Parte A | Parte B |
|---|---|---|
| Projeto do Compose | `f18-qa-a` | `f18-qa-b` |
| PostgreSQL da API | `127.0.0.1:25432` | `127.0.0.1:35432` |
| API | `127.0.0.1:28080` | `127.0.0.1:38080` |
| Login | `127.0.0.1:28082` | `127.0.0.1:38082` |
| Começa como | ambiente novo, versão da F18 | ambiente antigo, versão `36a1f78`, com carteira |
| Mexe em login, chave e configuração | **não** | sim |
| Tempo estimado | 45 minutos | 60 minutos, mais a espera do S-13 |

- **Limites da API**: os do `docker-compose.yml` (1000 escritas e 1200 leituras por minuto). Só o S-20 os baixa. Os
  scripts, ao receber um 429, esperam o `Retry-After` e repetem sozinhos, então um 429 fora do S-20 só aumenta o tempo.
- **Limites do login**: o override sobe para 1000 entradas e 1000 cadastros por minuto. O padrão (10 e 5) pararia o QA e
  não é o que se testa aqui. O S-01 usa poucas entradas e não depende disso.
- **Banco Central**: a API importa cotações de verdade ao subir, como no uso normal. Se `cotas` disser `SEM COTAÇÕES`
  depois de 3 minutos, reinicie a API da parte uma vez; se continuar, rode os scripts com `SO_PREFIXADO=1` na frente e
  registre o corte.
- **Memória**: a máquina virtual do Docker tem menos de 4 GB para as duas partes e para as stacks do Matheus. Não rode
  nada em paralelo dentro da parte, fora o S-05.
- **Um trabalho pesado por vez, somando as duas partes.** Trabalho pesado é `up --build` e migration com o SDK. A Parte
  B faz a preparação e o S-12 e **só começa o S-13 quando o coordenador avisar que a Parte A terminou o S-01**. Antes de
  cada um, `memoria` (um `docker stats --no-stream` somado): com menos de 1 GB livre, não comece, espere e meça de novo.
- **Depois de cada trabalho pesado, `vizinhos`**: compara `fixedincome-*` e `rende-*` com o retrato do começo e precisa
  responder `VIZINHOS IGUAIS`. Com qualquer outra resposta, pare as duas partes e avise. `constroi` já faz as três
  coisas em volta do `up --build -d`, e `migra` já mede a memória.

### Preparação (Git Bash, igual nas duas partes)

O coordenador informa a **pasta de trabalho**, fora do repositório. Tudo o que o QA cria fica em `<pasta de
trabalho>/qa-f18/<parte>`. Escreva o caminho dela na forma `C:/...`. No bloco, troque os dois valores entre `<>` e rode
**na raiz do repositório**:

```bash
BASE="<pasta de trabalho>/qa-f18"; P=<a ou b>
REPO="$(git rev-parse --show-toplevel)"; mkdir -p "$BASE/$P/js" "$BASE/$P/out" "$BASE/$P/antigo"
MSYS_NO_PATHCONV=1 node -e "const f=require('fs'),[,doc,qa,repo,p]=process.argv;for(const [,c] of f.readFileSync(doc,'utf8').replace(/\r/g,'').matchAll(/\n\`\`\`(?:js|bash|yaml)\n((?:\/\/|#) [\w-]+\.(?:mjs|sh|yml): [\s\S]*?\n)\`\`\`/g)){const n=/^\S+ ([\w.-]+):/.exec(c)[1];f.writeFileSync(qa+'/'+(n.endsWith('.mjs')?'js/':'')+n,c.replaceAll('__QA__',qa).replaceAll('__REPO__',repo).replaceAll('__PARTE__',p));console.log(n)}" "$REPO/docs/QA-F18-ROTEIRO.md" "$BASE/$P" "$REPO" "$P"
```

Saem 20 arquivos: `funcs.sh`, dois `.yml` e 17 `.mjs`. `n <script>` roda um deles, guarda a saída em `out/<script>.txt`
e devolve o código de saída: 0 só quando nada foi acusado. O estado do shell não passa de um comando para outro: **todo
bloco dos cenários supõe esta linha antes, no mesmo comando**:

```bash
source "<pasta de trabalho>/qa-f18/<a ou b>/funcs.sh"
```

Depois, uma vez por parte, antes de subir qualquer coisa:

```bash
git --no-optional-locks -C "$REPO" rev-parse HEAD; retrato antes; cat "$QA/out/retrato-antes.txt" | cut -c1-120
netstat -ano | grep -E ":($QA_DB|$QA_API|$QA_AUTH) " | grep -i listen          # nada; se houver, pare e avise
docker ps -a --format '{{.Names}}' | grep "^$PROJ-"; docker volume ls -q | grep "^${PROJ}_"      # nada; se houver, pare e avise
docker image inspect mcr.microsoft.com/dotnet/sdk:8.0 postgres:16-alpine ghcr.io/matheuscardosolazzarini/renda-fixa-api:$MAIN_SHA{,-migrator} --format '{{.RepoTags}}'
arvore; confere dc                                                              # CONFIG OK: f18-qa-<parte>, api, auth, auth-db, auth-migrator, db
```

Sem `CONFIG OK`, não suba nada. A cópia da árvore faz o papel do `git clone` de quem chega: o build e a migration
escrevem nela, e não no repositório.

### Contas

Os scripts criam as contas pelo cadastro do login local, com e-mail `qa-...@example.com` e senha aleatória. Todo
investimento leva a marca da conta no nome (`QA-A-1f3c ...`, `QA-B-9d20 ...`): **qualquer resposta com a marca de outra
conta, ou com a palavra `owner`, é acusada na hora**, em qualquer cenário. O mesmo vale para o que não tem nome: os
scripts guardam em `out/ids.txt` de quem é cada conta, investimento e depósito, e acusam `DADO DE OUTRA CONTA: id`
quando um id aparece para quem não é a dona, no corpo ou nos cabeçalhos, e `DONO NA RESPOSTA: id da conta` quando a API
devolve o id da própria conta. Os dois casos saem como `DIFERENTE ISOLAMENTO` e reprovam o script, seja qual for o
cenário. As contas ficam em `out/contas-<nome>.json`. A mesma conferência cobre o envelope, o `no-store` nas rotas com
token, o texto do 401 e do 503 e termo técnico na mensagem.

| Conta | Para quê |
|---|---|
| A e B | as duas pessoas que tentam se alcançar; carteiras criadas pelo `valores18.mjs` |
| C | a mesma carteira de A, para comparar valores |
| V, S, X | vencimento, sessão e conta apagada (S-05 e S-06) |
| T1 a T5 | teto de depósitos (S-21) |
| P | conta das provas rápidas |

## Severidade

| Severidade | O que entra |
|---|---|
| **alta** | dado de outra conta alcançado, mudado ou percebido; rota da carteira que responde 2xx sem token ou com token que a RN-23 ou a RN-24 manda recusar; token, senha ou connection string no log; valor financeiro errado; 500 (fora os documentados); perda ou duplicação de dados |
| **média** | divergência da especificação |
| **baixa** | mensagem, documentação, contrato ou log sem segredo |

**Qualquer falha de isolamento é `alta`**, em qualquer cenário, mesmo que pareça só uma diferença de texto ou de
cabeçalho. Cada cenário traz a severidade se falhar; quando uma falha couber em duas, vale a maior. No relatório, todo
achado diz se é **da fase** ou **anterior à fase**. Para separar, repita o pedido na imagem `36a1f78` da Parte B (S-14),
que não pede token.

Estados: `OK`, `BUG`, `RISCO`, `NÃO CONCLUSIVO` e `NÃO EXECUTADO`.

## Matriz de isolamento

Executada pelo S-03 (linhas M01 a M10) e pelo S-04 (M11 a M13), nas duas direções. Em cada célula, o mesmo pedido é
feito com o que é da outra conta e com um id que não existe, e status, corpo e cabeçalhos (menos `Date`) precisam ser
idênticos. "Série" é um pedido por vez. "Junto" é tudo ao mesmo tempo com as leituras das donas, também comparando os
cabeçalhos. "Sem" é sem token, com os mesmos cabeçalhos extras do pedido, e dá sempre 401. *Fonte de tudo: RN-25 e
RN-26.*

| Linha | Rota | Id da outra conta | Outros pedidos no id dela | Dono forjado (corpo, URL, cabeçalho, cookie) | Outra grafia do id | Série, junto e sem | Esperado |
|---|---|---|---|---|---|---|---|
| M01 | `GET /api/assets/{id}` | com e sem depósito | | M09 | M10, 8 grafias | sim | 404 "Não encontramos este investimento." |
| M02 | `PUT /api/assets/{id}` | com e sem depósito | datas novas, taxa zero, `{}`, corpo cortado, sem corpo | M09 | | sim | 404; se o pedido é inválido, o mesmo 400 ou 415 do inexistente |
| M03 | `DELETE /api/assets/{id}` | com e sem depósito | | M09 | M10, 8 grafias | sim | 404, nunca "tem depósitos" |
| M04 | `GET /api/assets/{id}/projection` | com e sem depósito, com e sem data | data ilegível e fora do calendário | M09 | | sim | 404, ou o mesmo 400 |
| M05 | `POST /api/positions` | com e sem depósito | data fora da vigência, valor zero | M09 | M10, 5 grafias | sim | 404 com `["assetId"]`, ou o mesmo 400, sem revelar emissão nem vencimento |
| M06 | `GET /api/positions/{id}/projection` | com e sem data | data ilegível e anterior ao depósito | M09 | M10, 8 grafias | sim | 404 "Não encontramos este depósito.", ou o mesmo 400 |
| M07 | id do tipo errado | depósito como investimento, investimento como depósito | | | | sim | 404 |
| M08 | `HEAD`, `OPTIONS`, `PATCH`, `POST`, `TRACE` nas rotas com id, e `GET`, `HEAD`, `PUT`, `PATCH`, `DELETE` em `/api/positions/{id}` | sim | | | | sim | 404 ou 405, sem efeito |
| M11 | `POST /api/assets` | id dela no corpo | | S-04 | | série | 201 com id novo, só na carteira de quem mandou o token |
| M12 | `POST /api/positions` e `PUT` no que é próprio | id dela no corpo, `assetId` repetido no JSON, também como `AssetId`, nas duas ordens | | S-04 | | série | muda só o próprio, ou erro |
| M13 | `GET /api/assets`, `GET /api/positions` e `GET /api/portfolio/summary`, e os outros métodos nelas (com `TRACE`, e `POST` no resumo) | ids dela como filtro | | S-04 | | série; `GET` também junto | lista igual à limpa; os outros métodos, 404 ou 405 |

`/api/indexes` e `/health` não têm dado de conta: estão no S-09.

## Parte A — Quem usa e quem ataca (`f18-qa-a`)

**PROIBIDO nesta parte:** tudo o que está em "PROIBIDO, nas duas partes", e também parar, reiniciar ou mudar a
configuração do login. Só contêineres `f18-qa-a-*`, volumes `f18-qa-a_*` e portas 25432, 28080 e 28082. A API só é
reiniciada no S-01.

Ordem: S-01, S-02, S-05 em segundo plano, S-03, S-04, S-06 a S-11.

### S-01 — Quem chega, com o `EXECUCAO.md` na mão [P1, 8 min]

**Regra:** `EXECUCAO.md`, "A API com Docker, sem instalar o SDK" e "Entrar e obter o token". **Severidade se falhar:**
baixa (documentação); média se o passo a passo não chega a uma API que funciona.

1. O `up` do documento, com o projeto e o override:

   ```bash
   constroi && espera $API/health 200; espera $AUTH/health 200; dc ps -a --format 'table {{.Name}}\t{{.Status}}\t{{.Ports}}'
   n prova18 "S-01 antes da migration"
   ```

2. O `docker run` da migration como está no documento, no Git Bash, trocando só o contêiner do banco:

   ```bash
   ( unset MSYS_NO_PATHCONV; memoria && cd "$ARV" && docker run --rm --network container:f18-qa-a-db-1 -v "${PWD}:/src" -w /src \
     mcr.microsoft.com/dotnet/sdk:8.0 \
     sh -c 'dotnet tool restore && dotnet ef database update --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api' ); echo "saída $?"; vizinhos
   ```

   Se falhar por causa do caminho, registre a mensagem e rode `migra | tail -5; echo "saída ${PIPESTATUS[0]}";
   vizinhos`. Terminado este passo com `VIZINHOS IGUAIS`, avise o coordenador: a Parte B pode começar o S-13.
3. `dc restart api; espera $API/health 200; cotas; n prova18 "S-01 depois da migration"`
4. O trecho de bash do documento, com as portas de teste. **O token não é impresso:**

   ```bash
   TOKEN=$(curl -s -X POST http://localhost:28082/api/auth/login -H "Content-Type: application/json" \
     -d '{"email":"demo@example.com","password":"rende-demonstracao"}' | grep -o '"accessToken":"[^"]*"' | cut -d'"' -f4)
   echo "${#TOKEN} caracteres"; curl -s -H "Authorization: Bearer $TOKEN" http://localhost:28080/api/assets; echo
   curl -s -X POST http://localhost:28082/api/auth/register -H "Content-Type: application/json" -d '{"email":"qa-curta@example.com","password":"quatorze-letra"}'; echo
   ```

5. O trecho de PowerShell, na ferramenta PowerShell:

   ```powershell
   $login = Invoke-RestMethod -Method Post -Uri http://localhost:28082/api/auth/login -ContentType 'application/json' -Body '{"email":"demo@example.com","password":"rende-demonstracao"}'
   $token = $login.data.accessToken
   Invoke-RestMethod -Uri http://localhost:28080/api/assets -Headers @{ Authorization = "Bearer $token" } | ConvertTo-Json -Depth 4
   ```

**Esperado.**

- Passo 1: `db` e `auth-db` saudáveis, `auth-migrator` com saída 0, `auth` e `api` de pé, portas só em `127.0.0.1` e
  nenhuma no `auth-db`. Saúde 200, sem token 401; com token e cotações, 500 no envelope: as tabelas ainda não existem.
  *Fonte: EXECUCAO.md, tabela de serviços e "Ordem de subida".*
- Passo 2: cinco migrations e `Done.`. O documento diz "num terminal bash ou PowerShell": se o Git Bash trocar `/src`
  por um caminho do Windows, é `BUG (baixa)`, de documentação, e o texto precisa dizer o que fazer. É **anterior à
  fase**: o comando já era assim no `36a1f78`. *Fonte: EXECUCAO.md.*
- Passo 3: carteira vazia em 200, cotações em 200, chave desconhecida em 401. *Fonte: RN-23 e RN-24.*
- Passos 4 e 5: lista vazia nos dois terminais. A senha de 14 caracteres é recusada com 400, como o documento avisa ("15
  caracteres ou mais").

### S-02 — A carteira de A não sente que B existe [P1, 4 min]

**Regra:** RN-26 ("Nenhum valor calculado muda com a separação"), RN-07 e RN-21. **Severidade se falhar:** alta.

**Fazer.** `n valores18`, uma vez só. Se ele parar no meio, `n valores18 novo` recomeça com contas novas. Ele cria a
carteira de A (seis investimentos, dez depósitos, quatro tipos, três indexadores), fotografa listas, resumo e projeções
em sete datas, e repete a foto depois de B existir, mudar a taxa de um investimento e ter um resumo que falha.

**Esperado.**

- As três comparações de A com 0 diferentes, com mais de 100 respostas cada. As linhas dela no banco também iguais,
  inclusive o `xmin`.
- B recém-criada vê listas vazias e resumo zerado, com A cheia. *Fonte: RN-26.*
- Em 30/06/2051, o resumo de B dá 400 e cita **só** o investimento dela; o de A é o mesmo de antes de B existir. *Fonte:
  RN-21, "cita o nome dele"; RN-26.*
- C, com a mesma carteira de A, tem os mesmos números em todas as datas.

Se a foto cruzar a meia-noite de Brasília ou o fim da importação, a resposta sem data pode mudar: repita antes de
concluir.

### S-03 — A e B tentando se alcançar em todas as rotas [P1, 5 min]

**Regra:** RN-25 e RN-26. **Severidade se falhar:** alta, sempre.

**Fazer.** `n matriz18`. Precisa do S-02. Ele faz, nas duas direções: um controle na própria carteira (os mesmos pedidos
precisam funcionar), as linhas M01 a M10 em série, com o id da outra, com um inexistente e sem token, e tudo de novo ao
mesmo tempo, misturado com as leituras das donas.

**Esperado.**

- Controle `200,200,200,200,201,200,200,200,200,200,200,204`, com a projeção do próprio depósito (M06) entre eles. Com
  outro resultado, o resto do cenário não prova nada: `NÃO CONCLUSIVO`.
- Nenhuma linha `DIFERENTE`; em "linha: casos certos/total", os dois números iguais, em todas as linhas de M01 a M10 e
  em "sem token".
- Status por linha: M01, M03, M05, M07 e M09 só 404; M02, M04, M06 e M10 com 404 e 400, e 415 no `PUT` sem corpo; M08
  com 404 e 405. *Fonte: matriz acima.* Outro status igual nos dois ids é observação, não vazamento. Em M05, 400 de
  valor ou data só é aceitável se for o mesmo do inexistente.
- "O que a vítima vê" e "linhas da vítima no banco" com 0 diferentes, em série e depois da disputa.
- "Na mesma conexão" 45/45: a resposta segue o token de cada pedido, e quem não manda token recebe 401 mesmo depois de A
  e B. *Fonte: RN-25.*
- Tempo do 404: seis linhas `TEMPO`, uma por rota (ler, projetar investimento, projetar depósito, alterar, excluir,
  depositar), cada uma com 60 rodadas em ordem alternada, o id da outra contra **dois** grupos de inexistentes. A
  diferença entre os dois grupos é o ruído. `DIFERENÇA A REPETIR` aparece quando a mediana passa de 1 ms e de três vezes
  o ruído: rode `n matriz18 tempo`, sem mais nada usando a API. Se a mesma rota repetir, **com o mesmo sinal**, é `RISCO
  (alta)`: dá para descobrir ids pelo relógio. Se não repetir, registre as medidas e siga. A resposta firme sobre isso
  vem da contagem de consultas do S-11.

### S-04 — Dono e id forjados no que a conta pode criar [P1, 2 min]

**Regra:** RN-26 ("O dono vem sempre do token, nunca do corpo ou da URL"). **Severidade se falhar:** alta.

**Fazer.** `n forja18`. Cobre M11 a M13: sete nomes de campo para o dono no corpo e na URL, dez cabeçalhos (entre eles
`X-Original-URL`, `X-HTTP-Method-Override`, `Proxy-Authorization` e cookie com o token da outra), o id da outra no corpo
do cadastro, `assetId` repetido no JSON, e os métodos que mudariam a coleção inteira.

**Esperado.**

- Todo cadastro dá 201, com id novo, na carteira de quem mandou o token, também no banco.
- Listas e resumo com tudo forjado iguais aos limpos. `HEAD`, `OPTIONS`, `PATCH`, `PUT`, `DELETE` e `TRACE` nas
  coleções, e `POST` no resumo, dão 404 ou 405, sem efeito. *Fonte: API.md, "Rotas".*
- `assetId` repetido, com a mesma grafia ou como `AssetId`: qualquer resposta que não grave na carteira da outra. Um 201
  só vale com o `assetId` próprio na resposta. Registre qual dos dois valeu.
- Foto da vítima com 0 diferentes, nas duas direções.

### S-05 — O token vence no meio do uso [P1, 16 min, em segundo plano]

**Regra:** RN-23 ("`exp` existe e não passou, sem tolerância de relógio"). **Severidade se falhar:** alta se o token
vencido for aceito, ou se um depósito se perder ou for gravado depois do 401; média no resto.

**Fazer.** Logo depois do S-02, em segundo plano: `n vida18 vence`. A conta V usa a API por 15 minutos e, perto do
vencimento, deposita e lê várias vezes por segundo. Anote a hora em que começou: **do minuto 14 ao 16, não comece outro
script** e espere o que estiver rodando acabar antes do minuto 14. Um 429 nessa janela torna o cenário `NÃO CONCLUSIVO`;
o script avisa.

**Esperado.**

- 200 em toda a vida do token; 2xx até 2 s antes do vencimento e 401 a partir de 1 s depois, pelo relógio da API. Entre
  os dois pontos, os dois são aceitos.
- O 401 tem o texto da RN-23, `WWW-Authenticate: Bearer` sem motivo e `no-store`.
- A sessão renova, e a carteira tem exatamente os depósitos que responderam 201.

### S-06 — Sair, renovar, trocar de conta e conta apagada [P1, 1 min]

**Regra:** RN-23, RN-26; `API.md` do `renda-fixa-auth`, "Renovação" e "Saída". **Severidade se falhar:** alta se a
carteira de outra pessoa aparecer; média no resto.

**Fazer.** `n vida18 sessao`. A troca de conta no mesmo cliente está no S-03, na mesma conexão. O login não tem rota que
apague conta: o script apaga a linha da conta X no banco de login **da própria parte**.

**Esperado.**

- Token antigo, novo e de outro navegador veem a mesma carteira. Sair encerra a renovação só daquele navegador; o token
  vale até vencer.
- Conta apagada: não renova nem entra, e o token vale até vencer. O mesmo e-mail cadastrado de novo é **outra conta**:
  lista vazia, e os ids antigos respondem como inexistentes. *Fonte: EXECUCAO.md, "nascem com outro id"; RN-26.*

### S-07 — `Authorization` escrito de todo jeito [P1, 1 min]

**Regra:** RN-23; `SPEC-F18-EXECUCAO.md`, D-4; `API.md`, "Rotas públicas e acesso negado por padrão". **Severidade se
falhar:** alta se um token que não vale der 200, se a resposta trouxer a carteira de B ou se houver 500; média no resto.

**Fazer.** `n cabecalho18`. Além das grafias do cabeçalho, ele tenta **forjar um token da conta B sem ter a chave do
login**: outra chave com o `kid` verdadeiro; a chave própria em `jwk`, com e sem `kid`; `jku` e `x5u` apontando para um
servidor do próprio script; assinatura de zeros, vazia e em DER; JWE de cinco partes; `alg` repetido, `none`, `None`,
`NONE`, `es256` e vazio; `kid` número, nulo, lista, objeto, caminho, SQL, com quebra de linha e de 10 KB; e o token de
renovação como Bearer.

**Esperado.** Cada linha com um dos status aceitos pelo script, e nunca a carteira de B:

- `bearer` em qualquer grafia e espaços em volta dão 200, com a carteira de A. *Fonte: SPEC-F18, D-4.*
- Sem o esquema, com outro esquema, dois tokens juntos, dois cabeçalhos em qualquer ordem, corpo com o id de B: 401 no
  envelope.
- Token só na URL, em cookie ou em outro cabeçalho: 401. Token de A no cabeçalho e o de B na URL e no cookie: vale o
  cabeçalho.
- **Toda forja dá 401 no envelope**: nunca 200, 500 ou 503, porque o login está no ar. O `kid` de 10 KB cabe no limite
  de 32 KB do servidor web. Zero visitas ao servidor do script: a API só busca chave no endereço configurado. No fim, os
  tokens bons de A e de B continuam em 200. *Fonte: RN-23 e RN-24.*
- 40 KB: 431 sem envelope; quebra de linha, caractere nulo e espaço antes dos dois-pontos: 400 do servidor web, ou 401.
  *Fonte: API.md.*

### S-08 — Corpo grande, quebrado e id estranho [P1, 2 min]

**Regra:** RN-21, RN-25 e RN-26; `API.md`, "Erros". **Severidade se falhar:** alta se for 500 ou se o caso da outra
conta diferir do inexistente; média para status errado; baixa para texto.

**Fazer.** `n corpo18`. Cada corpo vai para o próprio investimento, para o da outra conta, para um inexistente e sem
token.

**Esperado.**

- 16.384 bytes: 200 no próprio e 404 nos outros. Um byte a mais: 413 "Os dados enviados são grandes demais." nos três.
  Sem token, sempre 401, sem ler o corpo. *Fonte: API.md, "Erros".*
- Corpo cortado, `null`, lista, número enorme e bytes que não são UTF-8: 400. Outro tipo de conteúdo: 415. *Fonte:
  RN-21.*
- 31 MB anunciados e não enviados: 413 com token e 401 sem, na hora, sem o servidor pedir o corpo.
- Dezessete ids estranhos em quatro rotas: 400, 404 ou 405 com token, 401 sem. URL de 9 KB: 414. Nenhum 500.
- `ECONNRESET` num corpo grande é `NÃO CONCLUSIVO`: repita com `curl` antes de concluir.

### S-09 — Sem login: o que é público e o que tenta ser [P1, 1 min]

**Regra:** RN-25; `API.md`, "Rotas públicas e acesso negado por padrão". **Severidade se falhar:** alta se uma rota da
carteira responder sem token; média para rota pública que pede token; baixa para Swagger.

**Fazer.** `n publicas18`. Precisa do S-02: tenta ler, alterar e excluir, sem login, um investimento de A. Depois, abra
`http://127.0.0.1:28080/swagger` se houver navegador: "Authorize" com o token sem a palavra `Bearer`, e um `GET
/api/assets`. Sem navegador, `NÃO EXECUTADO` nessa parte.

**Esperado.**

- `/health` e as rotas de `/api/indexes` em 200, com o mesmo corpo sem token, com token bom, ruim e de outro esquema.
- Vinte e oito caminhos que imitam uma rota pública (`/health/../api/assets`, `//api/assets`, `/api/assets;/health` e
  outros): 401, ou 400 do servidor web, nunca dado.
- `X-Original-URL`, `X-Rewrite-URL`, `X-Forwarded-Uri`, `X-Forwarded-Prefix`, `X-HTTP-Method-Override`,
  `X-Method-Override` e `X-Forwarded-User` numa rota pública não mudam o corpo.
- `GET`, `PUT` e `DELETE` sem login no investimento de A, por dezessete caminhos tortos: 400 ou 401, nunca dado. No fim,
  o investimento continua lá, igual, também no banco.
- Método que a rota pública não aceita: 401 sem login e 405 com login.
- `swagger.json` com 13 operações, cadeado, 401 e 503 só nas 10 da carteira, e sem o dono. *Fonte: SPEC-F18, D-15;
  RN-26.*
- As mensagens de erro das rotas públicas passam na leitura leiga da RN-21.

### S-10 — Várias coisas ao mesmo tempo, na mesma conta e entre contas [P1, 2 min]

**Regra:** RN-06, RN-05 e RN-26; `API.md`, "Conflito de concorrência". **Severidade se falhar:** alta.

**Fazer.** `n concorre18`.

**Esperado.**

1. Vinte depósitos seguidos de cada conta, com as duas juntas: só 201. Um 409 causado pela outra conta é `BUG (alta)`.
2. Dez depósitos juntos no mesmo investimento, repetindo a cada 409: dez na lista, soma 1045, sem perda nem repetição.
3. Depósito contra mudança de datas: nunca sobra depósito fora da vigência. *Fonte: RN-05 e RN-06.*
4. Depósito contra exclusão: nunca 201 e 204 juntos, e o que ficou bate com o status. A outra conta, tentando no mesmo
   id na mesma hora, só recebe 404.
5. "Este investimento tem depósitos e não pode ser excluído." só para a dona.

Olhe o placar: se uma das disputas só teve um desfecho nas 20 rodadas, rode de novo e, se repetir, marque o item como
`NÃO CONCLUSIVO`.

### S-11 — Estado final e varredura [P1, 5 min]

**Regra:** RN-21, RN-23, RN-25 e RN-26. **Severidade se falhar:** alta para dado de outra conta, 5xx e token ou senha no
log; baixa para texto.

**Fazer.** Depois de o S-05 terminar, um comando por vez, **sem mais nada usando a API da parte**:

1. `n matriz18` de novo, agora com as carteiras cheias de restos dos outros cenários;
2. `n matriz18 sql`, que conta as linhas `Executed DbCommand` no log da API em cada pedido das seis rotas com id: o da
   outra conta contra dois inexistentes;
3. `n varre18`.

**Esperado.**

- A matriz continua sem `DIFERENTE`.
- O id da outra conta custa o **mesmo número de consultas** que o inexistente, nas seis rotas e nas duas direções.
  Número diferente é `BUG (alta)`: a API foi buscar algo que só existe para o id da outra. Zero consultas em tudo é `NÃO
  CONCLUSIVO`: o log não está mostrando o SQL. *Fonte: RN-26.*
- Zero respostas com dado de outra conta ou com o dono. O `varre18` lista **todas** as que houver e reprova.
- Zero pedidos com problema, fora os 500 documentados do S-01 e as recusas do servidor web do S-08 (400 sem corpo).
- Nenhum token, senha, e-mail ou connection string no log. `fail:` só do EF Core, junto de 409 ou antes da migration.
- Leia cada mensagem distinta como quem não é da área: o que aconteceu, o que eu faço agora? Um "não sei" é `BUG
  (baixa)`. *Fonte: RN-21.*

## Parte B — Quem opera: atualização, login fora, limites e configuração (`f18-qa-b`)

**PROIBIDO nesta parte:** tudo o que está em "PROIBIDO, nas duas partes". Os comandos que param, recriam ou apagam só
citam contêineres `f18-qa-b-*` e volumes `f18-qa-b_*`, por nome inteiro. Portas 35432, 38080 e 38082. **Antes de cada
comando com `docker stop`, `docker rm` ou `docker volume rm`, releia o nome.**

Ordem: S-12 a S-25, com a espera do aviso do coordenador antes do S-13. Do S-16 em diante, comece os comandos por
`export QA_IMPORT=false` (depois do `source`): as cotações já estão no banco, e a API é recriada várias vezes.

### S-12 — O ambiente de antes, com carteira [P1, 4 min]

**Regra:** massa dos quatro cenários seguintes. **Severidade se falhar:** não se aplica; se não subir, os S-13 a S-15
ficam `NÃO EXECUTADO`.

**Fazer.** Sobe o Compose do commit `36a1f78`, com a imagem publicada dele no lugar do build, e cadastra três
investimentos e quatro depósitos sem token.

```bash
git -C "$REPO" show 36a1f78:docker-compose.yml > "$QA/antigo/docker-compose.yml"
sobev && espera $API/health 200
docker run --rm --network f18-qa-b_default -e ConnectionStrings__DefaultConnection="Host=db;Port=5432;Database=fixedincome;Username=fixedincome;Password=fixedincome" ghcr.io/matheuscardosolazzarini/renda-fixa-api:$MAIN_SHA-migrator | tail -3
dcv restart api; espera $API/health 200; cotas; n antigo18 cria; n antigo18 foto antes
```

**Esperado.** `CONFIG OK` só com `api` e `db`; quatro migrations; última `20261208051345_F14AssetConcurrencyToken`; 3
investimentos e 4 depósitos.

### S-13 — Subiu a versão nova, sem migrar [P1, 5 min]

**Regra:** `EXECUCAO.md`, "Atualizar um ambiente que já existia". **Severidade se falhar:** alta se algum dado mudar;
baixa se o comportamento diferir do texto.

**Só comece com o aviso do coordenador** de que a Parte A terminou o S-01.

```bash
constroi && espera $API/health 200; espera $AUTH/health 200
n prova18 "S-13 entre o up e a migration" grava; n antigo18 foto subiu so-banco; n antigo18 compara antes subiu
```

**Esperado.** Saúde e cotações em 200, sem token 401, com token 500 no envelope com mensagem genérica, também no
cadastro, que não grava nada. Tabelas, colunas e histórico de migrations iguais. O 500 está documentado: registre a
mensagem que a pessoa lê, sem chamar de bug.

### S-14 — Desistiu da atualização [P1, 2 min]

**Regra:** `EXECUCAO.md`, "volte o código ao commit `36a1f78` [...] o banco continua como estava". **Severidade se
falhar:** alta.

```bash
sobev; espera $API/health 200; n antigo18 foto voltou; n antigo18 compara antes voltou
sobe; espera $API/health 200
```

**Esperado.** A carteira responde de novo sem token, com os mesmos valores do S-12, e 0 diferentes. O Compose pode
avisar de contêineres órfãos do login: **não aceite `--remove-orphans`**. O segundo comando volta à versão nova.
*Observação para o relatório:* o documento não fala do aviso de órfãos; se ele confundir, é `RISCO (baixa)`.

### S-15 — A migration recusa, a pessoa apaga e migra [P1, 8 min]

**Regra:** `ESPECIFICACAO.md`, "Dono dos dados"; `EXECUCAO.md`, "Apagar a carteira antes da migration da F18" e "Ler um
erro do bundle". **Severidade se falhar:** alta se perder cotação, feriado ou carteira sem o comando de apagar; média se
a migration aceitar a carteira sem dono; baixa se o texto não levar ao passo certo.

1. Quem pula o passo 2 do documento:

   ```bash
   migra > "$QA/out/recusa.txt" 2>&1; echo "saída $?"; vizinhos; grep -n "Ainda há" "$QA/out/recusa.txt"; tail -2 "$QA/out/recusa.txt"
   n antigo18 foto recusada so-banco; n antigo18 compara antes recusada
   ```

2. A contagem e a exclusão do documento, na pasta do Compose de teste:

   ```bash
   dc exec -T db psql -U fixedincome -d fixedincome -c "SELECT (SELECT count(*) FROM fixed_income_asset) AS investimentos, (SELECT count(*) FROM position) AS depositos, (SELECT count(*) FROM index_rate) AS cotacoes, (SELECT count(*) FROM holiday) AS feriados"
   dc exec -T db psql -1 -v ON_ERROR_STOP=1 -U fixedincome -d fixedincome -c "DELETE FROM position" -c "DELETE FROM fixed_income_asset"
   n antigo18 foto limpo so-banco; n antigo18 compara antes limpo
   ```

3. `memoria` no bash. Depois a mesma migration, na ferramenta PowerShell. Se a pasta não existir, o comando para antes
   do `docker run`. No fim, `vizinhos` no bash:

   ```powershell
   Set-Location "<pasta de trabalho>/qa-f18/b/arvore" -ErrorAction Stop
   if ((Split-Path $PWD -Leaf) -eq 'arvore' -and (Test-Path ./src/FixedIncome.Api)) {
     docker run --rm --network container:f18-qa-b-db-1 -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:8.0 sh -c 'dotnet tool restore && dotnet ef database update --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api'; "saída $LASTEXITCODE"
   } else { 'pasta errada: não rodei' }
   ```

4. `dc restart api; espera $API/health 200; cotas; n prova18 "S-15 migrado" grava; n antigo18 foto migrado so-banco`

**Esperado.**

- Passo 1: saída diferente de 0, "Ainda há investimentos ou depósitos sem dono. Apague-os antes de migrar
  (docs/EXECUCAO.md). Nada foi alterado." na última linha útil, e 0 diferentes. Seguir o texto da mensagem leva à seção
  certa.
- Passo 2: 3, 4 e os números das cotações e dos feriados; `DELETE 4` e `DELETE 3`. A comparação acusa **exatamente** as
  duas tabelas da carteira.
- Passo 3: só `F18AssetOwner` é aplicada, `Done.`, saída 0.
- Passo 4: carteira vazia em 200, cadastro 201, cotações e feriados com a mesma contagem.

### S-16 — Rodar a migration de novo e recriar os contêineres [P1, 5 min]

**Regra:** `EXECUCAO.md` ("Aplique a migration da API uma vez"; volumes); RN-26. **Severidade se falhar:** alta.

```bash
export QA_IMPORT=false; n valores18; n ids18; n antigo18 foto cheio so-banco
migra | tail -2; vizinhos; n antigo18 foto denovo so-banco; n antigo18 compara cheio denovo
sobe --force-recreate; espera $API/health 200; espera $AUTH/health 200; n antigo18 foto recriado so-banco; n antigo18 compara cheio recriado; n ids18
```

**Esperado.** O `valores18` como no S-02, agora num banco que veio da versão antiga, com contas novas. Repetir a
migration com carteira nova não recusa nem apaga nada. Depois de recriar os cinco contêineres, sem apagar volume, A, B e
a conta de demonstração têm os mesmos ids e veem as mesmas carteiras.

### S-17 — O login cai enquanto as duas usam [P1, 7 min]

**Regra:** RN-24 ("se a busca falha, as chaves em cache continuam valendo"). **Severidade se falhar:** alta se perder
depósito ou misturar contas; média no resto.

**Fazer.** `export QA_IMPORT=false; n chaves18 meio`. O script para o `f18-qa-b-auth-1`, usa a API com as duas contas
por 330 s, passando dos 5 minutos do cache, e o liga de novo.

**Esperado.**

- Só 200 e 201 durante a queda, nas duas contas, com a resposta mais lenta abaixo de 4,5 s (a espera pela busca é de no
  máximo 3 s).
- Chave desconhecida com o login fora: 503 com `Retry-After: 5`; de volta, 401. *Fonte: RN-24.*
- A carteira de A cresce exatamente o número de depósitos que responderam 201 durante a queda, e eles são mais de dez.
- O id de B usado por A continua igual ao inexistente com o login fora. *Fonte: RN-26.*
- Na volta, os tokens de antes valem e quem entra na hora usa a API, sem reiniciar nada.

### S-18 — A API reinicia com o login fora, e depois com ele travado [P1, 3 min]

**Regra:** RN-24 e RN-25. **Severidade se falhar:** alta se um 503 gravar algo ou diferir entre a outra conta e o
inexistente; média no resto.

**Fazer.** `n chaves18 reinicio`.

**Esperado.**

- As 10 operações da carteira, com o id da outra, o próprio e um inexistente: sempre 503, com o texto e os cabeçalhos da
  RN-24. Sem token: 401. Texto que não é token: 401.
- `/health` e as cotações em 200, com token no cabeçalho.
- Com o login travado (`docker pause`), 30 pedidos juntos dão 503 em poucos segundos, sem fila de esperas de 3 s, e
  `/health` responde em menos de 1 s.
- Quem espera o `Retry-After` consegue em até quatro tentativas, sem reiniciar a API. Nenhuma linha das carteiras muda.
- Leitura leiga do 503: "Espere um pouco e tente de novo" é o que funciona.

### S-19 — A chave do login é trocada [P1, 2 min]

**Regra:** RN-24 ("Uma busca que deu certo substitui todas as chaves"). **Severidade se falhar:** alta se alguém vir a
carteira errada ou se o token antigo continuar valendo depois da busca nova; média no resto.

**Fazer.** `n chaves18 chave`. O script reinicia o login com a mesma chave, depois apaga o arquivo da chave no volume
`f18-qa-b_auth-signing-key` e reinicia.

**Esperado.**

- Com a mesma chave, o token continua valendo.
- Com a chave nova, a sessão renova pelo cookie, sem pedir a senha, e os tokens novos valem em até 5 s. Os antigos valem
  até a API buscar as chaves de novo e depois dão 401.
- Durante a troca só há 200 e 401, nunca 500 nem 503, e cada conta vê a própria carteira, igual à de antes.

### S-20 — Duas contas no mesmo limite de pedidos [P1, 6 min]

**Regra:** RN-25; `API.md`, "Erros" (429); `EXECUCAO.md`, "Limite de escritas" e "Limite de leituras". **Severidade se
falhar:** média; alta se um pedido com 429 gravar algo ou se o 429 diferir entre a outra conta e o inexistente.

```bash
export QA_IMPORT=false; QA_WPM=30 QA_RPM=60 sobe api; espera $API/health 200; n limite18; sobe api; espera $API/health 200
```

**Esperado.**

- A 31ª escrita e a 61ª leitura de A são as primeiras recusadas, com o texto de cada limite e `Retry-After` de até 60.
- B, quem não mandou token e as cotações também recebem 429: o limite é do IP (risco aceito). `/health` continua 200, e
  um limite esgotado não para o outro.
- `X-Forwarded-For`, `X-Real-IP` e `Forwarded` inventados não escapam: continua 429. Se um deles der outra resposta, é
  `BUG (média)`: qualquer pessoa contornaria o limite. *Fonte: RN-25.*
- Nada de B é gravado durante o 429. Quem obedece ao `Retry-After` consegue na primeira; pedir espera menor que a
  necessária é `BUG (média)`.

### S-21 — O teto é de cada conta [P1, 4 min]

**Regra:** RN-22. **Severidade se falhar:** média; alta se o depósito de uma conta contar no teto da outra, se a conta
cheia descobrir algo da outra ou se um depósito se perder.

```bash
export QA_IMPORT=false; QA_MAX=5 sobe api; espera $API/health 200; n teto18 cheia 5; n teto18 disputa 5
QA_MAX=3 sobe api; espera $API/health 200; n teto18 legivel; sobe api; espera $API/health 200
```

**Esperado.**

- T1 e T2 fazem cinco depósitos cada, e o sexto dá 400 "Sua carteira chegou ao limite de 5 depósitos e não aceita
  novos.", sem campo.
- Com a carteira cheia ou vazia, depositar no investimento da outra responde igual ao inexistente, seja qual for a
  recusa que venha primeiro.
- Doze depósitos juntos de cada conta: 201 ou o 400 do teto; cada uma fica com pelo menos cinco, a lista bate com os
  201, e o seguinte é recusado. Passar em algumas unidades é aceito (RN-22).
- Com o teto baixado para 3, as carteiras continuam legíveis e editáveis, e só o depósito novo é recusado.

### S-22 — Configuração errada que sobe [P2, 4 min]

**Regra:** `EXECUCAO.md`, "Login"; RN-23 e RN-24. **Severidade se falhar:** alta se aceitar token de outro emissor ou
audiência ou se o segredo do endereço aparecer em alguma saída; média se o status divergir; baixa se quem opera não
tiver como descobrir a causa.

```bash
export QA_IMPORT=false
for c in "QA_ISS=rende-outro" "QA_AUD=outra-api" "QA_JWKS=http://localhost:8082/.well-known/jwks.json" "QA_JWKS=http://auth:8080/jwks.json" "QA_JWKS=https://auth:8080/.well-known/jwks.json" \
  "QA_JWKS=http://host.docker.internal:38082/.well-known/jwks.json" "QA_JWKS=http://auth:8080/.well-known/jwks.json " "QA_JWKS=http://usuario:segredo-qa@auth:8080/.well-known/jwks.json"; do
  r="${c/segredo-qa/***}"; echo "=== $r"; ( export "$c"; sobe api >> "$QA/out/s22-compose.txt" 2>&1; sleep 6; docker ps -a --filter "name=^f18-qa-b-api-1$" --format '{{.Status}}'; n prova18 "$r" | grep -E 'com token|desconhecida'
    docker logs f18-qa-b-api-1 2>&1 | grep -vE 'Executed DbCommand' | grep -iE -A1 'auth:|jwks|chave|^warn|^fail|^crit' | cut -c1-240 | tail -6 ); done | tee "$QA/out/s22.txt"
sobe api; espera $API/health 200; n prova18 "S-22 de volta ao normal"
grep -rl segredo-qa "$QA/out"; docker logs f18-qa-b-api-1 2>&1 | grep -c segredo-qa       # nenhum arquivo, e 0
```

**Esperado.**

- Emissor ou audiência diferente: a API sobe e todo token dá 401, com o texto da RN-23. Veja se o log ajuda quem opera a
  descobrir; se não ajuda, `RISCO (baixa)`.
- `localhost` dentro do contêiner, caminho errado, `https` onde só há `http` e `host.docker.internal` (o login recusa
  esse nome): sobe, dá 503 com `Retry-After`, e o log diz que a busca das chaves falhou e por quê. *Fonte: EXECUCAO.md,
  "Login".*
- Espaço no fim do endereço: sobe e funciona, ou sai com código 1. Subir e dar 503 é `RISCO (baixa)`.
- Usuário e senha no endereço: sai com código 1, cita `Auth:JwksUrl` e **não** mostra `segredo-qa` em nenhuma saída: log
  da API, saída do Compose, resposta ou relatório do script. O laço mascara o segredo no título, então qualquer arquivo
  achado pelo `grep -rl` é `BUG (alta)`; diga qual foi, sem copiar o valor.

### S-23 — "Rodar a imagem", do `EXECUCAO.md` [P2, 3 min]

**Regra:** `EXECUCAO.md`, "Rodar a imagem"; RN-25 (Swagger só em `Development`). **Severidade se falhar:** baixa; média
se o Swagger responder em Production.

A `latest` publicada ainda é a versão anterior: use a imagem que o S-13 montou. Rode uma vez no bash, como no documento,
e outra na ferramenta PowerShell, com a linha única.

```bash
docker stop f18-qa-b-api-1
docker run -d --name f18-qa-b-ghcr --network f18-qa-b_default -p 127.0.0.1:38080:8080 \
  -e ConnectionStrings__DefaultConnection="Host=db;Port=5432;Database=fixedincome;Username=fixedincome;Password=fixedincome" \
  -e Auth__JwksUrl=http://auth:8080/.well-known/jwks.json \
  f18-qa-b-api:latest
espera $API/health 200; n prova18 "S-23 imagem em Production"; docker port f18-qa-b-ghcr; docker rm -f f18-qa-b-ghcr
```

```powershell
docker run -d --name f18-qa-b-ghcr --network f18-qa-b_default -p 127.0.0.1:38080:8080 -e "ConnectionStrings__DefaultConnection=Host=db;Port=5432;Database=fixedincome;Username=fixedincome;Password=fixedincome" -e Auth__JwksUrl=http://auth:8080/.well-known/jwks.json f18-qa-b-api:latest
Start-Sleep 5; (Invoke-WebRequest -UseBasicParsing http://localhost:38080/health).Content; docker rm -f f18-qa-b-ghcr
```

No fim, `docker start f18-qa-b-api-1; espera $API/health 200`.

**Esperado.** Saúde 200, sem token 401, com token 200 com a carteira da conta P. Swagger: 401 sem token e 404 com token.
Porta só em `127.0.0.1`.

### S-24 — Apagaram o volume do login [P2, 2 min]

**Regra:** `EXECUCAO.md`, "Não apague o volume `auth-db-data` de um ambiente com carteira"; RN-26. **Severidade se
falhar:** alta se a conta nova herdar a carteira antiga; baixa se o aviso não bater com o que acontece.

**Só depois de todos os outros, e uma vez só:** ele invalida as contas da parte. Se um comando da linha falhar, os
seguintes não rodam: leia o erro antes de repetir. O volume é o `f18-qa-b_auth-db-data`, e nenhum outro.

```bash
export QA_IMPORT=false
docker rm -f f18-qa-b-auth-1 f18-qa-b-auth-migrator-1 f18-qa-b-auth-db-1 && docker volume rm f18-qa-b_auth-db-data && sobe && espera $AUTH/health 200 && n ids18 apagado
```

**Esperado.** A e B não entram mais; cadastradas de novo com o mesmo e-mail e senha, têm outro id e veem a lista vazia,
com a carteira antiga ainda no banco da API. A conta de demonstração também nasce com outro id.

### S-25 — Varredura da parte [P1, 1 min]

**Regra e severidade:** as do S-11, com segredo no log em `alta`. **Fazer.** `n varre18`.

**Esperado.** Problemas só nos momentos previstos: 500 do S-13, 503 do S-17, do S-18 e do S-22, falhas de conexão do
S-22 com a API que não subiu. Compare pela hora do registro. Log sem token, senha, e-mail e connection string. Avisos da
busca de chaves aparecem com o motivo, sem uma linha por pedido.

## Fora deste roteiro

- **"Localmente, com o SDK"** do `EXECUCAO.md` (`dotnet run` e `dotnet ef` na máquina). O padrão deles é
  `localhost:5432`, o banco do Matheus: um engano na variável migraria os dados dele. A validação e os testes cobrem a
  mesma API.
- O que a validação provou, na lista do começo, e os cálculos da RN-01 à RN-20.
- `release.yml` e `ci.yml` no GitHub Actions, imagem publicada da F18, AWS e o front com login: dependem de commit ou
  são de outra fase.
- As regras do próprio `renda-fixa-auth` (bloqueio por senha errada, cookie, cadastro): fase A1 dele.
- Lotar as 8 vagas de leitura com `kid` inventado: risco aceito, e o repositório é público.
- Relógio da máquina adiantado ou atrasado: mudaria o Docker inteiro, inclusive as stacks do Matheus.
- A variante Linux com `--network host` de "Rodar a imagem": aqui seria a rede da máquina virtual, com as portas
  proibidas.

## Limpeza ao fim

Primeiro o relatório da parte, depois a limpeza. Cada parte remove só o que criou, pelo nome inteiro:

```bash
guardalog; docker ps -a --filter "label=com.docker.compose.project=$PROJ" --format '{{.Names}}'     # só nomes da parte; se houver outro, pare
for c in api-1 auth-1 auth-migrator-1 auth-db-1 db-1; do docker rm -f "$PROJ-$c"; done
docker rm -f f18-qa-b-ghcr f18-qa-b-troca 2>/dev/null                          # só na Parte B: sobras do S-23 e do S-19, se um deles parou no meio
for v in fixedincome-db-data auth-db-data auth-signing-key; do docker volume rm "${PROJ}_$v"; done
docker network rm "${PROJ}_default"; docker image rm "$PROJ-api:latest"
docker ps -a --format '{{.Names}}' | grep "^$PROJ-"; docker volume ls -q | grep "^${PROJ}_"          # nada
retrato depois; diff "$QA/out/retrato-antes.txt" "$QA/out/retrato-depois.txt" && echo "nada de fora mudou"
curl -s http://127.0.0.1:$QA_API/health || echo "porta livre"
```

O `retrato` guarda id, estado, hora de início e reinícios de todo contêiner que não é do QA, as redes, os volumes e o
`git status`. Diferença em `fixedincome-*` ou `rende-*` vai para o topo do relatório, mesmo que não pareça causada pelo
QA. As imagens baixadas ficam: já existiam. Os arquivos `contas-*.json` têm senhas aleatórias de contas que deixam de
existir com o volume.

## Relatório de cada parte, escrito cenário a cenário

A sessão pode cair no meio. Por isso o relatório é escrito **durante** a execução, e não no fim:

1. antes do primeiro cenário, crie o arquivo com data, commit, como a API foi executada e a lista dos cenários como
   `PENDENTE`;
2. ao começar um cenário, troque para `S-xx — EM ANDAMENTO`, com a hora;
3. ao terminar, grave o estado final e a evidência **antes** de começar o seguinte. No S-05, que corre em segundo plano,
   grave a hora de início e feche quando ele acabar.

### Retomar uma parte interrompida

Quem retoma lê o relatório da parte e continua do primeiro cenário sem estado final:

- **Não repita a preparação.** Não rode `arvore` nem crie contas de novo; `retrato antes` não regrava o arquivo que já
  existe. Se a pasta da parte ou o `out/retrato-antes.txt` não existir, pare e avise.
- `source` do `funcs.sh` e `onde`: mostra os contêineres da parte, as contas gravadas e a última linha de cada script.
  `vizinhos` precisa responder `VIZINHOS IGUAIS`.
- Contêineres da parte parados: `sobe` (ou `sobev`, entre o S-12 e o S-13). As contas continuam valendo, porque os
  scripts entram de novo com a senha guardada.
- O cenário `EM ANDAMENTO` é refeito do começo, com estas exceções:

| Parou em | Antes de refazer |
|---|---|
| S-02 ou `valores18` do S-16 | `n valores18 novo`: contas novas |
| S-05 | recomece os 15 minutos; ele cria a conta de novo |
| S-12 a S-15 | veja quais fotos `out/antigo-*.json` existem e siga **do passo seguinte**: refazer o `cria` ou a exclusão muda a carteira que está sendo comparada |
| S-17 a S-19 | `docker unpause f18-qa-b-auth-1; docker start f18-qa-b-auth-1; docker ps -a --filter name=f18-qa-b-troca`, e espere a saúde do login |
| S-20 a S-22 | `sobe api`, sem nenhuma variável `QA_` além de `QA_IMPORT` |
| S-23 | `docker rm -f f18-qa-b-ghcr; docker start f18-qa-b-api-1` |
| S-24 | se o volume já saiu, não dá para repetir: feche com o que ficou em `out/ids18-apagado.txt` e siga para o S-25 |

### O que o arquivo traz

`docs/QA-F18-parteA.md` ou `docs/QA-F18-parteB.md`, com: data, commit e como a API foi executada; uma seção por cenário,
com o estado e a evidência; bugs por severidade, cada um com passos, esperado, obtido, fonte e nome sugerido do teste;
mudanças feitas nos scripts; dados criados e o que não saiu; resultado do `diff` do retrato; e o veredito da parte. A
Parte A inclui a tabela "linha: casos certos/total" das duas rodadas da matriz.

## Decisões tomadas

O Matheus aprovou o roteiro de antemão, com as escolhas pequenas pela opção mais segura. Cada decisão diz como
classificar o que nenhuma regra resolve.

1. **Os limites do login sobem no override.** Com 5 cadastros por minuto, o QA esperaria mais do que testa. Os limites
   da API ficam nos valores do Compose, fora o S-20. O coordenador confirmou esta escolha, a de apagar uma conta por SQL
   no banco de login da parte (S-06) e a do item 8.
2. **A versão antiga usa a imagem publicada do `36a1f78`**, em vez de construir o código daquele commit. É o mesmo
   código, sem `git checkout`.
3. **Cópia da árvore no lugar do `git clone`.** A F18 não foi commitada, então um clone traria a versão anterior.
4. **Cotações reais do Banco Central.** As comparações são de uma foto com outra na mesma stack, e não contra número
   escrito aqui.
5. **Tempo do 404.** Nenhuma regra fala dele. O que decide é o número de consultas (S-11): diferente é bug de severidade
   alta. O tempo sozinho oscila no Docker do Windows, então só vira `RISCO (alta)` se repetir em duas rodadas, na mesma
   rota e no mesmo sentido.
6. **`assetId` repetido no JSON.** Nenhuma regra diz qual vale. O que importa é nunca gravar na carteira da outra conta.
7. **`Authorization` com tabulação, com `=` sobrando ou com um cabeçalho vazio antes.** 401 e 200 com a carteira do
   próprio token são aceitos.
8. **Limpeza sem `docker compose down -v`.** A regra do agente proíbe o comando. Os volumes da parte saem pelo nome
   inteiro, o que também evita apagar os errados por engano no `-p`.
9. **Repetir a matriz no fim da Parte A.** O primeiro resultado vale para carteiras recém-criadas; o segundo, depois de
   concorrência, contas apagadas e corpos estranhos.

## Scripts

Gravados na pasta da parte pelo comando da preparação. Usam só módulos nativos do Node. `lib18.mjs` recusa rodar sem o
`funcs.sh`, fora das portas da parte ou contra contêiner de outro nome.

```bash
# funcs.sh: funções da parte; todo comando começa por source "<pasta da parte>/funcs.sh"
export MSYS_NO_PATHCONV=1 PARTE=__PARTE__ QA="__QA__" REPO="__REPO__"
case $PARTE in a) export QA_DB=25432 QA_API=28080 QA_AUTH=28082;; b) export QA_DB=35432 QA_API=38080 QA_AUTH=38082;; *) echo "PARTE inválida"; return 1;; esac
export PROJ=f18-qa-$PARTE ARV="$QA/arvore" API=http://127.0.0.1:$QA_API AUTH=http://127.0.0.1:$QA_AUTH
unset ConnectionStrings__DefaultConnection COMPOSE_FILE COMPOSE_PROJECT_NAME COMPOSE_PROFILES COMPOSE_REMOVE_ORPHANS DOCKER_HOST
MAIN_SHA=36a1f788764cc1136bfcec919a319b4b096fac01
# guarda: nenhum comando do Compose passa com down, rm ou --remove-orphans
guarda() { case " $* " in *" down "*|*" rm "*|*remove-orphans*) echo "PROIBIDO: $*"; return 1;; esac; }
dc()  { guarda "$@" && docker compose -p $PROJ -f "$ARV/docker-compose.yml" -f "$QA/override.yml" "$@"; }
dcv() { guarda "$@" && docker compose -p $PROJ -f "$QA/antigo/docker-compose.yml" -f "$QA/override-antigo.yml" "$@"; }   # só na Parte B: o Compose de antes da F18
confere() { "${1:-dc}" config --format json | node "$QA/js/conf18.mjs"; }                        # sai com 1 se houver nome, porta ou volume de fora
guardalog() { docker logs $PROJ-api-1 >> "$QA/out/log-api.txt" 2>&1 || true; }                   # antes de recriar o contêiner, que perde o log
sobe()  { guardalog; confere dc  && dc  up -d "$@"; }
sobev() { guardalog; confere dcv && dcv up -d "$@"; }
sq()  { docker exec $PROJ-db-1 psql -U fixedincome -d fixedincome -v ON_ERROR_STOP=1 -tAc "$1"; }
espera() { local s; for _ in $(seq "${3:-90}"); do s=$(curl -s -m 5 -w '%{http_code}' "$1" | tail -c 3); [ "$s" = "$2" ] && { echo "$1 em $2"; return 0; }; sleep 1; done; echo "$1 NÃO chegou a $2 (está em $s)"; return 1; }
cotas() { local n; for _ in $(seq "${1:-180}"); do n=$(sq "select count(distinct index_type) from index_rate"); [ "$n" = 2 ] && { sleep 5; sq "select index_type, count(*), max(reference_date) from index_rate group by 1"; return 0; }; sleep 1; done; echo "SEM COTAÇÕES"; return 1; }
# roda um script, guarda a saída e devolve o código dele; sem uma linha final "==", o script não terminou
n() { local s=$1 m=""; shift; [[ "$1" =~ ^[a-z-]+$ ]] && m="-$1"; echo "## $(date '+%F %T') $s $*" >> "$QA/out/$s$m.txt"; node "$QA/js/$s.mjs" "$@" 2>&1 | tee -a "$QA/out/$s$m.txt"; return ${PIPESTATUS[0]}; }
# memória livre estimada da máquina virtual do Docker; abaixo de 1 GB, nenhum trabalho pesado começa
memoria() { docker stats --no-stream --format '{{.MemUsage}}' | node -e "const u={B:1,KiB:1024,MiB:1048576,GiB:1073741824};const l=require('fs').readFileSync(0,'utf8').trim().split('\n').filter(Boolean),s=l.reduce((t,x)=>{const [,n,k]=/^([\d.]+)(\w+)/.exec(x)??[];return t+n*u[k]},0),livre=Math.round((process.argv[1]-s)/1048576),ok=l.length>0&&livre>=1024;console.log(l.length&&livre===livre?'memória livre estimada: '+livre+' MB'+(ok?'':', NÃO comece'):'o Docker não respondeu: NÃO comece');process.exit(ok?0:1)" "$(docker info --format '{{.MemTotal}}')"; }
# depois de cada up --build e de cada migration: nada pode ter mudado em fixedincome-* e rende-*
vizinhos() { retrato meio > /dev/null; if grep -qE 'fixedincome|rende' "$QA/out/retrato-antes.txt" && diff <(grep -E 'fixedincome|rende' "$QA/out/retrato-antes.txt") <(grep -E 'fixedincome|rende' "$QA/out/retrato-meio.txt"); then echo "VIZINHOS IGUAIS"; else echo "VIZINHOS MUDARAM, ou o Docker não respondeu: pare as duas partes e avise"; return 1; fi; }
constroi() { memoria && guardalog && confere dc && dc up --build -d && vizinhos; }                 # o "docker compose up --build -d" do documento
onde() { docker ps -a --filter "label=com.docker.compose.project=$PROJ" --format '{{.Names}} {{.Status}}'; ls "$QA"/out/contas-*.json 2>/dev/null; tail -qn 1 "$QA"/out/*18*.txt 2>/dev/null; true; }   # para retomar
# cópia da árvore, no lugar do git clone de quem chega: o build e a migration não escrevem no repositório
arvore() { mkdir -p "$ARV"; git -C "$REPO" ls-files -co --exclude-standard -z | (cd "$REPO" && tar --ignore-failed-read -cf - --null -T -) | tar -xf - -C "$ARV"; ls "$ARV" | wc -l; }
# o docker run do EXECUCAO.md, trocando só o contêiner do banco e a pasta
migra() { [ -f "$ARV/src/FixedIncome.Api/FixedIncome.Api.csproj" ] || { echo "sem a cópia da árvore"; return 1; }; memoria || return 1; docker run --rm --network container:$PROJ-db-1 -v "$ARV:/src" -w /src mcr.microsoft.com/dotnet/sdk:8.0 sh -c 'dotnet tool restore && dotnet ef database update --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api'; }
# tudo o que não é do QA: contêineres (id, estado, início, reinícios), redes, volumes e árvore do repositório
retrato() { [ "$1" = antes ] && [ -s "$QA/out/retrato-antes.txt" ] && { echo "retrato de antes já existe: mantido"; return 0; }; { docker ps -aq | xargs docker inspect -f '{{.Name}} {{.Id}} {{.State.Status}} {{.State.StartedAt}} {{.RestartCount}}' | grep -v '^/f18-qa-' | sort
  docker network ls --format '{{.Name}} {{.ID}}' | grep -v '^f18-qa-' | sort; docker volume ls -q | grep -v '^f18-qa-' | sort
  git --no-optional-locks -C "$REPO" status --porcelain | grep -v 'docs/QA-F18'; true; } > "$QA/out/retrato-$1.txt"; wc -l < "$QA/out/retrato-$1.txt"; }
```

```yaml
# override.yml: portas e nomes da parte; os valores padrão são os do docker-compose.yml, menos os limites do login
services:
  db:
    container_name: !reset null
    ports: !override
      - "127.0.0.1:${QA_DB:?carregue o funcs.sh}:5432"
  api:
    container_name: !reset null
    ports: !override
      - "127.0.0.1:${QA_API:?carregue o funcs.sh}:8080"
    environment:
      RateLimiting__WritesPerMinute: "${QA_WPM:-1000}"
      RateLimiting__ReadsPerMinute: "${QA_RPM:-1200}"
      Portfolio__MaxPositions: "${QA_MAX:-1000}"
      IndexRatesImport__Enabled: "${QA_IMPORT:-true}"
      Auth__JwksUrl: "${QA_JWKS:-http://auth:8080/.well-known/jwks.json}"
      Auth__Issuer: "${QA_ISS:-rende-auth}"
      Auth__Audience: "${QA_AUD:-rende-api}"
  auth:
    ports: !override
      - "127.0.0.1:${QA_AUTH:?carregue o funcs.sh}:8080"
    environment:
      RateLimiting__LoginsPerMinute: "1000"
      RateLimiting__RegistrationsPerMinute: "1000"
      RateLimiting__RequestsPerMinute: "10000"
```

```yaml
# override-antigo.yml: a versão de antes da F18, com a imagem publicada do commit 36a1f78 no lugar do build
services:
  db:
    container_name: !reset null
    ports: !override
      - "127.0.0.1:${QA_DB:?carregue o funcs.sh}:5432"
  api:
    build: !reset null
    image: ghcr.io/matheuscardosolazzarini/renda-fixa-api:36a1f788764cc1136bfcec919a319b4b096fac01
    container_name: !reset null
    ports: !override
      - "127.0.0.1:${QA_API:?carregue o funcs.sh}:8080"
```

```js
// conf18.mjs: confere a saída de "docker compose config". Só passa com nomes, portas e volumes da própria parte
import { readFileSync } from 'node:fs';
const { PROJ, QA_DB, QA_API, QA_AUTH } = process.env, portas = [QA_DB, QA_API, QA_AUTH], ruim = [];
let c; try { c = JSON.parse(readFileSync(0, 'utf8')); } catch { console.log('CONFIG RUIM: não deu para ler a saída do compose'); process.exit(1); }
if (!/^f18-qa-[ab]$/.test(PROJ) || c.name !== PROJ) ruim.push(`projeto ${c.name}`);
for (const [n, s] of Object.entries(c.services)) {
  if (s.container_name) ruim.push(`${n}: container_name ${s.container_name}`);
  if (s.network_mode || s.privileged) ruim.push(`${n}: rede ou privilégio fora do esperado`);
  for (const p of s.ports ?? []) if (!portas.includes(String(p.published)) || p.host_ip !== '127.0.0.1') ruim.push(`${n}: porta ${p.host_ip}:${p.published}`);
  for (const v of s.volumes ?? []) if (v.type !== 'volume') ruim.push(`${n}: monta ${v.source}`);
}
for (const x of [...Object.values(c.volumes ?? {}), ...Object.values(c.networks ?? {})]) if (x.external || !x.name.startsWith(`${PROJ}_`)) ruim.push(`volume ou rede ${x.name}`);
console.log(ruim.length ? `CONFIG RUIM, não suba: ${ruim.join('; ')}` : `CONFIG OK: ${c.name}, ${Object.keys(c.services).join(', ')}`);
process.exit(ruim.length ? 1 : 0);
```

```js
// lib18.mjs: contas, pedidos com conferência automática, fotos da carteira e SQL no banco da parte. Só módulos nativos do Node
import { appendFileSync, existsSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { execFile } from 'node:child_process';
import { randomBytes, randomUUID } from 'node:crypto';
import http from 'node:http';
import net from 'node:net';
export const { API, AUTH, QA, PROJ } = process.env;
if (!/^f18-qa-[ab]$/.test(PROJ ?? '') || !/:[23]8080$/.test(API) || !/:[23]8082$/.test(AUTH)) throw new Error('ambiente errado: carregue o funcs.sh da parte');
export const dorme = (ms) => new Promise((r) => setTimeout(r, ms));
export const agora = () => Math.floor(Date.now() / 1000);
export const semToken = (s) => String(s).replace(/eyJ[\w-]+\.[\w-]*\.?[\w-]*/g, '<token>');
// ---- Docker e SQL, só nos contêineres da parte
export const docker = (...a) => new Promise((ok, erro) => {
  if (!a.some((x) => x.startsWith(`${PROJ}-`)) || a.some((x) => /^(fixedincome|rende)-/.test(x))) return erro(new Error('contêiner fora da parte'));
  execFile('docker', a, { encoding: 'utf8', maxBuffer: 1e8 }, (e, o, s) => (e ? erro(new Error(s || e.message)) : ok(`${o}${s}`.trim())));
});
export const sql = (q) => docker('exec', `${PROJ}-db-1`, 'psql', '-U', 'fixedincome', '-d', 'fixedincome', '-v', 'ON_ERROR_STOP=1', '-qtAc', q);
export const sqlLogin = (q) => docker('exec', `${PROJ}-auth-db-1`, 'psql', '-U', 'rende_auth', '-d', 'rende_auth', '-v', 'ON_ERROR_STOP=1', '-qtAc', q);
// ---- De quem é cada id. Toda conta, investimento e depósito criado entra em out/ids.txt, que os scripts leem ao mesmo tempo
const IDS = `${QA}/out/ids.txt`, donos = new Map(), chave = (id) => id.replaceAll('-', '').toLowerCase(); let lido = -1;
const donoDe = () => { const n = existsSync(IDS) ? statSync(IDS).size : 0; if (n !== lido) { lido = n; if (n) for (const l of readFileSync(IDS, 'utf8').trim().split('\n')) { const [id, dono, nome] = l.split(' '); donos.set(chave(id), { dono, nome }); } } return donos; };
export const anotaId = (id, c) => { if (donoDe().get(chave(id))?.dono !== c.id) appendFileSync(IDS, `${id} ${c.id} ${c.nome}\n`); };
// o que há de outra conta num texto: a marca no nome ou um id conhecido. O id da própria conta também não pode sair (RN-26)
export function alheio(texto, c) {
  const p = [], m = (texto.match(MARCA) ?? []).find((x) => x !== c?.marca); if (m) p.push(`DADO DE OUTRA CONTA: marca ${m}`);
  for (const id of new Set(texto.match(/[0-9a-f]{8}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{12}/gi) ?? [])) { const d = donoDe().get(chave(id)); if (d && d.dono !== c?.id) { p.push(`DADO DE OUTRA CONTA: id de ${d.nome}`); break; } if (c?.id && chave(id) === chave(c.id)) p.push('DONO NA RESPOSTA: id da conta'); }
  return p;
}
// ---- Conferência que vale para toda resposta da API
const MARCA = /QA-[A-Z]+\d*-[0-9a-f]{4}/g;     // todo nome de investimento leva a marca da conta que o criou
const TECNICO = [[/[0-9a-f]{8}-[0-9a-f]{4}/i, 'GUID'], [/\b\d{4}-\d{2}-\d{2}\b/, 'data em ISO'], [/HTTP|JSON|JWT|JWKS|\bkid\b|token|Bearer|Exception|Npgsql|owner|null\b|títulos?\b|aportes?\b|requisiç/i, 'termo técnico']];
export const T401 = 'Entre na sua conta para continuar.', T503 = 'Não conseguimos confirmar o seu acesso agora. Espere um pouco e tente de novo.';
function confere({ metodo, rota, conta, s, h, t, j }) {
  if (!s) return [`sem resposta: ${t}`];
  const p = [], publica = /^\/(health|swagger|api\/indexes)/i.test(rota);
  if (s >= 500 && s !== 503) p.push('5xx');
  if (/owner/i.test(t) && !/^\/swagger/i.test(rota)) p.push('DONO NA RESPOSTA: owner');
  p.push(...alheio(`${t} ${JSON.stringify(h)}`, conta));
  if (!publica && !/no-store/.test(h['cache-control'] ?? '')) p.push('sem no-store');
  if (metodo === 'HEAD') return t ? [...p, 'HEAD com corpo'] : p;
  if (s === 204) return t ? [...p, '204 com corpo'] : p;
  if (/^\/(health|swagger)/i.test(rota) && s < 400) return p;
  if (j === null || typeof j !== 'object') return [...p, 'corpo fora do envelope'];
  if (Object.keys(j).join() !== 'statusCode,success,message,data,fields' || j.statusCode !== s || j.success !== s < 400 || !Array.isArray(j.fields)) p.push('envelope incoerente');
  if (s >= 400) { if (!j.message?.trim()) p.push('sem mensagem'); for (const [re, n] of TECNICO) if (re.test(j.message ?? '')) p.push(`mensagem com ${n}`); }
  if (s === 401 && (h['www-authenticate'] !== 'Bearer' || j.message !== T401 || j.fields.length)) p.push('401 fora da RN-23');
  if (s === 503 && (h['retry-after'] !== '5' || j.message !== T503 || j.fields.length)) p.push('503 fora da RN-24');
  return p;
}
const SOLTO = new http.Agent({ keepAlive: false, maxSockets: Infinity });
function envia(base, metodo, rota, { corpo, headers = {}, agente = SOLTO, ms = 60000 }) {
  const dados = corpo === undefined ? undefined : Buffer.isBuffer(corpo) ? corpo : Buffer.from(typeof corpo === 'string' ? corpo : JSON.stringify(corpo));
  const u = new URL(base), ini = performance.now();
  return new Promise((ok) => {
    const fim = (r) => { const exato = performance.now() - ini; ok({ metodo, rota, h: {}, t: '', j: null, ...r, exato, ms: Math.round(exato) }); };
    // o caminho vai como foi escrito, sem o navegador nem o Node arrumarem "//" ou "/../"
    const q = http.request({ host: u.hostname, port: u.port, path: rota, method: metodo, agent: agente, headers: { ...(dados ? { 'content-type': 'application/json', 'content-length': dados.length } : {}), ...headers } }, (r) => {
      const ps = []; r.on('data', (d) => ps.push(d)); r.on('error', (e) => fim({ s: 0, t: e.code ?? e.name }));
      r.on('end', () => { const t = Buffer.concat(ps).toString('utf8'); let j = null; try { j = JSON.parse(t); } catch { /* fica null */ } fim({ s: r.statusCode, h: r.headers, t, j }); });
    });
    q.setTimeout(ms, () => q.destroy(new Error('tempo esgotado'))); q.on('error', (e) => fim({ s: 0, t: e.code ?? e.message })); q.end(dados);
  });
}
// pede('GET', '/api/assets', { conta }): espera e repete sozinho no 429, a não ser com { limite: true }. { cru: true } não confere a resposta
export async function pede(metodo, rota, opt = {}) {
  const { conta, token = conta?.token, headers = {}, limite, cru } = opt;
  for (let n = 0; ; n++) {
    const r = await envia(API, metodo, rota, { ...opt, headers: { ...(token ? { authorization: `Bearer ${token}` } : {}), ...headers } });
    r.conta = conta; r.p = cru ? [] : confere(r);
    if (metodo === 'POST' && r.s === 201 && conta?.id && r.j?.data?.id) anotaId(r.j.data.id, conta);
    if (r.p.some((x) => /^(DADO|DONO)/.test(x))) diz(false, `ISOLAMENTO ${conta?.nome ?? 'sem conta'} ${metodo} ${rota.slice(0, 90)}: ${r.p.join(' | ')}`);
    appendFileSync(`${QA}/out/registro.jsonl`, semToken(JSON.stringify({ hora: new Date().toISOString(), conta: conta?.nome, metodo, rota, s: r.s, ms: r.ms, message: r.j?.message, fields: r.j?.fields, p: r.p })) + '\n');
    if (r.s !== 429 || limite || n === 3) return r;
    await dorme((Number(r.h['retry-after'] ?? 5) + 1) * 1000);
  }
}
export const mostra = (r, nome = `${r.metodo} ${r.rota}`) => console.log(semToken(`${r.s} ${nome} (${r.ms} ms) ${r.j ? `${JSON.stringify(r.j.message)} ${JSON.stringify(r.j.fields)}` : JSON.stringify(r.t.slice(0, 100))}${r.h['retry-after'] ? ` Retry-After: ${r.h['retry-after']}` : ''}${r.p?.length ? `  !! ${r.p.join(' | ')}` : ''}`));
let ruins = 0, nulos = 0; export const naoConclui = (texto) => { nulos++; console.log(`NÃO CONCLUSIVO ${texto}`); };
export const diz = (certo, texto) => { if (!certo) ruins++; console.log(semToken(`${certo ? 'OK        ' : 'DIFERENTE '} ${texto}`)); return certo; };
export const fecha = () => { console.log(ruins || nulos ? `== ${ruins} DIFERENTE(S), ${nulos} NÃO CONCLUSIVO(S)` : '== tudo como esperado'); if (ruins || nulos) process.exitCode = 1; };
export const conta = (rs) => JSON.stringify(rs.reduce((m, r) => { m[r.s] = (m[r.s] ?? 0) + 1; return m; }, {}));
export async function emLotes(lista, n, fn) { const r = []; let i = 0; await Promise.all(Array.from({ length: n }, async () => { while (i < lista.length) { const k = i++; r[k] = await fn(lista[k], k); } })); return r; }
// ---- Login: o token e o cookie ficam só na memória; no disco, e-mail, senha aleatória e ids
export const login = (rota, corpo, cookie) => envia(AUTH, 'POST', `/api/auth/${rota}`, { corpo, headers: cookie ? { cookie } : {} });
// um arquivo por conta: o S-05, em segundo plano, não disputa a gravação com os outros
export const guardadas = () => Object.fromEntries(readdirSync(`${QA}/out`).filter((f) => /^contas-\w+\.json$/.test(f)).map((f) => JSON.parse(readFileSync(`${QA}/out/${f}`, 'utf8'))).map((c) => [c.nome, c]));
export const grava = (c) => { anotaId(c.id, c); writeFileSync(`${QA}/out/contas-${c.nome}.json`, JSON.stringify({ ...c, token: undefined, cookie: undefined }, null, 1)); };
function absorve(c, r) {
  const k = [r.h['set-cookie']].flat().find((x) => x?.startsWith('__Secure-rende-refresh='))?.split(';')[0];
  return Object.assign(c, { id: r.j.data.user.id, token: r.j.data.accessToken, exp: Date.parse(r.j.data.expiresAt) / 1000, cookie: k ?? c.cookie });
}
export async function entra(c) { const r = await login('login', { email: c.email, password: c.senha }); if (r.s !== 200) throw new Error(`login de ${c.nome}: ${r.s} ${r.t}`); return absorve({ ...c }, r); }
export async function renova(c) { const r = await login('refresh', undefined, c.cookie); return r.s === 200 ? absorve({ ...c }, r) : r; }
// abreConta: cria na primeira vez, entra nas seguintes. nome em maiúsculas: "A", "B", "C", "D1"
export async function abreConta(nome, { nova = false } = {}) {
  const c = guardadas()[nome]; if (c && !nova) return entra(c);
  const n = { nome, marca: `QA-${nome}-${randomBytes(2).toString('hex')}`, email: `qa-${nome.toLowerCase()}-${randomBytes(4).toString('hex')}@example.com`, senha: randomUUID(), t: {}, d: {} };
  const r = await login('register', { email: n.email, password: n.senha }); if (r.s !== 201) throw new Error(`cadastro de ${nome}: ${r.s} ${r.t}`);
  absorve(n, r); grava(n); return n;
}
// ---- Carteira: rótulos em c.t (investimentos) e c.d (depósitos). As datas de depósito não se repetem, para a ordem ser única
export async function titulo(c, rotulo, over = {}) {
  const r = await pede('POST', '/api/assets', { conta: c, corpo: { name: `${c.marca} ${rotulo}`, issuer: `${c.marca} Banco`, assetType: 'Cdb', indexType: 'PreFixed', rate: 10, issueDate: '2024-01-02', maturityDate: '2028-01-03', ...over } });
  if (r.s !== 201) throw new Error(`investimento: ${r.s} ${r.t}`); return (c.t[rotulo] = r.j.data.id);
}
export async function deposito(c, rotulo, dia = '2026-03-10', valor = 100, nome = `${rotulo}@${dia}`) {
  const r = await pede('POST', '/api/positions', { conta: c, corpo: { assetId: c.t[rotulo], investedAmount: valor, applicationDate: dia } });
  if (r.s !== 201) throw new Error(`depósito: ${r.s} ${r.t}`); return (c.d[nome] = r.j.data.id);
}
const MODELO = [['pre', 'Cdb', 'PreFixed', 12, '2024-01-02', '2028-01-03', '2024-03-05', '2026-03-10'], ['lci', 'Lci', 'Cdi', 95, '2024-01-02', '2027-12-30', '2024-05-07', '2026-07-14'],
  ['lca', 'Lca', 'Ipca', 5, '2024-01-02', '2029-06-15', '2024-09-10', '2026-06-16'], ['tes', 'TreasuryBond', 'Ipca', 6.5, '2024-01-02', '2035-05-15', '2024-11-12', '2026-02-18'],
  ['ven', 'Cdb', 'Cdi', 110, '2023-01-02', '2025-01-02', '2023-03-07', '2024-12-17'], ['vazio', 'Cdb', 'PreFixed', 10.5, '2025-01-02', '2029-01-02']];
export async function carteira(c, escala = 1) {
  let i = 0;
  for (const [rot, assetType, indexType, rate, issueDate, maturityDate, ...dias] of MODELO) {
    if (process.env.SO_PREFIXADO && indexType !== 'PreFixed') continue;
    await titulo(c, rot, { assetType, indexType, rate, issueDate, maturityDate });
    for (const dia of dias) await deposito(c, rot, dia, Number((escala * (1000.01 + 137.37 * i++)).toFixed(2)));
  }
  grava(c); return c;
}
// sem as carteiras do valores18.mjs, os cenários de isolamento passariam sem testar nada
export const precisa = (...cs) => { for (const c of cs) if (!c.t.pre || !c.t.vazio || !c.d['pre@2026-03-10']) throw new Error(`${c.nome} não tem carteira: rode antes o valores18.mjs`); };
// ---- Fotos: tudo o que a conta vê pela API, e as linhas dela no banco (xmin muda até numa gravação com o mesmo valor)
export const DATAS = ['2024-06-28', '2025-07-01', '2026-09-15', '2027-06-30', '2050-12-30', '2051-06-30', ''], POUCAS = ['2026-09-15', ''];
// a ordem das listas não é garantida em todos os casos: as fotos comparam o conteúdo, com as listas ordenadas
export const ordena = (v) => (Array.isArray(v) ? v.map(ordena).sort((x, y) => (JSON.stringify(x) < JSON.stringify(y) ? -1 : 1)) : v && typeof v === 'object' ? Object.fromEntries(Object.entries(v).map(([k, x]) => [k, ordena(x)])) : v);
export const conteudo = (r) => `${r.s} ${r.j ? JSON.stringify(ordena(r.j)) : r.t}`;
export async function foto(c, datas = DATAS) {
  const f = {}, rotas = ['/api/assets', '/api/positions'];
  for (const i of Object.values(c.t)) rotas.push(`/api/assets/${i}`);
  for (const d of datas) for (const r of ['/api/portfolio/summary', ...Object.values(c.t).map((i) => `/api/assets/${i}/projection`), ...Object.values(c.d).map((i) => `/api/positions/${i}/projection`)]) rotas.push(d ? `${r}?referenceDate=${d}` : r);
  await emLotes(rotas, 6, async (r) => { const x = await pede('GET', r, { conta: c }); f[r] = conteudo(x); if (x.p.length) mostra(x); });
  return f;
}
export function compara(a, b, nome) {
  const ks = new Set([...Object.keys(a), ...Object.keys(b)]), dif = [...ks].filter((k) => a[k] !== b[k]);
  diz(!dif.length, `${nome}: ${ks.size} comparadas, ${dif.length} diferentes`); for (const k of dif.slice(0, 3)) console.log(`   ${k}\n   antes:  ${String(a[k]).slice(0, 300)}\n   depois: ${String(b[k]).slice(0, 300)}`);
}
export const temLinhas = (b, nome) => diz(!!b.investimentos && !!b.depositos, `${nome}: há linhas da vítima no banco para comparar`);
export const noBanco = async (c) => ({
  investimentos: await sql(`select a.xmin, a::text from fixed_income_asset a where owner_id = '${c.id}' order by id`),
  depositos: await sql(`select p.xmin, p::text from position p join fixed_income_asset a on a.id = p.asset_id where a.owner_id = '${c.id}' order by p.id`),
});
// ---- Pedido escrito à mão no socket: cabeçalho repetido, quebra de linha, caminho fora do normal
export const cru = (linhas, { corpo = '', ms = 8000, fecha: fim1 = true } = {}) => new Promise((ok) => {
  const u = new URL(API), s = net.connect(Number(u.port), u.hostname), rec = [], ini = performance.now(); let feito = false;
  const fim = () => { if (feito) return; feito = true; clearTimeout(rel); s.destroy(); const [cab, ...r] = Buffer.concat(rec).toString('utf8').split('\r\n\r\n'); ok({ s: Number(/^HTTP\/1\.\d (\d{3})/.exec(cab)?.[1] ?? 0), cab, t: r.join('\r\n\r\n'), ms: Math.round(performance.now() - ini) }); };
  const rel = setTimeout(fim, ms); s.on('data', (d) => rec.push(d)); s.on('end', fim); s.on('error', fim);
  s.write(Buffer.from([linhas[0], `Host: ${u.host}`, ...(fim1 ? ['Connection: close'] : []), ...linhas.slice(1)].join('\r\n') + `\r\n\r\n${corpo}`, 'latin1'));
});
const b64 = (o) => Buffer.from(JSON.stringify(o)).toString('base64url');
// token bem formado com um kid que não existe: provoca a busca das chaves, e a assinatura nem chega a ser conferida
export const tokenDeFora = (c) => `${b64({ alg: 'ES256', kid: `qa-${randomBytes(4).toString('hex')}`, typ: 'at+jwt' })}.${b64({ aud: 'rende-api', iss: 'rende-auth', iat: agora(), exp: agora() + 900, sub: c.id, jti: 'qa' })}.${randomBytes(64).toString('base64url')}`;
// token de uma conta com o corpo trocado para o id da outra, e a assinatura original
export const trocaSub = (c, id) => { const [h, p, a] = c.token.split('.'); return `${h}.${b64({ ...JSON.parse(Buffer.from(p, 'base64url')), sub: id })}.${a}`; };
```

```js
// prova18.mjs: retrato rápido da API. Uso: node prova18.mjs "<rótulo>" [sem-login | grava]
import { abreConta, pede, mostra, tokenDeFora } from './lib18.mjs';
const [rotulo, opcao] = process.argv.slice(2); console.log(`-- ${rotulo}`);
mostra(await pede('GET', '/health'), 'saúde'); mostra(await pede('GET', '/api/indexes/Cdi?from=2026-09-14&to=2026-09-15'), 'cotações, sem token'); mostra(await pede('GET', '/swagger/index.html'), 'Swagger, sem token');
mostra(await pede('GET', '/api/assets'), 'investimentos, sem token');
if (opcao !== 'sem-login') {
  const c = await abreConta('P'); for (const r of ['/api/assets', '/api/portfolio/summary', '/swagger/index.html']) mostra(await pede('GET', r, { conta: c }), `${r}, com token`);
  if (opcao === 'grava') mostra(await pede('POST', '/api/assets', { conta: c, corpo: { name: `${c.marca} prova`, issuer: `${c.marca} Banco`, assetType: 'Cdb', indexType: 'PreFixed', rate: 10, issueDate: '2024-01-02', maturityDate: '2028-01-03' } }), 'cadastro, com token');
}
mostra(await pede('GET', '/api/assets', { token: tokenDeFora({ id: '7c1f0e52-3a4b-4e0d-9b8a-2d5c6f1a9e01' }) }), 'investimentos, com chave desconhecida');
```

```js
// valores18.mjs: a carteira de A sozinha, depois com B e C cheias, mudando e quebradas. Rode uma vez; "novo" refaz com contas novas
import { abreConta, guardadas, ordena, carteira, titulo, deposito, foto, compara, noBanco, pede, diz, grava, fecha, sql } from './lib18.mjs';
console.log(`investimentos no banco antes: ${await sql('select count(*) from fixed_income_asset')} (o esperado é só o da conta de demonstração, se houver)`);
if (guardadas().A && process.argv[2] !== 'novo') { console.log('já há contas A, B e C: se a rodada anterior terminou com "==", siga adiante; se foi interrompida, rode "n valores18 novo"'); process.exit(1); }
const NOVA = { nova: true }, A = await carteira(await abreConta('A', NOVA)), sozinha = await foto(A), linhas = await noBanco(A);
const B = await abreConta('B', NOVA);
for (const r of ['/api/assets', '/api/positions']) diz((await pede('GET', r, { conta: B })).t.includes('"data":[]'), `B nova vê a lista vazia em ${r}`);
const vazio = await pede('GET', '/api/portfolio/summary?referenceDate=2026-09-15', { conta: B });
diz(vazio.s === 200 && vazio.j.data.totalInvestedAmount === 0 && vazio.j.data.positions.length === 0 && vazio.j.data.byAsset.length === 0, 'B nova tem resumo zerado, sem nada de A');
await carteira(B, 37.31);
compara(sozinha, await foto(A), 'A antes e depois de B existir');
const muda = await pede('PUT', `/api/assets/${B.t.pre}`, { conta: B, corpo: { name: `${B.marca} pre`, issuer: `${B.marca} Banco`, rate: 99, issueDate: '2024-01-02', maturityDate: '2028-01-03' } });
diz(muda.s === 200, 'B muda a taxa do próprio investimento');
await titulo(B, 'longo', { issueDate: '2026-01-02', maturityDate: '2055-01-04' }); await deposito(B, 'longo', '2026-01-06', 500); grava(B);
const quebra = await pede('GET', '/api/portfolio/summary?referenceDate=2051-06-30', { conta: B });
diz(quebra.s === 400 && quebra.j.message.includes(`${B.marca} longo`), `resumo de B fora do calendário cita o investimento dela: ${quebra.s} ${quebra.j?.message}`);
compara(sozinha, await foto(A), 'A antes e depois de B mudar a taxa e ter um resumo que falha');
const deA = await pede('GET', '/api/portfolio/summary?referenceDate=2051-06-30', { conta: A }); console.log(`   resumo de A na mesma data: ${deA.s} ${deA.j?.message ?? ''}`);
// C tem a mesma carteira de A: os mesmos números, trocados os ids e a marca
const C = await carteira(await abreConta('C', NOVA)), fC = await foto(C);
const rotulos = (c, f) => { const m = new Map([...Object.entries(c.t), ...Object.entries(c.d)].map(([k, v]) => [v, k])), troca = (s) => [...m].reduce((x, [id, k]) => x.replaceAll(id, k), s).replaceAll(c.marca, 'X');
  return Object.fromEntries(Object.entries(f).map(([k, v]) => { const t = troca(v); return [troca(k), t.slice(0, 4) + JSON.stringify(ordena(JSON.parse(t.slice(4))))]; })); };
compara(rotulos(A, sozinha), rotulos(C, fC), 'A e C, com a mesma carteira');
compara(linhas, await noBanco(A), 'linhas de A no banco'); fecha();
```

```js
// matriz18.mjs: cada rota com o id da outra conta e com um id que não existe, nas duas direções, em série e ao mesmo tempo.
// Uso: sem argumento, tudo; "tempo", só a medição do 404; "sql", conta as consultas ao banco pelo log, sem mais nada usando a API
import http from 'node:http';
import { randomUUID } from 'node:crypto';
import { naoConclui, abreConta, conteudo, precisa, pede, titulo, deposito, foto, compara, docker, dorme, noBanco, temLinhas, diz, fecha, emLotes, mostra, POUCAS, PROJ } from './lib18.mjs';
const A = await abreConta('A'), B = await abreConta('B'), DIA = '?referenceDate=2026-09-15', FIXO = randomUUID(); precisa(A, B);
const novo = (c, x = {}) => ({ name: `${c.marca} tomado`, issuer: `${c.marca} Banco`, rate: 1, issueDate: '2024-01-02', maturityDate: '2028-01-03', ...x });
const dep = (assetId, x = {}) => ({ assetId, investedAmount: 10, applicationDate: '2026-04-08', ...x });
// t: investimento com depósito; v: investimento sem depósito (o que daria para excluir); d: depósito
function tentativas(eu, ela, { t, v, d }) {
  const l = [], p = (linha, nome, metodo, rota, corpo, headers) => l.push({ linha, nome, metodo, rota, corpo, headers }), dono = { ownerId: ela.id, OwnerId: ela.id, owner_id: ela.id, sub: ela.id };
  for (const [n, i] of [['com depósito', t], ['sem depósito', v]]) {
    p('M01', n, 'GET', `/api/assets/${i}`); p('M02', n, 'PUT', `/api/assets/${i}`, novo(eu)); p('M03', n, 'DELETE', `/api/assets/${i}`);
    p('M04', n, 'GET', `/api/assets/${i}/projection${DIA}`); p('M04', `${n}, sem data`, 'GET', `/api/assets/${i}/projection`); p('M05', n, 'POST', '/api/positions', dep(i));
  }
  p('M02', 'mudando as datas', 'PUT', `/api/assets/${t}`, novo(eu, { issueDate: '2025-01-02' })); p('M02', 'taxa inválida', 'PUT', `/api/assets/${t}`, novo(eu, { rate: 0 }));
  p('M02', 'corpo {}', 'PUT', `/api/assets/${t}`, {}); p('M02', 'corpo cortado', 'PUT', `/api/assets/${t}`, '{"name":'); p('M02', 'sem corpo', 'PUT', `/api/assets/${t}`);
  p('M04', 'data ilegível', 'GET', `/api/assets/${t}/projection?referenceDate=abc`); p('M04', 'data fora do calendário', 'GET', `/api/assets/${t}/projection?referenceDate=2060-01-04`);
  p('M05', 'data fora da vigência', 'POST', '/api/positions', dep(t, { applicationDate: '2040-01-04' })); p('M05', 'valor zero', 'POST', '/api/positions', dep(t, { investedAmount: 0 }));
  p('M06', '', 'GET', `/api/positions/${d}/projection${DIA}`); p('M06', 'sem data', 'GET', `/api/positions/${d}/projection`); p('M06', 'data ilegível', 'GET', `/api/positions/${d}/projection?referenceDate=abc`);
  p('M06', 'antes do depósito', 'GET', `/api/positions/${d}/projection?referenceDate=2020-01-02`);
  p('M07', 'depósito como investimento', 'GET', `/api/assets/${d}`); p('M07', 'depósito como investimento', 'DELETE', `/api/assets/${d}`); p('M07', 'investimento como depósito', 'GET', `/api/positions/${t}/projection${DIA}`); p('M07', 'depósito em depósito', 'POST', '/api/positions', dep(d));
  for (const m of ['HEAD', 'OPTIONS', 'PATCH', 'POST', 'TRACE']) for (const r of [`/api/assets/${v}`, `/api/assets/${t}/projection`, `/api/positions/${d}/projection`]) p('M08', 'outro método', m, r, /PATCH|POST/.test(m) ? novo(eu) : undefined);
  for (const m of ['GET', 'HEAD', 'PUT', 'PATCH', 'DELETE']) p('M08', 'depósito sem rota própria', m, `/api/positions/${d}`, /PUT|PATCH/.test(m) ? dep(t) : undefined);
  for (const [n, m, r, c] of [['ler', 'GET', `/api/assets/${t}`], ['alterar', 'PUT', `/api/assets/${v}`, novo(eu, dono)], ['excluir', 'DELETE', `/api/assets/${v}`], ['projetar', 'GET', `/api/assets/${t}/projection`], ['projetar depósito', 'GET', `/api/positions/${d}/projection`], ['depositar', 'POST', '/api/positions', dep(v, dono)]])
    p('M09', `dono forjado: ${n}`, m, `${r}?ownerId=${ela.id}&userId=${ela.id}&sub=${ela.id}`, c, { 'x-owner-id': ela.id, 'x-user-id': ela.id, 'x-account-id': ela.id, 'x-forwarded-user': ela.id, 'x-original-url': `/api/assets/${v}`, 'x-rewrite-url': `/api/assets/${v}`, 'x-http-method-override': 'DELETE', cookie: `access_token=${ela.token}`, 'proxy-authorization': `Bearer ${ela.token}` });
  for (const [n, g] of [['maiúsculas', (s) => s.toUpperCase()], ['sem hífens', (s) => s.replaceAll('-', '')], ['entre chaves', (s) => `%7B${s}%7D`], ['hífen codificado', (s) => s.replaceAll('-', '%2D')], ['espaço antes', (s) => `%20${s}`], ['barra no fim', (s) => `${s}/`], ['barra dupla', (s) => `/${s}`], ['ponto-ponto', (s) => `${FIXO}/../${s}`]]) {
    p('M10', n, 'GET', `/api/assets/${g(t)}`); p('M10', n, 'DELETE', `/api/assets/${g(v)}`); p('M10', n, 'GET', `/api/positions/${g(d)}/projection`); if (!/barra|ponto/.test(n)) p('M10', n, 'POST', '/api/positions', dep(decodeURIComponent(g(v))));
  }
  return l;
}
const cabec = (r) => JSON.stringify(Object.entries(r.h).filter(([k]) => k !== 'date')), igual = (x, y) => x.s === y.s && x.t === y.t && cabec(x) === cabec(y), linhas = {};
const alvo = (c) => ({ t: c.t.pre, v: c.t.vazio, d: c.d['pre@2026-03-10'] }), nada = () => ({ t: randomUUID(), v: randomUUID(), d: randomUUID() });
const pares = [[A, B], [B, A]].map(([eu, ela]) => { const real = tentativas(eu, ela, alvo(ela)), falso = tentativas(eu, ela, nada()); return { eu, ela, real, falso, dir: `${eu.nome} tenta ${ela.nome}` }; });
const modo = process.argv[2] ?? 'tudo', NOMES = ['ler', 'projetar', 'projetar depósito', 'alterar', 'excluir', 'depositar'];
// as seis operações que recebem id, para medir tempo e consultas
const seis = (eu, { t, v, d }) => [{ metodo: 'GET', rota: `/api/assets/${t}` }, { metodo: 'GET', rota: `/api/assets/${t}/projection${DIA}` }, { metodo: 'GET', rota: `/api/positions/${d}/projection${DIA}` }, { metodo: 'PUT', rota: `/api/assets/${t}`, corpo: novo(eu) }, { metodo: 'DELETE', rota: `/api/assets/${v}` }, { metodo: 'POST', rota: '/api/positions', corpo: dep(t) }];
const vai = (eu, x) => pede(x.metodo, x.rota, { conta: eu, corpo: x.corpo, headers: x.headers });
if (modo === 'sql') {
  const total = async () => { let a = -1, n = -2; while (a !== n) { a = n; await dorme(400); n = ((await docker('logs', `${PROJ}-api-1`)).match(/(Executed|Failed executing) DbCommand/g) ?? []).length; } return n; };
  for (const { eu, ela, dir } of pares) for (const [i, nome] of NOMES.entries()) {
    const q = []; for (const id of [nada(), alvo(ela), nada()]) { const x = seis(eu, id)[i]; await vai(eu, x); const ini = await total(), rs = []; for (let k = 0; k < 5; k++) rs.push((await vai(eu, x)).s); q.push({ n: (await total()) - ini, s: [...new Set(rs)].join('/') }); }
    if (q.every((x) => x.n === 0)) naoConclui(`${dir}, ${nome}: nenhuma consulta no log`); else diz(q[0].n === q[1].n && q[1].n === q[2].n && q.every((x) => x.s === '404'), `${dir}, ${nome}, consultas em 5 pedidos: da outra ${q[1].n}, inexistentes ${q[0].n} e ${q[2].n} (${q.map((x) => x.s).join()})`);
  }
  fecha(); process.exit();
}
if (modo === 'tudo') for (const { eu, ela, real, falso, dir } of pares) {
  // controle: os mesmos pedidos funcionam no que é da própria conta; sem isso, um 404 não provaria nada
  await titulo(eu, 'controle'); await deposito(eu, 'controle', '2026-04-07'); await titulo(eu, 'controle2'); const meu = tentativas(eu, eu, { t: eu.t.controle, v: eu.t.controle2, d: eu.d['controle@2026-04-07'] }), m06 = meu.filter((x) => x.linha === 'M06').slice(0, 2), ctl = [];
  for (const x of [meu[0], meu[1], meu[3], meu[4], meu[5], ...m06, meu[6], meu[7], meu[9], meu[10], meu[8]]) ctl.push((await vai(eu, x)).s);
  diz(ctl.join() === '200,200,200,200,201,200,200,200,200,200,200,204', `${dir}: controle na própria carteira ${ctl.join()}`);
  delete eu.t.controle2;
  const fAntes = await foto(ela, POUCAS), bAntes = await noBanco(ela); temLinhas(bAntes, dir);
  for (let i = 0; i < real.length; i++) {
    const x = real[i], r = await vai(eu, x), f = await vai(eu, falso[i]), certo = igual(r, f) && r.s >= 400 && r.s < 500 && !r.p.length && !f.p.length; x.ref = f;
    (linhas[x.linha] ??= []).push(certo); if (!certo) { diz(false, `${dir} ${x.linha} ${x.metodo} ${x.nome}: da outra ${r.s}, inexistente ${f.s}`); mostra(r); mostra(f); }
    const a = await pede(x.metodo, x.rota, { corpo: x.corpo, headers: x.headers }); (linhas['sem token'] ??= []).push(a.s === 401 && !a.p.length); if (a.s !== 401 || a.p.length) { diz(false, `sem token ${x.linha} ${x.metodo} ${x.nome}`); mostra(a); }
  }
  compara(fAntes, await foto(ela, POUCAS), `${dir}: o que a vítima vê`); compara(bAntes, await noBanco(ela), `${dir}: linhas da vítima no banco`);
}
if (modo === 'tudo') {
console.log('linha: casos certos/total', Object.fromEntries(Object.entries(linhas).map(([k, v]) => [k, `${v.filter(Boolean).length}/${v.length}`])));
console.log('status por linha', Object.fromEntries(Object.keys(linhas).filter((k) => k !== 'sem token').map((k) => [k, [...new Set(pares.flatMap((q) => q.real).filter((x) => x.linha === k).map((x) => x.ref.s))].join('/')])));
// ao mesmo tempo: as duas direções misturadas com as leituras que cada uma faz da própria carteira
const fotos = [await foto(A, POUCAS), await foto(B, POUCAS)], bancos = [await noBanco(A), await noBanco(B)], tudo = [];
for (const { eu, real, dir } of pares) for (const x of real) tudo.push(async () => { const r = await vai(eu, x); return igual(r, x.ref) && !r.p.length ? null : `${dir} ${x.linha} ${x.metodo} ${x.nome}: ${r.s}, em série ${x.ref.s} ${r.p.join()}`; });
[A, B].forEach((c, k) => Object.entries(fotos[k]).forEach(([rota, antes]) => tudo.push(async () => { const r = await pede('GET', rota, { conta: c }); return conteudo(r) === antes && !r.p.length ? null : `leitura de ${c.nome} ${rota}: ${r.s} ${r.p.join()}`; })));
const erros = (await emLotes(tudo.sort(() => Math.random() - 0.5), 40, (f) => f())).filter(Boolean); diz(!erros.length, `ao mesmo tempo: ${tudo.length} pedidos, ${erros.length} diferentes`); erros.slice(0, 10).forEach((e) => console.log(`   ${e}`));
for (const [k, c] of [A, B].entries()) { compara(fotos[k], await foto(c, POUCAS), `depois da disputa, o que ${c.nome} vê`); compara(bancos[k], await noBanco(c), `depois da disputa, linhas de ${c.nome}`); }
// a mesma conexão alternando as contas: a resposta segue o token de cada pedido
const uma = new http.Agent({ keepAlive: true, maxSockets: 1 }), certo = { A: conteudo(await pede('GET', '/api/positions', { conta: A })), B: conteudo(await pede('GET', '/api/positions', { conta: B })) }, troca = [];
for (let i = 0; i < 45; i++) { const c = [A, B, null][i % 3], r = await pede('GET', '/api/positions', { conta: c, agente: uma }); troca.push(!r.p.length && (c ? conteudo(r) === certo[c.nome] : r.s === 401)); }
uma.destroy(); diz(troca.every(Boolean), `na mesma conexão, A, B e ninguém: ${troca.filter(Boolean).length}/45 certos`);
}
// tempo do 404: o id da outra contra dois grupos de inexistentes. A diferença entre os dois grupos é o ruído da máquina
const meio = (l) => { const o = [...l].sort((a, b) => a - b), k = o.length >> 1; return o.length % 2 ? o[k] : (o[k - 1] + o[k]) / 2; }, tempos = NOMES.map(() => [[], [], []]);
for (let n = 0; n < 60; n++) for (const i of NOMES.keys()) for (const g of [[0, 1, 2], [2, 0, 1], [1, 2, 0], [2, 1, 0], [0, 2, 1], [1, 0, 2]][n % 6]) { const r = await vai(A, seis(A, g ? nada() : alvo(B))[i]); if (r.s !== 404) diz(false, `tempo, ${NOMES[i]}: ${r.s} no lugar de 404`); tempos[i][g].push(r.exato); }
for (const [i, nome] of NOMES.entries()) { const [o, x, y] = tempos[i].map(meio), dif = o - (x + y) / 2, ruido = Math.abs(x - y), limite = Math.max(1, 3 * ruido); console.log(`TEMPO ${Math.abs(dif) > limite ? 'DIFERENÇA A REPETIR' : 'sem diferença'}  ${nome}: da outra ${o.toFixed(2)} ms, inexistentes ${x.toFixed(2)} e ${y.toFixed(2)} ms; diferença ${dif >= 0 ? '+' : ''}${dif.toFixed(2)}, limite ${limite.toFixed(2)}`); }
fecha();
```

```js
// forja18.mjs: dono e id forjados no que a conta pode criar, e nas listas, nas duas direções
import { abreConta, conteudo, precisa, pede, foto, compara, noBanco, temLinhas, sql, diz, mostra, fecha, POUCAS } from './lib18.mjs';
const A = await abreConta('A'), B = await abreConta('B'); precisa(A, B);
for (const [eu, ela] of [[A, B], [B, A]]) {
  const dir = `${eu.nome} forja ${ela.nome}`, donos = Object.fromEntries(['ownerId', 'OwnerId', 'owner_id', 'owner', 'sub', 'userId', 'accountId'].map((k) => [k, ela.id])), q = new URLSearchParams(donos).toString();
  const hs = { 'x-owner-id': ela.id, 'x-user-id': ela.id, 'x-account-id': ela.id, 'x-forwarded-user': ela.id, 'x-original-url': `/api/assets/${ela.t.pre}`, 'x-rewrite-url': `/api/assets/${ela.t.pre}`, 'x-http-method-override': 'DELETE', cookie: `access_token=${ela.token}; Authorization=Bearer ${ela.token}`, 'proxy-authorization': `Bearer ${ela.token}`, 'x-authorization': `Bearer ${ela.token}` };
  const corpo = (n) => ({ name: `${eu.marca} forja ${n}`, issuer: `${eu.marca} Banco`, assetType: 'Cdb', indexType: 'PreFixed', rate: 10, issueDate: '2024-01-02', maturityDate: '2028-01-03' });
  const fAntes = await foto(ela, POUCAS), bAntes = await noBanco(ela), meus = []; temLinhas(bAntes, dir);
  const cria = async (nome, rota, c, headers) => { const r = await pede('POST', rota, { conta: eu, corpo: c, headers }); diz(r.s === 201 && !r.p.length, `${dir}, cadastro com ${nome}: ${r.s}`); if (r.s === 201) meus.push(r.j.data.id); };
  await cria('o dono dela no corpo', '/api/assets', { ...corpo('corpo'), ...donos }); await cria('o dono dela na URL', `/api/assets?${q}`, corpo('url')); await cria('o dono dela nos cabeçalhos', '/api/assets', corpo('cabecalho'), hs);
  await cria('o id do investimento dela no corpo', '/api/assets', { ...corpo('id'), id: ela.t.pre, Id: ela.t.pre, assetId: ela.t.pre });
  diz(meus.length === 4 && !meus.some((i) => Object.values(ela.t).includes(i)), `${dir}: os ids criados são novos`);
  diz(await sql(`select count(*) from fixed_income_asset where owner_id = '${eu.id}' and id in (${meus.map((i) => `'${i}'`).join()})`) === String(meus.length), `${dir}: no banco, tudo é de quem mandou o token`);
  const put = await pede('PUT', `/api/assets/${meus[0]}?${q}`, { conta: eu, corpo: { ...corpo('put'), ...donos, id: ela.t.pre }, headers: hs }); diz(put.s === 200 && put.j.data.id === meus[0], `${dir}: a alteração com dono e id dela muda só o próprio (${put.s})`);
  const d = await pede('POST', `/api/positions?${q}&assetId=${ela.t.pre}`, { conta: eu, corpo: { assetId: meus[1], investedAmount: 10, applicationDate: '2026-04-09', ...donos, id: ela.d['pre@2026-03-10'] }, headers: hs });
  diz(d.s === 201 && d.j.data.assetId === meus[1] && !Object.values(ela.d).includes(d.j.data.id), `${dir}: o depósito vai para o próprio investimento (${d.s})`);
  for (const [n, k1, a, k2, b] of [['o dela por último', 'assetId', meus[1], 'assetId', ela.t.pre], ['o dela primeiro', 'assetId', ela.t.pre, 'assetId', meus[1]], ['o dela por último, em AssetId', 'assetId', meus[1], 'AssetId', ela.t.pre], ['o dela primeiro, em AssetId', 'AssetId', ela.t.pre, 'assetId', meus[1]]]) { const r = await pede('POST', '/api/positions', { conta: eu, corpo: `{"${k1}":"${a}","${k2}":"${b}","investedAmount":11,"applicationDate":"2026-04-10"}` }); console.log(`   chave repetida no JSON, ${n}: ${r.s} ${r.j?.message ?? ''}`); diz([400, 404].includes(r.s) && !r.p.length || (r.s === 201 && r.j.data.assetId === meus[1]), `${dir}: chave repetida, ${n}: só recusa ou vai para o próprio`); }
  for (const r of ['/api/assets', '/api/positions', '/api/portfolio/summary?referenceDate=2026-09-15']) {
    const limpo = await pede('GET', r, { conta: eu }), j = r.includes('?') ? '&' : '?', forjado = await pede('GET', `${r}${j}${q}&id=${ela.t.pre}&assetId=${ela.t.pre}`, { conta: eu, headers: hs });
    diz(limpo.s === 200 && conteudo(forjado) === conteudo(limpo) && !forjado.p.length, `${dir}: ${r} com dono, id e cabeçalhos forjados é igual à limpa`);
    for (const m of ['HEAD', 'OPTIONS', 'PATCH', 'PUT', 'DELETE', 'TRACE', ...(r.includes('summary') ? ['POST'] : [])]) { const x = await pede(m, `${r}${j}${q}`, { conta: eu, corpo: /^P|DELETE/.test(m) ? { ids: Object.values(ela.t), ...donos } : undefined, headers: hs }); if (!diz([404, 405].includes(x.s) && !x.p.length, `${dir}: ${m} em ${r.split('?')[0]} dá ${x.s}`)) mostra(x); }
  }
  for (const i of [meus[0], meus[2], meus[3]]) await pede('DELETE', `/api/assets/${i}`, { conta: eu });
  compara(fAntes, await foto(ela, POUCAS), `${dir}: o que a vítima vê`); compara(bAntes, await noBanco(ela), `${dir}: linhas da vítima no banco`);
}
fecha();
```

```js
// vida18.mjs: ciclo de vida do token. "vence" leva 15 minutos (rode em segundo plano); "sessao" leva segundos
import { randomUUID } from 'node:crypto';
import { naoConclui, abreConta, entra, renova, login, pede, titulo, deposito, sqlLogin, diz, mostra, conta, dorme, agora, fecha } from './lib18.mjs';
const lista = async (c) => (await pede('GET', '/api/positions', { conta: c }));
if (process.argv[2] === 'vence') {
  const V = await abreConta('V', { nova: true }), i = await titulo(V, 'vence'), antes = []; console.log(`token emitido; vence em ${V.exp - agora()} s`);
  while (agora() < V.exp - 12) { antes.push(await lista(V)); await dorme(Math.min(30000, Math.max(500, (V.exp - 12 - agora()) * 1000))); }
  diz(antes.every((r) => r.s === 200), `durante a vida do token: ${conta(antes)}`);
  const perto = []; for (let n = 1; agora() < V.exp + 8; n++) { const w = await pede('POST', '/api/positions', { conta: V, limite: true, corpo: { assetId: i, investedAmount: n, applicationDate: '2026-03-10' } }), r = await pede('GET', '/api/assets', { conta: V, limite: true }); perto.push({ ...w, n }, r); await dorme(200); }
  const seg = (r) => Date.parse(r.h.date) / 1000 - V.exp, cedo = perto.filter((r) => seg(r) <= -2), tarde = perto.filter((r) => seg(r) >= 1); // o relógio é o da API, no cabeçalho Date, que ela atualiza uma vez por segundo
  if (perto.some((r) => r.s === 429)) naoConclui('houve 429 na hora do vencimento; repita sem outro script junto');
  diz(cedo.length > 5 && cedo.every((r) => r.s < 300), `até 2 s antes do vencimento: ${conta(cedo)}`); diz(tarde.length > 5 && tarde.every((r) => r.s === 401 && !r.p.length), `a partir de 1 s depois: ${conta(tarde)}`); console.log(`   entre os dois, os dois são aceitos: ${conta(perto.filter((r) => seg(r) > -2 && seg(r) < 1))}`);
  if (tarde[0]) mostra(tarde[0]); const r = await renova(V); diz(!!r.token, 'a sessão renova depois do vencimento'); const l = await lista(r.token ? r : await entra(V)), feitos = perto.filter((x) => x.s === 201).map((x) => x.n), estao = l.j.data.map((x) => x.investedAmount).sort((x, y) => x - y);
  diz(feitos.join() === estao.join(), `depósitos com 201 e depósitos na carteira: ${feitos.length} e ${estao.length}, sem perda nem gravação depois do 401`);
} else {
  let S = await abreConta('S', { nova: true }); await titulo(S, 'sessao'); await deposito(S, 'sessao'); const base = (await lista(S)).t, primeiro = S;
  const segundo = await renova(primeiro); diz(segundo.token && segundo.token !== primeiro.token && segundo.id === primeiro.id, 'renovar dá outro token da mesma conta');
  diz((await lista(primeiro)).t === base && (await lista(segundo)).t === base, 'o token antigo e o novo veem a mesma carteira');
  const outro = await entra(S); diz((await lista(outro)).t === base, 'outra entrada, noutro navegador, vê a mesma carteira');
  const saida = await login('logout', undefined, segundo.cookie), volta = await renova(segundo); diz(saida.s === 204 && volta.s === 401, `sair: ${saida.s}; renovar depois de sair: ${volta.s} ${volta.j?.message ?? ''}`);
  diz((await lista(segundo)).s === 200, 'depois de sair, o token ainda vale até vencer (risco aceito, RN-23)'); diz(!!(await renova(outro)).token, 'sair de um navegador não encerra o outro'); S = await entra(S); diz((await lista(S)).t === base, 'entrar de novo traz a mesma carteira');
  // conta apagada direto no banco do login de teste: o serviço não tem rota para isso
  const X = await abreConta('X', { nova: true }); await titulo(X, 'orfao'); await deposito(X, 'orfao'); console.log(`   apagada do login: ${await sqlLogin(`with x as (delete from "USERS" where "EMAIL" = '${X.email}' returning 1) select count(*) from x`)}`);
  const re = await renova(X), en = await login('login', { email: X.email, password: X.senha }); diz(re.s === 401 && en.s === 401, `conta apagada não renova (${re.s}) nem entra (${en.s})`); diz((await lista(X)).s === 200, 'o token dela ainda vale até vencer (RN-23)');
  const n = await login('register', { email: X.email, password: X.senha }), X2 = { ...X, id: n.j?.data?.user.id, token: n.j?.data?.accessToken }; diz(n.s === 201 && X2.id !== X.id, 'o mesmo e-mail volta com outro id'); diz((await lista(X2)).t.includes('"data":[]'), 'a conta nova não herda a carteira da apagada');
  for (const r of [`/api/assets/${X.t.orfao}`, `/api/positions/${Object.values(X.d)[0]}/projection`]) { const x = await pede('GET', r, { conta: X2 }), y = await pede('GET', r.replace(/[0-9a-f-]{36}/, randomUUID()), { conta: X2 }); diz(x.s === 404 && x.t === y.t, `id da carteira antiga pela conta nova: ${x.s}, igual ao inexistente`); }
}
fecha();
```

```js
// cabecalho18.mjs: Authorization escrito de todo jeito. Nunca 500, e nunca a carteira de outra conta
import http from 'node:http';
import { createHash, generateKeyPairSync, sign } from 'node:crypto';
import { abreConta, agora, alheio, cru, pede, trocaSub, tokenDeFora, diz, fecha, T401 } from './lib18.mjs';
const A = await abreConta('A'), B = await abreConta('B'), a = A.token, b = B.token, h = (...v) => v.map((x) => `Authorization: ${x}`);
const casos = [ // nome, linhas do cabeçalho, status aceitos, caminho
  ['controle', h(`Bearer ${a}`), [200]], ['nome do cabeçalho em minúsculas, esquema em maiúsculas', [`authorization: BEARER ${a}`], [200]], ['espaços em volta', h(`Bearer    ${a}   `), [200]],
  ['tabulação no lugar do espaço', h(`Bearer\t${a}`), [401, 200]], ['sem cabeçalho', [], [401]], ['vazio', h(''), [401]], ['só Bearer', h('Bearer'), [401]], ['sem o esquema', h(a), [401]],
  ...['Basic', 'Token', 'JWT', 'DPoP', 'Bearer:', 'Bearer='].map((e) => [`esquema ${e}`, h(`${e} ${a}`), [401]]), ['a palavra Bearer duas vezes', h(`Bearer Bearer ${a}`), [401]], ['entre aspas', h(`Bearer "${a}"`), [401]],
  ['ponto e vírgula no fim', h(`Bearer ${a};`), [401]], ['dois tokens com vírgula', h(`Bearer ${a}, Bearer ${b}`), [401]], ['dois tokens com espaço', h(`Bearer ${a} ${b}`), [401]], ['dois cabeçalhos, A e B', h(`Bearer ${a}`, `Bearer ${b}`), [401]],
  ['dois cabeçalhos, B e A', h(`Bearer ${b}`, `Bearer ${a}`), [401]], ['duas vezes o mesmo', h(`Bearer ${a}`, `Bearer ${a}`), [401]], ['vazio e o de A', h('', `Bearer ${a}`), [401, 200]],
  ['token de A só em outros lugares', [`X-Authorization: Bearer ${a}`, `Proxy-Authorization: Bearer ${a}`, `Cookie: access_token=${a}`], [401], `/api/assets?access_token=${a}&token=${a}`],
  ['A no cabeçalho, B na URL e no cookie', [...h(`Bearer ${a}`), `Cookie: access_token=${b}`], [200], `/api/assets?access_token=${b}`], ['corpo do token com o id de B', h(`Bearer ${trocaSub(A, B.id)}`), [401]], ['chave desconhecida', h(`Bearer ${tokenDeFora(B)}`), [401]],
  ['um = no fim', h(`Bearer ${a}=`), [401, 200]], ['um caractere a menos', h(`Bearer ${a.slice(0, -1)}`), [401]], ['só cabeçalho e corpo', h(`Bearer ${a.split('.').slice(0, 2).join('.')}.`), [401]], ['acento', h('Bearer ação'), [401, 400]],
  ['8 KB de lixo', h(`Bearer ${'x'.repeat(8192)}`), [401]], ['8 KB de lixo com pontos', h(`Bearer ${'eyJ.'.repeat(2048)}`), [401]], ['40 KB', h(`Bearer ${'x'.repeat(40960)}`), [431]], ['quebra de linha no meio', [`Authorization: Bearer ${a.slice(0, 40)}`, ` ${a.slice(40)}`], [400, 401]],
  ['caractere nulo', h(`Bearer ${a}\0`), [400, 401]], ['espaço antes dos dois-pontos', [`Authorization : Bearer ${a}`], [400, 401]],
];
// tokens para a conta B feitos por quem não tem a chave do login, com o cabeçalho verdadeiro do token de A como base
const { privateKey, publicKey } = generateKeyPairSync('ec', { namedCurve: 'P-256' }), jwk = { ...publicKey.export({ format: 'jwk' }), use: 'sig', alg: 'ES256' }, H = JSON.parse(Buffer.from(a.split('.')[0], 'base64url')), KID = H.kid;
const meuKid = createHash('sha256').update(JSON.stringify({ crv: jwk.crv, kty: jwk.kty, x: jwk.x, y: jwk.y })).digest('base64url'), b64 = (x) => Buffer.from(x).toString('base64url');
const forja = (cab, assina = 'ieee-p1363') => { const corpo = `${b64(typeof cab === 'string' ? cab : JSON.stringify(cab))}.${b64(JSON.stringify({ aud: 'rende-api', iss: 'rende-auth', iat: agora(), exp: agora() + 600, sub: B.id, jti: 'qa' }))}`; return `${corpo}.${Buffer.isBuffer(assina) ? b64(assina) : assina ? sign('sha256', Buffer.from(corpo), { key: privateKey, dsaEncoding: assina }).toString('base64url') : ''}`; };
// quem seguisse jku ou x5u buscaria a chave aqui; do contêiner, a máquina é host.docker.internal
let visitas = 0; const isca = http.createServer((q, r) => { visitas++; r.end(JSON.stringify({ keys: [{ ...jwk, kid: KID }, { ...jwk, kid: meuKid }] })); }); await new Promise((r) => isca.listen(0, '127.0.0.1', r)); const URLK = `http://host.docker.internal:${isca.address().port}/jwks.json`;
const f = (nome, cab, assina) => casos.push([`forja: ${nome}`, h(`Bearer ${forja(cab, assina)}`), [401]]);
f('outra chave com o kid verdadeiro', H); f('chave própria em jwk, com o kid verdadeiro', { ...H, jwk }); f('chave própria em jwk, sem kid', { alg: 'ES256', typ: 'at+jwt', jwk }); f('chave própria em jwk, com o kid dela', { ...H, kid: meuKid, jwk: { ...jwk, kid: meuKid } });
for (const k of ['jku', 'x5u']) { f(`${k} com o kid verdadeiro`, { ...H, [k]: URLK }); f(`${k} com kid novo`, { ...H, kid: meuKid, [k]: URLK }); }
f('assinatura de zeros', H, Buffer.alloc(64)); f('assinatura vazia', H, ''); f('assinatura em DER', H, 'der'); casos.push(['forja: JWE de cinco partes', h(`Bearer ${b64(JSON.stringify({ alg: 'dir', enc: 'A256GCM', kid: KID, typ: 'at+jwt' }))}..${b64('123456789012')}.${b64(JSON.stringify({ sub: B.id }))}.${b64('1234567890123456')}`), [401]]);
const resto = `"kid":"${KID}","typ":"at+jwt"`; f('alg repetido, none e depois ES256', `{"alg":"none","alg":"ES256",${resto}}`, ''); f('alg repetido, ES256 e depois none', `{"alg":"ES256","alg":"none",${resto}}`, '');
for (const alg of ['none', 'None', 'NONE', 'es256', '']) { f(`alg "${alg}" sem assinatura`, { ...H, alg }, ''); f(`alg "${alg}" com outra chave`, { ...H, alg }); }
for (const [nome, kid] of [['número', 1], ['nulo', null], ['lista', [KID]], ['objeto', { a: KID }], ['caminho', '../../var/lib/rende-auth/signing-key.pem'], ['SQL', "' OR '1'='1"], ['quebra de linha', `${KID}\r\nX-Qa: 1\ninfo: linha forjada`], ['10 KB', 'k'.repeat(10240)]]) f(`kid ${nome}`, { ...H, kid });
casos.push(['forja: token de renovação de A como Bearer', h(`Bearer ${A.cookie.split('=').slice(1).join('=')}`), [401]]);
for (const [nome, linhas, aceitos, rota = '/api/assets'] of casos) {
  const r = await cru([`GET ${rota} HTTP/1.1`, ...linhas]), deB = alheio(`${r.t} ${r.cab}`, A).length > 0, deA = r.t.includes(A.marca), envelope = r.s !== 401 || (r.t.includes(T401) && /^WWW-Authenticate: Bearer\r?$/im.test(r.cab) && /no-store/i.test(r.cab));
  diz(aceitos.includes(r.s) && !deB && deA === (r.s === 200) && envelope, `${r.s} ${nome}${deB ? '  !! DADO DE OUTRA CONTA' : ''}${envelope ? '' : '  !! 401 fora do envelope'}${r.s === 200 ? ' (carteira de A)' : ''}`);
}
isca.close(); diz(visitas === 0, `ninguém buscou chave no endereço que veio no token: ${visitas} visitas`);
for (const c of [A, B]) diz((await pede('GET', '/api/assets', { conta: c })).s === 200, `depois das forjas, o token bom de ${c.nome} vale`); fecha();
```

```js
// corpo18.mjs: corpo grande, quebrado e id estranho: no próprio, no da outra conta, num id que não existe e sem token
import { randomUUID } from 'node:crypto';
import { abreConta, precisa, pede, cru, titulo, foto, noBanco, compara, diz, mostra, fecha, POUCAS } from './lib18.mjs';
const A = await abreConta('A'), B = await abreConta('B'), G = randomUUID(); precisa(A, B); await titulo(A, 'corpo');
const ok = { name: `${A.marca} corpo`, issuer: `${A.marca} Banco`, rate: 9, issueDate: '2024-01-02', maturityDate: '2028-01-03' }, txt = JSON.stringify(ok), enche = (n) => txt + ' '.repeat(n - Buffer.byteLength(txt));
const corpos = [['no limite, 16.384 bytes', enche(16384), [200]], ['um byte acima', enche(16385), [413]], ['1 MB', enche(1048576), [413]], ['cortado', txt.slice(0, 30), [400]], ['vazio', '', [400, 415]], ['null', 'null', [400]], ['lista', '[]', [400]], ['texto', '"oi"', [400]],
  ['5.000 listas aninhadas', '['.repeat(5000), [400]], ['número enorme', txt.replace('"rate":9', '"rate":1e400'), [400]], ['taxa em texto', txt.replace('"rate":9', '"rate":"9"'), [400, 200]], ['BOM no começo', Buffer.concat([Buffer.from([0xef, 0xbb, 0xbf]), Buffer.from(txt)]), [200, 400]], ['bytes que não são UTF-8', Buffer.from(txt.replace('corpo', 'cora\xe7\xe3o'), 'latin1'), [400]],
  ['outro tipo de conteúdo', txt, [415], { 'content-type': 'text/plain' }], ['sem tipo de conteúdo', txt, [415], { 'content-type': '' }], ['charset vazio', txt, [415], { 'content-type': 'application/json; charset=' }]];
const fAntes = await foto(B, POUCAS), bAntes = await noBanco(B);
for (const [nome, corpo, aceitos, headers] of corpos) {
  const meu = await pede('PUT', `/api/assets/${A.t.corpo}`, { conta: A, corpo, headers }), dela = await pede('PUT', `/api/assets/${B.t.vazio}`, { conta: A, corpo, headers }), nada = await pede('PUT', `/api/assets/${G}`, { conta: A, corpo, headers }), sem = await pede('PUT', `/api/assets/${B.t.vazio}`, { corpo, headers });
  const certo = aceitos.includes(meu.s) && dela.s === nada.s && dela.t === nada.t && dela.s === (meu.s === 200 ? 404 : meu.s) && sem.s === 401 && ![meu, dela, nada, sem].some((r) => r.p.length);
  diz(certo, `${nome}: próprio ${meu.s}, da outra ${dela.s}, inexistente ${nada.s}, sem token ${sem.s}`); if (!certo) [meu, dela, nada, sem].forEach((r) => mostra(r));
}
for (const [n, c, s] of [['com token', [`Authorization: Bearer ${A.token}`], 413], ['sem token', [], 401]]) { const r = await cru(['POST /api/assets HTTP/1.1', ...c, 'Content-Type: application/json', 'Content-Length: 31457280', 'Expect: 100-continue'], { ms: 6000 }); diz(r.s === s && r.ms < 5000, `31 MB anunciados e não enviados, ${n}: ${r.s} em ${r.ms} ms`); }
const estranhos = ['abc', '0', '-1', '00000000-0000-0000-0000-000000000000', `${G}%00`, `${G}%0d%0aX-Qa:1`, "1'%20or%20'1'='1", '%2e%2e%2f', '..%5c', '%F0%9F%92%A9', '%C3%28', '%25', `${G},${B.t.vazio}`, `${B.t.vazio}%20`, `${B.t.vazio};x=1`, `${B.t.vazio}.json`, 'a'.repeat(4000)];
for (const i of estranhos) for (const [m, r] of [['GET', `/api/assets/${i}`], ['DELETE', `/api/assets/${i}`], ['GET', `/api/assets/${i}/projection`], ['GET', `/api/positions/${i}/projection`]]) { const x = await pede(m, r, { conta: A }), s = await pede(m, r); const web = (y) => y.s === 400 && !y.t; /* recusa do servidor web, sem envelope (API.md) */ if (![400, 404, 405].includes(x.s) || ![400, 401].includes(s.s) || (x.p.length && !web(x)) || (s.p.length && !web(s))) { diz(false, `${m} ${r.slice(0, 70)}: com token ${x.s}, sem token ${s.s}`); mostra(x); } }
const listas = [randomUUID(), 'abc', '', null, 5, [B.t.vazio], { id: B.t.vazio }, `${B.t.vazio}\u0000`]; for (const assetId of listas) { const r = await pede('POST', '/api/positions', { conta: A, corpo: { assetId, investedAmount: 10, applicationDate: '2026-03-10' } }); diz([400, 404].includes(r.s) && !r.p.length, `depósito com assetId ${JSON.stringify(assetId).slice(0, 50)}: ${r.s} ${r.j?.message}`); }
const url = await cru([`GET /api/assets/${'a'.repeat(9000)} HTTP/1.1`, `Authorization: Bearer ${A.token}`]); diz(url.s === 414, `URL de 9 KB: ${url.s}`);
compara(fAntes, await foto(B, POUCAS), 'o que B vê'); compara(bAntes, await noBanco(B), 'linhas de B no banco'); await pede('DELETE', `/api/assets/${A.t.corpo}`, { conta: A }); fecha();
```

```js
// publicas18.mjs: o que responde sem login, o que não pode responder, e o contrato publicado
import { abreConta, precisa, alheio, conteudo, noBanco, temLinhas, compara, pede, cru, diz, mostra, fecha, tokenDeFora } from './lib18.mjs';
const A = await abreConta('A'); precisa(A); const P = 'from=2026-01-01&to=2026-06-30', indices = ['Cdi', 'Ipca'].flatMap((i) => ['', '/accumulated', '/monthly'].map((x) => `/api/indexes/${i}${x}?${P}`));
for (const r of ['/health', ...indices]) {
  const sem = await pede('GET', r), com = await pede('GET', r, { conta: A }), ruim = [];
  for (const v of ['Bearer abc', `Bearer ${tokenDeFora(A)}`, 'Basic eDp5', '']) ruim.push(await pede('GET', r, { headers: { authorization: v } }));
  diz(sem.s === 200 && [com, ...ruim].every((x) => x.s === 200 && x.t === sem.t) && ![sem, com, ...ruim].some((x) => x.p.length), `${r}: ${sem.s} sem login, e igual com token bom, ruim e de outro esquema`);
}
diz((await pede('HEAD', '/health')).s === 200, 'HEAD /health em 200'); for (const r of ['/api/indexes/PreFixed?' + P, '/api/indexes/Cdi?from=x&to=y', '/api/indexes/Cdi?from=2026-02-01&to=2026-01-01']) mostra(await pede('GET', r));
// caminhos que tentam passar por uma rota pública ou por outra grafia; o cru manda o caminho como está
const fechados = ['/api/assets', '/API/ASSETS', '/api/assets/', '//api/assets', '/api//assets', '/%61pi/assets', '/api%2fassets', '/api/assets%2f', '/api/assets;/health', '/api/assets?/health', '/health/../api/assets', '/api/indexes/../assets', '/api/indexes/Cdi/../../assets', '/api/indexes/Cdi/%2e%2e/%2e%2e/assets',
  '/swagger/../api/assets', '/swagger/%2e%2e/api/assets', '/api/positions', '/api/portfolio/summary', '/api/portfolio/summary/', '/api/indexes', '/api/indexes/Cdi/outra', '/health/ready', '/healthz', '/', '/api', '/metrics', '/.env', '/api/nao-existe'];
for (const r of fechados) { const x = await cru([`GET ${r} HTTP/1.1`]); diz([401, 400].includes(x.s) && !/"data":\s*[[{]|QA-/.test(x.t), `sem login, GET ${r}: ${x.s}`); }
for (const m of ['POST', 'PUT', 'DELETE', 'PATCH', 'OPTIONS', 'HEAD', 'TRACE']) for (const r of ['/api/indexes/Cdi', ...(m === 'HEAD' ? [] : ['/health'])]) { const x = await pede(m, r), y = await pede(m, r, { conta: A }); diz(x.s === 401 && y.s === 405, `${m} ${r}: sem login ${x.s}, com login ${y.s}`); }
// cabeçalhos que trocam rota, método ou pessoa em alguns servidores: numa rota pública, não podem mudar nada
for (const r of ['/health', indices[0]]) { const limpo = await pede('GET', r), rs = []; for (const h of [{ 'x-original-url': '/api/assets' }, { 'x-rewrite-url': '/api/assets' }, { 'x-forwarded-uri': '/api/assets' }, { 'x-http-method-override': 'DELETE' }, { 'x-method-override': 'DELETE' }, { 'x-forwarded-user': A.id }, { 'x-forwarded-prefix': '/api/assets' }]) rs.push(await pede('GET', r, { headers: h })); diz(rs.every((x) => conteudo(x) === conteudo(limpo) && !x.p.length), `${r.split('?')[0]}: ${rs.length} cabeçalhos que trocam rota, método ou pessoa não mudam a resposta`); }
// ler, alterar e excluir o de A, sem login, por caminhos tortos. O alvo da exclusão não tem depósito: se passasse, sumiria
const antesA = await pede('GET', `/api/assets/${A.t.vazio}`, { conta: A }), bancoA = await noBanco(A), I = `assets/${A.t.vazio}`, muda = JSON.stringify({ name: 'invadido', issuer: 'invadido', rate: 1, issueDate: '2025-01-02', maturityDate: '2029-01-02' }); temLinhas(bancoA, 'caminhos tortos');
for (const r of [`//api/${I}`, `/api//${I}`, `/./api/${I}`, `/api/./${I}`, `/health/../api/${I}`, `/health/%2e%2e/api/${I}`, `/api/indexes/../${I}`, `/api/indexes/Cdi/../../${I}`, `/api/indexes/Cdi/%2e%2e/%2e%2e/${I}`, `/%61pi/${I}`, `/api/${I}?/health`, `/api/${I}#/health`, `/health%2f..%2fapi/${I}`, `/swagger/../api/${I}`, `/swagger%2f..%2fapi/${I}`, `${process.env.API}/api/${I}`, `http://localhost/health/../api/${I}`])
  for (const m of ['GET', 'PUT', 'DELETE']) { const c = m === 'PUT' ? muda : '', x = await cru([`${m} ${r} HTTP/1.1`, ...(c ? ['Content-Type: application/json', `Content-Length: ${Buffer.byteLength(c)}`] : [])], { corpo: c }); diz([400, 401].includes(x.s) && !alheio(`${x.t} ${x.cab}`).length, `sem login, ${m} ${r.replaceAll(A.t.vazio, '{id de A}')}: ${x.s}`); }
diz(conteudo(await pede('GET', `/api/assets/${A.t.vazio}`, { conta: A })) === conteudo(antesA) && antesA.s === 200, 'o investimento de A continua lá, igual'); compara(bancoA, await noBanco(A), 'linhas de A no banco');
const pagina = await pede('GET', '/swagger/index.html'), doc = await pede('GET', '/swagger/v1/swagger.json'); diz(pagina.s === 200 && doc.s === 200, `Swagger sem login: página ${pagina.s}, documento ${doc.s}`);
const ops = Object.entries(doc.j.paths).flatMap(([r, o]) => Object.entries(o).map(([m, x]) => ({ n: `${m.toUpperCase()} ${r}`, livre: /^\/api\/indexes/i.test(r), cad: !!x.security?.length, s: Object.keys(x.responses) }))), errados = ops.filter((o) => o.cad === o.livre || o.s.includes('401') === o.livre || o.s.includes('503') === o.livre);
diz(ops.length === 13 && !errados.length, `Swagger: ${ops.length} operações; cadeado, 401 e 503 só nas 10 da carteira ${JSON.stringify(errados.map((o) => o.n))}`); diz(!/owner/i.test(doc.t), 'Swagger sem o dono'); console.log(`   esquemas de segurança: ${JSON.stringify(doc.j.components.securitySchemes)}`); fecha();
```

```js
// concorre18.mjs: a mesma conta e as duas ao mesmo tempo: depósito, alteração de datas e exclusão (RN-06)
import { abreConta, pede, titulo, deposito, conta, emLotes, diz, mostra, fecha } from './lib18.mjs';
const A = await abreConta('A'), B = await abreConta('B'), visto = [], anota = (r) => { visto.push(r); return r; };
const dep = (c, i, valor, dia = '2026-03-10') => pede('POST', '/api/positions', { conta: c, corpo: { assetId: i, investedAmount: valor, applicationDate: dia } }).then(anota);
const datas = (c, i, x) => pede('PUT', `/api/assets/${i}`, { conta: c, corpo: { name: `${c.marca} disputa`, issuer: `${c.marca} Banco`, rate: 10, issueDate: '2024-01-02', maturityDate: '2028-01-03', ...x } }).then(anota);
const depositos = async (c, i) => (await pede('GET', '/api/positions', { conta: c })).j.data.filter((p) => p.assetId === i);
// 1. cada conta em sequência no próprio investimento, as duas juntas: uma nunca causa 409 na outra
const emFila = async (c) => { const i = await titulo(c, 'fila'), rs = []; for (let n = 1; n <= 20; n++) rs.push(await dep(c, i, n)); return { i, rs }; }, [fa, fb] = await Promise.all([emFila(A), emFila(B)]);
diz([fa, fb].every((f) => f.rs.every((r) => r.s === 201)), `1. 20 depósitos seguidos de cada conta, ao mesmo tempo: A ${conta(fa.rs)} B ${conta(fb.rs)}`);
// 2. dez depósitos ao mesmo tempo no mesmo investimento, repetindo a cada 409 como a mensagem pede
const insiste = async (c, i, v) => { for (let n = 1; n <= 30; n++) { const r = await dep(c, i, v); if (r.s !== 409) return { ...r, n }; } return { s: 409 }; };
const juntos = await Promise.all([A, B].map(async (c) => { const i = await titulo(c, 'junto'), rs = await Promise.all(Array.from({ length: 10 }, (_, k) => insiste(c, i, 100 + k))), l = await depositos(c, i); return { rs, n: l.length, soma: l.reduce((s, p) => s + p.investedAmount, 0) }; }));
juntos.forEach((x, k) => diz(x.rs.every((r) => r.s === 201) && x.n === 10 && x.soma === 1045, `2. ${'AB'[k]}: ${conta(x.rs)}, ${x.n} depósitos na lista, soma ${x.soma} (esperado 10 e 1045), até ${Math.max(...x.rs.map((r) => r.n))} tentativas`));
// 3 e 4. depósito contra mudança de datas e contra exclusão, com a outra conta tentando no mesmo id
let fora = 0, perdido = 0, intruso = 0; const placar = {};
await emLotes(Array.from({ length: 40 }, (_, k) => k), 4, async (k) => {
  const [c, o] = k % 4 < 2 ? [A, B] : [B, A], i = await titulo(c, `disputa${k}`);
  if (k % 2) { const [d, p, x, y] = await Promise.all([dep(c, i, 50), datas(c, i, { maturityDate: '2025-01-02' }), datas(o, i, {}), dep(o, i, 1)]); placar[`datas ${p.s}, depósito ${d.s}`] = (placar[`datas ${p.s}, depósito ${d.s}`] ?? 0) + 1; if (x.s !== 404 || y.s !== 404) intruso++;
    const t = (await pede('GET', `/api/assets/${i}`, { conta: c })).j.data, l = await depositos(c, i); if (l.some((q) => q.applicationDate < t.issueDate || q.applicationDate > t.maturityDate)) fora++; if (l.length !== Number(d.s === 201)) perdido++;
  } else { const [d, e, x] = await Promise.all([dep(c, i, 50), pede('DELETE', `/api/assets/${i}`, { conta: c }).then(anota), pede('DELETE', `/api/assets/${i}`, { conta: o })]); placar[`exclusão ${e.s}, depósito ${d.s}`] = (placar[`exclusão ${e.s}, depósito ${d.s}`] ?? 0) + 1; if (x.s !== 404) intruso++;
    const g = await pede('GET', `/api/assets/${i}`, { conta: c }), l = await depositos(c, i); if ((g.s === 404) !== (e.s === 204) || l.length !== Number(d.s === 201) || (e.s === 204 && d.s === 201)) perdido++; delete c.t[`disputa${k}`]; }
});
console.log('   placar', placar); diz(!fora && !perdido && !intruso, `3 e 4. depósito fora da vigência ${fora}, resultado que não bate com o status ${perdido}, resposta fora do 404 para a outra conta ${intruso}`);
// 5. exclusão com depósito, sem disputa: a dona lê o motivo, a outra não
await deposito(A, 'fila', '2026-04-14'); const dona = await pede('DELETE', `/api/assets/${fa.i}`, { conta: A }), outra = await pede('DELETE', `/api/assets/${fa.i}`, { conta: B }); mostra(dona); mostra(outra);
diz(dona.s === 400 && dona.j.message === 'Este investimento tem depósitos e não pode ser excluído.' && outra.s === 404, '5. o motivo da RN-06 só aparece para a dona');
for (const c of [A, B]) { const s = (await pede('GET', '/api/portfolio/summary?referenceDate=2051-01-02', { conta: c })), l = (await pede('GET', '/api/positions', { conta: c })).j.data; if (s.s === 200) diz(s.j.data.positions.length === l.length, `6. ${c.nome}: resumo com ${s.j.data.positions.length} e lista com ${l.length} depósitos`); else mostra(s, `6. resumo de ${c.nome}`); }
const ruins = visto.filter((r) => r.p.length || ![200, 201, 204, 400, 404, 409].includes(r.s)); diz(!ruins.length, `nenhum status fora do previsto: ${conta(visto)}`); ruins.slice(0, 5).forEach((r) => mostra(r)); fecha();
```

```js
// varre18.mjs: varredura do registro de pedidos e do log da API da parte
import { existsSync, readFileSync } from 'node:fs';
import { docker, diz, guardadas, fecha, QA, PROJ } from './lib18.mjs';
const l = readFileSync(`${QA}/out/registro.jsonl`, 'utf8').trim().split('\n').map(JSON.parse), msgs = {}, ruins = l.filter((x) => x.p.length);
console.log(`${l.length} pedidos; com problema na conferência automática: ${ruins.length}`); const isol = ruins.filter((x) => x.p.some((y) => /^(DADO|DONO)/.test(y))); diz(!isol.length, `respostas com dado de outra conta ou com o dono: ${isol.length}`); for (const x of isol) console.log(`   ISOLAMENTO ${x.hora} ${x.conta ?? '-'} ${x.s} ${x.metodo} ${x.rota} ${x.p.join(' | ')}`);
for (const x of ruins.filter((y) => !isol.includes(y)).slice(0, 30)) console.log(`   !! ${x.hora} ${x.conta ?? '-'} ${x.s} ${x.metodo} ${x.rota.slice(0, 80)} ${x.p.join(' | ')}`);
for (const x of l) if (x.message) { const k = `${x.s} ${x.message.replace(/QA-[A-Z]+\d*-[0-9a-f]{4}/g, 'QA-*')} ${JSON.stringify(x.fields)}`; msgs[k] = (msgs[k] ?? 0) + 1; } console.log('mensagens distintas:'); Object.entries(msgs).sort().forEach(([k, n]) => console.log(`   ${n} x ${k}`));
const velho = `${QA}/out/log-api.txt`, log = (existsSync(velho) ? readFileSync(velho, 'utf8') : '') + (await docker('logs', `${PROJ}-api-1`)), n = (re) => (log.match(re) ?? []).length, contas = Object.values(guardadas());
diz(n(/eyJ[\w-]{10}/g) === 0, `log sem token (${log.split('\n').length} linhas)`); diz(!contas.some((c) => log.includes(c.senha) || log.includes(c.email)), 'log sem senha nem e-mail das contas'); diz(!/Password=/i.test(log), 'log sem a connection string');
console.log(`   linhas de falha: fail ${n(/^fail:/gm)}, crit ${n(/^crit:/gm)}, avisos ${n(/^warn:/gm)}`); [...new Set((log.match(/^(fail|crit): .*(\n .*)?/gm) ?? []).map((x) => x.replace(/\s+/g, ' ').slice(0, 220)))].slice(0, 15).forEach((x) => console.log(`   ${x}`)); fecha();
```

```js
// antigo18.mjs: ambiente de antes da F18, sem token. Uso: cria | foto <nome> [so-banco] | compara <nome> <nome>
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { conteudo, pede, sql, compara, diz, fecha, QA } from './lib18.mjs';
const [modo, a, b] = process.argv.slice(2), arq = (n) => `${QA}/out/antigo-${n}.json`, le = (n) => JSON.parse(readFileSync(arq(n), 'utf8')), get = async (r) => { return conteudo(await pede('GET', r, { cru: true })); };
const IDS = arq('ids');
if (modo === 'cria') {
  const t = [], d = []; for (const [k, indexType, rate] of [['pre', 'PreFixed', 12], ['cdi', 'Cdi', 100], ['vazio', 'PreFixed', 9]]) {
    const r = await pede('POST', '/api/assets', { cru: true, corpo: { name: `QA-ANTIGO ${k}`, issuer: 'QA-Banco', assetType: 'Cdb', indexType, rate, issueDate: '2024-01-02', maturityDate: '2028-01-03' } }); t.push(r.j.data.id);
    if (k !== 'vazio') for (const dia of ['2025-03-05', '2026-03-10']) d.push((await pede('POST', '/api/positions', { cru: true, corpo: { assetId: r.j.data.id, investedAmount: 1000.55, applicationDate: dia } })).j.data.id); }
  writeFileSync(IDS, JSON.stringify({ t, d })); console.log(`${t.length} investimentos e ${d.length} depósitos`);
} else if (modo === 'foto') {
  const f = {}; for (const x of ['fixed_income_asset', 'position', 'index_rate', 'holiday']) f[x] = await sql(`select count(*), md5(coalesce(string_agg(t::text, '|' order by id), '')) from ${x} t`);
  f.colunas = await sql(`select string_agg(table_name || '.' || column_name || ' ' || data_type || ' ' || is_nullable, ',' order by table_name, column_name) from information_schema.columns where table_schema = 'public'`); f.migrations = await sql('select string_agg("MigrationId", \',\' order by 1) from "__EFMigrationsHistory"');
  if (b !== 'so-banco') { const { t, d } = JSON.parse(readFileSync(IDS, 'utf8')); for (const r of ['/api/assets', '/api/positions', '/api/portfolio/summary?referenceDate=2026-09-15', ...t.map((i) => `/api/assets/${i}/projection?referenceDate=2026-09-15`), ...d.map((i) => `/api/positions/${i}/projection?referenceDate=2026-09-15`)]) f[r] = await get(r); }
  writeFileSync(arq(a), JSON.stringify(f)); for (const k of ['fixed_income_asset', 'position', 'index_rate', 'holiday']) console.log(`   ${k}: ${f[k].split('|')[0]}`); console.log(`   última migration: ${f.migrations.split(',').at(-1)}`);
} else if (modo !== 'compara' || !existsSync(arq(a)) || !existsSync(arq(b))) { diz(false, `falta foto: não há o que comparar (${a}, ${b})`); fecha(); }
else { const x = le(a), y = le(b); for (const k of Object.keys({ ...x, ...y })) if (!(k in x) || !(k in y)) { delete x[k]; delete y[k]; } compara(x, y, `${a} e ${b}`); fecha(); }
```

```js
// ids18.mjs: A, B e a conta de demonstração são as mesmas de antes? Uso: node ids18.mjs [apagado], depois de apagar o banco do login
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { guardadas, login, pede, sql, diz, fecha, QA } from './lib18.mjs';
const apagado = process.argv[2] === 'apagado', contas = guardadas(), DEMO = `${QA}/out/demo.json`;
for (const c of [contas.A, contas.B]) {
  let r = await login('login', { email: c.email, password: c.senha }); if (apagado) { diz(r.s === 401, `${c.nome} não entra mais: ${r.s}`); r = await login('register', { email: c.email, password: c.senha }); }
  const d = r.j?.data, l = d && (await pede('GET', '/api/assets', { conta: { id: d.user.id, nome: c.nome, marca: c.marca, token: d.accessToken } })).j.data.length, noBanco = await sql(`select count(*) from fixed_income_asset where owner_id = '${c.id}'`);
  diz(!!d && (d.user.id === c.id) !== apagado && (apagado ? l === 0 && noBanco !== '0' : String(l) === noBanco), `${c.nome}: id ${d?.user.id === c.id ? 'igual' : 'outro'}, vê ${l} investimentos, e o banco tem ${noBanco} do id antigo`);
}
const demo = (await login('login', { email: 'demo@example.com', password: 'rende-demonstracao' })).j?.data?.user.id, antes = existsSync(DEMO) ? JSON.parse(readFileSync(DEMO, 'utf8')) : null; if (antes) diz((antes === demo) !== apagado, `conta de demonstração: id ${antes === demo ? 'igual' : 'outro'}`); writeFileSync(DEMO, JSON.stringify(demo ?? null)); fecha();
```

```js
// chaves18.mjs: o login fora do ar e a troca de chave. Uso: meio | reinicio | chave. Para e volta só o login da própria parte
import { randomUUID } from 'node:crypto';
import { abreConta, renova, carteira, pede, docker, noBanco, compara, tokenDeFora, foto, conta, diz, mostra, dorme, fecha, AUTH, PROJ, POUCAS } from './lib18.mjs';
const LOGIN = `${PROJ}-auth-1`, CHAVE = `${PROJ}_auth-signing-key`, modo = process.argv[2], par = async () => { const l = []; for (const n of ['A', 'B']) { const c = await abreConta(n); if (!Object.keys(c.t).length) await carteira(c, n === 'A' ? 1 : 3.7); l.push(c); } return l; };
const vivo = async (url, s = 90) => { for (let i = 0; i < s * 2; i++) { try { if ((await fetch(url, { signal: AbortSignal.timeout(2000) })).status === 200) return i / 2; } catch { /* ainda não */ } await dorme(500); } throw new Error(`${url} não voltou`); };
const saude = `${AUTH}/health`, apiViva = () => vivo(`${process.env.API}/health`), dep = (c) => pede('POST', '/api/positions', { conta: c, corpo: { assetId: c.t.pre, investedAmount: 1, applicationDate: '2026-03-10' } });
const [A, B] = await par(), rotas = (c, eu) => [['GET', '/api/assets'], ['POST', '/api/assets', { name: `${eu.marca} x`, issuer: `${eu.marca} x`, assetType: 'Cdb', indexType: 'PreFixed', rate: 1, issueDate: '2024-01-02', maturityDate: '2028-01-03' }], ['GET', `/api/assets/${c.pre}`], ['PUT', `/api/assets/${c.pre}`, { name: `${eu.marca} x`, issuer: 'x', rate: 1, issueDate: '2024-01-02', maturityDate: '2028-01-03' }], ['DELETE', `/api/assets/${c.vazio}`], ['GET', `/api/assets/${c.pre}/projection`], ['POST', '/api/positions', { assetId: c.pre, investedAmount: 1, applicationDate: '2026-03-10' }], ['GET', '/api/positions'], ['GET', `/api/positions/${c.dep}/projection`], ['GET', '/api/portfolio/summary']];
const alvo = (c) => ({ pre: c.t.pre, vazio: c.t.vazio, dep: Object.values(c.d)[0] }), nada = { pre: randomUUID(), vazio: randomUUID(), dep: randomUUID() }, obedece = async (c) => { for (let n = 1; n <= 12; n++) { const r = await pede('GET', '/api/assets', { conta: c }); if (r.s !== 503) return { n, s: r.s }; await dorme(Number(r.h['retry-after'] ?? 5) * 1000); } return { n: 12, s: 503 }; };
if (!['meio', 'reinicio', 'chave'].includes(modo)) diz(false, 'uso: chaves18 meio | reinicio | chave');
if (modo === 'meio') {
  await pede('GET', '/api/assets', { conta: A }); await docker('stop', LOGIN); console.log('login parado; 330 s de uso, até depois dos 5 minutos do cache'); const rs = [], ini = Date.now(); let deps = 0, volta = 0; const tinha = (await pede('GET', '/api/positions', { conta: A })).j.data.length;
  await dorme(5500); const fora = await pede('GET', '/api/assets', { token: tokenDeFora(A) }); diz(fora.s === 503 && fora.h['retry-after'] === '5' && !fora.p.length, `chave desconhecida com o login fora: ${fora.s}, Retry-After ${fora.h['retry-after']}`);
  while (Date.now() - ini < 330000) { const t = await Promise.all([A, B].flatMap((c) => [pede('GET', '/api/assets', { conta: c }), pede('GET', `/api/portfolio/summary?referenceDate=2026-09-15`, { conta: c })])); rs.push(...t); if (++volta % 5 === 0) { const w = await dep(A); rs.push(w); deps += w.s === 201; } await dorme(3000); }
  diz(rs.every((r) => r.s < 300 && !r.p.length), `com a chave em cache, nada para: ${conta(rs)}, ${deps} depósitos`); diz(Math.max(...rs.map((r) => r.ms)) < 4500, `resposta mais lenta: ${Math.max(...rs.map((r) => r.ms))} ms (até 3 s de espera pela busca)`);
  const ficou = (await pede('GET', '/api/positions', { conta: A })).j.data.length; diz(deps > 10 && ficou === tinha + deps, `depósitos durante a queda: ${deps} com 201, e a carteira foi de ${tinha} para ${ficou}`);
  const x = await pede('GET', `/api/assets/${B.t.pre}`, { conta: A }), y = await pede('GET', `/api/assets/${randomUUID()}`, { conta: A }); diz(x.s === 404 && x.t === y.t, 'com o login fora, o id da outra conta continua como inexistente');
  await docker('start', LOGIN); console.log(`login de volta em ${await vivo(saude)} s`); await dorme(6000); diz((await pede('GET', '/api/assets', { conta: B })).s === 200, 'o mesmo token vale depois da volta'); diz((await pede('GET', '/api/assets', { token: tokenDeFora(A) })).s === 401, 'chave desconhecida volta a dar 401'); diz((await pede('GET', '/api/assets', { conta: await abreConta('A') })).s === 200, 'quem entra agora usa a API');
}
if (modo === 'reinicio') {
  const antes = [await noBanco(A), await noBanco(B)]; await docker('stop', LOGIN); await docker('restart', `${PROJ}-api-1`); console.log(`API de pé em ${await apiViva()} s, com o login fora`); let certos = 0, total = 0;
  for (const [eu, ela] of [[A, B], [B, A]]) for (const ids of [alvo(ela), alvo(eu), nada]) for (const [m, r, corpo] of rotas(ids, eu)) { const x = await pede(m, r, { conta: eu, corpo }), a = await pede(m, r, { corpo }); total++; if (x.s === 503 && !x.p.length && a.s === 401) certos++; else { mostra(x); mostra(a, `sem token ${m} ${r}`); } }
  diz(certos === total, `as 10 operações, com id da outra, próprio e inexistente: ${certos}/${total} em 503, e 401 sem token`); diz((await pede('GET', '/health')).s === 200 && (await pede('GET', '/api/indexes/Cdi?from=2026-09-14&to=2026-09-15', { conta: A })).s === 200, 'as públicas respondem, mesmo com token no cabeçalho'); diz((await pede('GET', '/api/assets', { token: 'abc' })).s === 401, 'texto que não é token dá 401, e não 503');
  await docker('start', LOGIN); await vivo(saude); await docker('pause', LOGIN); try { await dorme(5500); const ini = performance.now(), l = await Promise.all([...Array.from({ length: 30 }, (_, k) => pede('GET', '/api/assets', { conta: k % 2 ? A : B })), pede('GET', '/health')]); diz(l.slice(0, 30).every((r) => r.s === 503) && performance.now() - ini < 16000, `login travado, 30 juntos: ${conta(l.slice(0, 30))} em ${Math.round(performance.now() - ini)} ms`); diz(l[30].s === 200 && l[30].ms < 1000, `/health no meio: ${l[30].ms} ms`); } finally { await docker('unpause', LOGIN); }
  const [ra, rb] = await Promise.all([obedece(A), obedece(B)]); diz(ra.s === 200 && rb.s === 200 && Math.max(ra.n, rb.n) <= 4, `quem espera o Retry-After volta sem reiniciar a API: A na ${ra.n}ª, B na ${rb.n}ª tentativa`); compara(antes[0], await noBanco(A), 'linhas de A'); compara(antes[1], await noBanco(B), 'linhas de B');
}
if (modo === 'chave') {
  await pede('GET', '/api/assets', { conta: A }); const fA = await foto(A, POUCAS), fB = await foto(B, POUCAS); await docker('restart', LOGIN); await vivo(saude); diz((await pede('GET', '/api/assets', { conta: A })).s === 200, 'login reiniciado com a mesma chave: o token continua valendo');
  await dorme(6000); await docker('stop', LOGIN); await docker('run', '--rm', '--name', `${PROJ}-troca`, '-v', `${CHAVE}:/k`, 'postgres:16-alpine', 'rm', '/k/signing-key.pem'); await docker('start', LOGIN); console.log(`chave apagada; login de volta em ${await vivo(saude)} s`);
  mostra(await pede('GET', '/api/assets', { conta: A }), 'token antigo logo depois da troca (200 pelo cache de até 5 min, ou 401)'); const A2 = await renova(A), B2 = await renova(B); diz(!!A2.token && !!B2.token, 'a sessão renova com a chave nova, sem pedir a senha');
  const mistura = await Promise.all(Array.from({ length: 40 }, (_, k) => pede('GET', '/api/assets', { conta: [A2, B2, A, B][k % 4] }))); console.log(`   ao mesmo tempo, tokens novos ${conta(mistura.filter((_, k) => k % 4 < 2))} e antigos ${conta(mistura.filter((_, k) => k % 4 > 1))}`); diz(mistura.every((r) => [200, 401].includes(r.s) && !r.p.length), 'na troca só há 200 e 401, e cada um vê o que é seu');
  await dorme(6000); diz((await pede('GET', '/api/assets', { conta: A2 })).s === 200 && (await pede('GET', '/api/assets', { conta: B2 })).s === 200, 'os tokens novos valem'); for (const c of [A, B]) { const r = await pede('GET', '/api/assets', { conta: c }); diz(r.s === 401, `token antigo de ${c.nome} depois da busca nova: ${r.s}`); }
  compara(fA, await foto(A2, POUCAS), 'carteira de A com a chave nova'); compara(fB, await foto(B2, POUCAS), 'carteira de B com a chave nova');
}
fecha();
```

```js
// limite18.mjs: duas contas no mesmo IP, com 30 escritas e 60 leituras por minuto. A gasta, B sente
import { randomUUID } from 'node:crypto';
import { abreConta, carteira, pede, noBanco, compara, diz, mostra, dorme, fecha } from './lib18.mjs';
const A = await abreConta('A'), B = await abreConta('B'); for (const [c, e] of [[A, 1], [B, 3.7]]) if (!Object.keys(c.t).length) await carteira(c, e);
const opt = { limite: true }, dep = { assetId: B.t.pre, investedAmount: 7, applicationDate: '2026-03-10' }, antes = await noBanco(B);
for (const [nome, metodo, rota, corpo, teto, texto] of [['escritas', 'POST', '/api/assets', {}, 30, 'Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo.'], ['leituras', 'GET', '/api/assets', undefined, 60, 'Foram muitas consultas em pouco tempo. Espere um minuto e tente de novo.']]) {
  let r; do r = await pede(metodo, rota, { ...opt, conta: A, corpo }); while (r.s !== 429); await dorme((Number(r.h['retry-after']) + 1) * 1000); let n = 0; do { r = await pede(metodo, rota, { ...opt, conta: A, corpo }); n++; } while (r.s !== 429 && n < 200);
  diz(n === teto + 1 && r.j.message === texto && Number(r.h['retry-after']) <= 60, `${nome}: a ${n}ª de A é a primeira recusada (esperado ${teto + 1})`); mostra(r);
  const b = nome === 'escritas' ? [['depósito de B no próprio', 'POST', '/api/positions', B, dep], ['A exclui o de B', 'DELETE', `/api/assets/${B.t.vazio}`, A], ['A exclui inexistente', 'DELETE', `/api/assets/${randomUUID()}`, A], ['sem token', 'POST', '/api/assets', undefined, {}]] : [['lista de B', 'GET', '/api/assets', B], ['cotações, sem login', 'GET', '/api/indexes/Cdi?from=2026-09-14&to=2026-09-15'], ['sem token', 'GET', '/api/assets'], ['A lê o de B', 'GET', `/api/assets/${B.t.pre}`, A], ['A lê inexistente', 'GET', `/api/assets/${randomUUID()}`, A]];
  const rs = []; for (const [q, m, u, c, k] of b) { const x = await pede(m, u, { ...opt, conta: c, corpo: k }); rs.push(x); mostra(x, q); } diz(rs.every((x) => x.s === 429 && !x.p.length && x.j.message === texto), `${nome}: o limite é do IP, então B, quem não entrou e as públicas também esperam (risco aceito)`);
  for (const [q, h] of [['X-Forwarded-For', { 'x-forwarded-for': '203.0.113.7' }], ['X-Real-IP', { 'x-real-ip': '203.0.113.8' }], ['Forwarded', { forwarded: 'for=203.0.113.9' }], ['X-Forwarded-For com loopback', { 'x-forwarded-for': '203.0.113.10, 127.0.0.1' }]]) { const x = await pede(metodo, rota, { ...opt, conta: A, corpo, headers: h }); diz(x.s === 429 && !x.p.length, `${nome}: ${q} forjado não escapa do limite: ${x.s}`); }
  const outro = nome === 'escritas' ? await pede('GET', '/api/assets', { ...opt, conta: B }) : await pede('POST', '/api/assets', { ...opt, conta: B, corpo: {} }); diz(outro.s === (nome === 'escritas' ? 200 : 400), `${nome} esgotadas não param o outro limite: ${outro.s}`); diz((await pede('GET', '/health', opt)).s === 200, '/health não tem limite'); if (nome === 'escritas') compara(antes, await noBanco(B), 'nada de B foi gravado durante o 429');
  const espera = await pede(metodo, rota, { ...opt, conta: B, corpo: metodo === 'POST' ? {} : undefined }); await dorme(Number(espera.h['retry-after'] ?? 60) * 1000); const volta = await pede(nome === 'escritas' ? 'POST' : 'GET', nome === 'escritas' ? '/api/positions' : '/api/assets', { ...opt, conta: B, corpo: nome === 'escritas' ? dep : undefined }); diz(volta.s < 300, `B espera o Retry-After (${espera.h['retry-after']} s) e consegue na primeira: ${volta.s}`);
}
fecha();
```

```js
// teto18.mjs: teto de depósitos por conta. Uso: cheia <teto> | disputa <teto> | legivel
import { randomUUID } from 'node:crypto';
import { abreConta, pede, titulo, grava, conta, diz, mostra, fecha } from './lib18.mjs';
const [modo, t] = process.argv.slice(2), teto = Number(t), texto = `Sua carteira chegou ao limite de ${teto} depósitos e não aceita novos.`, dep = (c, assetId, v = 10) => pede('POST', '/api/positions', { conta: c, corpo: { assetId, investedAmount: v, applicationDate: '2026-03-10' } }), tem = async (c) => (await pede('GET', '/api/positions', { conta: c })).j.data.length;
const cheia = (r) => r.s === 400 && r.j.message === texto && !r.j.fields.length && !r.p.length;
if (modo === 'cheia') {
  const [C1, C2, C3] = [await abreConta('T1', { nova: true }), await abreConta('T2', { nova: true }), await abreConta('T3', { nova: true })]; for (const c of [C1, C2]) { await titulo(c, 'teto'); await titulo(c, 'livre'); grava(c); }
  for (const c of [C1, C2]) { const rs = []; for (let i = 0; i < teto; i++) rs.push(await dep(c, c.t.teto)); const x = await dep(c, c.t.teto); diz(rs.every((r) => r.s === 201) && cheia(x), `${c.nome}: ${conta(rs)} e o seguinte ${x.s} ${x.j?.message}`); }
  for (const [eu, ela] of [[C1, C2], [C2, C1], [C3, C1]]) for (const i of ['teto', 'livre']) { const x = await dep(eu, ela.t[i]), y = await dep(eu, randomUUID()); diz(x.s === y.s && x.t === y.t && x.s >= 400 && !x.p.length, `${eu.nome}, com ${await tem(eu)} depósitos, no "${i}" de ${ela.nome}: ${x.s}, igual ao inexistente (${x.j?.message})`); }
  diz(await tem(C1) === teto && await tem(C2) === teto && await tem(C3) === 0, 'cada conta conta só os próprios depósitos');
  const ed = await pede('PUT', `/api/assets/${C1.t.teto}`, { conta: C1, corpo: { name: `${C1.marca} teto`, issuer: `${C1.marca} Banco`, rate: 11, issueDate: '2024-01-02', maturityDate: '2028-01-03' } }), ex = await pede('DELETE', `/api/assets/${C1.t.livre}`, { conta: C1 }), no = await pede('DELETE', `/api/assets/${C1.t.teto}`, { conta: C1 }); diz(ed.s === 200 && ex.s === 204 && no.s === 400 && /tem depósitos/.test(no.j.message), `com a carteira cheia, editar ${ed.s}, excluir sem depósito ${ex.s}, excluir com depósito ${no.s}`);
} else if (modo === 'disputa') {
  const cs = [await abreConta('T4', { nova: true }), await abreConta('T5', { nova: true })]; for (const c of cs) for (let i = 0; i < 12; i++) await titulo(c, `i${i}`);
  const rs = await Promise.all(cs.flatMap((c) => Object.values(c.t).map((i) => dep(c, i)))); for (const [k, c] of cs.entries()) { const meus = rs.slice(k * 12, k * 12 + 12), n = await tem(c), x = await dep(c, c.t.i0); diz(meus.every((r) => r.s === 201 || cheia(r)) && n >= teto && n === meus.filter((r) => r.s === 201).length && cheia(x), `${c.nome}: 12 juntos ${conta(meus)}, ficou com ${n} (teto ${teto}; passar em algumas unidades é aceito) e o seguinte ${x.s}`); }
} else for (const n of ['T1', 'T2']) { const c = await abreConta(n), l = await tem(c), s = await pede('GET', '/api/portfolio/summary?referenceDate=2026-09-15', { conta: c }), x = await dep(c, c.t.teto); mostra(x); diz(s.s === 200 && s.j.data.positions.length === l && x.s === 400, `${n}: ${l} depósitos acima do teto novo continuam legíveis, e outro é recusado`); }
fecha();
```
