# QA exploratório — F14: Endurecimento pós-auditoria

Executado em 08/12/2026 (terça), de madrugada em Brasília, pelo roteiro aprovado
`docs/QA-F14-ROTEIRO.md`. Teve uma parte inicial sequencial (preparação, QA14-00 e T01) e duas
partes paralelas sobre a mesma pilha isolada `qaf14-*` (portas 127.0.0.1:28141 a 28146), com a
imagem da fase e a da `main` (`4dcd63a`):

- **Parte A** (`docs/QA-F14-parteA.md`): preparação, QA14-00, contrato (T01–T04), RN-19 (R01–R05) e
  409 sob concorrência (C01–C10), no banco `qaf14`, cópia da carteira do Compose (101 títulos, 355
  aportes).
- **Parte B** (`docs/QA-F14-parteB.md`): estouro (X01–X05), limite de escritas (L01–L09) e
  configuração (K01–K02), com cotações manipuladas no banco `qaf14x` e contêineres próprios para o
  limite padrão, o proxy confiável e as configurações.

Desvio da preparação (D1 da Parte A): os contêineres do Compose não existiam, só o volume
`renda-fixa-api_fixedincome-db-data`. Em vez do `docker start` da decisão 2, a carteira foi lida de
uma cópia do volume montado como somente leitura, num Postgres temporário sem rede, removido em
seguida. O volume original não foi aberto nem alterado.

## Veredito

**Com bugs: 1 de severidade alta, 1 média e 2 baixas.** Nenhum valor financeiro errado, nenhuma
perda ou duplicação de dados e nenhum aporte fora da vigência. Os dois bugs de alta e média são 500
que já existiam na `main` e que a F14 não tratou.

| Parte | Cenários | OK | BUG | RISCO anotado | Não executado |
|---|---|---|---|---|---|
| A | 20 (00, T01–T04, R01–R05, C01–C10) | 18 | 1 | 9 | 0 |
| B | 16 (X01–X05, L01–L09, K01–K02) | 11 limpos + 5 com ressalva | 3 | 8 | 0 |

### Bugs após a triagem

Todos reproduzidos pelo coordenador com a requisição registrada.

| # | Severidade | Onde | Resumo | Na `main` |
|---|---|---|---|---|
| A-1 | **alta** | `POST /api/positions` (C06) | Aporte que perde a corrida contra o `DELETE` do mesmo título responde **500**: a violação da FK (`PostgresException 23503`) chega como `DbUpdateException`, que o repositório não traduz. Reproduzido em 20 de 20 rodadas de `corrida.mjs delete-aporte`. Estado do banco correto: título removido, nenhum aporte órfão | igual (500); a F14 corrigiu só o lado do `DELETE`, que agora dá 409 |
| B-1 | **média** | `GET /api/indexes/Ipca/accumulated` (X03) | Produto dos fatores do IPCA acima do `decimal` responde **500** (`OverflowException` em `IndexAccumulation.Ipca`/`ToPercentage`), contra a regra "estouro vira 400, nunca 500". Só alcançável com cotação manipulada (IPCA de 10.000% ao mês); severidade média pela decisão 5. Reproduzido com `index_rate.value = 10000` em todo o IPCA e `from=2020-01-01&to=2026-09-30` | igual (500) |
| B-2 | baixa (rebaixado de média) | `ForwardedHeaders:KnownNetworks` (K02) | `10.0.0.0/ 8` (espaço na máscara) e `[::1]/128` sobem, e o roteiro os listava como CIDR inválido. O .NET os interpreta como a rede pretendida, sem efeito de segurança, e a validação de CIDR na subida não está na ESPECIFICACAO (é extra do P4). `abc` continua recusado com exit 1 | não se aplica |
| B-3 | baixa | README e `ESPECIFICACAO.md` (L03) | O texto diz que o limite abrange `POST`, `PUT` e `DELETE`; `PATCH` também conta, como a spec da fase define | não se aplica |

### Riscos

Médios (classificação aprovada na decisão 4):

- **R05/X01 — título legado estourado derruba o consolidado inteiro com 400**, mesmo havendo
  títulos válidos. Sem `referenceDate` futura o resumo segue 200. A carteira real não tem aporte em
  título acima do teto.
- **K02 — forma escalar `ForwardedHeaders__KnownNetworks=...` é ignorada em silêncio** (e um
  escalar inválido sobe sem aviso): atrás de um proxy configurado assim, todos os clientes caem na
  partição do proxy. Na AWS o Terraform usa a forma indexada (`__0`), que funciona.
- **R03 — a mensagem do PUT em título legado** ("Rate deve ser no máximo 100...") não diz que é a
  taxa já gravada que excede.

Baixos: `Retry-After` sempre 60, mesmo com a janela pela metade; 429 sem o cabeçalho
`Retry-After` documentado no Swagger; literal com mais dígitos que o `decimal` arredondado para o
teto e aceito (igual à `main`); `indexType` no corpo do PUT ignorado sem aviso; 83% de 409 numa
rajada de 10 aportes simultâneos no mesmo título (repetição sequencial resolve); IPv6 particionado
por endereço e IPv4 mapeado em partição própria; `10.0.0.5` sem máscara recusado; `0.0.0.0/0`,
bits de host e octal aceitos em `KnownNetworks`; mensagem de `RateLimiting__WritesPerMinute`
inválido sem o valor recusado.

### Destaques

- **Só aditivo (T01–T03).** 462 de 462 leituras idênticas à `main` sobre a carteira copiada, byte a
  byte e cabeçalho a cabeçalho; 23 de 24 escritas inválidas idênticas (a diferente é a prevista,
  agora com a mensagem da RN-19); Swagger só aditivo, com 429 em toda escrita e 409 nas três rotas.
- **RN-19 (R01–R05).** 47 literais de taxa por API sem nenhum 5xx; o teto aceito em toda notação e
  escala; teto + 0,000001 recusado nos três indexadores; legados legíveis e projetáveis.
- **RN-06 sob concorrência (C01–C05, C09).** Nenhuma combinação deixou aporte fora da vigência
  nem gravou as duas operações da disputa de datas; os 409 vêm com o corpo da spec; a `main` dava
  500 no `DELETE` + `PUT`, a fase dá 409.
- **Estouro (X01, X02, X04).** Virada única de 200 para 400 na mesma data nas três rotas; CDI
  manipulado nunca deu 500; resumo com 4.500 aportes responde em até 1 s.
- **Limite de escritas (L01–L09).** Exatamente 30 aceitas e a 31ª com 429, inclusive em rajada
  paralela; 400, 404, 405 e 415 contam; métodos em minúsculas e `PATCH` contam; `HEAD`, `OPTIONS` e
  leituras nunca recebem 429; `X-Forwarded-For`, `Forwarded` e `X-Real-IP` forjados direto na porta
  são ignorados; pelo proxy confiável só o último valor conta.
- **Configuração (K01).** Todo valor inválido de `RateLimiting__WritesPerMinute` sai com exit 1 e
  mensagem sem pilha.

### Limpeza

Contêineres `qaf14-*`, a rede `qaf14-net` e as imagens `qaf14-fase`, `qaf14-main` e
`curlimages/curl` removidos pelo coordenador. O volume do Compose não recebeu escrita. As cotações
manipuladas foram restauradas antes da remoção (md5 igual ao inicial).

## Correção e reexecução (08/12/2026)

Aprovada pelo Matheus e implementada pelo Codex, com o teste antes da correção:

- **A-1 corrigido.** `PositionRepository.AddAsync` traduz a violação da FK do título (SqlState
  `23503` na `FK_position_fixed_income_asset_asset_id`) para `ConcurrencyConflictException`: o aporte
  responde 409. Teste `Aporte_com_titulo_removido_entre_leitura_e_gravacao_e_recusado_sem_persistir`
  (PostgreSQL real), que falha com o `catch` desligado. **C06 reexecutado:** 150 rodadas, 149 com
  `DELETE 204 + POST 409` e 1 com `DELETE 409 + POST 201`; nenhum 500, nenhum aporte órfão.
- **B-1 corrigido.** `IndexAccumulation.Ipca` ganhou o `catch (OverflowException)` da D-2, sem
  mudar nenhuma conta. Testes de Domain (produto que cabe, produto que estoura e só o percentual
  estourando) e de Api (400 no acumulado). **X03 reexecutado:** 400 com a mensagem do `Pow` onde
  antes dava 500; projeções e resumo com a mesma virada de antes.
- **B-3 corrigido.** README e ESPECIFICACAO citam `PATCH` no limite de escritas.

Testes: 1045 verdes (Domain 538, Application 211, Infrastructure 180, Api 108, Architecture 8), build
sem warning; mutation score do Domain 96,64%.

Novo risco da reexecução (baixa): cada aporte que perde a corrida contra o `DELETE` deixa uma linha
`fail: Microsoft.EntityFrameworkCore.Update` no log, registrada pelo próprio EF antes da tradução para
409. O cliente recebe 409; o ruído fica só no log.

**Veredito após a correção: sem bugs de severidade alta ou média.** Ficam B-2 (baixa) e os riscos
acima registrados.

## Proposta de correção (original, antes da reexecução)

Para A-1 e B-1 (alta e média), uma rodada de correção com o teste automatizado antes:

- **A-1.** `PositionRepository.AddAsync` traduz também a violação da FK do título
  (`DbUpdateException` com `PostgresException` `23503` na constraint do título) para
  `ConcurrencyConflictException`, e o aporte responde 409, como as demais disputas da RN-06. Testes:
  Infrastructure com dois contextos contra PostgreSQL real (título removido entre a leitura e a
  gravação do aporte → `ConcurrencyConflictException`) e Application (409 no caso de uso).
- **B-1.** `IndexAccumulation.Ipca` ganha o mesmo `catch (OverflowException)` da D-2 (produto e
  `ToPercentage`), sem reordenar a conta. Testes: Domain (produto acima do `decimal` → `DomainException`
  com a mensagem do `Pow`, e o lado que cabe) e Api (acumulado de IPCA estourado responde 400).
- **B-2 e B-3 (baixa)** ficam registrados. B-3 é uma linha no README e na ESPECIFICACAO e pode
  entrar junto.
