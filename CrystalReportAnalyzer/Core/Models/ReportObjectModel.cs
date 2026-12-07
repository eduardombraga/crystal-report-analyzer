namespace CrystalReportAnalyzer.Core.Models;

/// <summary>
/// A single drawable object inside a section (field, text, line, box, subreport, ...).
/// Positions are in twips, as reported by Crystal Reports (1440 twips = 1 inch).
/// </summary>
public class ReportObjectModel
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Crystal's <c>ReportObjectKind</c> as text: FieldObject, TextObject, LineObject, ...</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Literal text of a text object; empty for every other kind.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>For field objects: <c>{Table.Column}</c> or <c>{@Formula}</c>; empty otherwise.</summary>
    public string DataSource { get; set; } = string.Empty;

    public int Top { get; set; }
    public int Left { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }

    /// <summary>Object-level suppression, independent of the section's own suppress flag.</summary>
    public bool Suppress { get; set; }

    /// <summary>True when the object grows vertically to fit its content (fields and text objects).</summary>
    public bool CanGrow { get; set; }

    /// <summary>Name of the referenced subreport, for subreport objects; empty otherwise.</summary>
    public string SubreportName { get; set; } = string.Empty;

    /// <summary>
    /// Font of this object, for the kinds that have one (text and field objects); null otherwise.
    /// </summary>
    public FontModel? Font { get; set; }

    /// <summary>
    /// Horizontal text alignment as Crystal's <c>Alignment</c> in text form ("LeftAlign",
    /// "HorizontalCenterAlign", "RightAlign", "Justified", ...); empty when not applicable.
    /// </summary>
    public string HorizontalAlignment { get; set; } = string.Empty;

    /// <summary>Font/foreground colour as CSS <c>#RRGGBB</c>; empty when unset.</summary>
    public string FontColor { get; set; } = string.Empty;

    /// <summary>Object background colour as CSS <c>#RRGGBB</c>; empty when none/transparent.</summary>
    public string BackgroundColor { get; set; } = string.Empty;

    /// <summary>Border styling; null when the object has no border information.</summary>
    public BorderModel? Border { get; set; }

    /// <summary>
    /// Conditional formatting formulas on this object, keyed by the Crystal property they drive
    /// (e.g. "BackgroundColor", "FontColor", "EnableSuppress"), with the Crystal formula source as
    /// the value. Empty when the object has none.
    /// A conditional formula overrides the corresponding static value at render time, so a renderer
    /// must evaluate it rather than trust <see cref="BackgroundColor"/>/<see cref="FontColor"/>:
    /// row-level colour banding is usually expressed here, per object, not on the section.
    /// </summary>
    public Dictionary<string, string> ConditionalFormulas { get; set; } = new();
}
