using Pragmatic.Imaging.Samples.Samples;

Console.WriteLine("=== Pragmatic.Imaging Samples ===\n");

var outputDir = Path.Combine(Path.GetTempPath(), "pragmatic-imaging-sample");
Directory.CreateDirectory(outputDir);
Console.WriteLine($"Output directory: {outputDir}\n");

QrCodeSample.Run(outputDir);
ImageInfoSample.Run(outputDir);
ResizeAndFormatSample.Run(outputDir);
FiltersSample.Run(outputDir);
CropRotateSample.Run(outputDir);
await ConverterOneLinersSample.RunAsync(outputDir);
await BatchProcessingSample.RunAsync(outputDir);
ImagingOptionsSample.Run(outputDir);
AvifTiffEncodeSample.Run(outputDir);
DependencyInjectionSample.Run(outputDir);

Console.WriteLine("\n=== All samples completed. Inspect files in the output directory. ===");
