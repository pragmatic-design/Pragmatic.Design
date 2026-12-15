namespace Pragmatic.Identity;

/// <summary>
///     A <c>[PragmaticUser]</c> entity created on the caller's first request, from the token an external identity
///     provider issued, instead of by an administrator or a registration.
/// </summary>
/// <remarks>
///     <para>
///         Implementing it is the opt-in. The generator then writes <c>{User}.SignInProvisioner</c>, which finds
///         the user by its match property and, when there is none, creates one with <see cref="Provision" /> and
///         saves it through the boundary's unit of work. The generated resolver goes through it, and a startup
///         step runs it once per authenticated request, after the tenant is resolved.
///     </para>
///     <para>
///         The generator also adds a unique index on the match column, so two first requests for one subject
///         cannot write two users: the second insert is refused, its row forgotten, and the first one read
///         again.
///     </para>
///     <para>
///         The match has to be the external identity key (<c>MatchClaim = "sub"</c>, the default, and a match
///         property named <c>ExternalIdentityKey</c>), because that is the key a sign-in carries:
///         <c>PRAG1017</c> says so otherwise.
///     </para>
/// </remarks>
/// <typeparam name="TSelf">The user entity itself.</typeparam>
public interface IProvisionedOnSignIn<TSelf>
    where TSelf : class, IProvisionedOnSignIn<TSelf>
{
    /// <summary>
    ///     A new user for <paramref name="signIn" />, whose match property holds
    ///     <see cref="ExternalSignIn.IdentityKey" />.
    /// </summary>
    /// <param name="signIn">What the token says about the caller.</param>
    static abstract TSelf Provision(ExternalSignIn signIn);

    /// <summary>
    ///     Brings an existing user up to date with <paramref name="signIn" />, and says whether anything changed:
    ///     the user is saved only then.
    /// </summary>
    /// <remarks>Called on the user's first resolution in each request. The default changes nothing.</remarks>
    /// <param name="signIn">What the token says about the caller.</param>
    bool Refresh(ExternalSignIn signIn) => false;
}
