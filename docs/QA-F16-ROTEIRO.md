# Roteiro de QA — F16: Mensagens de erro para a pessoa

Roteiro exploratório para o agente `qa-exploratorio`, em duas partes independentes que podem rodar em
paralelo: a Parte A escreve em `docs/QA-F16-parteA.md` e a Parte B em `docs/QA-F16-parteB.md`. O
coordenador consolida em `docs/QA-F16.md`. **Status: aprovado pelo Matheus em 22/12/2026, com as seis propostas de
"Decisões antes de executar", no fim.**

A F16 reescreve a `message` de todo 4xx para uma pessoa leiga, acrescenta `fields` ao envelope (RN-21) e
torna o endereço do SGS configurável (`Sgs:BaseUrl`). Nenhum status, regra ou valor muda. O "usuário" tem
duas caras: a pessoa que lê a frase numa tela do front, sem saber o que é a API, e quem sobe a API com
um SGS falso no ponta a ponta do front.

A pergunta que guia cada cenário: **em que caso a pessoa segue a mensagem e continua sem conseguir, lê
um termo técnico, vê o erro apontado no campo errado, ou recebe um corpo fora do envelope? E em que caso
o endereço do SGS derruba a API, vaza credencial ou deixa a importação presa?**

## O que a validação já provou (não se repete aqui)

A `docs/VALIDACAO-F16.md` (22/12/2026) provou, e este roteiro não refaz como caso próprio:

- 1391 testes, cobertura, Stryker com 95,47% e o `swagger.json` só aditivo contra o `HEAD`;
- o texto exato e os `fields` de cada linha do inventário, por teste automatizado;
- 128 pedidos iguais na fase e no `HEAD`, sem diferença de status nem de `data`;
- ao vivo, com `dotnet run` no Windows: A2, A3, A8, A9, A17, A18, B1, B2, B10, C4 a C7, C11, D3 a D6, o
  429 e a fronteira de 01 e 02/01/2051;
- `Sgs:BaseUrl` ausente, com prefixo e credencial (3 cotações) e com seis valores inválidos.

## O que a validação não cobriu (foco deste roteiro)

- **Obedecer à mensagem.** Só a data da B2 foi testada como ação. Aqui toda data sugerida é seguida até
  o 200, com lacunas em mais de uma série, depósito em fim de semana, no dia da lacuna e no futuro.
- **`fields` como corretor.** Trocar só o que `fields` aponta resolve aquele erro?
- **Nomes estranhos** na frase que cita o investimento, e no log.
- **Mensagens que o smoke não alcançou por HTTP**: A19 (409), B3, B8, B9, C8, C9 e C12 depois da série
  parada, além da D7, que a spec diz não ter rota (o B05 procura uma).
- **Corpo e protocolo fora do comum**: `Accept`, charset, HEAD, OPTIONS, 30 MB, NUL, número gigante.
- **SGS ruim**: 500, HTML, cortado, lento, gotejando, fora do ar, só uma das séries.
- **A imagem Docker da árvore** e `Sgs__BaseUrl` em Linux, onde `/caminho` vira uma URI `file://`.
- **O front atual** recebendo as respostas novas.

## Já conhecido, não é bug

- Com dois valores de **tipo** errado no corpo, só o primeiro é apontado (O-2 da validação).
- `"rate": null` dá "Confira a taxa..." e não "Informe a taxa.".
- O front casa a mensagem pelo prefixo antigo e deixa de mostrar o erro ao lado do campo até a rodada
  dele. O erro aparece no aviso da página.
- 01/01/2051 é aceito como data de referência, embora a mensagem diga "até 31/12/2050" (D-10).
- Pendências herdadas da F12, F14 e F15 no ROADMAP: datas em formato alternativo aceitas, parâmetro
  repetido em que o primeiro vence, `%20Cdi%20` aceito, `indexType` ignorado no `PUT`, título legado
  estourado que derruba o resumo, `to` em 30 ou 31/12/2050 recusado no CDI, 400 ou 414 sem corpo do
  Kestrel para `%00` no caminho e query acima de 16 KB, `fail:` do EF Core antes do 409.
- Os textos do inventário foram aprovados pelo Matheus. "Eu escreveria diferente" não é bug. Frase que
  leva a pessoa a uma ação que não funciona é achado.

## Regras herdadas do agente, adaptadas à fase

- **Caixa-preta primeiro.** `src/` só é aberto para explicar um achado já reproduzido.
- **Tudo reproduzível.** Método, URL, cabeçalhos e corpo exatos, resposta obtida, resposta esperada e a
  fonte. Achado com dado manipulado traz o SQL.
- **Nada é corrigido.** O único arquivo criado no repositório é o relatório da parte. Scripts e saídas
  ficam no scratchpad. Nada de `git add`, `commit`, `checkout`, `stash` ou `worktree`.
- **500 é sempre achado**, mesmo quando a `main` também dá. Nesse caso leva a marca "anterior à fase".
- **Não invente resultado.** O que não rodou é `NÃO EXECUTADO`, com o motivo. O que rodou sem produzir a
  situação (nenhum 409 na disputa, por exemplo) é `NÃO CONCLUSIVO`, nunca `OK`.
- **Leitura leiga.** Em cada mensagem nova que aparecer, responda três perguntas: o que está errado, o
  que eu faço agora, e deu certo quando fiz? Um "não" vira achado, com a severidade da tabela abaixo.

## Ambiente

### O que não pode ser tocado

- Os contêineres `fixedincome-api` (8080), `fixedincome-db` (5432) e `freellmapi-freellmapi-1` (3001),
  com seus volumes e redes. Este roteiro não lê, não reinicia e não chama nenhum deles.
- **`docker compose` é proibido**, aqui e no front: tomaria os nomes acima. Também são proibidos
  `docker system prune`, `volume prune`, `image prune` e qualquer `rm` fora da seção "Limpeza".
- **O Banco Central.** Nenhuma API sobe com a importação ligada sem `Sgs__BaseUrl` no servidor falso. Todo
  contêiner da API leva ainda `--add-host api.bcb.gov.br:127.0.0.1`, para um engano não sair da máquina.
- `../renda-fixa-web` é só leitura: sem `npm`, sem `ng`, sem `playwright test` (que grava em
  `test-results`). O A07 usa o `dist` que já existe e a biblioteca do Playwright já instalada.

### Partes e isolamento

| Contêiner ou processo | Porta em `127.0.0.1` | O que é | Configuração |
|---|---|---|---|
| `qaf16a-db` | 55461 | `postgres:16-alpine`, banco `qaf16` | rede `qaf16a-net` |
| `qaf16a-fase` | 28161 | imagem da árvore | importação desligada, limite 100000 |
| `qaf16a-main` | 28162 | imagem do `HEAD` | idem, mesmo banco |
| processo node | 28163 | `dist` do front com proxy para 28161 | só no A07 |
| `qaf16b-db` | 55462 | `postgres:16-alpine`, bancos `qaf16` e `qaf16i` | rede `qaf16b-net` |
| `qaf16b-fase` | 28171 | imagem da árvore | importação desligada, limite 100000 |
| `qaf16b-main` | 28172 | imagem do `HEAD` | idem, mesmo banco |
| `qaf16b-l30` | 28173 | imagem da árvore | limite padrão (30), ambiente `Production` |
| `qaf16b-imp` | 28174 | imagem da árvore, banco `qaf16i` | **importação ligada, só no SGS falso** |
| `qaf16b-sobe` | nenhuma | efêmero do B01 | importação desligada |
| processo node | 28179 | SGS falso, preso em `127.0.0.1` | B02 e B03 |

- **Imagem da fase:** cada parte monta a sua (`qaf16a-fase:latest`, `qaf16b-fase:latest`) da árvore de
  trabalho. A segunda aproveita o cache da primeira.
- **Imagem da `main`:** `ghcr.io/matheuscardosolazzarini/renda-fixa-api:4a78c1924e4f7742b2d4b613d4d1dc92fce30b08`,
  já baixada, que é o `HEAD` da branch. Serve para dizer se um comportamento é da fase ou anterior.
- **Migrations:** a imagem `<mesmo SHA>-migrator`, também já baixada. A F16 não tem migration.
- **Limite de escritas:** 30 por minuto por padrão. Só `qaf16b-l30` fica com ele. As outras sobem com
  `RateLimiting__WritesPerMinute=100000`.
- Se uma porta estiver ocupada, some 20 às da parte (28181..., 28191...) e registre.

### Preparação (Git Bash, igual nas duas partes, trocando `PARTE`)

`MSYS_NO_PATHCONV=1` é obrigatório: sem ele o Git Bash troca `Sgs__BaseUrl=/caminho` por um caminho do
Windows e o B01 testa outra coisa. Com ele, `node` e `curl -o` só entendem caminho `C:/...` (`$QAW`). Não
há `python`. O estado do shell não passa de um comando para outro: grave o bloco abaixo em
`$QA/funcs.sh` e comece cada comando com `source`.

```bash
export MSYS_NO_PATHCONV=1 PARTE=a                      # b na Parte B
REPO=/c/Users/matheuss/Desktop/renda-fixa/renda-fixa-api
export WEBW=C:/Users/matheuss/Desktop/renda-fixa/renda-fixa-web
QA="<scratchpad da sessão, em /c/...>/qaf16$PARTE"; mkdir -p "$QA"/{js,out}
export QAW="$(cygpath -m "$QA")"
case $PARTE in a) PDB=55461; PF=28161; PM=28162;; b) PDB=55462; PF=28171; PM=28172;; esac
export B=http://127.0.0.1:$PF BM=http://127.0.0.1:$PM
X=qaf16$PARTE; NET=$X-net; DB=$X-db; PG=QaF16Senha123
GHCR=ghcr.io/matheuscardosolazzarini/renda-fixa-api:4a78c1924e4f7742b2d4b613d4d1dc92fce30b08
cs() { echo "Host=$DB;Port=5432;Database=$1;Username=qaf16;Password=$PG"; }
sq() { docker exec $DB psql -U qaf16 -d "${2:-qaf16}" -v ON_ERROR_STOP=1 -tAc "$1"; }
# api <nome> <porta> <imagem> <banco> [-e VAR=valor ...]
api() { local n=$1 p=$2 i=$3 b=$4; shift 4
  docker run -d --name $n --network $NET --add-host api.bcb.gov.br:127.0.0.1 -p 127.0.0.1:$p:8080 \
    -e ConnectionStrings__DefaultConnection="$(cs $b)" "$@" $i >/dev/null
  for _ in $(seq 60); do curl -sf http://127.0.0.1:$p/health >/dev/null && { echo "$n de pé em $p"; return; }; sleep 1; done
  echo "$n NÃO SUBIU"; docker logs --tail 20 $n; }
SEM="-e IndexRatesImport__Enabled=false -e RateLimiting__WritesPerMinute=100000 -e ASPNETCORE_ENVIRONMENT=Development"
antdu() { local d=$(date -d "$1 -1 day" +%F); while [ "$(date -d $d +%u)" -ge 6 ] || grep -qx $d "$QA/out/feriados.txt"; do d=$(date -d "$d -1 day" +%F); done; echo $d; }
proxdu() { local d=$(date -d "$1 +1 day" +%F); while [ "$(date -d $d +%u)" -ge 6 ] || grep -qx $d "$QA/out/feriados.txt"; do d=$(date -d "$d +1 day" +%F); done; echo $d; }
FOTO="select index_type, count(*), min(reference_date), max(reference_date), md5(string_agg(reference_date||':'||value, ',' order by reference_date)) from index_rate group by 1 order by 1"
restaura() { sq "begin; delete from index_rate; insert into index_rate select * from qa_rate; delete from holiday; insert into holiday select * from qa_holiday; commit" >/dev/null; sq "$FOTO"; }
limpa() { sq "begin; delete from position; delete from fixed_income_asset; commit" >/dev/null; }   # só no banco do QA
tira() { sq "delete from index_rate where index_type='$1' and reference_date='$2'"; }                # tira Cdi 2026-05-12
[ -f "$QA/out/feriados.txt" ] && { export T=$(date -u -d '-3 hours' +%F); export L=$(antdu $T); export C=$(proxdu $L); }
```

Depois, uma vez por parte:

```bash
cd "$REPO" && git rev-parse HEAD && git status --short > "$QA/out/git-antes.txt"      # HEAD = 4a78c19..., fase na árvore
git diff | sha256sum | tee "$QA/out/arvore.txt"
docker ps -a --format '{{.Names}} {{.Image}} {{.Ports}}' | grep -v '^qaf16' | sort > "$QA/out/ps-antes.txt"
docker volume ls -q | sort > "$QA/out/volumes-antes.txt"
netstat -ano | grep -E ':(281[67][0-9]|5546[12]) ' | grep -i listen                     # nada da sua parte
docker build -t $X-fase:latest . 2>&1 | tail -5
docker network create $NET
docker run -d --name $DB --network $NET -p 127.0.0.1:$PDB:5432 -e POSTGRES_USER=qaf16 -e POSTGRES_PASSWORD=$PG -e POSTGRES_DB=qaf16 postgres:16-alpine
until docker exec $DB pg_isready -h 127.0.0.1 -U qaf16 >/dev/null 2>&1; do sleep 1; done
docker run --rm --network $NET -e ConnectionStrings__DefaultConnection="$(cs qaf16)" $GHCR-migrator
sq "select date from holiday order by 1" > "$QA/out/feriados.txt"; source "$QA/funcs.sh"; echo "T=$T L=$L C=$C"
sq "insert into index_rate (id, index_type, reference_date, value)
  select gen_random_uuid(), 'Cdi', d::date, round((0.03 + extract(month from d)::int / 1000.0)::numeric, 6)
    from generate_series('2020-01-02'::date, '$L'::date, '1 day') d where extract(isodow from d) < 6 and d::date not in (select date from holiday)
  union all select gen_random_uuid(), 'Ipca', d::date, round((0.05 + ((extract(month from d)::int - 1) % 5) / 10.0)::numeric, 2)
    from generate_series('2020-01-01'::date, date_trunc('month', '$L'::date) - interval '1 month', '1 month') d;
  create table qa_rate as table index_rate; create table qa_holiday as table holiday"
sq "$FOTO" | tee "$QA/out/foto.txt"                                                     # Cdi até L, Ipca até o mês anterior ao de L
api $X-fase $PF $X-fase:latest qaf16 $SEM
api $X-main $PM $GHCR qaf16 $SEM
```

`T` é hoje em Brasília, `L` a última cotação de CDI (dia útil anterior a `T`) e `C` o dia útil seguinte a
`L`. Em 22/12/2026: `T` = `C` = 2026-12-22, `L` = 2026-12-21 e IPCA até 11/2026. As lacunas do roteiro
usam datas fixas (12/05/2026, 19/08/2026 e 06/2026), então ele vale em outro dia. O que depende de `T`
está escrito com o símbolo.

Os scripts estão no fim deste arquivo, na seção "Scripts". Este comando grava todos em `$QA/js`:

```bash
node -e "const f=require('fs');for(const [,c] of f.readFileSync(process.argv[1],'utf8').replace(/\r/g,'').matchAll(/\`\`\`js\n([\s\S]*?)\n\`\`\`/g)){const n=/^\/\/ ([\w-]+\.mjs)/.exec(c)[1];f.writeFileSync(process.argv[2]+'/'+n,c);console.log(n)}" "$(cygpath -m "$REPO")/docs/QA-F16-ROTEIRO.md" "$QAW/js"
```

`lib16.mjs` mostra cada resposta como a pessoa a leria, marca com `!!` o que sai do envelope ou da RN-21
e grava tudo em `out/registro.jsonl`. O verificador dele é próprio, não o `ErrorMessageRules` do projeto.
Para um pedido avulso:

```bash
node -e "import('file:///$QAW/js/lib16.mjs').then(async m => { await m.pede('GET', '/api/indexes/Cdi/accumulated?from=2019-12-31&to=2020-02-01') })"
```

**Se o `docker build` falhar** (sem acesso ao registro da Microsoft ou ao NuGet), copie a árvore para
fora do repositório (`mkdir "$QA/arvore"`) e publique de lá, para as partes não disputarem `obj/`:
`git ls-files -co --exclude-standard | tar -cf - -T - | tar -xf - -C "$QA/arvore"`, depois
`dotnet publish -c Release -o "$QAW/api"` nessa cópia e a API como processo, com `ASPNETCORE_URLS`,
`Host=127.0.0.1;Port=$PDB` e o PID anotado. Nesse caso o B01 fica `NÃO EXECUTADO`.

## Cenários

Cada cenário traz prioridade (P1 a P3) e a fonte da expectativa. "Bom senso" quer dizer que nenhuma regra
escrita cobre o caso. Estados possíveis: `OK`, `BUG`, `RISCO`, `NÃO CONCLUSIVO` e `NÃO EXECUTADO`.

| Severidade | O que entra |
|---|---|
| **alta** | 500 com entrada pela API; status diferente da `main`; valor ou `data` diferente; 409 que deixa depósito duplicado ou fora da vigência; credencial em log ou resposta; importação que trava a API ou grava cotação errada |
| **média** | laço (a data sugerida leva a outra mensagem que devolve a anterior); `fields` aponta campo que não resolve o erro; termo técnico, GUID ou ISO numa `message`; corpo de 4xx da aplicação fora do envelope ou `fields` nulo; texto da pessoa no log; `Sgs:BaseUrl` inválido que sobe |
| **baixa** | texto ou `fields` diferente do inventário sem enganar a pessoa; ação sugerida que não existe na tela; divergência de README, `.http` ou Swagger |

### Parte A — A pessoa que lê a mensagem (`qaf16a`)

#### QA16-A00 — Linha de base [P1]

**Fazer.** Preparação, `sq "$FOTO"`, um `GET /api/assets` na fase e na `main`, e a jornada feliz: um
investimento de cada `indexType` com um depósito em 02/03/2026, projeção sem data e em 30/11/2026, resumo
sem data.
**Esperado.** Tudo 2xx, com `message: null` e `fields: []`. Os valores de `data` são iguais nos dois
endereços, que leem o mesmo banco. *Fonte: RN-21, README "Erros".*

#### QA16-A01 — Jornada de cadastro guiada só pelas mensagens [P1]

Faça o papel de quem não conhece as regras: mande o pedido errado, leia a mensagem, mude **só** os campos
de `fields` e mande de novo. Anote a sequência inteira. Comece com `limpa`.

1. **Investimento.** `POST /api/assets` com `{}`. Preencha o que for pedido, mas com valores ruins: nome
   só com espaços, emissor com 121 letras, `assetType` "Poupanca", `indexType` "Selic", taxa 0 e
   vencimento igual à emissão. Corrija um erro por vez até o 201.
2. **Tetos, com o valor sugerido.** CDI 500,000001 e depois 500; prefixado 101 e depois 100; IPCA 100,01
   e depois 100; 10,1234567 e depois 10,123456. Emissão e vencimento em ordem trocada.
3. **Depósito.** Valor 0, 10,555 e 10000000000000000; data um dia antes da emissão e um dia depois do
   vencimento; depois exatamente na emissão e exatamente no vencimento.
4. **Edição.** Com o depósito feito, `PUT` mudando só a emissão, só o vencimento, os dois, e os dois
   invertidos. Volte as datas e mude só o nome e a taxa.
5. **Exclusão e sumiço.** `DELETE` com depósito; `DELETE` sem depósito; depois `GET`, `PUT`, `DELETE` e
   `POST /api/positions` com o id excluído.

**Esperado.**

- Cada passo muda de mensagem ou chega ao 2xx. Nenhuma volta a uma mensagem já resolvida, e nenhuma
  aponta um campo que já estava certo. *Fonte: RN-21, "os campos do pedido que causaram o erro".*
- No passo 1, `{}` traz todos os campos ausentes juntos, na ordem nome, emissor, tipo, rendimento, taxa,
  emissão, vencimento (`SPEC-F16`, tabela D). Se uma data ausente não for pedida e aparecer como "O
  vencimento precisa ser depois da emissão.", compare com a `main` e registre `RISCO (baixa)`: a pessoa
  não sabe que faltou a data. *Bom senso.*
- Os valores sugeridos são aceitos: 500, 100, 100, 6 casas, emissão e vencimento do próprio
  investimento. *Fonte: RN-05, RN-19 (limites inclusivos).*
- No passo 4, as três mudanças de data dão "Este investimento tem depósitos, então a emissão e o
  vencimento não podem mudar." com `["issueDate","maturityDate"]`. Datas invertidas podem dar a A8 ou a
  A9. Nome e taxa dão 200. *Fonte: RN-06, A8 e A9.*
- No passo 5: A12 com `[]`; 2xx; A18 com `[]` nas rotas com id e `["assetId"]` no depósito.

#### QA16-A02 — Obedecer à data sugerida, em massa [P1]

**Fazer.** `limpa; tira Cdi 2026-05-12; tira Cdi 2026-08-19; tira Ipca 2026-06-01` e
`node "$QAW/js/segue16.mjs" 40 | tee "$QA/out/a02.txt"`. O script cria quatro investimentos com 17
depósitos (dia útil, sábado, feriado, dia e mês da lacuna, futuro, fim do calendário). Em cada projeção e
no resumo, pede 49 datas e obedece à data da mensagem até o 200. No fim, `restaura`.

**Esperado.**

- `LAÇO` = 0 e nenhum `STATUS`. *Fonte: B1, B2, B5, B6 e B7 dizem que a data sugerida serve; B2 e I-1 da
  spec tratam o laço do IPCA.*
- `sem data sugerida` só com a B4 ("precisamos dos últimos 12 meses..."), que não sugere data, ou a B3.
- Até 3 passos para chegar ao 200. Mais que isso é `RISCO (baixa)`, com a sequência. *Bom senso.*
- No resumo, a primeira data sugerida pode esbarrar na lacuna de outro investimento: o segundo passo
  precisa citar o nome do outro.

**Conferir à mão, com o texto exato:** depósito IPCA+ em 20/06/2026 (sábado, no mês que falta) com
`referenceDate=2026-08-03` sugere 20/06/2026, e não 01/06/2026; depósito em CDI no próprio 12/05/2026
sugere 12/05/2026 e dá 200 com rendimento zero.

#### QA16-A03 — Bordas de período em CDI e inflação [P1]

**Fazer.** Cada linha em `/accumulated` e em `/monthly`, na fase, com o status conferido na `main`. Onde
houver sugestão, siga-a. Na linha 9, antes, `tira Cdi 2026-05-12; tira Ipca 2026-06-01`, e `restaura` no fim.

| # | Período | Esperado em `/accumulated` | Fonte |
|---|---|---|---|
| 1 | 2019-12-31 a 2020-02-01 | CDI: "Só temos o CDI a partir de janeiro de 2020."; IPCA: "Só temos a inflação (IPCA) a partir de janeiro de 2020."; `["from"]`. Com `from=2020-01-01`, 200 | C6, C7 |
| 2 | CDI 2020-01-01 a 2020-01-02 | "Não há cotação do CDI em 01/01/2020. Escolha outro período." `["from","to"]`, e não a C6. Até 2020-01-03, 200 | C10, O-1 |
| 3 | 2020-01-01 a 2020-01-01 | CDI: C4; IPCA: 200 com janeiro inteiro | C4, RN-13 |
| 4 | CDI 2026-04-03 a 2026-04-06 (Sexta-feira Santa e fim de semana) | "Não há cotação do CDI entre 03/04/2026 e 05/04/2026. Escolha outro período." | C10: último dia incluído |
| 5 | 2015-06-15 a 2026-12-01 | C5: "Começando em 15/06/2015, a data final vai até 15/06/2025."; seguindo, C6 ou C7; seguindo, 200 | C5 a C7 |
| 6 | 2009-01-01 a 2026-12-01 | C5 com 01/01/2019: a data sugerida nunca funciona. Ver decisão 2 | bom senso |
| 7 | 2020-02-29 a 2030-03-01 | C5 com 28/02/2030; seguindo, 200 com `effectiveTo` cortado | C5, RN-20 |
| 8 | IPCA no mês de `T`, inteiro; IPCA do mês de `T` até o seguinte; CDI de `C` + 7 dias a `C` + 14 | C11 com o nome do mês; C11 com as duas datas; C10 com `to` − 1 dia | C10, C11 |
| 9 | 2026-05-01 a 2026-07-31, com as lacunas | CDI: "Não temos a cotação do CDI de 12/05/2026. Escolha outro período."; IPCA: "Não temos a inflação (IPCA) de junho de 2026. Escolha outro período."; `[]` nos dois | C8, C9 |
| 10 | 2050-12-01 a 2051-02-01 e 2060-01-01 a 2060-02-01 | C10, C11 ou B7. Nunca C6 ou C7: não é período antigo | D-5, bom senso |
| 11 | `from=2026-02-29` sem `to`; sem nenhum dos dois; `to` antes de `from` | "Confira a data inicial: o valor enviado não é válido. Informe a data final."; as duas "Informe"; C3 | D1, D2, C3 |

Em `/monthly`, um período sem nenhuma cotação publicada responde 200 com `months: []` (linhas 8 e 10).
*Fonte: RN-20.* As outras linhas dão a mesma mensagem do `/accumulated`; diferença entre as duas rotas só é
achado se o status também mudar em relação à `main`. Confira ainda `GET /api/indexes/{tipo}`: `from` antes
de 2020 é 200; `Foo`, `1` e `PreFixed` dão a C1 com `["indexType"]`.

#### QA16-A04 — Bordas de calendário no depósito e na projeção [P1]

| # | Investimento prefixado | Pedido | Esperado | Fonte |
|---|---|---|---|---|
| 1 | 15/03/2018 a 01/01/2030 | depósito em 14/03/2018; na data sugerida (15/03/2018); em 31/12/2019; em 01/01/2020 | A16; A17; A17; 201 | A16, A17, RN-08 |
| 2 | 01/01/2015 a 31/12/2019 | depósito em 01/06/2018, depois em 01/01/2020 | A17 e depois A16: as duas se contradizem e nenhuma data serve. Ver decisão 1 | bom senso |
| 3 | 01/01/2049 a 01/01/2060 | depósito em 31/12/2050 e em 01/01/2051 | 201; A17 com `["applicationDate"]` | A17 |
| 4 | o depósito da linha 3 | projeção sem data; em 31/12/2050; em 01/01/2051; em 02/01/2051; em 01/01/2060 | B6 citando 31/12/2050; 200; 200; B7; B7, todos com `["referenceDate"]` nos 400 | B6, B7, D-10 |
| 5 | 29/02/2024 a 29/02/2028 | depósito nas duas pontas; em 2026-02-29 | 201; 201; "Confira a data do depósito: o valor enviado não é válido." | RN-05, D2 |
| 6 | 01/01/2020 a 01/01/2030, depósito em 01/01/2020 | projeção em 31/12/2019; em 0001-01-01; em 9999-12-31 | B5 com 01/01/2020 (B7 também serve); idem; 200, limitada ao vencimento | B5, RN-02 |
| 7 | os das linhas 3 e 6 juntos | resumo em 01/01/2060 | B7 com o nome **do investimento da linha 3**, e não do outro | D-6 |

Nas linhas 1 e 3, repita com um investimento em CDI: a mensagem do depósito não muda com o indexador.

#### QA16-A05 — Banco sem cotações, série curta e série parada [P1]

Crie com `limpa` um investimento de cada indexador, com nomes `QA-F16 Cdi`, `QA-F16 Ipca` e `QA-F16 Pre`,
de 02/01/2025 a 02/01/2030, com depósito em 02/03/2026. Entre estados, `restaura`. Em cada um, peça o
resumo e as três projeções por título, sem data, em `T` e em 2030-01-02, e siga as sugestões.

| Estado | Como criar (`sq`) | Esperado | Fonte |
|---|---|---|---|
| Sem nenhuma cotação | `delete from index_rate` | CDI: B1 com 02/03/2026, que seguida dá 200; IPCA: "Ainda não temos a inflação (IPCA). Tente de novo mais tarde."; prefixado: 200. Resumo: 400 com o nome. `/accumulated`: C12 com `[]`; `/monthly`: 200 vazio | B1, B3, C12, RN-20 |
| Só 11 meses de IPCA | `delete ... where index_type='Ipca' and reference_date < '2026-01-01'` (em dezembro de 2026; em outro mês, ajuste para sobrarem 11) | Sem data e em `T`: "Para estimar a inflação (IPCA) que ainda não saiu, precisamos dos últimos 12 meses, e falta a de dezembro de 2025." com `[]`. No dia 1 do mês de `T`: 200 | B4, README |
| Só 1 mês de IPCA | mantenha o último | B2 ou B4, com um mês que falta de verdade | B2, B4 |
| CDI parado há 10 dias úteis | apague o CDI posterior a uma data `P` | `T`: B1 com o dia útil seguinte a `P`; sem data: 200. Depósito novo cinco dias úteis depois de `P`: projeção sem data dá B6; na data dele, 200; um dia útil depois, B1 com a data do depósito | B1, B6, RN-12 |
| Sem feriados | `delete from holiday` | "Não conseguimos concluir agora, porque falta o calendário de feriados. Tente de novo mais tarde." no `POST /api/positions`, nas projeções, no resumo e em `/accumulated` de CDI, com `[]`. O nome na frente é opcional. O IPCA também dá 400 (herdado, F15 B09b) | B9 |
| Resultado grande demais | `update fixed_income_asset set rate = 999999, maturity_date = '2050-12-31' where name = 'QA-F16 Pre'` e projeção em 2050-12-01 | "O resultado é grande demais para ser calculado." com `[]`; nas rotas de resumo e título, com o nome | B8, D-6 |

Em nenhum estado há 500. Registre como a pessoa entende "Escolha uma data até esse dia" quando o dia é o do
próprio depósito: a única data que serve dá rendimento zero (`RISCO (baixa)`, bom senso).

#### QA16-A06 — Nome estranho na mensagem e no log [P1]

**Fazer.** `limpa; tira Cdi 2026-05-12; node "$QAW/js/nomes16.mjs"`: 15 nomes com aspas, quebra de linha,
cor de terminal, HTML, emoji composto, texto invertido, `{0}`, frase que imita a mensagem, termos técnicos,
120 caracteres e espaços nas pontas. Depois:

```bash
docker logs $X-fase > "$QA/out/log-a06.txt" 2>&1
grep -c CANARIO16 "$QA/out/log-a06.txt"; grep -c '^fail:' "$QA/out/log-a06.txt"      # 0 e 0
grep 'Resposta 400' "$QA/out/log-a06.txt" | tail -3                                 # id do depósito e data em ISO, sem o nome
```

Repita com dois investimentos de **mesmo nome**, um com lacuna no resumo, e registre se a pessoa consegue
saber qual é (observação, sem severidade).

**Esperado.** Cada linha `ok`: a mensagem traz o nome salvo, igual caractere por caractere, e o JSON é
válido. `{0}` e `%s` saem como texto. O verificador não acusa o nome. No log, nenhum nome: a D-3 diz "nunca
texto digitado pela pessoa, que permitiria forjar linha de log". Nome com quebra de linha pode ser aceito ou
recusado com a A1; se aceito, a `message` sai com a quebra (`RISCO (baixa)`, bom senso). Nome que o cadastro
recusa sai com `["name"]`, nunca 500.

#### QA16-A07 — O front atual recebendo a API da fase [P2]

**Fazer.** Confira que o `dist` é do código atual: `git -C "$WEBW" log --oneline b55bb98..HEAD -- src` só
deve listar mudança de teste. Suba o servidor estático, que só lê o repositório do front, e abra as telas:

```bash
node "$WEBW/scripts/serve-static.mjs" "$WEBW/dist/renda-fixa-web/browser" 28163 --spa --proxy http://127.0.0.1:28161 > "$QA/out/front.log" 2>&1 & echo $! > "$QA/out/front.pid"
F=http://127.0.0.1:28163 node "$QAW/js/front16.mjs" /inicio "$QAW/out/inicio.png"
```

| Situação | Tela | O que olhar |
|---|---|---|
| tudo certo, com os três investimentos do A05 | `/inicio`, `/investimentos`, `/investimentos/{id}`, `/depositos`, `/cdi-e-inflacao` | `fields` no sucesso não quebra nada: valores na tela, nenhum `ERRO DE PÁGINA` |
| lacuna de CDI, nome `QA-<img src=x onerror=alert(16)>` | `/inicio` e `/investimentos/{id}?data=2026-06-30` | a mensagem inteira, com o nome como texto; nenhum `DIÁLOGO` |
| investimento que vence em 2060 | `/investimentos/{id}` | o quadro do vencimento recebe a B7, "Escolha outra data": existe data para escolher ali? |
| sem cotações | `/cdi-e-inflacao` e `/inicio` | C12 nos dois cartões; a B1 em `/inicio` sugere uma data: há onde escolher? |
| investimento com depósito | `/investimentos/{id}/editar`, mudar o vencimento e salvar (adapte o `front16.mjs`) | a A9 aparece no aviso da página, e o que foi digitado continua lá |

**Esperado.** Nenhuma tela quebra e toda mensagem de 400 aparece inteira. *Fonte: README do front e
`write-error-message.ts`; ROADMAP, "Cuidado com o front".* Erro fora do lado do campo é o já conhecido.
Mensagem que manda escolher data onde não há seletor é `RISCO (baixa)` para a rodada do front (decisão 3).
Pare o servidor pelo PID (`kill $(cat "$QA/out/front.pid")`).

#### QA16-A08 — README, `.http` e varredura final [P2]

**Fazer.** Confira frase por frase a seção "Erros" do README e o parágrafo do `Sgs:BaseUrl` contra o que as
partes viram, e rode os dois pedidos de erro novos do `FixedIncome.Api.http` (RN-06 e taxa zero) com os
corpos de lá. No fim, `node "$QAW/js/varre16.mjs"` e a leitura do log inteiro.
**Esperado.** Nenhuma linha `!!`. Cada mensagem distinta existe no inventário da `SPEC-F16`. Para cada
`Resposta {status}: {detalhe}` do log, o detalhe não está na resposta. *Fonte: README, D-3.*

### Parte B — O protocolo e quem sobe a API (`qaf16b`)

#### QA16-B00 — Imagem da árvore e linha de base [P1]

**Fazer.** Preparação com `PARTE=b`. Crie os títulos e depósitos do A00 nesta pilha. Depois:

```bash
docker image inspect $X-fase:latest --format '{{.Config.User}} {{.Config.ExposedPorts}} {{.Size}}'
docker image inspect $GHCR --format '{{.Config.User}} {{.Config.ExposedPorts}} {{.Size}}'
docker run --rm --entrypoint ls $X-fase:latest /app | grep -i appsettings               # sem appsettings.Development.json
```

**Esperado.** O build passa com o restore travado. Usuário, porta e tamanho parecidos com os da `main`. Em
contêiner Linux, a mensagem sai com acento e mês em português ("Só temos o CDI a partir de janeiro de
2020."), e o log também mostra os acentos certos. *Fonte: Dockerfile, D-4.*

#### QA16-B01 — `Sgs__BaseUrl` ao subir, em Linux [P1]

```bash
sobe() { docker run -d --name qaf16b-sobe --network $NET --add-host api.bcb.gov.br:127.0.0.1 -e ConnectionStrings__DefaultConnection="$(cs qaf16)" \
    -e IndexRatesImport__Enabled=false -e "Sgs__BaseUrl=$1" $X-fase:latest >/dev/null
  for _ in $(seq 8); do [ "$(docker inspect -f '{{.State.Running}}' qaf16b-sobe)" = false ] && break; sleep 1; done
  echo "[$1] $(docker inspect -f 'rodando={{.State.Running}} exit={{.State.ExitCode}}' qaf16b-sobe)"; docker logs qaf16b-sobe 2>&1 | head -4
  docker rm -f qaf16b-sobe >/dev/null; }
for v in '' ' ' /caminho //servidor/x file:///etc/passwd abc localhost:28179 api.bcb.gov.br ftp://u:CANARIO-URL@x http:// http://h:99999 \
  HTTP://sgs.invalid 'http://sgs.invalid/a?t=CANARIO-URL#f' https://sgs.invalid; do sobe "$v"; done
```

**Esperado.** Os 11 primeiros terminam com exit 1 e **só** a linha "Configuração inválida para Sgs:BaseUrl:
informe uma URL absoluta http ou https.", sem pilha e sem repetir o valor. Os três últimos sobem. `/caminho`
é o que a validação não podia ver no Windows. *Fonte: D-9, README, decisão "Endereço do SGS".*

#### QA16-B02 — Importação completa de um SGS falso [P1]

```bash
docker exec $DB createdb -U qaf16 qaf16i
docker run --rm --network $NET -e ConnectionStrings__DefaultConnection="$(cs qaf16i)" $GHCR-migrator
node "$QAW/js/sgs-falso.mjs" 28179 "$QAW/out/feriados.txt" $L "$QAW/out/sgs.log" > "$QA/out/sgs-saida.txt" 2>&1 & echo $! > "$QA/out/sgs.pid"
docker run --rm alpine:3.21 wget -qO- 'http://host.docker.internal:28179/__modo?m=normal'      # imprime: normal
api qaf16b-imp 28174 $X-fase:latest qaf16i -e IndexRatesImport__Enabled=true -e RateLimiting__WritesPerMinute=100000 \
  -e "Sgs__BaseUrl=http://usuario:CANARIO-URL@host.docker.internal:28179/prefixo/sgs?token=CANARIO-URL"
```

Se o `wget` não alcançar o host, B02 e B03 ficam `NÃO EXECUTADO`: não abra o servidor falso para a rede.
Espere "Importação de cotações concluída" no log e compare `sq "$FOTO" qaf16i` com `$QA/out/foto.txt`.
Depois crie nela um investimento em CDI e um em IPCA, com depósito em 02/03/2026, e peça resumo,
`/accumulated` e `/monthly`. Por fim, `docker restart qaf16b-imp`.

**Esperado.**

- As fotos são **idênticas**, com o mesmo md5: a série toda foi gravada como o servidor mandou.
- Todos os pedidos em `sgs.log` começam por `/prefixo/sgs/dados/serie/`, com `auth: null` e sem `token`.
- `docker logs qaf16b-imp 2>&1 | grep -c CANARIO-URL` dá 0. O endereço no log é o do servidor falso, nunca
  `api.bcb.gov.br`.
- Projeções e resumo dão 200. No reinício, só o período que falta é pedido e nada é duplicado.

*Fonte: D-9, ROADMAP (critério do `Sgs:BaseUrl`), spec "Importação das cotações".*

#### QA16-B03 — SGS com defeito [P1]

```bash
importa() { curl -s "http://127.0.0.1:28179/__modo?m=$1"; echo; sq 'delete from index_rate' qaf16i; INI=$(date -u +%FT%TZ); docker restart qaf16b-imp >/dev/null
  for i in $(seq 150); do docker logs --since "$INI" qaf16b-imp 2>&1 | grep -qE 'Importação de cotações concluída|terminou com falha' && break; sleep 1; done
  docker logs --since "$INI" qaf16b-imp > "$QA/out/imp-$1.txt" 2>&1; echo "$1: ${i}s"; grep -E 'Importa|importa|falha' "$QA/out/imp-$1.txt" | head -6; sq "$FOTO" qaf16i; }
importa 500      # depois html, cortado, forma, ipca500, lento1, lento, gotejando, desvio e normal
```

Rode um modo por comando, em segundo plano: os lentos passam de um minuto. Durante `lento` e `gotejando`, peça `GET /health`, `GET /api/assets`, `/accumulated` de
CDI e de IPCA e um cadastro. Para "fora do ar", pare o servidor falso pelo PID, rode `importa` sem trocar
o modo (ignore a falha do `curl`), suba-o de novo em `normal` e reinicie a API.

| Modo | Esperado |
|---|---|
| `500`, `html`, `cortado`, fora do ar | 4 tentativas por série no `sgs.log` (fora do ar, no log da API), falha registrada, 0 linhas gravadas, API de pé |
| `forma` (JSON válido com data 32/13/2026) | falha registrada, 0 linhas. Nenhuma cotação inventada |
| `ipca500` | CDI inteiro gravado; IPCA vazio, e a pessoa lê "Ainda não temos a inflação (IPCA). Tente de novo mais tarde." |
| `lento1` | a primeira tentativa estoura o tempo e a segunda grava tudo |
| `lento`, `gotejando` | desiste em até 150 s, sem prender a API: as leituras respondem na hora e `/accumulated` dá a C12 |
| `desvio` (302 para outro caminho) | importa ou falha de forma limpa. Registre qual; sem regra escrita |
| volta ao `normal` | tudo gravado, foto igual à do B02 |

Em todos: `CANARIO-URL` 0 vezes nos `imp-*.txt`, e nenhuma resposta da API cita o SGS, o endereço ou o corpo
dele. O corpo do SGS (`CANARIO-SGS`) e o endereço sem credencial podem aparecer no log, que é de quem opera.
*Fonte: SPEC-F7 P7, spec "Importação das cotações", D-9, C12.*

#### QA16-B04 — Erros fora do controller: conteúdo, método e rota [P1]

**Fazer.** `node "$QAW/js/dif16.mjs" "$QAW/js/protocolo.mjs" | tee "$QA/out/b04.txt"`: 48 pedidos na fase e na
`main`, com `Accept` e `Content-Type` estranhos, corpo em latin1, rotas inexistentes, métodos
trocados, `HEAD`, `OPTIONS` e método inventado. Nenhum grava dado.

**Esperado.**

- Nenhuma linha com `≠`: mesmo status, `Content-Type` e `Allow` da `main`. *Fonte: RN-21, "Os status não
  mudam".*
- `Accept` não muda a resposta: 400 com "A taxa precisa ser maior que zero." em JSON.
- 404 com a D4, 405 com a D5 e `Allow`, 415 com a D6, todos no envelope, com `fields: []`. `/api/assets/abc`
  é 404 ou 400 com "Confira o código: o valor enviado não é válido." e `["id"]`.
- Latin1 declarado como utf-8 dá a D3 ou a A3, nunca 500. Latin1 declarado certo dá a A3 ou a D6.
- `HEAD` sem corpo. `/health` fora do envelope no sucesso (spec). `Accept-Language: en-US` continua em
  português.
- Corpo vazio só quando o Kestrel recusa antes da aplicação (método inventado, por exemplo): observação.

#### QA16-B05 — Corpo enorme e corpo cortado [P1]

```bash
node -e "const f=require('fs');for(const [n,t] of [['g29',29e6],['g31',31e6]])f.writeFileSync(process.argv[1]+'/'+n+'.json',JSON.stringify({name:'CANARIO16'+'x'.repeat(t),issuer:'QA',assetType:'Cdb',indexType:'PreFixed',rate:10,issueDate:'2025-01-02',maturityDate:'2030-01-02'}))" "$QAW/out"
for b in $B $BM; do for g in g29 g31; do for e in 'Expect: 100-continue' 'Expect:' 'Transfer-Encoding: chunked'; do echo "== $b $g $e"
  curl -s -i -m 60 -H 'Content-Type: application/json' -H "$e" --data-binary "@$QAW/out/$g.json" $b/api/assets | head -c 700; echo; done; done; done
```

Mande também um pedido com `Content-Length` maior que o corpo e feche a conexão (`node:net`), e confira no
log o que ficou registrado.

**Esperado.** 29 MB: 400 com a A1 e `["name"]`. 31 MB passa do limite padrão do Kestrel (30.000.000 bytes):
um 4xx no envelope, 413 com a D7 ("Não foi possível concluir o pedido.") ou 400 com a D3, e o mesmo status da
`main`. 500 é `BUG (alta)`, com a marca "anterior à fase" se a `main` também der. Conexão encerrada sem
resposta com `Expect:` vazio é `NÃO CONCLUSIVO`: vale o caso com `100-continue`. O log não traz `CANARIO16`
nem o corpo. *Fonte: RN-21 (toda resposta 4xx), D7; o 413 em si é bom senso (decisão 4).*

#### QA16-B06 — Valores adversários no JSON [P1]

**Fazer.** Crie um investimento prefixado de 02/01/2025 a 02/01/2030, exporte o id em `ATIVO` e rode
`node "$QAW/js/dif16.mjs" "$QAW/js/valores.mjs" | tee "$QA/out/b06.txt"`: um erro por caso, em cada campo, mais
corpos malformados. O que for aceito vira investimento `QA-valor`, só no banco do QA.

**Esperado.**

- Nenhum 500, nem `≠`. Atenção a `\u0000` no nome, que o PostgreSQL não guarda, ao `\ud83d` solto, a
  `1e29` (não cabe no `decimal`), a `1e400` e ao JSON com 200 níveis. *Fonte: regra do 500; bom senso.*
- `fields` traz o campo do caso, com o nome do JSON, mesmo quando o pedido usa `RATE`. Corpo `null`, `[]`,
  `{` ou texto solto dão a D3 com `[]`. *Fonte: D-8, tabela D.*
- Tipo errado dá "Confira {rótulo}: o valor enviado não é válido."; `assetType` e `indexType` desconhecidos
  dão a A10 e a A11, com `["assetType"]` e `["indexType"]`.
- A mensagem nunca repete o valor enviado, nem o de 100 mil letras.
- `1e-30` e `1e-7` dão a A3 ou a A7; as duas ajudam a pessoa.
- 61 emojis no nome: aceito, ou recusado com "até 120 caracteres" embora a pessoa conte 61 (`RISCO
  (baixa)`, bom senso; compare com a `main`).
- `assetId` zerado ou inexistente: A18 com `["assetId"]`. `referenceDate=` vazio: 200 ou a D2, igual à
  `main`.

#### QA16-B07 — 409 de verdade, com o envelope novo [P1]

**Fazer.** `node "$QAW/js/corrida16.mjs" 40 | tee "$QA/out/b07.txt"`: cinco depósitos juntos, quatro alterações
juntas, mudança de datas contra depósito e exclusão contra depósito. A cada 409 o script abre o investimento
e repete a operação, como a mensagem manda. Depois, a conferência no banco:

```bash
sq "select count(*) from position p join fixed_income_asset a on a.id = p.asset_id where p.application_date not between a.issue_date and a.maturity_date"   # 0
```

**Esperado.** O 409 traz "Este investimento mudou enquanto você fazia a alteração. Abra-o de novo e repita."
com `[]` e os cinco campos do envelope. Repetir dá 2xx, ou um 400 ou 404 que explica o novo estado (a A9
depois do depósito, a A18 depois da exclusão). Nenhum 500 e nenhum depósito fora da vigência. Leia a frase no
papel de quem só registrou um depósito: ela faz sentido? Zero 409 em todos os grupos é `NÃO CONCLUSIVO`;
aumente as rodadas. *Fonte: RN-06, A19, D-7.*

#### QA16-B08 — 429 e a espera de um minuto [P1]

**Fazer.** `api qaf16b-l30 28173 $X-fase:latest qaf16 -e IndexRatesImport__Enabled=false` e
`B=http://127.0.0.1:28173 node "$QAW/js/limite16.mjs"`. Só este cenário usa a porta 28173.

**Esperado.** O 31º pedido dá 429 com "Foram muitas alterações em pouco tempo. Espere um minuto e tente de
novo.", `[]`, envelope completo e `Retry-After`. Com o limite esgotado, `POST`, `PUT`, `DELETE` e `PATCH` dão
429 no envelope, ou 404 e 405 com a D4 e a D5 nas rotas que não existem. `GET`, `HEAD` e `/health` seguem
normais. Depois da espera, o pedido volta a dar 400: a instrução da mensagem funciona. *Fonte: D8, spec
"Limite de escritas", README.*

#### QA16-B09 — Banco fora do ar [P2]

**Fazer.** `docker stop -t 1 qaf16b-db` (só este contêiner). Peça `GET /api/assets`, o resumo, `/accumulated`,
um `POST` válido, um `POST` com taxa zero e `/health`, na fase e na `main`. Depois `docker start qaf16b-db` e
os mesmos pedidos.
**Esperado.** 5xx no envelope de cinco campos, com `fields: []`, mensagem sem host, senha, pilha ou nome de
tabela, e status igual ao da `main`. A taxa zero continua 400, porque não precisa do banco. Tudo volta sem
reiniciar a API. O detalhe está no log, sem a senha. *Fonte: README, "Toda resposta usa o mesmo envelope". O
texto do 5xx está fora do escopo da fase.*

#### QA16-B10 — Varredura final [P1]

**Fazer.** `node "$QAW/js/varre16.mjs"` e, nos logs de `qaf16b-fase`, `qaf16b-l30` e `qaf16b-imp`, conte
`CANARIO`, `$PG`, `Password=` e linhas `fail:`.
**Esperado.** `!!` só nos casos já registrados acima. `CANARIO16`, `CANARIO-URL` e a senha com 0. Cada
`fail:` tem explicação: B03, B07 (EF Core, herdado da F14) e B09. *Fonte: D-3, D-9.*

## O que pode rodar em paralelo

As duas partes são independentes do começo ao fim: banco, rede, portas, imagem e arquivos próprios. Dentro
de cada parte, um cenário por vez, porque eles mudam cotações e carteira. O B02 vem antes do B03, e o A08 e
o B10 são os últimos.

## Fora deste roteiro

- O que a validação provou, os cálculos (RN-01 a RN-20) e a regressão ampla contra a `main`.
- `docker compose`, o banco do Compose e qualquer chamada ao Banco Central.
- Mudanças no front e o ponta a ponta dele, que importa do Banco Central.
- Valor máximo do depósito por causa da precisão do JSON e texto de 5xx, fora do escopo da fase.
- CI, PR e imagem publicada: dependem de commit.

## Limpeza ao fim

Cada parte remove só o que criou, com o seu `funcs.sh`:

```bash
for p in front sgs; do [ -f "$QA/out/$p.pid" ] && kill "$(cat "$QA/out/$p.pid")" 2>/dev/null; done
docker ps -a --format '{{.Names}}' | grep "^$X-" | grep -v "^$DB$" | xargs -r docker rm -f
docker rm -f -v $DB                                                   # -v: só o volume anônimo deste contêiner
docker network rm $NET; docker rmi $X-fase:latest
docker ps -a --format '{{.Names}} {{.Image}} {{.Ports}}' | grep -v '^qaf16' | sort | diff - "$QA/out/ps-antes.txt" && echo "contêineres alheios iguais"
docker volume ls -q | sort | diff - "$QA/out/volumes-antes.txt"          # a outra parte pode ter um volume a mais
cd "$REPO" && git status --short | diff - "$QA/out/git-antes.txt"; git diff | sha256sum | diff - "$QA/out/arvore.txt" && echo "árvore igual"
```

As imagens do GHCR ficam: já existiam. Em "Dados criados", o relatório diz que os investimentos `QA-F16*` e
`QA-*` só existiram nos bancos do QA, removidos com os contêineres, e lista o que não saiu.

## Decisões antes de executar

Classificação proposta para o que nenhuma regra resolve. Sem resposta, o QA usa a proposta.

1. **Investimento inteiro antes de 2020** (A04, linha 2). A A16 pede data entre 2015 e 2019 e a A17 entre
   2020 e 2050: nenhuma serve, e a pessoa não tem como saber. Proposta: `RISCO (baixa)`.
2. **C5 que sugere data antes de 2020** (A03, linhas 5 e 6). "A data final vai até 01/01/2019" leva a outro
   erro. O texto foi aprovado. Proposta: `RISCO (baixa)`.
3. **"Escolha uma data" onde a tela não tem data** (A07). É da API ou da rodada do front? Proposta:
   `RISCO (baixa)`, anotado para o front.
4. **Corpo acima de 30 MB** (B05). A spec diz que nenhuma rota alcança a D7. Proposta: 413 com a D7 ou 400
   com a D3 é `OK`; 500 é `BUG (alta)`, com a marca "anterior à fase" se a `main` também der.
5. **500 anterior à fase** (B05 e B06, como `\u0000` no nome). Bloqueia a F16 ou vira pendência herdada?
   Proposta: registrar como `BUG (alta)`, anterior à fase, sem bloquear.
6. **Internet no build.** O `docker build` pode baixar imagens base e pacotes NuGet se o cache não bastar.
   Nenhum outro passo sai da máquina. Proposta: autorizado.

## Scripts

Gravados em `$QA/js` pelo comando da preparação. Usam só módulos nativos do Node, fora o `front16.mjs`, que
carrega o Playwright já instalado no front.

```js
// lib16.mjs: faz o pedido, mostra o que a pessoa leria e confere envelope e RN-21 sem usar o verificador do projeto
import { appendFileSync } from 'node:fs';
export const BASE = process.env.B, QAW = process.env.QAW, REG = process.env.REG ?? `${QAW}/out/registro.jsonl`;
const CAMPOS = ['name', 'issuer', 'assetType', 'indexType', 'rate', 'issueDate', 'maturityDate', 'assetId',
  'investedAmount', 'applicationDate', 'referenceDate', 'from', 'to', 'id'];
const REGRAS = [
  [/[0-9a-f]{8}-?[0-9a-f]{4}-?[0-9a-f]{4}/i, 'GUID'], [/\b\d{4}-\d{2}(-\d{2})?\b/, 'data em ISO'],
  [/\b(Cdi|Ipca|PreFixed|Cdb|Lci|Lca|TreasuryBond|Rate|Name|Issuer|From|To|Id|rate|name|issuer|from|to|id)\b/, 'nome do contrato'],
  [/\b[A-Za-z]+[a-z][A-Z]\w*/, 'identificador composto'], [/\w+:\w+/, 'chave de configuração'],
  [/HTTP|JSON|Exception|Npgsql|null\b|application\//i, 'termo técnico'],
  [/títulos?\b|aportes?\b|posiç|requisiç|indexador|corpo da/i, 'palavra que o front não usa'],
  [/\b(the|field|invalid|required|value|error)\b/i, 'inglês'], [/\s{2,}|\.\.|\{|\}/, 'texto mal montado']];
export function confere(s, j) {
  const p = [];
  if (j === null) return ['corpo fora do envelope'];
  if (Object.keys(j).join() !== 'statusCode,success,message,data,fields') p.push(`chaves: ${Object.keys(j)}`);
  if (j.statusCode !== s) p.push(`statusCode ${j.statusCode}`);
  if (j.success !== s < 400) p.push(`success ${j.success}`);
  if (!Array.isArray(j.fields)) p.push('fields não é lista');
  else if (j.fields.some((f) => !CAMPOS.includes(f)) || new Set(j.fields).size !== j.fields.length) p.push(`fields: ${j.fields}`);
  if (s < 400) { if (j.message !== null || j.fields?.length) p.push('sucesso com message ou fields'); return p; }
  if (j.data !== null) p.push('data não nulo');
  // o nome do investimento é texto da pessoa: sai da conferência
  const m = String(j.message ?? '').replace(/o investimento "[\s\S]*"\./, 'o investimento.');
  if (!m.trim()) p.push('message vazia');
  if (s < 500) for (const [re, nome] of REGRAS) if (re.test(m)) p.push(nome);
  return p;
}
// corpo: objeto vira JSON; string ou Buffer vai como está. headers com valor null tira o cabeçalho padrão
export async function pede(metodo, rota, corpo, { headers = {}, base = BASE, quieto = false } = {}) {
  const h = { ...(corpo === undefined ? {} : { 'content-type': 'application/json' }), ...headers };
  for (const k of Object.keys(h)) if (h[k] === null) delete h[k];
  const body = corpo === undefined ? undefined
    : Buffer.isBuffer(corpo) ? corpo : Buffer.from(typeof corpo === 'string' ? corpo : JSON.stringify(corpo));
  let r;
  try {
    const x = await fetch(base + rota, { method: metodo, headers: h, body, redirect: 'manual' });
    const t = await x.text(); let j = null; try { j = JSON.parse(t); } catch { /* fica null */ }
    if (typeof j !== 'object') j = null;
    r = { s: x.status, ct: x.headers.get('content-type'), h: x.headers, t, j };
  } catch (e) { r = { s: 0, ct: null, h: new Headers(), t: String(e.cause ?? e), j: null }; }
  r.p = r.s === 0 ? ['sem resposta'] : metodo === 'HEAD' || r.s === 204 ? [] : confere(r.s, r.j);
  appendFileSync(REG, JSON.stringify({ base, metodo, rota, h, corpo: body?.toString('utf8').slice(0, 2000), s: r.s, ct: r.ct, message: r.j?.message, fields: r.j?.fields, p: r.p }) + '\n');
  if (!quieto) console.log(`${r.s} ${metodo} ${rota.slice(0, 110)}\n    ${r.j ? `${JSON.stringify(r.j.message)} ${JSON.stringify(r.j.fields)}` : JSON.stringify(r.t.slice(0, 160))}${r.p.length ? `\n    !! ${r.p.join(' | ')}` : ''}`);
  return r;
}
export async function titulo(over = {}) {
  const r = await pede('POST', '/api/assets', { name: 'QA-F16 CDB', issuer: 'QA-Banco', assetType: 'Cdb', indexType: 'PreFixed', rate: 10, issueDate: '2025-01-02', maturityDate: '2030-01-02', ...over }, { quieto: true });
  if (r.s !== 201) throw new Error(`título: ${r.s} ${r.t}`); return r.j.data.id;
}
export async function deposito(assetId, applicationDate, investedAmount = 1000) {
  const r = await pede('POST', '/api/positions', { assetId, investedAmount, applicationDate }, { quieto: true });
  if (r.s !== 201) throw new Error(`depósito: ${r.s} ${r.t}`); return r.j.data.id;
}
```

```js
// segue16.mjs: obedece à data que a mensagem sugere até chegar a 200. Uso: node segue16.mjs [quantas datas]
import { pede, titulo, deposito } from './lib16.mjs';
const iso = (d) => d.split('/').reverse().join('-'), D = '(\\d{2}/\\d{2}/\\d{4})';
export function sugestao(m, pedida) {
  let r;
  if ((r = new RegExp(`Escolha uma data até ${D}\\.$`).exec(m))) return iso(r[1]);
  if ((r = new RegExp(`${D}\\. Escolha uma data (?:até esse|a partir desse) dia\\.$`).exec(m))) return iso(r[1]);
  if ((r = new RegExp(`Só calculamos datas entre ${D} e ${D}\\. Escolha outra data\\.$`).exec(m)))
    return pedida && pedida < iso(r[1]) ? iso(r[1]) : iso(r[2]);
  return null;
}
export async function segue(rota, ref) {
  const passos = [], vistas = new Set([ref ?? 'sem data']);
  for (;;) {
    const r = await pede('GET', rota + (ref ? `?referenceDate=${ref}` : ''), undefined, { quieto: true });
    passos.push(`${ref ?? 'sem data'}: ${r.s} ${r.j?.message ?? ''} ${JSON.stringify(r.j?.fields)}`);
    if (r.s === 200) return { fim: `${passos.length - 1} passo(s)`, passos };
    if (r.s !== 400) return { fim: `STATUS ${r.s}`, passos };
    const s = sugestao(r.j?.message ?? '', ref);
    if (!s) return { fim: 'sem data sugerida', passos };
    if (vistas.has(s)) return { fim: 'LAÇO', passos };
    vistas.add(s); ref = s;
  }
}
if (process.argv[1]?.endsWith('segue16.mjs')) {
  const n = Number(process.argv[2] ?? 40), T = process.env.T, amanha = process.env.C;
  const CART = [ // indexador, taxa, emissão, vencimento, depósitos (dia útil, sábado, feriado, dia e mês da lacuna, futuro)
    ['Cdi', 100, '2025-01-02', '2030-01-02', ['2026-03-02', '2026-05-12', '2026-05-16', '2026-06-04', amanha, '2027-03-01']],
    ['Cdi', 120, '2020-01-01', '2060-01-02', ['2020-01-01', '2050-12-30']],
    ['Ipca', 6, '2025-01-02', '2035-01-02', ['2026-04-15', '2026-06-15', '2026-06-20', '2026-08-03', T, '2027-03-01']],
    ['PreFixed', 12, '2020-01-01', '2060-01-02', ['2020-01-01', '2026-04-18', '2050-12-31']]];
  const rotas = ['/api/portfolio/summary'];
  for (const [i, [indexType, rate, issueDate, maturityDate, ds]] of CART.entries()) {
    const id = await titulo({ name: `QA-F16 S${i} ${indexType}`, indexType, rate, issueDate, maturityDate });
    rotas.push(`/api/assets/${id}/projection`);
    for (const d of ds) rotas.push(`/api/positions/${await deposito(id, d)}/projection`);
  }
  let x = 16; const rnd = () => ((x = (x * 48271) % 2147483647) / 2147483647);
  const datas = [undefined, '2019-12-31', '2020-01-01', '2050-12-31', '2051-01-01', '2051-01-02', '2099-12-31', T, amanha,
    ...Array.from({ length: n }, (_, k) => new Date(Date.UTC(k % 2 ? 2026 : 2020 + Math.floor(rnd() * 30), Math.floor(rnd() * 12), 1 + Math.floor(rnd() * 28))).toISOString().slice(0, 10))];
  const placar = {}, exemplos = {};
  for (const rota of rotas) for (const d of datas) {
    const r = await segue(rota, d); placar[r.fim] = (placar[r.fim] ?? 0) + 1;
    (exemplos[r.fim] ??= []).push([rota, ...r.passos]);
  }
  console.log(placar);
  for (const [fim, es] of Object.entries(exemplos)) if (!/^[01] passo/.test(fim)) {
    const tipos = new Map(es.map((e) => [e.at(-1).replace(/^[^ ]+( data)?: /, ''), e]));
    console.log(`== ${fim}: ${es.length}`); for (const e of [...tipos.values()].slice(0, 12)) console.log('  ' + e.join('\n    '));
  }
}
```

```js
// nomes16.mjs: nome estranho citado na mensagem. Pede a lacuna de CDI de 12/05/2026 (o cenário a cria antes)
import { pede, titulo, deposito } from './lib16.mjs';
const NOMES = ['QA-"aspas" e \\barra\\', "QA-' or 1=1 --", 'QA-linha\nfail: CANARIO16 linha forjada', 'QA-\r\ninfo: CANARIO16', 'QA-\u001b[31mCANARIO16\u001b[0m',
  'QA-<img src=x onerror=alert(16)>', 'QA-👩‍👩‍👧‍👦 família 🏦', 'QA-\u202eodartnoc', 'QA-{0} {StatusCode} {Detail} %s ${x}', 'QA-". Escolha uma data até 01/01/2030.',
  'QA-Rate issueDate 2026-05-12 Sgs:BaseUrl', `QA-${'W'.repeat(117)}`, `QA-${'é'.repeat(117)}`, '  QA-espaços  ', 'QA-tab\tfim'];
for (const name of NOMES) {
  let id; try { id = await titulo({ name, indexType: 'Cdi', rate: 100 }); } catch (e) { console.log('RECUSADO', JSON.stringify(name), String(e).slice(0, 200)); continue; }
  await deposito(id, '2026-03-02');
  const salvo = (await pede('GET', `/api/assets/${id}`, undefined, { quieto: true })).j.data.name;
  const r = await pede('GET', `/api/assets/${id}/projection?referenceDate=2026-06-30`, undefined, { quieto: true });
  const esperada = `Não foi possível calcular o investimento "${salvo}". Não temos a cotação do CDI de 12/05/2026. Escolha uma data até esse dia.`;
  console.log(r.s === 400 && r.j.message === esperada && !r.p.length ? 'ok      ' : 'DIFERENTE', salvo === name ? '' : '(nome salvo mudou)', JSON.stringify(r.j?.message), r.p.join());
}
```

```js
// front16.mjs: abre uma tela do front atual e mostra os avisos, o console e as respostas 4xx. Uso: node front16.mjs <rota> <foto.png>
import { createRequire } from 'node:module';
const { chromium } = createRequire(`${process.env.WEBW}/package.json`)('playwright');
const [rota, foto] = process.argv.slice(2), nav = await chromium.launch();
const p = await nav.newPage({ locale: 'pt-BR' });
p.on('console', (m) => m.type() === 'error' && console.log('console:', m.text().slice(0, 200)));
p.on('pageerror', (e) => console.log('ERRO DE PÁGINA:', String(e).slice(0, 300)));
p.on('dialog', (d) => { console.log('DIÁLOGO (script do nome rodou?):', d.message()); d.dismiss(); });
p.on('response', async (r) => r.status() >= 400 && console.log(r.status(), r.url(), (await r.text().catch(() => '')).slice(0, 300)));
await p.goto(`${process.env.F}${rota}`, { waitUntil: 'networkidle' });
console.log((await p.locator('main').innerText()).slice(0, 1500));
await p.screenshot({ path: foto, fullPage: true });
await nav.close();
```

```js
// dif16.mjs: o mesmo pedido na fase (B) e na main (BM). Uso: node dif16.mjs <casos.mjs>, que exporta [nome, método, rota, corpo, headers]
import { pathToFileURL } from 'node:url';
import { pede } from './lib16.mjs';
const { default: casos } = await import(pathToFileURL(process.argv[2])); let dif = 0;
for (const [nome, m, rota, corpo, headers] of casos) {
  const f = await pede(m, rota, corpo, { headers, quieto: true }), a = await pede(m, rota, corpo, { headers, quieto: true, base: process.env.BM });
  const igual = f.s === a.s && f.ct === a.ct && f.h.get('allow') === a.h.get('allow'); if (!igual) dif++;
  console.log(`${igual ? '  ' : '≠ '}${nome}: ${f.s}${igual ? '' : ` (main ${a.s} ${a.ct} ${a.h.get('allow')})`} ${f.ct} ${f.h.get('allow') ?? ''}\n     ${f.j ? `${JSON.stringify(f.j.message)} ${JSON.stringify(f.j.fields)}` : JSON.stringify(f.t.slice(0, 120))}${f.p.length ? `\n     !! ${f.p.join(' | ')}` : ''}`);
}
console.log(`${casos.length} casos, ${dif} diferentes da main`);
```

```js
// protocolo.mjs: casos do B04. Corpo sempre recusado (taxa zero), para nada ser gravado
const A = '/api/assets', ruim = JSON.stringify({ name: 'QA-ação', issuer: 'QA', assetType: 'Cdb', indexType: 'PreFixed', rate: 0, issueDate: '2025-01-02', maturityDate: '2030-01-02' });
const id = '11111111-1111-1111-1111-111111111111', tipo = (t) => ({ 'content-type': t });
export default [
  ...['application/xml', 'text/html', 'image/png', 'application/json;q=0', 'lixo', ''].map((a) => [`Accept "${a}"`, 'POST', A, ruim, { accept: a }]),
  ...['application/json; charset=utf-16', 'application/json; charset=lixo', 'text/json', 'application/problem+json', 'text/plain', 'application/xml', 'application/x-www-form-urlencoded', 'multipart/form-data', 'lixo'].map((t) => [`Content-Type ${t}`, 'POST', A, ruim, tipo(t)]),
  ['sem Content-Type', 'POST', A, ruim, { 'content-type': null }], ['latin1 dizendo latin1', 'POST', A, Buffer.from(ruim, 'latin1'), tipo('application/json; charset=iso-8859-1')],
  ['latin1 dizendo utf-8', 'POST', A, Buffer.from(ruim, 'latin1')], ['com BOM', 'POST', A, `\ufeff${ruim}`], ['gzip declarado, sem ser', 'POST', A, ruim, { 'content-encoding': 'gzip' }],
  ...['/', '/api', '/api/', '/api/nada', '/api/assets/', '/API/ASSETS/x', `/api/positions/${id}`, '/api/assets/abc', '/api/assets/abc/projection', '/api/indexes', '/api/indexes/Cdi/yearly', '/favicon.ico', '/api/assets/%2e%2e%2fhealth', '/api/assets/%F0%9F%92%A5', '/health/x'].map((r) => [`GET ${r}`, 'GET', r]),
  ...['PATCH', 'DELETE'].map((m) => [`${m} na coleção`, m, A]), ['PUT no resumo', 'PUT', '/api/portfolio/summary', '{}'], ['POST no /health', 'POST', '/health', '{}'], [`DELETE do depósito`, 'DELETE', `/api/positions/${id}`],
  ...['HEAD', 'OPTIONS'].flatMap((m) => [[`${m} existente`, m, A], [`${m} inexistente`, m, '/api/nada']]), ['preflight', 'OPTIONS', A, undefined, { origin: 'http://x', 'access-control-request-method': 'POST' }],
  ['método inventado', 'LIXO', A], ['idioma en', 'POST', A, ruim, { 'accept-language': 'en-US' }], ['sobrescrita de método', 'POST', `${A}/${id}`, '{}', { 'x-http-method-override': 'DELETE' }]];
```

```js
// valores.mjs: casos do B06, no texto do JSON. Um erro por caso; o que for aceito vira investimento "QA-valor"
const A = '/api/assets', P = '/api/positions', n = {}, base = { name: '"QA-valor"', issuer: '"QA"', assetType: '"Cdb"', indexType: '"PreFixed"', rate: '10', issueDate: '"2025-01-02"', maturityDate: '"2030-01-02"' };
const j = (over = n) => `{${Object.entries({ ...base, ...over }).map(([k, v]) => `"${k}":${v}`).join()}}`, dep = (over) => `{${Object.entries({ assetId: `"${process.env.ATIVO}"`, investedAmount: '10', applicationDate: '"2026-01-05"', ...over }).map(([k, v]) => `"${k}":${v}`).join()}}`;
const c = (campo, vs, rota = A, f = j) => vs.map((v) => [`${campo} = ${v.slice(0, 60)}`, 'POST', rota, f({ [campo]: v })]);
export default [
  ...c('name', ['"QA-\\u0000fim"', '"QA-\\ud83d"', '""', '"   "', '"\\u200b"', '123', '[]', 'null', `"QA-${'a'.repeat(118)}"`, `"${'😀'.repeat(61)}"`]),
  ...c('rate', ['1e-7', '1e-30', '-0', '-1', '100.0000001', '101', '1e28', '1e29', '1e400', '"12"', '"12,5"', 'true', '[]', '""', 'NaN']),
  ...c('issueDate', ['"2026-02-29"', '"31/12/2026"', '"2025-01-02T00:00:00"', '""', '20250102', 'null', '"0001-01-01"']), ...c('maturityDate', ['"9999-12-31"', '"10000-01-01"', '"2025-01-02"']),
  ...c('assetType', ['"Poupanca"', '"cdb"', '1', '"1"', '"Cdb,Lci"', '""', 'null', `"${'x'.repeat(100000)}"`]), ...c('indexType', ['"Selic"', '"cdi"', '"2"', '"Cdi,Ipca"', '""']),
  ...c('assetId', ['"abc"', '""', 'null', '"00000000-0000-0000-0000-000000000000"', '"{11111111-1111-1111-1111-111111111111}"', '1'], P, dep), ...c('investedAmount', ['0', '10.555', '1e16', '1e29', '"10"', 'null'], P, dep),
  ['tudo ausente no investimento', 'POST', A, '{}'], ['tudo ausente no depósito', 'POST', P, '{}'], ['chaves em maiúsculas', 'POST', A, '{"NAME":"QA","RATE":"x"}'],
  ['chave repetida', 'POST', A, j().replace('"rate":10', '"rate":10,"rate":0')], ['campo desconhecido', 'POST', A, j({ lixo: '1' })], ['chave perigosa', 'POST', A, j({ '__proto__x': '1' })],
  ...['null', '1', '"x"', '[]', '[{}]', '{', '{}{}', '// x\n{}', `${'['.repeat(100)}${']'.repeat(100)}`, `{"name":${'{"a":'.repeat(200)}1${'}'.repeat(200)}}`].map((x) => [`corpo ${x.slice(0, 20)}`, 'POST', A, x]),
  ...['abc', '', '2026-02-30', '%00', '2026-05-12&referenceDate=abc'].map((v) => [`referenceDate=${v}`, 'GET', `/api/portfolio/summary?referenceDate=${v}`])];
```

```js
// corrida16.mjs: disputa pelo mesmo investimento. Uso: node corrida16.mjs <rodadas>
import { pede, titulo, deposito } from './lib16.mjs';
const MSG = 'Este investimento mudou enquanto você fazia a alteração. Abra-o de novo e repita.', n = Number(process.argv[2] ?? 30);
const base = { name: 'QA-F16 corrida', issuer: 'QA-Banco', rate: 10, issueDate: '2025-01-02', maturityDate: '2030-01-02' };
const q = { quieto: true };
const OPS = {
  'depósitos x5': (id) => Array.from({ length: 5 }, () => () => pede('POST', '/api/positions', { assetId: id, investedAmount: 10, applicationDate: '2026-01-05' }, q)),
  'alterações x4': (id) => [11, 12, 13, 14].map((rate) => () => pede('PUT', `/api/assets/${id}`, { ...base, rate }, q)),
  'datas contra depósito': (id) => [() => pede('PUT', `/api/assets/${id}`, { ...base, issueDate: '2026-02-02' }, q), () => pede('POST', '/api/positions', { assetId: id, investedAmount: 10, applicationDate: '2026-01-05' }, q)],
  'exclusão contra depósito': (id) => [() => pede('DELETE', `/api/assets/${id}`, undefined, q), () => pede('POST', '/api/positions', { assetId: id, investedAmount: 10, applicationDate: '2026-01-05' }, q)],
};
for (const [nome, monta] of Object.entries(OPS)) {
  const placar = {}, achados = [];
  for (let i = 0; i < n; i++) {
    const id = await titulo(base), ops = monta(id), rs = await Promise.all(ops.map((f) => f()));
    for (const [k, r] of rs.entries()) {
      const chave = `${r.s} ${r.j?.message ?? ''} ${JSON.stringify(r.j?.fields ?? null)}`; placar[chave] = (placar[chave] ?? 0) + 1;
      if (r.p.length) achados.push(`rodada ${i}: ${r.p} ${r.t.slice(0, 200)}`);
      if (r.s !== 409) continue;
      if (r.j?.message !== MSG || r.j?.fields?.length !== 0) achados.push(`rodada ${i}: 409 diferente ${r.t}`);
      // a pessoa obedece: abre de novo e repete
      const g = await pede('GET', `/api/assets/${id}`, undefined, q), v = await ops[k]();
      const c = `  depois do 409: abrir ${g.s}, repetir ${v.s} ${v.j?.message ?? ''}`; placar[c] = (placar[c] ?? 0) + 1;
    }
  }
  console.log(`== ${nome}, ${n} rodadas`, placar, achados.length ? achados.slice(0, 5) : 'sem achados');
}
```

```js
// limite16.mjs: esgota o limite de 30 escritas por minuto com corpo inválido e confere o que passa e o que não passa
import { pede } from './lib16.mjs';
const q = { quieto: true }, espera = (s) => new Promise((r) => setTimeout(r, s * 1000)); let n = 0, r;
do { r = await pede('POST', '/api/assets', {}, q); n++; } while (r.s !== 429 && n < 60);
console.log(`1º 429 no pedido ${n}`, r.ct, 'Retry-After:', r.h.get('retry-after'), r.t, r.p);
for (const [m, rota, corpo] of [['POST', '/api/positions', {}], ['PUT', '/api/assets/abc', {}], ['DELETE', '/api/assets/11111111-1111-1111-1111-111111111111'], ['PATCH', '/api/assets', {}],
  ['POST', '/api/nada', {}], ['POST', '/health'], ['GET', '/api/assets'], ['GET', '/api/nada'], ['GET', '/api/portfolio/summary'], ['GET', '/health'], ['HEAD', '/api/assets'], ['OPTIONS', '/api/assets']]) await pede(m, rota, corpo);
const s = Number(r.h.get('retry-after') ?? 60); console.log(`esperando ${s} s, como a mensagem pede`); await espera(s + 1);
await pede('POST', '/api/assets', {});
```

```js
// sgs-falso.mjs: servidor no papel do SGS, só em 127.0.0.1. Uso: node sgs-falso.mjs <porta> <feriados.txt> <última cotação> <log>
import { createServer } from 'node:http';
import { appendFileSync, readFileSync } from 'node:fs';
const [porta, arq, ultima, log] = process.argv.slice(2), feriados = new Set(readFileSync(arq, 'utf8').split(/\s+/));
const br = (d) => d.toISOString().slice(0, 10).split('-').reverse().join('/'), iso = (t) => t.split('/').reverse().join('-');
let modo = 'normal', vistos = {};
function serie(n, de, ate) {
  const v = [];
  for (let d = new Date(`${de}T00:00:00Z`), fim = ate < ultima ? ate : ultima; d.toISOString().slice(0, 10) <= fim; d.setUTCDate(d.getUTCDate() + 1)) {
    const dia = d.toISOString().slice(0, 10), mesAtual = dia.slice(0, 7) >= ultima.slice(0, 7);
    if (n === '12' && d.getUTCDay() % 6 && !feriados.has(dia)) v.push({ data: br(d), valor: (0.03 + (d.getUTCMonth() + 1) / 1000).toFixed(6) });
    if (n === '433' && d.getUTCDate() === 1 && !mesAtual) v.push({ data: br(d), valor: (0.05 + (d.getUTCMonth() % 5) / 10).toFixed(2) });
  }
  return v;
}
createServer((q, r) => {
  const u = new URL(q.url, 'http://x');
  if (u.pathname === '/__modo') { modo = u.searchParams.get('m'); vistos = {}; return r.end(modo); }
  appendFileSync(log, JSON.stringify({ hora: new Date().toISOString(), modo, url: q.url, auth: q.headers.authorization ?? null }) + '\n');
  const n = /\/dados\/serie\/bcdata\.sgs\.(\d+)\/dados$/.exec(u.pathname)?.[1];
  const manda = (s, ct, corpo) => { r.writeHead(s, { 'content-type': ct }); r.end(corpo); };
  if (!n) return manda(404, 'text/html', '<html>CANARIO-SGS caminho errado</html>');
  const [a, b] = ['dataInicial', 'dataFinal'].map((k) => iso(u.searchParams.get(k) ?? ''));
  const vez = (vistos[n] = (vistos[n] ?? 0) + 1), dados = serie(n, a, b), json = JSON.stringify(dados);
  const normal = () => a === b ? manda(400, 'application/json', '{"erro":"datas iguais"}')
    : dados.length ? manda(200, 'application/json', json) : manda(404, 'application/json', '{"erro":"Value(s) not found"}');
  if (modo === '500' || (modo === 'ipca500' && n === '433')) return manda(500, 'application/json', '{"erro":"CANARIO-SGS falha"}');
  if (modo === 'html') return manda(200, 'text/html', '<html><body>CANARIO-SGS em manutenção</body></html>');
  if (modo === 'cortado') return manda(200, 'application/json', json.slice(0, json.length / 2));
  if (modo === 'forma') return manda(200, 'application/json', '[{"data":"32/13/2026","valor":"CANARIO-SGS"}]');
  if (modo === 'lento' || (modo === 'lento1' && vez === 1)) return void setTimeout(normal, 60000).unref();
  if (modo === 'gotejando') { r.writeHead(200, { 'content-type': 'application/json' }); const t = setInterval(() => r.write(' '), 1000); return void q.on('close', () => clearInterval(t)); }
  if (modo === 'desvio' && !u.pathname.startsWith('/outro')) { r.writeHead(302, { location: `/outro${u.pathname}${u.search}` }); return r.end(); }
  normal();
}).listen(Number(porta), '127.0.0.1', () => console.log(`SGS falso em ${porta}`));
```

```js
// varre16.mjs: resumo do registro da parte: mensagens distintas da fase, problemas e todo 5xx
import { readFileSync } from 'node:fs';
import { REG } from './lib16.mjs';
const l = readFileSync(REG, 'utf8').trim().split('\n').map(JSON.parse).filter((x) => x.base !== process.env.BM), m = new Map();
for (const x of l.filter((y) => y.s >= 400)) { const k = `${x.s} ${x.message} ${JSON.stringify(x.fields)}`.replace(/o investimento "[\s\S]*"\./, 'o investimento "…".').replace(/\d{2}\/\d{2}\/\d{4}/g, 'dd/mm/aaaa'); m.set(k, (m.get(k) ?? 0) + 1); }
console.log(`${l.length} pedidos, ${m.size} mensagens distintas`); for (const [k, n] of [...m].sort()) console.log(String(n).padStart(5), k);
for (const x of l.filter((y) => y.p.length || y.s >= 500 || y.s === 0)) console.log('!!', x.s, x.metodo, x.rota.slice(0, 100), x.p.join(' | '), x.message);
```
