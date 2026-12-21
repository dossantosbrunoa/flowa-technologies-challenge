# Arquitetura

## Contexto

O desafio consiste em duas aplicações C# independentes que se comunicam via FIX 4.4 usando QuickFIX/n. O OrderGenerator oferece uma interface web para envio de ordens e apresentação do resultado. O OrderAccumulator avalia as ordens contra um limite de exposição absoluta por símbolo de R$ 100.000.000 e responde com um ExecutionReport.

```mermaid
flowchart LR
    user([Navegador]) -->|HTTP| web["OrderGenerator.Web<br/>React, Vite"]
    web -->|"POST /api/generator/orders"| generator["OrderGenerator<br/>ASP.NET Core<br/>initiator FIX"]
    web -->|"GET /api/accumulator/exposures<br/>GET /api/accumulator/orders"| accumulator
    generator <-->|"FIX 4.4"| accumulator["OrderAccumulator<br/>ASP.NET Core<br/>acceptor FIX"]
    accumulator -->|"EF Core"| database[("PostgreSQL<br/>ordens e exposição")]
```

O OrderGenerator abre a sessão FIX, e só o OrderAccumulator acessa o banco. A página fala com cada aplicação pelo proxy do Vite; entre si, as aplicações só se comunicam por FIX.

## Decisões de design

- Arquitetura em camadas simplificada em cada aplicação. Pastas e abstrações são introduzidas quando responsabilidades reais as justificam; não há simetria obrigatória entre as aplicações.
- Em cada camada, as extensions ficam em `Extensions` e as classes de configuração em `Options`, separadas do comportamento. Em `Application`, as demais pastas também indicam o papel: `Services`, `Gateways` (interfaces de saída, implementadas em `Infrastructure`), `Repositories` (só as interfaces de persistência), `Queries` (critérios e páginas das consultas, compartilhados por controller, serviço e repositório) e `Results` (retornos dos serviços). `Domain` usa pastas por assunto (`Orders`, `Exposures`) e `Infrastructure`, uma pasta por tecnologia: `Persistence`, só no OrderAccumulator, e `Fix`, dividida em `Sessions` (conexão), `Mappers` (conversão de mensagens), `Gateways` (ordens enviadas e suas respostas) e `Handlers` (mensagens recebidas). Serviços de aplicação ficam em `Services`, com o sufixo `Service`, e são consumidos por uma interface própria, em `Services/Interfaces`.
- Toda interface do projeto tem o nome da implementação com `I` na frente (`IOrderSubmissionGateway` → `OrderSubmissionGateway`). Mapeadores, factories e modelos não têm interface.
- O OrderGenerator é responsável pela apresentação e pela orquestração das ordens. O OrderAccumulator é responsável pelas regras financeiras e pelo processamento das ordens.
- FIX é uma fronteira de infraestrutura. Respostas da API pública não devem expor mensagens FIX brutas nem detalhes internos da sessão. Os resultados aceito, rejeitado e desconhecido devem ser diferenciados.
- Usar os mecanismos nativos de recuperação de sessão do FIX. As aplicações não reenviam ordens por conta própria; o usuário pode reenviar uma ordem com resultado desconhecido, identificada pela mesma chave.
- As aplicações devem permanecer executáveis de forma independente e não devem referenciar uma à outra.
- Preferir código simples, testável e entrega incremental.

## Estrutura da solução

- `FlowaChallenge.sln` (formato SLN clássico), todos os projetos com alvo `net10.0`; SDK fixado por `global.json` (10.0.100, roll forward `latestFeature`).
- `src/OrderGenerator`: ASP.NET Core. `GET /health` (Minimal API) e `POST /api/orders` (controller MVC), organizados em pastas:
  - `Controllers`: controller, contratos HTTP (validação por DataAnnotations, incluindo múltiplo de 0.01) e regras JSON estritas: enums só por nome (rejeita números, strings numéricas e combinações como `"PETR4, VALE3"`), decimais só quando representados exatamente (sem o arredondamento silencioso do leitor padrão) e propriedades duplicadas recusadas. As propriedades do contrato são anuláveis com `[Required]` para que campo ausente ou nulo seja reportado por campo; uma fábrica de resposta 400 (`InvalidRequestResponse`) padroniza os erros por nome de campo, distingue campo vazio ("is required") de valor inválido ("has an invalid value") e usa a chave `body` para problemas no corpo inteiro, sem mensagens do desserializador. `Controllers/Binding` lê o cabeçalho `Idempotency-Key` e soma seus erros aos do corpo.
  - `Application`: `OrderSubmissionService` (injetado no controller por `IOrderSubmissionService`) cria a ordem com a chave do cliente como identificador e a submete pela fronteira `IOrderSubmissionGateway`, cujo resultado distingue aceita, rejeitada, indisponível (não enviada), desconhecida, em andamento e conflito de identidade.
  - `Domain`: enums (`Symbol`, `OrderSide`, `OrderStatus`) e `Order` imutável, sem regras financeiras nem dependências de infraestrutura.
  - `Controllers/OpenApi`: documentação OpenAPI nativa (`Microsoft.AspNetCore.OpenApi`) com Swagger UI (`Swashbuckle.AspNetCore.SwaggerUI`), expostas somente em Development. As mesmas regras JSON (enums por nome, números estritos) são aplicadas ao MVC e às opções lidas pelo gerador; um schema transformer completa o que o gerador não infere (enums textuais e decimais como `number`, que os conversores customizados ocultam do gerador, `multipleOf: 0.01` e exemplo de requisição) e um document transformer remove `null` das propriedades obrigatórias, pois a API rejeita `null` mesmo com propriedades anuláveis em C#. Testes validam o documento real e confrontam seus limites com o comportamento da API.
  - `Infrastructure/Fix`: initiator FIX 4.4 (QuickFIX/n `SocketInitiator`) executado por um `IHostedService`, `OrderSubmissionGateway` (implementação de `IOrderSubmissionGateway`) e mapeamento entre o domínio e as mensagens FIX.
- `src/OrderGenerator.Web`: frontend React + TypeScript criado com Vite (npm, `package-lock.json` versionado), fora da solução .NET e sem projeto C#. Estrutura: `types` (contratos das APIs em tipos TS), `api` (cliente `POST /api/orders` que classifica a resposta em aceita, rejeitada, dados inválidos, indisponível, em andamento, conflito de chave, desconhecida, falha técnica ou falha de comunicação, sem expor payload técnico, cliente `GET /api/exposures`, que só aceita os três símbolos com números válidos, e cliente `GET /api/orders`, que monta a query string e valida cada item da página), `validation` (mesmas regras de entrada da API, sem arredondar valores, e filtros de digitação: quantidade só com dígitos e preço com máscara de vírgula automática; alterações que mudariam o significado do valor são recusadas com mensagem em vez de transformadas) e `components` (formulário, resultado, painel de exposição, abas, tabela do histórico e paginação). `useExposures.ts` e `useOrderHistory.ts` guardam o estado de cada consulta, separado do estado do envio. A página tem duas abas, "Nova ordem" e "Histórico", sem biblioteca de rotas: a aba fica no hash da URL, e a de ordem continua montada quando escondida, para não perder formulário, resultado e reenvio. `submission.ts` guarda a ordem como foi enviada, com sua chave, e decide o que se sabe dela após cada tentativa. Testes em `tests/` (espelhando `src/`) com Vitest, Testing Library e jsdom; `fetch` é simulado, sem backend. Estado com hooks nativos; envio único por vez (botão bloqueado e guarda contra duplo clique; a idempotência vem da chave) e sem retry automático. Em desenvolvimento, o proxy do Vite encaminha `/api/generator/*` ao OrderGenerator e `/api/accumulator/*` ao OrderAccumulator, removendo o nome do serviço do caminho; publicação integrada ao ASP.NET não faz parte do escopo atual.
- `src/OrderAccumulator`: ASP.NET Core (SDK Web), com `GET /api/exposures` e `GET /api/orders` (controllers MVC, em `Controllers`; `Controllers/Binding` lê os parâmetros da query string de forma estrita). `Controllers/OpenApi` completa o documento OpenAPI (exposto com Swagger UI somente em Development, com os mesmos pacotes do OrderGenerator): enum como string e decimais como `number` sem `format: double`, pois os valores são decimais exatos. As opções JSON lidas pelo gerador são as mesmas do MVC (enums por nome, números estritos). `Infrastructure/Fix` contém o acceptor FIX 4.4 (QuickFIX/n `ThreadedSocketAcceptor`) executado por um `IHostedService`, o `NewOrderSingleHandler`, que processa cada ordem recebida e a responde, e a conversão das mensagens. `Domain` contém a ordem (`Orders`) e a regra de exposição (`Exposures/FinancialExposure`), sem dependência de FIX nem de banco. `OrderProcessingService`, em `Application/Services`, conduz a transação de cada ordem pelos contratos de `Application/Repositories`; `FinancialExposureService` lê a exposição e `OrderHistoryService` lista as ordens pelos mesmos contratos, sem alterá-las, com os critérios e a página de `Application/Queries`. `Infrastructure/Persistence` os implementa com EF Core e PostgreSQL: `Contexts`, `Configurations` (mapeamento por Fluent API), `Repositories`, `Migrations` e `Initialization`.
- `tests/OrderGenerator.Tests`, `tests/OrderAccumulator.Tests`: xUnit (v2), cada um referenciando apenas a própria aplicação. `tests/FlowaChallenge.IntegrationTests` é o único projeto que referencia as duas: executa ambas no mesmo processo, conectadas por uma sessão FIX real, e verifica o fluxo de `POST /api/orders` até o banco e a resposta, inclusive a recuperação após quedas. Nesses testes, um intermediário TCP corta a conexão no momento escolhido, e o OrderAccumulator volta a partir de uma cópia do armazenamento feita naquele instante. Os testes que dependem do banco usam um PostgreSQL real via Testcontainers, com um banco por teste, e são marcados com `Category=Database`. O OrderGenerator usa `WebApplicationFactory` para testes HTTP em memória; o OrderAccumulator também, e um teste o inicia com Kestrel em porta livre para verificar que HTTP e FIX só abrem depois do banco. Nos testes de integração, o OrderAccumulator usa um servidor HTTP em memória, e o OrderGenerator é identificado pelo seu `OrdersController`, pois as duas aplicações têm um `Program` público.
- Composição: o `Program.cs` de cada aplicação apenas chama extensions de `IServiceCollection` definidas na pasta `Extensions` da camada dona do recurso (`AddOrderGeneratorApi` e `AddOrderAccumulatorApi` em `Controllers`, `AddOrderSubmission`, `AddOrderProcessing`, `AddFinancialExposureService` e `AddOrderHistoryService` em `Application`, `AddPersistence` e `AddFixInitiator`/`AddFixAcceptor` em `Infrastructure`) e, no OrderGenerator, configura o pipeline HTTP. No OrderAccumulator, `AddOrderAccumulator` reúne o processamento, a consulta, o banco e o FIX na ordem exigida (banco antes da porta FIX) e é usada também pelos testes; a API HTTP fica em `AddOrderAccumulatorApi`, chamada pelo `Program.cs`. A implementação de `IOrderSubmissionGateway` é registrada por `AddFixInitiator`, separada do serviço de aplicação.
- Testes seguem a mesma estrutura de pastas do projeto testado e nomes no padrão `Given<Contexto>_When<Ação>_Then<Resultado>`; testes de erro verificam status, campo e mensagem retornados.
- Não há referências de projeto entre as duas aplicações nem projeto compartilhado. O pequeno código de sessão FIX (opções, montagem das configurações, callbacks, estado) é duplicado em cada aplicação de propósito.
- Os testes de sessão FIX de cada aplicação usam uma contraparte QuickFIX/n criada no próprio projeto de teste (portas livres sorteadas fora das faixas efêmeras do Windows e do Linux, de onde o sistema e o Docker tiram portas para conexões de saída e containers, CompIDs únicos por teste porque o QuickFIX/n mantém um registro de sessões por processo, intervalos de 1 s, armazenamento em diretório temporário e espera por condição). Os testes HTTP do OrderGenerator usam uma fábrica que remove o initiator FIX.
- `compose.yaml` (raiz) executa localmente o PostgreSQL e os três componentes, cada um com seu Dockerfile (`src/OrderAccumulator`, `src/OrderGenerator`, `src/OrderGenerator.Web`): imagens .NET multi-stage (SDK para build, runtime/aspnet para execução, usuário não-root) e o frontend no servidor de desenvolvimento do Vite (Node 24, usuário `node`). Destina-se apenas a desenvolvimento: as duas APIs em Development, portas publicadas só em `127.0.0.1` (5077, 5078 e 5173), senha do banco com valor padrão de desenvolvimento, um volume para o banco e um para a sessão FIX de cada aplicação (o diretório é criado na imagem com o usuário não-root como dono). A porta do PostgreSQL só é publicada, também em `127.0.0.1`, com o arquivo opcional `compose.local-db.yaml`. O proxy do Vite usa `GENERATOR_PROXY_TARGET` e `ACCUMULATOR_PROXY_TARGET` (padrões `http://localhost:5077` e `http://localhost:5078`, lidos apenas pelo servidor de desenvolvimento). A execução individual de cada aplicação continua suportada.

## Sessão FIX

- FIX 4.4 com QuickFIX/n 1.14.1 (`QuickFIXn.Core` e `QuickFIXn.FIX44`, mesma versão). O `FIX44.xml` do pacote `QuickFIXn.FIX44` é copiado para a saída (`DataDictionary/FIX44.xml`) e usado para validar as mensagens recebidas; não há cópia versionada no repositório.
- O OrderGenerator é o initiator e o OrderAccumulator é o acceptor (CompIDs `ORDER_GENERATOR` e `ORDER_ACCUMULATOR`), em sessão contínua (`NonStopSession`), sem janela de horário.
- As configurações do QuickFIX/n são montadas em código a partir da seção `Fix` do `IConfiguration` (appsettings e variáveis de ambiente), sem arquivo `.cfg`, e validadas na inicialização. Todas as chaves ficam na seção default do QuickFIX/n, pois o `SocketInitiator` lê `ReconnectInterval` apenas dela (comportamento verificado na 1.14.1).
- Ciclo de vida: `StartAsync` inicia o initiator ou acceptor sem esperar pela contraparte; a reconexão é a nativa do QuickFIX/n (`ReconnectInterval`, 5 s); `StopAsync` envia Logout e aguarda a resposta. O QuickFIX/n limita essa espera a 10 s. No Docker Compose, `stop_grace_period: 15s` nos dois serviços .NET evita que essa espera seja interrompida pelo SIGKILL padrão de 10 s.
- Mensagens de aplicação aceitas: NewOrderSingle no OrderAccumulator; ExecutionReport e BusinessMessageReject no OrderGenerator. As demais são recusadas com BusinessMessageReject (`UnsupportedMessageType`).
- O gateway FIX consulta o estado da sessão no próprio QuickFIX/n (`Session.IsLoggedOn`) antes de cada envio. Esse estado não é exposto na API nem em `/health`.
- Logs: eventos próprios (sessão criada, logon, logout, início e fim do initiator ou acceptor) em `Information`, identificados pelo SessionID (CompIDs). O QuickFIX/n escreve pelo `ILoggerFactory` do host na categoria `QuickFix`, limitada a `Warning`: as mensagens FIX brutas e os eventos internos (emitidos pelo QuickFIX/n em `Information`) ficam fora dos logs padrão. Ficam visíveis as falhas de conexão (`Error`, com exceção) enquanto a contraparte está indisponível.
- Docker Compose: o acceptor escuta em `0.0.0.0` apenas dentro do container; o initiator conecta em `orderaccumulator:9878`; a porta não é publicada e não há `depends_on` entre as duas aplicações.
- **Armazenamento da sessão:** `FileStore` nativo do QuickFIX/n, um diretório por aplicação (`Fix:FileStorePath`), com `ResetOnLogon`, `ResetOnLogout` e `ResetOnDisconnect` desligados e `PersistMessages` ligado. Um diretório inacessível impede a inicialização. O efeito está em [Recuperação após falhas](#recuperação-após-falhas).

## Troca de ordens

- **Fluxo:** `OrderSubmissionGateway` envia a NewOrderSingle e aguarda o ExecutionReport; `NewOrderSingleHandler` a recebe e responde. O passo a passo está no diagrama de [Persistência e consistência](#persistência-e-consistência).
- **Correlação:** o ClOrdID é a chave enviada pelo cliente em `Idempotency-Key` (UUID), devolvido no ExecutionReport e igual ao `orderId` da API. O OrderID é outro identificador, gerado pelo OrderAccumulator. O gateway registra a ordem pendente antes de enviá-la e só a conclui com um ExecutionReport de mesmo ClOrdID e mesmos termos (símbolo, lado, quantidade e preço), pois um relatório atrasado pode ser de outra ordem com a mesma chave. Uma recusa é associada à tentativa pelo RefSeqNum, e a de uma tentativa anterior é ignorada.
- **NewOrderSingle:** ordem limitada (OrdType `2`), com Symbol, Side, OrderQty, Price e TransactTime em UTC. Enums são convertidos explicitamente para as constantes FIX. O dicionário FIX 4.4 não obriga OrderQty nem Price; o OrderAccumulator os exige.
- **ExecutionReport:** aceitação com ExecType e OrdStatus `New`, LeavesQty igual à quantidade e CumQty e AvgPx zero, pois aceitar não é executar. Rejeição com ExecType e OrdStatus `Rejected`, LeavesQty zero, OrdRejReason e Text. OrderID é o identificador da ordem gravada, igual em respostas repetidas; ExecID é novo a cada relatório. Uma ordem não suportada não é gravada, e seu OrderID vale só para aquele relatório. O limite excedido usa OrdRejReason `3` (Order exceeds limit), que o OrderGenerator converte em um código próprio (`rejectionReason`), traduzido pela página; o Text do FIX fica só no log. O OrderGenerator só interpreta as combinações New/New e Rejected/Rejected; qualquer outra não conta como resposta.
- **Resultados no OrderGenerator:** sem sessão ativa, a ordem não é enviada (503). Sem resposta em `Fix:OrderResponseTimeoutSeconds` (10 s), falha no envio ou queda da sessão, o resultado é desconhecido (504 com `orderId`). Se a mesma chave ainda aguarda resposta, a segunda requisição não é enviada (409). Uma resposta atrasada é registrada e ignorada. O OrderGenerator não submete a ordem de novo por conta própria: o reenvio é do protocolo ou pedido pelo cliente.
- **Mensagens inválidas no OrderAccumulator:** campo ausente ou formato inválido é recusado pelo protocolo (Reject ou BusinessMessageReject); valor bem formado mas não suportado (símbolo, lado, tipo, quantidade ou preço) recebe ExecutionReport `Rejected`. Uma falha inesperada no processamento é registrada e respondida com BusinessMessageReject: o QuickFIX/n não avança a sequência quando a exceção escapa do callback, o que travaria a sessão. O OrderGenerator trata essas recusas técnicas, exceto o conflito de identidade, como resultado desconhecido: de imediato quando a recusa identifica a ordem, ou ao esgotar o tempo de espera quando não identifica.
- **Logs:** cada etapa registra o identificador da ordem em `Information`; as situações anormais, em `Warning` ou `Error`. As mensagens FIX brutas só aparecem se o nível da categoria `QuickFix` for reduzido.

## Idempotência da API

Sem um identificador, o servidor não distingue a repetição de uma ordem de uma nova ordem com os mesmos dados. Só o cliente conhece a intenção, então `POST /api/orders` exige dele a chave `Idempotency-Key`, usada como ClOrdID até o banco.

- **Obrigatória:** com uma chave opcional, quem perdesse a conexão sem receber resposta não teria como reenviar com segurança.
- **Garantia:** vem do OrderAccumulator (ver Idempotência em [Persistência e consistência](#persistência-e-consistência)). O registro de ordens pendentes no gateway só evita envios simultâneos da mesma chave.
- **O que se repete:** a decisão gravada, não a resposta HTTP. Uma rejeição continua rejeição, mesmo que o limite já comporte a ordem.
- **Reenvio:** é uma mensagem FIX nova, com outro MsgSeqNum e o mesmo ClOrdID. PossDupFlag fica só com o reenvio nativo. PossResend não é usado: o OrderAccumulator verifica sempre o ClOrdID, e a indicação não mudaria a decisão.
- **Página:** troca a chave quando um campo muda ou depois de uma ordem aceita ou rejeitada; mantém quando o resultado é desconhecido ou nada foi processado.

O cabeçalho segue a ideia do rascunho do IETF `draft-ietf-httpapi-idempotency-key-header`, incluindo 409 e 422, com simplificações: UUID sem aspas, sem expiração e sem impressão digital da requisição, substituída pela comparação dos termos da ordem.

| Decisão | Alternativa | Motivo |
|---|---|---|
| Conflito reconhecido pelo Text da recusa e pelo RefSeqNum | ExecutionReport `Rejected` com OrdRejReason `6` | Declararia rejeitada uma identidade que pode ter sido aceita |
| | Tag própria | Exigiria alterar o dicionário FIX |

O texto do conflito é repetido nas duas aplicações, e um teste de integração verifica que coincide. Se divergir, o resultado passa a ser desconhecido, nunca uma decisão errada.

## Exposição financeira

- **Regra:** exposição do símbolo = soma de preço × quantidade das compras aceitas menos a das vendas aceitas. `FinancialExposure.Process` é o único ponto que avalia o limite, altera a exposição e registra a decisão na ordem. O limite (R$ 100.000.000) é uma constante de domínio; a ordem é rejeitada quando a exposição projetada o ultrapassa em valor absoluto, e atingi-lo exatamente é permitido.
- **Quantidade contabilizada:** o enunciado fala em quantidade executada, mas também manda contabilizar a ordem aceita, respondida com ExecType `New`, que no FIX não indica execução. Como não há execuções no desafio, a quantidade da ordem aceita é contabilizada por inteiro, e o ExecutionReport continua com CumQty zero.
- **Validação:** o OrderAccumulator valida novamente símbolo, lado, quantidade e preço, sem depender do formulário nem da API. Valores monetários usam `decimal`.

## Persistência e consistência

Uma ordem nova e válida, com a sessão FIX ativa (ordens repetidas e conflitos estão descritos abaixo):

```mermaid
sequenceDiagram
    participant W as Página
    participant G as OrderGenerator
    participant A as OrderAccumulator
    participant D as PostgreSQL

    W->>G: POST /api/orders (Idempotency-Key)
    G->>A: NewOrderSingle (ClOrdID)
    A->>D: Inicia a transação e bloqueia a exposição do símbolo (FOR UPDATE)
    A->>D: Busca a ordem pelo ClOrdID (já gravada: repete a decisão)
    Note over A: Aplica o limite de exposição
    A->>D: Grava a ordem e, se aceita, a nova exposição
    A->>D: Commit
    alt Aceita
        A->>G: ExecutionReport New
        G->>W: 200 Accepted
    else Limite excedido
        A->>G: ExecutionReport Rejected (OrdRejReason 3)
        G->>W: 200 Rejected, com o motivo
    else Resposta não chega em 10 s ou a sessão cai
        G->>W: 504, resultado desconhecido
    end
```

- **Modelo:** PostgreSQL, acessado só pelo OrderAccumulator. `FinancialExposures` tem a exposição atual por símbolo; `Orders`, cada ordem válida avaliada, aceita ou rejeitada, com o motivo. Mensagens inválidas não são gravadas. Check constraints repetem os limites do domínio como segunda proteção.
- **Transação por ordem** (Read Committed): bloqueia a exposição do símbolo (`SELECT ... FOR UPDATE`) e só então busca a ordem pelo ClOrdID, o que enxerga uma cópia da mesma ordem confirmada enquanto esta esperava o bloqueio; se for nova, aplica a regra, grava a ordem e a exposição e confirma. Uma falha desfaz as duas gravações. O ExecutionReport só é enviado depois do commit, sem transação aberta.
- **Concorrência:** ordens do mesmo símbolo são avaliadas uma por vez; símbolos diferentes não esperam entre si. Com uma única sessão FIX as ordens já chegam em sequência; o bloqueio protege o limite se houver mais sessões ou instâncias.
- **Idempotência:** uma ordem com ClOrdID já processado e os mesmos termos (símbolo, lado, quantidade e preço) recebe a decisão gravada e não é contabilizada de novo. O índice único em `ClOrdId` garante isso mesmo entre transações simultâneas.
- **Conflito de identidade:** um ClOrdID já usado com outros termos recebe BusinessMessageReject, apresentado como 422. Um ExecutionReport `Rejected` contradiria a decisão da ordem original.
- **Identificadores:** `Id` (OrderID) é a chave primária, gerada pelo OrderAccumulator; `ClOrdId` vem do cliente, pelo OrderGenerator. Custa uma coluna e um índice a mais, mas a chave não depende de outra aplicação.
- **Inicialização:** as migrations, que criam também as três exposições zeradas, são aplicadas antes de abrir a porta FIX; se falharem, o OrderAccumulator encerra sem receber ordens. Aplicá-las na inicialização facilita a execução local e não é uma recomendação geral para produção.
- **Tempo limite:** 5 s para conectar e 5 s por comando, incluindo a espera pelo bloqueio, pois o processamento ocupa a thread da sessão FIX.

Alternativas consideradas:

| Decisão | Alternativa | Motivo |
|---|---|---|
| Bloqueio pessimista por símbolo | Concorrência otimista | Exigiria reavaliar a ordem a cada conflito |
| Regra no domínio | Atualização atômica em SQL | Levaria parte da regra para o banco |
| Exposição consolidada | Somar as ordens a cada avaliação | O custo cresceria com o histórico; em troca, exige gravar ordem e exposição juntas |

O bloqueio limita a vazão de um símbolo muito negociado. O desafio não define metas de desempenho que justifiquem outra estratégia.

## Consulta da exposição

- **Rota:** `GET /api/exposures` no OrderAccumulator, somente leitura. Retorna os três símbolos ordenados pelo nome, com `currentExposure`, `limit` e `utilizationPercentage` (100 × |exposição| / limite, sem arredondar, calculado no domínio). É uma extensão do desafio: o enunciado pede o cálculo, não a consulta.
- **Leitura:** um único SELECT sem transação explícita, sem bloqueio e sem rastreamento. Em Read Committed, ela não espera o `FOR UPDATE` do processamento e mostra o último valor confirmado. Ordenar pelo nome coincide hoje com a ordem do enum; um teste do repositório fixa essa ordem.
- **Início e encerramento:** o servidor HTTP é o último hosted service a iniciar, depois das migrations e do acceptor FIX, e o primeiro a parar. Medido no Compose com o banco pausado e uma consulta presa: o encerramento levou 5 s, com Logout, dentro dos 15 s do `stop_grace_period`.
- **Documentação:** OpenAPI e Swagger UI em Development (`/openapi/v1.json`, `/swagger`), com as respostas 200 e 500; testes confrontam o documento com a resposta real.
- **Falhas:** erro de leitura responde 500 genérico; com o banco pausado, cerca de 10 s (5 s para conectar e 5 s por comando).
- **Página:** consulta ao abrir e ao fim de cada envio ou reenvio, sem botão nem horário da leitura (decisão do usuário: para atualizar, recarrega-se a página). Uma consulta nova cancela a anterior, cuja resposta é ignorada; o navegador desiste em 15 s, pois uma aplicação pausada deixaria a requisição pendente pelo proxy indefinidamente. Falha nunca aparece como zero, e o envio não depende da consulta.

| Decisão | Alternativa | Motivo |
|---|---|---|
| HTTP no OrderAccumulator | Consulta pelo OrderGenerator, via FIX ou acesso direto ao banco | Só o OrderAccumulator acessa o banco, e o FIX não tem mensagem simples para exposição consolidada |
| Proxy do Vite com uma rota por serviço | CORS nas duas APIs | Mantém a página na mesma origem, sem configuração de CORS |
| Atualização por eventos da página | Polling ou SignalR | Basta para uma página por usuário; evita carga e infraestrutura adicionais |

## Histórico de ordens

- **Rota:** `GET /api/orders` no OrderAccumulator, somente leitura, com filtros opcionais (`symbol`, `side`, `status`), ordenação (`sortBy`: `processedAt`, `quantity`, `price` ou `totalValue`; `sortDirection`: `desc` ou `asc`) e paginação por número (`page` a partir de 1; `pageSize` 10, 20 ou 50). Lista só as ordens avaliadas e gravadas: erros de formulário e ordens não enviadas não chegam ao banco. É uma extensão do desafio.
- **Parâmetros estritos:** nomes exatos, um valor cada, inteiros só com dígitos; qualquer outro valor responde 400 com a chave do parâmetro, no formato do OrderGenerator. O binding padrão do ASP.NET aceitaria números no lugar de nomes, letras minúsculas e listas.
- **Resposta:** `items` com `orderId` (o ClOrdID, a mesma chave que a página usou no envio), dados da ordem, `totalValue`, `exposureImpact` (o total com o sinal do efeito na exposição; zero na rejeição), `status`, `rejectionReason`, `submittedAt` e `processedAt`, e os totais `page`, `pageSize`, `totalCount` e `totalPages`. `totalValue` e `exposureImpact` são calculados no domínio; o identificador interno não é exposto.
- **Leitura:** filtros, ordenação, `OFFSET`/`LIMIT` e `COUNT(*)` no banco, numa transação somente leitura em Repeatable Read: itens e total vêm do mesmo instante, sem bloquear nem esperar o processamento. O desempate é sempre pelo identificador interno, na mesma direção, para que nenhuma ordem se repita ou falte entre páginas enquanto não chegam ordens novas. Uma página além da última volta vazia, com os totais, sem buscar itens. A ordenação por total usa uma função mapeada no `DbContext` que gera `"Price" * "Quantity"`: escrita em LINQ, a quantidade seria convertida para o tipo do preço (`numeric(5,2)`) e transbordaria a partir de 1.000.
- **Índice, decidido por medição:** com 1 milhão de ordens em um PostgreSQL 18 de teste, a página 1 da ordenação padrão levava 113–141 ms (varredura completa e ordenação), e uma página distante, 402 ms. O índice `(ProcessedAt, Id)` levou a página 1 para menos de 1 ms com qualquer filtro e a página 10.000 para 29 ms. Um índice `(Symbol, ProcessedAt, Id)` no lugar de `IX_Orders_Symbol` ganharia 20 ms em páginas distantes filtradas por símbolo, mas a contagem com esse filtro passaria de 50 para 179 ms, e toda requisição conta; por isso o índice por símbolo foi mantido. O `COUNT` sem filtro (110–140 ms) e as ordenações por quantidade, preço e total ficam sem índice próprio; medidas: por preço, filtrando por símbolo, 156–165 ms, e por total, sem filtro, 511–552 ms.
- **Página:** aba "Histórico", lida ao abrir a aba e a cada mudança de filtro, ordenação ou página; trocar filtro, ordenação ou tamanho volta à página 1, e uma página que deixou de existir vai para a última. Uma consulta nova cancela a anterior; o navegador desiste em 15 s. Falha nunca aparece como lista vazia, e a falha do histórico não afeta a exposição nem o envio.

| Decisão | Alternativa | Motivo |
|---|---|---|
| Paginação por número com total | Cursor ("carregar mais") | Permite pular para uma página; em troca, ordens novas deslocam a lista entre páginas |
| Item e total na mesma transação Repeatable Read | Duas leituras independentes | O total sempre corresponde às páginas mostradas, sem bloqueio |
| Só o índice `(ProcessedAt, Id)` | Também `(Symbol, ProcessedAt, Id)` | Medição: o composto por símbolo tornaria mais lenta a contagem feita em toda requisição |

## Recuperação após falhas

Três mecanismos diferentes atuam depois de uma queda ou reinício:

| Mecanismo | Responsável | O que faz |
|---|---|---|
| Recuperação da sessão | QuickFIX/n | Reconecta e continua a numeração gravada em disco |
| Reenvio nativo do FIX | QuickFIX/n | Ao notar um salto na sequência, um lado envia ResendRequest e o outro retransmite as mensagens gravadas, com PossDupFlag |
| Reprocessamento da ordem | OrderAccumulator | Um ClOrdID já gravado recebe a decisão original, sem nova contabilização |

O que acontece com uma ordem, conforme o momento da falha:

| Momento | Resultado após a reconexão |
|---|---|
| Antes de o OrderAccumulator processá-la | É reenviada, processada e contabilizada uma vez |
| Depois do commit, antes de a sequência avançar | É reenviada e respondida com a decisão gravada e o mesmo OrderID |
| Depois de o ExecutionReport ser gravado na sessão, antes de chegar | O mesmo relatório é retransmitido, com o mesmo ExecID |

Nos três casos, a requisição HTTP original já terminou com 504, e a resposta recuperada é apenas registrada no log do OrderGenerator. Se o cliente já tiver reenviado a ordem, a resposta recuperada pode concluir o reenvio, pois a decisão é a mesma.

A recuperação nativa só se tornou segura com a idempotência do processamento: antes dela, uma ordem reenviada poderia contar duas vezes.

**O que não é garantido:**

- Não é entrega exatamente uma vez. O FIX pode repetir mensagens; o que ocorre uma única vez é a contabilização.
- A sessão e o PostgreSQL são gravados separadamente, sem transação entre eles. O commit vem antes da resposta, e a idempotência cobre o intervalo.
- O OrderGenerator não guarda requisições HTTP pendentes: se reiniciar, a resposta chega sem ninguém à espera.
- Uma ordem recusada por falha técnica, como banco indisponível, é considerada entregue pelo protocolo e não volta. Nada foi contabilizado se o commit não ocorreu, e cabe ao usuário reenviá-la com a mesma chave.
- O QuickFIX/n recusa mensagens enviadas há mais de 120 s e as considera entregues. O reenvio renova esse horário, mas uma ordem que fique parada na conexão além desse tempo, com o OrderAccumulator travado, pode ser descartada sem ser processada.
- O QuickFIX/n não força a escrita em disco. Os arquivos resistem à morte do processo, mas não necessariamente a uma queda do sistema operacional.
- Uma ordem com resultado desconhecido pode ser aceita bem depois, sem prazo de validade. Se o usuário tiver enviado outra igual com outra chave, as duas contam.
- Os arquivos da sessão contêm as mensagens FIX e crescem até um reset coordenado, descrito no README.

| Decisão | Alternativa | Motivo |
|---|---|---|
| `FileStore` nativo | Sessão no PostgreSQL ou armazenamento próprio | Já vem no QuickFIX/n; o OrderGenerator continua sem banco |
| Processamento na thread da sessão FIX | Fila interna ou broker | A ordem de chegada é mantida e a sequência só avança depois do commit. Uma fila liberaria a thread, mas exigiria durabilidade, controle de backlog e recuperação próprios |

Em troca, uma gravação lenta atrasa as demais mensagens da sessão. O desafio não define volume que justifique a alternativa.

## Qualidade e testes

- Integração contínua com GitHub Actions (`.github/workflows/ci.yml`): build e testes .NET em Release, incluindo os testes com PostgreSQL, e lint, testes e build do frontend, em jobs separados e com permissão só de leitura. Stryker e SonarQube ficam fora do CI, por serem lentos e servirem a análises pontuais.
- Testes de mutação com Stryker.NET, ferramenta local versionada em `dotnet-tools.json`, com o escopo em `stryker-config.json` de cada projeto de teste de unidade: domínio, serviços de aplicação, conversão das mensagens FIX e, no OrderGenerator, leitura e validação da entrada da API. Sem nota mínima: os mutantes sobreviventes são avaliados um a um. No OrderAccumulator, os testes com banco ficam fora da configuração versionada.
- Análise estática com SonarQube Community, executada localmente em container descartável, sem configuração nem token no repositório; o roteiro está no README. Migrations, testes, `dist` e `node_modules` ficam fora da análise.

Resultados medidos em 2026-12-21:

| Medição | Resultado |
|---|---|
| Stryker, OrderGenerator | 82,80% (77 de 93 mutantes detectados) |
| Stryker, OrderAccumulator, sem os testes com banco | 73,21% (82 de 87; 25 mutantes sem cobertura, 21 deles no `OrderProcessingService`) |
| Stryker, `OrderProcessingService` com os testes com banco | 71,43% (15 de 20; 1 sem cobertura) |
| SonarQube, backend | 0 bugs, 0 vulnerabilidades, 0 security hotspots, 22 code smells, cobertura de 96,7% (linhas 97,7%, ramos 93,3%), duplicação de 1,3%, quality gate aprovado |
| SonarQube, frontend | 0 issues, quality gate aprovado; cobertura não medida |

Os mutantes sobreviventes são, na maior parte, equivalentes (mudanças que nenhum número JSON válido distingue), logs e mensagens de exceção; o conteúdo e a ordem dos logs são verificados pelos testes de integração. Os code smells são avisos de baixo impacto (argumentos de log avaliados com o log desligado, `Run` síncrono no `Program.cs`, declaração `public partial class Program` desnecessária no .NET 10, `Dispose` em classes de teste). Os testes passaram a escolher portas fora das faixas efêmeras: com as suítes em paralelo, uma porta escolhida na faixa efêmera chegou a ser ocupada por outro processo antes de o teste abri-la.

## Decisões em aberto

Observabilidade além dos logs. Esse ponto ainda não foi implementado nem definido.

## Estado atual

O OrderGenerator valida ordens, envia-as ao OrderAccumulator via FIX 4.4 e mapeia a resposta para HTTP: 200 (aceita/rejeitada, com o motivo quando o limite é excedido), 409 (mesma chave em andamento), 422 (chave de outra ordem), 503 (não enviada), 504 (resultado desconhecido, com `orderId`) e 500 genérico; erros de entrada retornam 400 ProblemDetails sem mensagens internas do desserializador. As duas APIs são documentadas por OpenAPI/Swagger UI em Development e consumidas pelo frontend React. O OrderAccumulator aplica o limite de exposição por símbolo, grava ordens e exposição no PostgreSQL e expõe a exposição em `GET /api/exposures` e as ordens avaliadas em `GET /api/orders`, exibidas pela página nas abas "Nova ordem" e "Histórico".

Limitações atuais:

- Uma ordem com resultado desconhecido pode ser contabilizada depois: o painel mostra o efeito na próxima consulta, e o histórico a lista depois de processada, mas a página não liga essa linha ao resultado mostrado; a decisão no formulário só é conhecida reenviando-a com a mesma chave.
- A chave é fixada pela primeira ordem gravada, não pela primeira requisição: se esta falhar antes do commit e a chave voltar com outros dados, eles é que são processados. A página nunca faz isso.
- A página guarda a chave só em memória e mostra uma ordem por vez: recarregá-la ou enviar outra ordem perde a opção de reenviar a anterior. `crypto.randomUUID()` exige `localhost` ou HTTPS.
- O 409 vale para uma instância do OrderGenerator; com várias, a contabilização única continua garantida pelo banco.
- Com o banco indisponível durante a execução, a ordem aparece como resultado desconhecido (504), mesmo quando nada foi gravado, e a espera atrasa as demais ordens da sessão.
- A primeira ordem após iniciar o OrderAccumulator leva alguns segundos, enquanto o EF Core é carregado; em uma máquina lenta pode passar dos 10 s de espera e aparecer como 504, embora processada.
- Uma queda abrupta do OrderAccumulator só é percebida quando a conexão ou o heartbeat falha; até lá, uma ordem pode resultar em 504 em vez de 503.
- A sessão FIX não tem autenticação (usuário/senha ou TLS); enquanto a contraparte está indisponível, o QuickFIX/n registra um erro com exceção a cada tentativa de conexão.
- O frontend só é servido pelo servidor de desenvolvimento do Vite, e depende do seu proxy para alcançar as APIs.
- O painel de exposição não se atualiza sozinho: ordens de outra aba ou recuperadas depois de uma falha só aparecem após o próximo envio ou ao recarregar a página, o que perde a opção de reenviar uma ordem sem resultado.
- `GET /api/exposures` e `GET /api/orders` não têm autenticação. Com a porta HTTP ocupada, o OrderAccumulator não inicia, nem a sessão FIX.
- No histórico, ordens que chegam enquanto se navega deslocam as páginas: uma ordem pode reaparecer na página seguinte. A contagem e as ordenações por quantidade, preço e total percorrem as ordens filtradas, o que fica mais lento com muitas ordens (com 1 milhão, medido: até 552 ms ordenando por total).
- Testes sensíveis a tempo podem falhar raramente com a máquina sobrecarregada: em 25 execuções sob carga, um reenvio após timeout no teste do gateway do OrderGenerator ficou sem resposta uma vez (causa não identificada; hipótese: queda da sessão, que usa heartbeat de 1 s nos testes). Uma falha anterior no teste de logs do fluxo completo não se repetiu.
- `submittedAt` vem do relógio do OrderGenerator e `processedAt` do OrderAccumulator; com relógios diferentes, podem parecer fora de ordem. A ordenação usa só `processedAt`.
