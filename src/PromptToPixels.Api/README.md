# PromptToPixels.Api

The HTTP API for generation jobs. It takes a job request, checks it with the Domain's request
rules, stores the job through the job repository of
[PromptToPixels.Data](../PromptToPixels.Data/README.md), and returns the job by id. Every request
needs a JSON Web Token that the API validates. Its tests are in
[PromptToPixels.Api.Tests](../../tests/PromptToPixels.Api.Tests/README.md).

## Status

- A request with no valid token gets 401, on every path. `POST /jobs` needs the scope `jobs.write`,
  and the two GET routes need `jobs.read`. A valid token without the scope gets 403.
- `POST /jobs` validates the request, picks a seed and the default workflow name when they are
  missing, creates and stores the job, and answers 202 with the job body and a link to it.
- `GET /jobs/{id}` answers 200 with the job body, or 404.
- `GET /jobs/{id}/artifacts` is a stub: it answers 200 with an empty list, or 404.
- Error bodies are problem details when the client accepts JSON, and no error body seen in the
  tests echoes the client's text.
- A request body over 65,536 bytes is refused on Kestrel with 413.

## What is in here

| Folder | Responsibility | Key types |
|---|---|---|
| (project root) | Start-up, the request body limit, and the connection string | [Program.cs](Program.cs), [ApiLimits](ApiLimits.cs), [DatabaseSettings](DatabaseSettings.cs) |
| `Jobs/` | The routes and handlers, the request and response types, the mapping to the job body, and its fixed texts | [JobEndpoints](Jobs/JobEndpoints.cs), [CreateJobRequest](Jobs/CreateJobRequest.cs), [JobResponse](Jobs/JobResponse.cs), [StageResponse](Jobs/StageResponse.cs), [FailureResponse](Jobs/FailureResponse.cs), [ArtifactsResponse](Jobs/ArtifactsResponse.cs), [JobResponseMapper](Jobs/JobResponseMapper.cs), [JobWireText](Jobs/JobWireText.cs), [FailureMessages](Jobs/FailureMessages.cs) |
| `Requests/` | The keys and sentences of the 400 for a refused request | [RequestValidationErrors](Requests/RequestValidationErrors.cs) |
| `Security/` | The two authentication settings, the bearer scheme, the policies, and the scope check | [AuthenticationSettings](Security/AuthenticationSettings.cs), [SecurityRegistration](Security/SecurityRegistration.cs), [ApiScopes](Security/ApiScopes.cs), [ScopeSet](Security/ScopeSet.cs), [ScopeRequirement](Security/ScopeRequirement.cs), [ScopeAuthorizationHandler](Security/ScopeAuthorizationHandler.cs) |
| `Seeds/` | The seed of a request that names none | [ISeedSource](Seeds/ISeedSource.cs), [RandomSeedSource](Seeds/RandomSeedSource.cs) |
| `Properties/` | The launch profile for a run by hand | [launchSettings.json](Properties/launchSettings.json) |

`appsettings.json` holds log levels only.

## How it works

### The routes

| Route | Scope | Success | Errors |
|---|---|---|---|
| `POST /jobs` | `jobs.write` | 202, the job body, and a `Location` header that points to `GET /jobs/{id}` | 401 with no valid token, 403 without the scope, 400 for a refused request, 400 for a body that cannot be read, 415 for another content type or none, 413 for a body over the limit, 500 |
| `GET /jobs/{id}` | `jobs.read` | 200 and the job body | 401 with no valid token, 403 without the scope, 400 for an id that is not a GUID, 404 for an id that no job has, 500 |
| `GET /jobs/{id}/artifacts` | `jobs.read` | 200 and `{"artifacts":[]}` | The same as `GET /jobs/{id}` |

The 401 and the 403 come before the handler runs. So nothing is stored, and a caller without
`jobs.read` gets the same 403 for an id that exists, for one that does not, and for a text that is
no id. Every other path and method asks for a valid token and for no scope.

The 403 of a route is shown for requests that reach that route. Observed on 2027-01-01 with
`Microsoft.AspNetCore.App` 10.0.16: with a valid token and without the scope, a `POST /jobs` with
the content type `text/plain` answered 415, and `GET /jobs` answered 405. Nothing was stored.

With a valid token, a known path with a method it does not take answered 405 with an `Allow` header
that lists the method it takes, in this repository's tests. `{id}` has no route constraint: a
constraint that fails gives 404, while an id that is not a GUID is a bad request, so the `Guid`
parameter's own parsing answers it with 400.

The request body has three members: `prompt`, required; `seed`, optional; and `workflowName`,
optional, which defaults to `text-to-image`. The JSON reader refuses a member the request does not
have and a member given twice. In the tests it also took member names in another case and a seed
written as a string of digits.

### The job body

`POST /jobs` and `GET /jobs/{id}` return the same body:

- `id`, `status` (`queued`, `running`, `succeeded`, `failed`, or `cancelled`), `prompt` (the
  original prompt, exactly as sent), `seed`, `workflowName`, `createdAt`, and `completedAt` (null
  while the job has not ended).
- `stages`: always three, in the order `refine`, `generate`, `caption`. Each has `type`, `status`
  (`pending`, `running`, `succeeded`, `failed`, or `skipped`), `attemptCount`, `startedAt`,
  `completedAt`, and `durationMs`.
- `failure`: null unless the status is `failed`. Then it has `stage`, `kind` (`out_of_scope` or
  `error`), `reason` (`content_rating`, `real_person`, or null), and `message`, one of three fixed
  sentences. The first failed stage in body order decides it, and a failed job with no failed
  stage has a null `stage` and kind `error`. A stage's stored error text never enters the body.

Every fixed value is a string written out in `JobWireText`, never an enum name. The texts equal the
stored texts of Data, and a test compares the two.

**The seed** is a JSON number from 0 to 9223372036854775807. JavaScript does not hold integers
above 9007199254740991 exactly, so a JavaScript client reads a larger seed inexactly.

**`durationMs`** is the whole milliseconds from `startedAt` to `completedAt`, cut and not rounded,
and null when either is null or the end is before the start. A stage keeps the start of its latest
attempt, which gives two limits. A stage that failed once and was then skipped shows a span that
includes the wait before the skip. A stage that was retried shows its last attempt only.

**The id.** The API promises only the id form it returns, the one in the body and in the
`Location` header.

**Times** are written as a date, `T`, a time, and an offset such as `+00:00`. Trailing zeros of the
fraction are dropped, and a fraction of zero is left out. Every time the API returns is at offset
zero, in whole microseconds.

### Errors

A request that is read but breaks a request rule gets a 400 with an `errors` member: one key for
each failing field, with that field's sentences in rule order. All broken rules come back at once.

| Key | Sentences |
|---|---|
| `prompt` | "A prompt is required." "The prompt is longer than 2,000 characters." "The prompt holds a character that cannot be stored." "The prompt holds a rating tag that is outside the content scope." |
| `seed` | "The seed must be between 0 and 9223372036854775807." |
| `workflowName` | "The workflow name is not one of the supported names." |

Every other error body is a problem details body that the framework writes, with the status code
as its `status` member: the exception handler writes the 500, and the status code pages write the
rest. `RouteHandlerOptions.ThrowOnBadRequest` is false in every environment, so a failed binding
answers the same way in Development and in Production. When the client's `Accept` header excluded
JSON, the tests saw two answers: the 500 came with the status and no body, and the 400 of a body
that could not be read came with a `text/plain` body. The 401 of a request with no token came with
a `text/plain` body too, observed on 2027-01-01 with `Microsoft.AspNetCore.App` 10.0.16.

The `WWW-Authenticate` header of a 401 comes from the framework. With no token it is the bare word
`Bearer`, and for a refused token it starts with `Bearer error="invalid_token"`. For a refused token
its description can repeat values from that token and hold times. The bodies in the tests repeat
neither the wrong audience nor the wrong issuer of a refused token, and no test looks for times in a
body.

The 403 has no `WWW-Authenticate` header, so a client is not told which scope is missing.

### The token and the scopes

`AuthenticationSettings.Read` reads two settings once, at start, from the same sources as the
connection string. A missing, empty, or blank value stops the host with a fixed message that names
the setting.

| Key | Environment variable | What it is |
|---|---|---|
| `Authentication:Authority` | `Authentication__Authority` | The address of the identity provider |
| `Authentication:Audience` | `Authentication__Audience` | The audience that a token has to name |

No identity provider is part of the repository yet, and no file holds a value for the two settings.
A run by hand starts only with both set, and until a provider is added nothing in the repository
issues a token that the API accepts.

`SecurityRegistration.AddApiSecurity` makes JWT bearer the default scheme. The handler takes the
issuer name and the signing keys from the provider's metadata document. It checks the issuer, the
audience, the lifetime, and the signature with the framework's defaults. The metadata document may
come over plain HTTP in Development only.

The lifetime of a token is checked on the token library's clock, not on the API's `TimeProvider`.

After the token, the policy of the route is checked. A policy is named after its scope and holds one
`ScopeRequirement`. `ScopeAuthorizationHandler` passes the values of the claims named `scope` to
`ScopeSet.Contains`, which splits each value at the space and looks for an entry that equals the
scope, letter case included. It works the same for one claim and for several. A token with two
scopes in its `scope` claim arrived as one claim with the whole text, observed on 2027-01-01 with
`Microsoft.AspNetCore.App` 10.0.16.

No job has an owner yet, so a valid token with `jobs.read` reads every job.

### The server

The largest request body is 65,536 bytes (`ApiLimits.MaxRequestBodyBytes`), set on Kestrel for
all requests, far below the server's default of 30,000,000 bytes. In this repository's run, a body
of 65,537 bytes, with a `Content-Length` header or sent in chunks, answered 413. The 413 with a
`Content-Length` header had the content type `application/problem+json` and a problem details body
with the status member 413, like the API's other error bodies. So in this run the 413 was not an
error without a problem details body. The in-memory test server
does not show the limit: a 100,000-character prompt there got the 400 of the prompt rule. Every
other request limit is Kestrel's default: 32,768 bytes for all headers together, 100 header fields,
a request line of 8,192 bytes, 30 seconds to receive the headers, and a minimum body rate of 240
bytes a second after 5 seconds of grace.

### The connection string

`DatabaseSettings.ReadConnectionString` reads `ConnectionStrings:PromptToPixels` once, at start.
With `WebApplication.CreateBuilder`, command-line arguments rank above environment variables, which
rank above the user secrets (loaded in Development), which rank above the appsettings files. So the
environment variable `ConnectionStrings__PromptToPixels` wins when it is set, and otherwise a run in
Development takes the user secret. The project carries the same `UserSecretsId` as
[PromptToPixels.Data.TestSupport](../../tests/PromptToPixels.Data.TestSupport/README.md), so the
secret is set once, as the
[Data.Tests README](../../tests/PromptToPixels.Data.Tests/README.md#once-start-postgres-and-store-the-connection-string)
describes. A missing, empty, or blank value stops the host with this message, which holds no value:

> The connection string ConnectionStrings:PromptToPixels is not set. Set it as a user secret or as the environment variable ConnectionStrings__PromptToPixels.

## Design decisions

| Decision | Reason | Tradeoff |
|---|---|---|
| The connection string is read once, at start | A host without it fails at once with a message that names the fix, not at the first request. | A changed value needs a restart. |
| `ThrowOnBadRequest` is false in every environment | Its default is true in Development and false elsewhere. One setting makes both environments answer a failed binding the same way. | A developer sees no exception for a failed binding in Development, only the 400. |
| The body limit is 65,536 bytes | The server's default is 30,000,000 bytes, and a job request needs a small part of 64 KiB. | A larger request would need a new limit. |
| The JSON reader refuses unknown and repeated members | A request is read whole or refused, never with a part of it ignored. | A client that sends an extra member gets a 400. |
| No route constraint on the id | A constraint that fails gives 404, while a malformed id is a bad request. | The handler takes any text and leaves the parsing to the `Guid` parameter. |
| Handlers are static, named methods with no `try` | An exception from the repository leaves the handler, and the exception handler writes one 500 for all of them. | A handler cannot turn a known failure into another status. |
| All broken request rules come back in one 400 | A client can fix every problem of a request at once. | The 400's `errors` member can hold several keys and sentences. |
| Wire texts are written out, not taken from Data or from enum names | The wire and the database are separate contracts, and renaming a member changes nothing a client reads. | The texts exist twice, and a test keeps them equal. |
| A failure carries a fixed sentence, never the stored error text | Stored error text can come from a model or a tool, and must not reach a client. | The client learns the kind and the reason, not the details. |
| The 202 links to the job by route name | The `Location` header follows the route, not a written path. | The route name is a constant that both sides use. |
| The artifacts route answers an empty list now | A client can code against the route before artifacts exist. | The list is always empty until a later phase decides the shape of an artifact. |
| The authority and the audience are required settings with no default | They decide whose tokens count, so a host without one stops at start and names it. | A run by hand needs two more values. |
| The bearer options get four values, and every other option keeps its default | The checks of the token are the framework's own, and there is no switch here that could turn one off by mistake. | The issuer and the keys come only from the metadata document, so a provider without one does not fit. |
| Plain HTTP for the metadata document in Development only, by the environment of the running host | A provider on the developer's own machine can run without a certificate, and Production keeps the default. | The two environments differ in one security option, and a test pins both values. |
| A fallback policy asks for a valid token wherever no route names a policy | A route that is added without a policy is closed and not open. | With no token an unknown path answers 401 and not 404. |
| The scope check is a pure function that compares whole entries | Every near miss, such as `jobs.readx` or another letter case, is a test without a request. | A scope has to be granted in exactly the written form. |
| No code here writes the 401, the 403, or their headers | The bearer handler and the status code pages write them, like the API's other error bodies. | The 403 does not name the missing scope, and the description in the header of a 401 is the framework's wording. |
| Two package references, and a Data.Tests test that names both | The first brings the bearer handler. The second only raises a version (see Dependencies). The test keeps the design package out. | Another package for the API needs that test changed too. |

## Dependencies

- Side of the reference rule: host, as its row in
  [ReferenceTable](../../tests/PromptToPixels.Solution.Tests/References/ReferenceTable.cs) gives it.
  Only `Program.cs` names the Data namespace in code.
- Project references: `PromptToPixels.Data`, for `AddJobStore` and the job repository, and
  `PromptToPixels.Domain`, for the job, the repository port, and the request rules.
- `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.15, the handler that validates a token.
- `Microsoft.Bcl.Cryptography` 10.0.16. No code here uses it. Without this reference it was restored
  as a transitive package at 10.0.2, and NuGet warned of a known high severity vulnerability in that
  version (NU1903, [GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)).
- The Web SDK, `Microsoft.NET.Sdk.Web`.
- `<UserSecretsId>prompttopixels-dev</UserSecretsId>`. The id is not a secret.
- Targets `net10.0` with nullable reference types and implicit usings on. The SDK is pinned in
  [global.json](../../global.json).

## Build and test

From the repository root:

```shell
dotnet build
dotnet test --filter-not-trait "Category=Benchmark"
```

The tests start the API inside the test process, in memory and on Kestrel, and never need it
running. The user starts it by hand with `dotnet run --project src/PromptToPixels.Api`, which needs
the connection string and both authentication settings. Toolchain rules are in
[CLAUDE.md](../../CLAUDE.md).

## Not built yet

Nothing in this list exists today.

- An identity provider that issues the tokens.
- An owner for a job, and a check that a caller reads only their own jobs.
- HTTPS redirection, OpenAPI, a health route, and CORS.
- The artifacts of a job. The artifacts route is a stub, and the shape of an artifact comes in a
  later phase.
