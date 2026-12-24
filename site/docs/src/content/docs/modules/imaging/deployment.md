---
title: "Deployment"
description: "`Pragmatic.Imaging` is managed code only: every format it reads and writes, every operation and QR codes run in"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Imaging/docs/deployment.md
sidebar:
  order: 3
---
`Pragmatic.Imaging` is managed code only: every format it reads and writes, every operation and QR codes run in
.NET, and the package carries no native library. Until #991 it shipped a Rust library for the files the managed
engine did not recognise; those files are now refused with `ImagingError.DecodeFailed`.

There is nothing to deploy beside the assemblies, on any runtime identifier .NET runs on.

---

## Publish

Framework-dependent, self-contained and single-file publishes need no extra step:

```bash
dotnet publish -c Release
dotnet publish -c Release -r linux-arm64 --self-contained true
```

---

## Native AOT

The module is AOT-compatible: no reflection and no dynamic code.

```bash
dotnet publish -c Release -r win-x64 -p:PublishAot=true
```

The managed codecs' `buildTransitive` targets compile their AVX2 paths in (`IlcInstructionSet=x86-64-v3`) unless you
set an instruction set yourself (see the module README). The `Pragmatic.Aot.Codecs` smoke publishes the codecs, the
operations and QR codes Native AOT and checks that no native imaging library sits next to the binary.

---

## Docker

No base image needs anything for imaging: nothing in the package calls into the C library, so a glibc image and a
musl one (Alpine) are the same to it. The smoke and the test suites run on Ubuntu and Windows; no test runs on Alpine.

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish ./src/App -c Release -o /publish

FROM mcr.microsoft.com/dotnet/runtime:10.0-bookworm-slim
WORKDIR /app
COPY --from=build /publish .
ENTRYPOINT ["dotnet", "App.dll"]
```
