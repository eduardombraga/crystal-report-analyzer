using System.Drawing;

namespace CrystalReportAnalyzer.Core.Models;

/// <summary>
/// Helpers that turn Crystal Reports format values into strings that are directly usable by a
/// consumer rendering the report as HTML/CSS.
/// </summary>
public static class FormatValues
{
    /// <summary>
    /// Formats a colour as CSS <c>#RRGGBB</c>, or an empty string when there is no colour at all.
    /// <para>
    /// Caveat, verified against the Crystal Reports engine: the Engine object model normalises
    /// Crystal's "no colour" (<c>crNoColor</c>) to opaque <c>White</c> (alpha 255), so an object
    /// with no fill is reported as <c>#FFFFFF</c> and is <b>indistinguishable</b> from one
    /// explicitly painted white. The same applies to <c>BorderColor</c>, reported as
    /// <c>#000000</c> on objects that draw no border at all.
    /// A consumer must therefore not treat these colours as "paint this": use the border line
    /// styles to decide whether a border is drawn, and treat a white background as "no fill"
    /// unless a conditional formula says otherwise.
    /// </para>
    /// The alpha channel is dropped: Crystal report formatting is opaque-or-nothing.
    /// </summary>
    public static string ToHex(Color color) =>
        color.A == 0 || color.IsEmpty
            ? string.Empty
            : $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
