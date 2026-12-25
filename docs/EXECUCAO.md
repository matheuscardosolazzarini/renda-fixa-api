# Execução

Como subir a API em cada cenário, o que dá para configurar e como usar a imagem publicada. Para a
publicação na AWS, veja [NUVEM-AWS.md](NUVEM-AWS.md); para rodar os testes, [TESTES.md](TESTES.md).

**Índice**

- [Com o app Rende, num comando](#com-o-app-rende-num-comando)
- [A API com Docker, sem instalar o SDK](#a-api-com-docker-sem-instalar-o-sdk)
  - [Entrar e obter o token](#entrar-e-obter-o-token)
  - [Atualizar um ambiente que já existia](#atualizar-um-ambiente-que-já-existia)
- [Localmente, com o SDK](#localmente-com-o-sdk)
  - [Variável de ambiente que sobra no terminal](#variável-de-ambiente-que-sobra-no-terminal)
  - [Requisições de exemplo](#requisições-de-exemplo)
- [Configuração](#configuração)
  - [Login](#login)
  - [Importação de cotações](#importação-de-cotações)
  - [Endereço do SGS](#endereço-do-sgs)
  - [Limite de escritas](#limite-de-escritas)
  - [Limite de leituras](#limite-de-leituras)
  - [Hosts permitidos](#hosts-permitidos)
- [Imagem publicada](#imagem-publicada)
  - [Como a imagem é publicada](#como-a-imagem-é-publicada)
  - [Aplicar as migrations com o bundle](#aplicar-as-migrations-com-o-bundle)
  - [Apagar a carteira antes da migration da F18](#apagar-a-carteira-antes-da-migration-da-f18)
  - [Migration alvo e reversão](#migration-alvo-e-reversão)
  - [Ler um erro do bundle](#ler-um-erro-do-bundle)
  - [Nome do banco](#nome-do-banco)
  - [Rodar a imagem](#rodar-a-imagem)
  - [Ordem de subida](#ordem-de-subida)

## Com o app Rende, num comando

O repositório do front, [renda-fixa-web](https://github.com/matheuscardosolazzarini/renda-fixa-web), tem
um Compose com o PostgreSQL, a migration, esta API e o app. Requer Docker e Git.

```bash
git clone https://github.com/matheuscardosolazzarini/renda-fixa-web.git
cd renda-fixa-web
docker compose up -d
```

O app abre em `http://localhost:8090`, e a API responde na mesma origem, em `/api` e `/health`. A API não
tem porta própria nem Swagger nessa stack. A versão dela é fixada pelo SHA no Compose do front e pode
estar atrás da `main` deste repositório: hoje é uma anterior à F18, que não pede token, porque o app ainda
não tem a tela de entrada. Na primeira vez, a importação das cotações pode levar até 3 minutos.

## A API com Docker, sem instalar o SDK

Requer apenas Docker.

```bash
git clone https://github.com/matheuscardosolazzarini/renda-fixa-api.git
cd renda-fixa-api
docker compose up --build -d
```

Sobem a API, o PostgreSQL dela e o serviço de login, o
[renda-fixa-auth](https://github.com/matheuscardosolazzarini/renda-fixa-auth), com um banco separado. As
imagens do login são baixadas do GHCR, sem login no registro, numa versão fixada pelo SHA no
`docker-compose.yml`.

| Serviço | O que faz | Porta na máquina | Volume |
|---|---|---|---|
| `db` | PostgreSQL da API | `127.0.0.1:5432` | `fixedincome-db-data` |
| `api` | esta API, compilada do código | `127.0.0.1:8080` | |
| `auth-db` | PostgreSQL do login | nenhuma | `auth-db-data` |
| `auth-migrator` | cria as tabelas do login e sai com código 0 | nenhuma | |
| `auth` | serviço de login | `127.0.0.1:8082` | `auth-signing-key` |

O Compose põe o nome do projeto na frente do nome de cada volume (por padrão, `renda-fixa-api_`). Ele liga
no serviço de login o cadastro aberto, a geração da chave de assinatura na primeira partida e a conta de
demonstração. Tudo isso vale só para este ambiente local.

Se o banco da API já tem carteira de antes da F18, a migration abaixo recusa: leia antes
[Atualizar um ambiente que já existia](#atualizar-um-ambiente-que-já-existia).

Aplique a migration da API uma vez. A imagem da API só tem o runtime, sem o SDK, então o `dotnet ef` roda
num contêiner do SDK que compartilha a rede do contêiner do banco (`fixedincome-db`), onde o PostgreSQL
responde em `localhost:5432`, a mesma conexão que o `appsettings.Development.json` já usa.

```bash
docker run --rm --network container:fixedincome-db -v "${PWD}:/src" -w /src \
  mcr.microsoft.com/dotnet/sdk:8.0 \
  sh -c 'dotnet tool restore && dotnet ef database update --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api'
```

Execute-o na raiz do repositório, num terminal bash ou PowerShell (no cmd do Windows, troque
`${PWD}` pelo caminho da pasta). Em PowerShell, escreva o comando numa só linha. A primeira
execução baixa a imagem do SDK e os pacotes, e leva alguns minutos.

No Git Bash do Windows, escreva `MSYS_NO_PATHCONV=1` na frente do comando (`MSYS_NO_PATHCONV=1 docker run ...`):
sem isso, o `/src` vira um caminho do Windows e o contêiner nem começa.

Depois da migration, reinicie a API:

```bash
docker compose restart api
```

A API importa as cotações de CDI e IPCA ao subir, antes de a migration existir, e a importação
falha por falta da tabela. O próximo ciclo só ocorreria 6 horas depois; sem o reinício, a
projeção de CDI e de IPCA+ falha até lá. Os motivos de a migration não rodar na partida estão nas
[decisões técnicas](../README.md#decisões-técnicas) e num comentário do `Program.cs`.

O Swagger fica em `http://localhost:8080/swagger`. As portas do PostgreSQL (5432), da API (8080) e do login
(8082) ficam ligadas somente a `127.0.0.1`. A API não depende do `auth` para subir: enquanto ela não
conseguir ler as chaves dele, as rotas que pedem token respondem 503 a quem manda um token, e as públicas
funcionam.

### Entrar e obter o token

As rotas da carteira pedem um token de acesso, emitido pelo serviço de login (ver
[Autenticação](API.md#autenticação)). A conta de demonstração é `demo@example.com`, com a senha
`rende-demonstracao`. As duas são públicas: estão no `docker-compose.yml`, e qualquer pessoa que leia o
repositório as tem.

No bash:

```bash
TOKEN=$(curl -s -X POST http://localhost:8082/api/auth/login -H "Content-Type: application/json" \
  -d '{"email":"demo@example.com","password":"rende-demonstracao"}' | grep -o '"accessToken":"[^"]*"' | cut -d'"' -f4)
curl -s -H "Authorization: Bearer $TOKEN" http://localhost:8080/api/assets
```

No PowerShell:

```powershell
$login = Invoke-RestMethod -Method Post -Uri http://localhost:8082/api/auth/login -ContentType 'application/json' -Body '{"email":"demo@example.com","password":"rende-demonstracao"}'
$token = $login.data.accessToken
Invoke-RestMethod -Uri http://localhost:8080/api/assets -Headers @{ Authorization = "Bearer $token" }
```

O token vale 15 minutos; depois disso a API responde 401, e é só entrar de novo. No Swagger, o botão
"Authorize" recebe o token sem a palavra `Bearer`.

Cada conta vê só a própria carteira. Para criar outra, chame `POST http://localhost:8082/api/auth/register`
com um `email` e uma `password` de 15 caracteres ou mais. As rotas do login estão no
[contrato dele](https://github.com/matheuscardosolazzarini/renda-fixa-auth/blob/main/docs/API.md).

**Não apague o volume `auth-db-data` de um ambiente com carteira.** As contas criadas depois, inclusive a
de demonstração, nascem com outro id: a carteira antiga continua no banco da API, mas ninguém mais a alcança.
O `docker compose down -v` apaga todos os volumes, o do login e o da API.

### Atualizar um ambiente que já existia

Para quem já rodava este Compose antes da F18, a versão que trouxe o login.

O `docker compose up --build -d` troca a API e acrescenta o login, mas **não migra o banco**. Até a
migration, `/health` e as cotações respondem, um pedido sem token recebe 401, e as rotas da carteira
respondem 500 a quem manda um token.

A migration da F18 não roda enquanto houver investimento ou depósito, porque os que já existem não têm
dono. **Não há como levar a carteira para a versão nova: é preciso apagá-la.** Quem quer guardá-la não
deve atualizar. Se o `up` já foi feito, volte o código ao commit `36a1f78` e rode `docker compose up --build
-d` de novo: sem a migration, o banco continua como estava. O aviso de contêineres órfãos que aparece nessa volta é
esperado: os do login continuam de pé, e `docker stop renda-fixa-api-auth-1 renda-fixa-api-auth-db-1` os para sem
apagar nenhum volume (se o projeto do Compose tiver outro nome, troque o `renda-fixa-api` do começo).

Para atualizar, nesta ordem:

1. `docker compose up --build -d`.
2. Siga [Apagar a carteira antes da migration da F18](#apagar-a-carteira-antes-da-migration-da-f18). Esse
   passo apaga **todos os investimentos e depósitos**, sem volta.
3. Aplique a migration com o comando `docker run` acima.
4. `docker compose restart api`.

## Localmente, com o SDK

Requer .NET 8 SDK e Docker. O `global.json` fixa o SDK 8.0 (aceita 8.0.100 ou um 8.0.x mais novo):
com só o SDK 9 ou 10 instalado, o `dotnet` recusa o projeto em vez de compilar com outra versão.
Os `packages.lock.json` fixam as dependências; restaure em modo bloqueado com
`dotnet restore --locked-mode`. Ao mudar pacotes, rode `dotnet restore` para atualizar e versione
os arquivos de lock.

```bash
docker compose up -d db auth
dotnet tool restore
dotnet ef database update --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api
dotnet run --project src/FixedIncome.Api
```

O `auth` traz junto o `auth-db` e o `auth-migrator`, e o `appsettings.Development.json` já aponta para ele
em `http://localhost:8082`. Sem o `auth`, a API sobe, mas, até ler as chaves dele, as rotas da carteira
respondem 503 a quem manda um token. O token sai dos mesmos comandos de
[Entrar e obter o token](#entrar-e-obter-o-token), com a porta 5124 no lugar da 8080.

O `dotnet tool restore` não é opcional: o `dotnet-ef` está fixado como ferramenta local em
`.config/dotnet-tools.json`, para que a versão usada aqui e no CI seja a mesma. Num banco com carteira de
antes da F18, o `dotnet ef database update` recusa: veja
[Apagar a carteira antes da migration da F18](#apagar-a-carteira-antes-da-migration-da-f18).

### Variável de ambiente que sobra no terminal

Se `ConnectionStrings__DefaultConnection` estiver definida no terminal, ela tem precedência sobre o
`appsettings.Development.json` no `dotnet ef`, no `dotnet run` e no bundle. Uma variável esquecida de
uma sessão anterior faz o `dotnet ef database update` migrar outro banco sem nenhum aviso. Para conferir
sem imprimir a senha e para limpar:

```bash
[ -n "$ConnectionStrings__DefaultConnection" ] && echo definida || echo "não definida"
unset ConnectionStrings__DefaultConnection
```

```powershell
Test-Path Env:ConnectionStrings__DefaultConnection
Remove-Item Env:ConnectionStrings__DefaultConnection
```

Variável vazia ou só com espaços é ignorada pela fábrica do `dotnet ef`, que volta ao arquivo.
A opção `--connection` do `dotnet ef` vence o arquivo.

### Requisições de exemplo

O arquivo `src/FixedIncome.Api/FixedIncome.Api.http` traz requisições de exemplo na ordem
de um fluxo real: entrar com a conta de demonstração, criar título, listar, registrar aporte, projetar,
consolidar. Rode "Entrar" primeiro, contra `http://localhost:8082`: as requisições seguintes usam o token
da resposta. No fim,
consultam-se as cotações de CDI e IPCA e são feitas projeções de um CDB em CDI e de um CDB
IPCA+. A variável de base no topo do arquivo aponta para a porta 5124, a do `dotnet run`; para
a API em Docker (Compose ou imagem publicada, porta 8080), troque o número nessa linha.

As requisições gravam no banco da API para onde a variável aponta. Em 8080, esse banco é o do
Compose, a carteira real: os títulos e aportes do exemplo entram nela. Os títulos criados levam
o prefixo `EXEMPLO-` para serem reconhecidos, mas depois do primeiro aporte não podem ser
removidos (RN-06).

## Configuração

As chaves são as do `appsettings.json`. Em variável de ambiente, o separador é `__`, não `:`.

| Chave | Variável de ambiente | Padrão |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | nenhum; o `appsettings.Development.json` traz a do Compose |
| `IndexRatesImport:Enabled` | `IndexRatesImport__Enabled` | `true` |
| `Sgs:BaseUrl` | `Sgs__BaseUrl` | `https://api.bcb.gov.br/` |
| `RateLimiting:WritesPerMinute` | `RateLimiting__WritesPerMinute` | 30 |
| `RateLimiting:ReadsPerMinute` | `RateLimiting__ReadsPerMinute` | 1200 |
| `Portfolio:MaxPositions` | `Portfolio__MaxPositions` | 1000 |
| `AllowedHosts` | `AllowedHosts` | `localhost;127.0.0.1;[::1];api` |
| `ForwardedHeaders:KnownNetworks` | `ForwardedHeaders__KnownNetworks__0`, `__1`... | vazio: só o loopback |
| `Auth:JwksUrl` | `Auth__JwksUrl` | nenhum; o `appsettings.Development.json` traz `http://localhost:8082/.well-known/jwks.json` |
| `Auth:Issuer` | `Auth__Issuer` | `rende-auth` |
| `Auth:Audience` | `Auth__Audience` | `rende-api` |

Connection string ausente, `Sgs:BaseUrl` inválido, `RateLimiting:WritesPerMinute` ou `RateLimiting:ReadsPerMinute`
que não sejam inteiros positivos, `Portfolio:MaxPositions` que não seja inteiro positivo, `AllowedHosts` vazio
ou ausente, CIDR inválido em `ForwardedHeaders:KnownNetworks`, `Auth:JwksUrl` ausente ou que não seja uma URL
absoluta `http` ou `https` sem usuário e senha, e `Auth:Issuer` ou `Auth:Audience` ausentes ou em branco
impedem a API de subir (exit code 1), com o motivo na saída de erro.

### Login

`Auth:JwksUrl` é o endereço da chave pública do
[renda-fixa-auth](https://github.com/matheuscardosolazzarini/renda-fixa-auth), o
`/.well-known/jwks.json` dele. `Auth:Issuer` e `Auth:Audience` precisam ser iguais a `Jwt:Issuer` e
`Jwt:Audience` do serviço de login. O Compose define `Auth__JwksUrl` como
`http://auth:8080/.well-known/jwks.json`.

- Com `Auth:Issuer` ou `Auth:Audience` errado, todo token do login recebe 401, e um aviso no log da API diz
  qual das duas conferir.
- **Fora da rede do Docker, use `https`, a não ser em `localhost`, na mesma máquina.** A API aceita `http`
  porque dentro da rede do Compose não há TLS. Quem consegue alterar o que passa nesse caminho troca as chaves
  e entra em qualquer conta.
- O serviço de login só responde aos nomes da lista `AllowedHosts` dele, por padrão
  `localhost;127.0.0.1;[::1];auth`. Chamado por outro nome, ele devolve 400, a API não lê as chaves e as
  rotas da carteira dão 503. Acrescente o nome à lista dele.
- A API sobe com o login fora do ar e volta a aceitar os tokens quando ele responde, sem reiniciar. A falha
  de cada busca das chaves vai para o log da API.
- Uma chave retirada do JWKS continua valendo por até 5 minutos ou, se o login caiu, até a primeira busca
  que der certo depois disso. Reiniciar a API limpa o cache.
- Os dois avisos de `DataProtection` no log da partida, no contêiner, são esperados: a API não usa essas chaves.

Os tempos do cache de chaves são fixos no código e estão em [Chaves públicas](API.md#chaves-públicas-rn-24).

### Importação de cotações

A API importa CDI e IPCA do Banco Central ao subir e depois a cada 6 horas (ver
[Indexadores e cotações](API.md#indexadores-e-cotações)). A importação fica ligada por padrão; nos testes
da API fica desligada, para nenhum teste depender da internet.

Para desligá-la, defina `IndexRatesImport:Enabled` como `false`; num `docker run`, acrescente
`-e IndexRatesImport__Enabled=false`. Só `true` (ou a variável ausente) mantém a importação ligada;
qualquer outro valor, como `1` ou `yes`, a desliga, e a API registra no log da partida que a importação
está desligada.

### Endereço do SGS

`Sgs:BaseUrl` existe para o ponta a ponta do front, que aponta para um servidor falso com respostas
gravadas, já que a indisponibilidade do Banco Central derrubaria o CI dele. O valor precisa ser uma URL
absoluta `http` ou `https`. Vazio ou inválido impede a API de subir, mesmo com a importação desligada. A
mensagem de erro não repete o valor, que pode ter credencial.

### Limite de escritas

O limite abrange `POST`, `PUT`, `PATCH` e `DELETE`, por minuto e por IP. O Compose deste repositório
configura 1000 para o uso local, e o `e2e/compose.yml` do front também, para os testes ponta a ponta. Zero,
valor negativo ou não inteiro impede a API de subir. A resposta ao atingir o limite está em
[Erros](API.md#erros).

Atrás do ALB, `X-Forwarded-For` só é aceito de redes em `ForwardedHeaders:KnownNetworks` (na AWS, a CIDR
da VPC). Um CIDR inválido impede a API de subir.

### Limite de leituras

Vale para todo pedido que não é de escrita, por IP. São dois limites, que valem ao mesmo tempo:

- 1200 leituras por minuto por IP. O valor vem de `RateLimiting:ReadsPerMinute`.
- 8 leituras ao mesmo tempo por IP. As que passam do 8 esperam numa fila de 128. Só a que chega com a
  fila cheia recebe 429.

`/health` não tem limite. Atrás de um proxy, o IP é o do proxy, a não ser que
`ForwardedHeaders:KnownNetworks` esteja configurado (veja [Limite de escritas](#limite-de-escritas)).
A resposta ao atingir o limite está em [Erros](API.md#erros).

### Hosts permitidos

A API recusa requisição cujo `Host` não esteja em `AllowedHosts`. A porta não entra na conta. A lista
padrão, `localhost;127.0.0.1;[::1];api`, cobre o `dotnet run`, o Compose deste repositório e o Nginx do
front, que chama a API por `api:8080`.

Um contêiner ou outro serviço que chama a API por outro nome precisa da variável `AllowedHosts` com esse
nome, por exemplo `-e AllowedHosts="localhost;127.0.0.1;[::1];minha-api"`. A variável substitui a lista
padrão inteira, então inclua nela também os nomes que já funcionavam, como `localhost`.

- Os nomes são separados por `;`, sem porta, sem `http://` e sem aspas, numa variável só. Um nome escrito de
  outro jeito não impede a partida, mas a API o recusa.
- A lista é lida na partida: para mudá-la, reinicie a API.
- `*` aceita qualquer host. É o que a tarefa da AWS usa, porque o health check do ALB chega pelo IP da
  tarefa e o cliente chega pelo DNS do ALB. Num endereço público, a lista não protege nada.
- `0.0.0.0` e `[::]` na lista também liberam qualquer host. Não confunda com `[::1]`, o endereço local.
- Lista vazia, só com `;`, ou sem a chave impede a API de subir (exit code 1).
- Host fora da lista recebe 400 sem corpo. O motivo vai para o log da API. Pedido sem nome de host, que navegador
  e Nginx nunca mandam, é aceito.

## Imagem publicada

### Como a imagem é publicada

A cada merge na `main`, o workflow `release.yml` roda o CI e, com ele verde, publica a imagem
da API no GitHub Container Registry, em `ghcr.io/matheuscardosolazzarini/renda-fixa-api`. Antes
de a imagem ser promovida, o próprio workflow a testa:

1. Gera o migration bundle do EF Core e o anexa à execução como artefato `efbundle-<sha>`. O
   artefato fica disponível por 7 dias, e baixá-lo exige login no GitHub.
2. Publica a imagem com a tag do SHA do commit, `ghcr.io/matheuscardosolazzarini/renda-fixa-api:<sha>`.
   Desde a F11, publica também a imagem de migração, `:<sha>-migrator`, montada com o mesmo bundle.
3. Aplica as migrations num PostgreSQL limpo rodando a imagem `<sha>-migrator` baixada do registro.
4. Sobe o serviço de login, na versão que o `docker-compose.yml` fixa, com um banco próprio no mesmo
   PostgreSQL. O passo falha se o arquivo não tiver exatamente um SHA do `renda-fixa-auth`.
5. Sobe a imagem da API baixada do registro, apontando para esse login. A execução só passa se `/health`
   responder 200, `/api/assets` sem token responder 401 e, com o token de uma conta cadastrada na hora,
   200. Esse 200 é o que prova o banco, as migrations e a validação do token.
6. Só depois disso move a tag `latest` para a mesma imagem, e só se o commit ainda for o topo da
   `main` naquele momento. Se a `main` já avançou (num re-run de uma execução antiga, por
   exemplo), o log traz um aviso e `latest` não se move.

Logo, `latest` é a versão aprovada pelo smoke test. A tag do SHA é a candidata: se o smoke
falhar, ela continua no registro, mas `latest` segue apontando para a versão anterior.

O workflow também pode ser disparado à mão (`workflow_dispatch`, pela aba Actions do GitHub), com a
mesma trava do `latest`: só move a tag a partir da `main` e com o commit ainda no topo. Push que só
altera `docs/`, `.md` da raiz, `tests/`, `infra/` ou os workflows de mutação e de infra não dispara o
release.

O pacote nasceu privado no GHCR e hoje é público: o `docker pull` funciona sem login.

### Aplicar as migrations com o bundle

O download do artefato vem compactado em zip. O bundle é um executável linux-x64, então roda em Linux ou
no WSL. Ele lê a connection string pela mesma variável que a API,
`ConnectionStrings__DefaultConnection`. O `--connection` é opcional, mas a variável é obrigatória mesmo
assim, porque a fábrica do contexto a exige. As chaves `Auth:*` não são necessárias para o bundle:

```bash
chmod +x efbundle
ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=fixedincome;Username=fixedincome;Password=fixedincome" ./efbundle
```

Os blocos bash desta seção são para Linux ou WSL. No PowerShell 5.1, `chmod` e `VAR=valor comando`
não existem, e o bundle não roda direto no Windows. Há dois caminhos: abrir o terminal do WSL e
usar o bloco acima, ou executar o bundle num contêiner Linux `runtime-deps`, com a pasta do
`efbundle` montada e a variável passada com `-e`, numa linha só (`host.docker.internal` é o host do
banco a partir do contêiner no Docker Desktop):

```powershell
docker run --rm -v "${PWD}:/work" -w /work -e "ConnectionStrings__DefaultConnection=Host=host.docker.internal;Port=5432;Database=fixedincome;Username=fixedincome;Password=fixedincome" mcr.microsoft.com/dotnet/runtime-deps:8.0 sh -c 'chmod +x ./efbundle && ./efbundle'
```

Para gerar o bundle a partir do código, em vez de baixar o artefato, use o mesmo comando do workflow,
com a saída na pasta atual (`--output efbundle`, em vez de `artifacts/efbundle`), depois de `dotnet tool
restore`:

```bash
dotnet ef migrations bundle --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api --configuration Release --self-contained --target-runtime linux-x64 --output efbundle --force
```

### Apagar a carteira antes da migration da F18

A migration da F18 dá um dono a cada investimento. Os que já existem não têm dono, e ela para, sem alterar nada, se
encontrar algum. O comando abaixo apaga **todos os investimentos e depósitos** do banco. As cotações e os feriados ficam.

Não há como desfazer. Rode na pasta do Compose cujo banco vai ser migrado e confira antes, com a contagem, que é o banco
certo:

```bash
docker compose exec -T db psql -U fixedincome -d fixedincome -c "SELECT (SELECT count(*) FROM fixed_income_asset) AS investimentos, (SELECT count(*) FROM position) AS depositos, (SELECT count(*) FROM index_rate) AS cotacoes, (SELECT count(*) FROM holiday) AS feriados"
```

```bash
docker compose exec -T db psql -1 -v ON_ERROR_STOP=1 -U fixedincome -d fixedincome -c "DELETE FROM position" -c "DELETE FROM fixed_income_asset"
```

As duas linhas servem ao bash e ao PowerShell. O `-1` põe as duas exclusões na mesma transação: ou as duas valem, ou
nenhuma. A saída mostra quantas linhas saíram de cada tabela.

### Migration alvo e reversão

O bundle aceita uma migration como argumento e leva o banco até ela (`./efbundle
20260818070004_InitialCreate`); sem argumento, aplica todas. Um nome que não existe termina com erro
(`The migration '...' was not found`). O argumento `0` reverte todas as migrations, e o bundle não pede
confirmação: `./efbundle 0` remove as tabelas da aplicação, com os dados, e deixa só o histórico de
migrations (`__EFMigrationsHistory`), vazio. Confira o banco apontado pela connection string antes de
rodar.

Voltar só a F18 é `./efbundle 20261208051345_F14AssetConcurrencyToken`, para rodar de novo uma versão
anterior da API. A volta tira a coluna do dono: **as carteiras de todas as contas ficam juntas, e os donos se
perdem**. A versão anterior não pede token e mostra tudo a quem chamar. Para migrar de novo para a F18, é
preciso [apagar todos os investimentos e depósitos](#apagar-a-carteira-antes-da-migration-da-f18).

### Ler um erro do bundle

A causa vem na primeira linha da saída, e a pilha completa vem depois (comportamento padrão do EF). Leia
a primeira linha. A exceção é a recusa da migration da F18, `Ainda há investimentos ou depósitos sem dono`:
a saída começa por `Applying migration`, e a mensagem vem na última linha. Nada foi alterado; veja [Apagar a
carteira antes da migration da F18](#apagar-a-carteira-antes-da-migration-da-f18). Outros exemplos, que vêm
na primeira linha:

- `28P01: password authentication failed`: usuário ou senha errados;
- `Name or service not known` ou `Connection refused`: host ou porta errados;
- `Host can't be null`: a connection string chegou sem host. Acontece com `--connection ""`, ou seja,
  a opção veio vazia (por exemplo, de uma variável de shell que não estava definida). Com
  `--connection` vazio o bundle não cai de volta na variável `ConnectionStrings__DefaultConnection`;
- `Connection string não encontrada`: a variável está ausente, vazia ou só com espaços. A mensagem
  cita também o `appsettings.Development.json`, que não vale para o bundle: o que resolve é definir a
  variável.

A senha não aparece na saída do bundle nem nos logs da API, nos casos exercitados no QA.

### Nome do banco

Se o banco da connection string não existir, o bundle o cria e aplica as
migrations nele, e termina com sucesso: é o EF que cria o banco ao aplicar as migrations. Um erro
de digitação no `Database=` vira um banco novo e vazio, enquanto a API continua apontando para o
banco certo. Confira o nome do banco na connection string antes de rodar o bundle.

### Rodar a imagem

Suba o banco e o login do Compose com `docker compose up -d db auth` e aplique o bundle antes da API. Se o
serviço `api` do Compose estiver rodando, ele ocupa a porta 8080: pare-o antes com `docker compose stop api`.
A imagem publicada roda em Production, sem Swagger: o endereço `/swagger` vale só para o Compose deste
repositório, que usa Development. Sem `Auth__JwksUrl` ela sai com código 1.

Os comandos abaixo põem o contêiner na rede do Compose, onde o banco responde por `db` e o login por `auth`.
A rede leva o nome do projeto (por padrão, `renda-fixa-api_default`; confira com `docker network ls`):

```bash
docker pull ghcr.io/matheuscardosolazzarini/renda-fixa-api:latest
docker run -d --name renda-fixa-api-ghcr --network renda-fixa-api_default -p 127.0.0.1:8080:8080 \
  -e ConnectionStrings__DefaultConnection="Host=db;Port=5432;Database=fixedincome;Username=fixedincome;Password=fixedincome" \
  -e Auth__JwksUrl=http://auth:8080/.well-known/jwks.json \
  ghcr.io/matheuscardosolazzarini/renda-fixa-api:latest
```

No PowerShell 5.1 a `\` não continua a linha: escreva o `docker run` numa linha só.

```powershell
docker run -d --name renda-fixa-api-ghcr --network renda-fixa-api_default -p 127.0.0.1:8080:8080 -e "ConnectionStrings__DefaultConnection=Host=db;Port=5432;Database=fixedincome;Username=fixedincome;Password=fixedincome" -e Auth__JwksUrl=http://auth:8080/.well-known/jwks.json ghcr.io/matheuscardosolazzarini/renda-fixa-api:latest
```

Para um banco ou um login fora dessa rede, tire o `--network` e troque os endereços:

- `host.docker.internal` é a máquina vista do contêiner no Docker Desktop (Windows e macOS). Serve para o
  banco. O login do Compose recusa esse nome com 400, e a API responde 503: acrescente o nome à lista
  `AllowedHosts` dele.
- No Linux, essa ponte não existe por padrão: troque `-p 127.0.0.1:8080:8080` por `--network host`, use
  `localhost` nos endereços e acrescente `-e ASPNETCORE_URLS=http://127.0.0.1:8080`. Com `--network host` a
  imagem escuta em todas as interfaces; essa variável a deixa só em loopback.
- Fora da rede do Docker, `Auth__JwksUrl` precisa ser `https`, a não ser em `localhost`, na mesma máquina
  (veja [Login](#login)).

### Ordem de subida

Aplique o bundle antes de subir a imagem. Se ela subiu antes, enquanto o
bundle não for aplicado `GET /health` continua respondendo 200, mas as rotas de `/api/*` que consultam o
banco respondem 500 (as tabelas não existem); nas rotas da carteira, quem não manda token recebe 401.
Depois de aplicar o bundle, as rotas de `/api/*` voltam a responder 200 sem reiniciar a API. Com a importação
ligada, porém, a da partida já falhou por falta da tabela `index_rate`, e o próximo ciclo só ocorre em 6
horas: até lá a projeção de CDI e de IPCA+ falha.
Reinicie o contêiner (`docker restart renda-fixa-api-ghcr`) para a importação rodar de novo.
