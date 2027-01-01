using System.Security.Cryptography.X509Certificates;
using Net.Pkcs11Interop.Common;
using Net.Pkcs11Interop.HighLevelAPI;
using Pragmatic.Pdf;
using Pragmatic.Result;

namespace Pragmatic.Documents.Pdf.Pkcs11.Samples;

/// <summary>
///     A signing key held in a PKCS#11 token (an HSM, a smart card, SoftHSM), behind <see cref="IPdfSignatureProvider" />. The
///     private key never leaves the token: the library hands it a SHA-256 hash and the token answers with the signature. The
///     certificate is read from the token too, as the object of the same label.
/// </summary>
public sealed class Pkcs11SignatureProvider : IPdfSignatureProvider, IDisposable
{
    // The DER prefix of a SHA-256 DigestInfo: CKM_RSA_PKCS pads what it is given and does not hash, so PKCS#1 v1.5 needs
    // the algorithm named in front of the hash (RFC 8017, section 9.2, note 1).
    private static readonly byte[] Sha256DigestInfo =
        [0x30, 0x31, 0x30, 0x0d, 0x06, 0x09, 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x02, 0x01, 0x05, 0x00, 0x04, 0x20];

    private readonly IPkcs11Library _library;
    private readonly ISession _session;
    private readonly IObjectHandle _key;
    private readonly IMechanism _mechanism;
    private readonly bool _rsa;

    private Pkcs11SignatureProvider(IPkcs11Library library, ISession session, IObjectHandle key, IMechanism mechanism, bool rsa,
        X509Certificate2 certificate)
    {
        _library = library;
        _session = session;
        _key = key;
        _mechanism = mechanism;
        _rsa = rsa;
        Certificate = certificate;
    }

    /// <inheritdoc />
    public X509Certificate2 Certificate { get; }

    /// <summary>
    ///     Logs in to the token labelled <paramref name="tokenLabel" /> through the PKCS#11 module at <paramref name="modulePath" />
    ///     and finds the private key and the certificate labelled <paramref name="keyLabel" />.
    /// </summary>
    public static Result<Pkcs11SignatureProvider, Pkcs11Error> Open(string modulePath, string tokenLabel, string keyLabel, string pin)
    {
        var factories = new Pkcs11InteropFactories();
        IPkcs11Library? library = null;
        ISession? session = null;
        try
        {
            library = factories.Pkcs11LibraryFactory.LoadPkcs11Library(factories, modulePath, AppType.MultiThreaded);
            var slot = library.GetSlotList(SlotsType.WithTokenPresent).FirstOrDefault(s => s.GetTokenInfo().Label == tokenLabel);
            if (slot is null)
                return Fail($"No token is labelled '{tokenLabel}'.");

            session = slot.OpenSession(SessionType.ReadOnly);
            session.Login(CKU.CKU_USER, pin);

            var key = Find(session, factories, CKO.CKO_PRIVATE_KEY, keyLabel);
            if (key is null)
                return Fail($"No private key is labelled '{keyLabel}' on token '{tokenLabel}'.");
            var certificateObject = Find(session, factories, CKO.CKO_CERTIFICATE, keyLabel);
            if (certificateObject is null)
                return Fail($"No certificate is labelled '{keyLabel}' on token '{tokenLabel}'.");

            var keyType = (CKK)session.GetAttributeValue(key, [CKA.CKA_KEY_TYPE])[0].GetValueAsUlong();
            var rsa = keyType == CKK.CKK_RSA;
            if (!rsa && keyType != CKK.CKK_EC)
                return Fail($"The key '{keyLabel}' is {keyType}; only RSA and EC keys sign a PDF.");

            var der = session.GetAttributeValue(certificateObject, [CKA.CKA_VALUE])[0].GetValueAsByteArray();
            var mechanism = factories.MechanismFactory.Create(rsa ? CKM.CKM_RSA_PKCS : CKM.CKM_ECDSA);
            var provider = new Pkcs11SignatureProvider(library, session, key, mechanism, rsa, X509CertificateLoader.LoadCertificate(der));
            library = null;
            session = null;
            return provider;
        }
        catch (Pkcs11Exception failure)
        {
            // The token's answer is the caller's to act on (a wrong PIN, a locked token), so it becomes the error value.
            return Fail($"{failure.Method} returned {failure.RV}.");
        }
        finally
        {
            session?.Dispose();
            library?.Dispose();
        }
    }

    /// <inheritdoc />
    public byte[] SignHash(byte[] hash)
    {
        ArgumentNullException.ThrowIfNull(hash);
        // ECDSA signs the hash as it is and answers r ‖ s, which the library accepts; RSA needs the DigestInfo around it.
        return _session.Sign(_mechanism, _key, _rsa ? [.. Sha256DigestInfo, .. hash] : hash);
    }

    public void Dispose()
    {
        _session.Logout();
        _session.Dispose();
        _library.Dispose();
        Certificate.Dispose();
    }

    private static IObjectHandle? Find(ISession session, Pkcs11InteropFactories factories, CKO kind, string label)
        => session.FindAllObjects(
        [
            factories.ObjectAttributeFactory.Create(CKA.CKA_CLASS, kind),
            factories.ObjectAttributeFactory.Create(CKA.CKA_LABEL, label),
        ]).FirstOrDefault();

    private static Pkcs11Error Fail(string reason) => new() { Reason = reason };
}
