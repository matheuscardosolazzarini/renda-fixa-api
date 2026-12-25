# Testes e qualidade

Como rodar os testes e o que cada frente garante. A contagem, a cobertura e o mutation score atuais ficam
só no [README](../README.md#qualidade-em-números); o detalhe de cada medição está no `VALIDACAO-Fx.md` da
fase.

Três frentes garantem o que os testes de unidade sozinhos não garantem: a persistência funciona de verdade
(integração), as camadas não se misturam (arquitetura) e os testes pegam erro (mutation testing).

**Índice**

- [Rodar os testes](#rodar-os-testes)
- [Cobertura](#cobertura)
- [O que os testes cobrem](#o-que-os-testes-cobrem)
- [Integração com PostgreSQL real](#integração-com-postgresql-real)
- [Login e carteira por conta](#login-e-carteira-por-conta)
- [Regras de arquitetura](#regras-de-arquitetura)
- [Mutation testing](#mutation-testing)

## Rodar os testes

```bash
dotnet test
```

O GitHub Actions os executa a cada push.

**Docker precisa estar em execução.** Os testes de repositório (`FixedIncome.Infrastructure.Tests`)
e de ponta a ponta (`FixedIncome.Api.Tests`) rodam contra um PostgreSQL 16 real, subido pelo
Testcontainers. Sem Docker, esses testes falham com a mensagem "Os testes de integração precisam
do Docker em execução. Inicie o Docker (e confira a variável DOCKER_HOST, se você a definiu) e rode
os testes de novo." Eles nunca são pulados. A mesma mensagem aparece para qualquer falha ao subir o
contêiner, e a exceção original fica como causa dela. O xUnit repete a falha em cada teste da
coleção (dezenas de vezes, com pilha): leia a primeira mensagem da saída e ignore o resto. Os
testes de `Domain`, `Application` e `Architecture` não dependem de Docker. Para rodar só esses:

```bash
dotnet test tests/FixedIncome.Domain.Tests
dotnet test tests/FixedIncome.Application.Tests
dotnet test tests/FixedIncome.Architecture.Tests
```

## Cobertura

O projeto `FixedIncome.Architecture.Tests` só verifica dependências entre camadas e não tem código de
produção próprio, por isso não entra na medição de cobertura.

Cobertura medida com o coverlet e o `coverlet.runsettings` do CI, projeto a projeto; cada linha da
tabela do README traz a cobertura do assembly da própria camada (os assemblies referenciados também são
instrumentados, mas não entram na conta). Migrations são excluídas da medição por serem código
gerado pelo `dotnet ef`; mantê-las no denominador faria a cobertura de Infrastructure cair para
cerca de 30% e comunicar algo falso sobre o que está de fato testado.

Não rode o `Architecture` com o coletor de cobertura: ele injeta nas DLLs um tipo que o NetArchTest não
carrega, e os testes falham. O CI roda esse projeto sem cobertura.

## O que os testes cobrem

Cada regra de negócio da [especificação](ESPECIFICACAO.md#regras-de-negócio) tem teste, incluindo as
seis fronteiras exatas da tabela regressiva de IR (180, 181, 360, 361, 720 e 721 dias) e cada invariante
de entidade violada individualmente.

Além dos testes automatizados, o fluxo foi validado manualmente contra o PostgreSQL real:
tipos de coluna, persistência dos enums como texto e a chave estrangeira com `RESTRICT`.
Até a F8, os testes de repositório usavam o provider InMemory, que não verifica nenhuma dessas
três coisas; desde a F9 eles rodam contra PostgreSQL real. Teste verde e
sistema correto continuam sendo afirmações diferentes.

**Sem biblioteca de mock nos testes.** Dublês, quando necessários, são classes
`private sealed` declaradas no próprio arquivo de teste. Testes de domínio não precisam de
nenhum, já que as entidades não têm dependência externa.

## Integração com PostgreSQL real

Cada coleção de testes sobe um contêiner `postgres:16` pelo Testcontainers, em porta aleatória, sem
depender de um banco rodando na máquina. A imagem é a Debian (glibc), a mesma do smoke test do
`release.yml`; o `docker-compose.yml` usa a `postgres:16-alpine`, menor, para o banco de
desenvolvimento. É a mesma versão do PostgreSQL, e nenhum teste depende da ordenação de texto, que é o
que muda entre as duas imagens.

Um banco-modelo recebe as migrations, e cada teste ganha um banco próprio copiado dele, descartado no
fim. Assim o teste enxerga o esquema real e nenhum teste vê os dados de outro.

## Login e carteira por conta

Os testes não precisam do `renda-fixa-auth` nem de rede externa. Um emissor de teste gera o par de chaves e
assina os tokens, e um servidor de JWKS em `127.0.0.1`, em porta aleatória, publica a chave pública. Nenhuma
chave fica no repositório. Nos testes da API, o cliente padrão manda o token de uma conta fixa; há um para
outra conta e um sem token.

- **Negado por padrão.** Um teste percorre todas as rotas registradas: as públicas precisam ser iguais a uma
  lista fixa, e as outras respondem 401 sem token. Abrir uma rota exige mudar o teste.
- **Token.** Cada recusa da RN-23 tem, ao lado, um token válido que só difere no campo testado. Outros
  conferem que o token não aparece no log e que só a recusa pelo emissor ou pela audiência gera aviso.
- **Chaves públicas.** O cache é testado contra um servidor HTTP de verdade, com relógio controlado: serviço
  fora do ar, lento, resposta grande demais, chave trocada e os limites de 5 segundos e de 5 minutos.
- **Duas contas.** As rotas que recebem id são tentadas com o id da outra conta: a resposta é igual à de um
  id que não existe, e os dados dela não mudam. Listas, resumo e teto só enxergam a própria conta.
- **Migração.** Banco vazio, banco com carteira (recusa sem alterar nada), depois do comando de limpeza e a
  volta. O teste lê o comando de limpeza do [EXECUCAO.md](EXECUCAO.md#apagar-a-carteira-antes-da-migration-da-f18):
  mudar aquela linha muda o teste.

## Regras de arquitetura

O projeto `FixedIncome.Architecture.Tests` usa o NetArchTest.Rules 1.3.2 para verificar as dependências
entre camadas: `Domain` não depende de outras camadas nem de pacotes de infraestrutura; `Application`
não depende de `Infrastructure` nem de `Api`; os controllers não dependem de `Infrastructure` nem de EF
Core; nenhum tipo de `Domain`, `Application` ou `Api` (controllers ou não) depende de `DbContext` nem
de Npgsql; e `Domain` e `Application` não dependem de `Microsoft.IdentityModel`, a biblioteca de token.
Como são testes comuns, uma violação quebra o build do CI. Não exige Docker.

## Mutation testing

O Stryker.NET altera o código do `Domain` (troca operadores, constantes, condições) e confirma que algum
teste falha a cada alteração. Um mutante que sobrevive indica uma regra sem teste que a proteja. A
ferramenta é `dotnet-stryker` 4.16.0, fixada em `.config/dotnet-tools.json`. O limite está em
`stryker-config.json`: score abaixo de 80% reprova o comando (`break`).

Na F9, a medição de partida deu 82,76%, antes dos testes acrescentados para os mutantes sobreviventes, e a
final 99,33%, com 2 sobreviventes aceitos, que só diferem no ruído da 28ª casa decimal do `DecimalMath`. O
valor atual está no README. Mutante equivalente (que não muda o comportamento) só é
desabilitado com um comentário `// Stryker disable once <Mutador> : <motivo>`, uma exceção
justificada no próprio código.

Rode **sempre de dentro de `tests/FixedIncome.Domain.Tests`**, onde está o `stryker-config.json`:

```bash
dotnet tool restore
cd tests/FixedIncome.Domain.Tests
dotnet stryker
```

Da raiz do repositório o Stryker entra no modo solution, mutando todos os projetos e rodando os
testes com Docker: passa de 10 minutos. De `tests/` ou de `src/FixedIncome.Domain` ele falha
sem dizer onde rodar. Dentro de `tests/FixedIncome.Domain.Tests` leva cerca de 2 minutos.

O relatório HTML e o JSON ficam em `tests/FixedIncome.Domain.Tests/StrykerOutput/<data>/reports/`.
O Stryker restaura e compila o projeto de testes sozinho, e não precisa de Docker. Cada execução
cria uma pasta nova com cerca de 2,3 MB; a pasta `StrykerOutput/` é ignorada pelo Git e pelo
`docker build`, e pode ser apagada a qualquer momento:

```bash
rm -rf tests/FixedIncome.Domain.Tests/StrykerOutput
```

O workflow `.github/workflows/mutation.yml` roda o mesmo comando toda segunda-feira às 06:00 UTC (03:00
em Brasília), e também pode ser disparado à mão pela aba Actions (`workflow_dispatch`). O GitHub só
segue o `schedule` do arquivo que está na `main`: mudança de horário em outra branch não tem efeito até
o merge. Ele não roda a cada push: uma queda de score aparece na execução semanal, não no push que a
causou. O relatório é publicado como artefato `stryker-report`, retido por 30 dias, mesmo quando o score
fica abaixo do limite.
