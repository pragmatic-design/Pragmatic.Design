namespace Pragmatic.Identity;

/// <summary>
///     The untyped <see cref="ISignInProvisioner" /> of one user type: runs that type's
///     <see cref="ISignInProvisioner{TUser}" />.
/// </summary>
/// <remarks>
///     A forwarder rather than a second registration of the generated provisioner: resolved from the same scope,
///     both names reach one instance, so the user the startup step found is the one the resolver is handed later
///     in the request.
/// </remarks>
/// <param name="provisioner">The user type's provisioner.</param>
/// <typeparam name="TUser">The <c>[PragmaticUser]</c> entity.</typeparam>
public sealed class SignInProvisioning<TUser>(ISignInProvisioner<TUser> provisioner) : ISignInProvisioner
    where TUser : class
{
    /// <inheritdoc />
    public Task ProvisionAsync(CancellationToken ct = default) => provisioner.FindOrProvisionAsync(ct);
}
