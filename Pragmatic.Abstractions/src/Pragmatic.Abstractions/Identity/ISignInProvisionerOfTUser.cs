namespace Pragmatic.Identity;

/// <summary>
///     Finds the current caller's <typeparamref name="TUser" />, creating it from their sign-in when there is none.
/// </summary>
/// <remarks>
///     Generated as <c>{User}.SignInProvisioner</c> for a user that implements
///     <see cref="IProvisionedOnSignIn{TSelf}" />, and scoped: the user it finds is kept for the request, so the
///     startup step and the resolver read the store once between them.
/// </remarks>
/// <typeparam name="TUser">The <c>[PragmaticUser]</c> entity.</typeparam>
public interface ISignInProvisioner<TUser>
    where TUser : class
{
    /// <summary>
    ///     The current caller's user, created when there was none; null when the caller is anonymous or their
    ///     authentication gave no external identity key.
    /// </summary>
    /// <param name="ct">Cancels the read and the write.</param>
    Task<TUser?> FindOrProvisionAsync(CancellationToken ct = default);
}
