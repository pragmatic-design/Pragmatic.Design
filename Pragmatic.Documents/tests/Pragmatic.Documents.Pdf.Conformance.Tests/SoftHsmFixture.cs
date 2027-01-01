using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using Pragmatic.Pdf.Tests.Signing;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     A SoftHSM token in a container built from <c>SoftHsm/Dockerfile</c>, holding an RSA key made inside it and a certificate
///     for that key issued by the test's authority, with this suite's output mounted read-only so the PKCS#11 sample runs next
///     to the token. No network. Without Docker the suite fails: it exists to run against a real token.
/// </summary>
public sealed class SoftHsmFixture : IAsyncLifetime
{
    public const string Image = "pragmatic/softhsm:2.6.1";
    public const string Module = "/usr/lib/softhsm/libsofthsm2.so";
    public const string Token = "pragmatic";
    public const string KeyLabel = "signer";
    public const string Pin = "4711";

    private const string Sample = "/suite/Pragmatic.Documents.Pdf.Pkcs11.Samples.dll";

    private IFutureDockerImage? _image;
    private IContainer? _container;
    private int _files;

    /// <summary>The authority that issued the token's certificate.</summary>
    public X509Certificate2 Root { get; } = TestPki.Root("CN=SoftHSM Test Root, O=Pragmatic");

    /// <summary>The certificate stored in the token, for the key the token made; this process never had the private key.</summary>
    public X509Certificate2 Certificate { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _image = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(Path.Combine(AppContext.BaseDirectory, "SoftHsm"))
            .WithDockerfile("Dockerfile")
            .WithName(Image)
            .Build();
        await _image.CreateAsync();
        _container = new ContainerBuilder(_image)
            .WithBindMount(AppContext.BaseDirectory, "/suite", AccessMode.ReadOnly)
            .WithCreateParameterModifier(parameters => (parameters.HostConfig ??= new()).NetworkMode = "none")
            .Build();
        await _container.StartAsync();

        await RunAsync(["softhsm2-util", "--init-token", "--free", "--label", Token, "--pin", Pin, "--so-pin", "27182818"]);
        await ToolAsync("--login", "--pin", Pin, "--keypairgen", "--key-type", "rsa:2048", "--label", KeyLabel, "--id", "01");
        await ToolAsync("--read-object", "--type", "pubkey", "--label", KeyLabel, "-o", "/data/signer.pub");

        // The token gives out the public key as a SubjectPublicKeyInfo; the authority certifies it as any request.
        var publicKey = PublicKey.CreateFromSubjectPublicKeyInfo(await _container.ReadFileAsync("/data/signer.pub"), out _);
        var request = new CertificateRequest(new X500DistinguishedName("CN=SoftHSM Test Signer, O=Pragmatic"), publicKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        Certificate = request.Create(Root, TestPki.LongAgo, TestPki.FarAhead, RandomNumberGenerator.GetBytes(9));
        await _container.CopyAsync(Certificate.RawData, "/data/signer.der");
        await ToolAsync("--login", "--pin", Pin, "--write-object", "/data/signer.der", "--type", "cert", "--label", KeyLabel, "--id", "01");
    }

    /// <summary>What <c>pkcs11-tool --list-objects</c> says of the token's objects, after logging in.</summary>
    public async Task<string> ListObjectsAsync()
        => (await ToolAsync("--login", "--pin", Pin, "--list-objects")).Stdout;

    /// <summary>
    ///     Runs the PKCS#11 sample in the container on <paramref name="pdf" /> with <paramref name="keyLabel" /> and
    ///     <paramref name="pin" />: its exit code, what it wrote to the error stream, and the signed file when it wrote one.
    /// </summary>
    public async Task<(long? ExitCode, string Error, byte[]? Signed)> SignAsync(byte[] pdf, string keyLabel, string pin)
    {
        var container = _container ?? throw new InvalidOperationException("The SoftHSM container did not start.");
        var name = "/data/sign-" + Interlocked.Increment(ref _files);
        await container.CopyAsync(pdf, name + ".pdf");
        // The PIN goes in the environment, as the sample asks: exec has no environment of its own, so env sets it.
        var result = await container.ExecAsync(["env", "PKCS11_PIN=" + pin, "dotnet", Sample, Module, Token, keyLabel, name + ".pdf", name + "-signed.pdf"]);
        var written = await container.ExecAsync(["test", "-f", name + "-signed.pdf"]);
        return (result.ExitCode, result.Stderr, written.ExitCode == 0 ? await container.ReadFileAsync(name + "-signed.pdf") : null);
    }

    private Task<ExecResult> ToolAsync(params string[] arguments)
        => RunAsync(["pkcs11-tool", "--module", Module, "--token-label", Token, .. arguments]);

    private async Task<ExecResult> RunAsync(IList<string> command)
    {
        var container = _container ?? throw new InvalidOperationException("The SoftHSM container did not start.");
        var result = await container.ExecAsync(command);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"{command[0]} failed (exit {result.ExitCode}): {result.Stderr}{result.Stdout}");
        return result;
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
        if (_image is not null)
            await _image.DisposeAsync();
        Certificate?.Dispose();
        Root.Dispose();
    }
}
