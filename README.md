# Controle de Investimentos em Renda Fixa

![CI](https://github.com/matheuscardosolazzarini/renda-fixa-api/actions/workflows/ci.yml/badge.svg) ![Release](https://github.com/matheuscardosolazzarini/renda-fixa-api/actions/workflows/release.yml/badge.svg)

API em .NET 8 que consolida uma carteira de renda fixa e calcula quanto sobra para o investidor depois do
IOF e do imposto de renda. É a API usada pelo app
[Rende](https://github.com/matheuscardosolazzarini/renda-fixa-web), feito em Angular.

## O problema

Investidor pessoa física com títulos em mais de uma corretora não tem visão consolidada da carteira. Cada
instituição mostra apenas os próprios papéis, e o cálculo de rentabilidade líquida, que depende de prazo,
indexador e tributação, fica por conta do investidor.

Esta API centraliza o cadastro dos títulos, registra os aportes e projeta a posição para uma data de
referência, já descontado o imposto devido.

## O que a API faz

- Cadastra CDB, LCI, LCA e Tesouro Direto e registra os aportes de cada título.
- Calcula rentabilidade prefixada, em percentual do CDI e IPCA+, em dias úteis, com o calendário de
  feriados da ANBIMA.
- Aplica a tabela regressiva de IR, o IOF dos resgates com menos de 30 dias e as isenções de cada tipo de título.
- Projeta um aporte, um título ou a carteira inteira para uma data, inclusive futura.
- Importa do Banco Central as cotações de CDI e IPCA e devolve a variação acumulada e a mensal.
- Responde os erros em português, com o texto pronto para a pessoa e os campos que causaram o erro.
- Exige o token de acesso emitido pelo serviço de login,
  [renda-fixa-auth](https://github.com/matheuscardosolazzarini/renda-fixa-auth), e mostra a cada conta só a
  própria carteira. As cotações e o `/health` são públicos.

Ficam de fora resgate parcial e marcação a mercado. As rotas, as regras e os erros estão em
[docs/API.md](docs/API.md).

## Como rodar

Com Docker e Git, o Compose do app sobe tudo num comando: PostgreSQL, migration, API e app.

```bash
git clone https://github.com/matheuscardosolazzarini/renda-fixa-web.git
cd renda-fixa-web
docker compose up -d
```

Abra `http://localhost:8090`. Na primeira vez, a importação das cotações pode levar até 3 minutos. O
Compose do app fixa a versão da API com que foi testado, que pode estar atrás desta `main`: hoje é uma
anterior ao login, porque o app ainda não tem a tela de entrada.

Para subir a API e o serviço de login a partir deste código, com o Swagger, siga
[docs/EXECUCAO.md](docs/EXECUCAO.md#a-api-com-docker-sem-instalar-o-sdk). Quem já tinha esse ambiente precisa
antes ler [como atualizar](docs/EXECUCAO.md#atualizar-um-ambiente-que-já-existia): a carteira antiga tem de
ser apagada.

## Exemplo de chamada

Um CDB prefixado a 10% ao ano, com R$ 1.000 aplicados em 01/04/2025. Quanto ele vale em 22/04/2025?

```
GET /api/positions/{id}/projection?referenceDate=2025-04-22
Authorization: Bearer <token>
```

```json
{
  "statusCode": 200,
  "success": true,
  "message": null,
  "data": {
    "positionId": "7c1f0e52-3a4b-4e0d-9b8a-2d5c6f1a9e01",
    "assetId": "b3d2a6f4-81c7-4a52-8f3e-0c9d7e4b5a12",
    "investedAmount": 1000,
    "grossAmount": 1004.93,
    "grossYield": 4.93,
    "taxRate": 22.5,
    "taxAmount": 0.78,
    "netAmount": 1002.67,
    "elapsedDays": 21,
    "businessDays": 13,
    "iofRate": 30,
    "iofAmount": 1.48,
    "isEstimated": false,
    "referenceDate": "2025-04-22",
    "applicationDate": "2025-04-01",
    "isProjected": false,
    "netYield": 2.67,
    "nextTaxRate": 20.0,
    "nextTaxRateDate": "2025-09-29",
    "iofFreeDate": "2025-05-01"
  },
  "fields": []
}
```

Dos R$ 4,93 de rendimento, R$ 1,48 vão para o IOF e R$ 0,78 para o IR. A resposta também diz quando o IOF
acaba e quando a alíquota de IR cai para 20%.

## Arquitetura

```
src/
  FixedIncome.Domain          entidades, invariantes, regras de cálculo
  FixedIncome.Application     casos de uso, DTOs, interfaces de repositório
  FixedIncome.Infrastructure  EF Core, repositórios, importação das cotações
  FixedIncome.Api             controllers, middleware, injeção de dependência
tests/
  FixedIncome.Domain.Tests
  FixedIncome.Application.Tests
  FixedIncome.Infrastructure.Tests
  FixedIncome.Api.Tests
  FixedIncome.Architecture.Tests
```

As dependências apontam para dentro: `Api → Application → Domain`, com `Infrastructure` implementando as
interfaces declaradas em `Application`. O `Domain` não referencia nenhum projeto nem pacote de
infraestrutura. Essas regras são [testes automatizados](docs/TESTES.md#regras-de-arquitetura): uma violação
quebra o build.

## Decisões técnicas

**Cálculo no domínio, não no caso de uso.** Rentabilidade, IOF e IR independem de orquestração e precisam
ser testáveis sem infraestrutura. Ficam na entidade `Position` e em objetos de valor do domínio, como as
tabelas `IncomeTaxTable` e `IofTable`.

**`decimal` em todo o cálculo, inclusive na potência.** `decimal` representa valores de base 10 com
exatidão, diferente de `double`. O `Math.Pow` só aceita `double` e perderia casas que aparecem no valor
final. Por isso a potência com expoente fracionário é calculada em `decimal`, em `DecimalMath`, com cerca de
26 dígitos corretos e sem pacote externo.

**O total é a soma das parcelas já arredondadas.** Arredondar a soma dos valores brutos daria uma diferença
de centavos em relação à lista que a pessoa vê, e isso é lido como erro do sistema.

**Migration aplicada à parte, não na inicialização.** `Database.Migrate()` na partida é cômodo, mas com
várias instâncias duas podem migrar ao mesmo tempo, e uma falha de migration impede a API de subir. A
migration roda uma vez, por comando ou pela imagem de migração publicada junto com a da API.

**Um só formato de resposta, inclusive nos erros do framework.** Por padrão, o `[ApiController]` responde
`ProblemDetails` quando recusa a requisição antes do controller: campo ausente, GUID malformado, data
inválida. Isso quebraria o contrato no erro mais comum de uma integração, então a fábrica dessa resposta foi
substituída. O 404 de rota inexistente, o 405 e o 415, que o framework devolve sem corpo ou como
`ProblemDetails`, são reescritos no envelope por `UseStatusCodePages`, só quando a resposta está vazia.

As demais estão em [docs/API.md](docs/API.md#decisões-de-implementação).

## Qualidade em números

Medição de 25/12/2026, no fechamento da F18.

| Camada | Testes | Linha | Ramo |
|---|---|---|---|
| Domain | 840 | 98,6% | 100% |
| Application | 267 | 96,0% | 97,3% |
| Infrastructure | 245 | 97,4% | 97,6% |
| Api | 778 | 99,7% | 97,8% |
| Architecture | 8 | não se aplica | não se aplica |
| **Total** | **2138** | | |

- **Mutation score do Domain: 96,30%**, com 23 mutantes sobreviventes
  ([validação da F18](docs/VALIDACAO-F18.md)). O Stryker.NET altera o código e confere se algum teste falha;
  abaixo de 80%, o comando reprova.
- Os testes de repositório e os de ponta a ponta rodam contra um PostgreSQL 16 real, com Testcontainers.
- A cada merge na `main` que muda o código, a imagem só vira `latest` depois de um smoke test com banco
  limpo.

Como rodar e o que cada frente garante: [docs/TESTES.md](docs/TESTES.md).

## Processo

O projeto usa Spec-Driven Development. Cada fase começa por uma especificação versionada em `docs/`, com
escopo, critérios de aceite e restrições. A implementação vem depois, com os testes antes do código, e passa
por revisão, validação independente e QA exploratório. O histórico de commits segue essa sequência.

O trabalho tem assistência de IA, com regras escritas: as convenções estão em [CLAUDE.md](CLAUDE.md), e os
agentes, comandos e procedimentos recorrentes, em [.claude/](.claude/). Assim o padrão é o mesmo em toda
sessão, sem depender de instrução repetida.

Ao final da F5, uma [auditoria completa](docs/AUDITORIA-GERAL.md) verificou a integridade das camadas, o
contrato HTTP com dezenove entradas malformadas e cada regra de negócio de ponta a ponta. Os defeitos
encontrados foram corrigidos antes de seguir.

## Documentação

- [API](docs/API.md): rotas, regras de cálculo, erros e exemplos de resposta.
- [Execução](docs/EXECUCAO.md): Docker, SDK, configuração e imagem publicada.
- [Testes](docs/TESTES.md): como rodar, integração, arquitetura e mutation testing.
- [Nuvem na AWS](docs/NUVEM-AWS.md): ambiente temporário em Terraform. Testado em emulador; a validação numa
  conta real está pendente.
- [Especificação](docs/ESPECIFICACAO.md): a fonte das regras de negócio.
- [Roadmap](docs/ROADMAP.md): as fases, com a evidência de cada critério.

## Stack

.NET 8, ASP.NET Core, Entity Framework Core 8, PostgreSQL 16, Docker, GitHub Actions, Terraform, xUnit,
Testcontainers, NetArchTest e Stryker.NET.
