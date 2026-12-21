# Flowa Challenge — OrderGenerator & OrderAccumulator

Duas aplicações C# independentes que trocam ordens via FIX 4.4: o OrderGenerator envia ordens a partir de um formulário web, e o OrderAccumulator calcula a exposição financeira por símbolo e aceita ou rejeita cada uma.

>  This is a challenge by [Coodesh](https://coodesh.com/)

## Início rápido

Requer somente Docker com Docker Compose: as imagens trazem o .NET, o Node e o PostgreSQL. Na raiz do repositório:

```bash
docker compose up --build
```

Quando o log mostrar `FIX session ... logged on`, abra http://localhost:5173 e envie uma compra de 1000 PETR4 a 35,50: o resultado é "Aceita", e o painel abaixo do formulário passa a mostrar a exposição de PETR4 (R$ 35.500,00, se ela estava zerada). Para ver uma rejeição por limite, siga [Ver o limite de exposição](#ver-o-limite-de-exposição).

Para encerrar: `Ctrl+C` e `docker compose down`, que mantém as ordens gravadas (`docker compose down -v` apaga as ordens e as sessões FIX). Mais detalhes em [Execução](#execução); build e testes em [Build e testes](#build-e-testes).

### Serviços iniciados individualmente

Sem as imagens das aplicações, com recarga mais rápida durante o desenvolvimento. Requer o .NET SDK 10, o Node.js e o Docker (só para o PostgreSQL), nas versões de [Pré-requisitos](#pré-requisitos); cada aplicação em um terminal, na raiz do repositório, encerrando com `Ctrl+C`:

```bash
docker compose -f compose.yaml -f compose.local-db.yaml up -d postgres   # PostgreSQL em 127.0.0.1:5432
dotnet run --project src/OrderAccumulator                                # http://localhost:5078
dotnet run --project src/OrderGenerator                                  # http://localhost:5077
cd src/OrderGenerator.Web && npm ci && npm run dev                       # http://localhost:5173
```

O PostgreSQL é o mesmo da execução com Compose (mesmo volume): as ordens gravadas aparecem nas duas formas, e `docker compose down -v` apaga as de ambas. Não use junto com o Compose completo: os dois usam as portas 5077, 5078 e 5173. Detalhes em [Execução individual](#execução-individual) e [Frontend](#frontend).

## Estado atual

A ordem sai do formulário, é enviada ao OrderAccumulator como **NewOrderSingle** e a resposta (**ExecutionReport**) aparece na página. Abaixo do formulário, a página mostra a exposição gravada de cada símbolo, e uma segunda aba lista as ordens avaliadas, ambas consultadas no OrderAccumulator.

**Regra financeira:** a exposição de cada símbolo é a soma de preço × quantidade das compras aceitas menos a das vendas aceitas. O limite é de R$ 100.000.000 por símbolo, em valor absoluto: uma ordem que levaria a exposição além dele é rejeitada e não é contabilizada; atingir exatamente o limite é permitido. A quantidade de uma ordem aceita é contabilizada por inteiro (ver `docs/ARCHITECTURE.md`).

- OrderGenerator: aplicação ASP.NET Core que expõe `GET /health` (retorna `Healthy`) e `POST /api/orders`, que valida a ordem, identificada por uma chave do cliente (`Idempotency-Key`), envia-a ao OrderAccumulator via FIX e aguarda a resposta por até 10 s.
- OrderGenerator.Web: frontend React com formulário de nova ordem que consome `POST /api/orders` e apresenta o resultado (aceita, rejeitada com o motivo, dados inválidos, indisponível, resultado desconhecido ou falha). Quando não se sabe o resultado, permite reenviar a mesma ordem sem risco de duplicá-la. Um painel mostra a exposição de cada símbolo, consumindo `GET /api/exposures` do OrderAccumulator, e é atualizado ao abrir a página e após cada envio ou reenvio. A aba "Histórico" lista as ordens avaliadas, consumindo `GET /api/orders` do OrderAccumulator, com filtros, ordenação e paginação.
- OrderAccumulator: aplicação ASP.NET Core que aceita a sessão FIX (acceptor), avalia cada NewOrderSingle e responde com um ExecutionReport `New` ou `Rejected`. Ordens com símbolo, lado, tipo, quantidade ou preço não suportados são sempre rejeitadas. Expõe também, somente leitura, `GET /api/exposures`, com a exposição gravada de cada símbolo, e `GET /api/orders`, com as ordens avaliadas, paginadas.
- Persistência: o OrderAccumulator grava em PostgreSQL as ordens avaliadas e a exposição de cada símbolo, na mesma transação. Os dados são mantidos quando as aplicações reiniciam.
- Sessão FIX: o OrderGenerator (initiator) conecta-se ao OrderAccumulator (acceptor) via QuickFIX/n. Cada aplicação inicia sem depender da outra; o initiator tenta conectar a cada 5 s até conseguir e reconecta sozinho após quedas. Ao encerrar, cada lado envia Logout antes de desconectar. A sessão é guardada em disco: depois de uma queda ou reinício, as mensagens que faltaram são pedidas e reenviadas pelo próprio protocolo, e uma ordem reenviada não é contabilizada duas vezes (ver [Recuperação após falhas](#recuperação-após-falhas)).
- Documentação das duas APIs com OpenAPI e Swagger UI (somente em Development).

## Tecnologias

- C# / .NET 10 (SDK fixado via `global.json`, com roll forward para a feature band mais recente)
- ASP.NET Core (OrderGenerator e OrderAccumulator)
- QuickFIX/n 1.14.1 (`QuickFIXn.Core` e `QuickFIXn.FIX44`), FIX 4.4, nas duas aplicações
- PostgreSQL 18 e Entity Framework Core 10 (`Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4), somente no OrderAccumulator
- Microsoft.AspNetCore.OpenApi 10.0.16 (documento OpenAPI) e Swashbuckle.AspNetCore.SwaggerUI 10.3.1 (interface Swagger UI), nas duas aplicações
- xUnit, Microsoft.AspNetCore.Mvc.Testing e Testcontainers (testes)
- Frontend: React 19, TypeScript, Vite 8 e oxlint (lint), com npm; CSS simples e hooks nativos, sem bibliotecas de runtime adicionais
- Testes de frontend: Vitest, Testing Library (React, user-event, jest-dom) e jsdom
- Qualidade: Stryker.NET 5.2.0 (testes de mutação, ferramenta local do .NET) e GitHub Actions (integração contínua)

## Estrutura

```
FlowaChallenge.sln
src/OrderGenerator/           Aplicação ASP.NET Core
src/OrderGenerator.Web/       Frontend React + TypeScript (Vite)
src/OrderAccumulator/         Aplicação ASP.NET Core (acceptor FIX e consulta da exposição)
tests/OrderGenerator.Tests/   Testes xUnit do OrderGenerator
tests/OrderAccumulator.Tests/ Testes xUnit do OrderAccumulator
tests/FlowaChallenge.IntegrationTests/ Testes xUnit com as duas aplicações conectadas via FIX
compose.yaml                  Execução local de todos os serviços com Docker Compose
compose.local-db.yaml         Opcional: publica o PostgreSQL em 127.0.0.1, para a execução individual
dotnet-tools.json             Ferramentas locais do .NET (dotnet-ef e Stryker.NET)
.github/workflows/ci.yml      Integração contínua (GitHub Actions)
```

## Pré-requisitos

- .NET SDK 10.0.100 ou superior na linha 10.0
- Node.js 20.19+ ou 22.12+ (testado com 24.22.1) e npm (testado com 11.19.1), para o frontend
- Docker com Docker Compose (testado com Docker 29.9 e Compose v5.7), para executar tudo de uma vez, para o PostgreSQL e para os testes que usam banco

## Build e testes

```bash
dotnet restore FlowaChallenge.sln
dotnet build FlowaChallenge.sln --no-restore
dotnet test FlowaChallenge.sln --no-build
```

Parte dos testes usa um PostgreSQL real, criado pelo Testcontainers e removido ao final: o Docker precisa estar em execução, e a primeira vez baixa a imagem. Para rodar somente os demais, sem Docker:

```bash
dotnet test FlowaChallenge.sln --no-build --filter "Category!=Database"
```

Frontend:

```bash
cd src/OrderGenerator.Web
npm ci
npm run lint
npm test
npm run build
```

Os testes da sessão FIX sobem uma contraparte QuickFIX/n dentro do próprio projeto de teste, em portas livres e com intervalos de 1 s, e cobrem Logon, Heartbeat, reconexão, inicialização sem contraparte e Logout no encerramento; a validação da seção `Fix` também é testada nas duas aplicações. Também cobrem o mapeamento das mensagens, validadas contra o dicionário FIX 4.4, e os resultados do envio (aceita, rejeitada, sem sessão, sem resposta, queda da sessão). Os testes de integração executam as duas aplicações no mesmo processo, de `POST /api/orders` até o banco e a resposta do OrderAccumulator. Também simulam quedas antes e depois de a ordem ser gravada, perda da conexão antes da resposta e reinício de cada aplicação, e verificam o reenvio das mensagens e a exposição. O reenvio da mesma ordem com a mesma chave é testado após resposta perdida, falha antes da gravação e reinício do OrderGenerator, junto com o reenvio do protocolo, em requisições simultâneas e com outros dados, sempre conferindo que ela é contabilizada uma vez. Os testes com banco cobrem migrations, constraints, atomicidade, ordens concorrentes perto do limite e ordens repetidas. A consulta da exposição é testada do envio da ordem até `GET /api/exposures`, inclusive durante o processamento de uma ordem, após rejeição, reenvio e reinício, e com a aplicação real iniciando HTTP e FIX só depois do banco; seu documento OpenAPI é conferido com a resposta real. O histórico é testado no banco real (páginas, total, página além da última, cada ordenação nas duas direções, empates sem repetir nem pular ordens, filtros e combinações, leitura sem esperar uma ordem em processamento e os índices criados pela migration), nos parâmetros (cada valor inválido com a chave e a mensagem do erro) e no fluxo completo, do envio até `GET /api/orders`, inclusive após resposta perdida, reenvio e reinício. Os testes HTTP do OrderGenerator removem o initiator FIX, para não tentar conectar em `127.0.0.1:9878`.

Os testes do frontend ficam em `src/OrderGenerator.Web/tests/` (estrutura espelhando `src/`) e cobrem as regras de validação e máscaras, o cliente da API (com `fetch` simulado), os componentes e estados da tela, e quando a chave da ordem é trocada ou repetida, além do painel de exposição (consulta, prazo, respostas fora de ordem e falhas), das abas (clique, teclado e endereço, sem perder o formulário), do histórico (filtros, ordenação, paginação, vazios e falhas independentes da exposição) e do proxy do Vite, testado com o Vite real e dois servidores locais. O `npm test` executa `scripts/test.mjs`, que inicia o Vitest com a letra da unidade em maiúsculo: no Windows, um terminal aberto em `c:\...` faria o Vitest carregar duas cópias do seu runner e todas as suítes falhariam.

## Qualidade

### Integração contínua

O workflow `.github/workflows/ci.yml` (GitHub Actions) está configurado para rodar a cada pull request e a cada push na `main`, em dois jobs: build e testes .NET em Release, incluindo os testes com PostgreSQL (o Testcontainers usa o Docker do runner), e, no frontend, `npm ci`, lint, testes e build.

### Testes de mutação (Stryker.NET)

O Stryker.NET altera o código de produção (cria "mutantes") e confere se algum teste falha com cada alteração. Ele fica no manifesto de ferramentas locais, e cada projeto de teste de unidade tem um `stryker-config.json` com os arquivos alterados: domínio, serviços de aplicação e conversão das mensagens FIX e, no OrderGenerator, também a leitura e a validação da entrada da API. No OrderAccumulator, os testes com banco ficam de fora, por serem lentos; por isso o `OrderProcessingService`, coberto só por eles, aparece como sem cobertura.

```bash
dotnet tool restore
cd tests/OrderGenerator.Tests      # ou tests/OrderAccumulator.Tests
dotnet stryker
```

O relatório HTML fica em `StrykerOutput/<data>/reports/mutation-report.html`, dentro do projeto de teste. Na máquina de desenvolvimento, a execução levou cerca de 19 min no OrderGenerator e 6 min no OrderAccumulator. Os resultados medidos estão em `docs/ARCHITECTURE.md`.

### Análise estática (SonarQube, opcional)

Roteiro para analisar o backend (C#, com cobertura) e o frontend (TypeScript) num SonarQube local e descartável. Nada disso fica no repositório. Os comandos são para bash; no Git Bash do Windows, defina antes `export MSYS_NO_PATHCONV=1`, para que argumentos como `/k:` não sejam convertidos em caminhos.

1. Suba o servidor e aguarde `"status":"UP"` (cerca de 3 min):

   ```bash
   docker run -d --name sonarqube -p 127.0.0.1:9000:9000 sonarqube:community
   curl http://127.0.0.1:9000/api/system/status
   ```

2. Em http://127.0.0.1:9000, entre com `admin`/`admin`, defina a nova senha pedida e gere um token em *My Account → Security*. Guarde-o numa variável, sem gravá-lo em arquivo:

   ```bash
   export SONAR_TOKEN=<token gerado>
   ```

3. Instale o scanner .NET. Não é preciso ter Java: o servidor fornece o Java na primeira análise.

   ```bash
   dotnet tool install --global dotnet-sonarscanner
   ```

4. Analise o backend, na raiz do repositório. Os testes geram a cobertura; os que usam banco precisam do Docker.

   ```bash
   dotnet sonarscanner begin /k:flowa-backend /d:sonar.host.url=http://127.0.0.1:9000 \
     /d:sonar.token="$SONAR_TOKEN" \
     /d:sonar.exclusions="**/Migrations/**,src/OrderGenerator.Web/**" \
     /d:sonar.cs.opencover.reportsPaths="tests/**/TestResults/**/coverage.opencover.xml"
   dotnet build FlowaChallenge.sln --no-incremental
   dotnet test FlowaChallenge.sln --no-build --collect "XPlat Code Coverage" -- \
     DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=opencover
   dotnet sonarscanner end /d:sonar.token="$SONAR_TOKEN"
   ```

5. Analise o frontend com o scanner em container, também na raiz:

   ```bash
   docker run --rm --add-host=host.docker.internal:host-gateway \
     -e SONAR_HOST_URL=http://host.docker.internal:9000 -e SONAR_TOKEN="$SONAR_TOKEN" \
     -v "$(pwd)/src/OrderGenerator.Web:/usr/src:ro" sonarsource/sonar-scanner-cli \
     -Dsonar.projectKey=flowa-frontend -Dsonar.sources=src -Dsonar.tests=tests \
     -Dsonar.exclusions="**/node_modules/**,**/dist/**" -Dsonar.working.directory=/tmp/scannerwork
   ```

6. Veja os projetos `flowa-backend` e `flowa-frontend` em http://127.0.0.1:9000. Depois, remova o servidor e os arquivos gerados:

   ```bash
   docker rm -fv sonarqube
   rm -rf .sonarqube tests/*/TestResults
   ```

## Execução

### Todos os serviços com Docker Compose (desenvolvimento local)

Na raiz do repositório:

```bash
docker compose up --build
```

Sobe quatro serviços: `postgres` (banco do OrderAccumulator), `orderaccumulator` (acceptor FIX e API de exposição, em Development), `ordergenerator` (API em Development) e `web` (frontend no servidor de desenvolvimento do Vite, com o proxy para as duas APIs dentro da rede do compose). As portas ficam acessíveis apenas em `127.0.0.1`:

- Frontend: http://localhost:5173
- API do OrderGenerator: http://localhost:5077 (`/health`, `/api/orders`, `/swagger`)
- API do OrderAccumulator: http://localhost:5078 (`/api/exposures`, `/api/orders`, `/swagger`)

A sessão FIX usa a rede interna do compose (`ordergenerator` conecta em `orderaccumulator:9878`); a porta 9878 e a do PostgreSQL não são publicadas no host. O OrderAccumulator espera o banco ficar pronto, aplica as migrations e só então aceita a sessão FIX. Os logs de cada serviço (`docker compose logs ordergenerator`) mostram o Logon e o Logout da sessão.

Na primeira inicialização, o log do `orderaccumulator` mostra um `fail` do Entity Framework Core ao consultar `__EFMigrationsHistory`. É esperado: a tabela ainda não existe e é criada em seguida (`Database ready: migrations applied`).

Sempre que os serviços sobem, o `ordergenerator` inicia antes do `orderaccumulator`, que espera o banco. Até lá, o log do `ordergenerator` mostra, a cada tentativa de conexão, um `fail` do QuickFIX/n, como `Name or service not known` enquanto o nome do serviço ainda não existe na rede do Compose. A conexão é feita sozinha em seguida (`logged on`).

A senha do banco tem um valor padrão, apenas para desenvolvimento. Para trocá-la, defina `POSTGRES_PASSWORD` antes de criar o volume, pois o PostgreSQL só a aplica na criação, e mantenha a variável definida nas execuções seguintes.

#### Ver o limite de exposição

Com a exposição zerada, envie pela página, sempre para o mesmo símbolo:

1. Quatro compras de 50.000 a 500,00 (R$ 25.000.000 cada): todas aceitas; a exposição chega a exatamente R$ 100.000.000.
2. Uma compra de 1 a 0,01: rejeitada, com o motivo "O limite de exposição financeira do símbolo seria ultrapassado."
3. Uma venda de 1 a 0,01: aceita, pois reduz a exposição.

O painel acompanha cada passo: 25%, 50%, 75% e 100% com "Limite atingido"; depois da venda, 99,99% com "Próximo do limite", que aparece a partir de 80% (o percentual nunca é arredondado para cima). Na aba "Histórico", as seis ordens aparecem da mais recente para a mais antiga, a rejeitada com o motivo e impacto zero na exposição.

A exposição é mantida entre execuções; uma rejeição inesperada pode vir de ordens anteriores. Para voltar a zero, **apagando todas as ordens gravadas** e também as sessões FIX: `docker compose down -v`.

#### Outros resultados

Os demais resultados podem ser vistos na página agindo sobre o OrderAccumulator:

| Comando | Resultado de uma nova ordem |
|---|---|
| `docker compose stop orderaccumulator` | Serviço indisponível: a ordem não é enviada (volte com `start`) |
| `docker compose pause orderaccumulator` | Resultado desconhecido após 10 s, se enviada logo após o comando (volte com `unpause`) |

Resultado desconhecido não é rejeição: ao voltar, o OrderAccumulator processa a ordem, e ela passa a contar na exposição se for aceita. Com o OrderAccumulator parado ou pausado, o painel mostra a exposição como indisponível (ou os últimos valores lidos, com o aviso de que podem estar desatualizados), e o envio de ordens continua disponível.

#### Reenviar uma ordem com segurança

1. `docker compose pause orderaccumulator`
2. Logo após o comando, envie uma ordem pela página: resultado desconhecido após 10 s.
3. `docker compose unpause orderaccumulator`
4. Clique em "Reenviar com segurança": a página mostra a decisão, com o mesmo ID da ordem, contabilizada uma única vez.

O reenvio repete a chave e os dados originais, mesmo que o formulário tenha sido alterado.

#### Recuperação após falhas

Para ver uma ordem ser recuperada depois de o processo ser morto:

1. `docker compose pause orderaccumulator`
2. Logo após o comando, envie uma ordem pela página: resultado desconhecido após 10 s.
3. `docker compose kill orderaccumulator` e `docker compose start orderaccumulator`

Sem nenhuma ação na página, o OrderAccumulator pede as mensagens que faltaram, e a ordem é reenviada, processada e contabilizada uma vez. Nos logs (`docker compose logs ordergenerator orderaccumulator`), ela aparece com `decision` no OrderAccumulator e `ExecutionReport ... ignored` no OrderGenerator: a resposta chegou, mas a requisição da página já tinha terminado.

`docker compose down` seguido de `up` mantém a exposição e as sessões. Limites dessa recuperação em `docs/ARCHITECTURE.md`.

Para encerrar: `Ctrl+C` e `docker compose down`, que mantém os dados do banco e as sessões FIX. As imagens copiam o código no build: após alterar o código, execute novamente com `--build`. Para ciclos rápidos com recarga automática, use a execução individual abaixo. Não é possível usar as duas formas ao mesmo tempo, pois ambas usam as portas 5077, 5078 e 5173.

### Execução individual

OrderGenerator (escuta em `http://localhost:5077` com o perfil de inicialização padrão):

```bash
dotnet run --project src/OrderGenerator
curl http://localhost:5077/health
```

OrderAccumulator, em outro terminal (escuta em `http://localhost:5078`; encerre com Ctrl+C). Ele exige o PostgreSQL, que pode ser o do Compose, publicado só em `127.0.0.1:5432` pelo arquivo opcional:

```bash
docker compose -f compose.yaml -f compose.local-db.yaml up -d postgres
dotnet run --project src/OrderAccumulator
```

Em Development, a conexão padrão usa esse banco; para outro banco ou senha, defina `Database__ConnectionString` (por exemplo, `Host=127.0.0.1;Database=order_accumulator;Username=flowa;Password=...`). Sem essa configuração ou sem o banco, o OrderAccumulator encerra sem aceitar ordens nem abrir a porta HTTP. Se a porta HTTP estiver ocupada, ele também não inicia, inclusive a sessão FIX.

As duas aplicações podem ser iniciadas em qualquer ordem. Enquanto o OrderAccumulator não estiver disponível, a API responde 503 às ordens e o log do OrderGenerator registra a cada tentativa um erro `Connection failed` do QuickFIX/n. Quando ambos estão no ar, os logs mostram `FIX session ... logged on`.

### Acompanhar uma ordem nos logs

Cada etapa registra uma linha iniciada por `Order <ID>`, com o mesmo ID exibido na página (é também o ClOrdID da mensagem FIX):

```bash
docker compose logs -f ordergenerator orderaccumulator
```

| Aplicação | Etapa |
|---|---|
| OrderGenerator | `received`: ordem recebida pela API |
| OrderGenerator | `sending NewOrderSingle` |
| OrderAccumulator | `NewOrderSingle received` |
| OrderAccumulator | `decision Accepted` ou `decision Rejected`, com o motivo e a exposição do símbolo |
| OrderAccumulator | `sending ExecutionReport`, com o OrderID gravado no banco |
| OrderGenerator | `ExecutionReport ... received after N ms` |
| OrderGenerator | `submission finished as ...` |

Falta de sessão, tempo esgotado, queda da sessão e respostas atrasadas aparecem como `warn`, com o mesmo ID. Na execução individual, as mesmas linhas aparecem no terminal de cada aplicação.

Para ver também as mensagens FIX brutas durante uma depuração local, defina `Logging__LogLevel__QuickFix=Information` na aplicação desejada.

### Configuração da sessão FIX

Seção `Fix` do `appsettings.json` de cada aplicação, que pode ser sobrescrita por variáveis de ambiente (por exemplo, `Fix__Host=orderaccumulator`):

| Aplicação | Chave | Padrão |
|---|---|---|
| OrderGenerator | `Host` / `Port` | `127.0.0.1` / `9878` |
| OrderGenerator | `SenderCompId` / `TargetCompId` | `ORDER_GENERATOR` / `ORDER_ACCUMULATOR` |
| OrderGenerator | `HeartbeatIntervalSeconds` / `ReconnectIntervalSeconds` | `15` / `5` |
| OrderGenerator | `OrderResponseTimeoutSeconds` | `10` (espera pelo ExecutionReport) |
| OrderAccumulator | `AcceptHost` / `Port` | `127.0.0.1` / `9878` |
| OrderAccumulator | `SenderCompId` / `TargetCompId` | `ORDER_ACCUMULATOR` / `ORDER_GENERATOR` |
| As duas | `FileStorePath` | `fix-store` (diretório da sessão, relativo ao de execução) |

O acceptor adota o intervalo de heartbeat proposto pelo initiator no Logon. Configuração inválida impede a inicialização com uma mensagem indicando a chave. Os logs internos do QuickFIX/n (categoria `QuickFix`) aparecem só a partir de `Warning`, o que mantém as mensagens FIX brutas fora dos logs padrão.

Em `FileStorePath`, cada aplicação guarda os números de sequência e as mensagens enviadas, com os dados das ordens. O diretório é criado na primeira execução e precisa de permissão de escrita: sem ela, a aplicação não inicia. Na execução individual, ele fica em `src/<aplicação>/fix-store`, fora do Git; no Compose, cada aplicação tem seu volume.

Os dois lados precisam concordar sobre a sequência. Se o diretório de um só for apagado, as primeiras tentativas de conexão falham com `MsgSeqNum too low`, e a sessão demora mais a voltar quanto mais mensagens tiverem sido trocadas. Para recomeçar as sessões do zero, apague as duas, com as aplicações paradas. As ordens gravadas e a exposição são mantidas, mas mensagens ainda não entregues se perdem:

```bash
docker compose down
docker volume rm flowa-challenge_ordergenerator-fix-store flowa-challenge_orderaccumulator-fix-store
```

Na execução individual, apague `src/OrderGenerator/fix-store` e `src/OrderAccumulator/fix-store`.

### API de ordens

Cada ordem precisa de um UUID novo no cabeçalho `Idempotency-Key`. Em Bash:

```bash
KEY=$(uuidgen)   # no Git Bash: KEY=$(powershell -c "[guid]::NewGuid().ToString()")
curl -X POST http://localhost:5077/api/orders \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: $KEY" \
  -d '{"symbol":"PETR4","side":"Buy","quantity":1000,"price":35.50}'
```

Em PowerShell:

```powershell
$key = [guid]::NewGuid().ToString()
Invoke-RestMethod -Method Post http://localhost:5077/api/orders `
  -ContentType 'application/json' `
  -Headers @{ 'Idempotency-Key' = $key } `
  -Body '{"symbol":"PETR4","side":"Buy","quantity":1000,"price":35.50}'
```

A chave identifica a ordem e volta como `orderId`. Repetir a requisição com a mesma chave e os mesmos dados devolve a decisão já tomada, sem contabilizar a ordem de novo; é assim que se reenvia uma ordem com resultado desconhecido. Uma chave nova é sempre uma ordem nova, mesmo com dados iguais. O formato é um único UUID diferente de zero, com hífens e sem aspas.

Campos: `symbol` (`PETR4`, `VALE3`, `VIIA4`), `side` (`Buy`, `Sell`), `quantity` (inteiro de 1 a 99999) e `price` (0.01 a 999.99, múltiplo de 0.01). Enums são aceitos somente pelo nome (sem diferenciar maiúsculas/minúsculas) e números somente como números JSON. O preço nunca é arredondado: um número que não pode ser representado exatamente (por exemplo, com precisão além de 28 dígitos) é recusado. Propriedades repetidas no mesmo corpo, inclusive com caixa diferente, também são recusadas.

| Status | Significado |
|---|---|
| 200 | Ordem respondida: `status` `Accepted` ou `Rejected`, com `orderId` e `message` (descrição em inglês). A rejeição inclui `rejectionReason`: `ExposureLimitExceeded` (limite excedido) ou `Other` |
| 400 | Requisição inválida (ValidationProblemDetails). `errors` usa o nome do campo: `<Campo> is required.` (ausente ou `null`), `<Campo> has an invalid value.` (valor que não pode ser lido) ou a mensagem da regra violada; problemas no corpo inteiro usam a chave `body`, e cabeçalho ausente ou inválido, a chave `Idempotency-Key` |
| 409 | `code` `SubmissionInProgress`: uma requisição com a mesma chave ainda aguarda resposta; esta não foi enviada. Repita depois |
| 422 | `code` `IdempotencyKeyReused`: a chave pertence a uma ordem com outros dados; esta não foi processada |
| 503 | Sem sessão FIX com o OrderAccumulator; esta requisição não foi enviada |
| 504 | Resultado desconhecido (`orderId` incluído). Para reenviar com segurança, repita a requisição com a mesma chave |
| 500 | Falha técnica genérica, sem detalhes internos |

### API de exposição

```bash
curl http://localhost:5078/api/exposures
```

Retorna 200 com os três símbolos, ordenados pelo nome:

```json
[{ "symbol": "PETR4", "currentExposure": -35500.00, "limit": 100000000, "utilizationPercentage": 0.0355 }, ...]
```

`currentExposure` é negativa quando as vendas aceitas superam as compras; `utilizationPercentage` vai de 0 a 100, em valor absoluto, sem arredondamento. A consulta não espera as ordens em processamento: mostra o último valor confirmado no banco. Uma falha de leitura responde 500 genérico, sem detalhes internos. A rota é documentada por OpenAPI (ver abaixo) e não tem autenticação; a porta fica só em `127.0.0.1`.

### API de histórico de ordens

```bash
curl "http://localhost:5078/api/orders?status=Rejected&sortBy=totalValue&sortDirection=desc&page=1&pageSize=20"
```

Todos os parâmetros são opcionais:

| Parâmetro | Valores | Padrão |
|---|---|---|
| `symbol` | `PETR4`, `VALE3`, `VIIA4` | todos |
| `side` | `Buy`, `Sell` | todos |
| `status` | `Accepted`, `Rejected` | todos |
| `sortBy` | `processedAt`, `quantity`, `price`, `totalValue` | `processedAt` |
| `sortDirection` | `desc`, `asc` | `desc` |
| `page` | inteiro a partir de 1 | `1` |
| `pageSize` | `10`, `20`, `50` | `10` |

Retorna 200 com uma página das ordens avaliadas pelo OrderAccumulator, aceitas e rejeitadas:

```json
{
  "items": [{ "orderId": "8b0c8f8e-3f6a-4f61-9d7e-0f1d2c3b4a59", "symbol": "VALE3", "side": "Buy", "quantity": 99999, "price": 999.99, "totalValue": 99998000.01, "exposureImpact": 0, "status": "Rejected", "rejectionReason": "ExposureLimitExceeded", "submittedAt": "2026-12-20T12:59:59.120+00:00", "processedAt": "2026-12-20T12:59:59.180+00:00" }],
  "page": 1, "pageSize": 20, "totalCount": 1, "totalPages": 1
}
```

- `orderId` é a mesma chave (`Idempotency-Key`) que o OrderGenerator devolve no envio. Uma ordem reenviada continua aparecendo uma vez.
- `exposureImpact` é o total com o sinal do seu efeito na exposição: positivo na compra aceita, negativo na venda aceita, zero na rejeição. `rejectionReason` é `null` fora da rejeição. Horários em UTC: `submittedAt` vem do OrderGenerator e `processedAt`, do OrderAccumulator.
- Empates na ordenação são desempatados de forma fixa, e os itens e o total vêm do mesmo instante. Ordens novas que chegam enquanto se navega deslocam as páginas.
- Página além da última: 200 com `items` vazio e os totais. Sem ordens: `totalCount` e `totalPages` iguais a 0.
- Valor inválido, repetido, em letras minúsculas ou número no lugar de nome: 400 com o erro na chave do parâmetro (por exemplo, `"symbol": ["Symbol has an invalid value."]` ou `"pageSize": ["PageSize must be 10, 20 or 50."]`). Parâmetros desconhecidos são ignorados. Falha de leitura: 500 genérico.

### Frontend

Com o OrderGenerator (porta 5077) e o OrderAccumulator (porta 5078) em execução, em outro terminal:

```bash
cd src/OrderGenerator.Web
npm ci
npm run dev
```

Acesse http://localhost:5173. Em desenvolvimento, o Vite encaminha `/api/generator/*` para `/api/*` no OrderGenerator (`http://localhost:5077`) e `/api/accumulator/*` para `/api/*` no OrderAccumulator (`http://localhost:5078`), sem CORS. No Compose, os destinos vêm de `GENERATOR_PROXY_TARGET` e `ACCUMULATOR_PROXY_TARGET`. A página depende desse proxy: servida de outra forma, ela não alcança as APIs. O formulário valida os campos durante a digitação e antes do envio, e a API continua sendo a autoridade das validações. A quantidade aceita somente dígitos (até 99.999); letras, sinais e separadores decimais são recusados com uma mensagem. O preço usa máscara com vírgula automática, preenchida da direita para a esquerda (digitar `3550` resulta em `35,50`), até 999,99; ao colar, valores como `35.5` ou `35,5` viram `35,50` e textos inválidos são recusados. Nenhum valor é arredondado ou alterado silenciosamente. O botão fica bloqueado durante o envio e não há reenvio automático. Com o backend parado, o proxy responde 502 e a tela mostra falha técnica.

A página gera a chave de cada ordem. Alterar qualquer campo, ou enviar de novo depois de uma ordem aceita ou rejeitada, cria outra ordem, com outra chave. Em resultado desconhecido ou falha, "Reenviar com segurança" repete a ordem original; "Enviar ordem" sem alterar os dados também. A chave fica só em memória: recarregar a página perde a opção de reenviar, e enviar uma nova ordem substitui a anterior na tela.

O painel de exposição mostra, por símbolo, o valor em reais com sinal, o limite e o percentual usado, com uma barra. A partir de 80% aparece "Próximo do limite", e em 100%, "Limite atingido". Não há botão de atualização nem atualização periódica: ordens enviadas por outra aba ou recuperadas depois de uma falha só aparecem após o próximo envio ou ao recarregar a página (recarregar perde a opção de reenviar uma ordem sem resultado). Depois de um resultado desconhecido, "Reenviar com segurança" traz a decisão e também atualiza o painel. Se a consulta falhar ou não responder em 15 s, o painel mostra a exposição como indisponível, ou mantém os últimos valores com o aviso de que podem estar desatualizados; o formulário e o reenvio não são afetados.

A página tem duas abas. "Nova ordem" traz o formulário, o resultado e o painel de exposição. "Histórico" lista as ordens avaliadas: filtros por símbolo, lado e status, 10, 20 ou 50 por página, páginas numeradas e ordenação clicando no cabeçalho de "Processada em", "Quantidade", "Preço" ou "Total" (o mesmo cabeçalho alterna a direção). Cada linha mostra data e hora do processamento no horário local, símbolo, lado, quantidade, preço, total, impacto na exposição com sinal e status, com o motivo na rejeição. O histórico é lido ao abrir a aba e a cada mudança de filtro, ordenação ou página, sem atualização automática; trocar de aba não perde os dados do formulário nem a opção de reenviar. A aba fica no endereço (`#historico`), então recarregar a página a mantém. Se a leitura falhar ou não responder em 15 s, a aba mostra o histórico como indisponível, ou mantém as linhas com o aviso de que podem estar desatualizadas, sem afetar a exposição nem o envio.

Para ver uma rejeição, siga "Ver o limite de exposição"; para ver indisponibilidade, encerre o OrderAccumulator.

### Documentação da API (somente Development)

Com o OrderGenerator em execução pelo perfil padrão (ambiente Development):

- Swagger UI: http://localhost:5077/swagger
- Documento OpenAPI 3.1: http://localhost:5077/openapi/v1.json

O documento descreve os campos obrigatórios, enums textuais, limites (`minimum`, `maximum`, `multipleOf: 0.01`), um exemplo de requisição, o cabeçalho obrigatório `Idempotency-Key` (no Swagger UI, informe um UUID novo a cada ordem) e as respostas 200, 400, 409, 415, 422, 500, 503 e 504.

Com o OrderAccumulator em execução pelo perfil padrão (ambiente Development):

- Swagger UI: http://localhost:5078/swagger
- Documento OpenAPI 3.1: http://localhost:5078/openapi/v1.json

O documento descreve `GET /api/exposures` (os quatro campos obrigatórios, `symbol` textual, os valores como números decimais, sem `format: double`, e as respostas 200 e 500) e `GET /api/orders` (os parâmetros opcionais com seus valores e padrões, a página e seus itens, e as respostas 200, 400 e 500).

Fora de Development, essas rotas retornam 404 nas duas aplicações.

## Finalização e Instruções para a Apresentação

1. Adicione o link do repositório com a sua solução na questão na plataforma
2. Verifique se o Readme está bom e faça o commit final em seu repositório;
3. Envie e aguarde as instruções para seguir. Caso o teste tenha apresentação de vídeo, dentro da tela de entrega será possível gravar após adicionar o link do repositório. Sucesso e boa sorte. =)

## Suporte

Para tirar dúvidas sobre o processo envie uma mensagem diretamente a um especialista no chat da plataforma.
