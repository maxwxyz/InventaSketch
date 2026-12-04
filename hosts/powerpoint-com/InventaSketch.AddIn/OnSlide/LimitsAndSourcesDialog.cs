using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using InventaSketch.Core;

namespace InventaSketch.AddIn.OnSlide
{
    /// <summary>Document-wide limits of the selected element's checks and the sources of its equations.</summary>
    internal sealed class LimitsAndSourcesDialog : Form
    {
        internal LimitsAndSourcesDialog(Lang lang, IReadOnlyList<CheckLimitSpec> specs, IReadOnlyList<RelationCitation> citations,
            DocumentSettings settings, Action<DocumentSettings> save)
        {
            string T(string en, string de) => lang == Lang.De ? de : en;
            var culture = CultureInfo.GetCultureInfo(lang == Lang.De ? "de-DE" : "en-US");
            Text = T("Check limits and sources", "Prüfgrenzen und Quellen");
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(560, 320);
            MinimumSize = new Size(420, 290);
            KeyPreview = true;
            KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var limits = new TabPage(T("Check limits", "Prüfgrenzen"));
            var sources = new TabPage(T("Formulas and sources", "Formeln und Quellen"));
            tabs.TabPages.Add(limits);
            tabs.TabPages.Add(sources);
            Controls.Add(tabs);
            sources.Controls.Add(new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Vertical, Text = citations.Count > 0 ? SourceText(citations, lang)
                    : T("No equations for this selection.", "Für diese Auswahl sind keine Gleichungen hinterlegt.") });
            if (specs.Count == 0)
            {
                limits.Controls.Add(new Label { Dock = DockStyle.Fill, Padding = new Padding(8),
                    Text = T("This element has no adjustable checks.", "Dieses Element hat keine einstellbaren Prüfgrenzen.") });
                tabs.SelectedTab = sources;
                return;
            }
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 2, AutoScroll = true };
            limits.Controls.Add(grid);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var selector = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var spec in specs) selector.Items.Add(spec.Name.Get(lang));
            grid.Controls.Add(selector, 0, 0);
            grid.SetColumnSpan(selector, 2);
            var minimum = new TextBox { Dock = DockStyle.Top };
            var maximum = new TextBox { Dock = DockStyle.Top };
            var minLabel = new Label { AutoSize = true };
            var maxLabel = new Label { AutoSize = true };
            grid.Controls.Add(minLabel, 0, 1);
            grid.Controls.Add(minimum, 1, 1);
            grid.Controls.Add(maxLabel, 0, 2);
            grid.Controls.Add(maximum, 1, 2);
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
            var apply = new Button { Text = T("Apply", "Übernehmen"), AutoSize = true };
            var reset = new Button { Text = T("Restore defaults", "Vorgaben wiederherstellen"), AutoSize = true };
            buttons.Controls.Add(apply);
            buttons.Controls.Add(reset);
            grid.Controls.Add(buttons, 0, 3);
            grid.SetColumnSpan(buttons, 2);
            var message = new Label { AutoSize = true, ForeColor = Color.Firebrick };
            grid.Controls.Add(message, 0, 4);
            grid.SetColumnSpan(message, 2);

            void ShowRange()
            {
                var spec = specs[selector.SelectedIndex];
                var range = spec.Effective(settings);
                minLabel.Text = T("Minimum", "Minimum") + " " + spec.Unit;
                maxLabel.Text = T("Maximum", "Maximum") + " " + spec.Unit;
                minimum.Visible = minLabel.Visible = spec.HasLower;
                maximum.Visible = maxLabel.Visible = spec.HasUpper;
                minimum.Text = range.Min?.ToString("G", culture) ?? "";
                maximum.Text = range.Max?.ToString("G", culture) ?? "";
                reset.Enabled = settings.CheckThresholds?.ContainsKey(spec.Key) == true;
                message.Text = "";
            }

            void Store(bool restore)
            {
                try
                {
                    var spec = specs[selector.SelectedIndex];
                    var updated = settings.WithCheckLimit(spec, restore || !spec.HasLower ? null : ReadBound(minimum.Text),
                        restore || !spec.HasUpper ? null : ReadBound(maximum.Text));
                    if (updated != settings) { save(updated); settings = updated; }
                    ShowRange();
                }
                catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
                {
                    message.Text = T("Enter valid limits in the displayed unit.", "Gültige Prüfgrenzen in der angezeigten Einheit eingeben.");
                }
            }
            selector.SelectedIndexChanged += (_, _) => ShowRange();
            apply.Click += (_, _) => Store(false);
            reset.Click += (_, _) => Store(true);
            selector.SelectedIndex = 0;
        }

        internal static double? ReadBound(string text) => string.IsNullOrWhiteSpace(text) ? (double?)null
            : double.Parse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);

        internal static string SourceText(IEnumerable<RelationCitation> citations, Lang lang) =>
            string.Join(Environment.NewLine + Environment.NewLine, citations.Select(c => string.Join(Environment.NewLine,
                new[] { c.Name, c.Formula, string.IsNullOrWhiteSpace(c.Source) && string.IsNullOrWhiteSpace(c.Citation)
                    ? lang == Lang.De ? "Keine Literaturangabe hinterlegt." : "No bibliographic reference recorded."
                    : (c.Source + " " + c.Citation).Trim() }.Where(line => !string.IsNullOrWhiteSpace(line)))));
    }
}
