namespace Showcase.Catalog.Entities;

/// <summary>
/// An amenity that can be offered by hotel properties (e.g. WiFi, Pool, Spa).
/// </summary>
/// <remarks>
///     <c>[Freezable]</c>: once frozen (POST /api/catalog/amenities/{id}/freeze, see <c>Amenity.Resource.cs</c>) every write to the
///     amenity is refused with 409 RECORD_FROZEN, its icon excepted, until it is unfrozen. A caller holding
///     <c>catalog.amenity.write-frozen</c> writes anyway, and the audit trail records that the freeze was bypassed.
///     <para>
///         <c>[Importable]</c>: POST /api/catalog/amenities/import takes a JSON, CSV or XLSX file and writes each row through
///         <c>CreateAmenityMutation</c>, or through <c>UpdateAmenityMutation</c> when an amenity of the row's name exists. A file of more
///         than three rows runs as a job, followed at GET /api/catalog/amenities/imports/{id}: the threshold is this low so the tests reach it.
///     </para>
/// </remarks>
[Entity]
[SoftDelete]
[Audited]
[Freezable]
[Importable<Amenities.Mutations.CreateAmenityMutation, Amenities.Mutations.UpdateAmenityMutation>(Key = nameof(Name), JobAboveRows = 3)]
[Relation.ManyToMany<Property>.WithNavigation("Properties", Inverse = "Amenities")]
[Relation.ManyToMany<RoomType, RoomTypeAmenity>.WithNavigation("RoomTypes")]
public partial class Amenity : IEntity
{
    [Required]
    [LogicKey]
    [Autocomplete]
    public string Name { get; private set; } = "";

    /// <summary>
    ///     The history keeps its old and new values for whoever holds <c>catalog.amenity.read-category-history</c>; any other reader of the
    ///     history sees that it changed, and not from what to what.
    /// </summary>
    [AuditHistory(ReadPermission = "catalog.amenity.read-category-history")]
    public AmenityCategory Category { get; private set; }

    /// <summary>The icon the catalogue shows. Still editable on a frozen amenity: a picture is not what a freeze protects.</summary>
    /// <remarks>The history records that it changed, and keeps no value: which picture it was is not worth a row of its own.</remarks>
    [EditableWhenFrozen]
    [AuditHistory(AuditValue.ChangedOnly)]
    public string IconName { get; private set; } = "";

    /// <summary>
    /// Free-form search keywords (e.g. "wifi", "wireless", "internet"). Collection of primitives —
    /// EF Core persists this as a JSON column, not a navigation. Exercises the SG primitive-collection path.
    /// </summary>
    public List<string> Keywords { get; private set; } = [];

    /// <summary>
    /// Support contact — a [ValueObject] persisted as an EF Core complex type (Support_Email /
    /// Support_Phone columns). Non-null default so existing creates that omit it remain valid.
    /// </summary>
    public ContactInfo Support { get; private set; } = new("", "");

    /// <summary>
    /// Aggregate invariant: an amenity may carry at most 20 search keywords. Enforced by the generated
    /// mutation invoker after apply and before persist — a violating mutation is rejected (422), so the
    /// invalid state never reaches the database. Exercises the SG [Invariant] feature end-to-end, with the
    /// code a client switches on, the field a form marks and the amenity's name in the sentence.
    /// </summary>
    [Invariant("The amenity {Name} cannot have more than 20 keywords",
        ErrorCode = "AMENITY_TOO_MANY_KEYWORDS", Member = nameof(Keywords), Parameters = [nameof(Name)])]
    public bool KeywordsWithinLimit() => Keywords.Count <= 20;

}
