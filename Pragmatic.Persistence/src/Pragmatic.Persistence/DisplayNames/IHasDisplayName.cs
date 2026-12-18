using Pragmatic.Internationalization.Types;

namespace Pragmatic.Persistence.DisplayNames;

/// <summary>An entity with <see cref="HasDisplayNameAttribute" />: the member the generator adds, which the database writes.</summary>
public interface IHasDisplayName
{
    /// <summary>The name, per language: written by the database from the pattern that applies to the record, never by the application.</summary>
    LocalizedString DisplayName { get; set; }
}
