using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;

namespace Pragmatic.Persistence.EFCore.Query;

/// <summary>Registers <see cref="OptionLabelTranslatorPlugin" /> in the context's internal services (<c>UseOptionLabels()</c>).</summary>
internal sealed class OptionLabelsOptionsExtension : IDbContextOptionsExtension
{
    public DbContextOptionsExtensionInfo Info => new ExtensionInfo(this);

    public void ApplyServices(IServiceCollection services)
        => new EntityFrameworkRelationalServicesBuilder(services).TryAdd<IMethodCallTranslatorPlugin, OptionLabelTranslatorPlugin>();

    public void Validate(IDbContextOptions options)
    {
        // Nothing to validate: the extension has no options.
    }

    private sealed class ExtensionInfo(IDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "PragmaticOptionLabels ";

        // The services do not vary: every context with the extension shares them.
        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) => debugInfo["PragmaticOptionLabels"] = "1";
    }
}
