namespace CrystalReportAnalyzer.Core.Models;

/// <summary>
/// The font of a single report object. Unlike <c>ReportModel.FontsUsed</c> — a global, de-duplicated
/// list — this records which font a specific object actually uses.
/// </summary>
public class FontModel
{
    /// <summary>Font family name, e.g. "Arial". Empty when the font could not be read.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Size in points. 0 when unknown.</summary>
    public float Size { get; set; }

    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Underline { get; set; }
    public bool Strikeout { get; set; }
}
