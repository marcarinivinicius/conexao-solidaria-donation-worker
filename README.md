# conexao-solidaria-donation-worker

Worker do hackathon "Conexão Solidária": consome o evento
`DoacaoRecebidaEvent` publicado pelo
[`conexao-solidaria-campaign-api`](https://github.com/marcarinivinicius/conexao-solidaria-campaign-api)
via RabbitMQ e soma o valor doado ao `ValorTotalArrecadado` da campanha
correspondente no Postgres — é essa a peça que fecha o requisito de
"comunicação assíncrona": a API nunca escreve o valor arrecadado
diretamente, só publica o evento.

## Idempotência (redelivery do RabbitMQ)

`SomarValorArrecadadoAsync` é um upsert atômico (uma query só) contra a
tabela `doacoes_processadas` (schema do `campaign-api`, coluna
`AplicadoEm` nullable): a soma só roda na primeira vez que o worker toca
um `DoacaoId`, seja porque a linha é nova, seja porque o `campaign-api` já
tinha reservado ela antes (header `Idempotency-Key`, `AplicadoEm` ainda
nulo). Se o RabbitMQ reentregar a mesma mensagem depois de já aplicada, o
worker detecta (`AplicadoEm` preenchido) e não soma de novo — só loga e
faz ack. Ver `Data/CampanhaArrecadacaoRepository.cs` pro SQL completo.

## Por que não é uma Clean Architecture "completa"

O worker tem uma única responsabilidade (consumir a fila e rodar um
`UPDATE`), então não há Domain/Application separados aqui — seria uma
abstração sem necessidade real para ~100 linhas de lógica. O update é feito
via ADO.NET puro (`Npgsql`) direto na tabela `campanhas` já criada pelas
migrations da API, sem subir um segundo `DbContext`/EF Core só pra isso.

## Rodando localmente

**Pré-requisito**: [`conexao-solidaria-infra`](https://github.com/marcarinivinicius/conexao-solidaria-infra)
de pé (`docker compose up -d` naquele repo) e o
[`conexao-solidaria-campaign-api`](https://github.com/marcarinivinicius/conexao-solidaria-campaign-api)
rodando (é quem cria o schema `campanhas` via migrations).

### Autenticação no feed de pacotes (uma vez só)

```bash
export GITHUB_PACKAGES_TOKEN=ghp_xxx
dotnet nuget update source github-conexao-solidaria \
  --username marcarinivinicius \
  --password $GITHUB_PACKAGES_TOKEN \
  --store-password-in-clear-text
```

### Opção 1 — `dotnet run`

```bash
dotnet restore
dotnet run --project src/ConexaoSolidaria.DonationWorker
```

### Opção 2 — Docker Compose

```bash
docker compose build --secret id=nuget_token,env=GITHUB_PACKAGES_TOKEN
docker compose up -d
```

## Testando o fluxo ponta a ponta

1. Suba `infra`, depois `campaign-api`, depois este worker.
2. Autentique como `GestorONG` e crie uma campanha.
3. Autentique como `Doador`, cadastre-se e registre uma doação
   (`POST /api/v1/doacoes` na `campaign-api`).
4. Abra o RabbitMQ Management UI (`http://localhost:15672`) e veja a
   mensagem passando pela fila `conexao-solidaria.doacoes.donation-worker`.
5. Consulte `GET /api/v1/campanhas` (painel público) e confirme que
   `ValorTotalArrecadado` foi atualizado pelo worker.

## Deploy (GitOps)

Não existe mais `kubectl apply -k k8s/` neste repo. O deploy em Kubernetes
é feito pelo [`conexao-solidaria-infra`](https://github.com/marcarinivinicius/conexao-solidaria-infra),
que guarda o manifest (`Rollout` com canary por réplica — este worker não
tem Ingress, então o canary aqui não usa `trafficRouting`, só varia a
proporção de réplicas novas vs antigas).

O CI tem três partes com gatilhos diferentes:

| Gatilho | O que roda |
|---|---|
| Pull Request | Só `build-test` (build + `dotnet test`) — nenhuma imagem é criada |
| Push em `main` | `build-test` + build/push da imagem em `ghcr.io/marcarinivinicius/conexao-solidaria-donation-worker:main-<sha curto>` — **nenhum PR de deploy é aberto** |
| Push de uma tag `v*` (ex.: `v1.2.0`) | `build-test` + build/push da imagem com a tag de versão (`:v1.2.0`, nunca `:latest`) + abre PR em `conexao-solidaria-infra` bumpando pra essa tag |

Ou seja: toda imagem de commit fica rastreável no GHCR (satisfaz "gerar a
imagem Docker a cada push na main"), mas só uma tag de versão (`git tag
v1.2.0 && git push origin v1.2.0`) dispara o PR de deploy — commits
normais na `main` não promovem nada pro cluster. Quem promove a nova
imagem pro cluster depois do PR mergeado é o ArgoCD + Argo Rollouts.

```bash
git tag v1.0.0
git push origin v1.0.0
```

Requer o secret `INFRA_REPO_TOKEN` (Personal Access Token com escrita em
`conexao-solidaria-infra`) configurado neste repo em *Settings → Secrets
and variables → Actions*. Sem ele, o job `deploy` do CI falha com erro
claro na etapa de clone/push — não afeta build nem testes.

## Testes

```bash
dotnet test
```

Cobre o `DoacaoRecebidaConsumer`: evento válido soma o valor, campanha
inexistente não trava a fila (ack mesmo assim — reprocessar não resolveria),
doação já processada (redelivery) é ignorada sem duplicar, mensagem
malformada é descartada e valor zero/negativo é ignorado.
