# lkd-middlewares-1-net — Pipeline de Middlewares no ASP.NET Core 10

[![CI](https://github.com/LeaoSomogyi/lkd-middlewares-1-net/actions/workflows/ci.yml/badge.svg)](https://github.com/LeaoSomogyi/lkd-middlewares-1-net/actions/workflows/ci.yml)

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![C# 14](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET%20Core-MVC%20%2B%20Controllers-512BD4)
![MongoDB 8](https://img.shields.io/badge/MongoDB-8-47A248?logo=mongodb&logoColor=white)
![k6](https://img.shields.io/badge/k6-load%20test-7D64FF?logo=k6&logoColor=white)
![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)

Este repositório faz parte da série **"ASP.NET Core vs Spring Boot"** que publico no LinkedIn. A ideia **não** é eleger
um vencedor, e sim mostrar os pontos fortes de cada stack implementando **exatamente o mesmo contrato HTTP e o mesmo
comportamento** dos dois lados. Este é o **post #1: o pipeline de uma requisição** — middlewares, filtros e tratamento
global de exceções.

- Este repo (.NET 10): <https://github.com/LeaoSomogyi/lkd-middlewares-1-net>
- Repo irmão (Java 25 / Spring Boot 4.1): <https://github.com/LeaoSomogyi/lkd-middlewares-1-java>
- Repo central da série: <https://github.com/LeaoSomogyi/lkd-java-vs-net-posts>

---

## Sumário

1. [O que este repo demonstra](#1-o-que-este-repo-demonstra)
2. [Arquitetura](#2-arquitetura)
3. [Como rodar](#3-como-rodar)
4. [Tour pelo código](#4-tour-pelo-código)
5. [Ordem de execução e pegadinhas](#5-ordem-de-execução-e-pegadinhas)
6. [Lado a lado com o Spring Boot](#6-lado-a-lado-com-o-spring-boot)
7. [Testes](#7-testes)
8. [Performance (k6)](#8-performance-k6)
9. [Estrutura de pastas](#9-estrutura-de-pastas)
10. [Licença](#10-licença)

---

## 1. O que este repo demonstra

- **Middleware convencional** (classe com `InvokeAsync(HttpContext)`) para **Correlation Id**, com `ILogger.BeginScope`
  fazendo o papel do `MDC` do Java.
- **Middleware de timing** com `Stopwatch` + **`Response.OnStarting`** — a forma idiomática de adicionar um header
  *depois* que o controller rodou, mesmo com a resposta sendo transmitida em streaming.
- **Filtro do MVC** (`IAsyncActionFilter`) para **API Key** nas operações de escrita — o paralelo do
  `HandlerInterceptor` do Spring — e uma **diferença real** de comportamento entre as stacks: POST sem chave e com
  corpo inválido dá **400 aqui** e **401 no Spring** (ver [Pegadinhas](#5-ordem-de-execução-e-pegadinhas)).
- **`IExceptionHandler` + `AddProblemDetails()`** para transformar qualquer exceção em **ProblemDetails (RFC 9457)**,
  com `correlationId` e sem vazar stack trace.
- Um endpoint **`/api/pipeline/trace`** que devolve, em ordem, cada peça por onde a requisição passou — a ordem de
  execução fica **visível**.
- **MVC + Repository** com o driver oficial `MongoDB.Driver`, documento **idêntico** ao gravado pelo Spring Data (um
  produto criado pelo Java é lido pelo .NET e vice-versa).
- **Central Package Management** (`Directory.Packages.props`) + `Directory.Build.props`.
- **Testes de integração** com `WebApplicationFactory<Program>` (sem Mongo real) e **teste de carga** com k6.

## 2. Arquitetura

### Camadas

```mermaid
flowchart LR
    Client([Cliente HTTP])

    subgraph Pipeline["Pipeline ASP.NET Core"]
        direction LR
        EH[ExceptionHandler<br/>GlobalExceptionHandler]
        CID[CorrelationIdMiddleware]
        RT[RequestTimingMiddleware]
        RO[Routing]
        subgraph MVC["MVC (filtros)"]
            MS[ModelStateInvalidFilter<br/>do ApiController, Order -2000]
            AK[ApiKeyFilter<br/>Order 0]
        end
    end

    subgraph App["Aplicação"]
        C[Controllers]
        S[Services]
        R[(IProductRepository)]
        MR[MongoProductRepository]
    end

    DB[(MongoDB<br/>lkd.products)]

    Client --> EH --> CID --> RT --> RO --> MS --> AK --> C
    C --> S --> R
    R -.implementação.-> MR --> DB
```

`Controller → Service → Repository (interface) → implementação MongoDB`. DTOs de request/response são separados da
entidade, com mapeamento manual (mapeadores ficam para outro post).

### Uma requisição `POST /api/products`

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente
    participant EH as ExceptionHandlerMiddleware
    participant CID as CorrelationIdMiddleware
    participant RT as RequestTimingMiddleware
    participant RO as Routing
    participant MS as ModelStateInvalidFilter (Order -2000)
    participant AK as ApiKeyFilter (Order 0)
    participant PC as ProductsController.Create
    participant PS as ProductService
    participant DB as MongoDB

    C->>EH: POST /api/products (X-Api-Key, JSON)
    EH->>CID: next()
    CID->>CID: lê/gera X-Correlation-Id, BeginScope, OnStarting(header)
    CID->>RT: next()
    RT->>RT: Stopwatch, OnStarting(X-Elapsed-Ms)
    RT->>RO: next()
    RO->>RO: escolhe o endpoint (GetEndpoint() != null)
    RO->>MS: MVC: model binding → action filters (em ordem de Order)
    alt corpo inválido (com ou SEM chave!)
        MS-->>C: 400 ValidationProblemDetails (errors)
    else corpo válido
        MS->>AK: next()
        alt sem chave / chave errada
            AK-->>C: 401 ProblemDetails (curto-circuito)
        else chave ok
            AK->>PC: next() → executa a action
            PC->>PS: CreateAsync(request)
            PS->>DB: insertOne(products)
            DB-->>PS: ok
            PS-->>PC: ProductResponse
            PC-->>RT: 201 Created + Location
        end
    end
    Note over CID,RT: Antes do 1º byte: callbacks OnStarting<br/>adicionam X-Correlation-Id e X-Elapsed-Ms
    RT->>RT: log "POST /api/products -> 201 em X ms"
    RT-->>C: resposta
    Note over EH: Se qualquer etapa lançar exceção,<br/>ela sobe até aqui → GlobalExceptionHandler → ProblemDetails
```

## 3. Como rodar

**Pré-requisito: só Docker** (com Docker Compose v2). Não precisa ter o .NET SDK instalado para subir a aplicação.

```bash
docker compose up --build
```

- API: <http://localhost:8082>
- Swagger UI: <http://localhost:8082/swagger> (documento OpenAPI em <http://localhost:8082/openapi/v1.json>)
- MongoDB: `localhost:27017` (se a porta estiver ocupada — por exemplo pelo compose do repo Java —, use
  `MONGO_PORT=27018 docker compose up --build`)
- API key padrão: `lkd-demo-key` (troque com `API_KEY=minha-chave docker compose up --build`)

> Quer rodar sem Docker? Com o .NET 10 SDK e um Mongo local: `dotnet run --project src/Lkd.Middlewares.Api`
> (sobe em <http://localhost:8082> pelo `launchSettings.json`).

### Testando pelo Swagger

1. Abra <http://localhost:8082/swagger> e clique em **Authorize**.
2. Informe `lkd-demo-key` (header `X-Api-Key`), confirme em **Authorize** e feche a janela.
3. Em **POST /api/products**, clique em **Try it out** → **Execute**: o corpo de exemplo já vem preenchido (`201`).

### Exemplos com `curl`

```bash
BASE=http://localhost:8082
KEY=lkd-demo-key

# Health
curl -i $BASE/health
# 200 {"status":"UP"}

# Criar produto (com API key) -> 201 + Location
curl -i -X POST $BASE/api/products \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: $KEY" \
  -H "X-Correlation-Id: meu-id-123" \
  -d '{"name":"Teclado","sku":"KB-001","price":199.90,"stock":10}'

# Criar SEM API key -> 401 ProblemDetails ("Missing X-Api-Key header.")
curl -i -X POST $BASE/api/products \
  -H "Content-Type: application/json" \
  -d '{"name":"Teclado","sku":"KB-001","price":199.90,"stock":10}'

# Corpo inválido (com API key) -> 400 ProblemDetails com "errors" (chaves camelCase, mensagens iguais às do Java)
curl -i -X POST $BASE/api/products \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: $KEY" \
  -d '{"name":"","sku":"KB-002","price":0,"stock":-1}'

# Listar
curl -i $BASE/api/products

# Buscar por id (troque pelo id retornado no POST)
ID=665f1f77bcf86cd799439011
curl -i $BASE/api/products/$ID

# Id inexistente ou inválido -> 404 ProblemDetails ("Product not found")
curl -i $BASE/api/products/nao-existe

# Atualizar -> 200
curl -i -X PUT $BASE/api/products/$ID \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: $KEY" \
  -d '{"name":"Teclado Mecânico","sku":"KB-001","price":349.90,"stock":5}'

# Remover -> 204
curl -i -X DELETE $BASE/api/products/$ID -H "X-Api-Key: $KEY"

# Ver a ordem do pipeline
curl -s $BASE/api/pipeline/trace
# {"correlationId":"...","stack":"aspnetcore-10",
#  "steps":["CorrelationIdMiddleware","RequestTimingMiddleware","Routing","ApiKeyFilter(skipped: GET)","PipelineController.Trace"]}

# Exceção não tratada -> 500 ProblemDetails (sem stack trace, com correlationId)
curl -i $BASE/api/pipeline/boom
```

Exemplo de 500:

```http
HTTP/1.1 500 Internal Server Error
Content-Type: application/problem+json
X-Correlation-Id: 3f2b8c1e-5a8e-4c0e-9a51-0c7c2f6b1d2a
X-Elapsed-Ms: 1.42

{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.6.1",
  "title": "Internal Server Error",
  "status": 500,
  "detail": "An unexpected error occurred. Use the correlationId to find the details in the logs.",
  "instance": "/api/pipeline/boom",
  "traceId": "00-...",
  "correlationId": "3f2b8c1e-5a8e-4c0e-9a51-0c7c2f6b1d2a"
}
```

E o 400 de validação (mesmo corpo de erro do repo Java):

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "See the 'errors' field for details.",
  "instance": "/api/products",
  "errors": {
    "name": ["name is required"],
    "price": ["price must be greater than 0"],
    "stock": ["stock must be greater than or equal to 0"]
  },
  "traceId": "00-...",
  "correlationId": "..."
}
```

E no log do container (repare no `CorrelationId:` vindo do logging scope):

```text
2026-12-03T01:00:00.123Z info: Lkd.Middlewares.Api.Pipeline.RequestTimingMiddleware[0] => CorrelationId:meu-id-123 POST /api/products -> 201 em 12.48 ms
```

## 4. Tour pelo código

| Peça do pipeline | Arquivo | O que faz |
|---|---|---|
| Registro e **ordem** do pipeline | [`Program.cs`](src/Lkd.Middlewares.Api/Program.cs) | Registra serviços e middlewares, comentado passo a passo |
| 1. Correlation Id | [`CorrelationIdMiddleware.cs`](src/Lkd.Middlewares.Api/Pipeline/CorrelationIdMiddleware.cs) | Lê/gera `X-Correlation-Id`, abre `BeginScope`, devolve o header via `OnStarting` |
| 2. Logging / timing | [`RequestTimingMiddleware.cs`](src/Lkd.Middlewares.Api/Pipeline/RequestTimingMiddleware.cs) | `Stopwatch`, log `METHOD PATH -> STATUS em X ms`, header `X-Elapsed-Ms` via `OnStarting` |
| 3. API Key (filtro MVC) | [`ApiKeyFilter.cs`](src/Lkd.Middlewares.Api/Pipeline/ApiKeyFilter.cs) | `IAsyncActionFilter` global; cobra `X-Api-Key` só onde há `[RequireApiKey]` |
| 3. Marcador | [`RequireApiKeyAttribute.cs`](src/Lkd.Middlewares.Api/Pipeline/RequireApiKeyAttribute.cs) | Atributo lido nos metadados do endpoint |
| 4. Exceções → ProblemDetails | [`GlobalExceptionHandler.cs`](src/Lkd.Middlewares.Api/Pipeline/GlobalExceptionHandler.cs) | `IExceptionHandler`: `ProductNotFoundException` → 404, resto → 500 |
| 4. Enriquecimento do ProblemDetails | [`ProblemDetailsCustomization.cs`](src/Lkd.Middlewares.Api/Pipeline/ProblemDetailsCustomization.cs) | Adiciona `correlationId` e `instance` em **todo** ProblemDetails (401, 400, 404, 500) |
| OpenAPI / Swagger | [`OpenApiExtensions.cs`](src/Lkd.Middlewares.Api/Configuration/OpenApiExtensions.cs) | Transformers sobre o OpenAPI nativo: info, esquema `ApiKey` só em `[RequireApiKey]`, exemplos |
| Trace por request | [`PipelineTrace.cs`](src/Lkd.Middlewares.Api/Pipeline/PipelineTrace.cs) | Lista em `HttpContext.Items["pipeline.trace"]` |
| Endpoints didáticos | [`PipelineController.cs`](src/Lkd.Middlewares.Api/Controllers/PipelineController.cs) | `/api/pipeline/trace` e `/api/pipeline/boom` |
| CRUD | [`ProductsController.cs`](src/Lkd.Middlewares.Api/Controllers/ProductsController.cs) | Controller enxuto: sem try/catch, sem `if null` |
| Regras | [`ProductService.cs`](src/Lkd.Middlewares.Api/Services/ProductService.cs) | Lança `ProductNotFoundException`; trunca `createdAt` em ms |
| Persistência | [`MongoProductRepository.cs`](src/Lkd.Middlewares.Api/Repositories/MongoProductRepository.cs) | Driver oficial; id inválido → "não encontrado" |
| Entidade | [`Product.cs`](src/Lkd.Middlewares.Api/Domain/Product.cs) | Mapeamento BSON idêntico ao do Spring Data (`decimal128`, `createdAt` UTC) |
| DI do Mongo | [`ServiceCollectionExtensions.cs`](src/Lkd.Middlewares.Api/Configuration/ServiceCollectionExtensions.cs) | `IMongoClient`/`IMongoDatabase` singleton, repository scoped |
| Testes | [`tests/Lkd.Middlewares.Tests`](tests/Lkd.Middlewares.Tests) | `WebApplicationFactory<Program>` + repository em memória |

## 5. Ordem de execução e pegadinhas

### A ordem de registro É a ordem de execução

```csharp
app.UseExceptionHandler();                      // 1. embrulha TUDO
app.UseMiddleware<CorrelationIdMiddleware>();   // 2.
app.UseMiddleware<RequestTimingMiddleware>();   // 3.
app.UseRouting();                               // 4. escolhe o endpoint
app.MapControllers();                           // 5. MVC (e seu pipeline de filtros)
```

Cada `Use*` embrulha tudo o que vem depois — bonecas russas. Na **ida** a requisição passa de cima para baixo; na
**volta**, de baixo para cima. Por isso o `UseExceptionHandler()` vem **primeiro**: é o único lugar que enxerga uma
exceção lançada por qualquer peça abaixo dele.

### Dois pipelines, não um

ASP.NET Core tem **dois** níveis:

1. **Middlewares** (`IApplicationBuilder`): valem para qualquer requisição, até as que não casam com nenhuma rota.
   Não sabem nada de controller/action (a não ser via `GetEndpoint()` depois do `UseRouting`).
2. **Filtros do MVC**: só existem para requisições que chegaram a um controller. Têm acesso à action, aos argumentos
   já "bindados", ao `ModelState` e ao `IActionResult`. Ordem: Authorization → Resource → *(model binding)* →
   **Action** → *(controller)* → Exception → Result.

| Quero... | Use |
|---|---|
| Algo para **toda** requisição (correlation id, timing, CORS, compressão) | Middleware |
| Algo que depende da **action** / de atributos / do model binding | Filtro do MVC |
| Transformar exceções em resposta de erro **padronizada** | `IExceptionHandler` + `UseExceptionHandler()` |

### Pegadinha 1 — "header depois que a resposta começou"

Depois que o primeiro byte do corpo sai, os headers já foram enviados (`Response.HasStarted == true`). Escrever
`context.Response.Headers["X-Elapsed-Ms"] = ...` **depois** do `await next(context)` lança `InvalidOperationException`.
A saída idiomática é **`Response.OnStarting(callback)`**: o callback roda no último instante antes dos headers
saírem. Consequência honesta: `X-Elapsed-Ms` mede o tempo até a resposta começar; o log mede o tempo total.

> No Spring o problema é o mesmo ("response committed"); lá a solução é bufferizar o corpo com
> `ContentCachingResponseWrapper` e só depois fazer `copyBodyToResponse()`. Funciona, mas custa memória por request.

### Pegadinha 2 — o `ExceptionHandler` faz `Response.Clear()`

Quando uma exceção chega ao `ExceptionHandlerMiddleware`, ele **limpa a resposta** (status e **headers**) antes de
escrever o ProblemDetails. Se o `CorrelationIdMiddleware` tivesse setado o header direto, o 500 sairia **sem**
`X-Correlation-Id` — justamente na resposta em que você mais precisa dele. Callbacks de `OnStarting` **não** são
limpos, então o header sobrevive. (Há um teste cobrindo isso.)

### Pegadinha 3 — o logging scope já fechou quando a exceção chega no handler

O `using (logger.BeginScope(...))` do `CorrelationIdMiddleware` é desfeito enquanto a exceção sobe. Quando o
`GlobalExceptionHandler` roda, o scope não existe mais — por isso ele **reabre** o scope lendo o id de
`HttpContext.Items`. No Spring isso não acontece: o `@RestControllerAdvice` roda **dentro** do `DispatcherServlet`,
que por sua vez roda **dentro** do filter — quando o advice trata a exceção, o `finally { MDC.remove(...) }` do filter
ainda não executou. Diferença sutil e real entre as stacks: no ASP.NET Core o tratamento global fica **por fora** de
tudo; no Spring MVC, **por dentro** dos filters.

### Pegadinha 4 — 401 ou 400? A ordem dos filtros decide (e aqui as stacks DIFEREM)

Mesma requisição nos dois repos — POST **sem `X-Api-Key`** e com **corpo inválido**:

| Stack | Resposta | Por quê |
|---|---|---|
| Spring Boot 4 | **401** | O `HandlerInterceptor.preHandle` roda **antes** de o `DispatcherServlet` ler o corpo e rodar o `@Valid`. |
| ASP.NET Core 10 | **400** | O model binding acontece antes dos action filters, e o `[ApiController]` injeta o `ModelStateInvalidFilter` com `Order = -2000`. O `ApiKeyFilter` tem `Order` padrão (0), então roda **depois** — e nem chega a rodar. |

A diferença foi mantida **de propósito** (há um teste para cada lado documentando o comportamento). Se você quiser o
mesmo comportamento do Spring no .NET, há três caminhos:

```csharp
// 1) Rodar o filtro antes do ModelStateInvalidFilter (e do UnsupportedContentTypeFilter, -3000)
options.Filters.AddService<ApiKeyFilter>(order: -5000);

// 2) Transformá-lo em IAsyncAuthorizationFilter: roda antes até do model binding
// 3) O jeito "de produção": AddAuthentication() com um AuthenticationHandler + [Authorize]
```

Moral: no ASP.NET Core, **"quem roda primeiro" entre filtros é decidido por `Order`**, e o framework já registra
filtros próprios com ordens negativas. No Spring, a fronteira é estrutural: interceptor → binding/validação → handler.

### Pegadinha 5 — `IExceptionHandler` é singleton (e, no .NET 10, o log é seu)

`AddExceptionHandler<T>()` registra o handler como **singleton**: nada de injetar `DbContext`/serviços scoped no
construtor. E a partir do .NET 10, quando o handler retorna `true`, o middleware **não** emite mais o log padrão da
exceção — se você não logar, ninguém loga.

### Curiosidades que valem post

- **`UseRouting()` implícito**: se você não chamar, o `WebApplication` adiciona o roteamento **no início** do pipeline.
  Chamar explicitamente é o que permite colocar middlewares **antes** dele.
- **`UseExceptionHandler()` sem parâmetros** só funciona porque `AddProblemDetails()` registrou o
  `IProblemDetailsService`; sem ele, a aplicação falha na inicialização.
- **`DeveloperExceptionPage` automático**: em `Development`, o `WebApplication` adiciona a página de erro de
  desenvolvedor por fora de tudo. Como o nosso `UseExceptionHandler()` está por dentro, ele trata antes.
- **Middleware convencional é singleton**: o construtor roda uma vez; dependências scoped vão como parâmetros extras do
  `InvokeAsync`. A alternativa é `IMiddleware` (ativado por request via DI).
- **`CreatedAtAction` e o sufixo `Async`**: o MVC remove `Async` do nome da action por padrão; `nameof(GetByIdAsync)`
  quebraria o link do `Location`.
- **`errors` com nome JSON**: por padrão o MVC usa o nome C# (`Name`) nas chaves de `errors`.
  `SystemTextJsonValidationMetadataProvider` faz usar o nome JSON (`name`), igual ao Spring.
- **`[GeneratedRegex]`**: a validação do correlation id usa uma regex gerada em **tempo de compilação** (source
  generator) — sem parse em runtime e compatível com Native AOT.
- **`traceId` de brinde**: o ProblemDetails do ASP.NET Core já inclui `traceId` (W3C trace context). O Spring não.
- **Datas**: o BSON date guarda milissegundos, o `DateTime` do .NET guarda ticks (100 ns). O service trunca para ms
  para que a resposta do POST seja idêntica a um GET posterior.
- **.NET 10 e a classe `Program`**: o .NET 10 já gera `public partial class Program` automaticamente; a declaração
  explícita no fim do `Program.cs` foi mantida por clareza (e compatibilidade com versões anteriores).

## 6. Lado a lado com o Spring Boot

| Conceito | ASP.NET Core 10 (este repo) | Spring Boot 4 (repo Java) |
|---|---|---|
| Interceptação de **toda** requisição | Middleware (`InvokeAsync(HttpContext)`) | `Filter` / `OncePerRequestFilter` (Servlet) |
| Ordem dessa camada | Ordem do `app.Use...` no `Program.cs` | `@Order` / `Ordered.HIGHEST_PRECEDENCE` |
| Contexto de log por request | `ILogger.BeginScope` + `IncludeScopes` | `MDC.put` + `%X{correlationId}` |
| Estado por request | `HttpContext.Items` | `request.setAttribute` |
| Header depois do controller | `Response.OnStarting` | `ContentCachingResponseWrapper` + `copyBodyToResponse()` |
| Ponto de entrada do framework web | `UseRouting` + endpoint MVC | `DispatcherServlet` |
| Interceptação por **handler** | Filtro MVC (`IAsyncActionFilter`) | `HandlerInterceptor.preHandle` |
| Registro dessa camada | `MvcOptions.Filters` / atributo | `WebMvcConfigurer.addInterceptors` |
| Tratamento global de exceções | `IExceptionHandler` + `UseExceptionHandler()` | `@RestControllerAdvice` + `@ExceptionHandler` |
| ProblemDetails (RFC 9457) | `AddProblemDetails()` / `ProblemDetails` | `ProblemDetail` / `spring.mvc.problemdetails.enabled` |
| Validação | DataAnnotations + `[ApiController]` | Bean Validation (`@Valid`, `@NotBlank`...) |
| OpenAPI / Swagger | `Microsoft.AspNetCore.OpenApi` (nativo) + Swagger UI do Swashbuckle | `springdoc-openapi` (comunidade) |
| Testes de integração HTTP | `WebApplicationFactory<Program>` | `MockMvc` |
| Substituir bean nos testes | `ConfigureTestServices` | `@MockitoBean` |
| Mongo | `MongoDB.Driver` (oficial) | Spring Data MongoDB (`MongoRepository`) |
| Configuração | `appsettings.json` + env `Secao__Chave` | `application.properties` + env |

## 7. Testes

Pré-requisito: .NET 10 SDK.

```bash
dotnet test
```

Os testes ficam em [`tests/Lkd.Middlewares.Tests`](tests/Lkd.Middlewares.Tests) e sobem a API **inteira** em memória
com `WebApplicationFactory<Program>` (o `Program.cs` real, mesmo pipeline), trocando apenas o `IProductRepository` por
um fake em memória — **nenhum Mongo é necessário**. Cobrem:

- correlation id gerado (UUID) e propagado;
- header `X-Elapsed-Ms`;
- ordem exata do `/api/pipeline/trace`;
- correlation id inseguro (fora de `^[A-Za-z0-9._-]{1,64}$`) substituído por um UUID novo;
- 401 sem/errada API key (`detail` diferente para "ausente" e "inválida");
- **400 (e não 401)** para POST sem chave e com corpo inválido — a diferença intencional em relação ao Spring;
- 400 com `errors` em camelCase e as mesmas mensagens do repo Java;
- 404/500 como ProblemDetails, com `correlationId`, sem stack trace e com os headers preservados no 500;
- CRUD completo (201 + `Location`, 200, 204);
- Swagger/OpenAPI: rotas abertas sem chave, `security` só nas operações com `[RequireApiKey]` e exemplos no request.

> O build da imagem Docker **não** roda os testes (para não depender de nada além do SDK).

## 8. Performance (k6)

O script [`perf/load.js`](perf/load.js) é **idêntico** nos repos Java e .NET (só muda `BASE_URL`):

1. **setup**: espera o `/health`, cria 50 produtos (com API key) e descobre a stack pelo `/api/pipeline/trace`;
2. **cenário** `constant-vus`: 50 VUs por 30 s fazendo `GET /api/products/{id}` aleatório + `GET /api/pipeline/trace`;
3. **thresholds**: `p(95) < 250 ms` por endpoint e menos de 1% de erros;
4. **handleSummary**: imprime o resumo e grava `<RESULTS_DIR>/summary-<STACK>.json` (aqui:
   `perf/results/summary-aspnetcore-10.json`).

Variáveis (passadas pelo `docker-compose.yml`): `BASE_URL`, `API_KEY`, `STACK`, `RESULTS_DIR`. O `textSummary` vem do
jslib do k6, então o container do k6 precisa de acesso à internet.

```bash
# com a API já de pé (docker compose up --build), em outro terminal:
docker compose --profile perf run --rm k6
```

Como ler (`summaryTrendStats`: `avg`, `p(50)`, `p(95)`, `p(99)`):

- **p(50)** é a experiência típica; **p(95)/p(99)** mostram a cauda — é onde GC, pool de threads e I/O aparecem.
- Compare `endpoint:trace` (só pipeline, sem banco) com `endpoint:get-product` (pipeline + Mongo): a diferença é o
  custo do acesso a dados; o `trace` isolado é o **custo do pipeline**.
- `http_reqs` (req/s) só é comparável entre execuções na **mesma máquina**, com os **mesmos limites**
  (`cpus: "2"`, `mem_limit: 1g` no compose dos dois repos).

> **Importante:** o objetivo é medir o **custo do pipeline**, não fazer benchmark definitivo de stack. Rode **duas vezes**: a
> primeira inclui warmup (JIT, tiered compilation, pool de conexões do Mongo); a segunda mostra o regime estável.
> Logar uma linha por request no console também custa — e é custo igual nas duas stacks.

### Resultados

Medido em 10/12/2026 num Apple M5 (10 núcleos, 16 GB), macOS 27.2.1, Docker 29.9.3 (VM com ~8 GB), ASP.NET Core 10.0.16, MongoDB 8.3.17, k6 2.4.0, notebook na tomada.

**Rodada fria e rodada quente** (uma medição de cada, no mesmo container, banco zerado antes da fria; latências em ms; `req/s` é por endpoint):

| Cenário | Endpoint | avg | p50 | p95 | p99 | req/s |
|---|---|---|---|---|---|---|
| Frio | `GET /api/products/{id}` | 1,41 | 1,00 | 2,73 | 6,85 | 20.627 |
| Frio | `GET /api/pipeline/trace` | 0,94 | 0,69 | 1,85 | 3,49 | 20.627 |
| Quente | `GET /api/products/{id}` | 1,28 | 1,06 | 2,25 | 5,28 | 22.497 |
| Quente | `GET /api/pipeline/trace` | 0,88 | 0,73 | 1,70 | 3,02 | 22.497 |

**Número usado no [artigo da série](https://github.com/LeaoSomogyi/lkd-java-vs-net-posts/tree/main/posts/01-middlewares)** (carga inteira, os 2 endpoints juntos): mediana das rodadas 2 a 5 (a 1ª é warmup), medida em 02/12/2026 com ASP.NET Core 10.0.15.

| req/s | p50 | p95 | p99 |
|---|---|---|---|
| 45.743 | 0,89 ms | 1,97 ms | 3,74 ms |

> Nesta medição, a carga inteira fez 41.256 req/s na rodada fria e 44.995 req/s na quente. O número do artigo fica mais perto da rodada **quente**.

## 9. Estrutura de pastas

```text
lkd-middlewares-1-net/
├── Lkd.Middlewares.sln
├── Directory.Build.props          # TFM, nullable, implicit usings, metadados (comum a todos os projetos)
├── Directory.Packages.props       # Central Package Management: versões NuGet num lugar só
├── Dockerfile                     # multi-stage: sdk:10.0 -> aspnet:10.0 (restore em camada própria)
├── docker-compose.yml             # mongo + app (+ k6 no profile "perf")
├── perf/
│   ├── load.js                    # k6 (idêntico ao do repo Java)
│   └── results/                   # summary-<stack>.json (gerado)
├── src/
│   └── Lkd.Middlewares.Api/
│       ├── Program.cs             # DI + ordem do pipeline
│       ├── appsettings.json
│       ├── Configuration/         # AppOptions, MongoOptions, AddMongo(), AddLkdOpenApi()
│       ├── Controllers/           # Products, Pipeline (trace/boom), Health
│       ├── Domain/                # Product, ProductNotFoundException
│       ├── Dtos/                  # ProductRequest/Response, mapeamentos, trace, health
│       ├── Pipeline/              # middlewares, filtro, exception handler, ProblemDetails
│       ├── Repositories/          # IProductRepository + MongoProductRepository
│       └── Services/              # IProductService + ProductService
└── tests/
    └── Lkd.Middlewares.Tests/
        ├── Infrastructure/        # ApiFactory (WebApplicationFactory), repo em memória, DTOs
        ├── OpenApiTests.cs
        ├── PipelineTests.cs
        └── ProductsTests.cs
```

## 10. Licença

Distribuído sob a licença [MIT](LICENSE). © 2026 Leão Somogyi.
