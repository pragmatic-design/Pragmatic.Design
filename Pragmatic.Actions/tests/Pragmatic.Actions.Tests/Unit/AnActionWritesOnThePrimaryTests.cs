using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pragmatic.Actions.Abstractions;
using Pragmatic.Actions.Invoker;
using Pragmatic.Persistence.Connections;
using Pragmatic.Result;
using Pragmatic.Testing.Assertions;
using Pragmatic.Validation;
using Xunit;

namespace Pragmatic.Actions.Tests.Unit;

/// <summary>
///     A domain action, typed or void, runs on the primary even when it is invoked inside a read (#1146): what it reads it reads in order to
///     write, and a replica may not have the row yet.
/// </summary>
public sealed class AnActionWritesOnThePrimaryTests
{
    private sealed class CountAction : DomainAction<int>
    {
        public ConnectionPurpose? RanOn { get; private set; }

        public override Task<Result<int, IError>> Execute(CancellationToken ct = default)
        {
            RanOn = ConnectionRouting.Purpose;
            return Task.FromResult(Result<int, IError>.Success(1));
        }
    }

    private sealed class CountInvoker(IServiceProvider sp) : DomainActionInvoker<CountAction, int>(sp)
    {
        protected override void InjectDependencies(CountAction action) { }
    }

    private sealed class PurgeAction : VoidDomainAction
    {
        public ConnectionPurpose? RanOn { get; private set; }

        public override Task<VoidResult<IError>> Execute(CancellationToken ct = default)
        {
            RanOn = ConnectionRouting.Purpose;
            return Task.FromResult(VoidResult<IError>.Success());
        }
    }

    private sealed class PurgeInvoker(IServiceProvider sp) : VoidDomainActionInvoker<PurgeAction>(sp)
    {
        protected override void InjectDependencies(PurgeAction action) { }
    }

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(new ValidationOptions()));
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task ATypedAction_InvokedInsideARead_RunsOnThePrimary()
    {
        using var sp = Services();
        var action = new CountAction();

        using (ConnectionRouting.ForRead(primary: false))
        {
            (await new CountInvoker(sp).InvokeAsync(action)).IsSuccess.Should().BeTrue();
            ConnectionRouting.Purpose.Should().Be(ConnectionPurpose.Read, "the caller's route is back once the action returns");
        }

        action.RanOn.Should().Be(ConnectionPurpose.Write);
    }

    [Fact]
    public async Task AVoidAction_InvokedInsideARead_RunsOnThePrimary()
    {
        using var sp = Services();
        var action = new PurgeAction();

        using (ConnectionRouting.ForRead(primary: false))
            (await new PurgeInvoker(sp).InvokeAsync(action)).IsSuccess.Should().BeTrue();

        action.RanOn.Should().Be(ConnectionPurpose.Write);
    }
}
