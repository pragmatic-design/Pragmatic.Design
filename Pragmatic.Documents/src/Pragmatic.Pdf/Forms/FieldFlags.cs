namespace Pragmatic.Pdf.Forms;

/// <summary>The bits of a field's <c>/Ff</c> and a widget's <c>/F</c> (ISO 32000-1 §12.7.3.1, §12.5.3) the forms code reads and writes.</summary>
internal static class FieldFlags
{
    public const int ReadOnly = 1;
    public const int Required = 1 << 1;
    public const int Multiline = 1 << 12;
    public const int Password = 1 << 13;
    public const int NoToggleToOff = 1 << 14;
    public const int Radio = 1 << 15;
    public const int PushButton = 1 << 16;
    public const int Combo = 1 << 17;
    public const int Edit = 1 << 18;
    public const int FileSelect = 1 << 20;
    public const int Comb = 1 << 24;
    public const int RichText = 1 << 25; // text fields; the same bit is "radios in unison" on a radio group

    public const int AnnotationHidden = 1 << 1;
    public const int AnnotationPrint = 1 << 2;
    public const int AnnotationNoView = 1 << 5;
}
