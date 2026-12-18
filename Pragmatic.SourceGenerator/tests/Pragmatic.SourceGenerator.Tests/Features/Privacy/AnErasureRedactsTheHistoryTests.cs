using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Privacy;

/// <summary>
///     The erasure step of an <c>[Audited]</c> entity (#1137): its history keeps the values of its members, so the step redacts those of its
///     personal data there, and saves its own write inside <c>AuditHistoryScope.Erasing()</c> so that write keeps none of them either.
/// </summary>
/// <remarks>
///     Assertions are on the generated text, against the stubs <see cref="PrivacyAdapterGeneratorTests" /> uses. That the redaction happens is
///     proved on the Time off host, through an erasure request.
/// </remarks>
public class AnErasureRedactsTheHistoryTests
{
    private const string AuditedStub = """
        namespace Pragmatic.Persistence.Entity
        {
            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class AuditedAttribute : System.Attribute { }
        }
        """;

    private static string Customer(string audited) => $$"""

        namespace App
        {
            using Pragmatic.Privacy;

            [Pragmatic.Persistence.Entity.Entity]
            {{audited}}
            [DataSubject("Email")]
            public partial class Customer
            {
                public System.Guid PersistenceId { get; set; }

                [PersonalData(DataCategory.Contact, Erasure = ErasureStrategy.Pseudonymize)]
                public string Email { get; set; } = "";

                [PersonalData(DataCategory.Identity, Erasure = ErasureStrategy.Null)]
                public string FullName { get; set; } = "";

                public int Visits { get; set; }
            }
        }
        """;

    private static string? Step(string audited)
        => GeneratorTestHelper.GetGeneratedSourcesAsDictionary(GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
                PrivacyTestSources.Stubs + PrivacyTestSources.AdapterStubs + PrivacyTestSources.EntityAttributeStub + AuditedStub + Customer(audited), []))
            .Where(kv => kv.Key.Contains("CustomerErasureStep")).Select(kv => kv.Value).FirstOrDefault();

    [Fact]
    public void AnAuditedEntitysErasure_RedactsItsPersonalMembersInTheHistory_AndSavesAsAnErasure()
    {
        var step = Step("[Pragmatic.Persistence.Entity.Audited]") ?? "";

        step.Should().NotBeEmpty();
        step.Should().Contain("global::Pragmatic.Persistence.Auditing.IAuditHistoryEraser? auditHistory = null");
        step.Should().Contain("_auditHistory.RedactAsync(\"Customer\", rows.Select(static row => row.PersistenceId.ToString()).ToList(), new[] { \"Email\", \"FullName\" }, ct)");
        step.Should().Contain("using (global::Pragmatic.Persistence.Auditing.AuditHistoryScope.Erasing())");
        step.IndexOf("RedactAsync", StringComparison.Ordinal).Should().BeLessThan(step.IndexOf("ErasurePlan.Apply", StringComparison.Ordinal),
            "the history is redacted before the rows change, so a failed save leaves nothing a retry would miss");
    }

    /// <summary>The control: an entity that is not audited has no history, and its step neither asks for an eraser nor calls one.</summary>
    [Fact]
    public void AnEntityThatIsNotAudited_ErasesWithoutTheHistory()
    {
        var step = Step("") ?? "";

        step.Should().NotBeEmpty();
        step.Should().NotContain("IAuditHistoryEraser");
        step.Should().NotContain("AuditHistoryScope");
    }
}
