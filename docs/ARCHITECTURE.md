# Arquitetura

## Contexto

O desafio consiste em duas aplicações C# independentes que se comunicam via FIX 4.4 usando QuickFIX/n. O OrderGenerator oferece uma interface web para envio de ordens e apresentação do resultado. O OrderAccumulator avalia as ordens contra um limite de exposição absoluta por símbolo de R$ 100.000.000 e responde com um ExecutionReport.

## Decisões de design

- Arquitetura em camadas simplificada em cada aplicação. Pastas e abstrações são introduzidas quando responsabilidades reais as justificam; não há simetria obrigatória entre as aplicações.
- O OrderGenerator é responsável pela apresentação e pela orquestração das ordens. O OrderAccumulator é responsável pelas regras financeiras e pelo processamento das ordens.
- FIX é uma fronteira de infraestrutura. Respostas da API pública não devem expor mensagens FIX brutas nem detalhes internos da sessão. Os resultados aceito, rejeitado e desconhecido devem ser diferenciados.
- Quando a comunicação for introduzida, usar os mecanismos nativos de recuperação de sessão do FIX. Não reenviar ordens de negócio indiscriminadamente.
- As aplicações devem permanecer executáveis de forma independente e não devem referenciar uma à outra.
- Preferir código simples, testável e entrega incremental.

## Estrutura da solução

- `FlowaChallenge.sln` (formato SLN clássico), todos os projetos com alvo `net10.0`; SDK fixado por `global.json` (10.0.100, roll forward `latestFeature`).
- `src/OrderGenerator`: ASP.NET Core. `GET /health` (Minimal API) e `POST /api/orders` (controller MVC), organizados em pastas:
  - `Controllers`: controller, contratos HTTP (validação por DataAnnotations, incluindo múltiplo de 0.01) e regras JSON estritas: enums só por nome (rejeita números, strings numéricas e combinações como `"PETR4, VALE3"`), decimais só quando representados exatamente (sem o arredondamento silencioso do leitor padrão) e propriedades duplicadas recusadas. As propriedades do contrato são anuláveis com `[Required]` para que campo ausente ou nulo seja reportado por campo; uma fábrica de resposta 400 (`InvalidRequestResponse`) padroniza os erros por nome de campo, distingue campo vazio ("is required") de valor inválido ("has an invalid value") e usa a chave `body` para problemas no corpo inteiro, sem mensagens do desserializador.
  - `Application`: `OrderSubmissionService` gera o identificador da ordem e a submete pela fronteira `IOrderSubmissionGateway`, cujo resultado distingue aceita, rejeitada, indisponível (não enviada) e desconhecida.
  - `Domain`: enums (`Symbol`, `OrderSide`, `OrderStatus`) e `Order` imutável, sem regras financeiras nem dependências de infraestrutura.
  - `Controllers/OpenApi`: documentação OpenAPI nativa (`Microsoft.AspNetCore.OpenApi`) com Swagger UI (`Swashbuckle.AspNetCore.SwaggerUI`), expostas somente em Development. As mesmas regras JSON (enums por nome, números estritos) são aplicadas ao MVC e às opções lidas pelo gerador; um schema transformer completa o que o gerador não infere (enums textuais e decimais como `number`, que os conversores customizados ocultam do gerador, `multipleOf: 0.01` e exemplo de requisição) e um document transformer remove `null` das propriedades obrigatórias, pois a API rejeita `null` mesmo com propriedades anuláveis em C#. Testes validam o documento real e confrontam seus limites com o comportamento da API.
  - `Infrastructure/Simulation`: gateway simulado determinístico, configurado por `OrderSimulation` e ativo somente em Development; será substituído pela implementação FIX.
- `src/OrderGenerator.Web`: frontend React + TypeScript criado com Vite (npm, `package-lock.json` versionado), fora da solução .NET e sem projeto C#. Estrutura: `types` (contrato da API em tipos TS), `api` (cliente `POST /api/orders` que classifica a resposta em aceita, rejeitada, dados inválidos, indisponível, desconhecida, falha técnica ou falha de comunicação, sem expor payload técnico), `validation` (mesmas regras de entrada da API, sem arredondar valores, e filtros de digitação: quantidade só com dígitos e preço com máscara de vírgula automática; alterações que mudariam o significado do valor são recusadas com mensagem em vez de transformadas) e `components` (formulário e resultado). Testes em `tests/` (espelhando `src/`) com Vitest, Testing Library e jsdom; `fetch` é simulado, sem backend. Estado com hooks nativos; envio único por vez (botão bloqueado e guarda contra duplo clique, que não equivale a idempotência) e sem retry automático. Em desenvolvimento, o proxy do Vite encaminha `/api` para o backend; publicação integrada ao ASP.NET não faz parte do escopo atual.
- `src/OrderAccumulator`: .NET Generic Host (Worker SDK). Atualmente não possui hosted services; inicia e encerra de forma graciosa.
- `tests/OrderGenerator.Tests`, `tests/OrderAccumulator.Tests`: xUnit (v2), cada um referenciando apenas a própria aplicação. O OrderGenerator usa `WebApplicationFactory` para testes HTTP em memória.
- Testes seguem a mesma estrutura de pastas do projeto testado e nomes no padrão `Given<Contexto>_When<Ação>_Then<Resultado>`; testes de erro verificam status, campo e mensagem retornados.
- Não há referências de projeto entre as duas aplicações nem projeto compartilhado.
- `compose.yaml` (raiz) executa localmente os três componentes, cada um com seu Dockerfile (`src/OrderAccumulator`, `src/OrderGenerator`, `src/OrderGenerator.Web`): imagens .NET multi-stage (SDK para build, runtime/aspnet para execução, usuário não-root) e o frontend no servidor de desenvolvimento do Vite (Node 24, usuário `node`). Destina-se apenas a desenvolvimento: API em Development com simulação configurável por variáveis, portas publicadas só em `127.0.0.1`. O proxy do Vite usa `API_PROXY_TARGET` (padrão `http://localhost:5077`, lido apenas pelo servidor de desenvolvimento). A execução individual de cada aplicação continua suportada.

## Decisões em aberto

Correlação de respostas e comportamento de timeout, persistência de negócio, configuração de armazenamento da sessão, idempotência, estratégia de concorrência e observabilidade. Esses pontos ainda não foram implementados nem definidos.

O enunciado afirma que ordens aceitas (ExecType New) entram no cálculo de exposição, enquanto sua fórmula se refere à quantidade executada. Essa interpretação específica do desafio deve ser esclarecida na implementação da regra financeira e documentada explicitamente.

## Estado atual

O OrderGenerator valida ordens e as submete a um processamento simulado, mapeando o resultado para HTTP: 200 (aceita/rejeitada), 503 (não enviada), 504 (resultado desconhecido, com `orderId`) e 500 genérico; erros de entrada retornam 400 ProblemDetails sem mensagens internas do desserializador. A API é documentada por OpenAPI/Swagger UI em Development e consumida pelo frontend React, que identifica o modo simulado. Comunicação FIX e regras de exposição ainda não foram implementadas.

Limitações atuais: a simulação não envia ordens a nenhum sistema; não há persistência, idempotência nem consulta posterior do resultado de uma ordem com resultado desconhecido. O aviso de modo simulado do frontend é fixo e deverá ser revisto quando a comunicação FIX substituir o gateway simulado. O frontend só é servido pelo servidor de desenvolvimento do Vite.
