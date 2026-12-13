using Pragmatic.Authorization.Delegation;
using Pragmatic.Identity;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Authorization.Tests.Delegation;

/// <summary>
///     <see cref="AmbientDelegatedUser" /> wraps the accessor every host registers, so whatever it does
///     not forward is lost for every caller. <c>ICurrentUser.Email</c> has a default of <c>null</c>: a
///     decorator that forgot it would compile and answer <c>null</c> for a token that carries an address.
/// </summary>
public class TheDecoratorForwardsTheAddressTests
{
    [Fact]
    public void TheInnerUsersAddress_IsTheEmail()
    {
        // Read through the interface, as every caller does: that is where the default lives.
        ICurrentUser user = new AmbientDelegatedUser(new FakeCurrentUser("u-1", delegation: null));

        user.Email.Should().Be("test@example.com");
    }
}
