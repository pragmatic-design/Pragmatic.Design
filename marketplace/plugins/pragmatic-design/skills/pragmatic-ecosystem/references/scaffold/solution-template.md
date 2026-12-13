# Solution scaffold template

The complete best-practice structure for a new Pragmatic.Design consumer app. Lay these files down
first, then fill domain code per `../cookbook/crud-web-api.md`.

⚠️ **Where these files come from, so the claim is checkable.** The test fixture and the web factory are
the ones two reference applications build and run on every gate,
`examples/time-off/tests/TimeOff.IntegrationTests/Infrastructure/` and
`examples/invoicing/tests/Invoicing.IntegrationTests/Infrastructure/`, with their names replaced by the
placeholders and the container's image passed to its constructor (those suites pin Testcontainers
4.2.0, this template 4.15.0). The contract-test files and the translation file were built and run as
written here against the `1.0.0-alpha.3` packages, and so was the host's `Program.cs`, with a module
holding a tenant entity and a `[RequirePermission]` create (403 without the permission, 201 with it).
The rest is the structure those two applications have.

Placeholders: `{{App}}` (e.g. `Contoso`), `{{Boundary}}` (e.g. `Students`), a boundary's module is
`{{App}}.{{Boundary}}`. Repeat the boundary library per bounded context.

## Layout

```
{{App}}/
├── global.json
├── Directory.Build.props
├── Directory.Packages.props          # Central Package Management (CPM)
├── NuGet.config
├── .gitignore
├── .editorconfig
├── {{App}}.slnx
├── src/
│   ├── {{App}}.{{Boundary}}/         # one boundary library per bounded context
│   │   ├── {{App}}.{{Boundary}}.csproj
│   │   ├── {{Boundary}}Boundary.cs
│   │   ├── {{Boundary}}Module.cs
│   │   ├── translations/en.json      # the words of every message: rules, errors
│   │   └── {{Feature}}/              # Entities in {{App}}.{{Boundary}}.Entities namespace!
│   └── {{App}}.Host/
│       ├── {{App}}.Host.csproj
│       ├── Program.cs
│       ├── AppDatabase.cs
│       ├── HostModule.cs
│       ├── Properties/launchSettings.json
│       └── appsettings.json
└── tests/{{App}}.IntegrationTests/
    ├── {{App}}.IntegrationTests.csproj
    ├── PostgresFixture.cs
    ├── {{App}}WebFactory.cs
    ├── ContractAppFixture.cs         # runs the contract tests the Testing generator writes
    ├── TheContractTestsRanAtAll.cs   # pins what it wrote and what it skipped
    └── ...Tests.cs
```

Two things in this layout are easy to leave out and should not be: **the generated tests**
(`Pragmatic.Testing.SourceGenerator` in the test project: a typed `Api` client and contract tests for
every endpoint) and **a translation file**. Without the second, a refused field reaches the caller
as a key such as `validation.required` and nothing else.

## global.json

```json
{
  "sdk": { "version": "11.0.100", "rollForward": "latestFeature" }
}
```

For a `net10.0` application, `"version": "10.0.100"` here and `<TargetFramework>net10.0</TargetFramework>`
below; nothing else in the template changes ([../dotnet-version.md](../dotnet-version.md) says which to pick).

⚠ `latestFeature`, and the band floor rather than the exact build you happen to have. Pinning
`10.0.201` with `latestPatch` does **not** roll forward to an installed `10.0.302`: a patch roll
stays inside its feature band.

## Directory.Build.props

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <!-- AOT/trimming + generated-code warnings stay warnings while on 1.0.0-alpha. -->
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>

    <!-- Read the generated code. Do NOT redirect it with CompilerGeneratedFilesOutputPath here:
         $(BaseIntermediateOutputPath) is not defined yet at this point, so the obvious value lands
         the files at the project root, inside the default glob, and every generated type compiles
         twice. -->
    <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
  </PropertyGroup>
</Project>
```

### The generator's opt-in switches

Three MSBuild properties change what the generator emits. They are ordinary properties in your own
`Directory.Build.props`:

| Property | What it turns on |
|---|---|
| `PragmaticGenerateJsonContext` | a `JsonSerializerContext` covering this assembly's serializable boundary types: messages, events, job parameters, sagas, mapping DTOs, SSE items, generated request bodies, and action/endpoint response types |
| `PublishAot` | the same, implicitly: wanting AOT is the same as wanting the context |
| `PragmaticAutoDerivePermissions` | permission constants derived from operation names |

Each also has an equivalent assembly attribute (`[assembly: PragmaticGenerateJsonContext]`), which is
the form to use when the generator comes in by `ProjectReference` rather than as a package.

Generated HTTP endpoints publish and run under Native AOT: they are mapped as `RequestDelegate`s, so
nothing depends on ASP.NET's Request Delegate Generator (which cannot see another generator's output).
The standing proof is `examples/aot-smoke/publish-and-smoke-web.ps1`, in both reflection-fallback
modes. ⚠️ The generated **client** SDK (`Pragmatic.Client`) carries a JSON context built from the
manifest, but no smoke publishes it Native AOT yet.

## Directory.Packages.props

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <!-- One exact version for every Pragmatic package: an alpha can change its API, and a float would
         take the next one on the next restore. Upgrade by changing this line. -->
    <PragmaticVersion>1.0.0-alpha.6</PragmaticVersion>
  </PropertyGroup>

  <ItemGroup><!-- Pragmatic.Design (1.0.0-alpha) -->
    <PackageVersion Include="Pragmatic.Abstractions" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Result" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Result.AspNetCore" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Ensure" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Validation" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Mapping" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Actions" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Endpoints" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Endpoints.AspNetCore" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Persistence" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Persistence.EFCore" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Composition.Host" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Migrations" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Internationalization.AspNetCore" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Identity.AspNetCore" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.MultiTenancy.AspNetCore" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Endpoints.OpenApi" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.SourceGenerator" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Testing" Version="$(PragmaticVersion)" />
    <PackageVersion Include="Pragmatic.Testing.SourceGenerator" Version="$(PragmaticVersion)" />
  </ItemGroup>

  <ItemGroup><!-- EF provider: match Pragmatic's EF Core major (EF Core 10, on net10.0 and net11.0) -->
    <PackageVersion Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.0" />
  </ItemGroup>

  <ItemGroup><!-- API reference UI over the OpenAPI document, Development only -->
    <PackageVersion Include="Scalar.AspNetCore" Version="2.12.52" />
  </ItemGroup>

  <ItemGroup><!-- Test stack -->
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageVersion Include="xunit" Version="2.9.2" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="2.8.2" />
    <PackageVersion Include="Microsoft.AspNetCore.Mvc.Testing" Version="10.0.0" />
    <!-- 4.15.0 or later: earlier versions bring SSH.NET 2024.1.0 (GHSA-q939-rpr3-3284, NU1903). -->
    <PackageVersion Include="Testcontainers.PostgreSql" Version="4.15.0" />
    <PackageVersion Include="coverlet.collector" Version="6.0.2" />
  </ItemGroup>
</Project>
```

## NuGet.config

The packages are on nuget.org, so the solution names that one source and nothing else:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
```

Only to consume a build that is not released yet, add the local feed and map `Pragmatic.*` to it
(see `../nuget-feed.md`):

```xml
  <packageSources>
    <clear />
    <add key="local-bagetter" value="http://localhost:5555/v3/index.json" allowInsecureConnections="true" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local-bagetter"><package pattern="Pragmatic.*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
```

## .gitignore

```
bin/
obj/
*.user
artifacts/
.idea/
.vs/
.bagetter-data/
*.log
```

## .editorconfig

```ini
root = true

[*]
charset = utf-8
insert_final_newline = true
indent_style = space
trim_trailing_whitespace = true

[*.cs]
indent_size = 4
csharp_style_namespace_declarations = file_scoped:warning

[*.{csproj,props,targets,slnx,json,yml,yaml}]
indent_size = 2
```

## {{App}}.slnx

```xml
<Solution>
  <Folder Name="/src/">
    <Project Path="src/{{App}}.{{Boundary}}/{{App}}.{{Boundary}}.csproj" />
    <Project Path="src/{{App}}.Host/{{App}}.Host.csproj" />
  </Folder>
  <Folder Name="/tests/">
    <Project Path="tests/{{App}}.IntegrationTests/{{App}}.IntegrationTests.csproj" />
  </Folder>
</Solution>
```

## Boundary library csproj (versionless, CPM)

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <PackageReference Include="Pragmatic.Abstractions" />
    <PackageReference Include="Pragmatic.Result" />
    <PackageReference Include="Pragmatic.Ensure" />
    <PackageReference Include="Pragmatic.Validation" />
    <PackageReference Include="Pragmatic.Mapping" />
    <PackageReference Include="Pragmatic.Actions" />
    <PackageReference Include="Pragmatic.Endpoints" />
    <PackageReference Include="Pragmatic.Endpoints.AspNetCore" />   <!-- required for [Endpoint] -->
    <PackageReference Include="Pragmatic.Persistence" />
    <PackageReference Include="Pragmatic.Persistence.EFCore" />     <!-- required for entity infra -->
    <PackageReference Include="Pragmatic.SourceGenerator">
      <IncludeAssets>analyzers; build; buildtransitive</IncludeAssets>
      <PrivateAssets>all</PrivateAssets>
    </PackageReference>
  </ItemGroup>
  <ItemGroup>
    <!-- The generator compiles the translations into the module; the host registers them. -->
    <AdditionalFiles Include="translations/*.json" />
  </ItemGroup>
</Project>
```

## Boundary library: translations/en.json

```json
{
  "validation.required": "This is required.",
  "validation.notempty": "This cannot be empty.",
  "validation.notwhitespace": "This cannot be blank.",
  "validation.email": "This is not a valid email address.",
  "validation.maxlength": "This is longer than {max} characters.",
  "validation.range": "This must be between {min} and {max}.",
  "error.validation.error.title": "The request is not valid",
  "error.validation.error.detail": "Some fields are not valid: see the message beside each one."
}
```

Add a line for every rule the module uses, its own rules included (`validation.not_future_year` for
a `ValidationAttribute` whose `DefaultMessageKey` says so). Nothing reports a rule whose key no file
translates: its place under `messages` holds the key again (`PRAG1804` covers the message keys of error types,
not of rules). A refused field then answers with both: the key under `errors`, which a client
matches on, and the sentence under `messages`, aligned one for one:

```json
{ "status": 422, "code": "VALIDATION_ERROR",
  "errors":   { "year": ["validation.not_future_year"] },
  "messages": { "year": ["The year cannot be in the future."] } }
```

⚠️ **The file's name is a culture, and it must be the one the requests are answered in.** The lookup
is exact: `en.json` does not answer an `en-US` request. Let the file give the culture (the host below
sets none), or name the file after the culture `UseI18N` sets (`en-US.json` with
`CultureCode.EnglishUS`). The sentences also need `LocalizeProblemDetails()` in the host: without it
the response carries the keys only.

**Another language** (a commission written in Italian, say) is another file beside this one, `it.json`,
with the same keys, and the host's `UseI18N` choosing among the cultures: `pragmatic-use-i18n` has the
files, `Support(…)` and the default culture. With `en.json` alone every request is answered in English.

## Host csproj (versionless, CPM)

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <ItemGroup>
    <ProjectReference Include="..\{{App}}.{{Boundary}}\{{App}}.{{Boundary}}.csproj" />
    <!-- add a ProjectReference per boundary library -->
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Pragmatic.Composition.Host" />
    <PackageReference Include="Pragmatic.Endpoints.AspNetCore" />
    <PackageReference Include="Pragmatic.Result.AspNetCore" />
    <PackageReference Include="Pragmatic.Persistence.EFCore" />
    <PackageReference Include="Pragmatic.Migrations" />
    <PackageReference Include="Pragmatic.Internationalization.AspNetCore" />  <!-- UseI18N -->
    <!-- Who calls: users → this package; deliberately none → drop it and put [AnonymousHost] on
         HostModule. With neither, the build stops on PRAG1695. -->
    <PackageReference Include="Pragmatic.Identity.AspNetCore" />
    <!-- Only when a module has a tenant entity (ITenantEntity): UseMultiTenancy. Without it that host
         does not start ("Unable to resolve service for type 'Pragmatic.MultiTenancy.ITenantContext'"). -->
    <PackageReference Include="Pragmatic.MultiTenancy.AspNetCore" />
    <PackageReference Include="Pragmatic.Endpoints.OpenApi" />               <!-- /openapi/v1.json -->
    <PackageReference Include="Pragmatic.SourceGenerator">
      <IncludeAssets>analyzers; build; buildtransitive</IncludeAssets>
      <PrivateAssets>all</PrivateAssets>
    </PackageReference>
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" />
    <PackageReference Include="Scalar.AspNetCore" />                          <!-- /scalar, Development -->
  </ItemGroup>
</Project>
```

Nothing else is required. Caching, resilience, jobs, messaging are wired when a module **declares**
them (`[Cacheable]`, `[ResiliencePolicy]`, `[Job]`, `[MessageHandler]`), not because a package is on
the host; see *Optional feature packages* below for what each one adds.

## Host: Program.cs

```csharp
using Pragmatic.Authorization;
using Pragmatic.Composition.Hosting;
using Pragmatic.Identity;
using Pragmatic.Internationalization;
using Pragmatic.Migrations.Extensions;
using Pragmatic.MultiTenancy;

await PragmaticApp.RunAsync(args, app =>
{
    // The culture comes from the modules' translations/en.json; this puts their sentences into error
    // responses beside the keys. A module with no translation file needs i18n.DefaultCulture(...) here,
    // or the host refuses to start.
    app.UseI18N(i18n => i18n.LocalizeProblemDetails());
    app.UsePragmaticMigrations();

    // Who is calling. In Development, the X-User-* headers; a real scheme (UseJwtAuthentication,
    // UseOidcAuthentication, …) comes with the security pass. Until then, outside Development the host
    // refuses to start: "no authentication method is configured for environment Production". An
    // [AnonymousHost] drops this line and the package.
    if (app.Environment.IsDevelopment())
        app.UseDevelopmentIdentity();

    // Who may do what. Without this line the first [RequirePermission] answers 500 ("No service for
    // type 'Pragmatic.Authorization.IUserAuthorization' has been registered"), not 403. ⚠️ Trusting the
    // "permission" claims is for Development only, where they come from the X-User-Permissions header
    // anyone can send. With a real scheme, map each role to its permissions instead
    // (authz.MapRole<…>(), pragmatic-use-authorization), so a token cannot grant itself one.
    app.UseAuthorization(authz => authz.TrustPermissionClaims = app.Environment.IsDevelopment());

    // Only when a module has a tenant entity (ITenantEntity); drop it and the package otherwise. The
    // header is for Development and the tests: anyone can send it, so a real scheme reads the tenant
    // from the token (pragmatic-use-multitenancy has the guards that go with it).
    app.UseMultiTenancy(tenancy =>
    {
        if (app.Environment.IsDevelopment())
            tenancy.UseHeader();
        else
            tenancy.UseClaim();
    });
}).ConfigureAwait(false);
```

Do not add `public partial class Program;` for `WebApplicationFactory<Program>`: since .NET 10 the Web SDK
generates it (`PublicProgramSourceGenerator`).

### A host with no users: `[AnonymousHost]`

When nobody signs in (a tool on a LAN, a kiosk, a service behind a proxy that authenticates), the
skeleton above loses everything that says who is calling:

- **Host csproj:** drop `Pragmatic.Identity.AspNetCore`, and `Pragmatic.MultiTenancy.AspNetCore` unless
  a module has a tenant entity.
- **`HostModule.cs`:** add `[AnonymousHost]` (from `Pragmatic.Composition.Attributes`) next to the
  `[Include<…>]` attributes. Without it the build stops on PRAG1695.
- **`ContractAppFixture.cs`:** drop the `X-Tenant-Id` line.

```csharp
using Pragmatic.Composition.Hosting;
using Pragmatic.Internationalization;
using Pragmatic.Migrations.Extensions;

await PragmaticApp.RunAsync(args, app =>
{
    app.UseI18N(i18n => i18n.LocalizeProblemDetails());
    app.UsePragmaticMigrations();
}).ConfigureAwait(false);
```

No `UseDevelopmentIdentity`, no `UseAuthorization`, no `UseMultiTenancy`, and none of their `using`s.
With no endpoint requiring authorization, the host starts in every environment, so the test factory's
`Development` is a choice here, not a requirement. `[AnonymousHost]` drops only the default: an
endpoint that declares `[RequirePermission]` on its own still needs something that authenticates.

## Host: the API contract  (no code: the generated host publishes it)

With `Pragmatic.Endpoints.OpenApi` referenced, the generated host serves the document the generator
wrote at compile time at `GET /openapi/v1.json` **in Development**, and (when `Scalar.AspNetCore` is
referenced too) Scalar over it at `GET /scalar`. Do not write a startup step for either.

Every other environment is a decision the application states, because a published contract lists every
operation and the permission it requires:

```csharp
app.UseApiDocumentation();   // using Pragmatic.Endpoints.OpenApi: the document in every environment
```

Scalar stays in Development either way. A document or `/scalar` route the application maps itself is
kept, and the generated one steps aside.

## Host: Properties/launchSettings.json

```json
{
  "$schema": "https://json.schemastore.org/launchsettings.json",
  "profiles": {
    "{{App}}": {
      "commandName": "Project",
      "launchBrowser": true,
      "launchUrl": "scalar",
      "applicationUrl": "http://localhost:5090",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development"
      }
    }
  }
}
```

Without it `dotnet run` starts in **Production**, where the development identity is off and the host
refuses to start ("no authentication method is configured for environment Production"), and the
maintenance page answers 503 unless disabled.

## Host: AppDatabase.cs

```csharp
using Pragmatic.Composition.Attributes;
using Pragmatic.Composition.Database;
using Pragmatic.Composition.Enums;

namespace {{App}}.Host;

[PragmaticDatabase(Provider = DatabaseProvider.PostgreSql, ConfigKey = "ConnectionStrings:App")]
public sealed class AppDatabase : PragmaticDatabase;
```

## Host: HostModule.cs  (⚠ required topology, one [Include] per module)

```csharp
using Pragmatic.Composition.Attributes;
using Pragmatic.Composition.Steps;
using Pragmatic.Internationalization.AspNetCore.Steps;
using {{App}}.{{Boundary}};

namespace {{App}}.Host;

[Module]
[Include<{{Boundary}}Module, AppDatabase>]      // repeat per boundary module
[NeedsStep<InternationalizationStep>]
[NeedsStep<RoutingStep>]
public sealed class HostModule;
```

## Host: appsettings.json

```json
{
  "ConnectionStrings": { "App": "Host=localhost;Database={{app}};Username=postgres;Password=dev" }
}
```

## Test project: {{App}}.IntegrationTests.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>
  <ItemGroup>
    <!-- A plain reference: the Testing generator reads the endpoints from the referenced host. With
         ReferenceOutputAssembly="false" it sees none and writes nothing, without a warning. -->
    <ProjectReference Include="..\..\src\{{App}}.Host\{{App}}.Host.csproj" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Pragmatic.Testing" />
    <PackageReference Include="Pragmatic.Testing.SourceGenerator" PrivateAssets="all" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio" />
    <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" />
    <PackageReference Include="Testcontainers.PostgreSql" />
    <PackageReference Include="coverlet.collector" />
  </ItemGroup>
</Project>
```

## Test project: PostgresFixture.cs

```csharp
using Testcontainers.PostgreSql;
using Xunit;

namespace {{App}}.IntegrationTests;

public sealed class PostgresFixture : IAsyncLifetime
{
    // The image in the constructor: 4.15.0, the version pinned above, marks the parameterless one
    // obsolete (CS0618). A 4.x older than that has only the parameterless one (CS1729).
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();
    public Task InitializeAsync() => _container.StartAsync();
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

[CollectionDefinition(Name)]
public sealed class IntegrationCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "integration";
}
```

## Test project: {{App}}WebFactory.cs

```csharp
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace {{App}}.IntegrationTests;

public sealed class {{App}}WebFactory(PostgresFixture fixture) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // ⚠️ Read the note under this block before changing this line. "Testing" once the host has a
        // real authentication scheme; "Development" while it still has only UseDevelopmentIdentity(),
        // or the host refuses to start.
        builder.UseEnvironment("Development");

        // UseSetting, not ConfigureAppConfiguration: Program.cs reads configuration **while it
        // registers the services** (a signing key, a connection string, which provider to use), and
        // configuration added by ConfigureAppConfiguration is not visible that early. A host that
        // chooses a service from a setting silently gets the wrong one.
        builder.UseSetting("ConnectionStrings:App", fixture.ConnectionString);
        builder.UseSetting("Pragmatic:MaintenanceMode:EnableOnStartupFailure", "false");

        builder.ConfigureLogging(l => { l.ClearProviders(); l.AddConsole(); });
    }
}
```

**Which environment, and why it changes.** The factory above runs in `Development` because the
skeleton's `Program.cs` registers its identity only there (`if (app.Environment.IsDevelopment())
app.UseDevelopmentIdentity();`), and a host whose endpoints require authorization with **no**
authentication scheme registered refuses to start outside Development. The moment the host gets a real
scheme (`UseJwtAuthentication`, `UseOidcAuthentication`, …) registered unconditionally, move the factory
to `builder.UseEnvironment("Testing")`: the committed `appsettings.Development.json` (a development
identity, a seeded administrator, a relaxed token) then stops deciding what the tests run against.
Both reference applications are past that point and both use `Testing`.

`Pragmatic:MaintenanceMode:EnableOnStartupFailure = "false"` is there so that a host which fails to
start **fails the test**. Without it, a startup failure (a migration that does not apply, a missing
connection string) puts the host into maintenance mode: it keeps running and answers every request
with `503`, so the test fails later and for the wrong reason, on a status code instead of the
exception that caused it. The key can only switch the behaviour off; `"false"` (any casing) is the one
value it reads. After 1.0.0-alpha.6 the host switches maintenance mode off by itself under
`WebApplicationFactory`, and the line can go (not in 1.0.0-alpha.6); it is still needed for a factory on
Kestrel (`UseKestrel`) or a host started as a separate process.

A test then injects `PostgresFixture` (via `[Collection(IntegrationCollection.Name)]`), creates a
`{{App}}WebFactory`, and exercises the HTTP endpoints with `factory.CreateClient()`, through the typed
client the Testing generator writes (`Api.{{Boundary}}.CreateXAsync(client, …)`, in
`Pragmatic.Tests.Generated`): a renamed route breaks the build, not a test. `pragmatic-use-testing`
has the assertions (`ShouldBeCreated()`, `ShouldBeUnprocessable()`, …).

## Test project: ContractAppFixture.cs  (once the first endpoint exists)

The Testing generator writes contract tests for every endpoint (a valid create is created, an empty
one refused, a permission enforced); this fixture is all they need. Add it, and the file after it,
once a module has its first endpoint: before that the generator writes nothing, and
`Pragmatic.Tests.Generated` does not exist to be named.

```csharp
using Pragmatic.Testing;
using Xunit;

namespace {{App}}.IntegrationTests;

public sealed class ContractAppFixture : IAsyncLifetime
{
    private readonly PostgresFixture _database = new();
    private {{App}}WebFactory? _factory;

    public async Task InitializeAsync()
    {
        await _database.InitializeAsync();
        _factory = new {{App}}WebFactory(_database);

        // Each generated test sets the caller on its own request (the development identity headers),
        // so the client carries none. A tenant it does not set, except in the isolation test, whose
        // own header wins over this one: with a tenant entity and no tenant here, the generated
        // create and permission tests fail. Drop the line when no module has one.
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Tenant-Id", "contract-tenant");
        PragmaticContractHost.Client = client;
    }

    public async Task DisposeAsync()
    {
        PragmaticContractHost.Reset();
        _factory?.Dispose();
        await _database.DisposeAsync();
    }
}

[CollectionDefinition(PragmaticContractHost.Collection)]
public sealed class ContractTestCollection : ICollectionFixture<ContractAppFixture>;
```

`PragmaticContractHost.Client` is any `HttpClient`: the client of the built host running as its own
process works too (`../cookbook/restart-and-persistence-tests.md`). A create the generator cannot fill
from its shape (a foreign key, a nested collection) gets its body from
`PragmaticContractHost.BodyFor`; see `pragmatic-use-testing`.

## Test project: TheContractTestsRanAtAll.cs

A generated suite that writes nothing looks exactly like one that passes. This pins that it wrote
something, and what it did not cover:

```csharp
using Pragmatic.Testing;
using Pragmatic.Testing.Assertions;
using Pragmatic.Tests.Generated;
using Xunit;

namespace {{App}}.IntegrationTests;

public sealed class TheContractTestsRanAtAll
{
    [Fact]
    public void TheGeneratorWroteContractTests()
        => typeof(TheContractTestsRanAtAll).Assembly.GetTypes()
            .Count(type => typeof(PragmaticContractTestBase).IsAssignableFrom(type))
            .Should().BeGreaterThan(0);

    /// <summary>The operations with no generated contract, so a lost one shows up as a change here.</summary>
    [Fact]
    public void WhatHasNoContractIsKnown()
        => ContractCoverage.Uncovered.Select(o => $"{o.HttpMethod} {o.Route} {o.Operation}")
            .Should().BeEquivalentTo(new[]
            {
                "GET /api/{{resources}}/{id} Get{{Resource}}Query",   // the list the first run prints
            });
}
```

The second test fails on its first run and prints what is uncovered: read the list, and paste it in.
Reads have no generated contract, so they are the ones a hand-written test covers.

Each line is `"{verb} /{route} {operation}"`: the verb in capitals, the route as `[Endpoint]` declares
it (with an `[EndpointGroup]` prefix in front) and **with a leading slash** even when the attribute has
none, then the class name (less a trailing `Endpoint`). `[Endpoint(HttpVerb.Get, "visits")]` on `ListVisitsQuery` is
`"GET /visits ListVisitsQuery"`.

`WebApplicationFactory` runs the host inside the test process, so it cannot prove that the data
survives a restart: there is no process to kill. For that (the service killed and started again, the
database container stopped and started), run the built host as its own process, as in
`../cookbook/restart-and-persistence-tests.md`.

**When the acceptance list asks for a restart, that project is the only test project**, and this one is
not written: every item, and the generated contract tests (the recipe's section 7), then run against the
application as a user starts it, over HTTP to its own process, rather than some against the host in
memory and one against the process.

## Optional feature packages

The base set above covers CRUD + endpoints + persistence. Opt-in features add packages (and to
`Directory.Packages.props`). Add the boundary package to the relevant library and the host package to
the host.

| Feature | Boundary library | Host |
|---|---|---|
| `events` (in-process domain events) | `Pragmatic.Events` | `Pragmatic.Events.EFCore` |
| `messaging` (bus / outbox / saga) | `Pragmatic.Messaging` | `Pragmatic.Messaging` + `.Channels` or `.RabbitMQ` (+ `.EFCore` for outbox) |
| `jobs` (background / recurring) | `Pragmatic.Jobs` | `Pragmatic.Jobs` (+ `.EFCore` for distributed) |
| `caching` (`[Cacheable]`/`[InvalidatesCache]`) | `Pragmatic.Caching` | none (wired from the module's declaration) |
| `multiTenancy` | n/a | `Pragmatic.MultiTenancy.AspNetCore`, already in the host above with `UseMultiTenancy` for a module with tenant entities |
| roles and permissions | `Pragmatic.Authorization` (already there through `Pragmatic.Actions`) | `Pragmatic.Identity.AspNetCore` (already there, unless `[AnonymousHost]`) + `UseAuthorization` (above) + a real scheme |

## Build & run

```powershell
dotnet build {{App}}.slnx
dotnet test {{App}}.slnx          # Testcontainers needs Docker running
dotnet run --project src/{{App}}.Host
```

In Development the console carries each log once, from the logging provider. `"Telemetry": {
"ConsoleExporter": true }` adds OpenTelemetry's console exporters too (each log a second time as a
multi-line `LogRecord.Timestamp:` … block, and a block per trace and metric); `"UseOtlpExporter": true`
sends traces, metrics and logs to a collector instead.

`GET /health` answers for the host and for each database it composes, `Database.{Name}`, without a line
of the application's: `503` and `"Unhealthy"` against the database that does not answer.

Neither paragraph, nor `Telemetry:ConsoleExporter`, is in 1.0.0-alpha.6: there the console
exporters run in Development (each log printed twice), and `/health` checks no database.
