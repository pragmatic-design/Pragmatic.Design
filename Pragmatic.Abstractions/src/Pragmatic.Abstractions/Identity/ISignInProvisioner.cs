namespace Pragmatic.Identity;

/// <summary>
///     Makes sure the current caller has a user entity, creating it from their sign-in when they have none.
/// </summary>
/// <remarks>
///     What the startup step runs once per authenticated request, one per user type that implements
///     <see cref="IProvisionedOnSignIn{TSelf}" />, without knowing those types: each is a
///     <see cref="SignInProvisioning{TUser}" /> over the user's <see cref="ISignInProvisioner{TUser}" />.
/// </remarks>
public interface ISignInProvisioner
{
    /// <summary>Finds the current caller's user, creating it when there is none.</summary>
    /// <param name="ct">Cancels the read and the write.</param>
    Task ProvisionAsync(CancellationToken ct = default);
}
