namespace Pragmatic.Pdf;

/// <summary>Which fields a <see cref="PdfFieldLock" /> locks.</summary>
public enum PdfFieldLockAction
{
    /// <summary>Every field of the form.</summary>
    All,

    /// <summary>The fields named.</summary>
    Include,

    /// <summary>Every field but the ones named.</summary>
    Exclude,
}
