# QA exploratório — F18: Login e carteira por pessoa

Executado em 24/12/2026 pelo roteiro `docs/QA-F18-ROTEIRO.md`, revisado antes pelo `revisor-seguranca` (18 lacunas, todas
incorporadas). Foram duas partes em paralelo, cada uma com Compose, bancos e portas próprios, sobre a árvore de trabalho:

- **Parte A** (`docs/QA-F18-parteA.md`), quem usa e quem ataca: cenários S-01 a S-11.
- **Parte B** (`docs/QA-F18-parteB.md`), quem opera: cenários S-12 a S-25.

## Veredito

**Nenhum bug de severidade alta ou média.** Nenhuma conta viu, mudou ou percebeu o que é da outra, e nenhuma perdeu
acesso, depósito ou valor. Não houve rodada de correção.

| Parte | Cenários | OK | Com BUG baixo | Não executado |
|---|---|---|---|---|
| A | 11 | 10 | 1 (S-01) | 0 |
| B | 14 | 14 | 1 observado na partida da API (B-1) | 0 |

Evidência principal:

- **Isolamento:** as 10 operações da carteira, nas duas direções, com o id da outra conta comparado ao de um id que não
  existe: status, corpo e cabeçalhos iguais, também com 267 pedidos ao mesmo tempo. A carteira da vítima ficou idêntica
  no banco. O número de consultas ao banco é o mesmo nos dois casos.
- **Sem login:** 168 de 168 tentativas da matriz recusadas. Setenta casos de cabeçalho estranho e token forjado, sem 200,
  500 nem 503.
- **Valores:** 127 comparações da carteira de A com e sem a de B, sem diferença.
- **Login fora:** quem já usava seguiu com 200 e 201. Na troca de chave, só 200 e 401.
- **Varredura:** 6800 pedidos da Parte A sem dado de outra conta, e log das duas partes sem token, senha, e-mail nem
  connection string.

## Bugs

| # | Severidade | Origem | Descrição | Recomendação |
|---|---|---|---|---|
| A1 | baixa | anterior à F18 | No Git Bash do Windows, o `docker run` da migration do `EXECUCAO.md` sai com código 125 e não migra, porque o `-w /src` vira um caminho do Windows. No PowerShell funciona. Reproduzido de novo na triagem | Dizer no `EXECUCAO.md` que no Git Bash o comando leva `MSYS_NO_PATHCONV=1` na frente |
| B1 | baixa | F18 | A API registra dois avisos de DataProtection em toda partida. O `AddAuthentication` registra o serviço, e a API não o usa: não há cookie nem dado protegido por essas chaves | Não esconder a categoria no log, porque o aviso passa a importar se um dia houver cookie. Basta uma frase no `EXECUCAO.md` |

## Riscos

Os dois são baixos e da fase.

| # | Risco | Recomendação |
|---|---|---|
| R-1 | Quem desiste da atualização e volta ao `36a1f78` lê um aviso do Compose que sugere `--remove-orphans`, e os contêineres do login continuam de pé | Uma frase em "Atualizar um ambiente que já existia", no `EXECUCAO.md` |
| R-2 | Com `Auth:Issuer` ou `Auth:Audience` errado, todo token bom recebe 401, e o log não diz por quê | Registrar o motivo da recusa, sem nada do token. É mudança de código, com teste, numa rodada própria |

A1, B1, R-1 e R-2 foram resolvidos em 25/12/2026, na rodada de fechamento da F18, como recomendado.

## Observações

- Com a máquina carregada, o primeiro pedido com token depois de recriar os contêineres levou 22,7 s uma vez. Nos três
  reinícios seguintes levou de 2,2 a 2,4 s.
- Um defeito do roteiro: o modo que conta consultas relia o log inteiro a cada medida, e o token venceu no meio. O caso foi
  refeito, com resultado igual nas duas contas.

As stacks `fixedincome-*` e `rende-*` e os volumes delas ficaram idênticos ao retrato de antes. As stacks de teste foram
removidas.
