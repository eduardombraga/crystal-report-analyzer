using CrystalDecisions.CrystalReports.Engine;
using CrystalReportAnalyzer.Core.Models;
using RasArea = CrystalDecisions.ReportAppServer.ReportDefModel.Area;
using RasSection = CrystalDecisions.ReportAppServer.ReportDefModel.Section;
using RasConditionFormulas = CrystalDecisions.ReportAppServer.ReportDefModel.ISCRSectionAreaFormatConditionFormulas;
using CrSectionAreaFormatConditionFormulaTypeEnum = CrystalDecisions.ReportAppServer.ReportDefModel.CrSectionAreaFormatConditionFormulaTypeEnum;
using RasReportObject = CrystalDecisions.ReportAppServer.ReportDefModel.ReportObject;
using RasFieldObject = CrystalDecisions.ReportAppServer.ReportDefModel.FieldObject;
using RasTextObject = CrystalDecisions.ReportAppServer.ReportDefModel.TextObject;
using CrObjectFormatConditionFormulaTypeEnum = CrystalDecisions.ReportAppServer.ReportDefModel.CrObjectFormatConditionFormulaTypeEnum;
using CrBorderConditionFormulaTypeEnum = CrystalDecisions.ReportAppServer.ReportDefModel.CrBorderConditionFormulaTypeEnum;
using CrFontColorConditionFormulaTypeEnum = CrystalDecisions.ReportAppServer.ReportDefModel.CrFontColorConditionFormulaTypeEnum;

namespace CrystalReportAnalyzer.Extractors;

public static class SectionExtractor
{
    public static List<SectionModel> Extract(ReportDocument doc)
    {
        // Pass 1: read everything from the Engine object model (doc.ReportDefinition.Sections)
        // first, without touching RAS. Accessing doc.ReportClientDocument (needed for the suppress
        // conditional formula) invalidates previously-obtained Engine Section COM references, so any
        // Engine property access on a Section must happen strictly before RAS is touched at all.
        var sections = new List<SectionModel>();

        foreach (Section section in doc.ReportDefinition.Sections)
        {
            sections.Add(new SectionModel
            {
                Name                       = section.Name,
                Kind                       = section.Kind.ToString(),
                ObjectCount                = section.ReportObjects.Count,
                IsVisible                  = TryGetBool(section, s => !s.SectionFormat.EnableSuppress, defaultValue: true),
                SuppressIfBlank            = TryGetBool(section, s => s.SectionFormat.EnableSuppressIfBlank, defaultValue: false),
                NewPageBefore              = TryGetBool(section, s => s.SectionFormat.EnableNewPageBefore, defaultValue: false),
                NewPageAfter               = TryGetBool(section, s => s.SectionFormat.EnableNewPageAfter, defaultValue: false),
                ResetPageNumberAfter       = TryGetBool(section, s => s.SectionFormat.EnableResetPageNumberAfter, defaultValue: false),
                KeepTogether               = TryGetBool(section, s => s.SectionFormat.EnableKeepTogether, defaultValue: false),
                UnderlayFollowingSections  = TryGetBool(section, s => s.SectionFormat.EnableUnderlaySection, defaultValue: false),
                BackgroundColor            = TryGet(() => FormatValues.ToHex(section.SectionFormat.BackgroundColor),
                                                    defaultValue: string.Empty),
                Objects                    = ExtractObjects(section),
            });
        }

        // Pass 2: now that no Engine Section references are needed anymore, touch RAS exactly once
        // to build the conditional-formula lookups, then apply them to the already-built models.
        // Every conditional formula — section-level and object-level — comes from this one
        // traversal: RAS must be entered only once, so a pass per formula kind is deliberately
        // avoided.
        var conditionalFormulas = TryGetConditionalFormulas(doc);
        foreach (var section in sections)
        {
            if (conditionalFormulas.Sections.TryGetValue(section.Name, out var formulas))
            {
                section.SuppressFormulaText        = formulas.Suppress;
                section.BackgroundColorFormulaText = formulas.BackgroundColor;
            }

            foreach (var obj in section.Objects)
            {
                if (conditionalFormulas.Objects.TryGetValue((section.Name, obj.Name), out var objFormulas))
                    obj.ConditionalFormulas = objFormulas;
            }
        }

        return sections;
    }

    /// <summary>
    /// Reads every drawable object of a section, sorted into reading order (top, then left).
    /// Engine-only — must stay inside pass 1, before RAS is touched.
    /// </summary>
    private static List<ReportObjectModel> ExtractObjects(Section section)
    {
        var objects = new List<ReportObjectModel>();

        foreach (ReportObject reportObject in section.ReportObjects)
        {
            var model = new ReportObjectModel
            {
                Name     = reportObject.Name,
                Kind     = reportObject.Kind.ToString(),
                Top      = reportObject.Top,
                Left     = reportObject.Left,
                Width    = reportObject.Width,
                Height   = reportObject.Height,
                Suppress = TryGet(() => reportObject.ObjectFormat.EnableSuppress, defaultValue: false),
            };

            // Visual formatting shared by every object kind. Border carries its own background
            // colour in Crystal's model, which is where an object's fill actually lives, and
            // horizontal alignment lives on ObjectFormat rather than on the concrete object types.
            model.Border              = ExtractBorder(reportObject);
            model.BackgroundColor     = TryGet(() => FormatValues.ToHex(reportObject.Border.BackgroundColor),
                                               defaultValue: string.Empty);
            model.HorizontalAlignment = TryGet(() => reportObject.ObjectFormat.HorizontalAlignment.ToString(),
                                               defaultValue: string.Empty);

            // Kind-specific extras. Each report object type exposes a different subset of
            // properties, and a malformed/unsupported object can throw on access, so every
            // read is individually guarded.
            switch (reportObject)
            {
                case TextObject textObject:
                    model.Text      = TryGet(() => textObject.Text, defaultValue: string.Empty);
                    model.CanGrow   = TryGet(() => textObject.ObjectFormat.EnableCanGrow, defaultValue: false);
                    model.Font      = ExtractFont(() => textObject.Font);
                    model.FontColor = TryGet(() => FormatValues.ToHex(textObject.Color),
                                             defaultValue: string.Empty);
                    break;

                case FieldObject fieldObject:
                    // FormulaName is Crystal's own notation: "{Table.Column}" or "{@Formula}",
                    // which is exactly what links an object back to the exported formulas.
                    model.DataSource = TryGet(() => fieldObject.DataSource?.FormulaName ?? string.Empty,
                                              defaultValue: string.Empty);
                    model.CanGrow    = TryGet(() => fieldObject.ObjectFormat.EnableCanGrow, defaultValue: false);
                    model.Font       = ExtractFont(() => fieldObject.Font);
                    model.FontColor  = TryGet(() => FormatValues.ToHex(fieldObject.Color),
                                              defaultValue: string.Empty);
                    break;

                case SubreportObject subreportObject:
                    model.SubreportName = TryGet(() => subreportObject.SubreportName, defaultValue: string.Empty);
                    break;
            }

            objects.Add(model);
        }

        return objects
            .OrderBy(o => o.Top)
            .ThenBy(o => o.Left)
            .ToList();
    }

    /// <summary>
    /// Reads an object's font into a <see cref="FontModel"/>. Returns null when the font cannot be
    /// read at all; individual attributes are read one by one so a single failing attribute does not
    /// discard the rest.
    /// </summary>
    private static FontModel? ExtractFont(Func<System.Drawing.Font?> getter)
    {
        var font = TryGet<System.Drawing.Font?>(getter, defaultValue: null);
        if (font is null) return null;

        return new FontModel
        {
            Name      = TryGet(() => font.Name, defaultValue: string.Empty),
            Size      = TryGet(() => font.Size, defaultValue: 0f),
            Bold      = TryGet(() => font.Bold, defaultValue: false),
            Italic    = TryGet(() => font.Italic, defaultValue: false),
            Underline = TryGet(() => font.Underline, defaultValue: false),
            Strikeout = TryGet(() => font.Strikeout, defaultValue: false),
        };
    }

    /// <summary>
    /// Reads an object's border. Returns null when nothing would be rendered (every edge "NoLine"),
    /// to keep the exported JSON free of noise for the many objects without a border.
    /// </summary>
    private static BorderModel? ExtractBorder(ReportObject reportObject)
    {
        var border = TryGet<Border?>(() => reportObject.Border, defaultValue: null);
        if (border is null) return null;

        var model = new BorderModel
        {
            LeftLineStyle   = TryGet(() => border.LeftLineStyle.ToString(),   defaultValue: string.Empty),
            RightLineStyle  = TryGet(() => border.RightLineStyle.ToString(),  defaultValue: string.Empty),
            TopLineStyle    = TryGet(() => border.TopLineStyle.ToString(),    defaultValue: string.Empty),
            BottomLineStyle = TryGet(() => border.BottomLineStyle.ToString(), defaultValue: string.Empty),
            BorderColor     = TryGet(() => FormatValues.ToHex(border.BorderColor), defaultValue: string.Empty),
        };

        return model.IsEmpty ? null : model;
    }

    private static T TryGet<T>(Func<T> getter, T defaultValue)
    {
        try   { return getter(); }
        catch { return defaultValue; }
    }

    private static bool TryGetBool(Section section, Func<Section, bool> getter, bool defaultValue)
    {
        try   { return getter(section); }
        catch { return defaultValue; }
    }

    /// <summary>A section's conditional formula sources; either may be empty.</summary>
    private readonly record struct SectionConditionalFormulas(string Suppress, string BackgroundColor);

    /// <summary>
    /// Every conditional formula found in one RAS traversal: section-level, keyed by section name,
    /// and object-level, keyed by (section name, object name) — object names repeat across sections,
    /// so the section name is part of the key.
    /// </summary>
    private readonly record struct ConditionalFormulaLookup(
        Dictionary<string, SectionConditionalFormulas> Sections,
        Dictionary<(string Section, string Object), Dictionary<string, string>> Objects);

    /// <summary>
    /// Retrieves the conditional formula text of every section that has one — both "Suppress
    /// (No Drill-Down)" and "Background Color" — plus the conditional formulas of every object
    /// inside those sections. The Engine object model
    /// (CrystalDecisions.CrystalReports.Engine.SectionFormat) does not expose conditional formula
    /// text directly, so this drops down to the
    /// Report Application Server (RAS) object model via ReportDocument.ReportClientDocument.
    /// IMPORTANT: touching ReportClientDocument invalidates previously-obtained Engine Section COM
    /// references, so this traversal must be self-contained — it must not receive or touch any
    /// Engine Section object, only plain strings/RAS types — and must run only once, after all
    /// Engine-side section data has already been read.
    /// Defensive: returns an empty dictionary on any failure (no RAS document, unsupported report,
    /// etc.) rather than throwing; a section simply absent from the result has no conditional
    /// formulas (or a lookup for it failed), which is indistinguishable by design.
    /// </summary>
    private static ConditionalFormulaLookup TryGetConditionalFormulas(ReportDocument doc)
    {
        var sectionResult = new Dictionary<string, SectionConditionalFormulas>();
        var objectResult = new Dictionary<(string, string), Dictionary<string, string>>();

        try
        {
            var rcd = doc.ReportClientDocument;
            var reportDef = rcd.ReportDefController.ReportDefinition;

            foreach (RasArea area in reportDef.Areas)
            {
                foreach (RasSection rasSection in area.Sections)
                {
                    CollectObjectFormulas(rasSection, objectResult);

                    if (rasSection.Format?.ConditionFormulas is not RasConditionFormulas conditionFormulas)
                        continue;

                    var suppress = ReadFormulaText(
                        conditionFormulas,
                        CrSectionAreaFormatConditionFormulaTypeEnum.crSectionAreaConditionFormulaTypeEnableSuppress);

                    var backgroundColor = ReadFormulaText(
                        conditionFormulas,
                        CrSectionAreaFormatConditionFormulaTypeEnum.crSectionAreaConditionFormulaTypeBackgroundColor);

                    if (suppress.Length == 0 && backgroundColor.Length == 0)
                        continue;

                    sectionResult[rasSection.Name] = new SectionConditionalFormulas(suppress, backgroundColor);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"SectionExtractor: failed to extract conditional formulas: {ex.Message}");
        }

        return new ConditionalFormulaLookup(sectionResult, objectResult);
    }

    /// <summary>
    /// Collects the conditional formulas of every object in one RAS section into
    /// <paramref name="objectResult"/>, keyed by (section name, object name).
    /// Three separate RAS formula collections are read per object, because Crystal splits them by
    /// the property group they belong to: ObjectFormat (suppress, alignment, can-grow, ...),
    /// Border (background and border colour, line styles) and FontColor (colour, size, underline).
    /// Conditional background colour — the usual way a report paints rows by condition — lives on
    /// Border, not on the section, so it must be read here.
    /// Each object is guarded on its own: one unreadable object must not cost the whole section.
    /// </summary>
    private static void CollectObjectFormulas(
        RasSection rasSection,
        Dictionary<(string, string), Dictionary<string, string>> objectResult)
    {
        try
        {
            string sectionName = rasSection.Name;

            foreach (RasReportObject rasObject in rasSection.ReportObjects)
            {
                try
                {
                    var formulas = new Dictionary<string, string>();

                    AddFormulas<CrObjectFormatConditionFormulaTypeEnum>(
                        formulas,
                        t => rasObject.Format?.ConditionFormulas?[t]?.Text,
                        prefix: "crObjectFormatConditionFormulaType");

                    AddFormulas<CrBorderConditionFormulaTypeEnum>(
                        formulas,
                        t => rasObject.Border?.ConditionFormulas?[t]?.Text,
                        prefix: "crBorderConditionFormulaType");

                    AddFormulas<CrFontColorConditionFormulaTypeEnum>(
                        formulas,
                        t => GetFontConditionFormulaText(rasObject, t),
                        prefix: "crFontColorConditionFormulaType");

                    if (formulas.Count > 0)
                        objectResult[(sectionName, rasObject.Name)] = formulas;
                }
                catch { /* skip this object only */ }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"SectionExtractor: failed to extract object conditional formulas: {ex.Message}");
        }
    }

    /// <summary>
    /// Font conditional formulas hang off the font of a field/text object, which only some RAS
    /// object kinds expose; returns null for the kinds that do not have one.
    /// </summary>
    private static string? GetFontConditionFormulaText(
        RasReportObject rasObject,
        CrFontColorConditionFormulaTypeEnum formulaType) =>
        rasObject switch
        {
            RasFieldObject field => field.FontColor?.ConditionFormulas?[formulaType]?.Text,
            RasTextObject  text  => text.FontColor?.ConditionFormulas?[formulaType]?.Text,
            _                    => null,
        };

    /// <summary>
    /// Reads every member of one RAS conditional-formula enum and records the non-empty ones under
    /// a short key: the enum member name minus its Crystal prefix, so
    /// <c>crBorderConditionFormulaTypeBackgroundColor</c> is exported as "BackgroundColor".
    /// Each member is guarded individually — the RAS indexer throws for formula types a given
    /// report or object kind does not support.
    /// </summary>
    private static void AddFormulas<TEnum>(
        Dictionary<string, string> formulas,
        Func<TEnum, string?> reader,
        string prefix)
        where TEnum : struct, Enum
    {
        foreach (TEnum formulaType in Enum.GetValues(typeof(TEnum)))
        {
            string? text;
            try   { text = reader(formulaType); }
            catch { continue; }

            text = StripCrystalComments(text);
            if (text.Length == 0) continue;

            var name = formulaType.ToString();
            if (name.StartsWith(prefix, StringComparison.Ordinal))
                name = name.Substring(prefix.Length);

            // First writer wins: the three enums do not overlap in practice, and a duplicate key
            // would otherwise throw and cost the whole object.
            if (!formulas.ContainsKey(name))
                formulas[name] = text;
        }
    }

    /// <summary>
    /// Removes Crystal's leading boilerplate from a conditional formula's source — the editor seeds
    /// these formulas with a long "//" comment block listing the allowed colour constants, which
    /// would otherwise dominate the exported JSON. Comment-only lines are dropped and the remaining
    /// source is trimmed; a formula that is nothing but comments becomes empty, i.e. "not set".
    /// </summary>
    private static string StripCrystalComments(string? formulaText)
    {
        if (string.IsNullOrWhiteSpace(formulaText)) return string.Empty;

        var kept = formulaText!
            .Replace("\r\n", "\n")
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal));

        return string.Join("\n", kept).Trim();
    }

    /// <summary>
    /// Reads one conditional formula's source text, with Crystal's seeded comment block stripped
    /// (see <see cref="StripCrystalComments"/>). Guarded individually: a report may not carry a
    /// given formula type at all, and the RAS indexer can throw rather than return null for it, so
    /// one missing formula type must not cost the others in the same traversal.
    /// </summary>
    private static string ReadFormulaText(
        RasConditionFormulas conditionFormulas,
        CrSectionAreaFormatConditionFormulaTypeEnum formulaType)
    {
        try   { return StripCrystalComments(conditionFormulas[formulaType]?.Text); }
        catch { return string.Empty; }
    }
}
