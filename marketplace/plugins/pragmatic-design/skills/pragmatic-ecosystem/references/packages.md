# Consumer Package Setup

Use these package groups when building an app without Pragmatic source access.

## Minimal Foundation

```xml
<PackageReference Include="Pragmatic.Result" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Ensure" Version="1.0.0-alpha.7" />
```

## Source Generator Analyzer

Use for packages that rely on generated code:

```xml
<PackageReference Include="Pragmatic.SourceGenerator" Version="1.0.0-alpha.7">
  <IncludeAssets>analyzers; build; buildtransitive</IncludeAssets>
  <PrivateAssets>all</PrivateAssets>
</PackageReference>
```

Some packages may bring a dedicated or transitive generator. If generated members are missing, add the analyzer explicitly and rebuild.

## CRUD Web API Stack

Split into a **boundary library** and a **web host** (different package sets). Full validated recipe:
`cookbook/crud-web-api.md`.

**Boundary library** (entities, mutations, queries, actions):

```xml
<PackageReference Include="Pragmatic.Abstractions" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Result" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Ensure" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Validation" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Mapping" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Actions" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Endpoints" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Endpoints.AspNetCore" Version="1.0.0-alpha.7" />  <!-- required for [Endpoint] -->
<PackageReference Include="Pragmatic.Persistence" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Persistence.EFCore" Version="1.0.0-alpha.7" />     <!-- required for entity infra -->
<PackageReference Include="Pragmatic.SourceGenerator" Version="1.0.0-alpha.7">
  <IncludeAssets>analyzers; build; buildtransitive</IncludeAssets>
  <PrivateAssets>all</PrivateAssets>
</PackageReference>
```

**Web host** (SDK `Microsoft.NET.Sdk.Web`):

```xml
<PackageReference Include="Pragmatic.Composition.Host" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Endpoints.AspNetCore" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Result.AspNetCore" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Persistence.EFCore" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Migrations" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Internationalization.AspNetCore" Version="1.0.0-alpha.7" />  <!-- UseI18N -->
<!-- who calls: users → Identity.AspNetCore; deliberately none → [AnonymousHost] instead (else PRAG1695) -->
<PackageReference Include="Pragmatic.Identity.AspNetCore" Version="1.0.0-alpha.7" />
<PackageReference Include="Pragmatic.Endpoints.OpenApi" Version="1.0.0-alpha.7" />  <!-- /openapi/v1.json -->
<PackageReference Include="Pragmatic.SourceGenerator" Version="1.0.0-alpha.7">
  <IncludeAssets>analyzers; build; buildtransitive</IncludeAssets>
  <PrivateAssets>all</PrivateAssets>
</PackageReference>
<!-- EF provider, matching Pragmatic's EF Core major (EF Core 10, on net10.0 and net11.0) -->
<PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.*" />
```

Nothing else is required: caching, resilience, jobs and messaging are wired when a module declares
them, not because their package is on the host.

Add only when needed:

| Need | Package |
|---|---|
| DTO mapping / projection | `Pragmatic.Mapping` |
| Partial update DTOs | `Pragmatic.Patch` |
| Roles and permissions beyond "authenticated" | `Pragmatic.Authorization` is already there through `Pragmatic.Actions`; a real scheme (`Pragmatic.Identity.Local.Jwt`, `Pragmatic.Identity.Oidc`) replaces the development identity |
| Multi-tenancy (host) | `Pragmatic.MultiTenancy.AspNetCore` |
| Async bus / outbox / saga | `Pragmatic.Messaging` |
| Background work | `Pragmatic.Jobs` |
| Cache keys / invalidation | `Pragmatic.Caching` |
| Clock / dates / cron | `Pragmatic.Temporal` |
| i18n / money / currencies | `Pragmatic.Internationalization` |

## Consumer Project Defaults

```xml
<PropertyGroup>
  <TargetFramework>net11.0</TargetFramework> <!-- or net10.0: references/dotnet-version.md -->
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
</PropertyGroup>
```

With `ImplicitUsings` on, every Pragmatic package the project references **directly** adds the namespaces you write against with it (`Pragmatic.Actions` → `.Abstractions`, `.Attributes`, `.Mutation`; `Pragmatic.Endpoints` → its attributes and base types; `Pragmatic.Abstractions` → `Pragmatic.Result`, `Pragmatic.Authorization`, `Pragmatic.Persistence.Entity`, …). Do not write `using` lines for those. A namespace from a package referenced only transitively still needs its `using`, or a direct reference. `<PragmaticImplicitUsings>false</PragmaticImplicitUsings>` switches them all off. `Pragmatic.Composition.Attributes` (`[Service]`, `[Module]`, `[Include]`, `Lifetime`) is imported like the others (the lifetime enum is `Lifetime`, not `ServiceLifetime`, so it does not collide with the one the Web SDK imports). A module's own flat namespaces (`{Module}.Entities`, `.Dtos`, `.Enums`) go in a `GlobalUsings.cs` of the module.

## Licences and what each package brings

Before a compliance review, read each package's licence and what a reference to it restores. Each package
carries its licence file at its root. **MIT** packages (the foundation, the capabilities and the tooling)
are free for everyone, commercial use included. **PolyForm Small Business 1.0.0** packages (the framework
runtime, the blocks, documents and media) are free for a small business; above the licence's threshold a
per-project commercial licence is required. The threshold is in
https://github.com/pragmatic-design/Pragmatic.Design/blob/main/docs/LICENSING.md.

A row names the package's **direct** dependencies; each Pragmatic package among them has its own row, so
follow those for the rest of what it brings. A version applies to every target unless the row names one per
target. The table is generated from the packed packages, never edited by hand: the copy of the skills published
from a release tag lists that release.

<!-- package-licences:begin (generated by scripts/package-licences.mjs; do not edit) -->
| Package | Licence | Pragmatic packages it brings | Other packages it brings |
|---|---|---|---|
| Pragmatic.Abstractions | MIT | — | Microsoft.Extensions.Configuration.Abstractions 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Abstractions.CodeFixers | MIT | — | — |
| Pragmatic.Actions | PolyForm Small Business 1.0.0 | Pragmatic.Authorization, Pragmatic.Caching, Pragmatic.Ensure, Pragmatic.Events, Pragmatic.Persistence, Pragmatic.Result, Pragmatic.Validation | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Http 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Actions.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Actions | Microsoft.EntityFrameworkCore 10.0.10 |
| Pragmatic.Agent.Client | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Agent.Protocol, Pragmatic.Configuration | Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Agent.Discovery | PolyForm Small Business 1.0.0 | Pragmatic.Agent.Client, Pragmatic.Discovery | — |
| Pragmatic.Agent.Protocol | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Attachments | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Storage | — |
| Pragmatic.Audit | PolyForm Small Business 1.0.0 | Pragmatic.Redaction | — |
| Pragmatic.Audit.AdoNet | PolyForm Small Business 1.0.0 | Pragmatic.Audit | — |
| Pragmatic.Audit.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Audit | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Audit.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Audit, Pragmatic.Persistence | — |
| Pragmatic.Audit.Management | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Audit | — |
| Pragmatic.Authorization | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions | Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Authorization.Management | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Authorization, Pragmatic.Events, Pragmatic.Persistence | — |
| Pragmatic.Authorization.Management.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Authorization.Management | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Authorization.Management.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Authorization.Management | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Caching | MIT | Pragmatic.Abstractions, Pragmatic.Ensure, Pragmatic.Result | Microsoft.Extensions.Caching.Hybrid 10.8.0 |
| Pragmatic.Caching.Redis | MIT | Pragmatic.Caching | Microsoft.Extensions.Hosting.Abstractions 10.0.10, StackExchange.Redis 3.0.11 |
| Pragmatic.Client | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Result | — |
| Pragmatic.Client.Cli | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Comments | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Result | — |
| Pragmatic.Composition | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Composition.Host | — |
| Pragmatic.Composition.Host | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Actions, Pragmatic.Redaction | OpenTelemetry.Exporter.Console 1.15.3, OpenTelemetry.Exporter.OpenTelemetryProtocol 1.15.3, OpenTelemetry.Extensions.Hosting 1.15.3, OpenTelemetry.Instrumentation.AspNetCore 1.15.2, OpenTelemetry.Instrumentation.Http 1.15.1 |
| Pragmatic.Composition.Scanning | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions | Microsoft.Extensions.DependencyModel 10.0.10 |
| Pragmatic.Configuration | MIT | Pragmatic.Abstractions | Microsoft.Extensions.Configuration.Binder 10.0.10, Microsoft.Extensions.Configuration.EnvironmentVariables 10.0.10, Microsoft.Extensions.Configuration.Json 10.0.10, Microsoft.Extensions.Configuration.UserSecrets 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10, Microsoft.Extensions.Options.DataAnnotations 10.0.10 |
| Pragmatic.Configuration.Aws | MIT | Pragmatic.Configuration | AWSSDK.SecretsManager 4.0.100.4, AWSSDK.SimpleSystemsManagement 4.0.102, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Configuration.Azure | MIT | Pragmatic.Configuration | Azure.Data.AppConfiguration 1.6.0, Azure.Identity 1.21.0, Azure.Security.KeyVault.Secrets 4.7.0, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Configuration.Consul | MIT | Pragmatic.Configuration | Consul 1.8.0, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Configuration.Database | MIT | Pragmatic.Audit.AdoNet, Pragmatic.Configuration, Pragmatic.Cryptography | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Configuration.Database.Postgres | MIT | Pragmatic.Configuration.Database | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Npgsql 10.0.0 |
| Pragmatic.Configuration.Gcp | MIT | Pragmatic.Configuration | Google.Cloud.SecretManager.V1 2.8.0, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Configuration.Kubernetes | MIT | Pragmatic.Configuration | KubernetesClient 21.0.41, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, YamlDotNet 18.1.2 |
| Pragmatic.Configuration.Management | MIT | Pragmatic.Actions, Pragmatic.Audit, Pragmatic.Configuration | — |
| Pragmatic.Configuration.Redis | MIT | Pragmatic.Configuration | StackExchange.Redis 3.0.11 |
| Pragmatic.Configuration.Vault | MIT | Pragmatic.Configuration | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, VaultSharp 1.17.5.1 |
| Pragmatic.Cryptography | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Cryptography.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Cryptography | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Cryptography.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Cryptography | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Discovery | MIT | Pragmatic.Composition | — |
| Pragmatic.Documents.Csv | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Spreadsheet | — |
| Pragmatic.Documents.Docx | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Model | — |
| Pragmatic.Documents.Email | PolyForm Small Business 1.0.0 | Pragmatic.Email.Model | — |
| Pragmatic.Documents.Markup | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Email, Pragmatic.Documents.Templates, Pragmatic.Documents.Templating.I18N, Pragmatic.Email.Templates | — |
| Pragmatic.Documents.Model | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Documents.Ooxml | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Documents.Pdf | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Model, Pragmatic.Imaging.Codecs, Pragmatic.Pdf | — |
| Pragmatic.Documents.Spreadsheet | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Documents.Templates | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Model, Pragmatic.Documents.Templating | — |
| Pragmatic.Documents.Templating | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Documents.Templating.I18N | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Templating, Pragmatic.Internationalization | — |
| Pragmatic.Documents.Templating.Spreadsheet | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Csv, Pragmatic.Documents.Spreadsheet, Pragmatic.Documents.Templating, Pragmatic.Documents.Xlsx | — |
| Pragmatic.Documents.Xlsx | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Ooxml, Pragmatic.Documents.Spreadsheet | — |
| Pragmatic.Email | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Ensure | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10, System.Security.Cryptography.Pkcs 9.0.21 |
| Pragmatic.Email.Model | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Email.Templates | PolyForm Small Business 1.0.0 | Pragmatic.Documents.Templating, Pragmatic.Email.Model | — |
| Pragmatic.Email.Testing | PolyForm Small Business 1.0.0 | Pragmatic.Email | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Endpoints | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Result | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Endpoints.AspNetCore | PolyForm Small Business 1.0.0 | Pragmatic.Caching, Pragmatic.Endpoints | — |
| Pragmatic.Endpoints.Mcp | PolyForm Small Business 1.0.0 | Pragmatic.Composition.Host, Pragmatic.Endpoints.OpenApi | ModelContextProtocol.AspNetCore 1.4.1 |
| Pragmatic.Endpoints.OpenApi | PolyForm Small Business 1.0.0 | Pragmatic.Endpoints, Pragmatic.Endpoints.AspNetCore | Microsoft.AspNetCore.OpenApi 10.0.10 (net10.0) / 11.0.0 (net11.0), Microsoft.OpenApi 2.7.5 (net10.0) / 3.11.1 (net11.0) |
| Pragmatic.Ensure | MIT | — | — |
| Pragmatic.Ensure.Result | MIT | Pragmatic.Ensure, Pragmatic.Result | — |
| Pragmatic.Events | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Ensure | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Events.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Events | Microsoft.EntityFrameworkCore 10.0.10, Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10 |
| Pragmatic.Events.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Events | Microsoft.Extensions.Hosting.Abstractions 10.0.10 |
| Pragmatic.FeatureFlags | MIT | Pragmatic.Abstractions | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.FeatureFlags.Configuration | MIT | Pragmatic.FeatureFlags | Microsoft.Extensions.Configuration.Abstractions 10.0.10, Microsoft.Extensions.Configuration.Binder 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Primitives 10.0.10 |
| Pragmatic.Identity | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Privacy.Abstractions | — |
| Pragmatic.Identity.AspNetCore | PolyForm Small Business 1.0.0 | Pragmatic.Composition, Pragmatic.Endpoints.AspNetCore, Pragmatic.Identity | — |
| Pragmatic.Identity.Auditing | PolyForm Small Business 1.0.0 | Pragmatic.Audit, Pragmatic.Identity.Local, Pragmatic.Privacy | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Identity.Keycloak | PolyForm Small Business 1.0.0 | Pragmatic.Composition, Pragmatic.Identity.Oidc | Microsoft.AspNetCore.Authentication.JwtBearer 10.0.10, Microsoft.Bcl.Cryptography 10.0.16 |
| Pragmatic.Identity.Local | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Identity, Pragmatic.Privacy.Abstractions | BCrypt.Net-Next 4.0.3 |
| Pragmatic.Identity.Local.Jwt | PolyForm Small Business 1.0.0 | Pragmatic.Composition, Pragmatic.Identity.AspNetCore, Pragmatic.Identity.Local | Microsoft.AspNetCore.Authentication.JwtBearer 10.0.10, Microsoft.Bcl.Cryptography 10.0.16 |
| Pragmatic.Identity.Oidc | PolyForm Small Business 1.0.0 | Pragmatic.Composition, Pragmatic.Identity.AspNetCore | Microsoft.AspNetCore.Authentication.JwtBearer 10.0.10, Microsoft.Bcl.Cryptography 10.0.16 |
| Pragmatic.Identity.Persistence | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Authorization, Pragmatic.Temporal | Microsoft.EntityFrameworkCore 10.0.10, Microsoft.EntityFrameworkCore.Relational 10.0.10 |
| Pragmatic.Imaging | PolyForm Small Business 1.0.0 | Pragmatic.Imaging.Codecs | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Imaging.Codecs | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Incidents | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Incidents.Audit | PolyForm Small Business 1.0.0 | Pragmatic.Audit, Pragmatic.Incidents | — |
| Pragmatic.Internationalization | MIT | Pragmatic.Abstractions, Pragmatic.Ensure | Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Internationalization.AspNetCore | MIT | Pragmatic.Composition, Pragmatic.Ensure, Pragmatic.Internationalization, Pragmatic.Result.AspNetCore | — |
| Pragmatic.Internationalization.EFCore | MIT | Pragmatic.Ensure, Pragmatic.Internationalization | Microsoft.EntityFrameworkCore 10.0.10 |
| Pragmatic.Internationalization.Engines | MIT | Pragmatic.Internationalization | — |
| Pragmatic.Jobs | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Ensure, Pragmatic.Resilience, Pragmatic.Temporal | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Jobs.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Jobs | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Jobs.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Jobs | — |
| Pragmatic.Logging | MIT | Pragmatic.Abstractions, Pragmatic.Redaction | OpenTelemetry 1.15.3 |
| Pragmatic.Mapping | MIT | Pragmatic.Ensure | — |
| Pragmatic.Mapping.EFCore | MIT | Pragmatic.Abstractions, Pragmatic.Ensure, Pragmatic.Mapping | Microsoft.EntityFrameworkCore 10.0.10 |
| Pragmatic.Messaging | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Events, Pragmatic.Mapping, Pragmatic.Messaging.Core, Pragmatic.Persistence | Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10 |
| Pragmatic.Messaging.Auditing | PolyForm Small Business 1.0.0 | Pragmatic.Audit, Pragmatic.Messaging.Core | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.AzureServiceBus | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core | Azure.Messaging.ServiceBus 7.18.4, Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.Batch | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core, Pragmatic.Messaging.Saga | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.Channels | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core | Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.ClaimCheck | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core, Pragmatic.Storage | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.Core | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Ensure, Pragmatic.Resilience | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Messaging.Dashboard | PolyForm Small Business 1.0.0 | Pragmatic.Composition.Host, Pragmatic.Messaging.Auditing, Pragmatic.Messaging.Core, Pragmatic.Messaging.Saga | — |
| Pragmatic.Messaging.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Messaging, Pragmatic.Messaging.Auditing, Pragmatic.Messaging.Core, Pragmatic.Messaging.Saga | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Messaging, Pragmatic.Messaging.Saga | — |
| Pragmatic.Messaging.Jobs | PolyForm Small Business 1.0.0 | Pragmatic.Jobs, Pragmatic.Messaging.Core | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.Kafka | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core | Confluent.Kafka 2.8.0, Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Messaging.RabbitMQ | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core | Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, RabbitMQ.Client 7.1.2 |
| Pragmatic.Messaging.Saga | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Messaging.Sql | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Npgsql 10.0.0 |
| Pragmatic.Messaging.Testing | PolyForm Small Business 1.0.0 | Pragmatic.Messaging.Core | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Migrations | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Ensure, Pragmatic.Resilience | Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Migrations.Cli | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.MultiTenancy | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions | Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.MultiTenancy.AspNetCore | PolyForm Small Business 1.0.0 | Pragmatic.Composition, Pragmatic.MultiTenancy | — |
| Pragmatic.MultiTenancy.Persistence | PolyForm Small Business 1.0.0 | Pragmatic.Migrations, Pragmatic.MultiTenancy, Pragmatic.MultiTenancy.AspNetCore, Pragmatic.Persistence.EFCore | Microsoft.Data.SqlClient 6.1.1, Microsoft.Extensions.Logging.Abstractions 10.0.10, Npgsql 10.0.0, System.Security.Cryptography.Pkcs 9.0.21 |
| Pragmatic.Notes | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions | — |
| Pragmatic.Notifications | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Email, Pragmatic.Ensure | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Notifications.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Notifications | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Notifications.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Notifications | — |
| Pragmatic.Notifications.Slack | PolyForm Small Business 1.0.0 | Pragmatic.Notifications | Microsoft.Extensions.Http 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Notifications.Sms | PolyForm Small Business 1.0.0 | Pragmatic.Notifications | Microsoft.Extensions.Http 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Notifications.Testing | PolyForm Small Business 1.0.0 | Pragmatic.Notifications | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Notifications.Webhook | PolyForm Small Business 1.0.0 | Pragmatic.Notifications, Pragmatic.Resilience | Microsoft.Extensions.Http 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Patch | MIT | — | — |
| Pragmatic.Pdf | PolyForm Small Business 1.0.0 | Pragmatic.Imaging.Codecs, Pragmatic.Result | — |
| Pragmatic.Persistence | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Ensure, Pragmatic.Internationalization, Pragmatic.Mapping, Pragmatic.Persistence.Expressions, Pragmatic.Result, Pragmatic.Specification, Pragmatic.Validation | — |
| Pragmatic.Persistence.Caching | PolyForm Small Business 1.0.0 | Pragmatic.Caching, Pragmatic.Persistence | Microsoft.Extensions.Hosting.Abstractions 10.0.10 |
| Pragmatic.Persistence.CodeFixers | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Persistence.Documents | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Events, Pragmatic.Persistence, Pragmatic.Persistence.Caching, Pragmatic.Persistence.Documents.Core, Pragmatic.Persistence.Engines, Pragmatic.Persistence.Expressions, Pragmatic.Result | — |
| Pragmatic.Persistence.Documents.Core | PolyForm Small Business 1.0.0 | Pragmatic.Persistence.Documents.Cosmos, Pragmatic.Persistence.Documents.Mongo | — |
| Pragmatic.Persistence.Documents.Cosmos | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Persistence.Documents.Mongo | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Persistence.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions, Pragmatic.Actions, Pragmatic.Audit.EFCore, Pragmatic.Caching, Pragmatic.Mapping.EFCore, Pragmatic.Persistence, Pragmatic.Persistence.Caching, Pragmatic.Result.EFCore | Microsoft.EntityFrameworkCore 10.0.10, Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.Hosting.Abstractions 10.0.10, OpenTelemetry.Instrumentation.EntityFrameworkCore 1.15.1-beta.1 |
| Pragmatic.Persistence.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Events, Pragmatic.Persistence | — |
| Pragmatic.Persistence.Expressions | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Persistence.ReportQueries.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Persistence | — |
| Pragmatic.Persistence.Sql | PolyForm Small Business 1.0.0 | Pragmatic.Actions, Pragmatic.Events, Pragmatic.Persistence, Pragmatic.Persistence.Caching, Pragmatic.Persistence.Engines, Pragmatic.Persistence.Sql.Core, Pragmatic.Result | — |
| Pragmatic.Persistence.Sql.Core | PolyForm Small Business 1.0.0 | Pragmatic.Persistence.Expressions | — |
| Pragmatic.Persistence.Sql.Npgsql | PolyForm Small Business 1.0.0 | Pragmatic.Persistence.Sql.Core | Npgsql 10.0.0 |
| Pragmatic.Persistence.Sql.SqlClient | PolyForm Small Business 1.0.0 | Pragmatic.Persistence.Sql.Core | Microsoft.Data.SqlClient 6.1.1, System.Security.Cryptography.Pkcs 9.0.21 |
| Pragmatic.Persistence.UserData.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Persistence | — |
| Pragmatic.Privacy | PolyForm Small Business 1.0.0 | Pragmatic.Privacy.Abstractions | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Privacy.Abstractions | PolyForm Small Business 1.0.0 | — | — |
| Pragmatic.Privacy.EFCore | PolyForm Small Business 1.0.0 | Pragmatic.Cryptography, Pragmatic.Privacy | Microsoft.EntityFrameworkCore.Relational 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Privacy.Engines | PolyForm Small Business 1.0.0 | Pragmatic.Cryptography, Pragmatic.Privacy | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Redaction | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions | — |
| Pragmatic.Resilience | MIT | Pragmatic.Abstractions, Pragmatic.Ensure, Pragmatic.Result | Microsoft.Extensions.Configuration.Abstractions 10.0.10, Microsoft.Extensions.Configuration.Binder 10.0.10, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Logging.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Result | MIT | Pragmatic.Abstractions, Pragmatic.Internationalization | — |
| Pragmatic.Result.AspNetCore | MIT | Pragmatic.Result | Microsoft.AspNetCore.OpenApi 10.0.10 (net10.0) / 11.0.0 (net11.0), Microsoft.OpenApi 2.7.5 (net10.0) / 3.11.1 (net11.0) |
| Pragmatic.Result.EFCore | MIT | Pragmatic.Result | Microsoft.EntityFrameworkCore 10.0.10 |
| Pragmatic.Result.EFCore.MySql | MIT | Pragmatic.Result.EFCore | MySqlConnector 2.6.1 |
| Pragmatic.Result.EFCore.PostgreSQL | MIT | Pragmatic.Result.EFCore | Npgsql 10.0.0 |
| Pragmatic.Result.EFCore.Sqlite | MIT | Pragmatic.Result.EFCore | Microsoft.Data.Sqlite 10.0.10, SQLitePCLRaw.lib.e_sqlite3 3.50.3 |
| Pragmatic.Result.EFCore.SqlServer | MIT | Pragmatic.Result.EFCore | Microsoft.Data.SqlClient 6.1.1, System.Security.Cryptography.Pkcs 9.0.21 |
| Pragmatic.SourceGenerator.CodeFixers | MIT | — | — |
| Pragmatic.Specification | MIT | Pragmatic.Abstractions, Pragmatic.Ensure | — |
| Pragmatic.Storage | MIT | Pragmatic.Abstractions, Pragmatic.Result | Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Storage.Azure | MIT | Pragmatic.Storage | Azure.Storage.Blobs 12.24.0 |
| Pragmatic.Storage.Ftp | MIT | Pragmatic.Storage | FluentFTP 54.2.0 |
| Pragmatic.Storage.GoogleCloud | MIT | Pragmatic.Storage | Google.Cloud.Storage.V1 4.15.0 |
| Pragmatic.Storage.InMemory | MIT | Pragmatic.Storage | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10 |
| Pragmatic.Storage.S3 | MIT | Pragmatic.Storage | AWSSDK.S3 4.0.25.2 |
| Pragmatic.Storage.Sftp | MIT | Pragmatic.Storage | SSH.NET 2026.0.0 |
| Pragmatic.Tags | PolyForm Small Business 1.0.0 | Pragmatic.Abstractions | — |
| Pragmatic.Temporal | MIT | Pragmatic.Abstractions, Pragmatic.Ensure | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
| Pragmatic.Temporal.AspNetCore | MIT | Pragmatic.Composition, Pragmatic.Temporal, Pragmatic.Temporal.Json | — |
| Pragmatic.Temporal.CodeFixers | MIT | — | — |
| Pragmatic.Temporal.EFCore | MIT | Pragmatic.Temporal | Microsoft.EntityFrameworkCore 10.0.10 |
| Pragmatic.Temporal.Internationalization | MIT | Pragmatic.Internationalization, Pragmatic.Temporal | — |
| Pragmatic.Temporal.Json | MIT | Pragmatic.Temporal | — |
| Pragmatic.Temporal.Testing | MIT | Pragmatic.Temporal | — |
| Pragmatic.Testing | MIT | — | Microsoft.Extensions.Logging.Abstractions 10.0.10 |
| Pragmatic.Testing.Hosting | MIT | — | Microsoft.Extensions.Hosting 10.0.10 |
| Pragmatic.Validation | MIT | Pragmatic.Ensure, Pragmatic.Result | Microsoft.Extensions.DependencyInjection.Abstractions 10.0.10, Microsoft.Extensions.Options 10.0.10 |
<!-- package-licences:end -->
