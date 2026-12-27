namespace Pragmatic.Pdf;

/// <summary>The kind of a form field (ISO 32000-1 §12.7.4): what it holds and how a viewer lets a person change it.</summary>
public enum PdfFieldType
{
    /// <summary>A field type the file names that is none of the others, or none at all.</summary>
    Unknown,

    /// <summary>A text box, of one line or several.</summary>
    Text,

    /// <summary>A box that is on or off.</summary>
    CheckBox,

    /// <summary>A group of buttons of which at most one is on.</summary>
    RadioButton,

    /// <summary>A drop-down list, which may also take text typed in.</summary>
    ComboBox,

    /// <summary>A list of choices shown open.</summary>
    ListBox,

    /// <summary>A button that runs an action and holds no value.</summary>
    PushButton,

    /// <summary>A place for a digital signature.</summary>
    Signature,
}
