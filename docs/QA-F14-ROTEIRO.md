# Roteiro de QA — F14: Endurecimento pós-auditoria

Roteiro exploratório para o agente `qa-exploratorio`. O relatório vai em `docs/QA-F14.md` (se as
partes rodarem em paralelo, `docs/QA-F14-parteA.md` e `docs/QA-F14-parteB.md`, consolidados pelo
coordenador). **Status: aprovado pelo Matheus em 08/12/2026, com todas as "Decisões antes de executar"
aceitas como propostas** (cópia da carteira, `docker start` só para o dump, download do `curlimages/curl`, classificações dos itens 4 e 5 e execução imediata).

A F14 não acrescenta campo nenhum às respostas. Ela muda o comportamento da API em cinco pontos:
teto de taxa por indexador no cadastro e na alteração (RN-19); estouro de `decimal` nas projeções, no
consolidado e no acumulado como 400 em vez de 500; 409 quando duas escritas disputam o mesmo título
(RN-06 sob concorrência); limite de escritas por IP com 429 (`RateLimiting:WritesPerMinute`, padrão
30); e `X-Forwarded-For` aceito só de redes em `ForwardedHeaders:KnownNetworks`. O "usuário" desta
fase tem três caras: o front `renda-fixa-web`, que repete a operação no 409 e espera o `Retry-After`
no 429; quem opera a API (Compose, contêiner, Terraform), que escreve as duas chaves de configuração;
e quem tenta abusar da API pela porta publicada.

A pergunta que guia cada cenário: **em que caso a API responde 500, grava um aporte fora da
vigência, aceita uma taxa acima do teto (ou recusa uma no teto), deixa passar mais escritas que o
limite, limita quem não devia, sobe com uma configuração que devia recusar, ou responde diferente da
`main` numa rota que a fase não devia ter mudado?**

## O que a validação já provou (não se repete aqui)

A `docs/VALIDACAO-F14.md` (08/12/2026) provou, e este roteiro não refaz como caso próprio:

- build sem warning, 1040 testes, cobertura de Domain (97,6%) e Application (95,05%), Stryker com
  96,63%; restore com `--locked-mode`, imagem sem `appsettings.Development.json`, bundle de
  migrations sem mudar o lock, `terraform validate` e `terraform test` (58 de 58);
- `docker compose config` com as portas em `127.0.0.1` e `RateLimiting__WritesPerMinute: "1000"`;
- ao vivo, POST e PUT com a taxa no teto e no teto + 0,000001 nos três indexadores (literais simples:
  `100`, `100.000001`, `500`, `500.000001`);
- ao vivo, com o limite padrão: 30 POST aceitos e o 31º com 429, `Retry-After: 60`, envelope e
  mensagem; PUT e DELETE na mesma partição; 60 GET e 60 `/health` sem 429;
- ao vivo, o estouro do CDI como 400 nas três rotas de projeção, com CDI de 20% ao dia gravado no
  banco de verificação, título CDB Cdi 500 (dentro do teto);
- por teste automatizado: os casos A a G de estouro da spec, os cinco cenários determinísticos e a
  disputa paralela de 20 rodadas da RN-06 (PostgreSQL real), os 409 nos três casos de uso, a
  partição por `X-Forwarded-For` com `TestServer`, os valores `0`, `-1` e `abc` na configuração e o
  `swagger.json` com 429 e 409.

## O que a validação não cobriu (foco deste roteiro)

- **409 provocado por requisições HTTP realmente simultâneas** contra a API em contêiner. A
  validação não fez smoke de 409 ("como combinado"); a prova é um teste de repositório com dois
  `DbContext`. Nunca se viu, pela API, o que respondem DELETE + aporte, DELETE + PUT, dois PUT, nem
  se alguma combinação devolve 500 (por exemplo, violação de chave estrangeira não traduzida em 409)
  ou deixa um aporte fora da vigência;
- **taxa com escala e notação fora do comum** perto dos tetos: `100.0000000`, `1e2`, `5E+2`,
  `100.00000000000000000000000001`, `-0`, números que não cabem no `decimal`; e a mensagem e o
  status quando o `indexType` vem numérico, minúsculo ou inválido;
- **título legado acima do teto** pela API: leitura, projeção, consolidado, `PUT` só de nome, `PUT`
  que baixa a taxa, aporte e remoção; e os títulos acima do teto que já existem na carteira copiada
  do Compose (QAs anteriores);
- **estouro fora do CDI**: o acumulado de IPCA (RN-13) e a projeção IPCA+ com IPCA absurdo, o
  consolidado estourado com dados válidos (milhares de aportes de principal máximo), datas extremas;
- **limite de escritas fora do caminho feliz**: o que conta (400, 404, 405, 415, `POST /health`),
  `PATCH`, `HEAD`, `OPTIONS`, métodos personalizados e em minúsculas, variações de caminho, rajada
  simultânea, a virada da janela e a honestidade do `Retry-After`;
- **`X-Forwarded-For` como abuso**: forjado direto na porta publicada, vários IPs no cabeçalho, porta
  junto do IP, lixo, IPv6 e IPv4 mapeado em IPv6, através de um proxy confiável de verdade (um
  contêiner na mesma rede) e não do `TestServer`;
- **configuração**: `RateLimiting__WritesPerMinute` com espaços, sinal, zero à esquerda, notação
  científica, vazio, maior que `int`; `ForwardedHeaders__KnownNetworks` com IP sem máscara, máscara
  inválida, bits de host, espaço, lista numa string só, forma escalar sem índice;
- **contrato**: nada antigo mudou, conferido resposta contra resposta com a `main` sobre os mesmos
  dados (a validação provou "só aditivo" pelo `swagger.json` e pelos testes); o `swagger.json` com
  409 e 429 contra a `main` e contra o corpo real do 429.

## Regras herdadas do agente, adaptadas à fase

- **Caixa-preta primeiro.** Use a API como o README, o Swagger e o `FixedIncome.Api.http` ensinam.
  O código de `src/` só é aberto para explicar um achado já reproduzido.
- **Tudo reproduzível.** Cada achado traz método, URL, cabeçalhos relevantes, corpo, a resposta
  obtida (status, cabeçalhos relevantes e trecho do JSON), a esperada e a fonte da expectativa
  (RN-xx, D-x da `SPEC-F14-EXECUCAO.md`, README, bom senso de API). Achado de concorrência traz
  também a rodada, a combinação de status e o estado final lido depois.
- **Nada é corrigido.** O único arquivo que o QA cria no repositório é `docs/QA-F14.md` (ou as
  partes). Scripts e saídas ficam no scratchpad.
- **Não destrua dados.** Nada de `docker compose down -v`, nada de apagar volume, nenhuma escrita no
  banco do Compose. Todo dado de teste leva o prefixo `QA-F14` no nome e no emissor.
- **500 é sempre achado.** Entrada inválida deve virar 400 no envelope `ApiResponse`, com mensagem
  útil e `data` nulo. 500 que a `main` também dá continua sendo achado, marcado "anterior à fase".
- **Não invente resultado.** O que depender de autorização não dada, de imagem que não baixou ou de
  rede indisponível fica `NÃO EXECUTADO`, com o motivo. Corrida que não produziu nenhuma disputa
  (zero 409 em todas as rodadas) é `NÃO CONCLUSIVO`, nunca `OK`.

## Ambiente

### O que depende de hoje e do que não depende

Quase nada depende do dia. A RN-19, o 409 e o limite de escritas não olham data. As corridas usam
títulos prefixados com datas fixas de 2025 a 2027. O estouro usa CDI real de 2025 (X01) e cotações
manipuladas num banco próprio (X02, X03). Só a comparação com a `main` sem `referenceDate` depende da
última cotação de CDI, e as duas APIs leem o mesmo banco com a importação desligada, então a data
padrão é a mesma nas duas. Registre mesmo assim, no início e no fim:

| Símbolo | O que é | Como obter |
|---|---|---|
| **T** | hoje em Brasília | `date -u -d '-3 hours' '+%F %T'`; conferir com o cabeçalho `Date` da API |
| **L** | última cotação de CDI do banco copiado | último item de `GET /api/indexes/Cdi?from=<T−20 dias>&to=<T>` |
| **H** | commit e árvore | `git rev-parse HEAD origin/main` e `git diff \| sha256sum` (a fase não está commitada) |

O limite de escritas trabalha em janelas de um minuto: os cenários do bloco L medem tempo. Rode-os
com a máquina sem outra carga pesada (nada de `docker build` ou de corrida do bloco C ao mesmo
tempo), para o tempo medido não ser do computador.

### Pilha isolada

Nada roda no Compose. A imagem da fase é montada da árvore de trabalho com `docker build .` (o mesmo
`Dockerfile` que o Compose usa, com `--locked-mode`), e a da `main` de `git archive origin/main`, as
duas sem tocar o repositório nem os contêineres do Compose.

| Contêiner | Porta no host | Imagem | Banco | Configuração | Para quê |
|---|---|---|---|---|---|
| `qaf14-db` | nenhuma | `postgres:16-alpine` | `qaf14` e `qaf14x` | — | os dois bancos |
| `qaf14-fase` | `127.0.0.1:28141` | fase | `qaf14` | limite 100000 | RN-19, corridas, contrato |
| `qaf14-l30` | `127.0.0.1:28142` | fase | `qaf14` | **sem** `RateLimiting__WritesPerMinute` | limite padrão (bloco L) |
| `qaf14-main` | `127.0.0.1:28143` | `origin/main` | `qaf14` | — | comparação |
| `qaf14-cfg` | `127.0.0.1:28144` | fase | `qaf14` | varia, efêmero | bloco K |
| `qaf14-x` | `127.0.0.1:28145` | fase | `qaf14x` | limite 100000 | estouro, cotações manipuladas |
| `qaf14-fwd` | `127.0.0.1:28146` | fase | `qaf14` | limite 3, `KnownNetworks` = IP do proxy | L08 |
| `qaf14-proxy` | nenhuma | `curlimages/curl` | — | — | "ALB" de mentira na mesma rede |

Todas as APIs com `ASPNETCORE_ENVIRONMENT=Development` (Swagger ligado, como no Compose) e
`IndexRatesImport__Enabled=false` (sem internet, cotações paradas). O limite 100000 em `qaf14-fase` e
`qaf14-x` existe para o limite não interferir nas corridas e nas cargas; o padrão de 30 é exercitado
só em `qaf14-l30`, e o 1000 do Compose só é lido (`docker compose config`).

**A porta 8080 do host está ocupada por um `httpd.exe` que não é do projeto** (O-3 da validação).
Nenhuma porta deste roteiro é 8080. Antes de subir, confira que 28141 a 28146 estão livres
(`netstat -ano | grep -E ':2814[1-6] '`); se alguma estiver ocupada, use a faixa 28151 a 28156 e
troque as variáveis `BF`, `BL`, `BM`, `BC`, `BX` e `BW`. Use sempre `localhost` e confira
`Server: Kestrel` na primeira resposta de cada API.

### O que não pode ser tocado

- **O banco do Compose** (`fixedincome-db`, volume `renda-fixa-api_fixedincome-db-data`, com dados
  do Matheus): só leitura, e só na preparação (`pg_dump` e as fotos de contagem). Nenhum `insert`,
  `update` ou `delete`, nenhuma requisição de escrita a uma API que aponte para ele. Se o contêiner
  estiver parado, ele é iniciado só para o `pg_dump` e parado de novo no fim (decisão 2): o estado
  final do Compose é o que foi encontrado.
- **Os contêineres do Compose**: nada de `docker compose up`, `down`, `--build` ou `restart`.
- **`index_rate`**: manipulada só no banco `qaf14x`, sempre com `restaura` antes e depois.
- **O repositório**: só leitura, exceto o relatório. Nada de `git worktree`, `checkout`, `stash`,
  `reset`. A `main` vem de `git archive`.
- **`../renda-fixa-web`**: só leitura (`e2e/compose.yml` e `openapi/renda-fixa-api.json`).
- **O Docker Desktop**: não parar, não reiniciar, não limpar cache nem imagens alheias.

### Preparação (Git Bash, sequencial)

No PowerShell 5.1, `curl` é alias de `Invoke-WebRequest`: use o Git Bash para tudo. Se o ambiente
bloquear `sleep` em primeiro plano, troque os laços `until ...; do sleep 1; done` por
`node -e "setTimeout(()=>{},1000)"` dentro do laço; os scripts `.mjs` já esperam sozinhos.

0. **Variáveis e foto do estado** (só leitura):

   ```bash
   export MSYS_NO_PATHCONV=1
   REPO=/c/Users/matheuss/Desktop/renda-fixa/renda-fixa-api
   WEB=/c/Users/matheuss/Desktop/renda-fixa/renda-fixa-web
   QA="<scratchpad da sessão>/qaf14"; mkdir -p "$QA"/{js,main,out}
   QAW="$(cygpath -m "$QA")"          # caminho C:/... para o node e o docker.exe
   cd "$REPO" && git rev-parse HEAD origin/main && git status --short > "$QA/git-status-antes.txt"
   git diff | sha256sum | tee "$QA/arvore.txt"; wc -l < "$QA/git-status-antes.txt"
   docker version --format '{{.Server.Version}}'; node --version        # node 18 ou mais (fetch)
   docker ps -a --format '{{.Names}} {{.Image}} {{.Status}} {{.Ports}}' > "$QA/antes-ps.txt"
   docker volume ls -q | sort > "$QA/antes-volumes.txt"
   docker inspect -f '{{.Name}} {{.State.Status}}' fixedincome-db fixedincome-api 2>&1 | tee "$QA/compose-antes.txt"
   netstat -ano | grep -E ':(8080|5432|2814[1-6]) ' | grep -i listen
   ```

   Esperado: `HEAD` igual a `origin/main` (`4dcd63a`) e a fase só na árvore de trabalho. Se a fase já
   tiver sido commitada, a "main" passa a ser o commit anterior ao da fase: registre qual foi usado.

1. **Imagens** (sem passar pelo Compose):

   ```bash
   cd "$REPO" && docker build -q -t qaf14-fase:latest .
   git -C "$REPO" archive origin/main | tar -x -C "$QA/main"
   docker build -q -t qaf14-main:latest "$QAW/main"
   docker run --rm --entrypoint ls qaf14-fase:latest /app | grep -i appsettings     # só appsettings.json
   docker pull -q curlimages/curl:latest || echo "sem curlimages: L08 usa o wget do postgres:16-alpine"
   ```

2. **Cópias do Compose e fotos** (só leitura; decisões 1 e 2):

   ```bash
   grep -q 'fixedincome-db running' "$QA/compose-antes.txt" || docker start fixedincome-db   # só se estava parado
   until docker exec fixedincome-db pg_isready -U fixedincome >/dev/null 2>&1; do sleep 1; done
   sqc() { docker exec fixedincome-db psql -U fixedincome -d fixedincome -tAc "$1"; }
   FOTO="select 'asset', count(*), md5(string_agg(id||name||issuer||rate||issue_date||maturity_date, ',' order by id)) from fixed_income_asset
         union all select 'position', count(*), md5(string_agg(id||asset_id||invested_amount||application_date, ',' order by id)) from position
         union all select 'index_rate', count(*), md5(string_agg(index_type||reference_date||value, ',' order by index_type, reference_date)) from index_rate"
   sqc "$FOTO" | tee "$QA/compose-foto-antes.txt"
   sqc 'select "MigrationId" from "__EFMigrationsHistory" order by 1' | tee "$QA/compose-migrations.txt"   # a F14 já aparece (efeito da validação)
   docker exec fixedincome-db pg_dump -U fixedincome -d fixedincome --schema-only --no-owner --no-privileges > "$QA/schema.sql"
   docker exec fixedincome-db pg_dump -U fixedincome -d fixedincome --data-only --no-owner \
     -t holiday -t index_rate -t '"__EFMigrationsHistory"' > "$QA/mercado.sql"
   docker exec fixedincome-db pg_dump -U fixedincome -d fixedincome --data-only --no-owner \
     -T holiday -T index_rate -T '"__EFMigrationsHistory"' > "$QA/carteira.sql"
   ```

   Sem a decisão 1, pule o terceiro `pg_dump`: o banco `qaf14` fica só com o mercado, o T01 compara
   só sobre os títulos `QA-F14` e o R05 fica `NÃO EXECUTADO`.

3. **Banco e APIs da pilha:**

   ```bash
   PG=QaF14Senha123
   docker network create qaf14-net
   docker run -d --name qaf14-db --network qaf14-net -e POSTGRES_USER=qaf14 -e POSTGRES_PASSWORD=$PG \
     -e POSTGRES_DB=qaf14 postgres:16-alpine
   until docker exec qaf14-db pg_isready -U qaf14 >/dev/null 2>&1; do sleep 1; done
   docker exec qaf14-db createdb -U qaf14 qaf14x
   for db in qaf14 qaf14x; do
     docker exec -i qaf14-db psql -U qaf14 -d $db -q < "$QA/schema.sql"
     docker exec -i qaf14-db psql -U qaf14 -d $db -q -v ON_ERROR_STOP=1 < "$QA/mercado.sql"; done
   docker exec -i qaf14-db psql -U qaf14 -d qaf14 -q -v ON_ERROR_STOP=1 < "$QA/carteira.sql"     # decisão 1
   sq()  { docker exec qaf14-db psql -U qaf14 -d qaf14  -tAc "$1"; }
   sqx() { docker exec qaf14-db psql -U qaf14 -d qaf14x -tAc "$1"; }
   sq "$FOTO" | diff - "$QA/compose-foto-antes.txt" && echo "cópia igual ao Compose"
   sqx "create table qa_index_rate_bkp as table index_rate"
   restaura() { sqx "begin; delete from index_rate; insert into index_rate select * from qa_index_rate_bkp; commit;"
                sqx "select count(*), md5(string_agg(index_type||reference_date||value, ',' order by index_type, reference_date)) from index_rate"; }
   restaura | tee "$QA/out/index-rate-qaf14x.txt"        # a linha de referência de "cotações restauradas"
   CS="Host=qaf14-db;Port=5432;Database=qaf14;Username=qaf14;Password=$PG"
   CSX="Host=qaf14-db;Port=5432;Database=qaf14x;Username=qaf14;Password=$PG"
   api() { local nome=$1 porta=$2 img=$3 cs=$4; shift 4
     docker run -d --name $nome --network qaf14-net -p 127.0.0.1:$porta:8080 -e ASPNETCORE_ENVIRONMENT=Development \
       -e ConnectionStrings__DefaultConnection="$cs" -e IndexRatesImport__Enabled=false \
       -e HTTPS_PROXY=http://127.0.0.1:9 -e HTTP_PROXY=http://127.0.0.1:9 "$@" $img >/dev/null
     until curl -sf localhost:$porta/health >/dev/null; do sleep 1; done; echo "$nome de pé em $porta"; }
   api qaf14-fase 28141 qaf14-fase:latest "$CS"  -e RateLimiting__WritesPerMinute=100000
   api qaf14-l30  28142 qaf14-fase:latest "$CS"
   api qaf14-main 28143 qaf14-main:latest "$CS"
   api qaf14-x    28145 qaf14-fase:latest "$CSX" -e RateLimiting__WritesPerMinute=100000
   BF=http://localhost:28141; BL=http://localhost:28142; BM=http://localhost:28143
   BC=http://localhost:28144; BX=http://localhost:28145; BW=http://localhost:28146
   for b in $BF $BL $BM $BX; do curl -sI $b/health | grep -iE '^(HTTP|server)' | tr -d '\r' | paste -sd' '; done
   curl -s $BF/swagger/v1/swagger.json | grep -o '"429"' | wc -l      # mais que 0: fase
   curl -s $BM/swagger/v1/swagger.json | grep -o '"429"' | wc -l      # 0: main
   reset_l30() { docker restart qaf14-l30 >/dev/null; until curl -sf $BL/health >/dev/null; do sleep 1; done; }
   ```

   O `reset_l30` zera o limitador (que vive em memória) e dá a cada cenário do bloco L uma janela
   nova, sem esperar um minuto. Registre se o reinício leva mais de 15 s.

4. **Funções da sessão:**

   ```bash
   B=$BF
   post() { curl -s -X POST -H 'Content-Type: application/json' -d "$2" "$B$1"; echo; }
   put()  { curl -s -X PUT  -H 'Content-Type: application/json' -d "$2" "$B$1"; echo; }
   del()  { curl -s -o /dev/null -w '%{http_code}\n' -X DELETE "$B$1"; }
   st()   { curl -s -o /dev/null -w '%{http_code}' "$1"; }
   id()   { node -e "const j=JSON.parse(require('fs').readFileSync(0,'utf8')); process.stdout.write(j.data ? j.data.id : 'ERRO '+j.statusCode+' '+j.message)"; }
   titulo() { post /api/assets "{\"name\":\"$1\",\"issuer\":\"QA-F14 Banco\",\"assetType\":\"$2\",\"indexType\":\"$3\",\"rate\":$4,\"issueDate\":\"$5\",\"maturityDate\":\"$6\"}" | id; }
   aporte() { post /api/positions "{\"assetId\":\"$1\",\"investedAmount\":$2,\"applicationDate\":\"$3\"}" | id; }
   legado() {   # legado <banco: sq|sqx> <nome> <assetType> <indexType> <rate> <emissão> <vencimento>: título gravado por SQL, sem a RN-19
     $1 "insert into fixed_income_asset (id, name, issuer, asset_type, index_type, rate, issue_date, maturity_date)
         values (gen_random_uuid(), '$2', 'QA-F14 Banco', '$3', '$4', $5, '$6', '$7') returning id" | head -1; }
   ```

   Guarde cada id devolvido em `$QA/out/ids.txt` com o nome do título e o banco: vai para a seção
   "Dados criados" do relatório. Um `ERRO` no lugar do id é registrado no cenário.

5. **Scripts** em `$QA/js` (o `node` recebe caminhos `C:/...`: use `$QAW`).

   `limite.mjs` — N escritas iguais, em sequência ou em paralelo, com `X-Forwarded-For` opcional
   (`{i}` no valor vira o número da requisição); imprime o histograma, a posição do primeiro 429, o
   `Retry-After`, o `Content-Type` e o corpo do 429, e qualquer 500:

   ```bash
   cat > "$QA/js/limite.mjs" <<'EOF'
   // uso: node limite.mjs <base> <n> <MÉTODO> <rota> [corpo|-] [--paralelo] [--xff=valor] [--ct=tipo]
   const [base, nS, metodo, rota, corpo = '-', ...op] = process.argv.slice(2);
   const n = Number(nS), par = op.includes('--paralelo');
   const xff = op.find(o => o.startsWith('--xff='))?.slice(6);
   const ct = op.find(o => o.startsWith('--ct='))?.slice(5) ?? 'application/json';
   const um = async i => {
     const h = {};
     if (corpo !== '-') h['content-type'] = ct;
     if (xff) h['x-forwarded-for'] = xff.replaceAll('{i}', String(i));
     const r = await fetch(base + rota, { method: metodo, headers: h, body: corpo === '-' ? undefined : corpo.replaceAll('{i}', String(i)) });
     return { i, s: r.status, ra: r.headers.get('retry-after'), ct: r.headers.get('content-type'), b: await r.text() };
   };
   const rs = [];
   if (par) rs.push(...await Promise.all([...Array(n)].map((_, k) => um(k + 1))));
   else for (let i = 1; i <= n; i++) rs.push(await um(i));
   const hist = {}; for (const r of rs) hist[r.s] = (hist[r.s] || 0) + 1;
   const r429 = rs.filter(r => r.s === 429);
   console.log(`${metodo} ${rota} x${n}${par ? ' em paralelo' : ''}${xff ? ' xff=' + xff : ''}: ${JSON.stringify(hist)}; não-429 = ${n - r429.length}; primeira 429 na ${r429[0]?.i ?? '-'}`);
   if (r429[0]) console.log(`  429: Retry-After ${r429[0].ra} | ${r429[0].ct} | ${r429[0].b}`);
   if (r429.some(r => r.ra !== r429[0].ra)) console.log('  Retry-After variou:', [...new Set(r429.map(r => r.ra))].join(' '));
   const outro = rs.find(r => r.s !== 429); if (outro) console.log(`  não-429 (${outro.s}): ${outro.ct} | ${outro.b.slice(0, 200)}`);
   const ruins = rs.filter(r => r.s >= 500); if (ruins.length) console.log(`  500! ${ruins.length}x: ${ruins[0].b.slice(0, 300)}`);
   EOF
   ```

   `janela.mjs` — esgota o limite com escritas que não gravam (`POST /api/assets` com `{}`), espera
   20 s, lê o `Retry-After`, tenta de segundo em segundo até liberar e conta quantas passam na janela
   nova:

   ```bash
   cat > "$QA/js/janela.mjs" <<'EOF'
   // uso: node janela.mjs <base> <limite>
   const [base, nS] = process.argv.slice(2), n = Number(nS);
   const espera = ms => new Promise(r => setTimeout(r, ms));
   const w = async () => { const r = await fetch(base + '/api/assets', { method: 'POST', headers: { 'content-type': 'application/json' }, body: '{}' }); await r.text(); return { s: r.status, ra: r.headers.get('retry-after'), t: Date.now() }; };
   const t0 = Date.now(), seg = t => ((t - t0) / 1000).toFixed(1);
   let ok = 0; for (let i = 0; i < n; i++) if ((await w()).s !== 429) ok++;
   const r0 = await w();
   console.log(`janela 1: ${ok} aceitas de ${n} até t=${seg(Date.now())}s; a ${n + 1}ª: ${r0.s}, Retry-After ${r0.ra}`);
   await espera(20000 - (Date.now() - t0));
   const r1 = await w(), prometido = (r1.t - t0) / 1000 + Number(r1.ra);
   console.log(`t=${seg(r1.t)}s: ${r1.s}, Retry-After ${r1.ra} -> promete liberar em t=${prometido.toFixed(1)}s`);
   let r, visto = new Set([r1.ra]);
   do { await espera(1000); r = await w(); if (r.s === 429) visto.add(r.ra); } while (r.s === 429 && r.t - t0 < 150000);
   console.log(`liberou em t=${seg(r.t)}s (status ${r.s}); prometido t=${prometido.toFixed(1)}s; diferença ${(prometido - (r.t - t0) / 1000).toFixed(1)} s; Retry-After vistos: ${[...visto].join(' ')}`);
   let ok2 = 1; for (let i = 1; i < n + 5; i++) if ((await w()).s !== 429) ok2++;
   console.log(`janela 2: ${ok2} aceitas de ${n + 5} tentativas (esperado ${n}), até t=${seg(Date.now())}s`);
   EOF
   ```

   `corrida.mjs` — por rodada, cria um título prefixado novo, dispara as operações do cenário ao
   mesmo tempo, e lê o estado depois: aportes no banco contra as respostas 201, aporte fora da
   vigência (RN-06), título removido que ainda responde, aporte órfão, envelope do 409 e qualquer 500:

   ```bash
   cat > "$QA/js/corrida.mjs" <<'EOF'
   // uso: node corrida.mjs <base> <cenário> [rodadas=30]
   // cenários: aporte-aporte, datas-aporte, nome-aporte, put-put, delete-put, delete-aporte, rajada, independentes
   const [base, cen, nS = '30'] = process.argv.slice(2), n = Number(nS);
   const MSG = 'O título foi alterado por outra requisição. Consulte-o de novo e repita a operação.';
   const call = async (m, u, b) => { const r = await fetch(base + u, { method: m, headers: b ? { 'content-type': 'application/json' } : {}, body: b ? JSON.stringify(b) : undefined }); const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {} return { m, s: r.status, t, j, ct: r.headers.get('content-type') }; };
   const novo = nome => ({ name: nome, issuer: 'QA-F14 Banco', assetType: 'Cdb', indexType: 'PreFixed', rate: 10, issueDate: '2025-01-01', maturityDate: '2027-01-04' });
   const upd = (nome, x = {}) => ({ name: nome, issuer: 'QA-F14 Banco', rate: 10, issueDate: '2025-01-01', maturityDate: '2027-01-04', ...x });
   const aporte = id => call('POST', '/api/positions', { assetId: id, investedAmount: 1000, applicationDate: '2025-06-02' });
   const tally = {}, ids = [], achados = []; let c409 = 0;
   for (let i = 1; i <= n; i++) {
     const nome = `QA-F14 C ${cen} ${i}`, cr = await call('POST', '/api/assets', novo(nome));
     if (cr.s !== 201) { console.log('cadastro falhou', cr.s, cr.t); process.exit(1); }
     const id = cr.j.data.id; ids.push(id); let ops, par = null;
     switch (cen) {
       case 'aporte-aporte': ops = [() => aporte(id), () => aporte(id)]; break;
       case 'datas-aporte': ops = [() => call('PUT', `/api/assets/${id}`, upd(nome, { issueDate: '2025-07-01' })), () => aporte(id)]; break;
       case 'nome-aporte': ops = [() => call('PUT', `/api/assets/${id}`, upd(nome + ' renomeado', { rate: 11 })), () => aporte(id)]; break;
       case 'put-put': ops = [() => call('PUT', `/api/assets/${id}`, upd(nome + ' A', { rate: 11 })), () => call('PUT', `/api/assets/${id}`, upd(nome + ' B', { rate: 12 }))]; break;
       case 'delete-put': ops = [() => call('DELETE', `/api/assets/${id}`), () => call('PUT', `/api/assets/${id}`, upd(nome + ' B', { rate: 12 }))]; break;
       case 'delete-aporte': ops = [() => call('DELETE', `/api/assets/${id}`), () => aporte(id)]; break;
       case 'rajada': ops = [...Array(10)].map(() => () => aporte(id)); break;
       case 'independentes': par = (await call('POST', '/api/assets', novo(nome + ' par'))).j.data.id; ids.push(par); ops = [() => aporte(id), () => aporte(par)]; break;
       default: throw new Error('cenário desconhecido: ' + cen);
     }
     const rs = await Promise.all(ops.map(f => f()));
     const chave = rs.map(r => `${r.m}:${r.s}`).sort().join(' + '); tally[chave] = (tally[chave] || 0) + 1;
     for (const r of rs) {
       if (r.s === 429) { console.log('429 do limite: aumente RateLimiting__WritesPerMinute desta API'); process.exit(1); }
       if (r.s >= 500) achados.push(`rodada ${i} ${r.m} ${r.s}: ${r.t.slice(0, 300)}`);
       if (r.s === 409) { c409++; if (r.j?.statusCode !== 409 || r.j?.success !== false || r.j?.message !== MSG || r.j?.data !== null || !String(r.ct).startsWith('application/json')) achados.push(`rodada ${i} 409 fora do envelope: ${r.ct} ${r.t}`); }
     }
     let aceitos = rs.filter(r => r.m === 'POST' && r.s === 201).length;
     if (cen === 'rajada') for (const r of rs.filter(r => r.s === 409)) { const rr = await aporte(id); if (rr.s === 201) aceitos++; else achados.push(`rodada ${i}: repetição do aporte depois do 409 deu ${rr.s} ${rr.t.slice(0, 150)}`); }
     const a = await call('GET', `/api/assets/${id}`);
     const ps = (await call('GET', '/api/positions')).j.data.filter(p => p.assetId === id);
     if (ps.length !== aceitos) achados.push(`rodada ${i}: ${ps.length} aportes no banco, ${aceitos} respostas 201`);
     if (a.s === 200) { for (const p of ps) if (p.applicationDate < a.j.data.issueDate || p.applicationDate > a.j.data.maturityDate) achados.push(`rodada ${i}: aporte ${p.id} em ${p.applicationDate} fora de ${a.j.data.issueDate}..${a.j.data.maturityDate} (RN-06)`); }
     else if (ps.length) achados.push(`rodada ${i}: título responde ${a.s} e tem ${ps.length} aportes`);
     const d = rs.find(r => r.m === 'DELETE');
     if (d && d.s < 300 && a.s !== 404) achados.push(`rodada ${i}: DELETE ${d.s} e o título ainda responde ${a.s}`);
     if (d && d.s < 300 && rs.some(r => r.m !== 'DELETE' && r.s < 300)) achados.push(`rodada ${i}: DELETE e a outra operação aceitos juntos: ${chave}`);
     if (cen === 'put-put' && a.s === 200) { const ok = rs.filter(r => r.s === 200).map(r => JSON.parse(r.t).data?.name); if (!ok.includes(a.j.data.name)) achados.push(`rodada ${i}: nome final ${a.j.data.name} não é de nenhum PUT aceito (${ok})`); }
     if (cen === 'independentes' && rs.some(r => r.s === 409)) achados.push(`rodada ${i}: 409 entre títulos diferentes`);
   }
   console.log(`${cen}, ${n} rodadas: ${JSON.stringify(tally)}; 409 = ${c409}`);
   for (const x of achados.slice(0, 30)) console.log('  ACHADO', x);
   console.log(achados.length ? `${achados.length} achados` : (c409 || cen === 'independentes' ? 'sem achados' : 'NÃO CONCLUSIVO: nenhuma disputa em ' + n + ' rodadas'));
   console.log('ids', ids.join(' '));
   EOF
   ```

   `taxas.mjs` — cadastra um título por literal de taxa, com o literal **cru** no JSON (sem passar por
   `JSON.stringify`), e mostra o status, a mensagem e o texto da taxa na resposta e no `GET`:

   ```bash
   cat > "$QA/js/taxas.mjs" <<'EOF'
   // uso: node taxas.mjs <base> <IndexType> <literal> [<literal> ...]
   const [b, ix, ...lits] = process.argv.slice(2);
   for (const lit of lits) {
     const nome = `QA-F14 R01 ${ix} ${lit}`.slice(0, 120);
     const corpo = `{"name":${JSON.stringify(nome)},"issuer":"QA-F14 Banco","assetType":"Cdb","indexType":${ix.startsWith('#') ? ix.slice(1) : JSON.stringify(ix)},"rate":${lit},"issueDate":"2025-01-01","maturityDate":"2027-01-04"}`;
     const r = await fetch(b + '/api/assets', { method: 'POST', headers: { 'content-type': 'application/json' }, body: corpo });
     const t = await r.text(); let j = {}; try { j = JSON.parse(t); } catch {}
     let extra = '';
     if (r.status === 201) { const g = await (await fetch(`${b}/api/assets/${j.data.id}`)).text(); extra = ` | rate na resposta ${t.match(/"rate":([^,}]+)/)?.[1]} | no GET ${g.match(/"rate":([^,}]+)/)?.[1]} | id ${j.data.id}`; }
     console.log(`${ix} ${lit.padEnd(34)} -> ${r.status} ${r.status === 201 ? '' : (j.message ?? t.slice(0, 200))}${extra}`);
   }
   EOF
   ```

   `compara14.mjs` — a mesma rota na `main` e na fase: status, corpo **byte a byte** e nomes de
   cabeçalho (fora `Date`); na diferença, mostra o trecho onde os textos se separam:

   ```bash
   cat > "$QA/js/compara14.mjs" <<'EOF'
   // uso: node compara14.mjs <baseMain> <baseFase> < urls.txt   (uma rota por linha; # comenta; "MÉTODO rota corpo" para escrita)
   import { readFileSync } from 'node:fs';
   const [bm, bf] = process.argv.slice(2);
   const linhas = readFileSync(0, 'utf8').split('\n').map(s => s.trim()).filter(s => s && !s.startsWith('#'));
   let iguais = 0; const difs = [];
   for (const l of linhas) {
     const [m0, ...resto] = l.split(' '); const escrita = /^(POST|PUT|DELETE|PATCH)$/.test(m0);
     const metodo = escrita ? m0 : 'GET', rota = escrita ? resto[0] : l, corpo = escrita ? resto.slice(1).join(' ') || undefined : undefined;
     const vai = async b => { const r = await fetch(b + rota, { method: metodo, headers: corpo ? { 'content-type': 'application/json' } : {}, body: corpo }); return { s: r.status, t: await r.text(), h: [...r.headers.keys()].filter(k => k !== 'date').sort().join(',') }; };
     const M = await vai(bm), F = await vai(bf);
     if (M.s === F.s && M.t === F.t && M.h === F.h) { iguais++; continue; }
     let k = 0; while (k < M.t.length && M.t[k] === F.t[k]) k++;
     difs.push(`${l}\n   status main ${M.s} fase ${F.s}${M.h !== F.h ? `\n   cabeçalhos main [${M.h}]\n              fase [${F.h}]` : ''}\n   main …${M.t.slice(Math.max(0, k - 60), k + 100)}\n   fase …${F.t.slice(Math.max(0, k - 60), k + 100)}`);
   }
   console.log(`${linhas.length} rotas: ${iguais} idênticas (status, corpo e nomes de cabeçalho), ${difs.length} diferentes`);
   for (const d of difs) console.log(' -', d);
   EOF
   ```

   `urls14.mjs` — a lista de leituras do T01, montada a partir da carteira copiada:

   ```bash
   cat > "$QA/js/urls14.mjs" <<'EOF'
   // uso: node urls14.mjs <base> > urls.txt
   const [b] = process.argv.slice(2);
   const g = async u => JSON.parse(await (await fetch(b + u)).text());
   const as = (await g('/api/assets')).data, ps = (await g('/api/positions')).data;
   const L = ['/api/assets', '/api/positions', '/health', '/api/portfolio/summary',
     '/api/portfolio/summary?referenceDate=2025-12-31', '/api/portfolio/summary?referenceDate=2030-01-02', '/api/portfolio/summary?referenceDate=2050-12-30',
     '/api/indexes/Cdi?from=2025-01-01&to=2025-12-31', '/api/indexes/Ipca?from=2024-01-01&to=2026-12-31',
     '/api/indexes/Cdi/accumulated?from=2025-01-02&to=2025-12-31', '/api/indexes/Ipca/accumulated?from=2025-01-01&to=2025-12-31',
     '/api/indexes/PreFixed?from=2025-01-01&to=2025-02-01', '/api/assets/00000000-0000-0000-0000-000000000000', '/api/assets/abc',
     '/api/portfolio/summary?referenceDate=31-12-2025', '/api/nada', '/swagger/index.html'];
   for (const a of as) L.push(`/api/assets/${a.id}`, `/api/assets/${a.id}/projection`, `/api/assets/${a.id}/projection?referenceDate=2026-06-30`);
   const passo = Math.max(1, Math.ceil(ps.length / 80));
   for (const p of ps.filter((_, k) => k % passo === 0)) L.push(`/api/positions/${p.id}/projection`, `/api/positions/${p.id}/projection?referenceDate=2026-06-30`);
   console.log(L.join('\n'));
   EOF
   ```

   `swdiff14.mjs` — o `swagger.json` da fase contra o da `main`: nenhuma rota, parâmetro, corpo,
   resposta ou schema antigo mudou; os códigos novos são exatamente 429 em toda escrita e 409 nas três
   rotas da spec; imprime o conteúdo das respostas novas e dos schemas novos:

   ```bash
   cat > "$QA/js/swdiff14.mjs" <<'EOF'
   // uso: node swdiff14.mjs <baseMain> <baseFase>
   const [bm, bf] = process.argv.slice(2);
   const [m, f] = await Promise.all([bm, bf].map(async b => (await fetch(b + '/swagger/v1/swagger.json')).json()));
   const ESC = ['post', 'put', 'patch', 'delete'], C409 = ['put /api/assets/{id}', 'delete /api/assets/{id}', 'post /api/positions'];
   const e = [], J = JSON.stringify;
   for (const [p, ops] of Object.entries(f.paths)) for (const [met, op] of Object.entries(ops)) {
     const k = `${met} ${p}`, mo = m.paths[p]?.[met];
     if (!mo) { e.push(`operação nova ${k}`); continue; }
     const rf = Object.keys(op.responses), rm = Object.keys(mo.responses);
     const novos = rf.filter(c => !rm.includes(c)).sort(), sumiram = rm.filter(c => !rf.includes(c));
     const esperados = [...(ESC.includes(met) ? ['429'] : []), ...(C409.includes(k.toLowerCase()) ? ['409'] : [])].sort();
     if (sumiram.length) e.push(`${k}: códigos removidos ${sumiram}`);
     if (J(novos) !== J(esperados)) e.push(`${k}: novos [${novos}], esperado [${esperados}]`);
     for (const c of rm) if (rf.includes(c) && J(op.responses[c]) !== J(mo.responses[c])) e.push(`${k} ${c}: resposta mudou`);
     if (J(op.parameters ?? []) !== J(mo.parameters ?? []) || J(op.requestBody ?? null) !== J(mo.requestBody ?? null)) e.push(`${k}: parâmetros ou corpo mudaram`);
     for (const c of novos) console.log(`${k} ${c}: ${J(op.responses[c]).slice(0, 400)}`);
   }
   for (const p of Object.keys(m.paths)) for (const met of Object.keys(m.paths[p])) if (!f.paths[p]?.[met]) e.push(`operação removida ${met} ${p}`);
   const sm = m.components?.schemas ?? {}, sf = f.components?.schemas ?? {};
   for (const s of Object.keys(sm)) if (J(sm[s]) !== J(sf[s])) e.push(`schema ${s} mudou ou sumiu`);
   for (const s of Object.keys(sf)) if (!sm[s]) console.log(`schema novo ${s}: ${J(sf[s]).slice(0, 400)}`);
   console.log(e.length ? e.join('\n') : 'Swagger: só aditivo, 429 em toda escrita e 409 nas três rotas');
   EOF
   ```

## Cenários

Legenda: **BUG** quando a resposta contraria a especificação, a spec da fase, o README ou uma regra do
agente; **RISCO** quando é defensável pela spec, mas surpreende o front, quem opera ou abre brecha;
**NÃO CONCLUSIVO** quando o cenário rodou e não produziu a situação que queria provar (corrida sem
disputa). Cada cenário traz prioridade (P1 a P3), bloco e tempo estimado.

Severidade dos bugs no relatório:

- **alta**: qualquer 500; aporte fora da vigência no banco; DELETE e a outra operação aceitos juntos;
  taxa acima do teto aceita (201/200) ou taxa no teto recusada; 409 em fluxo sequencial ou entre
  títulos diferentes; repetição depois do 409 que não resolve; mais escritas aceitas que o limite, do
  mesmo IP e na mesma janela, por qualquer caminho (método em minúsculas, caminho alternativo,
  rajada, `X-Forwarded-For` forjado de origem não confiável); leitura (`GET`, `HEAD`, `OPTIONS`,
  `/health`, Swagger) com 429; título legado ilegível (GET, lista ou projeção diferente de 200 quando
  o cálculo cabe); campo ou status antigo diferente da `main` numa rota que a fase não devia mudar.
- **média**: 409 ou 429 fora do envelope, com `data` não nulo, mensagem diferente da spec ou sem
  `Content-Type` JSON; `Retry-After` ausente, ou menor que a espera real (o cliente que obedece leva
  outro 429); `PATCH` fora do limite (a spec o inclui); configuração inválida que sobe calada, sobe
  com outro valor, ou não sobe sem mensagem clara no stderr e exit code 1 (stack trace no lugar da
  mensagem conta); configuração escrita de outra forma válida (escalar, minúsculas) ignorada sem
  aviso; `swagger.json` sem 409/429 onde devia, com 429 em leitura, ou diferente do corpo real.
- **baixa**: `Retry-After` maior que a espera real (conservador); mensagem com formato diferente
  (`100.0` no lugar de `100`); divergência de documentação (README, `.http`); IPv6 particionado por
  endereço e não por prefixo; IPv4 e o mesmo IPv4 mapeado em IPv6 em partições diferentes.

500 alcançado só com cotação manipulada no banco (X02, X03) é **alta** nas rotas e no indexador que a
spec manda devolver 400 (as três rotas de projeção e o acumulado de CDI) e **média** no acumulado de
IPCA, que a D-2 não listou mas a frase geral da RN-19 cobre; marque "anterior à fase" se a `main`
também dá 500.

### Bloco 0 — Reconhecimento

#### QA14-00 — Preparação e linha de base [P1, 20 min]

Passos 0 a 5 da preparação. Depois:

```bash
curl -s $BF/api/assets    | node -e "console.log('títulos', JSON.parse(require('fs').readFileSync(0,'utf8')).data.length)"
curl -s $BF/api/positions | node -e "console.log('aportes', JSON.parse(require('fs').readFileSync(0,'utf8')).data.length)"
curl -s "$BF/api/indexes/Cdi?from=$(date -d '-20 days' +%F)&to=$(date +%F)" | tail -c 200; echo      # L
for b in $BF $BM; do printf '%s resumo ' $b; curl -s -o /dev/null -w '%{http_code} %{time_total}s %{size_download}B\n' "$b/api/portfolio/summary"; done
docker logs qaf14-fase 2>&1 | grep -iE 'hosting environment|listening|fail|exception' | head -5
```

Esperado: os mesmos números de títulos e aportes da foto do Compose; resumo com o mesmo status nas
duas APIs (se a `main` der 500 e a fase 400, anote: é o caso que o T01 e o R05 explicam); nenhum
`fail:` no log ao subir.

### Bloco T — Contrato: nada antigo mudou

#### QA14-T01 — Leituras byte a byte, `main` contra fase [P1, 20 min, antes de qualquer escrita]

Roda antes dos blocos R e C, para as duas APIs lerem exatamente os mesmos dados.

```bash
node "$QAW/js/urls14.mjs" $BF > "$QA/out/urls-t01.txt"; wc -l < "$QA/out/urls-t01.txt"
node "$QAW/js/compara14.mjs" $BM $BF < "$QA/out/urls-t01.txt" | tee "$QA/out/t01.txt"
curl -sI $BM/api/assets | tr -d '\r' > "$QA/out/t01-h-main.txt"; curl -sI $BF/api/assets | tr -d '\r' > "$QA/out/t01-h-fase.txt"
diff "$QA/out/t01-h-main.txt" "$QA/out/t01-h-fase.txt"
```

Esperado (spec, "Fora de escopo": "Mudar campos de resposta existentes. A F14 só acrescenta os
códigos 409 e 429 às rotas de escrita"): todas as rotas idênticas, com uma exceção prevista: rota
em que a `main` responde 500 por estouro e a fase 400 com "O fator de crescimento está fora do
intervalo representável." (anote título e aporte culpados: vão para o R05). Nenhum cabeçalho novo
nas leituras (o limitador não deve acrescentar `X-RateLimit-*` nem `Retry-After` a respostas 200).

- BUG (alta): qualquer outra diferença de status ou de corpo.
- RISCO (baixa): cabeçalho novo numa leitura.

#### QA14-T02 — Respostas de escrita, `main` contra fase [P1, 15 min]

Escritas inválidas (não gravam) e as válidas mínimas, nas duas APIs. Os títulos válidos têm nomes
diferentes por API, então essas linhas comparam só status e forma (o script mostra a diferença; a
esperada é só `id` e `name`).

```bash
ID=$(B=$BF titulo "QA-F14 T02 base" Cdb PreFixed 10 2025-01-01 2027-01-04); echo "T02 base $ID qaf14" >> "$QA/out/ids.txt"
cat > "$QA/out/urls-t02.txt" <<EOF
POST /api/assets {}
POST /api/assets []
POST /api/assets null
POST /api/assets isto não é json
POST /api/assets {"name":"","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"PreFixed","rate":10,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
POST /api/assets {"name":"QA-F14 T02 x","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"PreFixed","rate":10,"issueDate":"2027-01-04","maturityDate":"2025-01-01"}
POST /api/assets {"name":"QA-F14 T02 x","issuer":"QA-F14 Banco","assetType":"Xyz","indexType":"PreFixed","rate":10,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
POST /api/assets {"name":"QA-F14 T02 x","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"Selic","rate":10,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
POST /api/assets {"name":"QA-F14 T02 x","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"PreFixed","rate":0,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
POST /api/assets {"name":"QA-F14 T02 x","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"PreFixed","rate":-1,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
POST /api/assets {"name":"QA-F14 T02 x","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"PreFixed","rate":10.1234567,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
POST /api/assets {"name":"QA-F14 T02 x","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"PreFixed","rate":2000000000000,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
POST /api/positions {}
POST /api/positions {"assetId":"00000000-0000-0000-0000-000000000000","investedAmount":1000,"applicationDate":"2025-06-02"}
POST /api/positions {"assetId":"$ID","investedAmount":0,"applicationDate":"2025-06-02"}
POST /api/positions {"assetId":"$ID","investedAmount":1000,"applicationDate":"2024-12-31"}
POST /api/positions {"assetId":"$ID","investedAmount":1000,"applicationDate":"2027-01-05"}
PUT /api/assets/00000000-0000-0000-0000-000000000000 {"name":"QA-F14 T02 y","issuer":"QA-F14 Banco","rate":10,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
PUT /api/assets/abc {"name":"QA-F14 T02 y","issuer":"QA-F14 Banco","rate":10,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}
PUT /api/assets/$ID {}
DELETE /api/assets/00000000-0000-0000-0000-000000000000
DELETE /api/assets/abc
POST /api/nada {}
PUT /api/positions {}
EOF
node "$QAW/js/compara14.mjs" $BM $BF < "$QA/out/urls-t02.txt" | tee "$QA/out/t02.txt"
for b in $BM $BF; do curl -s -o /dev/null -w "$b text/plain %{http_code}\n" -X POST -H 'Content-Type: text/plain' -d 'x' $b/api/assets; done
for b in $BM $BF; do B=$b; X=$(titulo "QA-F14 T02 $b" Cdb PreFixed 10 2025-01-01 2027-01-04); echo "T02 $b $X qaf14" >> "$QA/out/ids.txt"
  curl -s -X PUT -H 'Content-Type: application/json' -w ' %{http_code}\n' -d '{"name":"QA-F14 T02 put","issuer":"QA-F14 Banco","rate":11,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}' $b/api/assets/$X
  P=$(aporte $X 1000 2025-06-02); echo "aporte $P"; B=$b del /api/assets/$X; done
```

Esperado: as linhas idênticas, exceto a de `2000000000000` (status igual, 400; mensagem passa de "Rate
deve ser menor que 1000000000000" para a da RN-19, "Rate deve ser no máximo 100 para títulos
indexados a PreFixed."), que a spec prevê. As válidas (201, 200, 201, 400 no DELETE com aporte) com
os mesmos status e as mesmas chaves nas duas APIs.

- BUG (alta): status ou mensagem diferente em qualquer outra linha.
- RISCO (baixa): a mensagem da RN-19 para `2000000000000` deixa de dizer que o valor não cabe na
  coluna (é o comportamento previsto; só registrar como observação para o front).

#### QA14-T03 — Swagger: `main` contra fase, e o 429 documentado contra o real [P1, 10 min]

```bash
node "$QAW/js/swdiff14.mjs" $BM $BF | tee "$QA/out/t03.txt"
curl -s $BF/swagger/v1/swagger.json | node -e "
  const s=JSON.parse(require('fs').readFileSync(0,'utf8'));
  for (const [p,o] of Object.entries(s.paths)) for (const [m,op] of Object.entries(o)) for (const c of ['409','429']) if (op.responses[c])
    console.log(m.toUpperCase(), p, c, JSON.stringify(op.responses[c].content?.['application/json']?.schema), 'headers:', Object.keys(op.responses[c].headers||{}).join(',')||'-');"
```

Compare o schema citado no 409 e no 429 com o corpo real do 429 (L01) e do 409 (C01): as quatro
chaves `statusCode`, `success`, `message`, `data`, com os mesmos tipos.

Esperado (D-4, P7 da spec): saída "Swagger: só aditivo, 429 em toda escrita e 409 nas três rotas";
schema do 409 e do 429 igual ao envelope de erro já usado no 400 das mesmas rotas.

- BUG (média): 429 faltando numa escrita, 429 numa leitura, 409 fora das três rotas, schema que não
  bate com o corpo real.
- RISCO (baixa): `Retry-After` não documentado como cabeçalho da resposta 429 (o front gerado pelo
  OpenAPI não o enxerga).

#### QA14-T04 — `.http`, README, Compose e o front [P2, 15 min]

```bash
sed -n '/teto de 500%/,/^###/p' "$REPO/src/FixedIncome.Api/FixedIncome.Api.http"      # o exemplo novo
curl -s -X POST -H 'Content-Type: application/json' -w ' %{http_code}\n' $BF/api/assets \
  -d '{"name":"EXEMPLO-CDB taxa acima do teto","issuer":"Banco XYZ","assetType":"Cdb","indexType":"Cdi","rate":500.000001,"issueDate":"2026-06-01","maturityDate":"2027-06-01"}'
cd "$REPO" && docker compose config | grep -E 'published|host_ip|target|RateLimiting'       # só lê o arquivo
grep -n 'RateLimiting' "$WEB/e2e/compose.yml" || echo "e2e/compose.yml do front sem RateLimiting (pendência O-4)"
grep -c '"429"' "$WEB/openapi/renda-fixa-api.json"
grep -nE 'POST, `PUT` e `DELETE`|PATCH|429|409|teto|estouro|Estouro|KnownNetworks|WritesPerMinute' "$REPO/README.md"
```

Confira cada afirmação do README contra o resultado dos cenários (marque no relatório qual cenário
prova cada uma): "30 por minuto por IP por padrão" (L01), "abrange `POST`, `PUT` e `DELETE`" (L03:
a spec inclui `PATCH`), "zero, valor negativo ou não inteiro impede a API de subir" (K01), "429 com
`Retry-After`" (L01, L06), "Leituras e `/health` não têm limite" (L01, L03), "Um CIDR inválido em
`ForwardedHeaders:KnownNetworks` impede a API de subir (exit code 1)" (K02), o parágrafo da RN-19
(R01 a R03), o do estouro "projeção por aporte ou por título, resumo da carteira e acumulado de
indexador" (X01 a X05) e o do 409 (C01 a C07).

Esperado: o exemplo do `.http` com 400 e a mensagem da RN-19 para `Cdi`; portas em `127.0.0.1`.

- BUG (baixa): afirmação do README que o cenário desmente; exemplo do `.http` que não responde o que
  diz.
- Observação sem severidade: o `e2e/compose.yml` e o snapshot OpenAPI do front sem a F14 (pendência
  conhecida, O-4 da validação).

### Bloco R — RN-19, teto da taxa

#### QA14-R01 — Notação e escala da taxa no cadastro [P1, 20 min]

```bash
PRE=(100 100.0 100.000000 100.0000000 1e2 1E2 1e+2 10e1 0.1e3 100.000001 100.0000001 \
     100.00000000000000000000000001 99.99999999999999999999999999999 99.9999999 99.999999 \
     1e-6 1e-7 0.000001 0 -0 0.0 -0.0 -0.000001 -100 1e12 1e28 1e29 79228162514264337593543950336 1e400 \
     '"100"' null true '[100]' '{}')
CDI=(500 500.0 500.000000 500.0000000 5e2 5E+2 500.000001 500.0000001 0.0000005e9)
IPCA=(100 100.000001 1e2 100.0000000)
for b in $BF $BM; do echo "== $b"
  node "$QAW/js/taxas.mjs" $b PreFixed "${PRE[@]}"
  node "$QAW/js/taxas.mjs" $b Cdi "${CDI[@]}"
  node "$QAW/js/taxas.mjs" $b Ipca "${IPCA[@]}"; done | tee "$QA/out/r01.txt"
grep -c ' 500 ' "$QA/out/r01.txt"
```

Guarde os ids impressos (vão para "Dados criados"). Esperado na fase (RN-19, D-1; bom senso de
API para o que a spec não cobre):

| Literal | Esperado |
|---|---|
| `100`, `100.0`, `100.000000`, `1e2`, `1E2`, `1e+2`, `10e1`, `0.1e3` (PreFixed e Ipca); `500`, `500.0`, `500.000000`, `5e2`, `5E+2`, `0.0000005e9` (Cdi) | 201, o mesmo valor do teto (no `GET`, com a escala da coluna) |
| `100.000001`, `100.0000001` (PreFixed, Ipca); `500.000001`, `500.0000001` (Cdi) | 400, mensagem da RN-19 (teto antes das casas decimais) |
| `100.0000000`, `500.0000000` (valor igual ao teto, escala 7) | registrar: 201, ou 400 de casas decimais; ver a coluna da `main` com o mesmo literal |
| `100.00000000000000000000000001`, `99.99999999999999999999999999999` (mais dígitos que o `decimal` guarda) | registrar o que a desserialização fez (arredondou para o teto e aceitou, ou recusou); nunca 500 |
| `1e-6`, `0.000001` | 201 |
| `1e-7`, `99.9999999` | 400 de casas decimais |
| `0`, `-0`, `0.0`, `-0.0`, `-0.000001`, `-100` | 400 de taxa maior que zero |
| `1e12`, `1e28` | 400 RN-19 |
| `1e29`, `79228162514264337593543950336`, `1e400` | 400 de corpo inválido, mensagem útil, nunca 500 |
| `"100"`, `null`, `true`, `[100]`, `{}` | 400 de corpo inválido, igual à `main` |

Compare as duas colunas: na `main`, `100.000001` a `1e28` dão 201 (só havia o limite de 1 trilhão)
e o resto deve ser igual à fase. Qualquer diferença fora das taxas entre o teto e 1 trilhão é da fase.

- BUG (alta): 500; taxa acima do teto com 201; taxa no teto (qualquer notação) com 400 da RN-19.
- BUG (média): mensagem da RN-19 com o teto formatado diferente de `100`/`500`, ou citando outro
  indexador.
- RISCO (baixa): `100.0000000` recusado por casas decimais (valor no teto, escala 7), se a `main`
  faz o mesmo com `10.0000000` é anterior à fase; literal com 29 dígitos arredondado em silêncio para
  o teto e aceito.

#### QA14-R02 — Teto na alteração [P1, 15 min]

```bash
B=$BF
RA=$(titulo "QA-F14 R02 sem aporte" Cdb PreFixed 10 2025-01-01 2027-01-04)
RB=$(titulo "QA-F14 R02 com aporte" Cdb Cdi 100 2025-01-01 2027-01-04); RBP=$(aporte $RB 1000 2025-06-02)
echo "R02 $RA $RB $RBP qaf14" >> "$QA/out/ids.txt"
u() { printf '{"name":"%s","issuer":"QA-F14 Banco","rate":%s,"issueDate":"%s","maturityDate":"2027-01-04"%s}' "$1" "$2" "${3:-2025-01-01}" "$4"; }
for r in 100 1e2 100.0000000 100.000001 0 -0 1e400; do printf 'PreFixed %-12s ' $r; put /api/assets/$RA "$(u 'QA-F14 R02 sem aporte' $r)" | head -c 220; done
for r in 500 5e2 500.000001 501; do printf 'Cdi c/aporte %-10s ' $r; put /api/assets/$RB "$(u 'QA-F14 R02 com aporte' $r)" | head -c 220; done
printf 'indexType no corpo '; put /api/assets/$RA "$(u 'QA-F14 R02 sem aporte' 500 2025-01-01 ',"indexType":"Cdi"')" | head -c 220
printf 'datas e taxa ruins  '; put /api/assets/$RB "$(u 'QA-F14 R02 com aporte' 501 2025-02-01)" | head -c 220
curl -s $B/api/assets/$RA; echo; curl -s $B/api/assets/$RB; echo
```

Esperado (RN-19, "No `Update`, o `IndexType` é o da própria entidade"; RN-06): no teto, 200 (com e
sem aporte, a taxa é alterável com aportes); acima, 400 da RN-19 sem alterar o título (os dois `GET`
do fim mostram o estado da última alteração aceita); `indexType` no corpo do PUT ignorado (400 com
"... indexados a PreFixed", e não 200 por achar que é Cdi); com datas e taxa erradas juntas, uma
mensagem só e coerente (registre qual vem primeiro).

- BUG (alta): 200 acima do teto; título alterado por um PUT que respondeu 400; 500.
- RISCO (baixa): `indexType` no corpo aceito em silêncio sem aviso (o front pode achar que trocou o
  indexador).

#### QA14-R03 — Título legado acima do teto [P1, 20 min]

Títulos gravados por SQL no `qaf14`, como estaria um título cadastrado antes da F14:

```bash
LP=$(legado sq 'QA-F14 R03 LEGADO PRE 150' Cdb PreFixed 150 2025-01-01 2027-01-04)
LI=$(legado sq 'QA-F14 R03 LEGADO IPCA 100.5' Cdb Ipca 100.5 2025-01-01 2027-01-04)
LC=$(legado sq 'QA-F14 R03 LEGADO CDI 1E12' Cdb Cdi 999999999999.999999 2025-01-01 2027-01-04)
echo "R03 $LP $LI $LC qaf14 (SQL)" >> "$QA/out/ids.txt"; B=$BF
for x in $LP $LI $LC; do printf '%s GET %s lista %s\n' $x $(st "$B/api/assets/$x") $(curl -s $B/api/assets | grep -c "$x"); done
G0=$(curl -s $B/api/assets/$LP); LPP=$(aporte $LP 1000 2025-06-02); G1=$(curl -s $B/api/assets/$LP)
echo "aporte no legado: $LPP"; [ "$G0" = "$G1" ] && echo "título igual depois do aporte" || { echo "TÍTULO MUDOU"; echo "$G0"; echo "$G1"; }
for r in 2025-12-31 2026-06-30; do printf 'proj %s aporte %s título %s resumo %s\n' $r $(st "$B/api/positions/$LPP/projection?referenceDate=$r") \
  $(st "$B/api/assets/$LP/projection?referenceDate=$r") $(st "$B/api/portfolio/summary?referenceDate=$r"); done
printf 'PUT só nome, mesma taxa '; put /api/assets/$LP '{"name":"QA-F14 R03 LEGADO PRE renomeado","issuer":"QA-F14 Banco","rate":150,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}'
printf 'PUT Cdi 1e12, só nome    '; put /api/assets/$LC '{"name":"QA-F14 R03 renomeado","issuer":"QA-F14 Banco","rate":999999999999.999999,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}'
printf 'PUT baixa para o teto    '; put /api/assets/$LP '{"name":"QA-F14 R03 LEGADO PRE 150","issuer":"QA-F14 Banco","rate":100,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}'
printf 'DELETE legado sem aporte '; B=$BF del /api/assets/$LI
for x in $LP $LC; do printf '%s depois: ' $x; curl -s $BF/api/assets/$x | grep -oE '"(name|rate)":[^,]*' | paste -sd' '; done
```

Esperado (RN-19: "Títulos já gravados acima do teto continuam legíveis; para alterá-los, a nova taxa
precisa respeitar o teto"; spec: "inclusive quando a requisição repete a taxa antiga"): GET e lista
200; aporte no legado 201 e o título igual antes e depois (o aporte "toca" o título para o 409, mas
não pode mudar dado nenhum); projeções e resumo 200 (PreFixed 150 cabe); PUT só de nome com a taxa
antiga 400 com a mensagem da RN-19; PUT que baixa para o teto 200; DELETE do legado sem aporte com o
mesmo status de um DELETE comum.

- BUG (alta): GET, lista ou projeção diferente de 200; aporte recusado por causa da taxa gravada
  (a RN-19 fala em alterar o título, não em aportar nele); título alterado pelo aporte; 500.
- RISCO (média): a mensagem do PUT recusado não deixa claro que é a taxa **já gravada** que está
  acima do teto (o usuário só quis renomear).

#### QA14-R04 — `indexType` fora do comum [P2, 10 min]

```bash
for b in $BF $BM; do echo "== $b"
  for ix in '#2' '#1' '#0' '#99' '#-1' '"cdi"' '"CDI"' '" Cdi"' '"Cdi "' 'null' '"PreFixed,Cdi"'; do
    node "$QAW/js/taxas.mjs" $b "#${ix#\#}" 500 501 2>&1 | sed "s/^/$ix /"; done; done | tee "$QA/out/r04.txt"
```

(O prefixo `#` faz o `taxas.mjs` pôr o valor cru no JSON: `#2` vira `"indexType":2`, `#"cdi"` vira
`"indexType":"cdi"`.)

Esperado: `indexType` que a `main` aceita (numérico ou sem diferenciar maiúsculas, se for o caso)
segue o teto do indexador resolvido: 500 aceito e 501 recusado com a mensagem do indexador certo;
valor que a `main` recusa continua 400 com a mesma mensagem. Nenhum 500 (um `IndexType` fora do enum
que passe pela desserialização e caia no teto sem caso próprio é o risco a procurar: `#99`, `#-1`,
`"PreFixed,Cdi"`).

- BUG (alta): 500; título criado com `indexType` fora do enum; 501 aceito para um indexador resolvido
  como Cdi, ou 500 recusado.
- BUG (média): mensagem da RN-19 com um nome de indexador que não existe (por exemplo `99`).

#### QA14-R05 — Legados reais na carteira copiada [P1, 10 min, depende da decisão 1]

```bash
sq "select id, name, index_type, rate from fixed_income_asset
    where (index_type in ('PreFixed','Ipca') and rate > 100) or (index_type = 'Cdi' and rate > 500) order by rate desc" | tee "$QA/out/r05-legados.txt"
while IFS='|' read -r x nome ix rate; do
  printf '%s %s %s: GET %s | título fase %s main %s\n' "$nome" $ix $rate $(st "$BF/api/assets/$x") $(st "$BF/api/assets/$x/projection") $(st "$BM/api/assets/$x/projection")
done < "$QA/out/r05-legados.txt"
for b in $BF $BM; do printf '%s resumo ' $b; curl -s "$b/api/portfolio/summary" | head -c 200; echo; done
```

Esperado: a lista dos títulos acima do teto que a carteira já tem (de QAs anteriores); todos com GET
200; projeção com 200, ou 400 com a mensagem de estouro onde a `main` dava 500, nunca 500 na fase.

- BUG (alta): 500 na fase.
- RISCO (média): um único título legado estourado leva o resumo inteiro da carteira a 400; o front
  deixa de mostrar a carteira toda por causa de um título de teste. É o comportamento da spec (400 em
  vez de 500), mas registre quantos títulos legados causam isso na carteira real do Matheus.

### Bloco X — Estouro numérico (pilha `qaf14-x`, banco `qaf14x`)

Neste bloco, `B=$BX`. Cada cenário que mexe em `index_rate` começa e termina com `restaura` (a saída
tem de bater com `$QA/out/index-rate-qaf14x.txt`).

#### QA14-X01 — CDI legado de 1.000.000% com CDI real, as três rotas [P1, 15 min]

```bash
B=$BX; XL=$(legado sqx 'QA-F14 X01 LEGADO CDI 1E6' Cdb Cdi 1000000 2025-01-01 2027-01-04)
XP=$(aporte $XL 1000 2025-03-05); echo "X01 $XL $XP qaf14x" >> "$QA/out/ids.txt"
for k in $(seq 10 34); do r=$(date -d "2025-03-05 +$k days" +%F)
  printf '%s aporte %s título %s resumo %s\n' $r $(st "$B/api/positions/$XP/projection?referenceDate=$r") \
    $(st "$B/api/assets/$XL/projection?referenceDate=$r") $(st "$B/api/portfolio/summary?referenceDate=$r"); done | tee "$QA/out/x01.txt"
curl -s "$B/api/positions/$XP/projection?referenceDate=2025-04-08"; echo
A=$(grep ' 200 ' "$QA/out/x01.txt" | tail -1 | cut -d' ' -f1)
curl -s "$B/api/positions/$XP/projection?referenceDate=$A" | grep -oE '"grossAmount":[^,]*'
```

Esperado (spec, caso G com CDI real: fator diário perto de 6): uma única virada de 200 para 400, na
mesma data nas três rotas, entre 16 e 17 dias úteis depois do aporte; o 400 com "O fator de
crescimento está fora do intervalo representável." e `data` nulo; o último 200 com bruto da ordem
de 1000 × 6^16 ≈ 2,8e15.

- BUG (alta): 500 em qualquer linha; datas de virada diferentes entre as rotas; 200 de novo depois de
  um 400.

#### QA14-X02 — Acumulado de CDI com CDI manipulado (RN-13) [P1, 15 min]

```bash
restaura; B=$BX
sqx "update index_rate set value = 20 where index_type = 'Cdi' and reference_date between '2024-01-01' and '2024-12-31'"
for to in 2024-03-28 2024-06-28 2024-07-31 2024-08-15 2024-08-30 2024-09-30 2024-12-31; do
  printf '%s ' $to; curl -s -w ' %{http_code}\n' "$B/api/indexes/Cdi/accumulated?from=2024-01-02&to=$to" | tail -c 230; done | tee "$QA/out/x02.txt"
restaura
sqx "update index_rate set value = 999999.999999 where index_type = 'Cdi' and reference_date between '2024-01-02' and '2024-01-31'"
for to in 2024-01-04 2024-01-05 2024-01-10 2024-01-31; do printf '%s ' $to; curl -s -w ' %{http_code}\n' "$B/api/indexes/Cdi/accumulated?from=2024-01-02&to=$to" | tail -c 200; done
restaura
sqx "update index_rate set value = -100 where index_type = 'Cdi' and reference_date between '2024-01-02' and '2024-01-31'"
curl -s -w ' %{http_code}\n' "$B/api/indexes/Cdi/accumulated?from=2024-01-02&to=2024-01-31"
sqx "update index_rate set value = -999999.999999 where index_type = 'Cdi' and reference_date between '2024-01-02' and '2024-01-31'"
curl -s -w ' %{http_code}\n' "$B/api/indexes/Cdi/accumulated?from=2024-01-02&to=2024-01-31"
restaura
```

Esperado (spec: "por usar o mesmo `CdiFactor`, `GET /api/indexes/{indexType}/accumulated` (só
alcançável com CDI absurdo)"): com 20% ao dia, 200 com percentuais enormes até perto de 162 dias
úteis e 400 com a mensagem de estouro depois (a virada fica em agosto de 2024); com 999.999,999999%
ao dia (o maior valor que a coluna aceita), 400 em poucos dias; com −100% e −999.999,999999%, 200 ou
400, mas nunca 500.

- BUG (alta): 500 em qualquer linha (é uma das rotas que a spec manda devolver 400).
- RISCO (baixa): 200 com valor negativo absurdo (fator negativo) sem aviso: anterior à fase se a
  `main` faz o mesmo.

#### QA14-X03 — IPCA manipulado: acumulado e projeção IPCA+ no teto [P1, 20 min]

A spec tratou o estouro do IPCA na projeção (pontos (b) e (c)), mas não o acumulado de IPCA da
RN-13, que multiplica os meses e depois faz `(fator − 1) × 100`: com IPCA de 100% ao mês, o fator é
2^meses e a conversão para percentual estoura antes do produto (2^90 × 100 já passa de 7,9e28).

```bash
restaura; B=$BX
sqx "update index_rate set value = 100 where index_type = 'Ipca' and reference_date between '2015-01-01' and '2024-12-01'"
for m in 2021-12 2022-03 2022-05 2022-06 2022-07 2022-08 2022-09 2022-12 2023-01 2023-06; do
  to=$(date -d "$m-01 +1 month -1 day" +%F); printf '%s ' $to
  curl -s -w ' %{http_code}\n' "$B/api/indexes/Ipca/accumulated?from=2015-01-01&to=$to" | tail -c 200; done | tee "$QA/out/x03.txt"
XI=$(titulo "QA-F14 X03 LCA IPCA no teto" Lca Ipca 100 2015-01-01 2030-01-02); XIP=$(aporte $XI 0.01 2015-01-02)
XJ=$(titulo "QA-F14 X03 LCA IPCA minimo" Lca Ipca 0.000001 2015-01-01 2030-01-02); XJP=$(aporte $XJ 0.01 2015-01-02)
echo "X03 $XI $XIP $XJ $XJP qaf14x" >> "$QA/out/ids.txt"
for r in 2021-12-01 2022-06-01 2022-12-01 2023-01-02 2023-06-01; do
  printf '%s teto: aporte %s título %s | mínimo: aporte %s título %s | resumo %s\n' $r $(st "$B/api/positions/$XIP/projection?referenceDate=$r") \
    $(st "$B/api/assets/$XI/projection?referenceDate=$r") $(st "$B/api/positions/$XJP/projection?referenceDate=$r") \
    $(st "$B/api/assets/$XJ/projection?referenceDate=$r") $(st "$B/api/portfolio/summary?referenceDate=$r"); done | tee -a "$QA/out/x03.txt"
sqx "update index_rate set value = -100 where index_type = 'Ipca' and reference_date between '2015-01-01' and '2015-12-01'"
curl -s -w ' %{http_code}\n' "$B/api/indexes/Ipca/accumulated?from=2015-01-01&to=2015-12-31" | tail -c 200
printf 'projeção com IPCA -100%%: %s\n' $(st "$B/api/positions/$XIP/projection?referenceDate=2016-01-04")
restaura
```

Os títulos IPCA+ são criados pela API, dentro do teto (100 e 0,000001): é o caso E da spec com dados
que a API aceita. Se o calendário de feriados não cobrir 2015, a API recusa: anote e troque o período
por um coberto (o primeiro ano de `holiday`).

Esperado (RN-19: "Se um cálculo ainda assim ultrapassar a capacidade numérica do `decimal`, a API
responde 400 com mensagem de domínio, nunca 500"): no acumulado e nas projeções, uma virada de 200
para 400 por coluna, nunca 500; com IPCA de −100%, 200 ou 400, nunca 500.

- BUG (alta): 500 na projeção (ponto (b) ou (c) da spec) ou no resumo.
- BUG (média): 500 no acumulado de IPCA (fora dos pontos que a spec listou, mas contra a frase geral
  da RN-19); marque se a `main` também dá 500 com os mesmos dados (subir a `main` contra `qaf14x` é
  opcional: `api qaf14-main-x 28147 qaf14-main:latest "$CSX"`).

#### QA14-X04 — Consolidado estourado com dados válidos [P2, 25 min]

A spec (ponto (g)) diz que o consolidado estoura com dados que a API aceita: cerca de 4.100 aportes de
principal máximo num PreFixed 100% de 2020 a 2050.

```bash
restaura; B=$BX
X4=$(titulo "QA-F14 X04 PRE100" Cdb PreFixed 100 2020-01-02 2050-12-30)
X4P=$(aporte $X4 9999999999999999.99 2020-01-02); echo "X04 $X4 $X4P qaf14x" >> "$QA/out/ids.txt"
echo "principal máximo pela API: $X4P"                                       # um id: o valor é aceito
sqx "insert into position (id, asset_id, invested_amount, application_date)
     select gen_random_uuid(), '$X4', 9999999999999999.99, date '2020-01-02' from generate_series(1, 4499)"
for r in 2021-01-04 2035-01-02 2050-12-29; do
  printf '%s resumo ' $r; curl -s -o "$QA/out/x04-$r.json" --max-time 600 -w '%{http_code} %{time_total}s %{size_download}B' "$B/api/portfolio/summary?referenceDate=$r"
  printf ' | título '; curl -s -o /dev/null --max-time 600 -w '%{http_code} %{time_total}s' "$B/api/assets/$X4/projection?referenceDate=$r"
  printf ' | aporte %s\n' $(st "$B/api/positions/$X4P/projection?referenceDate=$r"); done | tee "$QA/out/x04.txt"
head -c 300 "$QA/out/x04-2050-12-29.json"; echo
docker stats --no-stream qaf14-x qaf14-db
sqx "delete from position where asset_id = '$X4'"; B=$BX del /api/assets/$X4
```

Esperado: 2021 com 200 (soma ≈ 4,5e19); 2050 com 400 nas rotas de soma (resumo e título) e 200 na do
aporte sozinho (≈ 2e25 cabe); nenhum 500, nenhum tempo esgotado. Registre o tempo do resumo de 4.500
aportes: é o mesmo risco de desempenho da F12 (risco 11) e da F13 (risco 3), agora com volume.

- BUG (alta): 500 ou resposta cortada.
- RISCO (média): resumo acima de 30 s (o front desiste antes); registre memória e CPU do `docker
  stats`.

#### QA14-X05 — Datas extremas [P2, 10 min]

```bash
B=$BX; XE=$(titulo "QA-F14 X05 PRE10" Cdb PreFixed 10 2025-01-01 2027-01-04); XEP=$(aporte $XE 1000 2025-06-02)
echo "X05 $XE $XEP qaf14x" >> "$QA/out/ids.txt"
for b in $BX $BM; do echo "== $b"; for u in "/api/portfolio/summary?referenceDate=9999-12-31" "/api/portfolio/summary?referenceDate=0001-01-01" \
  "/api/assets/$XE/projection?referenceDate=9999-12-31" "/api/positions/$XEP/projection?referenceDate=9999-12-31" \
  "/api/indexes/Cdi/accumulated?from=0001-01-01&to=9999-12-31" "/api/indexes/Ipca/accumulated?from=0001-01-01&to=9999-12-31" \
  "/api/indexes/Cdi/accumulated?from=1900-01-01&to=2100-01-01" "/api/indexes/Cdi?from=0001-01-01&to=9999-12-31"; do
  printf '%-75s ' "$u"; curl -s --max-time 120 -w ' %{http_code} %{time_total}s\n' "$b$u" | tail -c 180; done; done | tee "$QA/out/x05.txt"
```

(Na `main`, os ids de `XE` e `XEP` não existem no banco `qaf14`: as linhas de título e aporte dão 404
lá; compare só as rotas sem id.)

Esperado: 400 ou 200, com mensagem útil, nunca 500 nem tempo esgotado.

- BUG (alta): 500 na fase; marque "anterior à fase" se a `main` também der 500.

### Bloco C — RN-06 sob concorrência (pilha `qaf14-fase`)

Neste bloco, `B=$BF`. Cada cenário roda o `corrida.mjs` com 30 rodadas; se der `NÃO CONCLUSIVO`, rode
de novo com 100. Guarde a saída inteira (as combinações de status são a evidência). Combinações
aceitáveis por cenário:

| Cenário | Aceitável | Achado |
|---|---|---|
| `aporte-aporte` | 201+201, 201+409 | 409+409; 500; contagem no banco diferente dos 201 |
| `datas-aporte` (PUT move a emissão para depois do aporte) | 200+400, 200+409, 201+400, 201+409 | **200+201** (aporte fora da vigência); 500 |
| `nome-aporte` | 200+201, 200+409, 409+201 | 409+409; 500 |
| `put-put` | 200+200, 200+409 | 409+409; nome final de PUT que não respondeu 200 |
| `delete-put` | 204/200+404, 204/200+409, 200+409 (PUT antes), 409+200 | DELETE e PUT aceitos juntos; 500 |
| `delete-aporte` | DELETE aceito + aporte 404/409; aporte 201 + DELETE 400/409 | os dois aceitos; 500 (por exemplo, chave estrangeira não traduzida) |

#### QA14-C01 — Duplo aporte no mesmo título (duplo clique) [P1, 10 min]

```bash
node "$QAW/js/corrida.mjs" $BF aporte-aporte 30 | tee "$QA/out/c01.txt"
```

Esperado (RN-06: "também recebem 409 dois aportes simultâneos no mesmo título"): só combinações
aceitáveis, envelope do 409 com a mensagem exata, contagem no banco igual às respostas 201. Copie para
o relatório um 409 inteiro (status, `Content-Type`, corpo).

#### QA14-C02 — Alteração de datas e aporte (a disputa da RN-06) [P1, 10 min]

```bash
node "$QAW/js/corrida.mjs" $BF datas-aporte 30 | tee "$QA/out/c02.txt"
```

Esperado (RN-06: "nenhuma posição fora da vigência chega ao banco"): nenhuma rodada 200+201, nenhum
`ACHADO ... (RN-06)`.

- BUG (alta): qualquer aporte fora da vigência, ou 200+201 na mesma rodada.

#### QA14-C03 — Alteração só de nome e taxa simultânea a um aporte [P1, 5 min]

```bash
node "$QAW/js/corrida.mjs" $BF nome-aporte 30 | tee "$QA/out/c03.txt"
```

Esperado: as combinações da tabela. O 409 aqui é aceito pela RN-06 ("mesmo que só de nome ou
taxa"); registre a fração de rodadas com 409, que é a chance de o usuário ver o erro numa alteração
inocente.

#### QA14-C04 — Dois PUT no mesmo título [P1, 5 min]

```bash
node "$QAW/js/corrida.mjs" $BF put-put 30 | tee "$QA/out/c04.txt"
```

Esperado: o nome final é o de um PUT que respondeu 200 (nunca o de um que respondeu 409).

#### QA14-C05 — DELETE e PUT [P1, 5 min]

```bash
node "$QAW/js/corrida.mjs" $BF delete-put 30 | tee "$QA/out/c05.txt"
```

Esperado: nunca os dois aceitos; DELETE aceito implica o título com 404 depois; PUT depois de um
DELETE que já gravou responde 404 ou 409, nunca 500.

#### QA14-C06 — DELETE e aporte [P1, 10 min]

O caso que a spec não lista entre os 409 e que pode escapar da tradução: o aporte grava a posição e
"toca" o título na mesma transação; se o DELETE gravou antes, o banco pode recusar a posição pela
chave estrangeira antes de o EF perceber o conflito de versão.

```bash
node "$QAW/js/corrida.mjs" $BF delete-aporte 50 | tee "$QA/out/c06.txt"
docker logs qaf14-fase 2>&1 | grep -iE '23503|foreign key|PostgresException|DbUpdateException' | sort | uniq -c | head
```

Esperado (spec: "Remove título sem aportes"; RN-06): nunca DELETE e aporte aceitos juntos; título
removido sem aporte órfão; 409 ou 404 para quem perdeu; nenhum 500.

- BUG (alta): 500 (traga a linha do log); aporte aceito com o título removido.

#### QA14-C07 — Rajada de 10 aportes e a repetição [P1, 10 min]

```bash
node "$QAW/js/corrida.mjs" $BF rajada 20 | tee "$QA/out/c07.txt"
```

O script repete, em sequência, cada aporte que levou 409, como o README orienta o front.

Esperado (RN-06: "Em todos os casos, repetir a operação resolve"): todas as repetições com 201; no
banco, 10 aportes por título. Registre quantos dos 10 levam 409 na primeira tentativa.

- BUG (alta): repetição sem 201.
- RISCO (baixa): mais da metade da rajada com 409 (um front que importa vários aportes de uma vez,
  em paralelo, falha quase sempre).

#### QA14-C08 — Títulos diferentes não disputam [P1, 5 min]

```bash
node "$QAW/js/corrida.mjs" $BF independentes 30 | tee "$QA/out/c08.txt"
```

Esperado: 201+201 em todas as rodadas.

- BUG (alta): qualquer 409 (falso conflito entre títulos diferentes).

#### QA14-C09 — Fluxo sequencial sem disputa [P1, 10 min]

```bash
B=$BF; S=$(titulo "QA-F14 C09 sequencial" Cdb PreFixed 10 2025-01-01 2027-01-04); echo "C09 $S qaf14" >> "$QA/out/ids.txt"
U='{"name":"QA-F14 C09 sequencial %s","issuer":"QA-F14 Banco","rate":%s,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}'
for i in 1 2 3; do printf 'PUT %s ' $i; put /api/assets/$S "$(printf "$U" $i 1$i)" | head -c 80; done
for i in 1 2 3; do printf 'aporte %s %s\n' $i $(aporte $S 1000 2025-06-0$((i+1))); printf 'PUT ' ; put /api/assets/$S "$(printf "$U" a$i 2$i)" | head -c 80; done
printf 'PUT datas com aporte (RN-06, 400) '; put /api/assets/$S '{"name":"x","issuer":"QA-F14 Banco","rate":10,"issueDate":"2025-02-01","maturityDate":"2027-01-04"}' | head -c 160
printf 'DELETE com aporte (400) '; del /api/assets/$S
T=$(titulo "QA-F14 C09 remove" Cdb PreFixed 10 2025-01-01 2027-01-04); put /api/assets/$T "$(printf "$U" r 10)" >/dev/null; printf 'PUT e DELETE em sequência: '; del /api/assets/$T
V=$(titulo "QA-F14 C09 depois do 409" Cdb PreFixed 10 2025-01-01 2027-01-04)
node -e "const b='$BF',id='$V',a=()=>fetch(b+'/api/positions',{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify({assetId:id,investedAmount:1000,applicationDate:'2025-06-02'})}).then(r=>r.status);
  (async()=>{for(let k=0;k<10;k++){const s=await Promise.all([a(),a()]); if(s.includes(409)){console.log('disputa',s); break;}} for(let k=0;k<5;k++) console.log('sequencial', await a());})()"
```

Esperado (spec: "Caminho sem disputa inalterado"): todos os PUT 200, todos os aportes com id, RN-06 e
DELETE com aporte com o 400 de antes, PUT seguido de DELETE com o status normal do DELETE, e os cinco
aportes sequenciais depois de uma disputa com 201 (o token de versão não fica "velho" entre
requisições).

- BUG (alta): qualquer 409 neste cenário.

#### QA14-C10 — O servidor durante as corridas [P2, 5 min]

```bash
docker logs qaf14-fase 2>&1 > "$QA/out/c10-log.txt"
grep -ciE 'fail:|exception' "$QA/out/c10-log.txt"
grep -iE 'fail:|exception' "$QA/out/c10-log.txt" | sed -E 's/[0-9a-f-]{36}/<id>/g' | sort | uniq -c | sort -rn | head -15
docker stats --no-stream qaf14-fase qaf14-db
sq "select count(*) from pg_stat_activity where datname = 'qaf14'"
```

Esperado: nenhuma exceção não tratada; o 409 registrado, se for, como aviso e não como erro com stack
trace; conexões do pool sem vazamento depois das corridas.

- RISCO (baixa): cada 409 logado como `fail:` com stack trace (ruído no log da AWS).

### Bloco L — Limite de escritas (pilha `qaf14-l30`, limite padrão)

Neste bloco, `B=$BL`. Cada cenário começa com `reset_l30`. As escritas de contagem usam corpos que
não gravam (`{}`, rota inexistente), salvo onde o cenário diz o contrário. Não rode o bloco L ao mesmo
tempo que outro bloco.

#### QA14-L01 — Contagem exata e a resposta 429 [P1, 10 min]

```bash
reset_l30; node "$QAW/js/limite.mjs" $BL 35 POST /api/assets '{}' | tee "$QA/out/l01.txt"
curl -s -D - -o /dev/null -X POST -H 'Content-Type: application/json' -d '{}' $BL/api/assets | tr -d '\r'
for u in /api/assets /api/positions /health /swagger/v1/swagger.json "/api/portfolio/summary"; do printf '%s ' $u; node "$QAW/js/limite.mjs" $BL 40 GET $u | head -1; done
reset_l30; L=$(B=$BF titulo "QA-F14 L01" Cdb PreFixed 10 2025-01-01 2027-01-04); echo "L01 $L qaf14" >> "$QA/out/ids.txt"
node "$QAW/js/limite.mjs" $BL 31 PUT /api/assets/$L '{"name":"QA-F14 L01 {i}","issuer":"QA-F14 Banco","rate":10,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}'
```

Esperado (spec, "Limite de escritas"): 30 não-429 e a 31ª em diante com 429; corpo
`{"statusCode":429,"success":false,"message":"Limite de 30 escritas por minuto atingido. Tente novamente em instantes.","data":null}`,
`Content-Type` JSON, `Retry-After` em segundos inteiros; leituras, `/health` e Swagger sem 429 depois
do limite; 30 PUT válidos aceitos (o PUT grava em `qaf14` pela `qaf14-l30`, por isso o título vem da
`qaf14-fase`).

- BUG (alta): 31 ou mais não-429; leitura com 429.
- BUG (média): envelope, mensagem ou `Retry-After` fora da spec.

#### QA14-L02 — O que conta no limite [P1, 10 min]

```bash
for c in "POST /api/assets {}" "POST /api/nada {}" "PUT /api/positions {}" "DELETE /api/assets/00000000-0000-0000-0000-000000000000 -" \
         "DELETE /api/assets/abc -" "POST /health -" "POST /swagger/v1/swagger.json -" "POST /api/assets x --ct=text/plain"; do
  reset_l30; set -- $c; node "$QAW/js/limite.mjs" $BL 31 "$@" | head -3; done | tee "$QA/out/l02.txt"
reset_l30; node "$QAW/js/limite.mjs" $BL 20 POST /api/nada '{}' | head -1; node "$QAW/js/limite.mjs" $BL 11 POST /api/assets '{}' | head -2
```

Para cada linha, anote o status das não-429 (400, 404, 405, 415) e se o corpo delas e o do 429 vêm no
envelope.

Esperado (spec: limite por método de escrita, "limitador global, e não atributo por action, para que
uma rota de escrita nova já nasça limitada"): todas as linhas com 30 não-429 e a 31ª com 429, inclusive
404, 405 e 415; a última linha mostra que escritas em rotas diferentes somam na mesma partição (20 + 10
aceitas, a 11ª com 429).

- BUG (alta): alguma linha com mais de 30 não-429 (escrita que escapa do limite).
- RISCO (baixa): 429 sem envelope numa rota inexistente, se a `main` dá o 404 no envelope; o 404 e o
  405 fora do envelope são anteriores à fase (T02).

#### QA14-L03 — Métodos [P1, 15 min]

```bash
reset_l30; node "$QAW/js/limite.mjs" $BL 31 PATCH /api/assets/00000000-0000-0000-0000-000000000000 '{}' | head -3
for m in HEAD OPTIONS PROPFIND PURGE; do reset_l30; node "$QAW/js/limite.mjs" $BL 40 $m /api/assets - | head -2; done   # sem corpo: o fetch recusa corpo em HEAD
reset_l30; node "$QAW/js/limite.mjs" $BL 30 POST /api/assets '{}' | head -1
for m in HEAD OPTIONS GET; do printf '%s depois do limite: ' $m; curl -s -o /dev/null -w '%{http_code}\n' -X $m $BL/api/assets; done
curl -s -o /dev/null -w 'OPTIONS preflight %{http_code}\n' -X OPTIONS -H 'Origin: http://localhost:4200' -H 'Access-Control-Request-Method: POST' $BL/api/assets
reset_l30                                   # minúsculas e mistas: o curl manda o método como escrito
N=0; for i in $(seq 1 40); do s=$(curl -s -o /dev/null -w '%{http_code}' -X post -H 'Content-Type: application/json' -d '{}' $BL/api/assets); [ $s != 429 ] && N=$((N+1)); done; echo "post minúsculo: $N não-429 de 40 (status da última: $s)"
for m in Post pOsT put Delete; do reset_l30; N=0; for i in $(seq 1 35); do s=$(curl -s -o /dev/null -w '%{http_code}' -X $m -H 'Content-Type: application/json' -d '{}' $BL/api/assets/00000000-0000-0000-0000-000000000000); [ $s != 429 ] && N=$((N+1)); done; echo "$m: $N não-429 de 35 (última $s)"; done
reset_l30; B=$BL; P=$(curl -s -X post -H 'Content-Type: application/json' -d '{"name":"QA-F14 L03 minusculo","issuer":"QA-F14 Banco","assetType":"Cdb","indexType":"PreFixed","rate":10,"issueDate":"2025-01-01","maturityDate":"2027-01-04"}' -w ' %{http_code}' $BL/api/assets); echo "post minúsculo válido: $P"
reset_l30; N=0; for i in $(seq 1 35); do s=$(curl -s -o /dev/null -w '%{http_code}' -X GET -H 'X-HTTP-Method-Override: POST' -H 'Content-Type: application/json' -d '{}' $BL/api/assets); [ $s = 429 ] && N=$((N+1)); done; echo "GET com X-HTTP-Method-Override: $N com 429"
```

Esperado (spec: "Métodos de escrita (`POST`, `PUT`, `PATCH` e `DELETE`) ... `GET`, `HEAD`,
`OPTIONS` e `/health` não são limitados"): `PATCH` com 429 na 31ª; `HEAD` e `OPTIONS` nunca 429,
nem depois do limite; métodos em minúsculas ou mistos **ou** recusados pelo servidor sem chegar à
action (400/405) **ou** contados no limite. O que não pode é um método escrito de outro jeito chegar à
action e não contar: registre se o `post` minúsculo válido criou um título (id na resposta).
`PROPFIND` e `PURGE`: registre (a spec não os lista; sem rota, devem dar 405 e o limite é indiferente).

- BUG (alta): `post`, `Post`, `put` ou `Delete` executando a action e passando de 30 não-429 (fuga do
  limite); `HEAD` ou `OPTIONS` com 429.
- BUG (média): `PATCH` fora do limite.
- BUG (baixa): o README dizer "abrange `POST`, `PUT` e `DELETE`" quando o limite também pega `PATCH`.

#### QA14-L04 — Variações de caminho [P2, 5 min]

```bash
reset_l30
for u in /api/assets /API/ASSETS /api/assets/ //api//assets '/api/assets?x=1' /api/%61ssets /api/assets/. /Api/Assets; do
  printf '%-18s ' "$u"; node "$QAW/js/limite.mjs" $BL 4 POST "$u" '{}' | head -1; done
```

Esperado: as 30 primeiras somando entre todas as variações (são 32 requisições: as duas últimas com
429), independentemente de cada variação chegar ou não à action.

- BUG (alta): mais de 30 não-429 no total.

#### QA14-L05 — Rajada simultânea [P1, 5 min]

```bash
reset_l30; node "$QAW/js/limite.mjs" $BL 100 POST /api/assets '{}' --paralelo | tee "$QA/out/l05.txt"
reset_l30; node "$QAW/js/limite.mjs" $BL 60 POST /api/positions '{"assetId":"00000000-0000-0000-0000-000000000000","investedAmount":1,"applicationDate":"2025-06-02"}' --paralelo | head -2
```

Esperado: exatamente 30 não-429 nas duas, sem 500.

- BUG (alta): mais de 30 não-429 (condição de corrida no limitador).
- RISCO (baixa): menos de 30 não-429.

#### QA14-L06 — A virada da janela e o `Retry-After` [P1, 10 min]

```bash
reset_l30; node "$QAW/js/janela.mjs" $BL 30 | tee "$QA/out/l06.txt"
reset_l30; node -e "setTimeout(()=>{},25000)"; node "$QAW/js/janela.mjs" $BL 30 | tee -a "$QA/out/l06.txt"
```

A segunda execução espera 25 s depois do reinício antes da primeira escrita: diz se a janela começa
na primeira escrita da partição ou no relógio do processo.

Esperado (spec: "janela fixa, sem fila", `Retry-After` "em segundos" do metadado do lease): janela 1
com 30; liberação por volta de t = 60 s; `Retry-After` lido em t = 20 s perto de 40 (o tempo que falta)
e, se for constante (60), a liberação nunca depois do prometido; janela 2 com exatamente 30. As 429
entre t = 20 s e a liberação não podem ter adiado a janela.

- BUG (média): liberação depois do prometido pelo `Retry-After` (o cliente que obedece leva outro
  429); janela 2 com número diferente de 30; tentativas rejeitadas empurrando a janela.
- RISCO (baixa): `Retry-After` constante de 60 quando faltam bem menos (o front espera mais que o
  necessário); janela presa ao relógio do processo, e não à primeira escrita (a primeira janela pode
  durar segundos).

#### QA14-L07 — `X-Forwarded-For` forjado direto na porta [P1, 10 min]

Sem `ForwardedHeaders:KnownNetworks`, só loopback é confiável. Visto de dentro do contêiner, o host
não é loopback, então o cabeçalho tem de ser ignorado.

```bash
reset_l30; node "$QAW/js/limite.mjs" $BL 35 POST /api/assets '{}' --xff='198.51.100.{i}' | head -2
reset_l30; node "$QAW/js/limite.mjs" $BL 35 POST /api/assets '{}' --xff='127.0.0.1' | head -1
reset_l30; node "$QAW/js/limite.mjs" $BL 35 POST /api/assets '{}' --xff='198.51.100.{i}, 127.0.0.1' | head -1
reset_l30; node "$QAW/js/limite.mjs" $BL 35 POST /api/assets '{}' --xff='::1' | head -1
reset_l30; N=0; for i in $(seq 1 35); do s=$(curl -s -o /dev/null -w '%{http_code}' -X POST -H 'Content-Type: application/json' -H "Forwarded: for=198.51.100.$i" -H "X-Real-IP: 198.51.100.$i" -d '{}' $BL/api/assets); [ $s != 429 ] && N=$((N+1)); done; echo "Forwarded e X-Real-IP: $N não-429"
```

Esperado (D-5: "o cliente não forja o IP"): 30 não-429 em todas as linhas.

- BUG (alta): qualquer linha com mais de 30 não-429 (o limite cai trocando um cabeçalho).

#### QA14-L08 — Proxy confiável de verdade [P1, 25 min]

Um contêiner `curl` na rede da pilha faz o papel do ALB. A API `qaf14-fwd` confia só no IP dele e tem
limite 3, para cada partição esgotar em 4 requisições.

```bash
docker run -d --name qaf14-proxy --network qaf14-net --entrypoint sleep curlimages/curl:latest infinity
PIP=$(docker inspect -f '{{(index .NetworkSettings.Networks "qaf14-net").IPAddress}}' qaf14-proxy); echo "proxy $PIP"
api qaf14-fwd 28146 qaf14-fase:latest "$CS" -e RateLimiting__WritesPerMinute=3 -e ForwardedHeaders__KnownNetworks__0=$PIP/32
px() { docker exec -e XFF="$1" -e N="${2:-4}" qaf14-proxy sh -c \
  'for i in $(seq $N); do if [ -n "$XFF" ]; then curl -s -o /dev/null -w "%{http_code} " -X POST -H "Content-Type: application/json" -H "X-Forwarded-For: $XFF" -d "{}" http://qaf14-fwd:8080/api/assets;
   else curl -s -o /dev/null -w "%{http_code} " -X POST -H "Content-Type: application/json" -d "{}" http://qaf14-fwd:8080/api/assets; fi; done; echo'; }
echo "a sem XFF:          $(px '')"
echo "b 198.51.100.1:     $(px 198.51.100.1)";  echo "  198.51.100.2:     $(px 198.51.100.2)"
printf 'c esquerda varia:   '; for i in 1 2 3 4; do px "203.0.113.$i, 198.51.100.3" 1 | tr -d '\n'; done; echo
printf 'd direita varia:    '; for i in 1 2 3 4; do px "198.51.100.1$i" 1 | tr -d '\n'; done; echo
printf 'e duas linhas:      '; for i in 1 2 3 4; do docker exec qaf14-proxy curl -s -o /dev/null -w '%{http_code} ' -X POST -H 'Content-Type: application/json' \
   -H "X-Forwarded-For: 203.0.113.$i" -H 'X-Forwarded-For: 198.51.100.5' -d '{}' http://qaf14-fwd:8080/api/assets; done; echo
px '' >/dev/null      # reesgota a partição do proxy, caso a janela da linha a já tenha virado
for v in abc unknown 1.2.3.999 '1.2.3.4:abc' ' ' ',' '198.51.100.6 198.51.100.7'; do printf 'f lixo %-28s %s\n' "[$v]" "$(px "$v" 2)"; done
echo "g porta 4444: $(px 198.51.100.8:4444 2) porta 5555: $(px 198.51.100.8:5555 2)"
echo "h 2001:db8::1 $(px 2001:db8::1)  2001:db8::2 $(px 2001:db8::2)  2001:DB8:0:0::1 $(px 2001:DB8:0:0::1 1)  [2001:db8::5]:443 $(px '[2001:db8::5]:443')"
echo "i 198.51.100.9 $(px 198.51.100.9 3) ::ffff:198.51.100.9 $(px ::ffff:198.51.100.9 1)"
printf 'j do host (não confiável): '; node "$QAW/js/limite.mjs" $BW 6 POST /api/assets '{}' --xff='198.51.100.2{i}' | head -1
px '' >/dev/null; printf 'k Forwarded RFC 7239:      '; docker exec qaf14-proxy sh -c 'for i in 1 2; do curl -s -o /dev/null -w "%{http_code} " -X POST -H "Content-Type: application/json" -H "Forwarded: for=198.51.100.99" -d "{}" http://qaf14-fwd:8080/api/assets; done; echo'
```

Se o `curlimages/curl` não baixar, use um contêiner `postgres:16-alpine` com `--entrypoint sleep` e o
`wget` do busybox (`wget -q -S -O /dev/null --header ... --post-data '{}'`, status na saída de erro).

Esperado (D-5: `ForwardLimit = 1`, "só esse último valor é usado"):

| Linha | Esperado |
|---|---|
| a | `400 400 400 429` (partição do proxy) |
| b | `400 400 400 429` nas duas (partições por IP encaminhado) |
| c | `400 400 400 429` (só o último valor conta: variar a esquerda não ajuda) |
| d | quatro `400` (cada valor da direita é um cliente; é o proxy confiável que responde por ele) |
| e | `400 400 400 429` (as duas linhas viram uma lista; o último é `198.51.100.5`) |
| f | registrar; o seguro é cair na partição do proxy, já esgotada na linha a (`429 429`) |
| g | `400 400` e depois `400 429` (a porta não muda o cliente) |
| h | `2001:db8::1` e `2001:DB8:0:0::1` na mesma partição (a última dá 429); `2001:db8::2` numa nova |
| i | registrar se `::ffff:198.51.100.9` cai na partição de `198.51.100.9` (429) ou numa nova (400) |
| j | `400 400 400 429 429 429` (o host não é confiável: o cabeçalho é ignorado) |
| k | `429 429` (só `X-Forwarded-For` é lido; cai na partição do proxy) |

- BUG (alta): a linha c ou e com quatro `400` (o cliente forja o IP com valores à esquerda, que o ALB
  preserva); a linha j com mais de 3 não-429.
- BUG (média): lixo da linha f criando partição nova (cada valor inválido vira um "cliente"), ou 500.
- RISCO (baixa): linha h com `2001:db8::2` em partição nova (um cliente IPv6 troca de endereço dentro
  do próprio /64 e multiplica o limite; só vale com ALB em pilha dupla); linha i em partição nova.

#### QA14-L09 — IPv6 direto na porta [P3, 5 min, opcional]

```bash
docker run -d --name qaf14-v6 --network qaf14-net -p '[::1]:28147:8080' -e ASPNETCORE_ENVIRONMENT=Development \
  -e IndexRatesImport__Enabled=false -e ConnectionStrings__DefaultConnection="$CS" qaf14-fase:latest || echo "publicação em [::1] recusada"
curl -s --max-time 30 --retry 10 --retry-connrefused -o /dev/null -w '%{http_code}\n' 'http://[::1]:28147/health' || echo "IPv6 direto indisponível"
```

Se o Docker Desktop não publicar em `[::1]`, marque `NÃO EXECUTADO`. Se publicar, repita a L01 por
`http://[::1]:28147` e confira 30 não-429. Remova o `qaf14-v6` no fim.

### Bloco K — Configuração

Cada linha sobe um contêiner efêmero `qaf14-cfg` na porta 28144, espera até 40 s, e mostra o estado,
o exit code, o stdout e o stderr separados:

```bash
cfg() { docker rm -f qaf14-cfg >/dev/null 2>&1
  docker run -d --name qaf14-cfg --network qaf14-net -p 127.0.0.1:28144:8080 -e ASPNETCORE_ENVIRONMENT=Development \
    -e IndexRatesImport__Enabled=false -e ConnectionStrings__DefaultConnection="$CS" "$@" qaf14-fase:latest >/dev/null
  for i in $(seq 40); do [ "$(docker inspect -f '{{.State.Status}}' qaf14-cfg)" = exited ] && break; curl -sf $BC/health >/dev/null && break; sleep 1; done
  docker inspect -f 'estado={{.State.Status}} exit={{.State.ExitCode}}' qaf14-cfg
  echo "  stderr: $(docker logs qaf14-cfg 2>&1 >/dev/null | grep -v '^\s*$' | head -3 | tr '\n' ' ' | cut -c1-300)"
  docker logs qaf14-cfg 2>&1 | grep -qiE 'unhandled exception|   at ' && echo "  STACK TRACE no log"; }
```

#### QA14-K01 — `RateLimiting__WritesPerMinute` [P1, 25 min]

```bash
for v in 5 ' 5' '5 ' ' 5 ' +5 05 5.0 5,0 1e3 1_000 1,000 1.000 0x10 0 -0 -1 abc '' 2147483647 2147483648 99999999999 '٥' '５'; do
  printf '[%s] ' "$v"; cfg -e "RateLimiting__WritesPerMinute=$v"
  if curl -sf $BC/health >/dev/null; then node "$QAW/js/limite.mjs" $BC 7 POST /api/assets '{}' | head -2 | tr '\n' ' '; echo; fi
done 2>&1 | tee "$QA/out/k01.txt"
printf '[minúsculas] '; cfg -e 'ratelimiting__writesperminute=5'; node "$QAW/js/limite.mjs" $BC 7 POST /api/assets '{}' | head -1
printf '[dois-pontos] '; cfg -e 'RateLimiting:WritesPerMinute=5'; curl -sf $BC/health >/dev/null && node "$QAW/js/limite.mjs" $BC 7 POST /api/assets '{}' | head -1
printf '[linha de comando] '; docker rm -f qaf14-cfg >/dev/null 2>&1; docker run -d --name qaf14-cfg --network qaf14-net -p 127.0.0.1:28144:8080 \
  -e ASPNETCORE_ENVIRONMENT=Development -e IndexRatesImport__Enabled=false -e ConnectionStrings__DefaultConnection="$CS" qaf14-fase:latest --RateLimiting:WritesPerMinute=0 >/dev/null
node -e "setTimeout(()=>{},10000)"; docker inspect -f 'estado={{.State.Status}} exit={{.State.ExitCode}}' qaf14-cfg
docker rm -f qaf14-cfg >/dev/null
```

Para os valores que sobem, o `limite.mjs` mostra o limite efetivo (posição da primeira 429 e o número
na mensagem). O `[linha de comando]` depende de o `ENTRYPOINT` da imagem repassar argumentos; se não
repassar, marque `NÃO EXECUTADO`.

Esperado (spec: "Valor configurado inválido (zero, negativo ou não inteiro) impede a API de subir,
com mensagem clara no stderr e exit code 1"):

| Valor | Esperado |
|---|---|
| `5`, `05`, `+5`, `' 5 '` (e as variantes com espaço) | sobe, 6ª escrita com 429, mensagem "Limite de 5 ..." (inteiro com sinal, zero à esquerda ou espaço: registrar o que a API fez; aceitar como 5 é defensável) |
| `0`, `-0`, `-1`, `abc`, `5.0`, `5,0`, `1e3`, `1_000`, `1,000`, `1.000`, `0x10`, `2147483648`, `99999999999`, `٥`, `５` | `estado=exited exit=1`, stderr com a chave e o valor, sem stack trace |
| `''` (presente e vazio) | registrar: exit 1 (presente e inválido) ou sobe com 30 (tratado como ausente); outro limite é bug |
| `2147483647` | sobe, escritas aceitas |
| minúsculas, dois-pontos | sobe com 5 (a configuração do .NET não diferencia maiúsculas) |

- BUG (média): valor inválido que sobe (com qualquer limite); exit code diferente de 1; stack trace no
  lugar da mensagem; stderr vazio com a mensagem no stdout; `1.000` ou `1,000` subindo com 1000 ou 1
  (dependência de cultura); minúsculas ignoradas em silêncio (sobe com 30).
- RISCO (baixa): `+5`, `05` ou `' 5 '` recusados (o operador escreveu um inteiro).

#### QA14-K02 — `ForwardedHeaders__KnownNetworks` [P1, 20 min]

```bash
for v in 10.0.0.0/8 10.0.0.5 10.0.0.0/33 10.0.0.1/8 ' 10.0.0.0/8' '10.0.0.0/8 ' abc '' ::1/128 2001:db8::/32 0.0.0.0/0 \
         '10.0.0.0/8,172.16.0.0/12' 10.0.0.0/-1 10.0.0.0/08 010.0.0.0/8 '10.0.0.0/ 8' '[::1]/128'; do
  printf '[%s] ' "$v"; cfg -e "ForwardedHeaders__KnownNetworks__0=$v"; done 2>&1 | tee "$QA/out/k02.txt"
printf '[__0 válido, __1 lixo] '; cfg -e ForwardedHeaders__KnownNetworks__0=10.0.0.0/8 -e ForwardedHeaders__KnownNetworks__1=lixo
printf '[escalar sem índice] ';   cfg -e ForwardedHeaders__KnownNetworks=10.0.0.0/8
printf '[as duas chaves inválidas] '; cfg -e ForwardedHeaders__KnownNetworks__0=abc -e RateLimiting__WritesPerMinute=0
docker rm -f qaf14-cfg >/dev/null
```

Para os valores que **sobem sem máscara ou com forma duvidosa** (`10.0.0.5`, `010.0.0.0/8`,
`10.0.0.1/8`, escalar), prove o efeito com o proxy da L08: suba a `qaf14-fwd` de novo com
`KnownNetworks__0=$PIP` (sem máscara) e, depois, com a forma escalar `ForwardedHeaders__KnownNetworks=$PIP/32`,
e rode as linhas a e b da L08. Se o `X-Forwarded-For` não for honrado, a configuração foi ignorada.

```bash
for e in "ForwardedHeaders__KnownNetworks__0=$PIP" "ForwardedHeaders__KnownNetworks=$PIP/32"; do
  docker rm -f qaf14-fwd >/dev/null; api qaf14-fwd 28146 qaf14-fase:latest "$CS" -e RateLimiting__WritesPerMinute=3 -e "$e"
  echo "$e | a: $(px '') | b: $(px 198.51.100.31)"; done
```

Esperado (README: "Um CIDR inválido em `ForwardedHeaders:KnownNetworks` impede a API de subir (exit
code 1)"): CIDR válido sobe; inválido (`/33`, `/-1`, `abc`, máscara com espaço, lista numa string só,
`[::1]/128`) não sobe, com exit 1 e mensagem citando a chave e o valor. Sem regra escrita (registrar e
classificar): IP sem máscara (aceito como /32, ou recusado), bits de host ligados (`10.0.0.1/8`),
espaço nas pontas, octal (`010`), vazio, forma escalar.

- BUG (média): valor inválido que sobe; exit diferente de 1; stack trace; `__1` inválido ignorado
  porque o `__0` era válido.
- RISCO (média): forma escalar (`ForwardedHeaders__KnownNetworks=...`) aceita e ignorada em silêncio:
  atrás do ALB, todos os clientes caem na partição do IP do ALB e dividem 30 escritas por minuto (o
  Terraform usa `__0`, então o risco é de quem configura à mão).
- RISCO (baixa): IP sem máscara recusado (o operador espera /32) ou aceito com outro significado;
  `0.0.0.0/0` aceito sem aviso (qualquer cliente forja o IP).

## O que pode rodar em paralelo

1. **Sequencial no início:** preparação (passos 0 a 5), QA14-00 e **QA14-T01** (antes de qualquer
   escrita no `qaf14`).
2. Depois, três frentes independentes, em terminais separados (refaça os passos 0, 3 e 4 só para as
   variáveis e funções, sem recriar nada):
   - **Frente 1** (`qaf14-fase` e `qaf14-main`, banco `qaf14`): T02, T03, R01 a R05, depois C01 a C10.
     A R05 antes da R03 (a R03 grava legados no `qaf14`).
   - **Frente 2** (`qaf14-x`, banco `qaf14x`): X01, X02, X03, X05 e X04 por último (a carga de 4.500
     aportes). Um cenário de cada vez, sempre entre dois `restaura`.
   - **Frente 3** (`qaf14-l30`, `qaf14-fwd`, `qaf14-cfg`): L01 a L08, depois K01 e K02 (a K02 reusa o
     proxy da L08). **A L05, a L06 e a L08 não rodam ao mesmo tempo que a C01 a C07 nem que a X04**: as
     três medem tempo ou simultaneidade e a carga das outras frentes distorce o resultado. Rode-as
     com as outras frentes paradas.
3. T04 por último (cruza o README com o resultado de todos os blocos).

Partes para dois agentes: **Parte A** = bloco 0, T, R, C (relatório `docs/QA-F14-parteA.md`);
**Parte B** = X, L, K (relatório `docs/QA-F14-parteB.md`). A Parte B só começa depois do T01.

## Fora deste roteiro

- Testes automatizados, cobertura, Stryker, build, `--locked-mode`, conteúdo da imagem, bundle de
  migrations e Terraform: feitos pela validação.
- `.claude/settings.local.json` no índice do git: pendente da ação do Matheus no commit (D-7).
- O ALB real, a CIDR da VPC na AWS e o IP que o ALB acrescenta: dependem da AWS (pendências da F11).
  A L08 simula o ALB com um contêiner.
- `docker compose up` do repositório: a porta 8080 está ocupada e o volume tem dados do Matheus; o
  Compose só é lido (`docker compose config`, T04).
- Autenticação, CORS, limite de leitura, paginação e IPCA+ com taxa real zero ou negativa: fora da
  F14 (spec, "Fora de escopo").
- O efeito do limite padrão nos testes ponta a ponta do front: o `e2e/compose.yml` do
  `renda-fixa-web` é só lido (pendência O-4); nada do front é executado.
- As pendências herdadas da F12 e da F13 (formatos de data, escala da taxa no `PUT`, zero em duas
  formas, peso do consolidado): não são retestadas; o desempenho só aparece na X04 como medida.
- Recalcular valores em dinheiro: a F14 não mudou cálculo nenhum, e o T01 compara com a `main`.

## Limpeza ao fim

```bash
docker rm -f qaf14-fase qaf14-l30 qaf14-main qaf14-x qaf14-fwd qaf14-cfg qaf14-proxy qaf14-v6 qaf14-main-x qaf14-db 2>/dev/null
docker network rm qaf14-net
docker rmi qaf14-fase:latest qaf14-main:latest          # só as etiquetas deste QA
sqc "$FOTO" | diff - "$QA/compose-foto-antes.txt" && echo "Compose intacto"                    # antes de parar
grep -q 'fixedincome-db running' "$QA/compose-antes.txt" || docker stop fixedincome-db     # devolve o estado encontrado
docker inspect -f '{{.Name}} {{.State.Status}}' fixedincome-db fixedincome-api 2>&1 | diff - "$QA/compose-antes.txt" && echo "estado do Compose igual"
docker volume ls -q | sort | diff - "$QA/antes-volumes.txt" && echo "volumes iguais"
cd "$REPO" && git status --short | diff - "$QA/git-status-antes.txt"      # só docs/QA-F14.md (ou as partes) a mais
```

O relatório lista, em "Dados criados durante o QA", os ids de `$QA/out/ids.txt`, e
diz que todos sumiram com o `qaf14-db`, e que o banco do Compose não recebeu escrita (foto antes e
depois iguais).

## Decisões antes de executar

1. **Cópia da carteira do Compose para a pilha isolada.** O passo 2 faz `pg_dump` (só leitura) do
   esquema, do mercado **e dos títulos e aportes** do `fixedincome-db` para o banco `qaf14`, apagado
   no fim com o contêiner. É o que dá ao T01 uma comparação com a `main` sobre a carteira real e ao
   R05 os títulos legados que já existem. Autoriza? Sem isso, o `qaf14` fica só com o mercado.
2. **Contêiner do banco do Compose parado.** Se o `fixedincome-db` estiver parado, o passo 2 o inicia
   com `docker start` (sem `docker compose`, sem recriar nada) só para o `pg_dump` e o para no fim.
   Autoriza? Sem isso, o esquema vem de `dotnet ef migrations script --idempotent` e o mercado de uma
   API com a importação ligada (precisa de internet), e o T01 e o R05 ficam `NÃO EXECUTADO`.
3. **Imagens e pilha.** A imagem da fase sai de `docker build .` na árvore de trabalho e a da `main` de
   `git archive origin/main` no scratchpad; sete contêineres `qaf14-*` em 127.0.0.1:28141 a 28147,
   mais a imagem `curlimages/curl` baixada do Docker Hub para o proxy da L08. Autoriza o download?
4. **Classificação de casos sem regra explícita**, para o QA não decidir sozinho:
   - `100.0000000` (valor no teto, escala 7) recusado por casas decimais: `RISCO (baixa)` se a `main`
     faz o mesmo com `10.0000000`;
   - literal com mais dígitos que o `decimal` (`100.00000000000000000000000001`) arredondado para o
     teto e aceito: `RISCO (baixa)`;
   - `Retry-After` constante de 60 com a janela já pela metade: `RISCO (baixa)`;
   - `+5`, `05` e `' 5 '` aceitos como 5: `OK`; recusados: `RISCO (baixa)`;
   - `RateLimiting__WritesPerMinute` vazio subindo com 30: `OK`;
   - 400, 404, 405 e 415 contando no limite: `OK` (a spec limita por método);
   - métodos que a spec não lista (`PROPFIND`, `PURGE`) fora do limite: `OK`;
   - IPv6 particionado por endereço, e IPv4 mapeado em IPv6 em partição própria: `RISCO (baixa)`;
   - um título legado estourado levando o resumo inteiro a 400: `RISCO (média)`;
   - mais da metade de uma rajada de aportes simultâneos com 409: `RISCO (baixa)`;
   - IP sem máscara em `KnownNetworks` aceito como /32: `OK`; forma escalar ignorada em silêncio:
     `RISCO (média)`.
5. **500 só com cotação manipulada** (X02, X03): a severidade proposta em "Cenários" (alta nas três
   rotas de projeção e no acumulado de CDI, média no acumulado de IPCA). De acordo?
6. **Data da execução.** Nada depende de janela de horário. A L06 e a X04 levam alguns minutos cada e
   pedem a máquina sem outra carga. Há preferência de dia?
