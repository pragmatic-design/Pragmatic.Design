namespace Pragmatic.Identity;

/// <summary>
///     What a token from an external identity provider says about the caller: what a user entity is created
///     from on the caller's first request, and refreshed from on later ones.
/// </summary>
/// <remarks>
///     Read off <see cref="ICurrentUser" />, so it holds what the host's authentication put there: the claim
///     types are the ones <c>IdentityOptions</c> names, after the scheme's own mapping.
/// </remarks>
/// <param name="IdentityKey">
///     The key the user is found by, <see cref="ExternalIdentityKey.Compose" /> of the issuer and the subject:
///     the value the user's match property holds once it exists.
/// </param>
/// <param name="Issuer">The token's issuer.</param>
/// <param name="Subject">The subject the issuer gave the caller.</param>
/// <param name="Email">The caller's e-mail address, when the token carries one.</param>
/// <param name="DisplayName">The caller's name, when the token carries one.</param>
/// <param name="Claims">Every claim of the token, by claim type.</param>
public sealed record ExternalSignIn(
    string IdentityKey,
    string? Issuer,
    string? Subject,
    string? Email,
    string? DisplayName,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Claims)
{
    /// <summary>
    ///     The sign-in of <paramref name="user" />, or null when there is none to provision from: the caller is
    ///     anonymous, or the authentication gave no external identity key.
    /// </summary>
    /// <param name="user">The current user.</param>
    public static ExternalSignIn? Of(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (!user.IsAuthenticated || user.Authentication.ExternalIdentityKey is not { Length: > 0 } key)
            return null;

        return new ExternalSignIn(
            key,
            user.Authentication.Issuer,
            user.Authentication.Subject,
            user.Email,
            user.DisplayName,
            user.Claims);
    }
}
