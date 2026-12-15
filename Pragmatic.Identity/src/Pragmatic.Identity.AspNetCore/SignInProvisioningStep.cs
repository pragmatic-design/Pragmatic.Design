using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Composition.Abstractions;

namespace Pragmatic.Identity;

/// <summary>
///     Runs every registered <see cref="ISignInProvisioner" /> on an authenticated request, so a caller signed in
///     by an external identity provider has their user entity from their first request on.
/// </summary>
/// <remarks>
///     <para>
///         Order 93: after authentication (91) and tenant resolution (92), since the user is written in the
///         caller's tenant. The culture step shares the order, and does not depend on which of the two runs first:
///         it reads the user through the generated resolver, which provisions too.
///     </para>
///     <para>
///         Registered with the identity services and added to the pipeline only when a provisioner is registered,
///         which is when a <c>[PragmaticUser]</c> implements <see cref="IProvisionedOnSignIn{TSelf}" />: an
///         application without one gets no middleware.
///     </para>
/// </remarks>
public sealed class SignInProvisioningStep : IStartupStep
{
    /// <inheritdoc />
    public int Order => 93;

    /// <inheritdoc />
    public void ConfigurePipeline(IApplicationBuilder app)
    {
        if (app.ApplicationServices.GetService<IServiceProviderIsService>() is not { } services
            || !services.IsService(typeof(ISignInProvisioner)))
            return;

        app.Use(async (context, next) =>
        {
            if (context.User.Identity?.IsAuthenticated == true)
            {
                foreach (var provisioner in context.RequestServices.GetServices<ISignInProvisioner>())
                    await provisioner.ProvisionAsync(context.RequestAborted).ConfigureAwait(false);
            }

            await next(context).ConfigureAwait(false);
        });
    }
}
