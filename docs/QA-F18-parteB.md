# QA — F18, Parte B: quem opera (atualização, login fora, limites e configuração)

- Data: 24/12/2026.
- Commit: `9a2f73f` na branch `f18-login`, com a F18 ainda sem commit. O build usa uma cópia da árvore de trabalho
  (função `arvore` do roteiro), e a versão antiga usa a imagem publicada do commit `36a1f78`.
- Como a API foi executada: Docker Compose, projeto `f18-qa-b` (PostgreSQL 35432, API 38080, login 38082), pelas
  funções do `funcs.sh` do roteiro. Nada de `dotnet` na máquina.
- Preparação: 20 scripts extraídos do roteiro, todos passaram em `node --check`; `CONFIG OK` nos dois Compose (`dc`: api,
  auth, auth-db, auth-migrator, db; `dcv`: api, db); portas, nomes e volumes da parte livres; retrato de antes gravado.

## Cenários

### S-12 — OK

O Compose do `36a1f78` subiu com a imagem publicada dele (`CONFIG OK: f18-qa-b, api, db`), o bundle publicado
respondeu `Done.`, e a carteira foi cadastrada sem token. Evidência:

- quatro migrations, a última `20261208051345_F14AssetConcurrencyToken`;
- 3 investimentos, 4 depósitos, 1834 cotações e 399 feriados; foto `antes` gravada;
- cotações importadas até 23/12/2026 (CDI, 1751 linhas) e 11/2026 (IPCA, 83);
- `VIZINHOS IGUAIS`.

### S-13 — OK

`docker compose up --build -d` (função `constroi`), sem rodar a migration, sobre o banco do S-12; `VIZINHOS IGUAIS`.

| Pedido | Resposta |
|---|---|
| `GET /health` | 200 |
| `GET /api/indexes/Cdi?from=2026-09-14&to=2026-09-15`, sem token | 200 |
| `GET /api/assets`, sem token e com chave desconhecida | 401 "Entre na sua conta para continuar." |
| `GET /api/assets` e `GET /api/portfolio/summary`, com token | 500 "Ocorreu um erro interno. Tente novamente mais tarde." |
| `POST /api/assets`, com token | 500, mesma mensagem, nada gravado |

- Banco: `antes e subiu: 6 comparadas, 0 diferentes` (contagem e conteúdo das quatro tabelas, colunas e histórico de
  migrations).
- Log da API: `42703: column f.owner_id does not exist` e `column "owner_id" ... does not exist`, como esperado.
- O 500 é o documentado em `EXECUCAO.md`. O que a pessoa lê é a mensagem genérica acima. Observação, não bug.
- Observação à parte: a API da F18 passou a registrar dois `warn` de DataProtection na subida (ver BUG baixa B-1).

### S-14 — OK (com RISCO baixa R-1)

`up -d` do Compose do `36a1f78` (função `sobev`, com a imagem publicada daquele commit no lugar do `--build`) sobre o
ambiente já com o login.

- A carteira voltou a responder sem token. `antes e voltou: 16 comparadas, 0 diferentes` (listas, resumo, projeções em
  15/09/2026, quatro tabelas, colunas e migrations).
- O segundo `up` (`sobe`) voltou à versão nova sem problema.
- O Compose avisou de contêineres órfãos (`f18-qa-b-auth-1`, `auth-migrator-1`, `auth-db-1`) e sugeriu
  `--remove-orphans`. O aviso não foi seguido. O login continua de pé depois da volta. Ver R-1.

### S-15 — OK

1. Migration sem apagar (função `migra`, o comando do `EXECUCAO.md` no contêiner do SDK): saída 1, e a última linha é
   `P0001: Ainda há investimentos ou depósitos sem dono. Apague-os antes de migrar (docs/EXECUCAO.md). Nada foi
   alterado.` `antes e recusada: 6 comparadas, 0 diferentes`; `VIZINHOS IGUAIS`.
2. Comandos do documento: contagem `3 | 4 | 1834 | 399`, `DELETE 4`, `DELETE 3`. A comparação `antes e limpo` acusou
   exatamente `fixed_income_asset` e `position`; cotações, feriados, colunas e histórico iguais.
3. Mesma migration pela ferramenta PowerShell (PowerShell 5.1, uma linha): aplicou só `20261224202953_F18AssetOwner`,
   `Done.`, saída 0; `VIZINHOS IGUAIS`.
4. Depois do `restart api`: listas e resumo em 200, cadastro 201 com token, 1834 cotações e 399 feriados.

### S-16 — OK

Daqui em diante com `QA_IMPORT=false`.

- `valores18` num banco que veio da versão antiga, com contas novas: B nasce vazia; `A antes e depois de B existir` e
  `depois de B mudar a taxa e ter um resumo que falha`: 127 comparadas, 0 diferentes; `A e C`: 127, 0; linhas de A no
  banco: 2, 0. Em 30/06/2051 o resumo de B dá 400 e cita só o investimento dela; o de A segue 200.
- Migration repetida: `No migrations were applied. The database is already up to date.`, saída 0, `cheio e denovo: 6
  comparadas, 0 diferentes` (20 investimentos, 31 depósitos); `VIZINHOS IGUAIS`.
- `up -d --force-recreate` sem apagar volume (cinco contêineres recriados): `cheio e recriado: 0 diferentes`; A, B e a
  conta de demonstração com os mesmos ids, vendo 6 e 7 investimentos, os mesmos do banco.
- Observação: o primeiro pedido com token depois da recriação levou 22,7 s (o seguinte, 3 s), com as duas partes e as
  outras stacks na mesma máquina. Não se repetiu nas demais subidas medidas (0,4 a 0,7 s). Sem regra que fale disso.

### S-17 — OK (um `DIFERENTE` do script, explicado por carga da máquina)

`n chaves18 meio`: login parado por 330 s com as duas contas em uso.

- Chave desconhecida com o login fora: 503 com `Retry-After: 5`; na volta, 401.
- Durante a queda: 260 respostas 200 e 13 depósitos 201, nenhuma outra. A carteira de A foi de 10 para 23 depósitos.
- O id de B usado por A continuou igual ao inexistente. Na volta, o mesmo token valeu e quem entrou na hora usou a API.
- O script acusou `resposta mais lenta: 7086 ms` (limite 4,5 s). Vários pedidos de 3 a 7 s aconteceram antes de o cache
  vencer, quando não há busca de chave, e o login levou 27,5 s para voltar: a máquina estava carregada.
- Repetido à mão, com a máquina calma: `docker stop f18-qa-b-auth-1` e um `GET /api/assets` com o token de A a cada 6 s
  por 345 s, com um `GET /api/indexes/Cdi` de controle. Até o cache vencer, 0,08 a 1,8 s; depois, 200 em todos, com 3,1
  a 3,9 s (a espera de 3 s pela busca, mais o pedido); o controle ficou abaixo de 0,6 s. Dentro da RN-24. Não é bug.
- Depois de vencido o cache, com o login fora, um pedido que chega mais de 5 s depois da última busca paga os 3 s. É o
  comportamento descrito em `API.md`, "Chaves públicas". O log registra `A busca das chaves públicas falhou: sem
  resposta completa em 3 segundos`, uma linha por busca.

### S-18 — OK

`n chaves18 reinicio`: login parado e API reiniciada; depois, login travado com `docker pause`.

- API de pé em 2,5 s com o login fora. As 10 operações da carteira, com o id da outra, o próprio e um inexistente, nas
  duas direções: 60/60 em 503, com o texto e o `Retry-After: 5` da RN-24. Sem token, 401. Texto que não é token, 401.
- `/health` e as cotações em 200, com token no cabeçalho.
- Login travado: 30 pedidos juntos, 30 respostas 503 em 3,2 s; `/health` em 173 ms.
- Quem espera o `Retry-After` consegue na 2ª tentativa, sem reiniciar a API. Linhas das duas carteiras: 0 diferentes.

### S-19 — OK

`n chaves18 chave`.

- Login reiniciado com a mesma chave: o token continuou valendo.
- Arquivo da chave apagado no volume `f18-qa-b_auth-signing-key`, login de volta em 4 s: o token antigo ainda deu 200
  (cache), a sessão renovou pelo cookie sem pedir senha, e os tokens novos valeram na hora (20/20 em 200).
- Na mistura, só 200 e 401 (antigos: 6 em 200 e 14 em 401); nunca 500 nem 503. Depois da busca nova, os tokens antigos de
  A e de B deram 401. Carteiras iguais às de antes: 42 e 47 respostas comparadas, 0 diferentes.

### S-20 — OK

`n limite18`, com 30 escritas e 60 leituras por minuto (`QA_WPM=30 QA_RPM=60`), depois voltando aos valores do Compose.

- A 31ª escrita e a 61ª leitura de A foram as primeiras recusadas, com o texto de cada limite e `Retry-After: 60`.
- B, o pedido sem token, as cotações e o id de B usado por A (igual ao inexistente) também receberam 429: o limite é por
  IP (risco aceito). `/health` seguiu em 200, e um limite esgotado não parou o outro.
- `X-Forwarded-For` (também com loopback), `X-Real-IP` e `Forwarded` inventados continuaram em 429.
- Nada de B foi gravado durante o 429. Quem esperou o `Retry-After` conseguiu na primeira (201 e 200).

### S-21 — OK

`n teto18`, com o teto em 5 e depois em 3.

- T1 e T2 fizeram cinco depósitos cada; o sexto deu 400 "Sua carteira chegou ao limite de 5 depósitos e não aceita
  novos.", sem campo.
- Com a carteira cheia (T1, T2) ou vazia (T3), depositar no investimento de outra conta deu 404, igual ao inexistente.
- Com a carteira cheia: editar 200, excluir sem depósito 204, excluir com depósito 400.
- 12 depósitos juntos por conta: T4 e T5 ficaram com 10 cada (10 em 201, 2 no 400 do teto), a lista bate com os 201, e o
  seguinte foi recusado. A RN-22 diz que é proteção contra volume, contida pelo limite de escritas. Observação: com o
  teto baixado, o excesso medido foi o dobro do teto; no padrão (1000) o excesso fica limitado aos pedidos simultâneos.
- Teto baixado para 3: as carteiras com 5 continuaram legíveis, e só o depósito novo foi recusado.

### S-22 — OK (com RISCO baixa R-2)

Oito configurações erradas, uma por vez, com `sobe api`; `prova18` em cada uma.

| Variação | Partida | Com token | O que o log diz |
|---|---|---|---|
| `Auth__Issuer=rende-outro` | sobe | 401 | nada sobre a recusa (R-2) |
| `Auth__Audience=outra-api` | sobe | 401 | nada sobre a recusa (R-2) |
| `JwksUrl` em `localhost:8082` | sobe | 503, `Retry-After: 5` | `A busca das chaves públicas falhou: Connection refused (localhost:8082)` |
| `JwksUrl` `http://auth:8080/jwks.json` | sobe | 503 | `... falhou: resposta com status 404` |
| `JwksUrl` em `https` onde só há `http` | sobe | 503 | `... falhou: The SSL connection could not be established, see inner exception.` |
| `JwksUrl` em `host.docker.internal:38082` | sobe | 503 | `... falhou: resposta com status 400` |
| `JwksUrl` com espaço no fim | sobe | 200 (funciona) | chaves atualizadas |
| `JwksUrl` com `usuario:<senha>` | sai, código 1 | sem resposta | `Configuração inválida para Auth:JwksUrl: informe uma URL absoluta http ou https, sem usuário e senha.` |

- A senha de teste do endereço não apareceu no log da API (0 ocorrências), na saída do Compose, nas respostas nem em
  arquivo nenhum da pasta `out` (`grep -rl` sem resultado).
- De volta ao normal: 200 com token e 401 para chave desconhecida.

### S-23 — OK

Imagem montada no S-13 (`f18-qa-b-api:latest`), em `Production`, na rede `f18-qa-b_default`.

- Bash, como no documento: `/health` 200; sem token 401; com token 200 (conta P); Swagger (página e `swagger.json`) 401
  sem token e 404 "Não encontramos o que você procura." com token; porta `127.0.0.1:38080`.
- PowerShell 5.1, a linha única: `/health` respondeu `Healthy`, porta só em `127.0.0.1`.
- Os dois contêineres `f18-qa-b-ghcr` removidos; `f18-qa-b-api-1` ligado de novo.

### S-24 — OK

`docker rm -f` dos três contêineres do login e `docker volume rm f18-qa-b_auth-db-data`, pelo nome inteiro, e `sobe`.

- A e B não entram mais (401). Cadastradas de novo com o mesmo e-mail e senha, nascem com outro id e veem a lista vazia.
- No banco da API, a carteira antiga continua lá (6 e 7 investimentos do id antigo), sem ninguém que a alcance.
- A conta de demonstração também nasceu com outro id. Confere com o aviso do `EXECUCAO.md`.

### S-25 — OK

`n varre18`: 1675 pedidos, 11 acusados pela conferência automática, todos previstos.

- 3 respostas 500 às 00:00:27 UTC (S-13, entre o `up` e a migration).
- 8 falhas de conexão às 00:48:31 UTC (S-22, a API que não subiu com usuário e senha no endereço).
- Respostas com dado de outra conta ou com o dono: 0.
- Os 503 são do S-17, do S-18 e do S-22; os 429, do S-20.
- Log da API (incluindo o do S-23, lido à parte): sem token, senha, e-mail de conta nem connection string.
- `fail:` só antes da migration: `relation "index_rate" does not exist` (imagem antiga, S-12) e `column ... owner_id
  does not exist` (S-13). Nenhum `crit`.
- A busca de chaves registra `A busca das chaves públicas falhou: <motivo>`, uma linha por busca e não por pedido (36 no
  total, contra mais de 90 respostas 503 e os pedidos que esperaram a busca).

Depois da varredura, três `docker restart f18-qa-b-api-1` para medir o primeiro pedido com token: 2,2 a 2,4 s, e o
segundo 0,08 a 0,12 s. Os 22,7 s vistos no S-16 não se repetiram.

## Bugs por severidade

Nenhum de severidade alta ou média.

### Baixa

**B-1 — A API da F18 registra dois avisos de DataProtection em toda partida** (da fase).

- Passos: com a stack de pé, `docker restart f18-qa-b-api-1` e `docker logs f18-qa-b-api-1`.
- Obtido: `warn: ...FileSystemXmlRepository[60] Storing keys in a directory '/home/appuser/.aspnet/DataProtection-Keys'
  that may not be persisted outside of the container. Protected data will be unavailable when container is destroyed.` e
  `warn: ...XmlKeyManager[35] No XML encryptor configured. Key {id} may be persisted to storage in unencrypted form.`
- Esperado: nenhum aviso novo sobre chave sem cifra. A API só confere a assinatura do token com a chave pública do login
  e não usa DataProtection em nenhuma rota. A imagem `36a1f78`, no mesmo ambiente, não registra nenhum dos dois.
- Fonte: bom senso de operação. Quem opera lê "chave gravada sem cifra" num serviço de autenticação e procura um
  problema de segurança que não existe. Não há segredo no log.
- Causa provável: `AddAuthentication` registra o DataProtection, que cria um anel de chaves na partida (não confirmado no
  código).
- Recomendação: registrar e decidir junto com as outras pendências. Se for tratar, filtrar as duas categorias no nível
  de log ou desligar a criação antecipada do anel, sem pacote novo.
- Teste sugerido: `A_partida_nao_avisa_sobre_chaves_de_protecao_de_dados`.

## Riscos

- **R-1 (baixa, da fase) — quem desiste da atualização lê um aviso de contêineres órfãos.** O `up` do `36a1f78` sobre o
  ambiente novo imprime `Found orphan containers (f18-qa-b-auth-1, f18-qa-b-auth-migrator-1, f18-qa-b-auth-db-1) ... you
  can run this command with the --remove-orphans flag`, e o login continua de pé em 8082. O `EXECUCAO.md` não fala disso.
  Recomendação: uma frase em "Atualizar um ambiente que já existia" dizendo que o aviso é esperado e que o login pode ser
  parado com `docker stop`, sem apagar volume.
- **R-2 (baixa, da fase) — emissor ou audiência errados não deixam rastro no log.** Com `Auth__Issuer=rende-outro` ou
  `Auth__Audience=outra-api`, a API sobe, lê as chaves (`Chaves públicas atualizadas: 1.`) e responde 401 a todo token
  bom, sem nenhuma linha sobre o motivo. Quem opera vê só "Entre na sua conta para continuar.". Recomendação: registrar
  em nível de informação ou depuração o motivo da recusa (emissor ou audiência), sem o token. Teste sugerido, se for
  adotado: `Token_recusado_por_emissor_ou_audiencia_deixa_o_motivo_no_log`.

## Observações (sem classificação de bug)

- S-13: o 500 entre o `up` e a migration é o documentado; a mensagem lida é "Ocorreu um erro interno. Tente novamente
  mais tarde.".
- S-17: com o cache vencido e o login fora, um pedido que dispara a busca leva os 3 s do prazo (3,1 a 3,9 s medidos).
- S-21: com o teto baixado para 5, doze depósitos juntos deixaram 10 na carteira. A RN-22 aceita.

## Erros do roteiro

Nenhum esperado errado. O limite de 4,5 s do `chaves18 meio` supõe a máquina livre: com as duas partes juntas ele acusou
7,1 s, que não se confirmou à mão.

## Não executado

Nada da Parte B (S-12 a S-25).

## Mudanças nos scripts

Nenhuma nos 20 arquivos do roteiro. Arquivos auxiliares, só na pasta temporária: `sec.mjs` (grava as seções deste
relatório) e `s17-manual.sh` (repetição à mão do S-17).

## Dados criados

Contas de teste A, B, C, P e T1 a T5 (`qa-...@example.com`), três investimentos `QA-ANTIGO` e quatro depósitos (apagados
no S-15) e as carteiras `QA-*` das contas acima, todos só nos bancos `f18-qa-b`, que saem com os volumes na limpeza.

## Limpeza e stacks que não são do QA

- Removidos, pelo nome inteiro: os cinco contêineres `f18-qa-b-*`, os três volumes `f18-qa-b_*`, a rede
  `f18-qa-b_default` e a imagem `f18-qa-b-api:latest`. Nada com `f18-qa-b` sobrou; portas 35432, 38080 e 38082 livres.
- `diff` entre o retrato de antes e o de depois (127 linhas: contêineres com id, estado, início e reinícios, redes,
  volumes e `git status` fora dos relatórios do QA): sem diferença. `fixedincome-*` e `rende-*` iguais.

## Veredito da Parte B

**SEM BUGS BLOQUEANTES.** S-12 a S-25 executados e OK; um bug baixo (B-1) e dois riscos baixos (R-1, R-2).
