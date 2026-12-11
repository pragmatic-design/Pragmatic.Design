using Pragmatic.Validation.Types;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     A key a write chose for a <see cref="TenantOptionsAttribute" /> member, still to be looked up in the caller's tenant: the generated
///     <c>ApplyToEntity</c> records one where the value changes, and the mutation invoker runs it before anything is saved. It answers
///     null for an active option of the set, and the refusal otherwise.
/// </summary>
/// <param name="services">The scope of the write, where the option table's repository is resolved.</param>
/// <param name="ct">Cancels the read.</param>
public delegate Task<ValidationError?> TenantOptionCheck(IServiceProvider services, CancellationToken ct);
