using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pragmatic.Actions.Invoker;
using Pragmatic.Actions.Mutation;
using Pragmatic.Persistence.Connections;
using Pragmatic.Result;
using Pragmatic.Testing.Assertions;
using Pragmatic.Validation;
using Xunit;

namespace Pragmatic.Actions.Tests.Unit;

/// <summary>
///     A mutation runs on the primary even when it is invoked inside a read (#1146): a read endpoint or a query that calls one hands it a
///     read route, and the read connection is a replica or an account that cannot write.
/// </summary>
/// <remarks>
///     The host suite (<c>ReadsOnTheReplicaTests</c>) shows a mutation over HTTP writing the primary, but there the route was Write already:
///     only a mutation started inside a read shows the pin.
/// </remarks>
public sealed class AMutationWritesOnThePrimaryTests
{
    public sealed class Note
    {
        public string Text { get; set; } = "";
    }

    /// <summary>Records the route it ran under.</summary>
    private sealed class WriteNote : Mutation<Note>
    {
        public ConnectionPurpose? RanOn { get; private set; }

        public override Task<Result<Note, IError>> ApplyAsync(Note entity, CancellationToken ct = default)
        {
            RanOn = ConnectionRouting.Purpose;
            return Task.FromResult<Result<Note, IError>>(entity);
        }
    }

    private sealed class NoteInvoker(IServiceProvider services) : MutationInvoker<WriteNote, Note>(services)
    {
        public ConnectionPurpose? SavedOn { get; private set; }

        protected override void InjectDependencies(WriteNote mutation) { }
        protected override Task<Note?> LoadEntityAsync(WriteNote mutation, CancellationToken ct) => Task.FromResult<Note?>(null);
        protected override Note CreateEntity() => new();
        protected override MutationMode GetMode() => MutationMode.Create;
        protected override bool HasEntityId(WriteNote mutation) => false;
        protected override string? GetEntityIdString(WriteNote mutation) => null;
        protected override void PersistNew(Note entity) { }
        protected override void DeleteEntity(Note entity) { }

        protected override Task SaveChangesAsync(CancellationToken ct)
        {
            SavedOn = ConnectionRouting.Purpose;
            return Task.CompletedTask;
        }
    }

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(new ValidationOptions()));
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task InvokedInsideARead_TheMutationAppliesAndSavesOnThePrimary()
    {
        using var services = Services();
        var invoker = new NoteInvoker(services);
        var mutation = new WriteNote();

        using (ConnectionRouting.ForRead(primary: false))
        {
            ConnectionRouting.Purpose.Should().Be(ConnectionPurpose.Read, "the control: the caller's route is a read");

            var result = await invoker.InvokeAsync(mutation);

            result.IsSuccess.Should().BeTrue();
            ConnectionRouting.Purpose.Should().Be(ConnectionPurpose.Read, "the pin ends with the mutation: the caller's reads go on where they were");
        }

        mutation.RanOn.Should().Be(ConnectionPurpose.Write);
        invoker.SavedOn.Should().Be(ConnectionPurpose.Write);
    }
}
