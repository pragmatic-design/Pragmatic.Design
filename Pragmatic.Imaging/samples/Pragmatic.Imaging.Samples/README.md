# Pragmatic.Imaging.Samples

Runnable samples for [Pragmatic.Imaging](../..).

> ⚠️ **Preview** — samples illustrate the module's intended usage. APIs may change between preview versions.

## Entrypoint

Console application. Prints scenario output to stdout and exits.

## How to run

From the repo root:

```bash
dotnet run --project Pragmatic.Imaging/samples/Pragmatic.Imaging.Samples/Pragmatic.Imaging.Samples.csproj
```

## Prerequisites

- .NET 10 SDK (see `global.json`)
## External dependencies

Every format the samples read and write, every operation and QR codes run on the managed engine and
need nothing else. The package also ships a Rust native library (`pragmatic_imaging_native`), for
**win-x64**, **linux-x64** (glibc) and **osx-arm64**, which only a file the managed engine does not
recognise reaches; no sample loads one.

Output files land under `%TEMP%/pragmatic-imaging-sample/` on Windows
(`/tmp/pragmatic-imaging-sample/` on Linux).
The path is printed on startup. 16 output files are produced:
QR codes, info probes, resized/reformatted images, filtered variants, and
cropped/rotated/flipped transforms.

## Scenarios

- `CropRotateSample`
- `FiltersSample`
- `ImageInfoSample`
- `QrCodeSample`
- `ResizeAndFormatSample`

## Related

- Module: [Pragmatic.Imaging](../..)
- Documentation: https://www.pragmaticdesign.net/docs/modules/imaging/
- Source: `Pragmatic.Imaging/src/Pragmatic.Imaging/`
