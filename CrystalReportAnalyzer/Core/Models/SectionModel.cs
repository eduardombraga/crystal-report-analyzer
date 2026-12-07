namespace CrystalReportAnalyzer.Core.Models;

public class SectionModel
{
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public int ObjectCount { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool SuppressIfBlank { get; set; }
    public bool NewPageBefore { get; set; }
    public bool NewPageAfter { get; set; }
    public bool ResetPageNumberAfter { get; set; }
    public bool KeepTogether { get; set; }
    public bool UnderlayFollowingSections { get; set; }
    public string SuppressFormulaText { get; set; } = string.Empty;

    /// <summary>
    /// Section background colour as CSS <c>#RRGGBB</c>; empty when none/transparent.
    /// This is the static colour only — when <see cref="BackgroundColorFormulaText"/> is set, that
    /// formula decides the colour at render time and overrides this value.
    /// </summary>
    public string BackgroundColor { get; set; } = string.Empty;

    /// <summary>
    /// Crystal source of the conditional background-colour formula, when the section has one;
    /// empty otherwise. This is what paints a row conditionally (e.g. pink vs. green per record),
    /// so a renderer must evaluate it rather than rely on <see cref="BackgroundColor"/>.
    /// </summary>
    public string BackgroundColorFormulaText { get; set; } = string.Empty;

    /// <summary>
    /// Objects placed in this section, in reading order (sorted by Top, then Left).
    /// </summary>
    public List<ReportObjectModel> Objects { get; set; } = new();
}
