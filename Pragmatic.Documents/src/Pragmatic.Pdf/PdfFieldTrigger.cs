namespace Pragmatic.Pdf;

/// <summary>What sets off a field's action (ISO 32000-1 §12.6.3): the key it is under in the field's or a widget's dictionary.</summary>
public enum PdfFieldTrigger
{
    /// <summary>The widget is clicked or activated (<c>/A</c>).</summary>
    Activate,

    /// <summary>The pointer enters the widget (<c>/E</c>).</summary>
    Enter,

    /// <summary>The pointer leaves the widget (<c>/X</c>).</summary>
    Exit,

    /// <summary>A mouse button goes down on the widget (<c>/D</c>).</summary>
    MouseDown,

    /// <summary>A mouse button comes up on the widget (<c>/U</c>).</summary>
    MouseUp,

    /// <summary>The widget takes the focus (<c>/Fo</c>).</summary>
    Focus,

    /// <summary>The widget loses the focus (<c>/Bl</c>).</summary>
    Blur,

    /// <summary>The page of the widget opens (<c>/PO</c>).</summary>
    PageOpen,

    /// <summary>The page of the widget closes (<c>/PC</c>).</summary>
    PageClose,

    /// <summary>The page of the widget becomes visible (<c>/PV</c>).</summary>
    PageVisible,

    /// <summary>The page of the widget is no longer visible (<c>/PI</c>).</summary>
    PageInvisible,

    /// <summary>A key is typed in the field, or its value is about to be committed (<c>/K</c>).</summary>
    Keystroke,

    /// <summary>The value is about to be shown (<c>/F</c>).</summary>
    Format,

    /// <summary>The value has changed and is to be checked (<c>/V</c>).</summary>
    Validate,

    /// <summary>Another field has changed and this one's value is to be computed again (<c>/C</c>).</summary>
    Calculate,
}
