using System.Text.Json.Serialization;

namespace CrystalReportAnalyzer.Core.Models;

/// <summary>
/// Border of a single report object: the line style of each edge plus the border colour.
/// Line styles are Crystal's <c>LineStyle</c> as text ("NoLine", "SingleLine", "DoubleLine", ...);
/// an edge reading "NoLine" has no border drawn.
/// </summary>
public class BorderModel
{
    public string LeftLineStyle { get; set; } = string.Empty;
    public string RightLineStyle { get; set; } = string.Empty;
    public string TopLineStyle { get; set; } = string.Empty;
    public string BottomLineStyle { get; set; } = string.Empty;

    /// <summary>
    /// Border colour as CSS <c>#RRGGBB</c>. Only meaningful for an edge whose line style is not
    /// "NoLine": Crystal reports <c>#000000</c> here even for objects that draw no border, so this
    /// colour alone never implies a visible border.
    /// </summary>
    public string BorderColor { get; set; } = string.Empty;

    /// <summary>
    /// True when no edge draws a line, i.e. there is nothing to render. Decided by the line styles
    /// alone, because <see cref="BorderColor"/> is always populated by Crystal and so says nothing
    /// about whether a border exists.
    /// Not serialized: it is a helper for the extractor, not exported data.
    /// </summary>
    [JsonIgnore]
    public bool IsEmpty =>
        IsNone(LeftLineStyle) && IsNone(RightLineStyle)
        && IsNone(TopLineStyle) && IsNone(BottomLineStyle);

    private static bool IsNone(string style) =>
        style.Length == 0 || style.Equals("NoLine", StringComparison.OrdinalIgnoreCase);
}
