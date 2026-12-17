using System.Collections;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Pragmatic.Mapping.Attributes;
using Pragmatic.Persistence.Query;
using Pragmatic.SourceGen.Testing;
using Pragmatic.SourceGenerator;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Generator;

/// <summary>
///     A text <c>[Filter(MapTo)]</c> on a <c>[Query]</c> over a nullable member (#1181): a row whose member is null is not matched, and the
///     generated <c>Apply</c> does not throw on it.
/// </summary>
/// <remarks>
///     A provider translates <c>e.Notes.Contains(v)</c> to SQL, where a null column simply does not match; the same expression run over objects
///     dereferences the null. The generated <c>Apply</c> is run over rows here, as in <see cref="ADefaultSortComesAfterTheCallersTests" />.
/// </remarks>
public class AFilterOverANullableTextSkipsANullRowTests
{
    private const string Source = """
        #nullable enable
        using Pragmatic.Mapping.Attributes;
        using Pragmatic.Persistence.Query;
        using Pragmatic.Persistence.Query.Attributes;

        namespace TestApp;

        public class Order
        {
            public string Code { get; set; } = "";
            public string? Notes { get; set; }
        }

        [MapFrom<Order>]
        [GenerateProjection]
        public partial class OrderDto
        {
            public string Code { get; set; } = "";
        }

        [Query<Order, OrderDto>]
        public partial class FindOrdersQuery
        {
            [Filter(MapTo = nameof(Order.Notes))]
            public string? Remark { get; init; }
        }
        """;

    private static readonly (string Code, string? Notes)[] Rows = [("A", "a red car"), ("B", null), ("C", "blue")];

    private static readonly Lazy<Assembly> Compiled = new(Compile);

    [Fact]
    public void ARowWhoseMemberIsNull_IsNotMatched_AndDoesNotThrow()
        => Codes(remark: "car").Should().Equal("A");

    /// <summary>The control: with no value the filter is not applied, and every row reads.</summary>
    [Fact]
    public void WithNoValue_EveryRowReads()
        => Codes(remark: null).Should().Equal("A", "B", "C");

    /// <remarks>
    ///     The reflection is the test harness's, not the framework's: the types being exercised exist only inside the compilation the generator
    ///     just produced.
    /// </remarks>
    private static List<string> Codes(string? remark)
    {
        var assembly = Compiled.Value;
        var order = assembly.GetType("TestApp.Order")!;
        var queryType = assembly.GetType("TestApp.FindOrdersQuery")!;

        var query = Activator.CreateInstance(queryType)!;
        queryType.GetProperty("Remark")!.SetValue(query, remark);

        var rows = Array.CreateInstance(order, Rows.Length);
        for (var i = 0; i < Rows.Length; i++)
        {
            var row = Activator.CreateInstance(order)!;
            order.GetProperty("Code")!.SetValue(row, Rows[i].Code);
            order.GetProperty("Notes")!.SetValue(row, Rows[i].Notes);
            rows.SetValue(row, i);
        }

        var queryable = typeof(Queryable).GetMethods()
            .First(m => m.Name == nameof(Queryable.AsQueryable) && m.IsGenericMethod)
            .MakeGenericMethod(order)
            .Invoke(null, [rows])!;
        var applied = (IEnumerable)queryType.GetMethod("Apply")!.Invoke(query, [queryable])!;

        return [.. applied.Cast<object>().Select(o => (string)order.GetProperty("Code")!.GetValue(o)!)];
    }

    private static Assembly Compile()
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source,
        [
            GeneratorTestHelper.FromType<PragmaticDbContextAttribute>(),
            GeneratorTestHelper.FromType<MapFromAttribute<object>>(),
            GeneratorTestHelper.FromType<FilterOperator>(),
            GeneratorTestHelper.FromTypeAssembly(typeof(Ensure.Ensure)),
            GeneratorTestHelper.FromType<Result.IError>(),
            GeneratorTestHelper.FromTypeAssembly(typeof(Result.Result<,>)),
            GeneratorTestHelper.FromType<Actions.Invoker.QueryInvoker<object>>(),
            GeneratorTestHelper.FromType<Microsoft.Extensions.DependencyInjection.IServiceCollection>(),
            GeneratorTestHelper.FromType<Specification.Specification<object>>(),
            GeneratorTestHelper.FromType<Microsoft.EntityFrameworkCore.DbContext>(),
            GeneratorTestHelper.FromTypeAssembly(typeof(System.ComponentModel.IListSource)),
            GeneratorTestHelper.FromTypeAssembly(typeof(Queryable)),
            GeneratorTestHelper.FromTypeAssembly(typeof(System.Linq.Expressions.Expression)),
        ]);

        using var stream = new MemoryStream();
        var emit = result.OutputCompilation.Emit(stream);
        emit.Success.Should().BeTrue(string.Join("; ", emit.Diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())));

        return Assembly.Load(stream.ToArray());
    }
}
