using Microsoft.CodeAnalysis.Testing;
using Xunit;
using AnalyzerVerifier = Microsoft.CodeAnalysis.CSharp.Testing.CSharpAnalyzerVerifier<
    Pragmatic.Persistence.Analyzers.UpsertByLogicKeyNeedsALogicKeyAnalyzer,
    Microsoft.CodeAnalysis.Testing.DefaultVerifier>;

namespace Pragmatic.Persistence.Analyzers.Tests;

/// <summary>
///     PRAG0689: <c>UpsertByLogicKeyAsync</c> on an entity that declares no <c>[LogicKey]</c> is refused at build (#1169).
/// </summary>
/// <remarks>
///     The member is on <c>IBulkRepository&lt;T&gt;</c>, so every entity's repository has it; only one with a domain key has something to
///     match the row on. Without the diagnostic the call compiles and throws the first time it runs.
/// </remarks>
public class UpsertByLogicKeyNeedsALogicKeyAnalyzerTests
{
    private const string Stub = @"
using System;
using System.Threading;
using System.Threading.Tasks;
namespace Pragmatic.Persistence.Entity
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Property)]
    public class LogicKeyAttribute : Attribute { public LogicKeyAttribute(params string[] properties) { } }
}
namespace Pragmatic.Persistence.Repository
{
    public interface IBulkRepository<TEntity> where TEntity : class
    {
        Task<int> UpsertByLogicKeyAsync(TEntity entity, CancellationToken ct = default);
    }
}
";

    [Fact]
    public async Task OnAnEntityWithoutALogicKey_IsReported()
    {
        var test = Stub + @"
public class Reading { public int Value { get; set; } }

class Import
{
    Task Run(Pragmatic.Persistence.Repository.IBulkRepository<Reading> readings, Reading reading)
        => {|#0:readings.UpsertByLogicKeyAsync(reading)|};
}";
        await AnalyzerVerifier.VerifyAnalyzerAsync(
            test,
            AnalyzerVerifier.Diagnostic("PRAG0689").WithLocation(0).WithArguments("Reading"));
    }

    /// <summary>The control: a property marked <c>[LogicKey]</c> is a domain key to match on.</summary>
    /// <remarks>Without it, an analyzer that refused every call would pass the test above.</remarks>
    [Fact]
    public async Task OnAnEntityWithALogicKeyProperty_IsNotReported()
    {
        var test = Stub + @"
public class Amenity { [Pragmatic.Persistence.Entity.LogicKey] public string Name { get; set; } = """"; }

class Import
{
    Task Run(Pragmatic.Persistence.Repository.IBulkRepository<Amenity> amenities, Amenity amenity)
        => amenities.UpsertByLogicKeyAsync(amenity);
}";
        await AnalyzerVerifier.VerifyAnalyzerAsync(test);
    }

    /// <summary>The class form names the parts of a key the class does not declare; it is a domain key too.</summary>
    [Fact]
    public async Task OnAnEntityWithAClassLevelLogicKey_IsNotReported()
    {
        var test = Stub + @"
[Pragmatic.Persistence.Entity.LogicKey(""Code"", ""Country"")]
public class Port { public string Code { get; set; } = """"; public string Country { get; set; } = """"; }

class Import
{
    Task Run(Pragmatic.Persistence.Repository.IBulkRepository<Port> ports, Port port)
        => ports.UpsertByLogicKeyAsync(port);
}";
        await AnalyzerVerifier.VerifyAnalyzerAsync(test);
    }

    /// <summary>Called on the class that implements the interface, the entity is the interface's type argument.</summary>
    [Fact]
    public async Task OnTheImplementingClass_IsReportedToo()
    {
        var test = Stub + @"
public class Reading { public int Value { get; set; } }

public sealed class ReadingRepository : Pragmatic.Persistence.Repository.IBulkRepository<Reading>
{
    public Task<int> UpsertByLogicKeyAsync(Reading entity, CancellationToken ct = default) => Task.FromResult(0);
}

class Import
{
    Task Run(ReadingRepository readings, Reading reading)
        => {|#0:readings.UpsertByLogicKeyAsync(reading)|};
}";
        await AnalyzerVerifier.VerifyAnalyzerAsync(
            test,
            AnalyzerVerifier.Diagnostic("PRAG0689").WithLocation(0).WithArguments("Reading"));
    }

    /// <summary>In generic code the entity is not known: nothing to say about it.</summary>
    [Fact]
    public async Task OnATypeParameter_IsNotReported()
    {
        var test = Stub + @"
class Import<T> where T : class
{
    Task Run(Pragmatic.Persistence.Repository.IBulkRepository<T> rows, T row)
        => rows.UpsertByLogicKeyAsync(row);
}";
        await AnalyzerVerifier.VerifyAnalyzerAsync(test);
    }
}
