# Roteiro de QA — F15: Variação mensal dos indexadores

Roteiro exploratório para o agente `qa-exploratorio`. O relatório vai em `docs/QA-F15.md` (se as
partes rodarem em paralelo, `docs/QA-F15-parteA.md` e `docs/QA-F15-parteB.md`, consolidados pelo
coordenador). **Status: aprovado pelo Matheus em 15/12/2026, com as cinco "Decisões antes de executar" como propostas (cópia só de leitura do mercado, internet até `api.bcb.gov.br`, pilha `qaf15*`, a classificação proposta e execução no mesmo dia).**

A F15 acrescenta uma rota de leitura, `GET /api/indexes/{indexType}/monthly?from=&to=` (RN-20), que
devolve a variação de cada mês de CDI ou de IPCA no período. Nenhum campo existente muda, mas a fase
mexeu em `IndexAccumulation.cs`, o mesmo arquivo do `/accumulated` (RN-13). O "usuário" é a tela de
CDI e inflação do front (W5, lacuna L-05 do `renda-fixa-web`). Ela desenha uma barra por item e
mostra a tabela equivalente. Os atalhos dela são "12 meses", "ano atual" e período personalizado, e
o CA-21 do front exige que acumulados, barras e tabela mostrem os mesmos valores. Também conta quem
digita a URL no Swagger ou no `.http`.

A pergunta que guia cada cenário: **em que caso a API responde 500, mostra uma barra com valor
diferente do `/accumulated` do mesmo pedaço ou da série publicada, esconde um mês (lacuna virando
lista sem o mês, ou lista vazia onde havia cotação), mostra um mês depois da última cotação, marca
`isPartial` errado, trata uma entrada malformada de um jeito diferente do `/accumulated`, deixa de
ver uma cotação recém-importada, limita uma leitura, ou mudou o comportamento do `/accumulated` e de
`GET /api/indexes/{indexType}` em relação à `main`?**

## O que a validação já provou (não se repete aqui)

A `docs/VALIDACAO-F15.md` (15/12/2026) provou, e este roteiro não refaz como caso próprio:

- build sem warning, 1135 testes, cobertura de Domain (98,01%) e Application (95,28%), Stryker com
  94,48%;
- ao vivo, **com cotações sintéticas semeadas por SQL** (CDI S1 de 03/08 a 14/12/2026 e IPCA
  2026-01 a 2026-09 mais 2022-06 a 2022-10): os casos 22 e 23 da spec, os valores dos casos 1 a 5,
  12 e 13, e **42 itens conferidos contra o `/accumulated`** (percentual e `effectiveTo`), sem
  divergência;
- ao vivo: 200 com `months: []` e `effectiveTo: null` depois do corte, em `from` igual ao corte e
  em 9999. Também 400 para `from > to`, `from == to` no CDI, 120 meses mais 1 dia (inclusive 31/01 e
  29/02), `to` ausente, `from=abc`, `PreFixed`, `Foo` e `1`;
- o `swagger.json` só aditivo contra o `HEAD` (1 rota e 3 schemas novos, nada antigo alterado);
- por teste automatizado: lacuna de um dia e de um mês inteiro (400), tabela vazia (200 vazio),
  estouro como `DomainException`, `from` antes da cobertura do calendário (400).

## O que a validação não cobriu (foco deste roteiro)

- **dados reais importados do SGS.** A validação só viu dados sintéticos de 2026. Ninguém conferiu a
  rota sobre quase sete anos de CDI e IPCA reais, com os feriados reais (01/01, Carnaval, Semana
  Santa, 20/11 antes e depois da Lei 14.759/2023), o começo da série em 2020 e a cobertura do
  calendário;
- **coerência com `GET /api/indexes/{indexType}`**: a última cotação L, o corte C, o último mês M
  do IPCA, e o recálculo independente de cada item a partir das cotações listadas (RN-09 e RN-13);
- **um oráculo externo**: CDI mensal (SGS 4391) e IPCA mensal (SGS 433) contra os itens;
- **entrada malformada como caixa-preta**: `indexType` com caixa, espaço, número, sinal, vírgula e
  Unicode; datas em formatos alternativos, inválidas ou gigantes; parâmetros vazios, repetidos,
  extras, com outra caixa; variações de caminho e de método. Tudo comparado com o `/accumulated`,
  que usa o mesmo binder e tem pendências herdadas da F12 (riscos 1, 2 e 3);
- **fuzz diferencial `/monthly` contra `/accumulated`** em centenas de períodos aleatórios: onde o
  acumulado é 200, o mensal tem itens e o mesmo `effectiveTo`; onde é 400, o mensal dá o mesmo 400
  ou, só nos casos da D-5, 200 vazio;
- **regressão do `/accumulated` e de `GET /api/indexes`**, fase contra `main`, resposta contra
  resposta. A validação comparou só o `swagger.json`, e a fase refatorou o `Cdi` da RN-13;
- **custo perto de 120 meses**: 121 itens, tempo e tamanho contra o `/accumulated`, e leituras
  concorrentes;
- **interação com a importação**: cotação nova chegando muda o último item e o `effectiveTo`, sem
  reinício e sem cache; leituras durante a escrita; importação real do SGS;
- **limite de escritas**: leitura nunca leva 429, nem com o limite de escritas esgotado;
- **o que o front vê**: literais do JSON (escala, sinal, notação), `null` presente, ordem das chaves
  e dos meses, os atalhos "12 meses", "ano atual" e "10 anos", o CA-21 em 2 casas;
- **dados sujos e calendário**: tabela de feriados vazia, corte no limite do calendário (2050),
  cotação em fim de semana, IPCA fora do dia 1, estouro numérico pela rota nova.

## Regras herdadas do agente, adaptadas à fase

- **Caixa-preta primeiro.** Use a API como o README, o Swagger e o `FixedIncome.Api.http` ensinam.
  O código de `src/` só é aberto para explicar um achado já reproduzido.
- **Tudo reproduzível.** Cada achado traz método, URL exata (com a codificação usada), cabeçalhos
  relevantes, a resposta obtida (status e trecho do JSON), a esperada e a fonte da expectativa
  (RN-xx, D-x da `SPEC-F15-EXECUCAO.md`, README, comportamento do `/accumulated` com a mesma
  entrada, bom senso de API). Achado com dado manipulado traz também o SQL aplicado.
- **Nada é corrigido.** O único arquivo que o QA cria no repositório é `docs/QA-F15.md` (ou as
  partes). Scripts e saídas ficam no scratchpad.
- **Não destrua dados.** Nada de `docker compose down -v`, nada de apagar volume, nenhuma escrita no
  banco do Compose. A F15 é só leitura: o roteiro não cria título nem aporte. As escritas do bloco de
  limite (B03) usam corpo inválido e não gravam nada. Se algum `POST` gravar por engano, o dado leva o
  prefixo `QA-F15` e o id vai para "Dados criados".
- **500 é sempre achado.** Entrada inválida deve virar 400 no envelope `ApiResponse`, com mensagem
  útil em português e `data` nulo. Um 500 que o `/accumulated` também dá continua sendo achado,
  marcado "anterior à fase".
- **Não invente resultado.** O que depender de autorização não dada, de internet bloqueada ou de
  imagem que não montou fica `NÃO EXECUTADO`, com o motivo. Um cenário que rodou mas não produziu a
  situação que queria provar fica `NÃO CONCLUSIVO`, nunca `OK`. Exemplos: a importação real não
  trouxe nenhuma cotação nova; o calendário em cache não reagiu ao SQL.
- **Números conferidos no texto do JSON.** Os scripts leem a fonte de cada número (`JSON.parse` com
  `context.source`) e comparam decimais como `BigInt`, nunca como `float`.

## Ambiente

### O que depende de hoje e do que não depende

A RN-20 usa só cotações publicadas e não olha a data de hoje: sem estimativa, sem projeção. O
resultado depende só do que está em `index_rate` e `holiday`. A importação fica desligada nas
pilhas, salvo no B08, então o resultado é estável durante a sessão. Registre no início e no fim de
cada parte:

| Símbolo | O que é | Como obter | Esperado em 15/12/2026, terça |
|---|---|---|---|
| **T** | hoje em Brasília | `date -u -d '-3 hours' +%F`; conferir com o cabeçalho `Date` da API | 2026-12-15 |
| **L** | última cotação de CDI do banco | último item de `GET /api/indexes/Cdi?from=<T−30>&to=<T>` | depende da cópia do Compose (≤ 2026-12-14) |
| **C** | corte do CDI: dia útil seguinte a L (RN-13) | `proxdu $L` (feriados de `holiday`) | — |
| **M** | último mês de IPCA publicado | último item de `GET /api/indexes/Ipca?from=<T−400>&to=<T>` | 2026-11 ou 2026-10 |
| **F** | primeira cotação de CDI | `select min(reference_date) ... 'Cdi'` | 2020-01-02 |
| **H** | commit e árvore | `git rev-parse HEAD origin/main`; `git diff \| sha256sum` | `f79aaa5`, fase não commitada |

Se L for anterior a 2026-12-02, os cenários B04 e B07 usam o último fim de mês coberto pela cópia
(instrução em cada um). Se L for mais velho que T − 10 dias e a decisão 2 autorizar internet, a
preparação atualiza as cotações uma vez (passo 3) antes de desligar a importação.

### Partes e isolamento

O Compose do repositório **não sobe**. A porta 8080 do host está ocupada por um processo alheio ao
projeto (O-5 da validação), e o volume do Compose tem os dados do Matheus. As duas partes usam pilhas
próprias, com imagens montadas da árvore de trabalho (fase) e de `git archive origin/main` (`main`).

| Contêiner | Porta no host | Imagem | Banco | Configuração | Para quê |
|---|---|---|---|---|---|
| `qaf15a-db` | nenhuma | `postgres:16-alpine` | `qaf15` | — | Parte A: cópia do mercado do Compose, **nunca alterada** |
| `qaf15a-fase` | `127.0.0.1:28151` | fase | `qaf15` (A) | importação desligada, limite 100000 | Parte A |
| `qaf15a-main` | `127.0.0.1:28152` | `main` | `qaf15` (A) | importação desligada, limite 100000 | A14 (regressão) |
| `qaf15b-db` | nenhuma | `postgres:16-alpine` | `qaf15b` e `qaf15i` | — | Parte B: cópia manipulável, com `restaura` |
| `qaf15b-fase` | `127.0.0.1:28153` | fase | `qaf15b` | importação desligada, limite 100000 | Parte B |
| `qaf15b-l30` | `127.0.0.1:28154` | fase | `qaf15b` | importação desligada, **sem** `RateLimiting__WritesPerMinute` (30) | B03 |
| `qaf15b-imp` | `127.0.0.1:28155` | fase | `qaf15i` | **importação ligada** (internet) | B08, efêmero |

Todas as APIs sobem com `ASPNETCORE_ENVIRONMENT=Development` (Swagger ligado, como no Compose). As
de importação desligada recebem também `HTTPS_PROXY=http://127.0.0.1:9`, para nenhuma chamada sair
por engano. Os dois bancos ficam em contêineres separados para a carga da Parte B (B01, B02) não
distorcer a Parte A.

**Portas.** Nenhuma porta deste roteiro é 8080. Antes de subir, confira que 28151 a 28155 estão
livres (`netstat -ano | grep -E ':2815[1-5] ' | grep -i listen`). Se alguma estiver ocupada, use a
faixa 28161 a 28165 e troque `BA`, `BM`, `BB`, `BL` e `BI`. Use sempre `localhost` e confira
`Server: Kestrel` na primeira resposta de cada API: o Apache alheio também responde HTTP.

**Alternativa sem imagem (`dotnet run`).** Se o `docker build` falhar (por exemplo, sem acesso ao
NuGet dentro do build), cada API vira um processo `dotnet run`. Os bancos continuam em contêineres,
agora com porta publicada em `127.0.0.1:55451` (A) e `127.0.0.1:55452` (B). Os comandos estão no fim
da preparação (passo 5). Pare só os processos que você subiu, pelo PID.

### O que não pode ser tocado

- **O banco do Compose** (`fixedincome-db`, volume `renda-fixa-api_fixedincome-db-data`) é só
  leitura, e só na preparação: `pg_dump` e as fotos de contagem. Nenhum `insert`, `update` ou
  `delete`, e nenhuma requisição a uma API que aponte para ele. Se o contêiner estiver parado, ele é
  iniciado com `docker start` só para o `pg_dump` e parado no fim (decisão 1).
- **Os contêineres que já existem** (`fixedincome-db`, `fixedincome-api` e qualquer outro listado no
  passo 0): nada de `docker compose up`, `down`, `restart`, `rm` ou `stop`, exceto devolver o
  `fixedincome-db` ao estado encontrado.
- **`index_rate` e `holiday`** só são manipuladas em `qaf15b-db`, sempre com `restaura` antes e
  depois. O banco da Parte A nunca é alterado depois da carga.
- **O repositório** é só leitura, exceto o relatório. Nada de `git worktree`, `checkout`, `stash` ou
  `reset`: a `main` vem de `git archive`. O `dotnet build` da alternativa escreve só em `bin/` e
  `obj/`, que o Git ignora. Confira com o `git status` do fim.
- **`../renda-fixa-web`** é só leitura (`openapi/renda-fixa-api.json` e `docs/ESPECIFICACAO.md`).
- **O Docker Desktop**: não parar, não reiniciar, não limpar cache nem imagens alheias.

### Preparação comum (Git Bash, sequencial, antes das duas partes)

No PowerShell 5.1, `curl` é alias de `Invoke-WebRequest`: use o Git Bash para tudo. Se o ambiente
bloquear `sleep` em primeiro plano, troque os laços `until ...; do sleep 1; done` por
`node -e "setTimeout(()=>{},1000)"` dentro do laço.

0. **Variáveis e foto do estado** (só leitura):

   ```bash
   export MSYS_NO_PATHCONV=1
   REPO=/c/Users/matheuss/Desktop/renda-fixa/renda-fixa-api
   WEB=/c/Users/matheuss/Desktop/renda-fixa/renda-fixa-web
   QA="<scratchpad da sessão>/qaf15"; mkdir -p "$QA"/{js,main,a,b,out}
   QAW="$(cygpath -m "$QA")"          # caminho C:/... para o node e o docker.exe
   cd "$REPO" && git rev-parse HEAD origin/main && git status --short > "$QA/git-status-antes.txt"
   git diff | sha256sum | tee "$QA/arvore.txt"; wc -l < "$QA/git-status-antes.txt"
   docker version --format '{{.Server.Version}}'
   node --version                                                  # 21 ou mais
   node -e "JSON.parse('0.200180',(k,v,c)=>console.log(c.source))"   # imprime 0.200180
   docker ps -a --format '{{.Names}} {{.Image}} {{.Status}} {{.Ports}}' > "$QA/antes-ps.txt"
   docker volume ls -q | sort > "$QA/antes-volumes.txt"
   docker inspect -f '{{.Name}} {{.State.Status}}' fixedincome-db fixedincome-api 2>&1 | tee "$QA/compose-antes.txt"
   netstat -ano | grep -E ':(8080|2815[1-5]|5545[12]) ' | grep -i listen
   T=$(date -u -d '-3 hours' +%F); echo "T=$T"
   ```

   Esperado: `HEAD` igual a `origin/main` (`f79aaa5`) e a fase só na árvore de trabalho (21 entradas
   em `git status`, com o `docs/VALIDACAO-F15.md`, mais este roteiro). Se a fase já tiver sido
   commitada, a "main" passa a ser o commit anterior ao da fase: registre qual foi usado.

1. **Imagens** (sem passar pelo Compose):

   ```bash
   cd "$REPO" && docker build -q -t qaf15-fase:latest .
   git -C "$REPO" archive origin/main | tar -x -C "$QA/main"
   docker build -q -t qaf15-main:latest "$QAW/main"
   ```

   Se qualquer `build` falhar, registre a saída e use o passo 5.

2. **Cópia do mercado do Compose** (só leitura; decisão 1):

   ```bash
   grep -q 'fixedincome-db running' "$QA/compose-antes.txt" || docker start fixedincome-db
   until docker exec fixedincome-db pg_isready -U fixedincome >/dev/null 2>&1; do sleep 1; done
   sqc() { docker exec fixedincome-db psql -U fixedincome -d fixedincome -tAc "$1"; }
   FOTO="select index_type, count(*), min(reference_date), max(reference_date),
                md5(string_agg(reference_date||':'||value, ',' order by reference_date))
           from index_rate group by 1 order by 1"
   sqc "$FOTO" | tee "$QA/compose-index-rate-antes.txt"
   sqc "select min(date), max(date), count(*) from holiday" | tee "$QA/compose-holiday.txt"
   sqc 'select "MigrationId" from "__EFMigrationsHistory" order by 1' | tee "$QA/compose-migrations.txt"
   docker exec fixedincome-db pg_dump -U fixedincome -d fixedincome --schema-only --no-owner --no-privileges > "$QA/schema.sql"
   docker exec fixedincome-db pg_dump -U fixedincome -d fixedincome --data-only --no-owner \
     -t holiday -t index_rate -t '"__EFMigrationsHistory"' > "$QA/mercado.sql"
   ```

   A F15 não tem migration (nada mudou em `Infrastructure`), então o esquema do Compose serve. A
   última migration deve ser a da F14. Esperado: CDI de 2020-01-02 até L, IPCA de 2020-01-01 até M,
   e `holiday` de 2020 a 2050. Se a cópia tiver buraco (QAs antigos apagaram e reinseriram linhas no
   Compose), o A06 mostra onde. Registre e siga pelos períodos sem buraco: é dado, não fase.

   Sem a decisão 1, o esquema vem de `dotnet ef migrations script --idempotent` e o mercado de uma
   importação real (passo 3, que passa a ser obrigatório). Sem internet também, a Parte A e o B04 a
   B08 ficam `NÃO EXECUTADO` e sobra só o que roda com dado sintético (B01, B02, B03, B09 e B10).

3. **Atualização opcional das cotações** (decisões 1 e 2; só se L < T − 10 dias). Depois da
   preparação da Parte A, suba uma vez a `qaf15a-fase` **sem** `$SEMNET`. Espere
   `GET /api/indexes/Cdi?from=<T−30>&to=<T>` trazer cotação de até 2 dias úteis antes de T (no
   máximo 3 minutos), remova o contêiner e recrie-o com `$SEMNET`. Registre L antes e depois. O
   banco da Parte A só muda aqui, antes de qualquer cenário.

4. **Rede e funções comuns** (uma vez, e repetidas no terminal de cada parte, sem o `network create`):

   ```bash
   PG=QaF15Senha123
   docker network create qaf15-net
   api() { local nome=$1 porta=$2 img=$3 cs=$4; shift 4
     docker run -d --name $nome --network qaf15-net -p 127.0.0.1:$porta:8080 -e ASPNETCORE_ENVIRONMENT=Development \
       -e ConnectionStrings__DefaultConnection="$cs" "$@" $img >/dev/null
     until curl -sf localhost:$porta/health >/dev/null; do sleep 1; done; echo "$nome de pé em $porta"; }
   SEMNET="-e IndexRatesImport__Enabled=false -e HTTPS_PROXY=http://127.0.0.1:9 -e HTTP_PROXY=http://127.0.0.1:9"
   BA=http://localhost:28151; BM=http://localhost:28152; BB=http://localhost:28153; BL=http://localhost:28154; BI=http://localhost:28155
   # dia útil seguinte (RN-08, feriados da cópia)
   proxdu() { local d=$(date -d "$1 +1 day" +%F)
     while [ "$(date -d $d +%u)" -ge 6 ] || grep -qx $d "$QA/feriados.txt"; do d=$(date -d "$d +1 day" +%F); done; echo $d; }
   # a mesma entrada nas três rotas de cotação, lado a lado: mensal, acumulado e lista de cotações
   # cmp15 <segmento da rota, já codificado> <query, já codificada> [cabeçalho extra]
   cmp15() { local r u; for r in monthly accumulated ''; do
     u="$B/api/indexes/$1${r:+/$r}?$2"
     printf '%-12s' "${r:-cotações}"
     curl -s -g --path-as-is ${3:+-H "$3"} -o "$QA/out/c.json" -w '%{http_code} %{content_type} ' "$u"
     head -c 220 "$QA/out/c.json" | tr -d '\r\n'; echo; done; }
   mensal() { node "$QAW/js/mensal15.mjs" "$B" "$@" --feriados="$QAW/feriados.txt"; }
   ```

   O `cmp15` e o `mensal` usam a variável `B` da parte (`$BA` na A, `$BB` na B). O arquivo
   `$QA/feriados.txt` sai da preparação de cada parte (é o mesmo nas duas).

### Preparação da Parte A

```bash
docker run -d --name qaf15a-db --network qaf15-net -e POSTGRES_USER=qaf15 -e POSTGRES_PASSWORD=$PG \
  -e POSTGRES_DB=qaf15 postgres:16-alpine
until docker exec qaf15a-db pg_isready -U qaf15 >/dev/null 2>&1; do sleep 1; done
docker exec -i qaf15a-db psql -U qaf15 -d qaf15 -q < "$QA/schema.sql"
docker exec -i qaf15a-db psql -U qaf15 -d qaf15 -q -v ON_ERROR_STOP=1 < "$QA/mercado.sql"
sqa() { docker exec qaf15a-db psql -U qaf15 -d qaf15 -tAc "$1"; }
sqa "$FOTO" | diff - "$QA/compose-index-rate-antes.txt" && echo "cópia igual ao Compose"
sqa "select date from holiday order by 1" > "$QA/feriados.txt"
CSA="Host=qaf15a-db;Port=5432;Database=qaf15;Username=qaf15;Password=$PG"
api qaf15a-fase 28151 qaf15-fase:latest "$CSA" $SEMNET -e RateLimiting__WritesPerMinute=100000
api qaf15a-main 28152 qaf15-main:latest "$CSA" $SEMNET -e RateLimiting__WritesPerMinute=100000
B=$BA
for b in $BA $BM; do curl -sI $b/health | grep -iE '^(HTTP|server)' | tr -d '\r' | paste -sd' '; done
curl -s -o /dev/null -w 'fase /monthly: %{http_code}\n' "$BA/api/indexes/Cdi/monthly?from=2026-10-01&to=2026-11-01"   # 200
curl -s -o /dev/null -w 'main /monthly: %{http_code}\n' "$BM/api/indexes/Cdi/monthly?from=2026-10-01&to=2026-11-01"   # 404
```

O `cmp15` mostra, na mesma tela, o que o `/accumulated` e a lista de cotações fazem com a entrada.
A expectativa padrão dos blocos de entrada (A01 a A04) é: **o `/monthly` se comporta como o
`/accumulated`**, porque a D-7 manda usar o mesmo molde (`IsNotInformedByName`, mesmo binder). Uma
diferença entre os dois é achado da fase. Um comportamento estranho que os dois têm é "herdado", e
só é registrado se não estiver em "Pendências herdadas da F12" do ROADMAP.

### Preparação da Parte B

```bash
docker run -d --name qaf15b-db --network qaf15-net -e POSTGRES_USER=qaf15 -e POSTGRES_PASSWORD=$PG \
  -e POSTGRES_DB=qaf15b postgres:16-alpine
until docker exec qaf15b-db pg_isready -U qaf15 >/dev/null 2>&1; do sleep 1; done
docker exec qaf15b-db createdb -U qaf15 qaf15i
for db in qaf15b qaf15i; do
  docker exec -i qaf15b-db psql -U qaf15 -d $db -q < "$QA/schema.sql"
  docker exec -i qaf15b-db psql -U qaf15 -d $db -q -v ON_ERROR_STOP=1 < "$QA/mercado.sql"; done
sqb() { docker exec qaf15b-db psql -U qaf15 -d qaf15b -tAc "$1"; }
sqi() { docker exec qaf15b-db psql -U qaf15 -d qaf15i -tAc "$1"; }
sqb '\d index_rate'                     # confira as colunas: o roteiro assume id, index_type, reference_date, value
sqb "create table qa_index_rate_bkp as table index_rate; create table qa_holiday_bkp as table holiday"
BASE="select index_type, count(*), min(reference_date), max(reference_date) from index_rate group by 1 order by 1"
{ sqb "$BASE"; sqb "select count(*) from holiday"; } > "$QA/b/base.txt"
restaura() { sqb "begin; delete from index_rate; insert into index_rate select * from qa_index_rate_bkp;
                  delete from holiday; insert into holiday select * from qa_holiday_bkp; commit;" >/dev/null
  { sqb "$BASE"; sqb "select count(*) from holiday"; } | diff - "$QA/b/base.txt" && echo "restaurado"; }
cdi_ate() { sqb "delete from index_rate where index_type='Cdi' and reference_date > '$1'"; }
tira()    { sqb "delete from index_rate where index_type='$1' and reference_date = '$2'"; }
poe()     { sqb "insert into index_rate select * from qa_index_rate_bkp where index_type='$1' and reference_date = '$2'"; }
sintetico() { sqb "insert into index_rate (id, index_type, reference_date, value) values (gen_random_uuid(), '$1', '$2', $3)"; }
# carga longa: só cotações sintéticas de 2030 a 2040 (CDI em todo dia útil do calendário, IPCA todo mês)
carga_longa() { sqb "begin; delete from index_rate;
  insert into index_rate (id, index_type, reference_date, value)
    select gen_random_uuid(), 'Cdi', d::date, round((0.030000 + extract(month from d)::int * 0.001)::numeric, 6)
      from generate_series('2030-01-01'::date, '2040-12-31'::date, '1 day') d
     where extract(isodow from d) < 6 and d::date not in (select date from holiday);
  insert into index_rate (id, index_type, reference_date, value)
    select gen_random_uuid(), 'Ipca', d::date, round((-0.05 + (extract(month from d)::int % 5) * 0.10)::numeric, 2)
      from generate_series('2030-01-01'::date, '2040-12-01'::date, '1 month') d;
  commit;"; sqb "$BASE"; }
CSB="Host=qaf15b-db;Port=5432;Database=qaf15b;Username=qaf15;Password=$PG"
api qaf15b-fase 28153 qaf15-fase:latest "$CSB" $SEMNET -e RateLimiting__WritesPerMinute=100000
api qaf15b-l30  28154 qaf15-fase:latest "$CSB" $SEMNET
B=$BB
sqb "select date from holiday order by 1" > "$QA/feriados.txt"      # igual ao da Parte A, se ela já rodou
```

Na Parte B, `B=$BB`, salvo onde o cenário diz outra coisa. Os cenários da Parte B que citam L, C ou
M usam os valores do `$QA/a/simbolos.txt` (A00). Se a Parte A ainda não rodou, obtenha-os com os
mesmos comandos do A00 contra `$BB`, logo depois de um `restaura`.

### Passo 5 — alternativa com `dotnet run`

Só se o `docker build` falhar. Os bancos sobem como acima, mais `-p 127.0.0.1:55451:5432` (A) e
`-p 127.0.0.1:55452:5432` (B). Os nomes de host das strings de conexão viram `localhost` e as portas
viram 55451 e 55452. Confira antes que `ConnectionStrings__DefaultConnection` não sobrou no terminal
(README, "Variável de ambiente que sobra no terminal").

```bash
cd "$REPO" && dotnet build -c Release --nologo -v q
roda() { local porta=$1 cs=$2 pasta=$3; shift 3
  env ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$porta \
      ConnectionStrings__DefaultConnection="$cs" "$@" \
      dotnet run --no-build -c Release --no-launch-profile --project "$pasta/src/FixedIncome.Api" \
      > "$QA/out/api-$porta.log" 2>&1 & echo $! >> "$QA/out/pids.txt"
  until curl -sf localhost:$porta/health >/dev/null; do sleep 1; done; echo "de pé em $porta"; }
roda 28151 "Host=localhost;Port=55451;Database=qaf15;Username=qaf15;Password=$PG" "$REPO" \
  IndexRatesImport__Enabled=false RateLimiting__WritesPerMinute=100000
(cd "$QA/main" && dotnet build -c Release --nologo -v q)
roda 28152 "Host=localhost;Port=55451;Database=qaf15;Username=qaf15;Password=$PG" "$QA/main" \
  IndexRatesImport__Enabled=false RateLimiting__WritesPerMinute=100000
# 28153, 28154 e 28155 do mesmo jeito, com a porta 55452 e os bancos qaf15b / qaf15i
```

No fim, `kill $(cat "$QA/out/pids.txt")` (só esses PIDs). Os logs ficam em `$QA/out/api-*.log`. Onde o
roteiro diz `docker logs <api>`, leia o log correspondente, e onde diz `docker restart <api>`,
mate o PID e rode `roda` de novo.

### Scripts (em `$QA/js`)

`mensal15.mjs` — chama o `/monthly` e confere a resposta contra as regras da RN-20, contra o
`/accumulated` (de cada item e do período) e, com `--cotacoes`, contra o recálculo independente a
partir de `GET /api/indexes/{indexType}`:

```bash
cat > "$QA/js/mensal15.mjs" <<'EOF'
// uso: node mensal15.mjs <base> <Cdi|Ipca> <from> <to> [--feriados=arq] [--cotacoes] [--sem-acumulado] [--quieto] [--salva=arq]
import { readFileSync, writeFileSync } from 'node:fs';
const [base, tipo, from, to, ...op] = process.argv.slice(2);
const val = n => { const o = op.find(x => x.startsWith(`--${n}=`)); return o ? o.slice(n.length + 3) : null; };
const flag = n => op.includes(`--${n}`);
const fer = val('feriados') ? new Set(readFileSync(val('feriados'), 'utf8').split(/\r?\n/).filter(Boolean)) : null;
const src = t => JSON.parse(t, (k, v, c) => typeof v === 'number' ? c.source : v);   // número como texto do JSON
const get = async p => { const r = await fetch(base + p); const t = await r.text(); let j = null; try { j = src(t); } catch {} return { s: r.status, t, j, ct: r.headers.get('content-type') }; };
const Dt = s => new Date(s + 'T00:00:00Z'), S = d => d.toISOString().slice(0, 10);
const addD = (s, n) => { const d = Dt(s); d.setUTCDate(d.getUTCDate() + n); return S(d); };
const addM = (s, n) => { const d = Dt(s.slice(0, 8) + '01'); d.setUTCMonth(d.getUTCMonth() + n); return S(d); };
const ultimo = m => addD(addM(m, 1), -1), dia1 = s => s.slice(0, 8) + '01';
const max = (a, b) => (a > b ? a : b), min = (a, b) => (a < b ? a : b);
const du = s => { const w = Dt(s).getUTCDay(); return w !== 0 && w !== 6 && !fer.has(s); };
const dus = (a, b) => { const r = []; for (let d = a; d < b; d = addD(d, 1)) if (du(d)) r.push(d); return r; };   // [a, b)
// decimal em texto -> BigInt na escala e (10^-e), sem float
const U = (s, e) => { s = String(s); const neg = s.startsWith('-'); if (neg) s = s.slice(1);
  const [i, f = ''] = s.split('.'); if (f.length > e || /e/i.test(s)) throw new Error(`literal fora do esperado: ${s}`);
  const v = BigInt(i + f.padEnd(e, '0')); return neg ? -v : v; };
const fmt6 = u => { const n = u < 0n, a = (n ? -u : u).toString().padStart(7, '0'); return (n ? '-' : '') + a.slice(0, -6) + '.' + a.slice(-6); };
// RN-09/RN-13: fator diário 1 + CDI/100 exato, acumulado truncado em 16 casas por dia, fator em 8 casas (meio para cima)
const cdiPct = vals => { let acc = 10n ** 16n;
  for (const v of vals) acc = acc * (10n ** 10n + U(v, 8)) / 10n ** 10n;
  return (acc + 5n * 10n ** 7n) / 10n ** 8n - 10n ** 8n; };   // percentual em unidades de 1e-6
const erros = [], e = m => erros.push(m);
const r = await get(`/api/indexes/${tipo}/monthly?from=${from}&to=${to}`);
if (val('salva')) writeFileSync(val('salva'), r.t);
console.log(`${tipo} ${from}..${to} -> ${r.s} ${r.t.length} B ${r.ct}`);
if (r.s !== 200) { console.log('  ' + r.t.slice(0, 300)); process.exit(0); }
const d = r.j.data, ms = d.months;
if (Object.keys(r.j).join() !== 'statusCode,success,message,data') e(`raiz: ${Object.keys(r.j)}`);
if (Object.keys(d).join() !== 'indexType,from,to,effectiveTo,months') e(`data: ${Object.keys(d)}`);
if (d.indexType !== tipo) e(`indexType ${d.indexType}`);
if (d.from !== from || d.to !== to) e(`from/to ecoados ${d.from}/${d.to}`);
if (!Array.isArray(ms)) { e('months não é lista'); }
else {
  if ((ms.length === 0) !== (d.effectiveTo === null)) e(`${ms.length} itens com effectiveTo ${d.effectiveTo}`);
  if (!r.t.includes('"effectiveTo":')) e('effectiveTo ausente do texto');
  ms.forEach((it, i) => {
    if (Object.keys(it).join() !== 'month,from,effectiveTo,variationPercentage,isPartial') e(`item ${i}: chaves ${Object.keys(it)}`);
    if (!/^\d{4}-\d{2}-01$/.test(it.month)) e(`item ${i}: month ${it.month}`);
    if (i > 0 && it.month !== addM(ms[i - 1].month, 1)) e(`ordem ou buraco entre ${ms[i - 1].month} e ${it.month}`);
    if (it.from !== max(from, it.month)) e(`${it.month}: from ${it.from}`);
    const fim = tipo === 'Cdi' ? min(d.effectiveTo, addM(it.month, 1)) : min(to, ultimo(it.month));
    if (it.effectiveTo !== fim) e(`${it.month}: effectiveTo ${it.effectiveTo}, regra ${fim}`);
    if (typeof it.isPartial !== 'boolean') e(`${it.month}: isPartial ${it.isPartial}`);
    if (tipo === 'Ipca' && it.isPartial !== false) e(`${it.month}: IPCA parcial`);
    if (tipo === 'Ipca' && i === 0 && it.month !== dia1(from)) e(`IPCA começa em ${it.month}, não no mês de from`);
    if (fer && tipo === 'Cdi') {
      const no = dus(it.from, it.effectiveTo).length, mes = dus(it.month, addM(it.month, 1)).length;
      if (no === 0) e(`${it.month}: item sem dia útil`);
      if (it.isPartial !== (no < mes)) e(`${it.month}: isPartial ${it.isPartial}, regra ${no < mes} (${no} de ${mes} DU)`);
    }
    if (!flag('quieto')) console.log(`  ${it.month} ${it.from}..${it.effectiveTo} ${it.variationPercentage.padStart(10)} ${it.isPartial}`);
  });
  // D-3: mês omitido só nas pontas e só sem dia útil
  if (fer && tipo === 'Cdi' && d.effectiveTo) {
    const ate = ms.length ? ms[0].month : dia1(d.effectiveTo);
    for (let m = dia1(from); m < ate && m < d.effectiveTo; m = addM(m, 1))
      if (dus(max(from, m), min(d.effectiveTo, addM(m, 1))).length) e(`mês ${m} omitido no início com dia útil`);
    if (ms.length) for (let m = addM(ms.at(-1).month, 1); m < d.effectiveTo; m = addM(m, 1))
      if (dus(m, min(d.effectiveTo, addM(m, 1))).length) e(`mês ${m} omitido no fim com dia útil`);
  }
  if (!flag('sem-acumulado')) {
    for (const it of ms) {
      const a = await get(`/api/indexes/${tipo}/accumulated?from=${it.from}&to=${it.effectiveTo}`);
      if (a.s !== 200) { e(`${it.month}: accumulated ${a.s} ${a.t.slice(0, 150)}`); continue; }
      if (U(a.j.data.accumulatedPercentage, 6) !== U(it.variationPercentage, 6)) e(`${it.month}: item ${it.variationPercentage}, acumulado ${a.j.data.accumulatedPercentage}`);
      if (a.j.data.effectiveTo !== it.effectiveTo) e(`${it.month}: effectiveTo item ${it.effectiveTo}, acumulado ${a.j.data.effectiveTo}`);
    }
    const p = await get(`/api/indexes/${tipo}/accumulated?from=${from}&to=${to}`);
    if (ms.length && p.s !== 200) e(`período: accumulated ${p.s} com mensal não vazio: ${p.t.slice(0, 150)}`);
    if (!ms.length && p.s === 200) e(`mensal vazio com accumulated 200 (${p.j.data.accumulatedPercentage})`);
    if (ms.length && p.s === 200) {
      if (p.j.data.effectiveTo !== d.effectiveTo) e(`effectiveTo ${d.effectiveTo}, acumulado ${p.j.data.effectiveTo}`);
      let f = 10n ** 20n; for (const it of ms) f = f * (10n ** 20n + U(it.variationPercentage, 6) * 10n ** 12n) / 10n ** 20n;
      const dif = (f - 10n ** 20n) - U(p.j.data.accumulatedPercentage, 6) * 10n ** 12n;   // em 1e-18 p.p.
      const c2 = Math.round(Number(f - 10n ** 20n) / 1e16) / 100, a2 = Math.round(Number(p.j.data.accumulatedPercentage) * 100) / 100;
      console.log(`  acumulado do período ${p.j.data.accumulatedPercentage}; composição − acumulado = ${(Number(dif) / 1e18).toExponential(2)} p.p.; em 2 casas ${c2} x ${a2}${c2 !== a2 ? ' (CA-21 DIFERE)' : ''}`);
    }
  }
  if (flag('cotacoes')) for (const it of ms) {
    const q = tipo === 'Cdi' ? await get(`/api/indexes/Cdi?from=${it.from}&to=${addD(it.effectiveTo, -1)}`)
                             : await get(`/api/indexes/Ipca?from=${it.month}&to=${it.month}`);
    const lista = q.j?.data ?? [];
    if (tipo === 'Cdi') {
      const usados = fer ? lista.filter(x => du(x.referenceDate)) : lista;
      if (fer && usados.length !== dus(it.from, it.effectiveTo).length) e(`${it.month}: ${usados.length} cotações em dia útil para ${dus(it.from, it.effectiveTo).length} DU`);
      if (fer && usados.length !== lista.length) e(`${it.month}: ${lista.length - usados.length} cotações em dia não útil`);
      const calc = cdiPct(usados.map(x => x.value));
      if (calc !== U(it.variationPercentage, 6)) e(`${it.month}: item ${it.variationPercentage}, recálculo RN-09 ${fmt6(calc)}`);
    } else if (lista.length !== 1) e(`${it.month}: ${lista.length} cotações de IPCA`);
    else if (U(lista[0].value, 6) !== U(it.variationPercentage, 6)) e(`${it.month}: item ${it.variationPercentage}, publicado ${lista[0].value}`);
  }
}
console.log(erros.length ? erros.map(x => '  DIVERGE ' + x).join('\n') : `  OK (${ms?.length} itens, effectiveTo ${d.effectiveTo})`);
EOF
```

`fuzz15.mjs` — sorteia períodos com semente fixa e compara o `/monthly` com o `/accumulated`. Grava
os períodos com itens para a amostragem completa do A10:

```bash
cat > "$QA/js/fuzz15.mjs" <<'EOF'
// uso: node fuzz15.mjs <base> <Cdi|Ipca> <n> <semente> <de> <ate> <arquivo de períodos com itens>
import { writeFileSync } from 'node:fs';
const [base, tipo, nS, sem, de, ate, saida] = process.argv.slice(2);
let s = Number(sem) | 0;
const rnd = () => { s = s + 0x6D2B79F5 | 0; let t = Math.imul(s ^ s >>> 15, 1 | s); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };
const Dt = x => new Date(x + 'T00:00:00Z'), S = d => d.toISOString().slice(0, 10);
const addD = (x, n) => { const d = Dt(x); d.setUTCDate(d.getUTCDate() + n); return S(d); };
const int = n => Math.floor(rnd() * n), dia1 = x => x.slice(0, 8) + '01', vao = (Dt(ate) - Dt(de)) / 864e5;
const par = () => { let f = addD(de, int(vao)); if (rnd() < .2) f = dia1(f); const k = rnd();
  let t = k < .1 ? f : k < .2 ? addD(f, -1 - int(40)) : addD(f, 1 + int(900)); if (k >= .2 && rnd() < .2) t = dia1(t); return [f, t]; };
const get = async p => { const r = await fetch(base + p); const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {} return { s: r.status, t, j }; };
const hist = {}, vazio400 = {}, div = [], comItens = [];
for (let i = 0; i < Number(nS); i++) {
  const [f, t] = par(), q = `from=${f}&to=${t}`;
  const m = await get(`/api/indexes/${tipo}/monthly?${q}`), a = await get(`/api/indexes/${tipo}/accumulated?${q}`);
  const vazio = m.s === 200 && Array.isArray(m.j?.data?.months) && m.j.data.months.length === 0;
  const k = `acumulado ${a.s} / mensal ${m.s}${m.s === 200 ? (vazio ? ' vazio' : ' com itens') : ''}`; hist[k] = (hist[k] || 0) + 1;
  const ruim = x => div.push(`${q}: ${x}\n      mensal ${m.t.slice(0, 180)}\n      acum.  ${a.t.slice(0, 180)}`);
  if (m.s >= 500 || a.s >= 500) ruim('500');
  else if (a.s === 200) {
    if (m.s !== 200 || vazio) ruim('acumulado 200 e mensal sem itens');
    else if (m.j.data.effectiveTo !== a.j.data.effectiveTo) ruim('effectiveTo diferente');
    else comItens.push(`${f} ${t}`);
  } else if (a.s === 400 && m.s === 400) { if (m.j?.message !== a.j?.message) ruim('400 com mensagens diferentes'); }
  else if (a.s === 400 && vazio) { if (m.j.data.effectiveTo !== null) ruim('vazio com effectiveTo'); vazio400[a.j?.message] = (vazio400[a.j?.message] || 0) + 1; }
  else ruim('combinação inesperada');
}
writeFileSync(saida, comItens.join('\n'));
console.log(tipo, JSON.stringify(hist, null, 1));
console.log('mensagens do acumulado quando o mensal vem vazio:'); for (const [k, v] of Object.entries(vazio400)) console.log(`  ${v}x ${k}`);
console.log(`${div.length} divergências`); div.slice(0, 30).forEach(x => console.log('  ' + x));
EOF
```

`regressao15.mjs` — as mesmas requisições à fase e à `main`, comparando status e corpo byte a byte:

```bash
cat > "$QA/js/regressao15.mjs" <<'EOF'
// uso: node regressao15.mjs <fase> <main> <n> <semente> <de> <ate>
const [fase, main, nS, sem, de, ate] = process.argv.slice(2);
let s = Number(sem) | 0;
const rnd = () => { s = s + 0x6D2B79F5 | 0; let t = Math.imul(s ^ s >>> 15, 1 | s); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };
const Dt = x => new Date(x + 'T00:00:00Z'), S = d => d.toISOString().slice(0, 10);
const addD = (x, n) => { const d = Dt(x); d.setUTCDate(d.getUTCDate() + n); return S(d); };
const int = n => Math.floor(rnd() * n), vao = (Dt(ate) - Dt(de)) / 864e5;
const rotas = [
  '/api/indexes/PreFixed/accumulated?from=2026-01-01&to=2026-02-01', '/api/indexes/1/accumulated?from=2026-01-01&to=2026-02-01',
  '/api/indexes/Cdi/accumulated?from=2026-10-01&to=2026-10-01', '/api/indexes/Cdi/accumulated?from=2026-10-10&to=2026-10-01',
  '/api/indexes/Cdi/accumulated?from=abc&to=2026-10-01', '/api/indexes/Cdi/accumulated?from=2026-10-01',
  '/api/indexes/cdi/accumulated?from=2019-12-31&to=2020-02-01', '/api/indexes/Ipca/accumulated?from=2019-12-01&to=2020-02-01',
  '/api/indexes/%20Cdi%20?from=2026-10-01&to=2026-10-05', '/api/indexes/Cdi/accumulated?from=9999-01-01&to=9999-12-31',
  '/api/indexes/Cdi/accumulated?from=2026-11-01&to=2027-01-20', '/api/indexes/Ipca/accumulated?from=2026-01-01&to=2027-01-20',
  '/api/indexes/Cdi?from=2026-11-01&to=2027-01-20', '/api/indexes/Ipca?from=2020-01-01&to=2027-01-20'];
for (let i = 0; i < Number(nS); i++) {
  const f = addD(de, int(vao)), k = rnd(), t = k < .1 ? f : k < .2 ? addD(f, -1 - int(40)) : addD(f, 1 + int(900));
  for (const tp of ['Cdi', 'Ipca']) rotas.push(`/api/indexes/${tp}/accumulated?from=${f}&to=${t}`, `/api/indexes/${tp}?from=${f}&to=${t < f ? t : S(new Date(Math.min(Dt(t), Dt(addD(f, 45)))))}`);
}
let iguais = 0; const dif = [];
for (const r of rotas) {
  const [a, b] = await Promise.all([fase, main].map(async u => { const x = await fetch(u + r); return { s: x.status, t: await x.text() }; }));
  if (a.s === b.s && a.t === b.t) iguais++; else dif.push(`${r}\n    fase ${a.s} ${a.t.slice(0, 200)}\n    main ${b.s} ${b.t.slice(0, 200)}`);
}
console.log(`${rotas.length} requisições: ${iguais} iguais, ${dif.length} diferentes`); dif.slice(0, 20).forEach(x => console.log('  ' + x));
EOF
```

`carga15.mjs` — N leituras da mesma URL com K simultâneas. Imprime o histograma de status, os
tempos, o tamanho e quantos corpos 200 distintos apareceram:

```bash
cat > "$QA/js/carga15.mjs" <<'EOF'
// uso: node carga15.mjs <url> <total> <simultâneas> [MÉTODO]
import { createHash } from 'node:crypto';
const [url, totS, parS, metodo = 'GET'] = process.argv.slice(2), tot = +totS, par = +parS;
const res = []; let i = 0;
const um = async () => { while (i < tot) { i++; const t0 = performance.now();
  try { const r = await fetch(url, { method: metodo }); const b = await r.text();
        res.push({ s: r.status, ms: performance.now() - t0, n: b.length, h: createHash('sha1').update(b).digest('hex').slice(0, 10), b: r.status >= 400 ? b.slice(0, 200) : '' }); }
  catch (x) { res.push({ s: 'ERR ' + (x.cause?.code ?? x.message), ms: performance.now() - t0, n: 0, h: '-', b: '' }); } } };
const t0 = performance.now(); await Promise.all([...Array(par)].map(um)); const tt = performance.now() - t0;
const hist = {}; for (const r of res) hist[r.s] = (hist[r.s] || 0) + 1;
const ms = res.map(r => r.ms).sort((a, b) => a - b), q = p => ms[Math.min(ms.length - 1, Math.floor(p * ms.length))].toFixed(0);
const corpos = {}; for (const r of res.filter(r => r.s === 200)) corpos[r.h] = (corpos[r.h] || 0) + 1;
console.log(`${metodo} x${tot}, ${par} simultâneas, ${(tt / 1000).toFixed(1)} s: ${JSON.stringify(hist)}; p50 ${q(.5)} ms, p95 ${q(.95)} ms, máx ${q(1)} ms; ${res[0]?.n} B; corpos 200 distintos ${JSON.stringify(corpos)}`);
const ruim = res.find(r => typeof r.s !== 'number' || r.s >= 429); if (ruim) console.log('  primeiro problema:', ruim.s, ruim.b);
EOF
```

## Cenários

Legenda: **BUG** quando a resposta contraria a especificação, a spec da fase, o README ou uma regra
do agente. **RISCO** quando é defensável pela spec, mas surpreende o front ou quem usa a API.
**NÃO CONCLUSIVO** quando o cenário rodou e não produziu a situação que queria provar. Cada cenário
traz prioridade (P1 a P3), parte e tempo estimado.

Severidade dos bugs no relatório:

- **alta**:
  - qualquer 500 com entrada pela API;
  - item com variação ou `effectiveTo` diferentes do `/accumulated` chamado com o `from` e o
    `effectiveTo` dele;
  - item do CDI diferente do recálculo da RN-09 a partir das cotações listadas, ou item do IPCA
    diferente da variação publicada do mês;
  - `effectiveTo` da resposta diferente do `/accumulated` do período, com lista não vazia;
  - mês do meio ausente (buraco), ou lacuna anterior à última cotação devolvendo 200;
  - lista vazia onde o `/accumulated` dá 200;
  - item depois da última cotação;
  - `isPartial` diferente da regra da D-4 (critério da fase);
  - cotação nova invisível sem reinício (cache);
  - leitura com 429;
  - `indexType` composto (`Cdi,Ipca`) aceito com 200;
  - qualquer resposta do `/accumulated` ou de `GET /api/indexes` diferente da `main` para os mesmos
    dados (regressão).
- **média**:
  - entrada malformada tratada de forma diferente do `/accumulated` (status ou mensagem);
  - erro fora do envelope (`ProblemDetails`), com `data` não nulo, sem `Content-Type` JSON ou com
    mensagem em inglês;
  - `months` nulo em vez de `[]`, ou `effectiveTo` ausente em vez de `null`;
  - chaves fora da ordem da D-7;
  - meses fora de ordem ou repetidos;
  - resposta incoerente durante a escrita de cotações (corpo misturado de dois estados);
  - 500 só com dado sujo semeado por SQL (B10) ou só acima de 50 leituras simultâneas;
  - 121 itens com p95 acima de 2 s ou acima de 10 vezes o `/accumulated` do mesmo período, com a
    máquina sem outra carga.
- **baixa**:
  - escala ou formato do literal sem efeito de valor (`0.0200` contra `0.020000`, `0` contra
    `0.000000`);
  - divergência de documentação (README, `.http`, Swagger contra a resposta real);
  - mensagem que não ajuda (por exemplo, a lacuna do IPCA antes de 2020 sem dizer que a série começa
    em 01/2020);
  - CA-21 do front diferente em 2 casas, ou composição dos itens mais de 1e-4 ponto percentual longe
    do acumulado (a D-1 estima 6e-5 em 120 meses).

### Parte A — Pilha `qaf15a`, cotações reais, só leitura

Em toda a Parte A, `B=$BA`. Nenhum cenário desta parte escreve no banco.

#### QA15-A00 — Reconhecimento e linha de base [P1, A, 10 min]

```bash
sqa "$FOTO"; sqa "select min(date), max(date), count(*) from holiday"
L=$(curl -s "$B/api/indexes/Cdi?from=$(date -d "$T -30 days" +%F)&to=$T" | node -e "const d=JSON.parse(require('fs').readFileSync(0,'utf8')).data; console.log(d.at(-1).referenceDate)")
C=$(proxdu $L)
M=$(curl -s "$B/api/indexes/Ipca?from=$(date -d "$T -400 days" +%F)&to=$T" | node -e "const d=JSON.parse(require('fs').readFileSync(0,'utf8')).data; console.log(d.at(-1).referenceDate.slice(0,7))")
echo "T=$T L=$L C=$C M=$M" | tee "$QA/a/simbolos.txt"
curl -s -D - -o /dev/null "$B/api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20" | tr -d '\r' | grep -iE '^(HTTP|server|content-type|date)'
docker logs qaf15a-fase 2>&1 | grep -iE 'hosting environment|listening|fail|exception' | head -5
```

Esperado: `Server: Kestrel`, `application/json; charset=utf-8`, ambiente `Development`, nenhum
`fail:` ao subir; a cópia igual à foto do Compose; L, C e M registrados. Todos os cenários seguintes
usam esses símbolos.

#### QA15-A01 — `indexType` na rota [P1, A, 20 min]

Cada valor vai no segmento da rota, com uma query válida:

```bash
Q='from=2026-09-16&to=2027-01-20'
for x in Cdi cdi CDI cDi Ipca ipca IPCA PreFixed prefixed PREFIXED \
         1 2 0 -1 +1 %2B1 01 1.0 %201 1%20 0x1 3 99999999999 \
         Cdi,Ipca Ipca,Cdi Cdi,PreFixed Cdi%2CIpca 'Cdi|Ipca' 'Cdi;Ipca' Cdi,1 \
         %20Cdi Cdi%20 %20Cdi%20 Cdi%09 Cdi%0A Cdi%00 \
         Cd%C4%B1 CD%C4%B0 %EF%BC%A3di Cdi%E2%80%8B Foo '' ; do
  echo "== [$x]"; cmp15 "$x" "$Q"; done 2>&1 | tee "$QA/a/a01.txt"
cmp15 "$(printf 'C%.0s' {1..5000})" "$Q"
```

Esperado, em cada linha: o `/monthly` com o mesmo status e a mesma mensagem do `/accumulated`.

- `Cdi`, `cdi`, `CDI`, `cDi` (e os de IPCA) devem dar 200, com corpo igual ao de `Cdi` e
  `"indexType":"Cdi"` canônico no JSON. O README diz que o indexador vai "sem diferenciar
  maiúsculas".
- Os `PreFixed` devem dar 400 "Só há cotação para CDI e IPCA.".
- Número em qualquer forma (`1`, `+1`, `01`, `1.0`, `0x1`, `3`, `-1`, ` 1`) deve dar 400 "O valor do
  campo 'indexType' é inválido.", como `/api/indexes/1` no README.
- `Cdi,Ipca` e variantes devem dar 400. Um enum combinado por vírgula que chegue ao caso de uso como
  valor 3 é o risco aqui.
- Unicode parecido (`ı` turco, `İ`, fullwidth, espaço de largura zero) e o segmento de 5000
  caracteres devem dar 400 ou 404, nunca 500.

Classificação:

- BUG (alta): qualquer 500; `Cdi,Ipca` ou `Cdi,1` com 200 (que `indexType` sai?); `+1`, `01` ou
  `1.0` com 200 e `indexType` diferente de `Cdi`.
- BUG (média): `/monthly` diferente do `/accumulated` na mesma linha.
- Herdado (risco 3 da F12): `%20Cdi%20` aceito nas duas rotas. Só registre se o `/monthly` divergir.
- RISCO (baixa): `+1`, `01` ou `1.0` aceitos como `Cdi` nas duas rotas (fura a regra "por número
  dá 400" do README).

#### QA15-A02 — Datas malformadas e formatos alternativos [P1, A, 25 min]

Cada valor vai em `from` (com `to` válido) e depois em `to` (com `from` válido):

```bash
VALS="2026-09-16 2026-9-16 2026/09/16 20260916 09/16/2026 16/09/2026 01/02/2026 16-09-2026 16.09.2026
2026-09-16T00:00:00 2026-09-16T12:00:00Z 2026-09-16T23:59:59-03:00 2026-09-16%2000:00 2026-09-16Z
Sep%2016%202026 16%20set%202026 %202026-09-16 2026-09-16%20 %2B2026-09-16 2026-09-16%0A 2026-09-16%00
2026-02-29 2024-02-29 2026-02-30 2026-04-31 2026-13-01 2026-00-10 2026-09-00 0000-01-01 10000-01-01
-2026-01-01 %EF%BC%92%EF%BC%90%EF%BC%92%EF%BC%96-09-16 %D9%A2%D9%A0%D9%A2%D9%A6-09-16 2026-09-16,2026-09-17
null undefined NaN true 1 0 %7B%7D %5B%5D"
for v in $VALS; do echo "== from=$v"; cmp15 Cdi "from=$v&to=2027-01-20"; done 2>&1 | tee "$QA/a/a02-from.txt"
for v in $VALS; do echo "== to=$v";   cmp15 Cdi "from=2026-09-01&to=$v";   done 2>&1 | tee "$QA/a/a02-to.txt"
for v in 01/02/2026 16/09/2026 2026-9-16; do for lang in pt-BR en-US tr-TR; do
  echo "== from=$v Accept-Language: $lang"; cmp15 Ipca "from=$v&to=2026-12-31" "Accept-Language: $lang"; done; done
cmp15 Cdi "from=$(printf '9%.0s' {1..5000})&to=2027-01-20"; cmp15 Cdi "from=$(printf '9%.0s' {1..20000})&to=2027-01-20"
```

Esperado:

- Só `yyyy-MM-dd` válido dá 200. O resto deve dar 400 "O valor do campo 'from' é inválido." (ou
  `'to'`), no envelope, igual nas duas rotas.
- Datas inexistentes (`2026-02-29`, `2026-02-30`, `2026-04-31`, mês 13 ou 00, dia 00, ano 0000 ou de
  5 dígitos) sempre dão 400 e nunca 500. `2024-02-29` é válida.
- `Accept-Language` não muda a leitura: `01/02/2026` é a mesma data com `pt-BR`, `en-US` e `tr-TR`.
- Os valores de 5000 e 20000 caracteres dão 400 ou 414, nunca 500.
- Nas linhas aceitas, o `from` e o `to` ecoados saem em `yyyy-MM-dd`.

Classificação:

- BUG (alta): 500.
- BUG (média): formato aceito numa rota e recusado na outra; leitura que muda com
  `Accept-Language`; erro em `ProblemDetails` ou em inglês ("The value ... is not valid").
- Herdado (risco 1 da F12): `01/02/2026` lido como 2 de janeiro, `2026-9-16`, `2026/09/16` e data
  com hora aceitos nas duas rotas. Registre só a lista do que o `/monthly` aceita, para a correção
  futura.
- RISCO (baixa): `null`, `undefined` ou `NaN`, que um front com bug mandaria, sem a mensagem de
  "inválido".

#### QA15-A03 — Parâmetros ausentes, vazios, repetidos, extras e com outra caixa [P1, A, 15 min]

```bash
for q in '' 'to=2027-01-20' 'from=2026-09-16' 'from=&to=2027-01-20' 'from=2026-09-16&to=' 'from&to' 'from=&to=' \
  'from=2026-09-16&from=2026-10-01&to=2027-01-20' 'from=2026-10-01&from=2026-09-16&to=2027-01-20' \
  'from=2026-09-16&to=2027-01-20&to=2026-10-01' 'from=2026-09-16&from=abc&to=2027-01-20' 'from=abc&from=2026-09-16&to=2027-01-20' \
  'FROM=2026-09-16&TO=2027-01-20' 'From=2026-09-16&To=2027-01-20' 'from=2026-09-16&TO=2027-01-20&to=2026-10-01' \
  'from=2026-09-16&to=2027-01-20&indexType=Ipca' 'from=2026-09-16&to=2027-01-20&months=1&page=2&pageSize=1&format=csv' \
  'from%5B%5D=2026-09-16&to=2027-01-20' 'from%5B0%5D=2026-09-16&to=2027-01-20' 'from=2026-09-16;to=2027-01-20' \
  'from=2026%2D09%2D16&to=2027%2D01%2D20' '&&from=2026-09-16&&to=2027-01-20&' 'from=2026-09-16&to=2027-01-20&from' ; do
  echo "== ?$q"; cmp15 Cdi "$q"; done 2>&1 | tee "$QA/a/a03.txt"
curl -s -X GET -H 'Content-Type: application/json' -d '{"from":"2020-01-01"}' "$B/api/indexes/Cdi/monthly?from=2026-09-16&to=2027-01-20" | head -c 120; echo
```

Esperado:

- Ausente ou vazio dá 400 "O campo 'from' é obrigatório." (ou `'to'`). Registre qual mensagem
  sai sem nenhum dos dois e com os dois vazios, igual ao `/accumulated`.
- Chaves em outra caixa (`FROM`, `From`) dão 200 com o mesmo corpo da forma minúscula.
- `indexType=Ipca` na query não muda o `indexType` da rota: a resposta continua `"Cdi"`.
- Parâmetros extras são ignorados, com o mesmo corpo.
- Valor codificado (`%2D`) dá 200.
- O corpo num `GET` é ignorado.

Classificação:

- BUG (média): query mudando o `indexType` da rota; comportamento diferente do `/accumulated`.
- Herdado (risco 2 da F12): parâmetro repetido usa o primeiro valor sem aviso. Confirme que vale
  igual nas duas rotas, inclusive quando o primeiro é inválido e o segundo válido (e o contrário).

#### QA15-A04 — Caminho e método [P2, A, 10 min]

```bash
Q='from=2026-09-16&to=2027-01-20'
for p in Cdi/monthly Cdi/monthly/ Cdi/Monthly CDI/MONTHLY Cdi/monthly/x Cdi/monthly.json Cdi%2Fmonthly Cdi/./monthly \
         Cdi/../Cdi/monthly /monthly monthly Cdi/monthly%20 Cdi//monthly; do
  printf '%-22s' "$p"; curl -s -g --path-as-is -o "$QA/out/c.json" -w '%{http_code} ' "$B/api/indexes/$p?$Q"; head -c 120 "$QA/out/c.json"; echo; done
curl -s -o /dev/null -w 'path maiúsculo: %{http_code}\n' "$B/API/INDEXES/cdi/MONTHLY?$Q"
for m in HEAD OPTIONS POST PUT PATCH DELETE TRACE; do for r in monthly accumulated; do
  printf '%-8s %-12s' $m $r; curl -s -X $m -o "$QA/out/c.json" -D "$QA/out/h.txt" -w '%{http_code} ' "$B/api/indexes/Cdi/$r?$Q"
  grep -iE '^(allow|content-type|content-length):' "$QA/out/h.txt" | tr -d '\r' | paste -sd' '; done; done
curl -s -o /dev/null -w 'Accept xml: %{http_code} %{content_type}\n' -H 'Accept: application/xml' "$B/api/indexes/Cdi/monthly?$Q"
curl -s -o /dev/null -w 'Accept text: %{http_code} %{content_type}\n' -H 'Accept: text/plain' "$B/api/indexes/Cdi/monthly?$Q"
```

Esperado:

- A rota não diferencia maiúsculas no caminho, e a barra final dá 200 com o mesmo corpo.
- Segmento extra ou sufixo dá 404.
- `/api/indexes/monthly` cai na rota de cotações com `indexType` "monthly" e dá 400 inválido. É
  efeito de rota, não bug.
- `HEAD` dá 200 sem corpo.
- `POST`, `PUT`, `PATCH`, `DELETE` e `TRACE` dão 405 com `Allow`, igual ao `/accumulated`.
- `Accept` XML ou texto continua JSON (ou 406), igual ao `/accumulated`.
- Nunca 500.

Classificação:

- BUG (média): método ou caminho com status diferente do `/accumulated`.
- RISCO (baixa): `HEAD` com corpo; 405 sem `Allow`.

#### QA15-A05 — Envelope e mensagens de erro [P1, A, 15 min]

Junte os corpos de erro dos blocos A01 a A04, e os dos A09, B06, B09 e B10 quando existirem.
Para cada um, confira:

- `Content-Type: application/json; charset=utf-8`;
- chaves `statusCode, success, message, data`, nessa ordem, com `statusCode` igual ao status HTTP,
  `success` falso e `data` nulo;
- `message` em português, com acentos em UTF-8 correto (`não` = `6e c3 a3 6f`), sem nome de classe,
  sem `Exception`, sem pilha (`   at `) e sem `errors` do `ProblemDetails`.

```bash
for u in "Cdi/monthly?from=2026-10-10&to=2026-10-01" "Cdi/monthly?from=2026-10-01&to=2026-10-01" "Ipca/monthly?from=2026-10-10&to=2026-10-01" \
         "Cdi/monthly?from=2016-01-01&to=2026-01-02" "PreFixed/monthly?from=2026-01-01&to=2026-02-01" "1/monthly?from=2026-01-01&to=2026-02-01" \
         "Cdi/monthly?from=2026-10-01" "Cdi/monthly?to=2026-10-01" "Cdi/monthly" "Cdi/monthly?from=abc&to=2026-10-01" \
         "1/monthly" "PreFixed/monthly?from=2026-10-01&to=2026-10-01" "PreFixed/monthly?from=2026-10-10&to=2026-10-01" \
         "Foo/monthly?from=abc" "Cdi/monthly?from=2016-01-01&to=2026-01-02&from=2026-10-10" ; do
  curl -s -D "$QA/out/h.txt" -o "$QA/out/c.json" "$B/api/indexes/$u"
  printf '%s\n  %s | %s\n' "$u" "$(grep -i '^content-type' "$QA/out/h.txt" | tr -d '\r')" "$(cat "$QA/out/c.json")"
  od -c "$QA/out/c.json" | grep -q '303' && echo "  (acentos em UTF-8)"; done | tee "$QA/a/a05.txt"
```

Esperado: as mensagens da RN-20 e da RN-13, iguais às do `/accumulated` para a mesma causa:

- "A data inicial não pode ser posterior à data final.";
- "O período de 2026-10-01 a 2026-10-01 está vazio: no CDI a data final não entra no acumulado, ..."
  (texto inteiro igual ao do `/accumulated`);
- "O período não pode passar de 120 meses: com início em 2016-01-01, a data final vai até
  2026-01-01.";
- "Só há cotação para CDI e IPCA.";
- "O valor do campo 'indexType' é inválido.";
- "O campo 'to' é obrigatório.".

Registre a ordem das validações quando há duas causas juntas. Exemplos: `PreFixed` com `from > to`;
indexador inválido sem datas; limite de 120 meses com `from` repetido. A ordem deve ser a mesma do
`/accumulated` onde a causa existe nos dois.

Classificação:

- BUG (média): fora do envelope, `data` não nulo, inglês, pilha.
- Herdado (L-07 do front): mensagem com data ISO e nome de campo (`'from'`). Não reabre.

#### QA15-A06 — Varredura completa com dados reais [P1, A, 30 min]

O núcleo da Parte A: a série inteira, item a item, contra o `/accumulated`, contra o recálculo da
RN-09 a partir de `GET /api/indexes/Cdi` e contra a variação publicada do IPCA.

```bash
mensal Cdi  2020-01-01 2030-01-01 --cotacoes --salva="$QAW/a/cdi-serie.json"  | tee "$QA/a/a06-cdi.txt"
mensal Ipca 2020-01-01 2030-01-01 --cotacoes --salva="$QAW/a/ipca-serie.json" | tee "$QA/a/a06-ipca.txt"
for y in 2020 2021 2022 2023 2024 2025; do mensal Cdi $y-03-17 $((y+1))-02-11 --cotacoes --quieto; mensal Ipca $y-03-17 $((y+1))-02-11 --cotacoes --quieto; done | tee "$QA/a/a06-janelas.txt"
mensal Cdi 2026-09-01 2026-11-01 --cotacoes     # caso 1-real da spec
```

Esperado:

- `OK` em todas as chamadas.
- CDI: um item por mês de 2020-01 até o mês de C (cerca de 84 itens). Janeiro de 2020 começa em
  2020-01-01 e não é parcial (01/01 é feriado; a 1ª cotação é de 2020-01-02). Todos são não parciais,
  exceto o último quando C não é dia 1. O `effectiveTo` da resposta é C.
- IPCA: um item por mês de 2020-01 até M, cada um igual à variação publicada do mês. O
  `effectiveTo` da resposta é o último dia de M.
- Âncoras externas:
  - CDI 2026-09 `1.081673` e 2026-10 `1.071982` (Calculadora do Cidadão, caso 1-real e "A confirmar
    1" da spec);
  - IPCA 2020-01 `0.21`, 2020-05 `-0.38`, 2022-07 `-0.68`, 2022-08 `-0.36` e 2022-09 `-0.29` (SGS
    433).
- A composição dos itens fica a até 1e-4 ponto percentual do acumulado do período (D-1). Registre o
  valor medido nas duas séries.

Classificação:

- BUG (alta): qualquer `DIVERGE` de variação, `effectiveTo`, recálculo, publicado, buraco, mês omitido
  com dia útil ou `isPartial`.
- Se a série inteira der 400 de lacuna, é buraco na cópia do Compose, não a fase. Confira se o
  `/accumulated` dá o mesmo 400 e se `GET /api/indexes` confirma a falta. Nesse caso registre e
  repita a varredura em janelas que não passem pelo buraco.
- RISCO (baixa): composição a mais de 1e-4 p.p. do acumulado.

#### QA15-A07 — Oráculo externo: SGS 4391 e 433 [P2, A, 15 min, decisão 2]

Depende de internet até `api.bcb.gov.br` (nenhum dado do projeto vai na requisição):

```bash
DF=$(date -d "$T" +%d/%m/%Y)
curl -s "https://api.bcb.gov.br/dados/serie/bcdata.sgs.4391/dados?formato=json&dataInicial=01/01/2020&dataFinal=$DF" > "$QA/a/sgs4391.json"
curl -s "https://api.bcb.gov.br/dados/serie/bcdata.sgs.433/dados?formato=json&dataInicial=01/01/2020&dataFinal=$DF"  > "$QA/a/sgs433.json"
node -e "
const fs=require('fs'), src=t=>JSON.parse(t,(k,v,c)=>typeof v==='number'?c.source:v);
const sg=f=>Object.fromEntries(JSON.parse(fs.readFileSync(f,'utf8')).map(x=>[x.data.slice(6)+'-'+x.data.slice(3,5),x.valor]));
const r2=s=>{const n=Number(s);return (Math.round(Math.abs(n)*100+1e-9)/100*Math.sign(n)).toFixed(2)};
for (const [arq,sgs,tipo] of [['cdi-serie.json','sgs4391.json','Cdi'],['ipca-serie.json','sgs433.json','Ipca']]) {
  const ms=src(fs.readFileSync('$QAW/a/'+arq,'utf8')).data.months, o=sg('$QAW/a/'+sgs); let ok=0;
  for (const it of ms) { if (it.isPartial) continue; const k=it.month.slice(0,7), ref=o[k];
    if (ref===undefined) { console.log(tipo,k,'sem valor no SGS'); continue; }
    const igual = tipo==='Cdi' ? r2(it.variationPercentage)===Number(ref).toFixed(2) : Number(it.variationPercentage)===Number(ref);
    if (igual) ok++; else console.log(tipo,k,'API',it.variationPercentage,'SGS',ref); }
  console.log(tipo, ok, 'de', ms.filter(x=>!x.isPartial).length, 'meses cheios iguais ao SGS'); }"
```

Esperado: todo mês cheio de IPCA exatamente igual à série 433, e todo mês cheio de CDI igual à 4391
arredondado em 2 casas.

Classificação:

- BUG (alta): diferença de 0,02 ou mais no CDI, sinal de dia útil a mais ou a menos no calendário
  (cruze com o A08, linha 18). Também qualquer diferença no IPCA quando `GET /api/indexes/Ipca`
  mostra o valor certo.
- Observação: diferença de 0,01 no CDI com o percentual a menos de 0,001 de um meio (`x,xx5`), que é
  arredondamento.
- Herdado (importação, anterior à fase): diferença no IPCA quando a cotação gravada já difere do SGS.
- Sem internet: `NÃO EXECUTADO`.

#### QA15-A08 — Virada de ano, feriado no dia 1, Carnaval, Semana Santa e 20/11 [P1, A, 25 min]

Cada linha roda com `mensal <tipo> <from> <to> --cotacoes`. O script confere variação, recálculo,
`isPartial` e omissão pela regra. A coluna "Esperado" é para o executor reconhecer a estrutura.

| # | Tipo | from → to | Esperado |
|---|---|---|---|
| 1 | Cdi | 2024-12-02 → 2025-01-02 | 1 item (dez/2024, até 2025-01-01, não parcial); janeiro omitido (`[01/01, 02/01)` sem DU); `effectiveTo` 2025-01-02 |
| 2 | Cdi | 2024-12-02 → 2025-01-03 | 2 itens; janeiro `[01-01, 01-03)`, 1 DU, parcial |
| 3 | Cdi | 2024-12-02 → 2024-12-31 | dezembro parcial se 31/12/2024 é DU no calendário (o script decide pela tabela) |
| 4 | Cdi | 2025-01-01 → 2025-01-02 | 200, `months: []`, `effectiveTo: null`; o `/accumulated` dá 400 (D-5, por desenho) |
| 5 | Cdi | 2025-12-31 → 2026-01-02 | dez/2025 `[12-31, 01-01)`, 1 DU, parcial; janeiro omitido |
| 6 | Cdi | 2021-12-31 → 2022-01-04 | 01/01/2022 sábado: dez 1 DU parcial; jan `[01-01, 01-04)` só 03/01, parcial |
| 7 | Cdi | 2022-12-30 → 2023-01-03 | 01/01/2023 domingo: dez 1 DU parcial; jan só 02/01, parcial |
| 8 | Cdi | 2023-12-29 → 2024-01-02 | 01/01/2024 segunda: dez 1 DU parcial; janeiro omitido |
| 9 | Cdi | 2020-12-31 → 2021-01-05 | 01/01/2021 sexta: dez 1 DU parcial; jan só 04/01, parcial |
| 10 | Ipca | 2025-12-15 → 2026-01-10 | dez/2025 (de 12-15) e jan/2026 (até 01-10), não parciais, iguais ao publicado |
| 11 | Ipca | 2020-12-31 → 2021-01-01 | dez/2020 e jan/2021 inteiros, não parciais |
| 12 | Cdi | 2025-05-01 → 2025-06-01 e 2025-05-02 → 2025-06-01 | mesma variação, os dois não parciais (01/05 feriado, 02/05 1º DU) |
| 13 | Cdi | 2025-04-30 → 2025-05-02 | abril `[04-30, 05-01)` parcial; maio omitido; `effectiveTo` 2025-05-02 |
| 14 | Cdi | 2025-03-01 → 2025-03-05 | 200 vazio, `null` (03 e 04/03 Carnaval) |
| 15 | Cdi | 2025-03-01 → 2025-03-06 | 1 item `[03-01, 03-06)`, 1 DU (05/03, Quarta de Cinzas é DU na ANBIMA), parcial |
| 16 | Cdi | 2025-03-04 → 2025-04-01 | março não parcial (nenhum DU antes de 05/03) |
| 17 | Cdi | 2025-04-18 → 2025-04-22 | 200 vazio (Sexta-feira Santa, fim de semana, Tiradentes) |
| 18 | Cdi | 2023-11-01 → 2023-12-01 e 2024-11-01 → 2024-12-01 | 20/11/2023 é DU (a Lei 14.759/2023 vale a partir de 2024) e 20/11/2024 é feriado: cotações = DU nos dois |
| 19 | Cdi | 2025-05-31 → 2025-07-01 | maio omitido (31/05 sábado); junho cheio e não parcial (19/06 Corpus Christi) |
| 20 | Cdi | 2026-11-01, 2026-11-03 e 2026-11-04 → 2026-12-01 | 11-01 e 11-03 com a mesma variação e não parciais; 11-04 parcial |
| 21 | Cdi | 2026-10-01 → 2026-10-30, 10-31 e 11-01 | 10-30 parcial; 10-31 e 11-01 iguais (`1.071982`) e não parciais |

Classificação:

- BUG (alta): `DIVERGE`; item num pedaço sem dia útil; mês do meio ausente; linha 18 com cotações ≠
  DU. No caso da linha 18, cruze com o A07: dia útil errado no calendário vira variação mensal errada
  em todas as rotas, e é "anterior à fase" se o `/accumulated` faz o mesmo.
- Se 31/12 ou outra véspera der 400 de lacuna, confira o `/accumulated`. Dando o mesmo 400, é
  calendário ou importação, anterior à fase.

#### QA15-A09 — Começo da série e cobertura do calendário [P1, A, 10 min]

| Tipo | from → to | Esperado |
|---|---|---|
| Cdi | 2020-01-01 → 2020-02-01 | 1 item jan/2020, não parcial |
| Cdi | 2020-01-01 → 2020-01-02 | 200 vazio (`[01/01, 02/01)` sem DU) |
| Cdi | 2020-01-01 → 2020-01-03 | 1 item, 1 DU (02/01), parcial |
| Cdi | 2019-12-31 → 2020-02-01 | 400 "Data 2019-12-31 fora do período coberto pelo calendário (2020-01-01 a 2050-12-31)." (README: "no CDI, por estar fora da cobertura do calendário") |
| Cdi | 2019-01-01 → 2019-06-01 | 400 do calendário (período inteiro antes da série, havendo cotação), não 200 vazio |
| Cdi | 2016-12-15 → 2026-12-15 | 400 do calendário (atalho "10 anos"; ver A11) |
| Ipca | 2019-12-01 → 2020-03-01 | 400 "Cotação de IPCA ausente para 2019-12." |
| Ipca | 2019-12-31 → 2020-01-31 | 400 de lacuna 2019-12 (o mês de `from` entra inteiro) |
| Ipca | 2020-01-01 → 2020-01-01 | 200, 1 item `0.21` |
| Ipca | 2016-12-15 → 2026-12-15 | 400 de lacuna 2016-12 |
| Cdi | 2020-01-02 → 2020-01-02 | 400 de período vazio |

```bash
for p in "Cdi 2020-01-01 2020-02-01" "Cdi 2020-01-01 2020-01-02" "Cdi 2020-01-01 2020-01-03" "Cdi 2019-12-31 2020-02-01" \
         "Cdi 2019-01-01 2019-06-01" "Cdi 2016-12-15 2026-12-15" "Ipca 2019-12-01 2020-03-01" "Ipca 2019-12-31 2020-01-31" \
         "Ipca 2020-01-01 2020-01-01" "Ipca 2016-12-15 2026-12-15" "Cdi 2020-01-02 2020-01-02"; do mensal $p; done | tee "$QA/a/a09.txt"
```

Esperado: o `mensal15` mostra os 400 com a mensagem e confere os 200. A mensagem do `/accumulated`
é a mesma em cada 400 (o `fuzz15` do A10 também cobre isso).

Classificação:

- BUG (média): mensagem diferente do `/accumulated`.
- BUG (baixa): CDI antes de 2020 com mensagem de lacuna em vez da de calendário, ao contrário do
  README.
- RISCO (baixa): a lacuna do IPCA antes de 2020 não diz que a série começa em 01/2020.

#### QA15-A10 — Fuzz diferencial `/monthly` contra `/accumulated` [P1, A, 25 min]

```bash
for t in Cdi Ipca; do node "$QAW/js/fuzz15.mjs" $B $t 400 15 2019-11-01 2027-03-31 "$QAW/a/fuzz-$t.txt"; done | tee "$QA/a/a10.txt"
for t in Cdi Ipca; do shuf -n 20 --random-source=<(yes) "$QA/a/fuzz-$t.txt" | while read f to; do mensal $t $f $to --cotacoes --quieto; done; done | tee "$QA/a/a10-amostra.txt"
```

Esperado:

- Zero divergências e zero 500.
- Onde o acumulado é 200, o mensal tem itens e o mesmo `effectiveTo`.
- Onde é 400, o mensal dá o mesmo 400 com a mesma mensagem, ou 200 vazio com `effectiveTo` nulo.
- As mensagens da lista "quando o mensal vem vazio" são **só** as de "sem cotação" (período depois
  do corte, sem dia útil, IPCA depois de M).
- A amostra de 40 períodos sai `OK` no `mensal15`.

Classificação:

- BUG (alta): uma mensagem de lacuna ("ausente para") ou de calendário naquela lista, porque é
  lacuna escondida como lista vazia (D-3 e D-5); `acumulado 200 e mensal sem itens`; `effectiveTo`
  diferente; 500.
- BUG (média): `400 com mensagens diferentes`.

Registre a semente (15), o intervalo e o histograma, para a repetição.

#### QA15-A11 — O que o front vê [P1, A, 20 min]

Os atalhos da tela W5 (`renda-fixa-web/docs/ESPECIFICACAO.md`: "12 meses, ano atual") e o período
de dez anos do D-6:

```bash
T12=$(date -d "$T -12 months" +%F); A0=$(date -d "$T" +%Y)-01-01; T10=$(date -d "$T -10 years" +%F)
for t in Cdi Ipca; do mensal $t $T12 $T --salva="$QAW/a/f-$t-12m.json"; mensal $t $A0 $T --salva="$QAW/a/f-$t-ano.json"; mensal $t $T10 $T; done | tee "$QA/a/a11.txt"
mensal Cdi $L $(date -d "$C +30 days" +%F) --salva="$QAW/a/f-cdi-L.json"
mensal Cdi $C 2027-03-31 --salva="$QAW/a/f-vazio.json"
cat "$QA"/a/cdi-serie.json "$QA"/a/ipca-serie.json "$QA"/a/f-*.json | grep -o '"variationPercentage":[^,}]*' | sed 's/.*://' | awk '{n=split($0,p,"."); print (n>1?length(p[2]):0)" casas"}' | sort | uniq -c
cat "$QA"/a/cdi-serie.json "$QA"/a/ipca-serie.json "$QA"/a/f-*.json | grep -oE '"variationPercentage":-?[0-9.]*[eE][^,}]*|"variationPercentage":-0(\.0*)?[,}]' | head
grep -o '"effectiveTo":null,"months":\[\]' "$QA/a/f-vazio.json"
for x in cdi CDI; do curl -s "$B/api/indexes/$x/monthly?from=$T12&to=$T" | head -c 60; echo; done
```

Esperado:

- **12 meses no CDI**: 13 itens. O primeiro é o mês de `T − 12 meses`, parcial se o dia não for o
  1º DU. O último é o mês de C, parcial se C não for dia 1. `effectiveTo` = min(T, C).
- **12 meses no IPCA**: os meses do mês de `T − 12 meses` até M, sem parcial.
- **Ano atual**: de janeiro até o mês de C (CDI) ou M (IPCA).
- **10 anos**: 400 nos dois (A09). O atalho de dez anos que a D-6 cita como "passa" passa no limite,
  mas falha pela série, que começa em 2020.
- A linha "em 2 casas" do `mensal15` (CA-21) é igual nos atalhos.
- Literais:
  - CDI com 6 casas, inclusive zero à direita;
  - item de 1 DU e IPCA de um mês podem sair com menos casas (`0.0200`, `0.8200`, README);
  - nenhum expoente (`1E-06`) e nenhum `-0`.
- `"effectiveTo":null,"months":[]` literal no vazio.
- `indexType` canônico (`"Cdi"`) mesmo com a rota em `cdi` ou `CDI`.
- Meses em ordem crescente (o `mensal15` confere).
- O item de `from = L` tem a variação igual ao CDI do dia L (fator de um dia).

Classificação:

- BUG (alta): CA-21 com o item certo e o acumulado certo divergindo por outra razão que não
  arredondamento.
- BUG (média): ordem, `null` ausente, `indexType` numérico ou na caixa da rota.
- BUG (baixa): expoente ou `-0`.
- RISCO (baixa): o atalho de dez anos dá 400. É por desenho ("Fora de escopo" da spec), mas o front
  precisa limitar o `from` a 2020-01-01. Também entra a mistura de escalas (`0.0200` ao lado de
  `0.200180`), já documentada no README: registre a distribuição.

#### QA15-A12 — Coerência com `GET /api/indexes/{indexType}` [P1, A, 10 min]

```bash
curl -s "$B/api/indexes/Cdi?from=$L&to=$L"; echo
mensal Cdi $(date -d "$L -70 days" +%F) $(date -d "$T +60 days" +%F) --cotacoes --quieto     # effectiveTo = C
mensal Cdi $L $(date -d "$C +30 days" +%F) --cotacoes                                       # 1 item [L, C), variação = CDI de L
mensal Cdi $C $(date -d "$C +30 days" +%F)                                                  # 200 vazio: "importação atrasada" (README)
[ "$(date -d "$L +1 day" +%F)" \< "$C" ] && mensal Cdi $(date -d "$L +1 day" +%F) $(date -d "$C +30 days" +%F)   # entre L e C: vazio
mensal Ipca $M-01 $(date -d "$T +90 days" +%F) --cotacoes                                    # 1 item M, effectiveTo último dia de M
mensal Ipca $(date -d "$M-01 +1 month" +%F) $(date -d "$T +90 days" +%F)                     # 200 vazio
mensal Ipca $(date -d "$M-01 +1 month -1 day" +%F) $(date -d "$T +90 days" +%F)              # último dia de M: 1 item, from = a data
```

Esperado:

- O `effectiveTo` do CDI é C, e o último item termina em `min(C, dia 1 seguinte)`.
- O item `[L, C)` tem um DU e a variação igual ao `value` de L em `GET /api/indexes/Cdi`.
- `from = C`, ou entre L e C, dá 200 vazio.
- No IPCA, o último item é M, com `effectiveTo` no último dia de M e variação igual ao `value` de
  M. O mês seguinte a M dá vazio.

Classificação: BUG (alta) para item depois de L ou de M, ou `effectiveTo` diferente de C ou do
último dia de M.

#### QA15-A13 — Datas extremas com dados reais [P2, A, 10 min]

```bash
for p in "Cdi 0001-01-01 0010-12-31" "Cdi 0001-01-01 0001-01-02" "Ipca 0001-01-01 0001-01-01" "Ipca 0001-01-01 0010-12-31" \
         "Cdi 9989-12-31 9999-12-31" "Ipca 9989-12-31 9999-12-31" "Cdi 9989-12-30 9999-12-31" "Ipca 9989-12-30 9999-12-31" \
         "Cdi 2050-12-30 2051-01-31" "Cdi 2050-12-31 2060-12-31" "Cdi 2026-12-01 2036-12-01" "Cdi 2026-12-01 2036-12-02" \
         "Ipca 2026-12-31 9999-12-31" "Cdi 9999-12-31 9999-12-31" "Ipca 9999-12-31 9999-12-31" "Cdi 0001-01-01 0001-01-01"; do
  mensal $p --quieto; done | tee "$QA/a/a13.txt"
```

Esperado, e nunca 500:

- 0001 no CDI dá 400 do calendário; no IPCA dá 400 de lacuna 0001-01.
- `9989-12-31 → 9999-12-31` (exatamente 120 meses até `DateOnly.MaxValue`) dá 200 vazio, e
  `9989-12-30` dá 400 de 120 meses.
- 2050/2051 depois do corte dá 200 vazio.
- `2026-12-01 → 2036-12-01` dá 200, só dezembro até C; um dia a mais dá 400 de 120 meses.
- `9999-12-31` igual nos dois: 400 de período vazio no CDI e 200 vazio no IPCA.

Classificação: BUG (alta) para 500; BUG (média) para mensagem diferente do `/accumulated`.

#### QA15-A14 — Regressão: `/accumulated` e `GET /api/indexes`, fase contra `main` [P1, A, 15 min]

A fase refatorou o `IndexAccumulation.Cdi` (a mensagem do período vazio foi para um helper). O
`/accumulated` e a lista de cotações não podem ter mudado em nada:

```bash
node "$QAW/js/regressao15.mjs" $BA $BM 300 15 2019-11-01 2027-03-31 | tee "$QA/a/a14.txt"
curl -s "$BA/swagger/v1/swagger.json" > "$QA/a/swagger-fase.json"; curl -s "$BM/swagger/v1/swagger.json" > "$QA/a/swagger-main.json"
```

Esperado: as 1214 requisições iguais byte a byte (14 fixas, mais 300 períodos × 2 indexadores × 2 rotas). Elas cobrem
200, 400 de datas, de período vazio, de calendário, de lacuna, `PreFixed`, numérico e espaço.

Classificação: BUG (alta) para qualquer diferença de status ou de corpo, inclusive só de texto da
mensagem do período vazio do CDI.

#### QA15-A15 — Swagger, `.http` e README contra a resposta real [P2, A, 15 min]

```bash
node -e "
const s=JSON.parse(require('fs').readFileSync('$QAW/a/swagger-fase.json','utf8'));
const p=s.paths['/api/Indexes/{indexType}/monthly']; console.log(JSON.stringify(p.get.parameters), Object.keys(p.get.responses));
for (const n of ['IndexMonthlyVariationResponse','IndexMonthlyItemResponse','IndexMonthlyVariationResponseApiResponse']) console.log(n, JSON.stringify(s.components.schemas[n]));
console.log('IndexType', JSON.stringify(s.components.schemas.IndexType));"
grep -n 'monthly' "$REPO/src/FixedIncome.Api/FixedIncome.Api.http"
for u in "Cdi/monthly?from=2026-09-16&to=2027-01-20" "Ipca/monthly?from=2026-06-10&to=2026-09-20"; do curl -s "$B/api/indexes/$u"; echo; done
grep -c '"/api/Indexes/{indexType}/monthly"' "$WEB/openapi/renda-fixa-api.json"
curl -s -o /dev/null -w 'swagger ui %{http_code}\n' "$B/swagger/index.html"
```

Confira:

1. **Swagger contra a resposta.** Cada chave da resposta real está no schema e o contrário. Os tipos
   batem: `effectiveTo` `date` `nullable`, que sai `null` no vazio; `variationPercentage` `double`
   com literal decimal, como no `/accumulated`. Registre como observação que `months` sai
   `nullable: true` sem nunca vir `null`: o gerador de tipos do front vai tipar como opcional.
2. **`.http`.** As duas chamadas novas, com a base trocada para `$B`, respondem 200. Os números são os
   reais, não os do README.
3. **README, frase a frase** ("Variação mensal de um indexador"):
   - o exemplo `0.551377 / 1.267589 / 0.571542 / 0.200180` é da série sintética S1 da spec, e a
     série real dá outros números. O README apresenta o exemplo como resposta real ou diz que é
     ilustrativo?
   - "No IPCA de um mês só, o JSON pode sair com 4 casas" contra o literal observado no A11;
   - "Lista vazia também pode ser importação atrasada ... `GET /api/indexes/{indexType}`" contra o
     A12;
   - "Um `from` anterior ... no CDI, por estar fora da cobertura do calendário" contra o A09;
   - "`variationPercentage` (com até 6 casas)" contra o A11.
4. **Snapshot do front.** `../renda-fixa-web/openapi/renda-fixa-api.json` ainda não tem a rota (na
   preparação deste roteiro, o `grep` deu 0). É observação para o coordenador: o front precisa
   regenerar o snapshot. Não é bug da API.

Classificação:

- BUG (baixa): README que contradiz a resposta real; `.http` que não funciona.
- Herdado (F12): `PreFixed` no enum do Swagger.

### Parte B — Pilha `qaf15b`, cotações manipuladas, carga e importação

Na Parte B, `B=$BB`. Todo cenário que mexe em `index_rate` ou `holiday` começa e termina com
`restaura`, e a saída `restaurado` vai para o relatório.

#### QA15-B00 — Preparação e estados [P1, B, 10 min]

Preparação da Parte B. Depois:

```bash
restaura; mensal Cdi 2026-09-01 2026-11-01 --quieto; mensal Ipca 2026-01-01 2026-06-30 --quieto   # igual à Parte A
carga_longa; curl -s "$BB/api/indexes/Cdi?from=2040-12-20&to=2040-12-31" | tail -c 200; echo; restaura
```

Esperado: com a cópia restaurada, `OK` e os mesmos números da Parte A. A carga longa grava CDI em
todo DU de 2030 a 2040 e IPCA de 2030-01 a 2040-12. O `restaura` volta à base.

#### QA15-B01 — Custo perto de 120 meses [P1, B, 25 min, sem outra carga na máquina]

```bash
carga_longa
for t in Cdi Ipca; do for r in monthly accumulated; do
  curl -s -o "$QA/b/b01-$t-$r.json" -w "$t $r %{http_code} %{time_total}s %{size_download}B\n" "$BB/api/indexes/$t/$r?from=2030-01-15&to=2040-01-15"; done; done
curl -s -o /dev/null -w "lista de cotações Cdi 10 anos %{http_code} %{time_total}s %{size_download}B\n" "$BB/api/indexes/Cdi?from=2030-01-15&to=2040-01-15"
for t in Cdi Ipca; do for r in monthly accumulated; do node "$QAW/js/carga15.mjs" "$BB/api/indexes/$t/$r?from=2030-01-15&to=2040-01-15" 50 1; done; done | tee "$QA/b/b01.txt"
mensal Cdi 2030-01-15 2040-01-15 --cotacoes --quieto; mensal Ipca 2030-01-15 2040-01-15 --cotacoes --quieto     # 121 itens
mensal Cdi 2030-01-01 2040-01-01 --quieto; mensal Ipca 2030-01-01 2040-01-01 --quieto                           # 120 e 121 itens (D-6)
docker stats --no-stream --format '{{.Name}} {{.MemUsage}} {{.CPUPerc}}' qaf15b-fase
node "$QAW/js/carga15.mjs" "$BB/api/indexes/Cdi/monthly?from=2030-01-15&to=2040-01-15" 500 4
docker stats --no-stream --format '{{.Name}} {{.MemUsage}} {{.CPUPerc}}' qaf15b-fase
restaura
for t in Cdi Ipca; do for r in monthly accumulated; do node "$QAW/js/carga15.mjs" "$BB/api/indexes/$t/$r?from=2020-01-01&to=2030-01-01" 30 1; done; done   # série real
```

Esperado:

- 121 itens nos dois indexadores com `from` no meio do mês, todos `OK`.
- Com `from` no dia 1: 120 itens no CDI e 121 no IPCA, por desenho (o mês de `to` entra no IPCA).
- p95 sequencial do `/monthly` de 121 itens abaixo de 2 s e no máximo 10 vezes o do `/accumulated`.
- Tamanho da ordem de 15 a 20 KB.
- Memória do processo estável depois de 500 requisições (sem crescer sem parar).

Registre a tabela: tempo, tamanho e a razão contra o acumulado, na série sintética e na real.

Classificação:

- RISCO (média): p95 acima do limite.
- RISCO (baixa): memória crescendo mais de 50% e não voltando.
- BUG (alta): qualquer `DIVERGE` com 121 itens.

#### QA15-B02 — Leituras concorrentes [P1, B, 15 min, sem outra carga na máquina]

```bash
carga_longa
U="$BB/api/indexes/Cdi/monthly?from=2030-01-15&to=2040-01-15"
for c in 10 50 100 200; do node "$QAW/js/carga15.mjs" "$U" $((c*4)) $c; done | tee "$QA/b/b02.txt"
node "$QAW/js/carga15.mjs" "$U" 200 50 > "$QA/b/b02-m1.txt" &
node "$QAW/js/carga15.mjs" "$BB/api/indexes/Ipca/monthly?from=2030-01-15&to=2040-01-15" 200 50 > "$QA/b/b02-m2.txt" &
node "$QAW/js/carga15.mjs" "$BB/api/indexes/Cdi/accumulated?from=2030-01-15&to=2040-01-15" 200 50 > "$QA/b/b02-m3.txt" &
wait; cat "$QA"/b/b02-m*.txt
docker logs --since 15m qaf15b-fase 2>&1 | grep -ciE 'fail:|exception'
docker logs --since 15m qaf15b-fase 2>&1 | grep -iE 'fail:|exception' | sort | uniq -c | head
restaura
```

Esperado:

- Só 200, um único corpo distinto por URL (igual ao da chamada isolada do B01).
- Nenhum `ERR` de conexão e nenhum `fail:` no log.
- Registre o tempo em cada nível.

Classificação:

- BUG (alta): 500 ou corpo diferente com até 50 simultâneas.
- BUG (média): 500 só com 100 ou 200 simultâneas. Confira se o log fala de pool de conexões
  esgotado e se o `/accumulated` sofre igual (anterior à fase).
- RISCO (baixa): tempo crescendo mais que linear com a concorrência.

#### QA15-B03 — Limite de escritas não alcança leitura [P1, B, 15 min]

Em `qaf15b-l30` (limite padrão de 30 escritas por minuto), com a cópia restaurada:

```bash
restaura; U="$BL/api/indexes/Cdi/monthly?from=2026-01-01&to=$T"
node "$QAW/js/carga15.mjs" "$U" 120 4                       # 120 leituras em menos de 1 min
node "$QAW/js/carga15.mjs" "$U" 40 4 HEAD; node "$QAW/js/carga15.mjs" "$U" 40 4 OPTIONS
for i in $(seq 1 31); do curl -s -o /dev/null -w '%{http_code} ' -X POST -H 'Content-Type: application/json' -d '{}' "$BL/api/assets"; done; echo   # 30x 400, depois 429
curl -s -o /dev/null -w 'GET  /monthly depois do limite: %{http_code}\n' "$U"
curl -s -o /dev/null -w 'HEAD /monthly depois do limite: %{http_code}\n' -I "$U"
curl -s -D - -o /dev/null -X POST "$U" | tr -d '\r' | grep -iE '^(HTTP|retry-after)'
node "$QAW/js/carga15.mjs" "$U" 60 10
docker restart qaf15b-l30 >/dev/null; until curl -sf $BL/health >/dev/null; do sleep 1; done
for i in $(seq 1 30); do curl -s -o /dev/null -w '%{http_code} ' -X POST "$U"; done; echo                   # 30x 405
curl -s -o /dev/null -w 'POST /api/assets depois de 30 x 405: %{http_code}\n' -X POST -H 'Content-Type: application/json' -d '{}' "$BL/api/assets"
curl -s "$BL/api/assets" | node -e "const d=JSON.parse(require('fs').readFileSync(0,'utf8')).data; console.log('títulos', d.length)"   # 0: nada gravado
```

Esperado:

- Zero 429 em `GET`, `HEAD` e `OPTIONS` da rota nova, antes e depois de esgotar o limite. O README
  diz "Leituras e `/health` não têm limite".
- O `POST /monthly` dá 405 antes do limite e 429 depois. Os 405 contam no limite (regra da F14:
  conta por método), então o `POST /api/assets` depois de 30 × 405 dá 429. Isso é `OK`.
- Nenhum título gravado.

Classificação:

- BUG (alta): qualquer 429 numa leitura.
- Se aparecer algum 201, registre o id em "Dados criados".

#### QA15-B04 — Cotação nova chegando (importação simulada por SQL) [P1, B, 25 min]

Sem reiniciar a API entre os passos. Cada passo roda `mensal Cdi 2026-10-01 2027-01-20 --cotacoes`,
grava o corpo (`--salva`) e lê o último item de `GET /api/indexes/Cdi?from=2026-11-20&to=2026-12-31`:

```bash
restaura; cdi_ate 2026-11-26
passo() { echo "== $1"; mensal Cdi 2026-10-01 2027-01-20 --cotacoes --salva="$QAW/b/b04-$1.json"
  curl -s "$BB/api/indexes/Cdi?from=2026-11-20&to=2026-12-31" | node -e "const d=JSON.parse(require('fs').readFileSync(0,'utf8')).data; console.log('  última cotação', d.at(-1).referenceDate)"; }
passo s0; poe Cdi 2026-11-27; passo s1; poe Cdi 2026-11-30; passo s2; poe Cdi 2026-12-01; passo s3
for s in s0 s1 s2 s3; do grep -o '{"month":"2026-10-01"[^}]*}' "$QA/b/b04-$s.json"; done | uniq -c     # outubro idêntico nos quatro
restaura; passo s4
```

| Passo | Última cotação | Esperado |
|---|---|---|
| s0 | 2026-11-26 (quinta) | outubro cheio; novembro `[11-01, 11-27)` parcial; `effectiveTo` 2026-11-27 |
| s1 | 2026-11-27 (sexta) | novembro `[11-01, 11-30)` parcial (30/11 segunda fica de fora); `effectiveTo` 2026-11-30 |
| s2 | 2026-11-30 (segunda) | novembro `[11-01, 12-01)` **não parcial**; nenhum item de dezembro (`[12-01, 12-01)` vazio); `effectiveTo` 2026-12-01 |
| s3 | 2026-12-01 | dezembro `[12-01, 12-02)`, 1 DU, parcial, variação igual ao CDI de 01/12 (veja o literal); `effectiveTo` 2026-12-02 |
| s4 | L (restaurado) | igual ao A06 para o mesmo pedido |

Também esperado: outubro byte a byte igual nos quatro passos; `OK` do `mensal15` em todos.

Se L da cópia for anterior a 2026-12-02, use o último mês com todos os DU cotados. Troque 11-26,
11-27, 11-30 e 12-01 pelos dois DU antes do último DU desse mês, o último DU e o 1º DU do mês
seguinte, se ele existir na cópia.

Classificação:

- BUG (alta): resposta que não muda depois do `insert` (cache); outubro mudando; item de dezembro no
  s2; `isPartial` de novembro errado em algum passo.
- BUG (média): literal do s3 em notação estranha (expoente).

#### QA15-B05 — IPCA novo publicado e mês removido [P1, B, 15 min]

```bash
restaura; M2=$(date -d "$M-01 -2 months" +%F); M1=$(date -d "$M-01 -1 month" +%F)
tira Ipca $M-01;  mensal Ipca ${M2%01}10 $(date -d "$T +60 days" +%F) --cotacoes; mensal Ipca $M-01 $(date -d "$T +60 days" +%F)
poe Ipca $M-01;   mensal Ipca ${M2%01}10 $(date -d "$T +60 days" +%F) --cotacoes
tira Ipca $M1;    mensal Ipca ${M2%01}10 $(date -d "$T +60 days" +%F); mensal Ipca $M-05 $(date -d "$T +60 days" +%F) --cotacoes
restaura
```

Esperado:

- Sem M, a lista vai de M−2 a M−1, com `effectiveTo` no último dia de M−1, e `from` em M dá 200
  vazio com `null`.
- Com M de volta, o item M aparece e o `effectiveTo` passa ao último dia de M.
- Sem M−1 (com M presente), o período que passa por M−1 dá 400 "Cotação de IPCA ausente para
  <M−1>.", igual ao `/accumulated`, e `from` em M dá 200 com 1 item.

Classificação: BUG (alta) para lacuna devolvendo lista sem M−1, ou item de M quando M foi removido.

#### QA15-B06 — Lacuna ao vivo [P1, B, 15 min]

```bash
restaura; tira Cdi 2026-11-10
for p in "2026-10-01 2027-01-20" "2026-11-11 2027-01-20" "2026-10-01 2026-11-10" "2026-10-01 2026-11-11" "2026-11-10 2026-11-11"; do
  echo "== $p"; cmp15 Cdi "from=${p% *}&to=${p#* }"; done | tee "$QA/b/b06.txt"
restaura; tira Cdi 2026-11-03
for p in "2026-11-01 2026-12-01" "2026-11-04 2026-12-01" "2026-10-01 2026-11-03" "2026-10-01 2026-11-04"; do echo "== $p"; cmp15 Cdi "from=${p% *}&to=${p#* }"; done
restaura; sqb "delete from index_rate where index_type='Cdi' and reference_date between '2026-11-01' and '2026-11-30'"
for p in "2026-10-01 2026-12-31" "2026-12-01 2026-12-31" "2026-10-01 2026-11-01" "2026-10-15 2026-11-15"; do echo "== $p"; cmp15 Cdi "from=${p% *}&to=${p#* }"; done
restaura
```

Esperado:

- Todo período cujo `[from, effectiveTo)` contém o dia removido dá 400 "Cotação de CDI ausente para
  <data>.", com a mesma mensagem no `/accumulated`.
- Períodos que não o contêm dão 200. Exemplo: `to = 2026-11-10` exclui o dia, porque o fim é
  exclusivo.
- Com o 1º DU de novembro removido, `from = 2026-11-01` dá 400. Novembro não é omitido como se fosse
  ponta sem dia útil.
- Com novembro inteiro removido e dezembro presente, `2026-10-01 → 2026-12-31` dá 400 (D-3: nunca
  outubro e dezembro sem novembro).

Classificação: BUG (alta) para 200 com o mês faltando ou com outubro e dezembro sem novembro.

#### QA15-B07 — Leituras durante a escrita de cotações [P2, B, 10 min]

Com o estado s2 do B04 (`cdi_ate 2026-11-30`), alterna a cotação de 01/12 enquanto 10 leitores leem:

```bash
restaura; cdi_ate 2026-11-30
( fim=$((SECONDS+30)); while [ $SECONDS -lt $fim ]; do poe Cdi 2026-12-01 >/dev/null; tira Cdi 2026-12-01 >/dev/null; done ) &
node "$QAW/js/carga15.mjs" "$BB/api/indexes/Cdi/monthly?from=2026-10-01&to=2027-01-20" 600 10 | tee "$QA/b/b07.txt"
wait
tira Cdi 2026-12-01; curl -s "$BB/api/indexes/Cdi/monthly?from=2026-10-01&to=2027-01-20" | sha1sum | cut -c1-10
poe Cdi 2026-12-01;  curl -s "$BB/api/indexes/Cdi/monthly?from=2026-10-01&to=2027-01-20" | sha1sum | cut -c1-10
restaura
```

Esperado: só 200 e no máximo 2 corpos distintos, que são exatamente os dois hashes do fim (estado
sem e com 01/12). Nenhum corpo misturado, como `effectiveTo` 2026-12-02 sem item de dezembro.

Classificação:

- BUG (média): um terceiro corpo.
- BUG (alta): 500.
- `NÃO CONCLUSIVO`: só um corpo apareceu (a alternância não coincidiu com as leituras).

Se houve só um corpo, aumente para 2000 leituras antes de concluir.

#### QA15-B08 — Importação real do SGS [P2, B, 15 min, decisão 2]

```bash
Lr=$(sqi "select max(reference_date) from index_rate where index_type='Cdi'"); Mr=$(sqi "select max(reference_date) from index_rate where index_type='Ipca'")
Lc=$(sqi "select reference_date from index_rate where index_type='Cdi' order by 1 desc offset 5 limit 1")
sqi "delete from index_rate where index_type='Cdi' and reference_date > '$Lc'; delete from index_rate where index_type='Ipca' and reference_date = '$Mr'"
CSI="Host=qaf15b-db;Port=5432;Database=qaf15i;Username=qaf15;Password=$PG"
docker run -d --name qaf15b-imp --network qaf15-net -p 127.0.0.1:28155:8080 -e ASPNETCORE_ENVIRONMENT=Development \
  -e ConnectionStrings__DefaultConnection="$CSI" -e RateLimiting__WritesPerMinute=100000 qaf15-fase:latest >/dev/null
node -e "
const u='$BI/api/indexes/Cdi/monthly?from=2026-10-01&to=2027-01-20', fim=Date.now()+180000; let ant='';
(async()=>{ while(Date.now()<fim){ try{ const r=await fetch(u), t=await r.text(); let x=r.status;
  if(r.status===200){const d=JSON.parse(t).data; x+=' '+d.effectiveTo+' '+d.months.length+' itens';}
  else x+=' '+t.slice(0,120); if(x!==ant){console.log(new Date().toISOString().slice(11,19),x); ant=x;} }catch(e){}
  await new Promise(r=>setTimeout(r,300)); } })()" | tee "$QA/b/b08.txt"
docker logs qaf15b-imp 2>&1 | grep -iE 'import|sgs|fail|exception' | head -20
sqi "select index_type, max(reference_date) from index_rate group by 1"
sqi "select index_type, reference_date, count(*) from index_rate group by 1,2 having count(*) > 1"
curl -s "$BI/api/indexes/Cdi/monthly?from=2026-10-01&to=2027-01-20" > "$QA/b/b08-fim.json"; curl -s "$BA/api/indexes/Cdi/monthly?from=2026-10-01&to=2027-01-20" | cmp - "$QA/b/b08-fim.json" && echo "igual à Parte A"
docker rm -f qaf15b-imp
```

Esperado:

- A sequência de estados só avança: o `effectiveTo` nunca volta e o número de itens nunca diminui.
- Nenhum 500 e nenhum `fail:` no log.
- Depois da importação, `max(reference_date)` volta a pelo menos `$Lr` e `$Mr`, sem linha
  duplicada.
- A resposta final é igual à da Parte A. Se o SGS trouxe cotação mais nova que `$Lr`, ela é maior
  só no último item e no `effectiveTo`: confira com `mensal` em `$BI`.

Classificação:

- BUG (alta): estado que volta ou 500 durante a importação.
- Anterior à fase: linha duplicada.
- `NÃO EXECUTADO`: sem internet, ou o log mostra que o provedor recusou.
- `NÃO CONCLUSIVO`: a importação não trouxe nada.

#### QA15-B09 — Tabela vazia, calendário vazio e limite do calendário [P2, B, 20 min]

```bash
# (a) nenhuma cotação
restaura; sqb "delete from index_rate"
for p in "Cdi 2026-09-01 2026-11-01" "Ipca 2026-01-01 2026-06-30" "Cdi 2019-01-01 2019-06-01" "Cdi 0001-01-01 0001-01-02"; do mensal $p; done
cmp15 Cdi "from=2026-10-01&to=2026-10-01"; cmp15 Ipca "from=2026-10-01&to=2026-10-01"
# (b) calendário vazio, cotações presentes
restaura; sqb "delete from holiday"
cmp15 Cdi "from=2026-09-01&to=2026-11-01"; cmp15 Ipca "from=2026-01-01&to=2026-06-30"
docker restart qaf15b-fase >/dev/null; until curl -sf $BB/health >/dev/null; do sleep 1; done
cmp15 Cdi "from=2026-09-01&to=2026-11-01"
restaura; docker restart qaf15b-fase >/dev/null; until curl -sf $BB/health >/dev/null; do sleep 1; done
# (c) última cotação no fim da cobertura (2050-12-30, sexta; 2050-12-31 é sábado)
sqb "begin; delete from index_rate;
  insert into index_rate (id, index_type, reference_date, value) select gen_random_uuid(), 'Cdi', d::date, 0.040000
    from generate_series('2050-12-01'::date, '2050-12-31'::date, '1 day') d where extract(isodow from d) < 6 and d::date not in (select date from holiday);
  commit;"
for p in "2050-12-01 2051-02-01" "2050-12-01 2050-12-31" "2050-12-01 2050-12-30" "2050-11-15 2050-12-31"; do echo "== $p"; cmp15 Cdi "from=${p% *}&to=${p#* }"; done
restaura
```

Esperado:

- (a) 200 vazio com `null` nos dois indexadores, mesmo antes da cobertura do calendário. A ordem da
  D-3 é sem cotação, depois lista vazia, antes de consultar o calendário. `from == to` no CDI
  continua 400. O `/accumulated` dá 400 e a lista de cotações dá 200 `[]`.
- (b) O CDI dá 400 com a mensagem de calendário, não 500. O IPCA não usa calendário e deve continuar
  200; registre. Se o CDI só muda depois do `docker restart`, o calendário está em cache: registre
  como observação, porque a spec não pede leitura a cada requisição.
- (c) A última cotação é 2050-12-30, e o corte (dia útil seguinte, 2051-01-02) cai fora da
  cobertura. As quatro linhas devem ter o mesmo status e a mesma mensagem do `/accumulated`. O 400
  de calendário (RN-08) é aceitável em todas, porque a RN-13 calcula o corte antes de comparar com
  `to`. Nunca 500. O ideal, se o corte não fosse calculado sem necessidade:
  - `to = 2050-12-31` dá 200 com dezembro não parcial;
  - `to = 2050-12-30` dá 200 parcial;
  - `2050-11-15 → 2050-12-31` dá 400 de lacuna (novembro sem cotação antes da última; 15/11 é
    feriado).

Classificação:

- BUG (alta): 500 em qualquer linha.
- BUG (média): diferença com o `/accumulated`.
- RISCO (baixa): `to = 2050-12-31` com 400 de calendário, mesmo com todos os dias cobertos. É
  anterior à fase se o `/accumulated` faz o mesmo.

#### QA15-B10 — Dados sujos e estouro [P3, B, 20 min]

```bash
restaura; mensal Cdi 2026-11-01 2026-12-01 --salva="$QAW/b/b10-antes.json" --quieto
sintetico Cdi 2026-11-07 9.99                                     # sábado
mensal Cdi 2026-11-01 2026-12-01 --salva="$QAW/b/b10-sab.json" --quieto; cmp "$QA/b/b10-antes.json" "$QA/b/b10-sab.json" && echo "sábado ignorado"
sintetico Ipca 2026-05-15 9.99                                    # IPCA fora do dia 1, mês já publicado
cmp15 Ipca "from=2026-04-01&to=2026-06-30"; curl -s "$BB/api/indexes/Ipca?from=2026-04-01&to=2026-06-30"; echo
restaura; sqb "update index_rate set value = 0 where index_type='Cdi' and reference_date between '2026-10-01' and '2026-10-31'"
mensal Cdi 2026-10-01 2026-11-01 --cotacoes                         # literal do zero
restaura; sqb "update index_rate set value = 999999.999999 where index_type='Cdi' and reference_date between '2024-01-02' and '2024-01-31'"
for p in "2023-12-01 2024-03-01" "2024-02-01 2024-03-01"; do cmp15 Cdi "from=${p% *}&to=${p#* }"; done
restaura; sqb "update index_rate set value = -100 where index_type='Cdi' and reference_date between '2024-01-02' and '2024-01-31'"
cmp15 Cdi "from=2023-12-01&to=2024-03-01"
restaura; sqb "update index_rate set value = -150 where index_type='Ipca' and reference_date = '2024-01-01'"
cmp15 Ipca "from=2023-12-01&to=2024-03-01"
restaura; sqb "update index_rate set value = 999999.99 where index_type='Ipca' and reference_date between '2023-01-01' and '2024-12-01'"
cmp15 Ipca "from=2023-01-01&to=2024-12-31"
restaura
```

Esperado:

- A cotação no sábado é ignorada: corpo idêntico.
- O IPCA no dia 15 não derruba nada: o mesmo comportamento no `/monthly` e no `/accumulated`, e
  nunca 500. Registre qual valor vence.
- CDI zero dá item `0` (registre o literal).
- O estouro dá 400 com a mensagem de domínio do `DecimalMath` no período que o contém, igual ao
  `/accumulated` (RN-19, D-5: "estouro numérico" continua 400). O período sem ele dá 200.
- CDI de −100% e IPCA de −150% dão o mesmo status e a mesma mensagem nas duas rotas.

Classificação:

- BUG (média): 500 só alcançado com dado sujo semeado por SQL.
- BUG (alta): estouro com 500 (a RN-19 manda 400).
- BUG (média): diferença com o `/accumulated`.

## O que pode rodar em paralelo

1. **Sequencial no início:** a preparação comum (passos 0 a 3). Ela monta as duas imagens e faz o
   único acesso ao Compose.
2. **Depois, duas frentes independentes**, em terminais separados. Cada uma refaz o passo 0 só para
   as variáveis e define as próprias funções.
   - **Parte A** (`qaf15a-*`, relatório `docs/QA-F15-parteA.md`): A00 primeiro, depois A01 a A15 em
     qualquer ordem. O A14 vai antes do A10 se quiser a máquina mais livre, mas os dois só leem. O
     A15 vai por último, porque cruza o README com o resto.
   - **Parte B** (`qaf15b-*`, relatório `docs/QA-F15-parteB.md`): B00 primeiro, um cenário de cada
     vez, sempre entre dois `restaura`. **B01 e B02 medem tempo**: rode-os sem a Parte A fazendo o
     A06, o A10 ou o A14 ao mesmo tempo (combine uma pausa ou rode-os primeiro). O B08 é o último,
     porque usa internet e cria um contêiner a mais.
3. A consolidação em `docs/QA-F15.md` fica com o coordenador.

## Fora deste roteiro

- Build, testes automatizados, cobertura, Stryker, os casos de referência sintéticos 1 a 6, 12, 13,
  22 e 23, as fronteiras do limite de 120 meses (31/01, 29/02, 9999) e o `swagger.json` contra o
  `HEAD`: feitos pela validação.
- `docker compose up` do repositório: a porta 8080 está ocupada e o volume tem dados do Matheus. O
  Compose só é lido (passo 2).
- Rotas que a F15 não tocou (`/api/assets`, `/api/positions`, projeções, consolidado). O A14 cobre
  as duas rotas de índice que dividem código com a fase.
- Banco fora do ar, rede instável e falhas de infraestrutura: não são entrada da rota nova.
- Mudanças no `renda-fixa-web`: o snapshot do `openapi` e os atalhos do front são só lidos.
- As pendências herdadas da F12 a F14 (formatos de data, parâmetro repetido, `indexType` com
  espaço, `PreFixed` no enum, mensagens técnicas da L-07). Só se registra onde o `/monthly` diverge
  do `/accumulated`.
- AWS, autenticação, CORS e paginação.

## Limpeza ao fim

```bash
docker rm -f qaf15a-fase qaf15a-main qaf15b-fase qaf15b-l30 qaf15b-imp 2>/dev/null
docker rm -f -v qaf15a-db qaf15b-db                        # -v: só os volumes anônimos desses dois, nunca um nomeado
docker network rm qaf15-net
docker rmi qaf15-fase:latest qaf15-main:latest            # só as etiquetas deste QA
[ -f "$QA/out/pids.txt" ] && kill $(cat "$QA/out/pids.txt") 2>/dev/null     # só na alternativa dotnet run
sqc "$FOTO" | diff - "$QA/compose-index-rate-antes.txt" && echo "Compose intacto"          # antes de parar
grep -q 'fixedincome-db running' "$QA/compose-antes.txt" || docker stop fixedincome-db       # devolve o estado encontrado
docker inspect -f '{{.Name}} {{.State.Status}}' fixedincome-db fixedincome-api 2>&1 | diff - "$QA/compose-antes.txt" && echo "estado do Compose igual"
docker ps -a --format '{{.Names}} {{.Image}} {{.Status}} {{.Ports}}' | grep -v '^qaf15' | cut -d' ' -f1,2 | sort > "$QA/depois-ps.txt"
cut -d' ' -f1,2 "$QA/antes-ps.txt" | sort | diff - "$QA/depois-ps.txt" && echo "contêineres alheios iguais"
docker volume ls -q | sort | diff - "$QA/antes-volumes.txt" && echo "volumes iguais"
cd "$REPO" && git status --short | diff - "$QA/git-status-antes.txt"       # só docs/QA-F15*.md a mais
```

O relatório diz, em "Dados criados durante o QA":

- nenhum título nem aporte criado pela API (o B03 confirma 0 títulos), ou os ids, se algum `POST`
  gravou;
- as cotações sintéticas e as manipulações existiram só em `qaf15b-db` (`qaf15b` e `qaf15i`) e
  sumiram com o contêiner;
- o banco do Compose não recebeu escrita (foto antes e depois iguais).

## Decisões antes de executar

1. **Cópia do mercado do Compose.** O passo 2 faz `pg_dump` (só leitura) do esquema, de `holiday`,
   de `index_rate` e do histórico de migrations do `fixedincome-db`. Se o contêiner estiver parado,
   ele é iniciado com `docker start`, sem `docker compose`, e parado no fim. A carteira (títulos e
   aportes) **não** é copiada: a F15 não a usa. Autoriza? Sem isso, o mercado vem de uma importação
   real (decisão 2).
2. **Internet até `api.bcb.gov.br`.** Para o oráculo externo (A07), a importação real (B08) e, se a
   cópia estiver velha, a atualização do passo 3. Nenhum dado do projeto vai na requisição: são só
   as URLs públicas das séries 4391, 433 e as que a própria API usa. Autoriza? Sem isso, A07 e B08
   ficam `NÃO EXECUTADO`, e o passo 3 não roda.
3. **Imagens e pilha.** A imagem da fase sai de `docker build .` na árvore de trabalho, e a da
   `main` de `git archive origin/main` no scratchpad. São sete contêineres `qaf15*` (dois PostgreSQL
   e até cinco APIs) em `127.0.0.1:28151` a `28155`, com a faixa 28161 a 28165 de reserva. Se o
   build falhar, vale a alternativa `dotnet run` (passo 5), que escreve só em `bin/` e `obj/`.
   Autoriza?
4. **Classificação de casos sem regra explícita**, para o QA não decidir sozinho:
   - formato de data alternativo aceito igual no `/monthly` e no `/accumulated`: herdado (risco 1 da
     F12); diferente entre os dois: `BUG (média)`;
   - `indexType` em qualquer caixa aceito: `OK`; `+1`, `01` ou `1.0` aceitos como `Cdi` nas duas
     rotas: `RISCO (baixa)`; só no `/monthly`: `BUG (média)`;
   - `Cdi,Ipca` com 200: `BUG (alta)`; com 400: `OK`;
   - parâmetro repetido, primeiro vence, igual ao `/accumulated`: herdado (risco 2 da F12);
   - atalho de dez anos com 400 porque a série começa em 2020: `RISCO (baixa)`, por desenho, para o
     front limitar o `from`;
   - composição dos itens a até 1e-4 p.p. do acumulado: `OK` (D-1); acima: `RISCO (baixa)`; CA-21
     em 2 casas diferente só por arredondamento: `RISCO (baixa)`;
   - 500 sob leitura concorrente: `BUG (alta)` até 50 simultâneas, `BUG (média)` acima;
   - 121 itens com p95 acima de 2 s ou de 10 vezes o `/accumulated`: `RISCO (média)`;
   - 500 só com dado sujo semeado por SQL (B10): `BUG (média)`; estouro com 500: `BUG (alta)`;
   - calendário em cache, que só reage ao reinício: observação, sem severidade;
   - `months` com `nullable: true` no Swagger sem nunca vir `null`: observação (convenção do
     Swashbuckle já registrada na spec).
5. **Data da execução.** A RN-20 não olha a data de hoje. Só o L da cópia e o M mudam os números,
   e os scripts os leem na hora. B01 e B02 pedem a máquina sem outra carga por uns 40 minutos. Há
   preferência de dia?
