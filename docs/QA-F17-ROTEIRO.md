# Roteiro de QA — F17: Correções da auditoria de segurança

Roteiro exploratório para o agente `qa-exploratorio`, em duas partes independentes que podem rodar em
paralelo: a Parte A escreve em `docs/QA-F17-parteA.md` e a Parte B em `docs/QA-F17-parteB.md`. O
coordenador consolida em `docs/QA-F17.md`. **Status: executado em 23/12/2026** (`docs/QA-F17.md`). O Matheus autorizou em
23/12/2026 seguir com o que o QA recomendar: não há pergunta em aberto, e as escolhas estão em "Decisões
tomadas", no fim. Cada parte foi pensada para cerca de 20 minutos.

A F17 põe limites (leituras, depósitos, tamanho do corpo, nomes de host), para de calcular pedido
abandonado e faz a importação preencher lacunas e recusar cotação implausível. Nenhum valor calculado muda.
O "usuário" tem três caras: a pessoa no painel que esbarra num limite sem saber que ele existe, quem sobe a
API seguindo o `EXECUCAO.md`, e quem abre o painel depois de um dia ruim do Banco Central.

A pergunta que guia cada cenário: **em que caso um limite deixa a pessoa sem saída, não se desfaz sozinho ou
recusa um uso normal? E em que caso a importação altera o que já estava gravado, trava numa lacuna ou muda
uma projeção que já estava certa?**

## O que a validação já provou (não se repete aqui)

A `docs/VALIDACAO-F17.md` (23/12/2026) provou, e este roteiro não refaz como caso próprio:

- 1815 testes, cobertura, Stryker com 96,28%, `terraform test`, migration bundle e `swagger.json` só aditivo;
- 9836 leituras iguais na fase e na `main`, e a projeção em CDI até 2050 14,7 vezes mais rápida;
- limites padrão: 1200 leituras aceitas e a seguinte com 429; 136 ao mesmo tempo sem 429 e o excesso
  recusado; `/health` livre; escrita atendida com as leituras esgotadas;
- teto de depósitos em sequência, com carteira abaixo, no teto e acima dele;
- corpo de 16.384 e 16.385 bytes, com `Content-Length` e num pedaço só;
- os quatro nomes de host, lista vazia, `;` e `*`;
- um resumo cancelado, com log limpo e status 499;
- lacuna de 3 dias, de 1 dia, de 1 mês e seis lacunas num pedido só; resposta muito acima de 1 MB;
- `npm run e2e:api` e `npm run smoke` do front, numa cópia, com a imagem da fase.

## O que a validação não cobriu (foco deste roteiro)

- **O tempo passando**: a virada da janela de um minuto, quem insiste durante o bloqueio e quem obedece ao
  `Retry-After`.
- **Leituras lentas de verdade** ocupando as 8 vagas, e a fila com gente entrando e desistindo.
- **Desistência em massa**: o serviço volta ao normal? Sobra vaga presa ou consulta ativa no banco?
- **O painel** perto do teto e do limite, com o app que está em uso hoje.
- **O teto sob disputa** e mudando de valor entre reinícios.
- **Corpo e host fora do comum**, e o `EXECUCAO.md` seguido ao pé da letra.
- **Configuração** com espaço, número enorme, lista digitada errado e várias chaves erradas juntas.
- **Importação**: fonte que devolve parte, 404, valor implausível na lacuna antiga, primeiro dia da série,
  20/11, feriado que falta, queda no meio, duas APIs no mesmo banco, bordas da faixa.
- **Antes, durante e depois da lacuna**, em projeções, acumulado e mensal.
- **Coerência interna** entre resumo, projeção por título e por depósito, também sob carga.

## Já conhecido, não é bug

- Riscos aceitos no `ROADMAP.md` (F17): um depósito sem cotação leva o resumo inteiro a 400 (B1); depósitos no
  valor máximo podem dar 400 em datas distantes (B2); limite por IPv6 completo (B3); balanceador sem limite
  próprio (B5).
- Atrás do Nginx do front, todos os navegadores dividem o mesmo limite.
- Depósitos ao mesmo tempo podem passar do teto "em algumas unidades" (RN-22).
- `Host` recusado responde 400 sem corpo (exceção registrada na RN-21).
- Uma cotação errada, mas dentro da faixa plausível, é aceita.
- A importação roda ao subir e a cada 6 horas. Aqui, cada "execução" é uma subida da API.
- Pendências herdadas das fases anteriores no ROADMAP e em `docs/QA-F16.md`.
- O front não lê `Retry-After` e tem texto próprio para o 429 de escrita (UI-11 da especificação dele).
- Os textos das mensagens e os números dos limites foram aprovados pelo Matheus. "Eu escolheria outro" não é
  bug. Mensagem que leva a pessoa a uma ação que não funciona é achado.

## Regras herdadas do agente, adaptadas à fase

- **Caixa-preta primeiro.** `src/` só é aberto para explicar um achado já reproduzido.
- **Tudo reproduzível.** Método, URL, cabeçalhos e corpo exatos, resposta obtida, resposta esperada e a
  fonte. Achado com dado manipulado traz o SQL; achado da importação traz a regra dada ao SGS falso.
- **Nada é corrigido.** O único arquivo criado no repositório é o relatório da parte. Scripts e saídas ficam
  numa pasta temporária fora dele. Nada de `git add`, `commit`, `checkout`, `stash` ou `worktree`.
- **500 é sempre achado**, mesmo quando a `main` também dá. Nesse caso leva a marca "anterior à fase".
- **Não invente resultado.** O que não rodou é `NÃO EXECUTADO`, com o motivo. O que rodou sem produzir a
  situação (nenhuma recusa na disputa, conexão derrubada antes da resposta) é `NÃO CONCLUSIVO`, nunca `OK`.
- **Desconfie do script.** `DIFERENTE` na saída é uma pista: refaça o caso à mão antes de chamar de bug. Os
  scripts passaram só por `node --check`; se um deles estiver errado, corrija a cópia da pasta temporária e
  registre a mudança no relatório.
- **Leitura leiga.** Em cada mensagem que aparecer: o que aconteceu, o que eu faço agora, e deu certo quando
  fiz? Um "não" vira achado.
- **O repositório é público.** Nos relatórios, nada de caminho do computador, nome de usuário ou dado
  pessoal, e nenhum passo a passo para derrubar a API: descreva o comportamento e o limite.

## Ambiente

### O que não pode ser tocado

- Os contêineres `fixedincome-api`, `fixedincome-db`, `rende-*` e `f17cmp-*`, com seus volumes e redes, e as
  portas 8080, 5432 e 8090. Este roteiro não lê, não reinicia, não entra neles e não os chama.
- **`docker compose` é proibido**, aqui e no front. Também são proibidos `docker system prune`,
  `volume prune`, `image prune` e qualquer `rm` fora dos nomes `f17qa-` da própria parte.
- **O Banco Central.** Toda API sobe com a importação desligada ou com `Sgs__BaseUrl` no SGS falso, e sempre
  com `--add-host api.bcb.gov.br:127.0.0.1`, para um engano não sair da máquina.
- `../renda-fixa-web` é só leitura: sem `npm`, sem `ng`, sem `playwright test`. O A04 usa a imagem do front já
  baixada e a biblioteca do Playwright já instalada.
- Nada de `dotnet run` nem `dotnet build` no repositório: o `dotnet run` apontaria para o banco do Compose.

### Partes e isolamento

Tudo publicado só em `127.0.0.1`. Suba cada contêiner quando o cenário pedir e remova-o em seguida: a máquina
virtual do Docker tem menos de 4 GB para as duas partes.

| Contêiner | Porta | O que é | Usado em |
|---|---|---|---|
| `f17qa-a-db` | nenhuma | `postgres:16-alpine`; bancos `f17base` (modelo), `f17qa`, `f17pesado`, `f17teto` | tudo |
| `f17qa-a-fase` | 28401 | fase, limites por minuto altos | A02, A06 |
| `f17qa-a-main` | 28402 | `main`, mesmo banco | A06 e comparações |
| `f17qa-a-l20` | 28403 | fase, 20 leituras por minuto | A01 |
| `f17qa-a-lento` | 28404 | fase com 0,25 vCPU, banco `f17pesado` | A03 |
| `f17qa-a-teto` | 28405 | fase, teto variável, banco `f17teto` | A05 |
| `f17qa-a-proxy` | 28406 | fase com a rede do QA em `KnownNetworks` | A02 |
| `f17qa-a-painel` | 28407 | fase, apelido `api` na rede, 60 leituras por minuto | A04 |
| `f17qa-a-web`, `f17qa-a-web2` | 28409, 28410 | imagem do front | A04 |
| `f17qa-b-db` | 28439 | `postgres:16-alpine`; `f17base`, `f17qa`, `f17lac` e um banco por caso de importação | tudo |
| `f17qa-b-fase`, `f17qa-b-main` | 28421, 28422 | fase e `main`, importação desligada | B01, B02 |
| `f17qa-b-cfg0` a `cfg3` | 28431 a 28434 | efêmeros | B03 |
| `f17qa-b-doc` | 28427 | comandos do `EXECUCAO.md` | B04 |
| `f17qa-b-sgs` | 28429 | SGS falso (`node:26.13.1-trixie-slim`) | B05, B06 |
| `f17qa-b-imp`, `f17qa-b-imp2` | 28423, 28425 | **importação ligada, só no SGS falso** | B05 |
| `f17qa-b-lac`, `f17qa-b-mlac` | 28426, 28424 | fase (importação ligada, SGS falso) e `main` no banco `f17lac` | B06 |

- **Imagens:** `fixedincome-f17:fase` e `fixedincome-f17:main`, já montadas e conferidas pela validação. Não
  monte outras. Anote o id das duas no relatório.
- **Esquema do banco:** a F17 não tem migration. Use o migration bundle da última release, na imagem
  `ghcr.io/matheuscardosolazzarini/renda-fixa-api:d29710ba5109ecf4ce47625f04b774f020515a29-migrator`, já baixada:
  o código de `src/` daquele commit é igual ao da `main` de hoje. Se faltar, peça ao coordenador o SQL de
  `dotnet ef migrations script`, que está pronto fora do repositório, e aplique com `psql`.
- Se uma porta estiver ocupada, some 50 às da parte, ajuste a cópia dos scripts e registre.

### Preparação (Git Bash, igual nas duas partes, trocando `PARTE`)

`MSYS_NO_PATHCONV=1` é obrigatório. Com ele, `node` e `docker -v` só entendem caminho `C:/...` (`$QAW`). Não há
`python`. O estado do shell não passa de um comando para outro: grave o bloco abaixo em `$QA/funcs.sh`,
preenchendo os dois primeiros caminhos, e comece cada comando com `source`.

```bash
export MSYS_NO_PATHCONV=1 PARTE=a                      # b na Parte B
REPO="<raiz deste repositório, em /c/...>"; QA="<pasta temporária fora do repositório, em /c/...>/f17qa-$PARTE"
mkdir -p "$QA"/{js,out}; export QA QAW="$(cygpath -m "$QA")" WEBW="$(cygpath -m "$REPO/../renda-fixa-web")"
case $PARTE in a) PF=28401; PM=28402;; b) PF=28421; PM=28422;; esac
export X=f17qa-$PARTE; export NET=$X-net DB=$X-db FASE=fixedincome-f17:fase MAIN=fixedincome-f17:main PG=F17QaSenha123
export B=http://127.0.0.1:$PF BM=http://127.0.0.1:$PM
MIGR=ghcr.io/matheuscardosolazzarini/renda-fixa-api:d29710ba5109ecf4ce47625f04b774f020515a29-migrator
NODE=node:26.13.1-trixie-slim WEB=ghcr.io/matheuscardosolazzarini/renda-fixa-web:latest
cs() { echo "Host=$DB;Port=5432;Database=$1;Username=f17qa;Password=$PG"; }; export CS="$(cs f17qa)"
sq() { docker exec $DB psql -U f17qa -d "${2:-f17qa}" -v ON_ERROR_STOP=1 -tAc "$1"; }
banco() { docker exec $DB createdb -U f17qa -T f17base "$1"; }                     # cópia do modelo
# api <nome curto> <porta> <imagem> <banco> [opções do docker run]: troca o contêiner se ele já existir
api() { local n=$X-$1 p=$2 i=$3 b=$4; shift 4; docker rm -f $n >/dev/null 2>&1
  docker run -d --name $n --network $NET --add-host api.bcb.gov.br:127.0.0.1 --memory 512m -p 127.0.0.1:$p:8080 \
    -e ConnectionStrings__DefaultConnection="$(cs $b)" "$@" $i >/dev/null
  for _ in $(seq 60); do curl -s -o /dev/null http://127.0.0.1:$p/health && { echo "$n de pé em $p"; return; }; sleep 1; done
  echo "$n NÃO SUBIU"; docker logs --tail 20 $n; }
SEM="-e IndexRatesImport__Enabled=false -e Sgs__BaseUrl=http://127.0.0.1:9/ -e RateLimiting__WritesPerMinute=100000"
ALTO="-e RateLimiting__ReadsPerMinute=1000000"
antdu() { local d=$(date -d "$1 -1 day" +%F); while [ "$(date -d $d +%u)" -ge 6 ] || grep -qx $d "$QA/out/feriados.txt"; do d=$(date -d "$d -1 day" +%F); done; echo $d; }
[ -f "$QA/out/feriados.txt" ] && { export T=$(date -u -d '-3 hours' +%F); export L=$(antdu $T); }
```

Depois, uma vez por parte:

```bash
cd "$REPO" && git rev-parse HEAD && git status --short | grep -v 'docs/QA-F17' > "$QA/out/git-antes.txt"
docker ps -a --format '{{.Names}} {{.Image}} {{.Ports}}' | grep -v '^f17qa-' | sort > "$QA/out/ps-antes.txt"
docker volume ls -q | sort > "$QA/out/volumes-antes.txt"
netstat -ano | grep -E ':284[0-3][0-9] ' | grep -i listen                               # nada da sua parte
docker image inspect $FASE $MAIN --format '{{.RepoTags}} {{.Id}}'; docker image inspect $MIGR $NODE $WEB --format '{{.Id}}'
docker network create $NET
docker run -d --name $DB --network $NET $([ $PARTE = b ] && echo "-p 127.0.0.1:28439:5432") -e POSTGRES_USER=f17qa -e POSTGRES_PASSWORD=$PG -e POSTGRES_DB=f17base postgres:16-alpine
until docker exec $DB pg_isready -h 127.0.0.1 -U f17qa >/dev/null 2>&1; do sleep 1; done
docker run --rm --network $NET -e ConnectionStrings__DefaultConnection="$(cs f17base)" $MIGR
sq "select date from holiday order by 1" f17base > "$QA/out/feriados.txt"; source "$QA/funcs.sh"; echo "T=$T L=$L"
sq "insert into index_rate (id, index_type, reference_date, value)
  select gen_random_uuid(), 'Cdi', d::date, round((0.03 + extract(month from d)::int / 1000.0)::numeric, 6)
    from generate_series('2020-01-02'::date, '$L'::date, '1 day') d where extract(isodow from d) < 6 and d::date not in (select date from holiday)
  union all select gen_random_uuid(), 'Ipca', d::date, round((0.05 + ((extract(month from d)::int - 1) % 5) / 10.0)::numeric, 2)
    from generate_series('2020-01-01'::date, date_trunc('month', '$L'::date) - interval '1 month', '1 month') d;
  create table qa_rate as table index_rate" f17base
sq "select index_type, count(*), min(reference_date), max(reference_date) from index_rate group by 1" f17base   # Cdi até L, Ipca até o mês anterior ao de L
node -e "const f=require('fs');for(const [,c] of f.readFileSync(process.argv[1],'utf8').replace(/\r/g,'').matchAll(/\`\`\`js\n([\s\S]*?)\n\`\`\`/g)){const n=/^\/\/ ([\w-]+\.mjs)/.exec(c)[1];f.writeFileSync(process.argv[2]+'/'+n,c);console.log(n)}" "$(cygpath -m "$REPO")/docs/QA-F17-ROTEIRO.md" "$QAW/js"
banco f17qa; api fase $PF $FASE f17qa $SEM $ALTO; api main $PM $MAIN f17qa $SEM
```

`T` é hoje em Brasília e `L` a última cotação de CDI, o dia útil anterior a `T`. Em 23/12/2026, `L` é
2026-12-22 e o IPCA vai até 11/2026. O roteiro supõe a execução ainda em dezembro de 2026: em janeiro, confira
as datas de setembro a dezembro do B05 e do B06. As séries são inventadas (CDI de 0,031 a 0,042% ao dia,
conforme o mês), e o SGS falso devolve os mesmos números.

### Como separar bug da fase de bug anterior

| Situação | Como comparar | Leitura |
|---|---|---|
| Valor, corpo ou status de uma leitura | mesma URL em `$BM`, que lê o mesmo banco | diferença é da fase; igual e errado é anterior |
| Corpo grande, host e métodos | os scripts do B01 e do B02 mostram a `main` ao lado | só o limite novo (16 KB, `Host`, 429 de leitura) pode mudar o status; o resto deve ser igual |
| Limite de leituras, teto e cancelamento | a `main` não tem | todo defeito é da fase. O 429 de escrita é da F14: repita na `main` |
| Configuração | mesma variável na `main`, trocando `FASE=$MAIN` no `conf17.mjs` | `RateLimiting__WritesPerMinute` já existia (F14); as outras são novas |
| Importação | `api` com `$MAIN`, importação ligada e o mesmo SGS falso | a `main` nunca preenche lacuna e grava valor implausível. Defeito na busca nova que aparece nas duas é anterior |
| Painel | `f17qa-a-painel` trocado por `$MAIN` | texto do front que já saía assim é do repositório dele |

No relatório, todo achado diz **"da fase"**, **"anterior à fase"** ou **"do front"**, com a prova.

## Cenários

Cada cenário traz prioridade (P1 a P3), tempo e a fonte da expectativa. "Bom senso" quer dizer que nenhuma
regra escrita cobre o caso. Estados: `OK`, `BUG`, `RISCO`, `NÃO CONCLUSIVO` e `NÃO EXECUTADO`.

| Severidade | O que entra |
|---|---|
| **alta** | 500; valor diferente da `main`; totais que não fecham; cotação já gravada alterada, perdida ou repetida; limite que não se desfaz sozinho; vaga de leitura presa; valor implausível gravado |
| **média** | 429 num uso normal; mensagem que leva a pessoa a uma ação que não funciona; recusa fora do envelope (menos a do `Host`); lacuna que a fonte já corrigiu e não é preenchida; valor inválido de configuração que sobe; cancelamento registrado como erro |
| **baixa** | texto, documentação ou log que confunde quem opera; diferença entre o `EXECUCAO.md` e a API sem efeito para a pessoa |

### Parte A — Quem usa: limites, teto, painel e coerência (`f17qa-a`)

#### QA17-A00 — Linha de base [P1, 3 min]

**Fazer.** A preparação e, na fase e na `main`, `GET /api/assets` e `GET /api/portfolio/summary`.
**Esperado.** 200 nas duas, com carteira vazia. *Fonte: API.md, "Resumo da carteira".*

#### QA17-A01 — A janela de um minuto [P1, 3 min]

**Fazer.** Comece por ele: passa quase todo o tempo esperando e pode ficar em segundo plano com o A06.

```bash
source "$QA/funcs.sh"; api l20 28403 $FASE f17qa $SEM -e RateLimiting__ReadsPerMinute=20
B=http://127.0.0.1:28403 node "$QAW/js/janela17.mjs" | tee "$QA/out/a01.txt"
```

**Esperado.**

- A leitura 21 é a primeira recusada, com "Foram muitas consultas em pouco tempo. Espere um minuto e tente de
  novo.", `fields: []` e `Retry-After`. *Fonte: API.md, "Erros"; EXECUCAO.md, "Limite de leituras".*
- Com o limite esgotado, `HEAD`, `OPTIONS`, método desconhecido e rota inexistente também dão 429, porque
  "leitura" é todo pedido que não é de escrita; `HEAD` sai sem corpo. `/health`, com `GET`, `HEAD`, maiúsculas
  ou barra no fim, continua 200. A escrita continua 400 de validação. *Fonte: EXECUCAO.md, "Limite de
  leituras"; SPEC-F17, D-7.*
- Insistir durante o bloqueio não aumenta a espera: volta em até 60 s da primeira leitura, com folga de 3 s do
  próprio teste. A janela nova aceita 20 de novo. *Fonte: ESPECIFICACAO.md, "Limite de leituras" (janela fixa).*
- Quem obedece ao `Retry-After` e depois faz 20 leituras recebe vinte 200. "Espere um minuto" nunca é pouco. Se
  o `Retry-After` pedir mais que 60 ou se a espera não bastar, é `BUG (média)`. *Fonte: RN-21; decisão 1.*

Rajada em volta da virada pode somar quase duas janelas: é a natureza da janela fixa, e não achado.

#### QA17-A02 — Leituras lentas, fila cheia e quem desiste nela [P1, 3 min]

**Fazer.** O script trava uma tabela do banco do QA para fazer leituras lentas de verdade.

```bash
source "$QA/funcs.sh"; SUB=$(docker network inspect $NET -f '{{(index .IPAM.Config 0).Subnet}}')
api proxy 28406 $FASE f17qa $SEM $ALTO -e ForwardedHeaders__KnownNetworks__0=$SUB
BX=http://127.0.0.1:28406 node "$QAW/js/fila17.mjs" | tee "$QA/out/a02.txt"; docker rm -f $X-proxy
```

**Esperado, por passo do script.**

1. Com 8 lentas, a rápida espera e depois dá 200, sem 429. `/health` e a escrita respondem na hora. *Fonte:
   EXECUCAO.md, "As que passam do 8 esperam".*
2. A 137ª recebe 429 na hora, no envelope, **sem** `Retry-After`: a API.md diz que ele só vem do limite por
   minuto. Assim que as lentas terminam, uma leitura nova dá 200: a espera de um minuto pedida pela mensagem é
   maior que a necessária, nunca menor. Registre como observação. *Fonte: API.md, "Erros"; decisão 1.*
3. Quem desiste na fila libera o lugar: as 100 novas esperam, sem 429, e a seguinte é recusada. *Fonte:
   SPEC-F17, D-7.*
4. Resumo abandonado libera a vaga com a tabela ainda travada. Na leitura de cotações, a vaga pode ficar ocupada
   até a consulta terminar: o cancelamento foi especificado só para as três projeções. *Fonte: SPEC-F17, D-10;
   decisão 2.*
5. 136 ao mesmo tempo dão 200: nenhuma vaga ficou presa. Um 429 aqui é `BUG (alta)`.
6. Atrás de um proxy conhecido, um cliente com 8 lentas não atrasa outro. *Fonte: EXECUCAO.md, "Limite de
   leituras" e "Limite de escritas".*

Depois, `docker logs $X-fase 2>&1 | grep -cE '^(fail|crit):'` dá 0: desistência na fila não é erro.

#### QA17-A03 — Desistência em massa e a volta ao normal [P1, 3 min]

**Fazer.**

```bash
source "$QA/funcs.sh"; banco f17pesado; api lento 28404 $FASE f17pesado $SEM $ALTO --cpus 0.25
B=http://127.0.0.1:28404 node "$QAW/js/desiste17.mjs" | tee "$QA/out/a03.txt"
docker logs $X-lento > "$QA/out/log-a03.txt" 2>&1; grep -cE '^(fail|crit):' "$QA/out/log-a03.txt"; grep -c 'Pedido cancelado pelo cliente' "$QA/out/log-a03.txt"
docker stats --no-stream $X-lento; docker inspect -f '{{.RestartCount}} {{.State.OOMKilled}}' $X-lento
```

**Esperado.**

- Depois de cada desistência de 30 clientes, a lista responde em poucos segundos e o resumo leva até o dobro do
  tempo dele sozinho, nas três rodadas, sem piorar. *Fonte: ROADMAP, critério do cancelamento; bom senso para
  o tempo.*
- Dez vezes F5 em sequência não deixam a página final em erro.
- `fail:` e `crit:` em 0; os cancelamentos aparecem em `Information`. Nenhuma consulta ativa no banco, CPU de
  volta a perto de zero, sem reinício. *Fonte: SPEC-F17, D-10.*
- O depósito abandonado no meio é gravado uma vez: escrita não é cancelada. *Fonte: SPEC-F17, D-10,
  "Escritas não recebem o token".*

Rode só na fase: a `main` não tem cancelamento.

#### QA17-A04 — A pessoa no painel [P1, 5 min]

Rode depois do A06, que cria a carteira. O apelido `api` é o nome que o Nginx do front chama.

```bash
source "$QA/funcs.sh"; export F=http://127.0.0.1:28409; ID=$(sq "select id from fixed_income_asset where name = 'QA-F17 Cdb Cdi'")
api painel 28407 $FASE f17qa $SEM -e RateLimiting__ReadsPerMinute=60 -e Portfolio__MaxPositions=10 --network-alias api
docker run -d --name $X-web --network $NET -p 127.0.0.1:28409:8080 $WEB; sleep 3
node "$QAW/js/painel17.mjs" teto $ID | tee "$QA/out/a04-teto.txt"
node "$QAW/js/painel17.mjs" limite $ID | tee "$QA/out/a04-limite.txt"
docker run -d --name $X-web2 --network $NET -e RENDE_API_URL=http://$X-fase:8080 -p 127.0.0.1:28410:8080 $WEB; sleep 3
F=http://127.0.0.1:28410 node "$QAW/js/painel17.mjs" abre /inicio; docker logs $X-fase 2>&1 | grep -i host | tail -3
```

Abra as imagens `out/painel-*.png` e faça a leitura leiga de cada tela.

| Passo | Esperado | Fonte |
|---|---|---|
| Registrar depósito com a carteira cheia | "Sua carteira chegou ao limite de 10 depósitos e não aceita novos.", o que foi digitado continua na tela | RN-22, API.md; UI-11 do front |
| Investimento novo com o primeiro depósito | o investimento é salvo e o depósito não. O front junta à mensagem "Registre o depósito de novo.", que não vai funcionar: achado **do front** (decisão 3). Confira que há como abrir e excluir o investimento que sobrou | RN-22, bom senso |
| Detalhe aberto várias vezes até o 429 | a mensagem da API aparece como veio, sem tela em branco nem carregamento eterno. Se só o gráfico falhar, os cartões continuam certos | RN-21, API.md |
| "Tentar de novo" na hora, e depois de um minuto | na hora, a mesma mensagem; depois, a página volta sem recarregar | RN-21 |
| Painel apontado para um nome que a API não aceita | nenhuma tela mostra dado errado; a pessoa vê um erro genérico e o log da API diz qual nome chegou | EXECUCAO.md, "Hosts permitidos" |

Se o Playwright não abrir, faça os mesmos pedidos por `pede` contra a porta 28409 e marque a parte visual como
`NÃO EXECUTADO`.

#### QA17-A05 — O teto disputado e mudando de valor [P1, 3 min]

**Fazer.**

```bash
source "$QA/funcs.sh"; banco f17teto; export B=http://127.0.0.1:28405; teto() { api teto 28405 $FASE f17teto $SEM $ALTO -e Portfolio__MaxPositions=$1; }
teto 5; node "$QAW/js/teto17.mjs" disputa 5 | tee "$QA/out/a05.txt"
N=$(sq "select count(*) from position" f17teto); for t in $((N + 1)) $((N + 1)) 1; do echo "== teto $t"; teto $t; node "$QAW/js/teto17.mjs" estado; done | tee -a "$QA/out/a05.txt"
```

**Esperado.**

- Dez depósitos ao mesmo tempo, faltando dois: 201 ou o 400 do teto. O banco pode passar do teto em algumas
  unidades, e o seguinte, sozinho, é sempre recusado. *Fonte: RN-22; decisão 4.*
- No mesmo investimento, repetir a cada 409 termina em 201 ou no 400 do teto, nunca num laço. *Fonte: RN-06 e
  RN-22.*
- Subir o teto volta a aceitar exatamente até ele: na primeira subida o depósito dá 201, na segunda, com o
  mesmo teto, 400. Baixar para 1 recusa, e a carteira continua legível, com nome editável e investimento sem
  depósito criado e excluído. *Fonte: RN-22, "O teto só vale para o registro"; EXECUCAO.md, "Configuração".*
- "Excluir com depósito" continua com a mensagem da RN-06, e não a do teto.
- Leia em voz alta a mensagem do teto 1: "limite de 1 depósitos" é `RISCO (baixa)` (decisão 5).

#### QA17-A06 — Resumo e projeções contam a mesma história [P1, 3 min]

**Fazer.** `node "$QAW/js/consist17.mjs" | tee "$QA/out/a06.txt"`. O script cria 12 investimentos (4 tipos, 3
indexadores) com 60 depósitos, confere 7 datas de 2024 a 2050 e repete sob carga, com metade dos clientes
desistindo.

**Esperado.** Zero diferença:

- totais do resumo e de `byAsset` iguais à soma dos itens, em centavos, e líquido = bruto − IR − IOF. *Fonte:
  RN-07, RN-11, RN-15 e RN-18.*
- cada item igual à projeção daquele depósito pedida sozinha, e a projeção por título igual aos itens dele.
  *Fonte: RN-14; API.md, "Resumo da carteira".*
- resumo igual ao da `main`, byte a byte. *Fonte: ROADMAP, "Nenhum valor calculado muda".* Diferença só na ordem
  de depósitos do mesmo dia não é achado (RN-14).
- com 96 resumos ao mesmo tempo, cada resposta é a da data pedida: nenhuma mistura entre pedidos.

#### QA17-A07 — Varredura da parte [P1, 1 min]

```bash
source "$QA/funcs.sh"; for c in $(docker ps -a --format '{{.Names}}' | grep "^$X-" | grep -vE -- '-(db|web2?)$'); do docker logs $c > "$QA/out/log-$c.txt" 2>&1; done
grep -cE '^(fail|crit):' "$QA"/out/log-*.txt; grep -lE "$PG|Password=" "$QA"/out/log-*.txt
node -e "const l=require('fs').readFileSync(process.argv[1],'utf8').trim().split('\n').map(JSON.parse);const m={};for(const x of l){if(x.p.length)console.log('!!',x.s,x.metodo,x.rota.slice(0,90),x.p.join(' | '));if(x.message)m[x.s+' '+x.message]=(m[x.s+' '+x.message]??0)+1}console.log(l.length,'pedidos',m)" "$QAW/out/registro.jsonl"
```

**Esperado.** Nenhum 5xx, nenhum `!!` sem explicação, senha em nenhum log. `fail:` só do EF Core antes de um 409 do
A05 (herdado da F14). *Fonte: RN-21; SPEC-F17, D-10.*

### Parte B — Quem sobe a API e a importação (`f17qa-b`)

#### QA17-B00 — Linha de base e SGS falso [P1, 3 min]

```bash
source "$QA/funcs.sh"; docker run -d --name $X-sgs --network $NET -p 127.0.0.1:28429:8080 -v "$QAW:/qa:ro" --user node $NODE node /qa/js/sgs17.mjs 8080 /qa/out/feriados.txt $L
sleep 1; curl -s "http://127.0.0.1:28429/dados/serie/bcdata.sgs.12/dados?formato=json&dataInicial=11/05/2026&dataFinal=13/05/2026"; docker logs $X-sgs
curl -s $B/health; curl -s $BM/health
```

**Esperado.** Três cotações de CDI de 0,035000 e `Healthy` nas duas APIs. Comece o B05 em segundo plano logo
depois: ele não usa nada do B01 ao B04.

#### QA17-B01 — Tamanho do corpo por método, rota e forma de envio [P1, 2 min]

**Fazer.** `node "$QAW/js/corpo17.mjs" | tee "$QA/out/b01.txt"`.

**Esperado.**

- `PUT` e depósito com 16.384 bytes são aceitos; com 16.385, 413 com "Os dados enviados são grandes demais." e
  `[]`. *Fonte: API.md, "Erros"; ESPECIFICACAO.md, "Limite do corpo".*
- `DELETE`, `GET`, rota inexistente, método trocado e `text/plain` com corpo grande: o status normal (404, 200,
  404, 405, 415) ou 413, sempre no envelope e sem prender a conexão. *Fonte: RN-21; decisão 6.*
- `Expect: 100-continue`: no limite, `100` e depois 200; acima, 413 sem pedir o corpo. *Fonte: bom senso
  (HTTP).*
- Tamanho declarado acima do limite dá 413 mesmo com corpo pequeno. Corpo que para de chegar dá 408; corpo
  menor que o declarado e conexão encerrada dão 400 ou nenhuma resposta; tamanho declarado a menos dá 400, sem
  gravar nada. *Fonte: RN-21 (corpo que não chega inteiro).*
- Em pedaços de 100 bytes é aceito. Em pedaços de 1 byte, 4.000 bytes úteis podem dar 413: a API.md diz que o
  corpo útil aceito é "um pouco menor que 16 KB", e aqui ele é muito menor (decisão 7).
- Na mesma conexão, o pedido seguinte é atendido ou a conexão é encerrada. Nunca trava nem mistura respostas.
- Nenhum 500. Diferença da `main` só nos casos de 413.

`ECONNRESET` antes da resposta é `NÃO CONCLUSIVO`: repita o caso com `curl` antes de concluir.

#### QA17-B02 — Nomes de host na prática [P1, 2 min]

**Fazer.** `node "$QAW/js/host17.mjs" | tee "$QA/out/b02.txt"` e `docker logs $X-fase 2>&1 | grep -i 'host' | sort | uniq -c | head -30`.

**Esperado.**

- `localhost`, `127.0.0.1`, `[::1]` e `api`, em maiúsculas ou com qualquer porta, dão 200. *Fonte: EXECUCAO.md,
  "Hosts permitidos": "A porta não entra na conta".*
- Outros nomes e IPs dão 400 **sem corpo**, também em `HEAD` e em HTTP/1.0, e o log diz qual nome chegou.
  *Fonte: API.md, "Erros"; RN-21.*
- `localhost.`, `localhost:` e a forma longa do IPv6: 200 ou 400 sem corpo, nunca 500 (decisão 8).
- HTTP/1.1 sem `Host` ou com dois: 400, igual à `main`. HTTP/1.0 sem `Host` e `Host` vazio: registre. O
  `EXECUCAO.md` não fala deles (decisão 8).

#### QA17-B03 — Configuração digitada por gente [P1, 2 min]

**Fazer.** `node "$QAW/js/conf17.mjs" | tee "$QA/out/b03.txt"`.

**Esperado.**

- `RateLimiting__ReadsPerMinute` e `Portfolio__MaxPositions` se comportam como `WritesPerMinute` (QA da F14,
  K01): espaço em volta, `+50` e `050` valem 50; vazio, zero, negativo, `1e3`, `1.200`, `1 200`, texto e número
  acima de 2.147.483.647 impedem a partida, com exit 1, a chave na mensagem e sem pilha. *Fonte: EXECUCAO.md,
  "Configuração".*
- Chaves combinadas: todas em 1 sobem juntas; várias inválidas dão exit 1 citando ao menos uma. *Idem.*
- Espaço em volta dos nomes de `AllowedHosts` e `;` sobrando não atrapalham. `*` e `0.0.0.0` liberam tudo. A
  variável substitui a lista inteira. *Fonte: EXECUCAO.md, "Hosts permitidos"; SPEC-F17, D-9.*
- Enganos prováveis (vírgula, espaço, porta ou `http://` no nome): a API sobe e recusa tudo por aquele nome, sem
  aviso na partida. Registre o que acontece e o que o log ajuda a descobrir (decisão 9).

#### QA17-B04 — `EXECUCAO.md` ao pé da letra [P2, 2 min]

Faça o papel de quem lê a seção "Rodar a imagem" e "Hosts permitidos". Mudam só o nome, a rede, a porta, a imagem, a
senha do banco e a importação, que fica desligada.

```bash
source "$QA/funcs.sh"; doc() { docker rm -f $X-doc >/dev/null 2>&1; docker run -d --name $X-doc --network $NET --network-alias minha-api --add-host api.bcb.gov.br:127.0.0.1 -p 127.0.0.1:28427:8080 \
  -e ConnectionStrings__DefaultConnection="Host=host.docker.internal;Port=28439;Database=f17qa;Username=f17qa;Password=$PG" -e IndexRatesImport__Enabled=false "$@" $FASE >/dev/null; sleep 4; }
vizinho() { docker run --rm --network $NET $NODE node -e "fetch('http://minha-api:8080$1').then(async r => console.log(r.status, (await r.text()).slice(0, 80)))"; }
doc; curl -s http://localhost:28427/api/assets | head -c 200; echo; vizinho /health; docker logs $X-doc 2>&1 | grep -i host | tail -2
doc -e AllowedHosts="localhost;127.0.0.1;[::1];minha-api"; curl -s http://localhost:28427/health; echo; vizinho /health; vizinho /api/assets
docker port $X-doc; docker rm -f $X-doc
```

**Esperado.** Com a lista padrão, `localhost` funciona e o vizinho recebe 400 sem corpo, com o motivo no log. Com a
variável do exemplo, os dois recebem 200. A porta aparece só em `127.0.0.1`. *Fonte: EXECUCAO.md, "Rodar a imagem"
e "Hosts permitidos".*

**Variante do Linux [P3].** `docker run -d --name $X-doc --network host -e ASPNETCORE_URLS=http://127.0.0.1:28428` com
as outras variáveis acima. De outro contêiner com `--network host`, `http://127.0.0.1:28428/health` dá 200, e o IP
de rede da máquina virtual, na mesma porta, não conecta. É a máquina virtual do Docker Desktop, e não um host
Linux: diga isso no relatório. Não use a porta 8080.

#### QA17-B05 — Importação com lacunas e fonte imperfeita [P1, 7 min, em segundo plano]

**Fazer.** `node "$QAW/js/imp17.mjs" | tee "$QA/out/b05.txt"`. Um filtro roda só parte dos casos, por exemplo
`node "$QAW/js/imp17.mjs" 20/11`. Cada caso usa um banco próprio, copiado do modelo.

Regras gerais, em todos os casos: nenhuma cotação já gravada muda (`mudou []`, fora as que o próprio caso troca),
a busca nova é gravada mesmo quando o preenchimento falha, e uma série não atrapalha a outra. *Fonte:
ESPECIFICACAO.md, "Importação das cotações"; SPEC-F17, D-5.*

| Caso | Esperado | Fonte |
|---|---|---|
| Primeiro dia das duas séries (02/01/2020 e 01/2020) | pedido do dia, desde a véspera; preenchido; segunda execução sem pedido extra | D-5, caso C8 |
| Resposta parcial | grava o que veio, avisa no log e pede só o resto na execução seguinte, sem contar como falha | D-5, "Período que volta incompleto não é falha" |
| 404 da fonte | tratado como sem cotação: aviso, sem falha, pedido de novo na seguinte | SPEC-F7, PB-02; D-5 |
| Valor implausível na lacuna mais antiga, com outras depois | nada daquele pedido é gravado e a série conta como falha; as lacunas de CDI seguintes ficam para depois, **enquanto a fonte não corrigir**; a cotação nova de CDI e a lacuna de IPCA entram. Corrigida a fonte, tudo é preenchido | D-2, D-5; decisão 10 |
| Seis lacunas e um valor implausível | um pedido só, nada gravado; corrigida a fonte, as seis entram de uma vez | D-5; API.md, "Indexadores e cotações" |
| Véspera com outro valor | a cotação gravada da véspera não muda | API.md, "Cotação já gravada nunca é alterada" |
| Véspera com valor implausível | a lacuna é preenchida, ou a consulta inteira é recusada: registre (decisão 11) | API.md |
| 20/11 | 20/11/2023 era dia útil e é pedido; 20/11/2025 é feriado, nunca é pedido e é ignorado se vier | RN-08; SPEC-F7 (calendário) |
| Feriado que falta no calendário | pedido de novo a cada execução, com aviso, sem falha e sem atrapalhar o resto | D-5 |
| Busca nova que volta furada | a lacuna nasce numa execução e é preenchida na seguinte | ESPECIFICACAO.md, "Importação das cotações" |
| Bordas da faixa | 0, 5, -10 e 100 são gravados como vieram; o primeiro valor fora, com 6 ou 7 casas, é recusado | ESPECIFICACAO.md, `IndexRate` |
| Texto estranho no valor e na data | a série falha; o log mostra o texto cortado, sem quebra de linha nem caractere de controle | ESPECIFICACAO.md, "Importação das cotações"; D-4 |
| Resposta de 1 MB exato e um byte acima | aceita e recusada, com e sem tamanho declarado | API.md; D-3 |
| Reinício no meio | leituras rápidas durante o preenchimento; desligar não registra falha; o que já entrou fica, e só o resto é pedido depois | API.md, "Desligar a API no meio" |
| Duas APIs no mesmo banco [P2] | série completa, sem repetição e sem `fail:` | bom senso; SPEC-F7, PB-01 |

Se um caso divergir, leia o log de `f17qa-b-imp` e repita só ele, com o filtro, antes de registrar.

#### QA17-B06 — Antes, durante e depois da lacuna [P1, 3 min]

Rode depois do B05, porque os dois usam o mesmo SGS falso.

```bash
source "$QA/funcs.sh"; banco f17lac; lac() { api lac 28426 $FASE f17lac $ALTO -e RateLimiting__WritesPerMinute=100000 -e IndexRatesImport__Enabled=true -e Sgs__BaseUrl=http://$X-sgs:8080/; }
espera() { for _ in $(seq 60); do docker logs $X-lac 2>&1 | grep -qE 'cotações concluída|terminou com falha' && break; sleep 1; done; docker logs $X-lac 2>&1 | grep -E 'Lacuna|concluída|falha'; }
curl -s -X POST -d '{}' http://127.0.0.1:28429/__regra; export B=http://127.0.0.1:28426; lac; espera
node "$QAW/js/foto17.mjs" cria; node "$QAW/js/foto17.mjs" tira antes
sq "delete from index_rate where (index_type = 'Cdi' and reference_date = '2026-05-12') or (index_type = 'Ipca' and reference_date = '2026-06-01')" f17lac
node "$QAW/js/foto17.mjs" tira durante; api mlac 28424 $MAIN f17lac $SEM; B=http://127.0.0.1:28424 node "$QAW/js/foto17.mjs" tira durante-main
lac; espera; node "$QAW/js/foto17.mjs" tira depois; B=http://127.0.0.1:28424 node "$QAW/js/foto17.mjs" tira depois-main
for par in 'antes depois' 'antes durante' 'durante durante-main' 'depois depois-main'; do node "$QAW/js/foto17.mjs" compara $par; done | tee "$QA/out/b06.txt"
```

**Esperado.**

- `antes` contra `depois`: 0 diferentes. *Fonte: SPEC-F17, "Mudanças de comportamento": "Nenhum valor que já saía
  muda".*
- `antes` contra `durante`: só 200 que viraram 400, com mensagem que cita 12/05/2026 ou junho de 2026, e a
  listagem de cotações sem a data que falta. Um 200 com outro valor na projeção, no acumulado ou no mensal é
  `BUG (alta)`: a lacuna mudou uma conta em silêncio. *Fonte: RN-09, RN-10, RN-13 e RN-20.*
- Os dois pares com a `main`: 0 diferentes. *Fonte: ROADMAP, "Nenhum valor calculado muda".*
- Faça a leitura leiga de uma mensagem de `durante`: seguir a data sugerida leva a 200.

#### QA17-B07 — Varredura da parte [P1, 1 min]

O mesmo comando do A07. `fail:` só nos casos do B05 em que a falha é o esperado; esses contêineres já foram
trocados, então vale o que o script imprimiu. Confirme que os registros do SGS falso são os únicos pedidos de
cotação: `docker logs` de nenhuma API cita `https://api.bcb.gov.br`.

## O que pode rodar em paralelo

As duas partes são independentes: banco, rede, portas e arquivos próprios. Dentro da Parte A, a ordem é A00, A01 em
segundo plano com o A06, A02, A04, A05, A03 e A07. Dentro da Parte B, B00, B05 em segundo plano com o B01 a B04,
B06 e B07. **O A03 mede tempo**: se a outra parte ainda estiver no B05, os tempos sobem para todos; compare
com o "resumo sozinho" da mesma rodada e repita uma vez antes de chamar de bug.

Se o tempo apertar, corte primeiro os P3 e os P2, e marque `NÃO EXECUTADO`.

## Fora deste roteiro

- O que a validação provou e os cálculos da RN-01 à RN-20, conferidos à mão nas fases deles.
- O caminho completo dos 1200 por minuto e dos 1000 depósitos: a validação mediu com os números reais. Aqui os
  limites são menores para caber no tempo.
- AWS, CI e imagem publicada: dependem de commit.
- Teste de carga. A desistência em massa mede só se o serviço volta ao normal.
- O ciclo de 6 horas da importação e o Banco Central real.
- Mudança no front: o que for dele entra no relatório como pendência.

## Limpeza ao fim

Cada parte remove só o que criou, com o seu `funcs.sh`:

```bash
source "$QA/funcs.sh"; docker ps -a --format '{{.Names}}' | grep "^$X-" | xargs -r docker rm -f -v     # -v: só os volumes anônimos destes contêineres
docker network rm $NET
docker ps -a --format '{{.Names}} {{.Image}} {{.Ports}}' | grep -v '^f17qa-' | sort | diff - "$QA/out/ps-antes.txt" && echo "contêineres alheios iguais"
docker volume ls -q | sort | diff - "$QA/out/volumes-antes.txt"                                    # a outra parte pode ter um volume a mais
cd "$REPO" && git status --short | grep -v 'docs/QA-F17' | diff - "$QA/out/git-antes.txt" && echo "árvore igual"
```

As imagens ficam: já existiam. Em "Dados criados", o relatório diz que os investimentos `QA-F17*` só existiram nos
bancos do QA, removidos com os contêineres, e lista o que não saiu.

## Decisões tomadas

O Matheus autorizou seguir com o recomendado. Cada decisão diz como classificar o que nenhuma regra resolve. Bug
da fase é corrigido na própria fase; bug anterior a ela é mostrado ao Matheus antes de qualquer mudança.

1. **"Espere um minuto" e `Retry-After`.** Pedir mais espera que a necessária é `OK`: quem obedece sempre
   consegue. Pedir menos é `BUG (média)`. A falta de `Retry-After` na fila cheia está documentada.
2. **Leitura abandonada fora das três projeções.** A D-10 cobre só as projeções, que são as que custam CPU. Se a
   vaga ficar ocupada até a consulta terminar, é `RISCO (baixa)`.
3. **"Registre o depósito de novo" com a carteira cheia.** A frase é do front e está certa nos outros erros.
   Entra como pendência dele, porque a F17 não muda aquele repositório.
4. **Quanto o teto pode passar.** A RN-22 diz "algumas unidades", sem número. Com dez depósitos juntos, até oito
   a mais é `OK`. Aceitar um depósito sozinho acima do teto é `BUG (média)`.
5. **"1 depósitos".** Ninguém usa teto 1 numa carteira de verdade: `RISCO (baixa)`.
6. **Corpo grande em rota que não lê o corpo.** A API.md diz que acima de 16 KB dá 413, mas recusar por outro
   motivo antes disso não prejudica ninguém. Os dois são `OK`; 500, conexão presa ou corpo fora do envelope é bug.
7. **Corpo em pedaços minúsculos.** Nenhum cliente conhecido envia assim. Se der 413 com poucos KB úteis, é
   `RISCO (baixa)`, com sugestão de texto para a API.md.
8. **Host com ponto final, vazio ou ausente.** Recusar `localhost.` segue o documento ao pé da letra: `OK`.
   Aceitar pedido sem `Host` é `RISCO (baixa)`, de documentação: navegador e Nginx sempre mandam o nome.
9. **Lista de hosts digitada errado.** A D-9 diz que um nome que não bate não derruba a partida, então subir é
   `OK`. Se o `EXECUCAO.md` não avisa que a porta não entra no nome da lista, é `RISCO (baixa)`.
10. **Lacuna antiga implausível segura as seguintes.** É a ordem escrita na D-5, e o resultado é um 400 que já
    existia, nunca um valor errado: `RISCO (baixa)`, com a consequência descrita. Se a busca nova ou a outra
    série também parar, é `BUG (média)`.
11. **Véspera implausível.** A API.md diz que um valor fora da faixa recusa a consulta inteira, e também que o que
    vem a mais é ignorado. Os dois resultados são aceitos; se recusar, é `RISCO (baixa)`.
12. **Esquema do banco pela imagem de migração já baixada.** É o mesmo bundle da release, não usa a internet e não
    compila nada no repositório.
13. **Leitura lenta por tabela travada.** Dá um resultado igual em qualquer máquina, sem depender de carga, e só
    mexe no banco do QA.
14. **Limites pequenos nos contêineres.** 20 e 60 leituras por minuto e teto de 5 mostram o mesmo comportamento
    dos valores reais em muito menos tempo.
15. **A imagem do front é a que está baixada.** É a que as pessoas usam hoje, e a validação já rodou a suíte
    dele. Aqui interessa o que a pessoa lê.

## Scripts

Gravados em `$QA/js` pelo comando da preparação. Usam só módulos nativos do Node, fora o `painel17.mjs`, que
carrega o Playwright já instalado no front.

```js
// lib17.mjs: pedido HTTP, conexão crua, SQL no banco do QA e trava de tabela. Só módulos nativos do Node
import { appendFileSync } from 'node:fs';
import { execFile } from 'node:child_process';
import http from 'node:http';
import net from 'node:net';
export const { B, BM, QAW, DB, T, L } = process.env;
export const dorme = (ms) => new Promise((r) => setTimeout(r, ms));
// docker(['ps']) devolve { ok, out }, com a saída padrão e a de erro juntas; nunca lança
export const docker = (args) => new Promise((r) => execFile('docker', args, { encoding: 'utf8', maxBuffer: 1e8 }, (e, o, s) => r({ ok: !e, out: `${o}${s}` })));
export async function sql(q, banco = 'f17qa') {
  const r = await docker(['exec', DB, 'psql', '-U', 'f17qa', '-d', banco, '-v', 'ON_ERROR_STOP=1', '-qtAc', q]);
  if (!r.ok) throw new Error(r.out); return r.out.trim();
}
// segura a tabela por até `seg` segundos: toda leitura dela espera, e uma leitura comum vira leitura lenta
export async function trava(tabela, seg = 20, banco = 'f17qa') {
  await docker(['exec', '-d', DB, 'psql', '-U', 'f17qa', '-d', banco, '-c', `begin; lock table ${tabela} in access exclusive mode; select pg_sleep(${seg}); commit`]);
  for (let i = 0; i < 25; i++) {
    if (await sql(`select count(*) from pg_locks l join pg_class c on c.oid = l.relation where c.relname = '${tabela}' and l.mode = 'AccessExclusiveLock' and l.granted`, banco) !== '0') return;
    await dorme(200);
  }
  throw new Error(`a trava em ${tabela} não pegou`);
}
export const solta = (banco) => sql(`select count(pg_terminate_backend(pid)) from pg_stat_activity where query like '%pg_sleep%' and pid <> pg_backend_pid()`, banco);
const TECNICO = [[/[0-9a-f]{8}-[0-9a-f]{4}/i, 'GUID'], [/\b\d{4}-\d{2}-\d{2}\b/, 'data em ISO'], [/\b[A-Z][a-z]+:[A-Z]/, 'chave de configuração'],
  [/HTTP|JSON|Exception|Npgsql|null\b|títulos?\b|aportes?\b|requisiç/i, 'termo técnico']];
function confere({ metodo, rota, s, t, j }) {
  if (metodo === 'HEAD') return t ? ['HEAD com corpo'] : [];
  if (s === 0 || s === 204 || (rota.toLowerCase().startsWith('/health') && s < 300)) return [];
  if (j === null || typeof j !== 'object') return ['corpo fora do envelope'];
  const p = [];
  if (Object.keys(j).join() !== 'statusCode,success,message,data,fields') p.push(`chaves: ${Object.keys(j)}`);
  if (j.statusCode !== s || j.success !== s < 400 || !Array.isArray(j.fields)) p.push('envelope incoerente');
  if (s >= 400 && s < 500) { if (!j.message?.trim()) p.push('sem mensagem'); for (const [re, n] of TECNICO) if (re.test(j.message ?? '')) p.push(n); }
  if (s >= 500) p.push('5xx');
  return p;
}
const agente = new http.Agent({ keepAlive: false, maxSockets: Infinity });
// devolve { s, h, t, j, ms, p }; s = 0 quando não houve resposta (inclusive quando o próprio cliente desistiu)
export function pede(metodo, rota, corpo, { base = B, headers = {}, sinal } = {}) {
  const ini = performance.now(), dados = corpo === undefined ? undefined : Buffer.from(typeof corpo === 'string' ? corpo : JSON.stringify(corpo));
  return new Promise((ok) => {
    let feito = false;
    const fim = (r) => {
      if (feito) return; feito = true;
      const x = { metodo, rota, h: {}, t: '', j: null, ...r, ms: Math.round(performance.now() - ini) }; x.p = confere(x);
      appendFileSync(`${QAW}/out/registro.jsonl`, JSON.stringify({ base, metodo, rota, corpo: dados?.toString().slice(0, 500), s: x.s, ms: x.ms, message: x.j?.message, fields: x.j?.fields, p: x.p }) + '\n');
      ok(x);
    };
    const q = http.request(base + rota, { method: metodo, agent: agente, signal: sinal, headers: { ...(dados ? { 'content-type': 'application/json', 'content-length': dados.length } : {}), ...headers } }, (r) => {
      const ps = []; r.on('data', (d) => ps.push(d)); r.on('error', (e) => fim({ s: 0, t: e.code ?? e.name }));
      r.on('end', () => { const t = Buffer.concat(ps).toString('utf8'); let j = null; try { j = JSON.parse(t); } catch { /* fica null */ } fim({ s: r.statusCode, h: r.headers, t, j }); });
    });
    q.on('error', (e) => fim({ s: 0, t: e.code ?? e.name })); q.end(dados);
  });
}
export const mostra = (r, nome = `${r.metodo} ${r.rota}`) => console.log(`${r.s} ${nome} (${r.ms} ms) ${r.j ? `${JSON.stringify(r.j.message)} ${JSON.stringify(r.j.fields)}` : JSON.stringify(r.t.slice(0, 120))}${r.h['retry-after'] ? ` Retry-After: ${r.h['retry-after']}` : ''}${r.p.length ? `  !! ${r.p.join(' | ')}` : ''}`);
// várias leituras ao mesmo tempo, cada uma com o próprio botão de desistir
export const abre = (n, rota, opt = {}) => Array.from({ length: n }, () => {
  const c = new AbortController(), x = { fim: null, desiste: () => c.abort() };
  x.p = pede('GET', rota, undefined, { ...opt, sinal: c.signal }).then((r) => (x.fim = r)); return x;
});
export const conta = (rs) => JSON.stringify(rs.reduce((m, r) => { const k = r ? r.s : 'esperando'; m[k] = (m[k] ?? 0) + 1; return m; }, {}));
// conexão crua. `pedacos` tem texto ou Buffer para enviar e número para esperar (ms). `fecha`: encerra o envio no fim
export function cru(base, pedacos, { ms = 8000, fecha = false } = {}) {
  const { hostname, port } = new URL(base);
  return new Promise((ok) => {
    const s = net.connect({ host: hostname, port: Number(port), allowHalfOpen: true }), rec = [], ini = performance.now(); let feito = false;
    const fim = (porque) => {
      if (feito) return; feito = true; clearTimeout(t); s.destroy();
      const txt = Buffer.concat(rec).toString('utf8'), i = txt.lastIndexOf('HTTP/1.'), [cab = '', ...resto] = txt.slice(Math.max(i, 0)).split('\r\n\r\n');
      ok({ porque, ms: Math.round(performance.now() - ini), txt, status: [...txt.matchAll(/HTTP\/1\.\d (\d{3})/g)].map((m) => Number(m[1])), cab, corpo: resto.join('\r\n\r\n') });
    };
    const t = setTimeout(() => fim('tempo esgotado'), ms);
    s.on('data', (d) => rec.push(d)); s.on('end', () => fim('servidor fechou')); s.on('error', (e) => fim(e.code));
    s.on('connect', async () => { for (const p of pedacos) { if (feito) return; if (typeof p === 'number') await dorme(p); else s.write(p); } if (fecha && !feito) s.end(); });
  });
}
export async function titulo(over = {}, opt = {}) {
  const r = await pede('POST', '/api/assets', { name: 'QA-F17 CDB', issuer: 'QA-Banco', assetType: 'Cdb', indexType: 'Cdi', rate: 100, issueDate: '2020-01-02', maturityDate: '2055-01-04', ...over }, opt);
  if (r.s !== 201) throw new Error(`investimento: ${r.s} ${r.t}`); return r.j.data.id;
}
export async function deposito(assetId, applicationDate = '2026-03-02', investedAmount = 1000, opt = {}) {
  const r = await pede('POST', '/api/positions', { assetId, investedAmount, applicationDate }, opt);
  if (r.s !== 201) throw new Error(`depósito: ${r.s} ${r.t}`); return r.j.data.id;
}
```

```js
// janela17.mjs: a janela de um minuto, num contêiner com 20 leituras por minuto. Uso: B=<endereço> node janela17.mjs
import { pede, mostra, dorme } from './lib17.mjs';
const R = '/api/assets', t0 = Date.now(), seg = () => ((Date.now() - t0) / 1000).toFixed(1); let n = 0, r;
do { r = await pede('GET', R); n++; } while (r.s === 200 && n < 60);
console.log(`1. a leitura ${n} foi a primeira recusada (esperado: 21), aos ${seg()} s`); mostra(r);
console.log('2. com o limite esgotado (esperado: /health 200; escrita 400; o resto 429)');
for (const [m, rota, corpo] of [['HEAD', R], ['OPTIONS', R], ['LIXO', R], ['GET', '/api/nada'], ['GET', '/'], ['GET', '/health'], ['HEAD', '/health'], ['GET', '/health/'], ['GET', '/HEALTH'], ['POST', R, {}]]) mostra(await pede(m, rota, corpo));
let v; do { await dorme(3000); v = await pede('GET', R); } while (v.s === 429 && Date.now() - t0 < 100000);
console.log(`3. insistindo a cada 3 s, voltou com ${v.s} aos ${seg()} s (esperado: 200, até 63 s)`);
n = 1; do { r = await pede('GET', R); if (r.s === 200) n++; } while (r.s === 200 && n < 60);
console.log(`4. leituras aceitas na janela nova: ${n} (esperado: 20)`); mostra(r);
const espera = Number(r.h['retry-after'] ?? 60); console.log(`   esperando calado ${espera} s, como o Retry-After pede`); await dorme(espera * 1000);
const s = []; for (let i = 0; i < 20; i++) s.push((await pede('GET', R)).s);
console.log(`5. depois da espera: ${s.join(' ')} (esperado: vinte 200)`);
```

```js
// fila17.mjs: 8 leituras ao mesmo tempo e fila de 128, com leituras lentas de verdade (tabela travada no banco do QA)
import { pede, abre, conta, mostra, trava, solta, dorme } from './lib17.mjs';
const LENTA = '/api/indexes/Cdi?from=2026-01-05&to=2026-01-09', R = '/api/assets', todas = (xs) => Promise.all(xs.map((x) => x.p));
const situacao = (x) => (x.fim ? `${x.fim.s} em ${x.fim.ms} ms` : 'esperando');
console.log('== 1. oito lentas e uma rápida do mesmo IP');
await trava('index_rate'); let a = abre(8, LENTA); await dorme(800); let [r] = abre(1, R);
mostra(await pede('GET', '/health')); mostra(await pede('POST', R, {}), 'escrita inválida'); await dorme(1500);
console.log(`   rápida antes de soltar: ${situacao(r)} (esperado: esperando)`); await solta(); console.log(`   lentas ${conta(await todas(a))}`); await r.p; console.log(`   rápida: ${situacao(r)} (esperado: 200)`);
console.log('== 2. fila cheia');
await trava('index_rate'); a = abre(8, LENTA); await dorme(800); let f = abre(128, R); await dorme(2500);
console.log(`   na fila: ${conta(f.map((x) => x.fim))} (esperado: 128 esperando)`); mostra(await pede('GET', R), 'a 137ª'); mostra(await pede('GET', '/health'));
await solta(); console.log(`   depois de soltar: ${conta(await todas([...a, ...f]))} (esperado: 136 com 200)`); mostra(await pede('GET', R), 'na hora, sem esperar o minuto');
console.log('== 3. cem desistem na fila, e cem novas ocupam o lugar');
await trava('index_rate'); a = abre(8, LENTA); await dorme(800); f = abre(128, R); await dorme(2500); f.slice(0, 100).forEach((x) => x.desiste()); await dorme(2000);
const novas = abre(100, R); await dorme(2500); console.log(`   novas: ${conta(novas.map((x) => x.fim))} (esperado: 100 esperando, nenhum 429)`); mostra(await pede('GET', R), 'mais uma');
await solta(); console.log(`   no fim: ${conta(await todas([...a, ...f.slice(100), ...novas]))} (esperado: 136 com 200)`);
for (const [nome, tabela, rota] of [['resumo, que tem cancelamento (D-10)', 'position', '/api/portfolio/summary'], ['cotações, que não tem', 'index_rate', LENTA]]) {
  console.log(`== 4. oito em andamento desistem: ${nome}`);
  await trava(tabela); a = abre(8, rota); await dorme(1000); [r] = abre(1, R); await dorme(700); console.log(`   rápida antes da desistência: ${situacao(r)}`);
  a.forEach((x) => x.desiste()); await dorme(2500); console.log(`   rápida 2,5 s depois, com a tabela ainda travada: ${situacao(r)}`); await solta(); await r.p; console.log(`   no fim: ${situacao(r)}`);
}
console.log('== 5. nenhum lugar ficou preso'); console.log(`   136 juntas: ${conta(await todas(abre(136, R)))} (esperado: 136 com 200)`);
if (process.env.BX) { // contêiner que confia no IP informado pelo proxy
  console.log('== 6. dois clientes atrás de um proxy conhecido'); const de = (ip) => ({ base: process.env.BX, headers: { 'x-forwarded-for': ip } });
  await trava('index_rate'); a = abre(8, LENTA, de('198.51.100.1')); await dorme(800); const [um] = abre(1, R, de('198.51.100.1')), [dois] = abre(1, R, de('198.51.100.2')); await dorme(1500);
  console.log(`   mesmo cliente: ${situacao(um)} (esperado: esperando); outro cliente: ${situacao(dois)} (esperado: 200)`); await solta(); await todas([...a, um]);
}
```

```js
// desiste17.mjs: clientes que desistem em massa, num contêiner com 0,25 vCPU e 200 depósitos em CDI. Uso: B=<lento> node desiste17.mjs
import { pede, abre, conta, sql, trava, solta, dorme, titulo, deposito } from './lib17.mjs';
const P = 'f17pesado', S = '/api/portfolio/summary?referenceDate=2050-12-30';
if (await sql('select count(*) from position', P) === '0') {
  await deposito(await titulo(), '2020-01-02');
  await sql('insert into position (id, asset_id, invested_amount, application_date) select gen_random_uuid(), asset_id, invested_amount, application_date from position, generate_series(1, 199)', P);
}
const um = async (rota) => { const r = await pede('GET', rota); return `${r.s} em ${r.ms} ms`; };
await um(S); const so = [await pede('GET', S), await pede('GET', S), await pede('GET', S)].map((r) => r.ms).sort((x, y) => x - y)[1];
console.log(`resumo sozinho, até 2050: ${so} ms (mediana de 3)`);
for (let i = 1; i <= 3; i++) {
  const c = abre(30, S); await dorme(1000); c.forEach((x) => x.desiste()); console.log(`rodada ${i}: 30 pedidos, ${conta(await Promise.all(c.map((x) => x.p)))} (0 = desistiu)`);
  console.log(`   logo depois: lista ${await um('/api/assets')}; resumo ${await um(S)} (esperado: até ${so * 2} ms)`);
}
for (let i = 0; i < 10; i++) { const c = ['/api/assets', '/api/positions', '/api/portfolio/summary', S, '/api/indexes/Cdi/monthly?from=2025-12-01&to=2026-12-01'].flatMap((r) => abre(1, r)); await dorme(200); c.forEach((x) => x.desiste()); }
console.log(`dez vezes F5 e a página que fica aberta: resumo ${await um('/api/portfolio/summary')}; até 2050 ${await um(S)}`);
console.log(`consultas ativas no banco: ${await sql(`select count(*) from pg_stat_activity where datname = '${P}' and state = 'active' and pid <> pg_backend_pid()`, P)} (esperado: 0)`);
// escrita abandonada: a API termina de gravar
const [id, antes] = [await sql('select id from fixed_income_asset limit 1', P), Number(await sql('select count(*) from position', P))], c = new AbortController();
await trava('position', 20, P); const e = pede('POST', '/api/positions', { assetId: id, investedAmount: 10, applicationDate: '2026-03-02' }, { sinal: c.signal });
await dorme(1500); c.abort(); await e; await solta(P); await dorme(2500);
console.log(`depósito abandonado no meio: antes ${antes}, depois ${await sql('select count(*) from position', P)} (esperado: um a mais, uma vez só)`);
```

```js
// painel17.mjs: a pessoa no painel. Uso: node painel17.mjs teto <id>   |   limite <id>   |   abre <rota>
import { createRequire } from 'node:module';
const { chromium } = createRequire(`${process.env.WEBW}/package.json`)('playwright');
const [modo, alvo] = process.argv.slice(2), F = process.env.F, OUT = `${process.env.QAW}/out`, nav = await chromium.launch(), p = await nav.newPage({ locale: 'pt-BR', viewport: { width: 1280, height: 900 } });
const st = {}; let foto = 0; p.on('response', (r) => { if (r.url().includes('/api/')) st[r.status()] = (st[r.status()] ?? 0) + 1; }); p.on('pageerror', (e) => console.log('ERRO DE PÁGINA:', String(e).slice(0, 200)));
const tela = async (nome) => { await p.waitForLoadState('networkidle'); await p.screenshot({ path: `${OUT}/painel-${modo}-${++foto}.png`, fullPage: true }); console.log(`-- ${nome} ${JSON.stringify(st)}\n${(await p.locator('main').innerText()).replace(/\n+/g, ' | ').slice(0, 900)}`); };
const vai = async (rota) => { await p.goto(F + rota, { waitUntil: 'networkidle' }); }, botao = (name) => p.getByRole('button', { name });
if (modo === 'teto') {
  await vai(`/depositos/novo?investimento=${alvo}`); await p.getByLabel('Valor, em reais').fill('10,00'); await p.getByLabel('Data do depósito').fill('2026-03-02'); await botao('Registrar depósito').click(); await tela('depósito com a carteira cheia');
  await vai('/investimentos/novo'); await p.getByLabel('Como você quer chamar este investimento').fill('QA-F17 carteira cheia'); await p.getByText('CDB', { exact: true }).click(); await p.getByLabel('Banco ou emissor').fill('QA-Banco');
  await p.getByText('Uma porcentagem do CDI', { exact: true }).click(); await p.getByLabel('Quanto do CDI, em % do CDI').fill('100'); await p.getByLabel('Data da emissão').fill('2025-01-02'); await p.getByLabel('Data do vencimento').fill('2035-01-02');
  await p.getByLabel('Valor, em reais').fill('10,00'); await p.getByLabel('Data do depósito').fill('2026-03-02'); await botao('Cadastrar investimento').click(); await tela('investimento novo com o primeiro depósito');
} else if (modo === 'limite') {
  let n = 0; do { await vai(`/investimentos/${alvo}`); n++; } while (!st[429] && n < 15); await tela(`Detalhe aberto ${n} vezes`);
  const clica = async () => { for (const b of await botao('Tentar de novo').all()) if (await b.isVisible().catch(() => false)) await b.click().catch(() => {}); };
  await clica(); await tela('"Tentar de novo" na hora'); await p.waitForTimeout(61000); await clica(); await tela('"Tentar de novo" depois de um minuto, sem recarregar'); await vai('/inicio'); await tela('Início');
} else { await vai(alvo); await tela(alvo); }
await nav.close();
```

```js
// teto17.mjs: o teto de depósitos. Uso: B=<teto> node teto17.mjs disputa <teto>   ou   node teto17.mjs estado
import { pede, conta, mostra, sql, titulo, deposito } from './lib17.mjs';
const P = 'f17teto', [modo, teto] = process.argv.slice(2), quantos = async () => Number(await sql('select count(*) from position', P));
const novo = (assetId) => pede('POST', '/api/positions', { assetId, investedAmount: 10, applicationDate: '2026-03-02' });
if (modo === 'disputa') {
  const ids = []; for (let i = 0; i < 10; i++) ids.push(await titulo({ name: `QA-F17 teto ${i}` }));
  for (let r = 1; r <= 5; r++) {
    await sql('delete from position', P); for (let i = 0; i < teto - 2; i++) await deposito(ids[i % 10]);
    const rs = await Promise.all(ids.map(novo)), n = await quantos();
    console.log(`rodada ${r}: faltavam 2, dez juntos em investimentos diferentes: ${conta(rs)}; no banco ${n} (teto ${teto}, no máximo ${Number(teto) + 8})`); mostra(await novo(ids[0]), '   o seguinte');
  }
  await sql('delete from position', P); let repetidos = 0;
  const fins = await Promise.all(Array.from({ length: 10 }, async () => { let r, k = 0; do { r = await novo(ids[0]); if (r.s === 409) repetidos++; } while (r.s === 409 && ++k < 40); return r; }));
  console.log(`dez juntos no mesmo investimento, repetindo a cada 409: ${conta(fins)}, ${repetidos} repetições; no banco ${await quantos()}`);
  for (const m of new Set(fins.map((r) => `${r.s} ${r.j?.message}`))) console.log('  ', m);
} else {
  const id = await sql('select asset_id from position limit 1', P); console.log(`no banco: ${await quantos()}`);
  mostra(await novo(id), 'depósito'); console.log(`no banco depois: ${await quantos()}`);
  for (const rota of ['/api/positions', '/api/portfolio/summary', `/api/assets/${id}/projection`, '/api/portfolio/summary?referenceDate=2030-06-28']) { const r = await pede('GET', rota); console.log(`${r.s} GET ${rota.split('?')[0]} ${r.p}`); }
  const a = (await pede('GET', `/api/assets/${id}`)).j.data; mostra(await pede('PUT', `/api/assets/${id}`, { ...a, name: 'QA-F17 renomeado' }), 'trocar o nome'); mostra(await pede('DELETE', `/api/assets/${id}`), 'excluir com depósito');
  const outro = await titulo({ name: 'QA-F17 sem depósito' }); mostra(await pede('DELETE', `/api/assets/${outro}`), 'excluir um recém-criado');
}
```

```js
// consist17.mjs: resumo, projeção por título e projeção por depósito contam a mesma história, também com carga e desistências
import { pede, abre, dorme, titulo, deposito, B, BM, L } from './lib17.mjs';
const C = ['investedAmount', 'grossAmount', 'grossYield', 'taxAmount', 'iofAmount', 'netAmount', 'netYield'], tot = (c) => `total${c[0].toUpperCase()}${c.slice(1)}`, cent = (v) => Math.round(v * 100);
const soma = (ps, c) => ps.reduce((s, p) => s + cent(p[c]), 0); let falhas = 0, provas = 0;
const prova = (ok, texto) => { provas++; if (!ok && ++falhas <= 20) console.log('DIFERENTE', texto); };
if ((await pede('GET', '/api/assets')).j.data.length === 0) {
  const taxa = { Cdi: 110, Ipca: 6, PreFixed: 12 }; let k = 0;
  for (const assetType of ['Cdb', 'Lci', 'Lca', 'TreasuryBond']) for (const indexType of ['Cdi', 'Ipca', 'PreFixed']) {
    const id = await titulo({ name: `QA-F17 ${assetType} ${indexType}`, assetType, indexType, rate: taxa[indexType], maturityDate: k++ % 2 ? '2055-01-04' : '2028-02-29' });
    for (const [d, v] of [['2020-01-02', 1234.56], ['2024-02-29', 0.01], ['2026-05-16', 999999.99], [L, 777.77], ['2027-03-01', 50]]) await deposito(id, d, v);
  }
}
const q = (d) => (d ? `?referenceDate=${d}` : ''), titulos = (await pede('GET', '/api/assets')).j.data;
for (const d of [undefined, '2024-02-29', '2026-06-01', L, '2027-06-30', '2030-06-28', '2050-12-30']) {
  const r = await pede('GET', `/api/portfolio/summary${q(d)}`); if (r.s !== 200) { prova(false, `resumo ${d}: ${r.s} ${r.t}`); continue; }
  const s = r.j.data, ps = s.positions.map((x) => x.projection), m = await pede('GET', `/api/portfolio/summary${q(d)}`, undefined, { base: BM });
  prova(m.t === r.t, `resumo ${d ?? 'sem data'} diferente da main`); prova(s.positionCount === ps.length && s.isProjected === ps.some((p) => p.isProjected), `${d}: contagem ou isProjected da raiz`);
  for (const c of C) prova(cent(s[tot(c)]) === soma(ps, c), `${d}: total de ${c}`);
  prova(ps.every((p, i) => !i || ps[i - 1].applicationDate >= p.applicationDate), `${d}: ordem dos depósitos`);
  for (const p of ps) {
    prova(cent(p.grossAmount) - cent(p.taxAmount) - cent(p.iofAmount) === cent(p.netAmount) && cent(p.netAmount) - cent(p.investedAmount) === cent(p.netYield), `${d}: conta do depósito ${p.positionId}`);
    prova(JSON.stringify((await pede('GET', `/api/positions/${p.positionId}/projection?referenceDate=${p.referenceDate}`)).j.data) === JSON.stringify(p), `${d}: depósito ${p.positionId} sozinho`);
  }
  for (const a of titulos) {
    const t = (await pede('GET', `/api/assets/${a.id}/projection${q(d)}`)).j.data, meus = ps.filter((p) => p.assetId === a.id), g = s.byAsset.find((x) => x.assetId === a.id);
    prova(JSON.stringify(t.positions) === JSON.stringify(meus) && t.referenceDate === s.referenceDate, `${d}: itens de ${a.name}`); prova(!!g === meus.length > 0 && (g?.positionCount ?? 0) === t.positionCount, `${d}: byAsset de ${a.name}`);
    for (const c of C) prova(cent(t[tot(c)]) === soma(meus, c) && (!g || cent(g[tot(c)]) === soma(meus, c)), `${d}: ${c} de ${a.name}`);
  }
}
console.log(`sem carga: ${provas} conferências, ${falhas} diferenças`);
const datas = Array.from({ length: 12 }, (_, i) => `${2026 + i * 2}-1${i % 3}-15`), certo = new Map(); for (const d of datas) certo.set(d, (await pede('GET', `/api/portfolio/summary${q(d)}`)).t);
for (let k = 0; k < 4; k++) {
  const xs = Array.from({ length: 96 }, (_, i) => ({ d: datas[(i * 7 + k) % 12], x: abre(1, `/api/portfolio/summary${q(datas[(i * 7 + k) % 12])}`)[0] }));
  await dorme(30 + k * 60); xs.forEach(({ x }, i) => i % 2 && x.desiste()); const ficam = xs.filter((_, i) => !(i % 2));
  for (const { d, x } of ficam) { const r = await x.p; prova(r.s === 200 && r.t === certo.get(d), `com carga, ${d}: ${r.s}`); }
}
console.log(`no total, com carga e desistências: ${provas} conferências, ${falhas} diferenças (esperado: 0). Base ${B}`);
```

```js
// corpo17.mjs: tamanho do corpo por método, rota e forma de envio, na fase e na main. Corpo válido completado com espaços
import { cru, pede, titulo, B, BM } from './lib17.mjs';
const INV = { name: 'QA-F17 corpo', issuer: 'QA-Banco', assetType: 'Cdb', indexType: 'PreFixed', rate: 10, issueDate: '2025-01-02', maturityDate: '2030-01-02' }, NADA = '11111111-1111-1111-1111-111111111111';
const enche = (o, n) => { const j = JSON.stringify(o); return `${j.slice(0, -1)}${' '.repeat(Math.max(0, n - j.length))}}`; };
const cab = (m, rota, extra = '', fica = false, tipo = 'application/json') => `${m} ${rota} HTTP/1.1\r\nHost: localhost\r\n${fica ? '' : 'Connection: close\r\n'}Content-Type: ${tipo}\r\n${extra}\r\n`;
const com = (m, rota, corpo, tipo) => [cab(m, rota, `Content-Length: ${corpo.length}\r\n`, false, tipo) + corpo];
const pedacos = (corpo, n) => (corpo.match(new RegExp(`[\\s\\S]{1,${n}}`, 'g'))).map((x) => `${x.length.toString(16)}\r\n${x}\r\n`).join('') + '0\r\n\r\n';
const casos = (id) => {
  const A = `/api/assets/${id}`, dep = { assetId: id, investedAmount: 10, applicationDate: '2026-01-05' }, curto = JSON.stringify(INV);
  return [ // nome, pedaços, status esperado na fase, opções
    ['PUT 16.384', com('PUT', A, enche(INV, 16384)), '200'], ['PUT 16.385', com('PUT', A, enche(INV, 16385)), '413'], ['PUT 200.000', com('PUT', A, enche(INV, 200000)), '413'],
    ['depósito 16.384', com('POST', '/api/positions', enche(dep, 16384)), '201'], ['depósito 16.385', com('POST', '/api/positions', enche(dep, 16385)), '413'],
    ...[0, 16384, 200000].map((n) => [`DELETE de id inexistente, corpo de ${n}`, com('DELETE', `/api/assets/${NADA}`, ' '.repeat(n)), '404 ou 413']),
    ['GET com corpo de 200.000', com('GET', '/api/assets', enche(INV, 200000)), '200 ou 413'], ['rota inexistente, 200.000', com('POST', '/api/nada', enche(INV, 200000)), '404 ou 413'],
    ['método trocado, 200.000', com('PATCH', '/api/assets', enche(INV, 200000)), '405 ou 413'], ['text/plain, 200.000', com('POST', '/api/assets', enche(INV, 200000), 'text/plain'), '415 ou 413'],
    ['Expect no limite', [cab('PUT', A, 'Expect: 100-continue\r\nContent-Length: 16384\r\n'), 700, enche(INV, 16384)], '100 200'], ['Expect acima, sem mandar o corpo', [cab('PUT', A, 'Expect: 100-continue\r\nContent-Length: 16385\r\n')], '413'],
    ['declara 16.385 e manda pouco', [cab('PUT', A, 'Content-Length: 16385\r\n') + curto], '413'], ['declara 100 a mais e encerra', [cab('PUT', A, `Content-Length: ${curto.length + 100}\r\n`) + curto], '400 ou sem resposta', { fecha: true }],
    ['declara 100 a mais e fica parado', [cab('PUT', A, `Content-Length: ${curto.length + 100}\r\n`) + curto], '408', { ms: 25000 }], ['declara 20 a menos', [cab('PUT', A, `Content-Length: ${curto.length - 20}\r\n`) + curto], '400'],
    ['em pedaços de 100', [cab('PUT', A, 'Transfer-Encoding: chunked\r\n') + pedacos(enche(INV, 4000), 100)], '200'], ['corpo útil de 4.000, em pedaços de 1 byte', [cab('PUT', A, 'Transfer-Encoding: chunked\r\n') + pedacos(enche(INV, 4000), 1)], '413 (registrar)'],
    ['mesma conexão: DELETE com 200.000 e depois /health', [cab('DELETE', `/api/assets/${NADA}`, 'Content-Length: 200000\r\n', true) + ' '.repeat(200000), 500, 'GET /health HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n'], '404 200, ou uma resposta e a conexão encerrada'],
    ['mesma conexão: PUT de 16.385 e depois /health', [cab('PUT', A, 'Content-Length: 16385\r\n', true) + enche(INV, 16385), 500, 'GET /health HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n'], '413 200, ou 413 e a conexão encerrada'],
  ];
};
const idF = await titulo(INV), idM = await titulo(INV, { base: BM }), f = casos(idF), m = casos(idM);
for (let i = 0; i < f.length; i++) {
  const [nome, ps, esperado, opt] = f[i], [r, a] = await Promise.all([cru(B, ps, opt), cru(BM, m[i][1], opt)]); let j = null; try { j = JSON.parse(r.corpo); } catch { /* não é JSON */ }
  console.log(`${nome}\n    fase ${r.status.join(' ') || '-'} (${r.porque}, ${r.ms} ms) | esperado ${esperado} | main ${a.status.join(' ') || '-'}\n    ${j ? `${JSON.stringify(j.message)} ${JSON.stringify(j.fields)}` : JSON.stringify(r.corpo.slice(0, 100))}`);
}
for (const base of [B, BM]) console.log('/health depois de tudo:', (await pede('GET', '/health', undefined, { base })).s);
```

```js
// host17.mjs: o Host que chega e a resposta, na fase e na main. Uso: node host17.mjs
import { cru, B, BM } from './lib17.mjs';
const h = (linha, v = '1.1', m = 'GET') => `${m} /api/assets HTTP/${v}\r\n${linha === null ? '' : `Host: ${linha}\r\n`}Connection: close\r\n\r\n`;
const casos = [
  ...['localhost', 'LOCALHOST', 'LocalHost:28421', 'localhost:1', '127.0.0.1', '127.0.0.1:9999', '[::1]', '[::1]:8080', 'api', 'API:8080'].map((x) => [x, h(x), '200']),
  ...['localhost.', 'api.', 'localhost:', '[0:0:0:0:0:0:0:1]', '127.1'].map((x) => [x, h(x), '200 ou 400 sem corpo (registrar)']),
  ...['0.0.0.0', '127.0.0.2', '10.0.0.5:8080', '[::]', '[::ffff:127.0.0.1]', '::1', 'xlocalhost', 'localhost.exemplo.test', 'api.exemplo.test', 'minha-api:8080', 'localhost,api', 'localhost;api'].map((x) => [x, h(x), '400 sem corpo']),
  ['nome com acento', h('ação'), '400 sem corpo'], ['HEAD com nome de fora', h('exemplo.test', '1.1', 'HEAD'), '400 sem corpo'], ['1.1 sem Host', h(null), '400'], ['1.1 com Host vazio', h(''), 'registrar'],
  ['1.0 sem Host', h(null, '1.0'), 'registrar'], ['1.0 com localhost', h('localhost', '1.0'), '200'], ['1.0 com nome de fora', h('exemplo.test', '1.0'), '400 sem corpo'], ['dois Host', h('localhost\r\nHost: api'), '400']];
for (const [nome, texto, esperado] of casos) {
  const [f, m] = await Promise.all([cru(B, [texto]), cru(BM, [texto])]);
  console.log(`${nome.padEnd(26)} fase ${f.status.join(' ') || f.porque} corpo ${f.corpo.length} | esperado ${esperado} | main ${m.status.join(' ') || m.porque} corpo ${m.corpo.length}`);
}
```

```js
// conf17.mjs: valores de configuração na partida, quatro contêineres por vez. "sobe" confere também o Host quando há `testa`
import { cru, docker, dorme } from './lib17.mjs';
const R = 'RateLimiting__ReadsPerMinute', W = 'RateLimiting__WritesPerMinute', M = 'Portfolio__MaxPositions', H = 'AllowedHosts', LOCAL = [['localhost', 200], ['127.0.0.1', 200]];
const casos = [
  ...[R, M].flatMap((k) => [...[' 50 ', '+50', '050', '2147483647'].map((v) => [{ [k]: v }, 'sobe']), ...['', ' ', '0', '-1', '1e3', '1.200', '1 200', '2147483648', '99999999999999999999', 'mil'].map((v) => [{ [k]: v }, 'cai'])]),
  [{ 'ratelimiting__readsperminute': '50', 'portfolio__maxpositions': '50' }, 'sobe'],
  [{ [R]: '1', [W]: '1', [M]: '1', [H]: '*' }, 'sobe', [['qualquer.exemplo.test', 200]]], [{ [R]: '0', [W]: '0', [M]: '0', [H]: '' }, 'cai'], [{ [H]: '', Sgs__BaseUrl: 'abc' }, 'cai'],
  [{ [H]: '' }, 'cai'], [{ [H]: ' ' }, 'cai'], [{ [H]: ' localhost ; 127.0.0.1 ' }, 'sobe', LOCAL], [{ [H]: ';LOCALHOST;;127.0.0.1;' }, 'sobe', LOCAL], [{ [H]: ' * ' }, 'sobe', [['qualquer.exemplo.test', 200]]], [{ [H]: '0.0.0.0' }, 'sobe', [['qualquer.exemplo.test', 200]]],
  [{ [H]: 'localhost;127.0.0.1;[::1];minha-api' }, 'sobe', [...LOCAL, ['minha-api:8080', 200], ['api', 400]]], [{ [H]: 'minha-api' }, 'sobe', [['minha-api', 200], ['localhost', 400]]],
  // enganos prováveis de quem configura: registrar o que acontece (decisão 5)
  [{ [H]: 'localhost,127.0.0.1' }, 'registrar', LOCAL], [{ [H]: 'localhost 127.0.0.1' }, 'registrar', LOCAL], [{ [H]: 'localhost:8080' }, 'registrar', [['localhost:8080', 200]]], [{ [H]: 'http://localhost' }, 'registrar', [['localhost', 200]]], [{ [H]: 'localhost;*.exemplo.test' }, 'registrar', [['a.exemplo.test', 200]]], [{ [H]: 'localhost.' }, 'registrar', [['localhost', 200]]]];
const um = async ([env, espera, testa = []], vaga) => {
  const nome = `f17qa-b-cfg${vaga}`, porta = 28431 + vaga, base = `http://127.0.0.1:${porta}`; await docker(['rm', '-f', nome]);
  const todas = { ConnectionStrings__DefaultConnection: process.env.CS, IndexRatesImport__Enabled: 'false', Sgs__BaseUrl: 'http://127.0.0.1:9/', ...env };
  await docker(['run', '-d', '--name', nome, '--network', process.env.NET, '--add-host', 'api.bcb.gov.br:127.0.0.1', '--memory', '512m', '-p', `127.0.0.1:${porta}:8080`, ...Object.entries(todas).flatMap(([k, v]) => ['-e', `${k}=${v}`]), process.env.FASE]);
  let st = '?'; for (let i = 0; i < 40 && st === '?'; i++) {
    await dorme(500); if ((await docker(['inspect', '-f', '{{.State.Running}} {{.State.ExitCode}}', nome])).out.startsWith('false')) st = 'cai';
    else if ((await cru(base, ['GET /health HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n'], { ms: 1500 })).status.length) st = 'sobe';
  }
  const sai = (await docker(['inspect', '-f', '{{.State.ExitCode}}', nome])).out.trim(), log = (await docker(['logs', nome])).out, hs = [];
  if (st === 'sobe') for (const [host, s] of testa) { const r = await cru(base, [`GET /health HTTP/1.1\r\nHost: ${host}\r\nConnection: close\r\n\r\n`]); hs.push(`${host}: ${r.status}${r.status[0] === s ? '' : ` (esperado ${s})`}`); }
  await docker(['rm', '-f', nome]); const certo = espera === 'registrar' || (st === espera && !hs.some((x) => x.includes('esperado')) && (st !== 'cai' || (sai === '1' && /Configuração inválida/.test(log) && !/^\s+at /m.test(log))));
  return `${certo ? 'ok       ' : 'DIFERENTE'} ${JSON.stringify(env)} ${st}${st === 'cai' ? ` exit ${sai}: ${log.trim().split('\n').slice(0, 3).join(' / ').slice(0, 260)}` : ''} ${hs.join(', ')}`;
};
const saida = [], fila = casos.map((c, i) => [c, i]);
await Promise.all([0, 1, 2, 3].map(async (vaga) => { for (let x; (x = fila.shift());) saida[x[1]] = await um(x[0], vaga); })); console.log(saida.join('\n'));
```

```js
// sgs17.mjs: servidor no papel do SGS, com defeitos sob medida. Uso: node sgs17.mjs <porta> <feriados.txt> <última cotação de CDI>
// POST /__regra { omite: ['12|iso'], troca: { '12|iso': 'valor' }, data: { '12|iso': 'texto' }, extra: { '12|iso': 'valor' }, atraso: ms, incha: bytes, menos: dataFinal, declara: bool }; zera o registro
// GET /__pedidos devolve "série dd/mm/aaaa a dd/mm/aaaa", um por linha
import { createServer } from 'node:http';
import { readFileSync } from 'node:fs';
const [porta, arq, ultima] = process.argv.slice(2), feriados = new Set(readFileSync(arq, 'utf8').split(/\s+/)); let regra = {}, pedidos = [];
const br = (d) => d.split('-').reverse().join('/'), iso = (t) => (t ?? '').split('/').reverse().join('-');
function serie(n, de, ate) {
  const v = [];
  for (let d = new Date(`${de}T00:00:00Z`); d.toISOString().slice(0, 10) <= ate; d.setUTCDate(d.getUTCDate() + 1)) {
    const dia = d.toISOString().slice(0, 10), k = `${n}|${dia}`, mes = d.getUTCMonth(); let valor = null;
    if (n === '12' && dia <= ultima && d.getUTCDay() % 6 && !feriados.has(dia)) valor = (0.03 + (mes + 1) / 1000).toFixed(6);
    if (n === '433' && d.getUTCDate() === 1 && dia.slice(0, 7) < ultima.slice(0, 7)) valor = (0.05 + (mes % 5) / 10).toFixed(2);
    valor = regra.troca?.[k] ?? regra.extra?.[k] ?? valor; if (valor !== null && !regra.omite?.includes(k)) v.push({ data: regra.data?.[k] ?? br(dia), valor });
  }
  return v;
}
createServer((q, r) => {
  const u = new URL(q.url, 'http://x');
  if (u.pathname === '/__pedidos') return r.end(pedidos.join('\n'));
  if (u.pathname === '/__regra') { let t = ''; q.on('data', (d) => (t += d)); return q.on('end', () => { regra = JSON.parse(t || '{}'); pedidos = []; r.end('ok'); }); }
  const n = /bcdata\.sgs\.(\d+)\/dados$/.exec(u.pathname)?.[1], [a, b] = ['dataInicial', 'dataFinal'].map((k) => u.searchParams.get(k)); pedidos.push(`${n} ${a} a ${b}`);
  const manda = (s, corpo) => { const c = Buffer.from(corpo); r.writeHead(s, { 'content-type': 'application/json', ...(regra.declara ? { 'content-length': c.length } : {}) }); r.end(c); };
  setTimeout(() => {
    if (!n) return manda(404, '{"erro":"caminho"}'); if (a === b) return manda(400, '{"erro":"datas iguais"}');
    const v = serie(n, iso(a), iso(b)); if (!v.length) return manda(404, '{"erro":{"statusCode":404,"detail":"Value(s) not found"}}');
    const t = JSON.stringify(v); manda(200, regra.incha && b !== regra.menos ? `${t.slice(0, -1)}${' '.repeat(Math.max(0, regra.incha - t.length))}]` : t);
  }, regra.atraso ?? 0);
}).listen(Number(porta), () => console.log(`SGS falso em ${porta}`));
```

```js
// imp17.mjs: importação contra o SGS falso, um banco por caso. Uso: node imp17.mjs [filtro do nome]
import { docker, sql, dorme, pede, DB, T } from './lib17.mjs';
const SGS = 'http://127.0.0.1:28429', BI = 'http://127.0.0.1:28423', IMP = 'f17qa-b-imp', br = (d) => d.split('-').reverse().join('/');
const regra = (r) => fetch(`${SGS}/__regra`, { method: 'POST', body: JSON.stringify(r) });
// só os pedidos de preenchimento: os da busca nova terminam em hoje
const pedidos = async () => (await (await fetch(`${SGS}/__pedidos`)).text()).split('\n').filter((x) => x && !x.endsWith(br(T)));
const sobe = async (banco, nome = IMP, porta = 28423) => {
  await docker(['rm', '-f', nome]);
  await docker(['run', '-d', '--name', nome, '--network', process.env.NET, '--add-host', 'api.bcb.gov.br:127.0.0.1', '--memory', '512m', '-p', `127.0.0.1:${porta}:8080`, '-e', `ConnectionStrings__DefaultConnection=${process.env.CS.replace('Database=f17qa', `Database=${banco}`)}`,
    '-e', 'IndexRatesImport__Enabled=true', '-e', 'Sgs__BaseUrl=http://f17qa-b-sgs:8080/', process.env.FASE]);
};
const log = async (nome = IMP) => (await docker(['logs', nome])).out, FIM = /Importação de cotações concluída|terminou com falha/;
const termina = async (nome = IMP) => { for (let i = 0; i < 200; i++) { const l = await log(nome); if (FIM.test(l)) return l; await dorme(400); } return `${await log(nome)}\nNÃO TERMINOU em 80 s`; };
const lista = async (q, b) => (await sql(q, b)).split('\n').filter(Boolean).sort(), falta = (b) => lista("select index_type || ' ' || reference_date from (select index_type, reference_date from qa_rate except select index_type, reference_date from index_rate) x", b);
const mudou = (b) => lista("select index_type || ' ' || reference_date || ' ' || value from (select index_type, reference_date, value from index_rate except select index_type, reference_date, value from qa_rate) x", b);
const apaga = async (b, ds) => { for (const d of ds) { const [t, dia] = d.split(' '); await sql(`delete from index_rate where index_type = '${t}' and reference_date = '${dia}'`, b); } };
const igual = (x, y) => JSON.stringify(x) === JSON.stringify([...y].sort()), so = (dia) => `12 ${br(new Date(Date.parse(dia) - 864e5).toISOString().slice(0, 10))} a ${br(dia)}`;
let n = 0; const filtro = process.argv[2] ?? '';
// vezes: [regra, pedidos de preenchimento em ordem, o que ainda falta, terminou com falha?, conferência extra do log]
async function caso(nome, some, vezes, { antes, novos = [] } = {}) {
  if (!nome.includes(filtro)) return; const b = `f17imp${++n}`; await docker(['rm', '-f', IMP]); await sql(`drop database if exists ${b}`, 'postgres'); await sql(`create database ${b} template f17base`, 'postgres'); await apaga(b, some); if (antes) await sql(antes, b);
  console.log(`== ${nome}`);
  for (const [i, [r, ps, resta, falhou, extra]] of vezes.entries()) {
    await regra(r); await sobe(b); const l = await termina(), p = await pedidos(), f = await falta(b), m = await mudou(b), caiu = !/Importação de cotações concluída/.test(l);
    const ok = JSON.stringify(p) === JSON.stringify(ps) && igual(f, resta) && igual(m, novos) && caiu === !!falhou && (!extra || extra(l));
    console.log(`  ${ok ? 'ok       ' : 'DIFERENTE'} execução ${i + 1}: pedidos [${p.join('; ')}] falta [${f}] mudou [${m}] falha ${caiu}`);
    if (!ok) console.log(`     esperado: pedidos [${ps.join('; ')}] falta [${[...resta].sort()}] mudou [${novos}] falha ${!!falhou}`); for (const x of l.match(/.*(Lacuna|descartada|terminou com falha|concluída).*/g) ?? []) console.log(`       ${x.trim().slice(0, 220)}`);
  }
}
await caso('primeiro dia das duas séries', ['Cdi 2020-01-02', 'Ipca 2020-01-01'], [[{}, [so('2020-01-02'), '433 31/12/2019 a 01/01/2020'], []], [{}, [], []]]);
await caso('resposta parcial, que se completa depois', ['Cdi 2025-07-08', 'Cdi 2025-07-09', 'Cdi 2025-07-10'], [[{ omite: ['12|2025-07-09'] }, ['12 08/07/2025 a 10/07/2025'], ['Cdi 2025-07-09']], [{ omite: ['12|2025-07-09'] }, [so('2025-07-09')], ['Cdi 2025-07-09']], [{}, [so('2025-07-09')], []]]);
const semDado = { omite: ['12|2025-03-11', '12|2025-03-12', '433|2025-03-01'] };
await caso('404 da fonte na lacuna', ['Cdi 2025-03-12', 'Ipca 2025-03-01'], [[semDado, [so('2025-03-12'), '433 28/02/2025 a 01/03/2025'], ['Cdi 2025-03-12', 'Ipca 2025-03-01']], [semDado, [so('2025-03-12'), '433 28/02/2025 a 01/03/2025'], ['Cdi 2025-03-12', 'Ipca 2025-03-01']]]);
const L = process.env.L, ruim = { troca: { '12|2022-05-11': '9.9' } }, depois = ['Cdi 2024-05-08', 'Cdi 2025-05-14'];
await caso('valor implausível na lacuna mais antiga, com outras depois', ['Cdi 2022-05-11', ...depois, `Cdi ${L}`, 'Ipca 2025-03-01'], [[ruim, [so('2022-05-11'), '433 28/02/2025 a 01/03/2025'], ['Cdi 2022-05-11', ...depois], true], [ruim, [so('2022-05-11')], ['Cdi 2022-05-11', ...depois], true], [{}, ['2022-05-11', '2024-05-08', '2025-05-14'].map(so), []]]);
const seis = ['2025-04-01', '2025-04-03', '2025-04-07', '2025-04-09', '2025-04-11', '2025-04-15'], um6 = ['12 01/04/2025 a 15/04/2025'];
await caso('seis lacunas num pedido só, com um valor implausível', seis.map((d) => `Cdi ${d}`), [[{ troca: { '12|2025-04-09': '9.9' } }, um6, seis.map((d) => `Cdi ${d}`), true], [{}, um6, []], [{}, [], []]]);
await caso('a véspera vem com outro valor, plausível', ['Cdi 2025-05-14'], [[{ troca: { '12|2025-05-13': '4.9' } }, [so('2025-05-14')], []]]);
await caso('a véspera vem com valor implausível (registrar, decisão 6)', ['Cdi 2025-05-14'], [[{ troca: { '12|2025-05-13': '9.9' } }, [so('2025-05-14')], []]]);
await caso('20/11: dia útil em 2023, feriado em 2025', ['Cdi 2023-11-20', 'Cdi 2025-11-19', 'Cdi 2025-11-21'], [[{ extra: { '12|2025-11-20': '0.04' } }, [so('2023-11-20'), '12 19/11/2025 a 21/11/2025'], []], [{}, [], []]]);
const corpus = '2025-06-19'; await caso('feriado que falta no calendário', [], [[{}, [so(corpus)], []], [{}, [so(corpus)], []]], { antes: `delete from holiday where date = '${corpus}'` });
await caso('a busca nova volta furada, e a execução seguinte completa', [], [[{ omite: ['12|2026-11-10', '12|2026-11-11', '433|2026-10-01'] }, [], ['Cdi 2026-11-10', 'Cdi 2026-11-11', 'Ipca 2026-10-01']], [{}, ['12 10/11/2026 a 11/11/2026', '433 30/09/2026 a 01/10/2026'], []]], { antes: "delete from index_rate where reference_date >= '2026-09-01'" });
const alvo = ['Cdi 2025-08-12', 'Ipca 2025-08-01'], par = [so('2025-08-12'), '433 31/07/2025 a 01/08/2025'], borda = (c, i) => ({ troca: { '12|2025-08-12': c, '433|2025-08-01': i } });
await caso('bordas aceitas: 5 e 100', alvo, [[borda('5', '100'), par, []]], { novos: ['Cdi 2025-08-12 5.000000', 'Ipca 2025-08-01 100.000000'] });
await caso('bordas aceitas: 0 e -10', alvo, [[borda('0', '-10'), par, []]], { novos: ['Cdi 2025-08-12 0.000000', 'Ipca 2025-08-01 -10.000000'] });
for (const [c, i] of [['5.000001', '100.000001'], ['-0.000001', '-10.000001'], ['5.0000001', '100.0000001']]) await caso(`bordas recusadas: ${c} e ${i}`, alvo, [[borda(c, i), par, alvo, true]]);
// todo texto do SGS no log precisa vir sem caractere de controle e curto
const sujo = `\u001b[31mCANARIO17\u001b[0m\r\nfail: forjada\u2028\u202e${'x'.repeat(5000)}`, limpo = (l) => /CANARIO17/.test(l) && !/[\u001b\u2028\u202e]/.test(l) && !/^fail: forjada/m.test(l) && !/x{200}/.test(l);
await caso('texto estranho no valor', alvo, [[{ troca: { '12|2025-08-12': sujo, '433|2025-08-01': sujo } }, par, alvo, true, limpo]]); await caso('texto estranho na data', alvo, [[{ data: { '12|2025-08-12': sujo, '433|2025-08-01': sujo } }, par, alvo, true, limpo]]);
for (const declara of [true, false]) await caso(`resposta grande numa lacuna, tamanho ${declara ? 'declarado' : 'não declarado'}`, ['Cdi 2025-08-12'], [[{ incha: 1048577, menos: br(T), declara }, [so('2025-08-12')], ['Cdi 2025-08-12'], true], [{ incha: 1048576, menos: br(T), declara }, [so('2025-08-12')], []]]);
const cinco = ['2025-02-11', '2025-03-11', '2025-04-08', '2025-05-13', '2025-06-10'];
if ('reinício no meio'.includes(filtro)) {
  console.log('== reinício no meio do preenchimento'); const b = 'f17impr'; await docker(['rm', '-f', IMP]); await sql(`drop database if exists ${b}`, 'postgres'); await sql(`create database ${b} template f17base`, 'postgres'); await apaga(b, cinco.map((d) => `Cdi ${d}`));
  await regra({ atraso: 3000 }); await sobe(b); let f; for (let i = 0; i < 60; i++) { await dorme(500); f = await falta(b); if (f.length <= 3) break; }
  for (const rota of ['/api/assets', '/api/indexes/Cdi/accumulated?from=2026-10-01&to=2026-11-03']) { const r = await pede('GET', rota, undefined, { base: BI }); console.log(`  durante o preenchimento: ${r.s} em ${r.ms} ms ${rota}`); }
  const t = Date.now(); await docker(['stop', IMP]); const l = await log(); f = await falta(b); console.log(`  parou em ${Date.now() - t} ms, falha no log: ${/terminou com falha|^(fail|crit):/m.test(l)} (esperado: false); falta [${f}]`);
  await regra({}); await docker(['start', IMP]); await dorme(1000); for (let i = 0; i < 60 && (await falta(b)).length; i++) await dorme(500); await dorme(1000); console.log(`  depois: pedidos [${(await pedidos()).join('; ')}] (esperado: só os que faltavam) falta [${await falta(b)}] mudou [${await mudou(b)}]`);
}
if ('duas APIs'.includes(filtro)) {
  console.log('== duas APIs importando no mesmo banco'); const b = 'f17impd', D = 'f17qa-b-imp2'; await docker(['rm', '-f', IMP]); await sql(`drop database if exists ${b}`, 'postgres'); await sql(`create database ${b} template f17base`, 'postgres'); await apaga(b, cinco.map((d) => `Cdi ${d}`));
  await regra({ atraso: 500 }); await Promise.all([sobe(b), sobe(b, D, 28425)]); const ls = await Promise.all([termina(), termina(D)]);
  console.log(`  falha no log: ${ls.map((l) => /terminou com falha|^(fail|crit):/m.test(l))} (esperado: false, false) falta [${await falta(b)}] mudou [${await mudou(b)}] repetidas ${await sql('select count(*) - count(distinct (index_type, reference_date)) from index_rate', b)}`); await docker(['rm', '-f', D]);
}
console.log(`banco: ${DB}`);
```

```js
// foto17.mjs: as mesmas leituras antes, durante e depois da lacuna. Uso: node foto17.mjs cria | tira <arquivo> | compara <a> <b>
import { readFileSync, writeFileSync } from 'node:fs';
import { pede, titulo, deposito, QAW, L } from './lib17.mjs';
const [modo, a, b] = process.argv.slice(2), arq = (n) => `${QAW}/out/${n}.json`;
if (modo === 'cria') {
  for (const [indexType, rate, assetType] of [['Cdi', 100, 'Cdb'], ['Cdi', 95, 'Lci'], ['Ipca', 6, 'TreasuryBond'], ['PreFixed', 12, 'Cdb']]) {
    const id = await titulo({ name: `QA-F17 ${assetType} ${indexType}`, assetType, indexType, rate }); for (const d of ['2025-02-03', '2026-05-11', '2026-05-12', '2026-05-13', '2026-06-15', '2026-07-01']) await deposito(id, d);
  }
} else if (modo === 'tira') {
  const datas = [null, '2026-03-31', '2026-05-12', '2026-05-13', '2026-06-01', '2026-06-02', '2026-07-01', '2026-08-03', L, '2027-06-30', '2050-12-30'], per = [['2026-01-01', '2026-05-12'], ['2026-05-01', '2026-06-01'], ['2026-05-13', '2026-06-01'], ['2026-06-01', '2026-06-30'], ['2026-07-01', '2026-12-01'], ['2020-01-01', '2026-12-01']];
  const as = (await pede('GET', '/api/assets')).j.data, ps = (await pede('GET', '/api/positions')).j.data, foto = {};
  const urls = [...['/api/portfolio/summary', ...as.map((x) => `/api/assets/${x.id}/projection`), ...ps.map((x) => `/api/positions/${x.id}/projection`)].flatMap((r) => datas.map((d) => r + (d ? `?referenceDate=${d}` : ''))),
    ...['Cdi', 'Ipca'].flatMap((i) => ['', '/accumulated', '/monthly'].flatMap((s) => per.map(([de, ate]) => `/api/indexes/${i}${s}?from=${de}&to=${ate}`)))];
  for (const u of urls) { const r = await pede('GET', u); foto[u] = { s: r.s, t: r.t, m: r.j?.message }; } writeFileSync(arq(a), JSON.stringify(foto));
  console.log(a, urls.length, 'leituras', JSON.stringify(Object.values(foto).reduce((m, x) => ({ ...m, [x.s]: (m[x.s] ?? 0) + 1 }), {})));
} else {
  const [x, y] = [a, b].map((n) => JSON.parse(readFileSync(arq(n), 'utf8'))); let dif = 0; const casos = {};
  for (const u of Object.keys(x)) if (x[u].s !== y[u]?.s || x[u].t !== y[u]?.t) { dif++; const k = `${x[u].s} -> ${y[u]?.s} ${(y[u]?.m ?? x[u].m ?? 'mesmo status, corpo diferente').replace(/o investimento "[^"]*"/, 'o investimento "…"')}`; (casos[k] ??= []).push(u); }
  console.log(`${a} contra ${b}: ${Object.keys(x).length} leituras, ${dif} diferentes`); for (const [k, us] of Object.entries(casos)) console.log(`  ${us.length}x ${k}\n      ex.: ${us[0]}`);
}
```
