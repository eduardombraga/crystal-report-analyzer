using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using CrystalReportAnalyzer.Core.Configuration;
using CrystalReportAnalyzer.Core.Models;
using System.Windows.Controls.Primitives;
using CrystalReportAnalyzer.Core.Services;
using CrystalReportAnalyzer.Core.Services.RazorGeneration;
using CrystalReportAnalyzer.Exporters;
using System.IO;
using WinForms = System.Windows.Forms;

namespace CrystalReportAnalyzer
{
    public partial class MainWindow : Window
    {
        private readonly ReportAnalysisService _service = new();
        private ReportModel? _currentReport;
        private ScoringConfig _config = ScoringConfigService.Load();

        // ── Complexity level colors ──────────────────────────────────────
        private static readonly Dictionary<ComplexityLevel, (string Hex, string Range)> LevelMeta = new()
        {
            [ComplexityLevel.Simple]      = ("#27AE60", "0 – 10"),
            [ComplexityLevel.Medium]      = ("#F39C12", "11 – 20"),
            [ComplexityLevel.Complex]     = ("#E74C3C", "21 – 40"),
            [ComplexityLevel.VeryComplex] = ("#8E44AD", "40+"),
        };

        public MainWindow() => InitializeComponent();

        // ── File opening ─────────────────────────────────────────────────

        private void OpenFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title  = "Selecionar Relatório Crystal Reports",
                Filter = "Crystal Reports (*.rpt)|*.rpt",
            };

            if (dialog.ShowDialog() == true)
                LoadReport(dialog.FileName);
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) &&
                        ((string[])e.Data.GetData(DataFormats.FileDrop))
                            .Any(f => f.EndsWith(".rpt", StringComparison.OrdinalIgnoreCase))
                        ? DragDropEffects.Copy
                        : DragDropEffects.None;

            e.Handled = true;
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            var rpt = ((string[])e.Data.GetData(DataFormats.FileDrop))
                          .FirstOrDefault(f => f.EndsWith(".rpt", StringComparison.OrdinalIgnoreCase));

            if (rpt != null) LoadReport(rpt);
        }

        // ── Settings ─────────────────────────────────────────────────────

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            var window = new SettingsWindow(_config) { Owner = this };
            if (window.ShowDialog() == true && window.Result is not null)
            {
                _config = window.Result;
                if (_currentReport is not null)
                    LoadReport(_currentReport.FilePath);
            }
        }

        // ── Core: load & analyse ─────────────────────────────────────────

        private void LoadReport(string filePath)
        {
            try
            {
                SetStatus($"Analisando: {Path.GetFileName(filePath)} …");
                FilePathText.Text = filePath;
                Cursor = Cursors.Wait;

                _currentReport = _service.Analyze(filePath, _config);

                BuildReportTree(_currentReport);
                DisplayComplexity(_currentReport.Complexity!);
                DisplayStats(_currentReport);
                DisplayDependencies(_currentReport);
                ExportButton.IsEnabled = true;
                GenerateRazorButton.IsEnabled = true;

                SetStatus($"Análise concluída: {_currentReport.Name}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao analisar o relatório:\n\n{ex.Message}",
                                "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus("Erro ao analisar o relatório.");
            }
            finally
            {
                Cursor = Cursors.Arrow;
            }
        }

        // ── Tree building ────────────────────────────────────────────────

        private void BuildReportTree(ReportModel report)
        {
            HideAllDetailPanels();
            ReportTreeView.Items.Clear();

            var root = Node($"Relatório: {report.Name}", expanded: true);

            root.Items.Add(BuildTableNodes(report));
            root.Items.Add(BuildFormulaNodes(report));
            root.Items.Add(BuildLeafNodes($"Parâmetros ({report.Parameters.Count})",
                report.Parameters.Select(p => $"? {p.Name}  [{p.ValueType}]")));
            root.Items.Add(BuildLeafNodes($"Grupos ({report.Groups.Count})",
                report.Groups.Select(g => $"» {g.ConditionField}")));
            root.Items.Add(BuildSectionNodes(report));
            root.Items.Add(BuildSubreportNodes(report));

            ReportTreeView.Items.Add(root);
        }

        private static TreeViewItem BuildTableNodes(ReportModel report)
        {
            var parent = Node($"Tabelas ({report.Tables.Count})");
            foreach (var table in report.Tables)
            {
                var tableNode = Node($"{table.Name}  ({table.Fields.Count} campos)");
                foreach (var field in table.Fields)
                    tableNode.Items.Add(Node($"  {field.Name}  [{field.ValueType}]", expanded: false));
                parent.Items.Add(tableNode);
            }
            return parent;
        }

        private static TreeViewItem BuildSectionNodes(ReportModel report)
        {
            var parent = Node($"Seções ({report.Sections.Count})");
            foreach (var sec in report.Sections)
            {
                string hidden = sec.IsVisible ? "" : "  [oculta]";
                var sectionNode = new TreeViewItem
                {
                    Header = $"[{sec.Kind}] {sec.Name}  {sec.ObjectCount} obj{hidden}",
                    IsExpanded = false,
                    Tag = sec,
                };
                foreach (var obj in sec.Objects)
                    sectionNode.Items.Add(Node($"  {DescribeObject(obj)}", expanded: false));
                parent.Items.Add(sectionNode);
            }
            return parent;
        }

        /// <summary>
        /// One-line summary of a section object for the tree: what it is, what it shows and where
        /// it sits. Positions are shown in twips, as extracted.
        /// </summary>
        private static string DescribeObject(ReportObjectModel obj)
        {
            // Whichever of text/datasource/subreport this kind of object carries.
            string content =
                !string.IsNullOrWhiteSpace(obj.Text)          ? $"\"{Shorten(obj.Text)}\"" :
                !string.IsNullOrWhiteSpace(obj.DataSource)    ? obj.DataSource :
                !string.IsNullOrWhiteSpace(obj.SubreportName) ? obj.SubreportName :
                obj.Name;

            string flags = (obj.Suppress ? " [suprimido]" : "") + (obj.CanGrow ? " [cresce]" : "");
            return $"[{obj.Kind}] {content}  @ {obj.Top},{obj.Left}  {obj.Width}x{obj.Height}{flags}";
        }

        private static string Shorten(string text)
        {
            string flat = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return flat.Length <= 60 ? flat : flat.Substring(0, 57) + "...";
        }

        private static TreeViewItem BuildFormulaNodes(ReportModel report)
        {
            var parent = Node($"Fórmulas ({report.Formulas.Count})");
            foreach (var formula in report.Formulas)
                parent.Items.Add(new TreeViewItem
                {
                    Header = $"{formula.Name}  [{formula.ReturnType}]",
                    IsExpanded = false,
                    Tag = formula,
                });
            return parent;
        }

        private static TreeViewItem BuildSubreportNodes(ReportModel report)
        {
            var parent = Node($"Sub-Relatórios ({report.Subreports.Count})");
            foreach (var sub in report.Subreports)
            {
                string label = sub.IsOnDemand ? $"{sub.Name}  [on-demand]" : sub.Name;
                parent.Items.Add(new TreeViewItem
                {
                    Header = label,
                    IsExpanded = false,
                    Tag = sub,
                });
            }
            return parent;
        }

        private void ReportTreeView_SelectedItemChanged(object sender,
            RoutedPropertyChangedEventArgs<object> e)
        {
            if (e.NewValue is TreeViewItem { Tag: FormulaModel formula })
                ShowFormulaDetail(formula);
            else if (e.NewValue is TreeViewItem { Tag: SubreportModel subreport })
                ShowSubreportDetail(subreport);
            else if (e.NewValue is TreeViewItem { Tag: SectionModel section })
                ShowSectionDetail(section);
            else
                HideAllDetailPanels();
        }

        private void ShowFormulaDetail(FormulaModel formula)
        {
            FormulaDetailTitle.Text      = formula.Name;
            FormulaDetailReturnType.Text = formula.ReturnType;
            FormulaDetailText.Text       = formula.Text.Replace("\r", "");

            var combined = formula.ReferencedFormulas.Concat(formula.ReferencedRunningTotals).ToList();
            FormulaDbFieldsList.ItemsSource   = formula.ReferencedDbFields;
            FormulaParametersList.ItemsSource = formula.ReferencedParameters;
            FormulaReferencesList.ItemsSource = combined;

            SetActiveDetailPanel(FormulaDetailPanel);
        }

        private void ShowSubreportDetail(SubreportModel subreport)
        {
            SubreportDetailTitle.Text     = subreport.Name;
            SubreportDetailOnDemand.Text  = subreport.IsOnDemand
                ? "Carregamento sob demanda (on-demand)"
                : "Carregado junto com o relatório principal";

            string subPrefix = CSharpCodeGenerator.ToIdentifier(subreport.Name);
            SubreportTablesList.ItemsSource = subreport.Tables.Select(table => new SubreportTableRow(
                TableName:    table.Name,
                DtoClassName: subPrefix + CSharpCodeGenerator.ToIdentifier(table.Name) + "Dto",
                FieldSummary: string.Join(", ", table.Fields.Select(f => $"{f.Name} ({f.ValueType})"))
            )).ToList();

            SetActiveDetailPanel(SubreportDetailPanel);
        }

        private void ShowSectionDetail(SectionModel section)
        {
            SectionDetailTitle.Text = section.Name;
            SectionDetailKind.Text  = $"Tipo: {section.Kind}";

            SectionPropertiesList.ItemsSource = new List<SectionPropertyRow>
            {
                new("Suprimir",                    YesNo(!section.IsVisible)),
                new("Suprimir se em branco",        YesNo(section.SuppressIfBlank)),
                new("Nova página antes",            YesNo(section.NewPageBefore)),
                new("Nova página depois",           YesNo(section.NewPageAfter)),
                new("Reiniciar número de página",   YesNo(section.ResetPageNumberAfter)),
                new("Manter juntos",                YesNo(section.KeepTogether)),
                new("Sublinhar seções seguintes",   YesNo(section.UnderlayFollowingSections)),
            };

            bool hasSuppressFormula = !string.IsNullOrWhiteSpace(section.SuppressFormulaText);
            SectionSuppressFormulaPanel.Visibility = hasSuppressFormula ? Visibility.Visible : Visibility.Collapsed;
            SectionSuppressFormulaText.Text        = hasSuppressFormula
                ? section.SuppressFormulaText.Replace("\r", "")
                : string.Empty;

            SetActiveDetailPanel(SectionDetailPanel);
        }

        private static string YesNo(bool value) => value ? "Sim" : "Não";

        private void SetActiveDetailPanel(UIElement? active)
        {
            FormulaDetailPanel.Visibility   = ReferenceEquals(active, FormulaDetailPanel)   ? Visibility.Visible : Visibility.Collapsed;
            SubreportDetailPanel.Visibility = ReferenceEquals(active, SubreportDetailPanel) ? Visibility.Visible : Visibility.Collapsed;
            SectionDetailPanel.Visibility   = ReferenceEquals(active, SectionDetailPanel)   ? Visibility.Visible : Visibility.Collapsed;
            StatsCard.Visibility            = active is null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void HideAllDetailPanels() => SetActiveDetailPanel(null);

        private static TreeViewItem BuildLeafNodes(string header, IEnumerable<string> items)
        {
            var parent = Node(header);
            foreach (var item in items)
                parent.Items.Add(Node(item, expanded: false));
            return parent;
        }

        private static TreeViewItem Node(string header, bool expanded = true) =>
            new() { Header = header, IsExpanded = expanded };

        // ── Complexity display ───────────────────────────────────────────

        private void DisplayComplexity(ComplexityResult result)
        {
            var (hex, range) = LevelMeta.TryGetValue(result.Level, out var meta)
                               ? meta
                               : ("#95A5A6", "");

            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush  = new SolidColorBrush(color);

            ScoreText.Text        = result.Score.ToString();
            ScoreText.Foreground  = brush;
            LevelText.Text        = result.LevelDescription;
            LevelBadge.Background = brush;
            ScoreRange.Text       = $"Faixa: {range}";

            RebuildBreakdown(result.Breakdown);
        }

        private void RebuildBreakdown(Dictionary<string, int> breakdown)
        {
            BreakdownGrid.Children.Clear();
            BreakdownGrid.RowDefinitions.Clear();

            var items = breakdown.ToList();
            for (int i = 0; i < items.Count; i += 2)
            {
                BreakdownGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                int row = BreakdownGrid.RowDefinitions.Count - 1;
                AddBreakdownCell(BreakdownGrid, items[i].Key, items[i].Value, row, col: 0);
                if (i + 1 < items.Count)
                    AddBreakdownCell(BreakdownGrid, items[i + 1].Key, items[i + 1].Value, row, col: 4);
            }
        }

        private static void AddBreakdownCell(Grid grid, string key, int value, int row, int col)
        {
            var label = new TextBlock
            {
                Text              = key + ":",
                FontSize          = 12,
                Foreground        = new SolidColorBrush(Color.FromRgb(0x95, 0xA5, 0xA6)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(0, 2, 0, 2),
            };
            Grid.SetRow(label, row);
            Grid.SetColumn(label, col);
            grid.Children.Add(label);

            var val = new TextBlock
            {
                Text                = value.ToString(),
                FontSize            = 12,
                FontWeight          = FontWeights.Bold,
                Foreground          = new SolidColorBrush(Color.FromRgb(0x2C, 0x3E, 0x50)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment   = VerticalAlignment.Center,
            };
            Grid.SetRow(val, row);
            Grid.SetColumn(val, col + 2);
            grid.Children.Add(val);
        }

        // ── Statistics panel ─────────────────────────────────────────────

        private void DisplayStats(ReportModel r)
        {
            var items = new List<StatItem>
            {
                new("Relatório",  r.Name),
                new("Orientação", r.PaperOrientation),
                new("Papel",      r.PaperSize),
                new("Margens",    $"↑{r.MarginTopMm}mm  ↓{r.MarginBottomMm}mm  ←{r.MarginLeftMm}mm  →{r.MarginRightMm}mm"),
            };

            if (!string.IsNullOrEmpty(r.ReportTitle))   items.Add(new("Título",  r.ReportTitle));
            if (!string.IsNullOrEmpty(r.ReportAuthor))  items.Add(new("Autor",   r.ReportAuthor));
            if (!string.IsNullOrEmpty(r.ReportSubject)) items.Add(new("Assunto", r.ReportSubject));

            if (r.FontsUsed.Count > 0)
                items.Add(new("Fontes", string.Join(", ", r.FontsUsed)));

            items.AddRange(new StatItem[]
            {
                new("Tabelas",        r.Tables.Count.ToString()),
                new("Campos (total)", r.Fields.Count.ToString()),
                new("Fórmulas",       r.Formulas.Count.ToString()),
                new("Parâmetros",     r.Parameters.Count.ToString()),
                new("Grupos",         r.Groups.Count.ToString()),
                new("Seções",         r.Sections.Count.ToString()),
                new("Sub-Relatórios", r.Subreports.Count.ToString()),
                new("Score",          r.Complexity!.Score.ToString()),
                new("Classificação",  r.Complexity.LevelDescription),
            });

            StatsPanel.ItemsSource = items;
        }

        // ── Razor generation ─────────────────────────────────────────────

        private void GenerateRazor_Click(object sender, RoutedEventArgs e)
        {
            if (_currentReport is null) return;

            // Step 1: configuration dialog
            var configWindow = new RazorConfigWindow(new RazorGenerationConfig()) { Owner = this };
            if (configWindow.ShowDialog() != true || configWindow.Result is null) return;

            // Step 2: choose output folder
            using var folderDialog = new WinForms.FolderBrowserDialog
            {
                Description         = "Selecione a pasta de destino para os arquivos gerados",
                ShowNewFolderButton = true,
            };

            if (folderDialog.ShowDialog() != WinForms.DialogResult.OK) return;

            try
            {
                var config = configWindow.Result;
                config.OutputDirectory   = folderDialog.SelectedPath;
                config.IncludeSubreports = configWindow.IncludeSubreports;

                var service = new RazorGenerationService();
                var result  = service.Generate(_currentReport, config);

                // Step 3: preview dialog
                string fileList = string.Join("\n", result.GeneratedFiles.Select(Path.GetFileName));
                var preview = System.Windows.MessageBox.Show(
                    $"{result.GeneratedFiles.Count} arquivo(s) gerado(s) com sucesso!\n\n" +
                    $"Pasta: {folderDialog.SelectedPath}\n\n" +
                    fileList + "\n\nDeseja abrir a pasta?",
                    "Geração .cshtml",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (preview == MessageBoxResult.Yes)
                    System.Diagnostics.Process.Start("explorer.exe", folderDialog.SelectedPath);

                SetStatus($"Gerado: {result.GeneratedFiles.Count} arquivo(s) em {folderDialog.SelectedPath}");
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Erro ao gerar .cshtml:\n{ex.Message}", "Erro",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ── Export ───────────────────────────────────────────────────────

        private void ExportJson_Click(object sender, RoutedEventArgs e)
        {
            if (_currentReport is null) return;

            var dialog = new SaveFileDialog
            {
                Title    = "Exportar para JSON",
                Filter   = "JSON (*.json)|*.json",
                FileName = _currentReport.Name + "_analysis.json",
            };

            if (dialog.ShowDialog() != true) return;

            try
            {
                JsonExporter.ExportToFile(_currentReport, dialog.FileName);
                SetStatus($"Exportado: {dialog.FileName}");
                MessageBox.Show("Arquivo exportado com sucesso!", "Exportação",
                                MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao exportar:\n{ex.Message}", "Erro",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ── Dependencies tab ─────────────────────────────────────────

        private void DisplayDependencies(ReportModel report)
        {
            DependenciesListView.ItemsSource = report.Dependencies?.DbObjects;
        }

        private void SetStatus(string message) => StatusText.Text = message;

        private record SubreportTableRow(string TableName, string DtoClassName, string FieldSummary);
        private record SectionPropertyRow(string Label, string Value);
    }

    // Simple DTO for the statistics ItemsControl binding
    public record StatItem(string Label, string Value);
}
