# Flowa Challenge — OrderGenerator & OrderAccumulator

Duas aplicações C# independentes que trocarão ordens via FIX 4.4: o OrderGenerator envia ordens a partir de um formulário web e o OrderAccumulator controla a exposição financeira por símbolo.

>  This is a challenge by [Coodesh](https://coodesh.com/)

## Estado atual

Apenas o bootstrap inicial. Comunicação FIX, formulário de ordens e regras de exposição **ainda não foram implementados**.

- OrderGenerator: aplicação ASP.NET Core mínima que expõe `GET /health` (retorna `Healthy`).
- OrderAccumulator: host Worker Service que inicia e encerra de forma graciosa; ainda sem processamento.

## Tecnologias

- C# / .NET 10 (SDK fixado via `global.json`, com roll forward para a feature band mais recente)
- ASP.NET Core (OrderGenerator)
- .NET Generic Host / Worker Service (OrderAccumulator)
- xUnit, Microsoft.AspNetCore.Mvc.Testing (testes)

## Estrutura

```
FlowaChallenge.sln
src/OrderGenerator/           Aplicação ASP.NET Core
src/OrderAccumulator/         Aplicação Worker Service
tests/OrderGenerator.Tests/   Testes xUnit do OrderGenerator
tests/OrderAccumulator.Tests/ Testes xUnit do OrderAccumulator (ainda sem testes)
```

## Pré-requisitos

- .NET SDK 10.0.100 ou superior na linha 10.0

## Build e testes

```bash
dotnet restore FlowaChallenge.sln
dotnet build FlowaChallenge.sln --no-restore
dotnet test FlowaChallenge.sln --no-build
```

## Execução

OrderGenerator (escuta em `http://localhost:5077` com o perfil de inicialização padrão):

```bash
dotnet run --project src/OrderGenerator
curl http://localhost:5077/health
```

OrderAccumulator (encerre com Ctrl+C):

```bash
dotnet run --project src/OrderAccumulator
```

## Finalização e Instruções para a Apresentação

1. Adicione o link do repositório com a sua solução na questão na plataforma
2. Verifique se o Readme está bom e faça o commit final em seu repositório;
3. Envie e aguarde as instruções para seguir. Caso o teste tenha apresentação de vídeo, dentro da tela de entrega será possível gravar após adicionar o link do repositório. Sucesso e boa sorte. =)

## Suporte

Para tirar dúvidas sobre o processo envie uma mensagem diretamente a um especialista no chat da plataforma.
