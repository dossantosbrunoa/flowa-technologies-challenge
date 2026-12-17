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
- `src/OrderGenerator`: ASP.NET Core (minimal API). Atualmente expõe apenas `GET /health`.
- `src/OrderAccumulator`: .NET Generic Host (Worker SDK). Atualmente não possui hosted services; inicia e encerra de forma graciosa.
- `tests/OrderGenerator.Tests`, `tests/OrderAccumulator.Tests`: xUnit (v2), cada um referenciando apenas a própria aplicação. O OrderGenerator usa `WebApplicationFactory` para testes HTTP em memória.
- Não há referências de projeto entre as duas aplicações nem projeto compartilhado.

## Decisões em aberto

Tecnologia de frontend, correlação de respostas e comportamento de timeout, persistência de negócio, configuração de armazenamento da sessão, idempotência, estratégia de concorrência e observabilidade. Esses pontos ainda não foram implementados nem definidos.

O enunciado afirma que ordens aceitas (ExecType New) entram no cálculo de exposição, enquanto sua fórmula se refere à quantidade executada. Essa interpretação específica do desafio deve ser esclarecida na implementação da regra financeira e documentada explicitamente.

## Estado atual

Apenas bootstrap. As duas aplicações compilam e executam; comunicação FIX, tratamento de ordens e regras de exposição ainda não foram implementados.
