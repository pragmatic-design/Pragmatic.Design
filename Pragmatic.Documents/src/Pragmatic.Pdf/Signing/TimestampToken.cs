using System.Numerics;
using System.Security.Cryptography;

namespace Pragmatic.Pdf.Signing;

/// <summary>What a time-stamp token says about what it covers.</summary>
/// <param name="Time">The authority's time.</param>
/// <param name="Imprint">The hash of what was stamped, as the token carries it.</param>
/// <param name="HashAlgorithm">The algorithm of the imprint; null for one this library does not compute.</param>
/// <param name="Nonce">The request's nonce echoed, when there was one.</param>
/// <param name="SignedContent">The DER of the TSTInfo: what the authority's signature covers.</param>
internal sealed record TimestampToken(DateTimeOffset Time, byte[] Imprint, HashAlgorithmName? HashAlgorithm, BigInteger? Nonce, byte[] SignedContent);
