# QA F18, Parte A: quem usa e quem ataca

- **Data:** 24/12/2026.
- **Commit:** `9a2f73f` (branch `f18-login`), com a F18 na árvore de trabalho, sem commit. A API foi construída de uma
  cópia da árvore, fora do repositório.
- **Como a API foi executada:** Docker Compose do projeto `f18-qa-a` (`db`, `api`, `auth-db`, `auth-migrator`, `auth`),
  com o `override.yml` do roteiro: banco em `127.0.0.1:25432`, API em `127.0.0.1:28080`, login em `127.0.0.1:28082`.
  Limites da API os do Compose; limites do login elevados pelo override.
- **Roteiro:** `docs/QA-F18-ROTEIRO.md`, Parte A.

## Cenários

| Cenário | Estado |
|---|---|
| S-01 Quem chega, com o `EXECUCAO.md` na mão | BUG (baixa, anterior à fase) |
| S-02 A carteira de A não sente que B existe | OK |
| S-03 A e B tentando se alcançar em todas as rotas | OK |
| S-04 Dono e id forjados | OK |
| S-05 O token vence no meio do uso | OK |
| S-06 Sair, renovar, trocar de conta e conta apagada | OK |
| S-07 `Authorization` escrito de todo jeito | OK |
| S-08 Corpo grande, quebrado e id estranho | OK |
| S-09 Sem login: o que é público | OK |
| S-10 Várias coisas ao mesmo tempo | OK |
| S-11 Estado final e varredura | OK |

## Preparação

- `retrato antes` gravado (127 linhas). Portas 25432, 28080 e 28082 livres; nenhum contêiner nem volume `f18-qa-a`
  anterior; as imagens do roteiro já estavam na máquina.
- `confere dc`: `CONFIG OK: f18-qa-a, api, auth, auth-db, auth-migrator, db`. Memória livre estimada: 3281 MB.
- Os 20 arquivos de script saíram do roteiro e os 17 `.mjs` passaram no `node --check`.

## S-01 — OK nos passos 1, 3, 4 e 5; BUG (baixa) no passo 2

20:54 a 20:59.

1. `up --build -d` com saída 0 e `VIZINHOS IGUAIS`. `db` e `auth-db` saudáveis, `auth-migrator` `Exited (0)`, `auth` e
   `api` de pé, portas publicadas só em `127.0.0.1` e nenhuma no `auth-db`. Antes da migration: saúde 200, sem token 401,
   Swagger 200, chave desconhecida 401, carteira com token e cotações em 500 no envelope ("Ocorreu um erro interno. Tente
   novamente mais tarde."), como o documento prevê.
2. O `docker run` do documento, no Git Bash, saiu com código 125 antes de migrar qualquer coisa (BUG-A1, abaixo). Com o
   mesmo comando e `MSYS_NO_PATHCONV=1` (função `migra`): cinco migrations, `Done.`, saída 0, `VIZINHOS IGUAIS`.
3. Depois do `restart api`: cotações CDI (1751, até 23/12/2026) e IPCA (83, até 01/11/2026), lista e resumo em 200,
   chave desconhecida 401.
4. Trecho de bash: token de 414 caracteres, lista `[]` em 200; senha de 14 caracteres recusada com 400 "A senha precisa
   ter pelo menos 15 caracteres.".
5. Trecho de PowerShell: `statusCode` 200 e `data` vazio.

## S-02 — OK

20:59. Banco começou com 0 investimentos.

- "A antes e depois de B existir", "A antes e depois de B mudar a taxa e ter um resumo que falha" e "A e C, com a mesma
  carteira": 127 comparadas, 0 diferentes em cada uma. Linhas de A no banco (com `xmin`) iguais.
- B recém-criada: listas vazias e resumo zerado.
- Em 30/06/2051 o resumo de B deu 400 e citou só o investimento dela ("QA-B-… longo"); o de A, 200.
- Conferido no registro que as fotos de A trazem respostas reais (200 em listas, resumo e projeções; os 400 são de
  projeções de depósito em datas anteriores à aplicação).

## S-03 — OK

20:59 a 21:01, nas duas direções.

- Controle na própria carteira: `200,200,200,200,201,200,200,200,200,200,200,204` para A e para B.
- O que a vítima vê (47 comparadas) e as linhas dela no banco: 0 diferentes, em série e depois da disputa.
- Ao mesmo tempo: 267 pedidos, 0 diferentes. Na mesma conexão: 45/45.

Linha: casos certos/total (1ª rodada da matriz)

| M01 | M02 | M03 | M04 | M05 | M06 | M07 | M08 | M09 | M10 | sem token |
|---|---|---|---|---|---|---|---|---|---|---|
| 4/4 | 14/14 | 4/4 | 12/12 | 8/8 | 8/8 | 8/8 | 40/40 | 12/12 | 58/58 | 168/168 |

Status: M01, M03, M05, M07 e M09 só 404; M02 404, 400 e 415; M04, M06 e M10 404 e 400; M08 404 e 405.

Tempo do 404 (mediana de 60 rodadas, da outra contra dois grupos de inexistentes), sem diferença a repetir:

| Rota | Da outra | Inexistentes | Diferença | Limite |
|---|---|---|---|---|
| ler | 9,51 ms | 9,33 e 8,97 ms | +0,36 | 1,08 |
| projetar | 9,27 ms | 9,40 e 9,52 ms | -0,19 | 1,00 |
| projetar depósito | 10,08 ms | 9,92 e 9,88 ms | +0,18 | 1,00 |
| alterar | 9,81 ms | 9,65 e 9,21 ms | +0,38 | 1,32 |
| excluir | 9,16 ms | 9,34 e 8,97 ms | +0,01 | 1,12 |
| depositar | 9,46 ms | 9,02 e 9,34 ms | +0,28 | 1,00 |

## S-04 — OK

21:01 a 21:02, nas duas direções.

- Os quatro cadastros forjados deram 201 com id novo, na carteira de quem mandou o token, também no banco. A alteração e o
  depósito com dono e id da outra mudaram só o próprio.
- `assetId` repetido no JSON: **vale o último**, com a mesma grafia ou como `AssetId`. Com o da outra por último, 404
  "Não encontramos este investimento."; com o próprio por último, 201 com o `assetId` próprio. Nada foi gravado na outra.
- Listas e resumo com tudo forjado iguais aos limpos; `HEAD`, `OPTIONS`, `PATCH`, `PUT`, `DELETE`, `TRACE` (e `POST`
  no resumo) deram 405. Vítima: 47 e 42 comparadas, 0 diferentes.

## S-05 — OK

20:59:42 a 21:15, em segundo plano. Token de 900 s; do minuto 14 ao 16 nenhum outro script rodou. Durante a vida dele, 27
leituras em 200; até 2 s antes do vencimento, 15 leituras em 200 e 15 depósitos em 201; a partir de 1 s depois, 42 pedidos
em 401 ("Entre na sua conta para continuar.", com `WWW-Authenticate: Bearer` e `no-store`); no intervalo entre os dois
pontos houve 200, 201 e 401. A sessão renovou, e a carteira tinha os mesmos 18 depósitos que responderam 201. Nenhum 429.

## S-06 — OK

21:02. Token antigo, novo e de outro navegador viram a mesma carteira. Sair deu 204 e a renovação daquele navegador 401
("Sua sessão terminou. Entre de novo."); o token seguiu valendo e o outro navegador renovou. Conta apagada no banco de
login da parte: não renova (401) nem entra (401), e o token vale até vencer. O mesmo e-mail voltou com outro id, lista
vazia, e os dois ids antigos responderam 404 igual ao inexistente.

## S-07 — OK

21:02. 70 grafias e forjas (33 delas de token forjado), cada uma com um dos status aceitos, sem carteira de B e sem 500 nem 503. `bearer` em outra
caixa e espaços em volta: 200 com a carteira de A. Todas as forjas: 401 no envelope. 40 KB: 431; quebra de linha, nulo e
espaço antes dos dois-pontos: 400. Zero visitas ao servidor do script (conferido à parte que um contêiner da parte alcança
esse tipo de servidor por `host.docker.internal`, então o zero vale). Os tokens bons seguiram em 200. O log da API não tem
linha com o `kid` forjado.

## S-08 — OK

21:02 a 21:03. 16.384 bytes: 200 no próprio e 404 nos outros; um byte a mais e 1 MB: 413 nos três; sem token, 401. Corpos
quebrados: 400; outro tipo, sem tipo e charset vazio: 415; taxa em texto e BOM: 200 no próprio e 404 nos outros. 31 MB
anunciados: 413 em 76 ms com token e 401 em 12 ms sem. Ids estranhos: nenhum fora de 400, 404 ou 405 (401 sem token). URL
de 9 KB: 414. Vítima: 47 comparadas, 0 diferentes.

## S-09 — OK, inclusive o Swagger no navegador

21:03 a 21:07.

- `/health` e as seis rotas de cotações iguais sem token e com token bom, ruim ou de outro esquema. Os caminhos que imitam
  rota pública deram 401 (400 nos três com `http://localhost/health/../...`), sem dado; o investimento de A continuou
  igual, também no banco. Método não aceito em rota pública: 401 sem login e 405 com login.
- `swagger.json` com 13 operações, cadeado, 401 e 503 só nas 10 da carteira, sem o dono.
- No Chrome: "Authorize" com o token sem a palavra `Bearer` e `GET /api/Assets` deu 200, com `Authorization: Bearer` no
  `curl` mostrado e `cache-control: no-store`.

## S-10 — OK

21:08. Vinte depósitos seguidos de cada conta juntas: só 201. Dez juntos no mesmo investimento: dez na lista, soma 1045, até
7 tentativas. Placar das 40 disputas, com os dois desfechos nas duas: `datas 200, depósito 409` 15; `datas 409, depósito
201` 3; `datas 200, depósito 400` 2; `exclusão 204, depósito 409` 17; `exclusão 409, depósito 201` 3. Nenhum depósito fora
da vigência, nenhum resultado que não bata com o status, e a outra conta só recebeu 404. O motivo "tem depósitos" só para a
dona. Depois: A com resumo e lista de 50 depósitos; o resumo de B não entra na conferência 6 porque o investimento "longo"
do S-02 o faz responder 400 em 2051, como esperado.

## S-11 — OK

21:15 a 21:37, um comando por vez, sem outro uso da API da parte.

**1. Matriz de novo (2ª rodada), tudo como esperado.** Controle igual ao da 1ª; o que a vítima vê e as linhas dela no banco:
0 diferentes; 267 pedidos ao mesmo tempo, 0 diferentes; 45/45 na mesma conexão. Seis linhas `TEMPO` sem diferença (a
máquina estava mais lenta, 19 a 30 ms, e o limite subiu junto: de 1,16 a 9,36 ms).

| M01 | M02 | M03 | M04 | M05 | M06 | M07 | M08 | M09 | M10 | sem token |
|---|---|---|---|---|---|---|---|---|---|---|
| 4/4 | 14/14 | 4/4 | 12/12 | 8/8 | 8/8 | 8/8 | 40/40 | 12/12 | 58/58 | 168/168 |

**2. Consultas ao banco: o id da outra conta custa o mesmo que o inexistente.** Nas seis rotas e nas duas direções: 5
consultas em 5 pedidos para o id da outra e 5 e 5 para os dois grupos de inexistentes, todos 404.

A primeira execução acusou uma linha (`B tenta A, depositar`: 5, 5 e 0, com `404,404,401`). Era defeito do script: cada
medida relia o log inteiro (8 MB), ele levou 15,5 minutos e o token venceu antes do último grupo, que respondeu 401 sem ir
ao banco. A cópia do script passou a ler o log a partir do início da medição (`docker logs --since`) e o modo `sql` foi
refeito inteiro, com as 12 linhas iguais. Refeito também à mão, com `curl`: `POST /api/positions` com o token de B no
investimento de A e em dois ids inexistentes deu o mesmo 404, o mesmo corpo e 1 consulta cada.

**3. Varredura.** 6800 pedidos. Nenhuma resposta com dado de outra conta ou com o dono. Onze apontamentos, todos previstos:
3 respostas 500 de antes da migration (S-01) e 8 recusas 400 sem corpo do servidor web para id com `%00` (S-08). Log sem
token, senha, e-mail nem connection string (125.610 linhas), também sem a conta de demonstração e sem o id de dono nos
parâmetros de SQL. Falhas no log: antes da migration (EF Core, importação de cotações e 3 do tratador de exceção, dos 500
previstos) e 17 do EF Core durante a disputa do S-10, junto dos 409.

Observações, sem classificação de bug:

- Às 21:08:02 uma busca das chaves passou dos 3 segundos (`A busca das chaves públicas falhou: sem resposta completa em 3
  segundos`), 3 segundos depois de um aviso do servidor web de máquina lenta. A chave em cache continuou valendo e nenhum
  pedido recebeu 503, como a RN-24 manda.
- Leitura leiga das mensagens: os textos novos da fase (401 e 503) dizem o que houve e o que fazer. Os de 404 de rota, 405
  e 415 ("Esta operação não está disponível.", "Não reconhecemos o formato dos dados enviados.") dizem menos o que fazer,
  mas são anteriores à fase (a F18 só acrescentou o 401 e o 503) e só aparecem para quem chama a API fora do app.

## Bugs

### BUG-A1 (baixa, anterior à fase) — o comando da migration do `EXECUCAO.md` não roda no Git Bash

- **Passos:** no Git Bash do Windows, na raiz do repositório, com o Compose de pé, o bloco de "A API com Docker, sem
  instalar o SDK" (só o nome do contêiner do banco trocado):
  `docker run --rm --network container:<banco> -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:8.0 sh -c 'dotnet tool restore && dotnet ef database update --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api'`
- **Obtido:** saída 125, `docker: Error response from daemon: the working directory 'C:/Program Files/Git/src' is invalid,
  it needs to be an absolute path`.
- **Esperado:** as migrations aplicadas. O documento diz "Execute-o na raiz do repositório, num terminal bash ou
  PowerShell". Quem não conhece a conversão de caminho do Git Bash não tem o que fazer com a mensagem.
- **Anterior à fase:** o comando e o texto são os mesmos no `36a1f78`.
- **Recomendação:** acrescentar ao texto que no Git Bash do Windows o comando leva `MSYS_NO_PATHCONV=1` na frente (foi
  assim que ele funcionou aqui).
- **Teste sugerido:** é documentação; não há teste automatizado que se justifique.

Nenhum bug alto ou médio.

## Riscos

Nenhum risco novo nesta parte. Os riscos já aceitos (token vale até vencer depois de sair ou de a conta ser apagada) se
confirmaram como descritos.

## Erros do roteiro

Nenhum esperado errado. Um ajuste de script, descrito no S-11: `matriz18.mjs sql` não cabe nos 15 minutos do token quando
o log da API já está grande, porque relê o log inteiro a cada medida.

## Não executados

Nenhum cenário nem passo da Parte A ficou sem executar.

## Mudanças nos scripts

Só na cópia da pasta temporária: `matriz18.mjs`, modo `sql`, passou a ler `docker logs --since <início da medição menos 60
s>`. Os outros scripts rodaram como saíram do roteiro.

## Dados criados

Tudo dentro dos volumes `f18-qa-a_*`: contas de teste (A, B, C, V, S, X, P e a conta nova com o e-mail de X), os
investimentos e depósitos com a marca `QA-`, e a conta de demonstração do Compose. As senhas aleatórias ficaram só na
pasta temporária, fora do repositório.

## Veredito

**SEM BUGS BLOQUEANTES na Parte A.** Um bug baixo, de documentação e anterior à fase (BUG-A1). Não foi achado nenhum jeito
de ver, mudar ou perceber o que é de outra conta, nem momento em que a dona perdesse o acesso, um depósito ou um valor.

## Limpeza e stacks que não são do QA

Sem bug alto ou médio, a stack da parte foi removida ao fim, pelo nome inteiro: os cinco contêineres `f18-qa-a-*`, os três
volumes `f18-qa-a_*`, a rede `f18-qa-a_default` e a imagem `f18-qa-a-api:latest`. Não sobrou contêiner nem volume, e as
portas 25432, 28080 e 28082 ficaram livres.

`diff` do retrato de antes e de depois: **nada de fora mudou** (127 linhas iguais: id, estado, hora de início e reinícios
dos contêineres `fixedincome-*` e `rende-*`, redes, volumes e `git status`). `vizinhos` respondeu `VIZINHOS IGUAIS` depois
do build, das migrations e antes da remoção.
