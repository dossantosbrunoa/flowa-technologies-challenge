# Flowa Challenge — OrderGenerator & OrderAccumulator

Duas aplicações C# independentes que trocam ordens via FIX 4.4: o OrderGenerator envia ordens a partir de um formulário web e o OrderAccumulator as responde. O controle da exposição financeira por símbolo ainda será implementado.

>  This is a challenge by [Coodesh](https://coodesh.com/)

## Estado atual

Em desenvolvimento. O fluxo completo já funciona: a ordem sai do formulário, é enviada ao OrderAccumulator como **NewOrderSingle** e a resposta (**ExecutionReport**) aparece na página. A decisão de aceitar ou rejeitar ainda é **provisória**, definida por configuração: **o limite de exposição não é avaliado**.

- OrderGenerator: aplicação ASP.NET Core que expõe `GET /health` (retorna `Healthy`) e `POST /api/orders`, que valida a ordem, envia-a ao OrderAccumulator via FIX e aguarda a resposta por até 10 s.
- OrderGenerator.Web: frontend React com formulário de nova ordem que consome `POST /api/orders` e apresenta o resultado (aceita, rejeitada, dados inválidos, indisponível, resultado desconhecido ou falha). Exibe aviso de processamento provisório.
- Documentação da API com OpenAPI e Swagger UI (somente em Development).
- OrderAccumulator: Worker Service que aceita a sessão FIX (acceptor), recebe cada NewOrderSingle e responde com um ExecutionReport `New` ou `Rejected`. Ordens com símbolo, lado, tipo, quantidade ou preço não suportados são sempre rejeitadas.
- Sessão FIX: o OrderGenerator (initiator) conecta-se ao OrderAccumulator (acceptor) via QuickFIX/n. Cada aplicação inicia sem depender da outra; o initiator tenta conectar a cada 5 s até conseguir e reconecta sozinho após quedas. Ao encerrar, cada lado envia Logout antes de desconectar.

## Tecnologias

- C# / .NET 10 (SDK fixado via `global.json`, com roll forward para a feature band mais recente)
- ASP.NET Core (OrderGenerator)
- .NET Generic Host / Worker Service (OrderAccumulator)
- QuickFIX/n 1.14.1 (`QuickFIXn.Core` e `QuickFIXn.FIX44`), FIX 4.4, nas duas aplicações
- Microsoft.AspNetCore.OpenApi 10.0.16 (documento OpenAPI) e Swashbuckle.AspNetCore.SwaggerUI 10.3.1 (interface Swagger UI)
- xUnit, Microsoft.AspNetCore.Mvc.Testing (testes)
- Frontend: React 19, TypeScript, Vite 8 e oxlint (lint), com npm; CSS simples e hooks nativos, sem bibliotecas de runtime adicionais
- Testes de frontend: Vitest, Testing Library (React, user-event, jest-dom) e jsdom

## Estrutura

```
FlowaChallenge.sln
src/OrderGenerator/           Aplicação ASP.NET Core
src/OrderGenerator.Web/       Frontend React + TypeScript (Vite)
src/OrderAccumulator/         Aplicação Worker Service
tests/OrderGenerator.Tests/   Testes xUnit do OrderGenerator
tests/OrderAccumulator.Tests/ Testes xUnit do OrderAccumulator
tests/FlowaChallenge.IntegrationTests/ Testes xUnit com as duas aplicações conectadas via FIX
compose.yaml                  Execução local de todos os serviços com Docker Compose
```

## Pré-requisitos

- .NET SDK 10.0.100 ou superior na linha 10.0
- Node.js 20.19+ ou 22.12+ (testado com 24.22.1) e npm (testado com 11.19.1), para o frontend
- Opcional: Docker com Docker Compose (testado com Docker 29.9 e Compose v5.7), para executar tudo de uma vez

## Build e testes

```bash
dotnet restore FlowaChallenge.sln
dotnet build FlowaChallenge.sln --no-restore
dotnet test FlowaChallenge.sln --no-build
```

Frontend:

```bash
cd src/OrderGenerator.Web
npm ci
npm run lint
npm test
npm run build
```

Os testes da sessão FIX sobem uma contraparte QuickFIX/n dentro do próprio projeto de teste, em portas livres e com intervalos de 1 s, e cobrem Logon, Heartbeat, reconexão, inicialização sem contraparte e Logout no encerramento; a validação da seção `Fix` também é testada nas duas aplicações. Também cobrem o mapeamento das mensagens, validadas contra o dicionário FIX 4.4, e os resultados do envio (aceita, rejeitada, sem sessão, sem resposta, queda da sessão). Os testes de integração executam as duas aplicações no mesmo processo, de `POST /api/orders` até a resposta do OrderAccumulator. Os testes HTTP do OrderGenerator removem o initiator FIX, para não tentar conectar em `127.0.0.1:9878`.

Os testes do frontend ficam em `src/OrderGenerator.Web/tests/` (estrutura espelhando `src/`) e cobrem as regras de validação e máscaras, o cliente da API (com `fetch` simulado) e os componentes e estados da tela. O `npm test` executa `scripts/test.mjs`, que inicia o Vitest com a letra da unidade em maiúsculo: no Windows, um terminal aberto em `c:\...` faria o Vitest carregar duas cópias do seu runner e todas as suítes falhariam.

## Execução

### Todos os serviços com Docker Compose (desenvolvimento local)

Na raiz do repositório:

```bash
docker compose up --build
```

Sobe três serviços: `orderaccumulator` (Worker Service, acceptor FIX), `ordergenerator` (API em Development) e `web` (frontend no servidor de desenvolvimento do Vite, com o proxy `/api` apontando para a API dentro da rede do compose). As portas ficam acessíveis apenas em `127.0.0.1`:

- Frontend: http://localhost:5173
- API: http://localhost:5077 (`/health`, `/api/orders`, `/swagger`)

A sessão FIX usa a rede interna do compose (`ordergenerator` conecta em `orderaccumulator:9878`); a porta 9878 não é publicada no host. Os logs de cada serviço (`docker compose logs ordergenerator`) mostram o Logon e o Logout da sessão.

A resposta provisória a todas as ordens é escolhida pela variável `PROVISIONAL_ORDER_OUTCOME` (`Accepted`, padrão, ou `Rejected`). Por exemplo, em Bash:

```bash
PROVISIONAL_ORDER_OUTCOME=Rejected docker compose up --build
```

No PowerShell: `$env:PROVISIONAL_ORDER_OUTCOME='Rejected'; docker compose up --build` (remova depois com `Remove-Item Env:PROVISIONAL_ORDER_OUTCOME`).

Os demais resultados podem ser vistos na página agindo sobre o OrderAccumulator:

| Comando | Resultado de uma nova ordem |
|---|---|
| `docker compose stop orderaccumulator` | Serviço indisponível: a ordem não é enviada (volte com `start`) |
| `docker compose pause orderaccumulator` | Resultado desconhecido após 10 s, se enviada logo após o comando (volte com `unpause`) |

Para encerrar: `Ctrl+C` e `docker compose down`. As imagens copiam o código no build: após alterar o código, execute novamente com `--build`. Para ciclos rápidos com recarga automática, use a execução individual abaixo. Não é possível usar as duas formas ao mesmo tempo, pois ambas usam as portas 5077 e 5173.

### Execução individual

OrderGenerator (escuta em `http://localhost:5077` com o perfil de inicialização padrão):

```bash
dotnet run --project src/OrderGenerator
curl http://localhost:5077/health
```

OrderAccumulator, em outro terminal (encerre com Ctrl+C):

```bash
dotnet run --project src/OrderAccumulator
```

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
| OrderAccumulator | `provisional decision` |
| OrderAccumulator | `sending ExecutionReport` |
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

O acceptor adota o intervalo de heartbeat proposto pelo initiator no Logon. Configuração inválida impede a inicialização com uma mensagem indicando a chave. Os números de sequência ficam em memória e são reiniciados a cada Logon: uma mensagem em trânsito durante uma queda se perde e não é reenviada (ver `docs/ARCHITECTURE.md`). A resposta provisória do OrderAccumulator fica em `ProvisionalOrderResponse__Outcome` (`Accepted` ou `Rejected`); sem configuração, como fora do ambiente Development, todas as ordens são rejeitadas. Os logs internos do QuickFIX/n (categoria `QuickFix`) aparecem só a partir de `Warning`, o que mantém as mensagens FIX brutas fora dos logs padrão.

### API de ordens

```bash
curl -X POST http://localhost:5077/api/orders \
  -H "Content-Type: application/json" \
  -d '{"symbol":"PETR4","side":"Buy","quantity":1000,"price":35.50}'
```

Campos: `symbol` (`PETR4`, `VALE3`, `VIIA4`), `side` (`Buy`, `Sell`), `quantity` (inteiro de 1 a 99999) e `price` (0.01 a 999.99, múltiplo de 0.01). Enums são aceitos somente pelo nome (sem diferenciar maiúsculas/minúsculas) e números somente como números JSON. O preço nunca é arredondado: um número que não pode ser representado exatamente (por exemplo, com precisão além de 28 dígitos) é recusado. Propriedades repetidas no mesmo corpo, inclusive com caixa diferente, também são recusadas.

| Status | Significado |
|---|---|
| 200 | Ordem respondida: `status` `Accepted` ou `Rejected`, com `orderId` e `message` |
| 400 | Requisição inválida (ValidationProblemDetails). `errors` usa o nome do campo: `<Campo> is required.` (ausente ou `null`), `<Campo> has an invalid value.` (valor que não pode ser lido) ou a mensagem da regra violada; problemas no corpo inteiro usam a chave `body` |
| 503 | Sem sessão FIX com o OrderAccumulator; a ordem não foi enviada |
| 504 | Resultado desconhecido (`orderId` incluído); não reenviar sem confirmar o resultado |
| 500 | Falha técnica genérica, sem detalhes internos |

### Frontend

Com o OrderGenerator (porta 5077) e o OrderAccumulator em execução, em outro terminal:

```bash
cd src/OrderGenerator.Web
npm ci
npm run dev
```

Acesse http://localhost:5173. Em desenvolvimento, o Vite encaminha `/api` para `http://localhost:5077` (proxy local, sem CORS). O formulário valida os campos durante a digitação e antes do envio, e a API continua sendo a autoridade das validações. A quantidade aceita somente dígitos (até 99.999); letras, sinais e separadores decimais são recusados com uma mensagem. O preço usa máscara com vírgula automática, preenchida da direita para a esquerda (digitar `3550` resulta em `35,50`), até 999,99; ao colar, valores como `35.5` ou `35,5` viram `35,50` e textos inválidos são recusados. Nenhum valor é arredondado ou alterado silenciosamente. O botão fica bloqueado durante o envio e não há reenvio automático: em resultado desconhecido ou falha, a tela orienta a não reenviar sem confirmar o resultado. Com o backend parado, o proxy responde 502 e a tela mostra falha técnica.

Para ver uma rejeição, reinicie o OrderAccumulator com `ProvisionalOrderResponse__Outcome=Rejected`; para ver indisponibilidade, encerre-o.

### Documentação da API (somente Development)

Com o OrderGenerator em execução pelo perfil padrão (ambiente Development):

- Swagger UI: http://localhost:5077/swagger
- Documento OpenAPI 3.1: http://localhost:5077/openapi/v1.json

O documento descreve os campos obrigatórios, enums textuais, limites (`minimum`, `maximum`, `multipleOf: 0.01`), um exemplo de requisição e as respostas 200, 400, 415, 500, 503 e 504. Fora de Development, essas rotas retornam 404.

## Finalização e Instruções para a Apresentação

1. Adicione o link do repositório com a sua solução na questão na plataforma
2. Verifique se o Readme está bom e faça o commit final em seu repositório;
3. Envie e aguarde as instruções para seguir. Caso o teste tenha apresentação de vídeo, dentro da tela de entrega será possível gravar após adicionar o link do repositório. Sucesso e boa sorte. =)

## Suporte

Para tirar dúvidas sobre o processo envie uma mensagem diretamente a um especialista no chat da plataforma.
