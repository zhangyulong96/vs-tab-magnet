using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.Shell;

namespace RelatedTabs
{
    [Guid("37ad02ba-fde5-468f-88a9-4d098448a019")]
    public sealed class MagnetOptions : UIElementDialogPage
    {
        private CheckBox enabled;
        private TextBox rules;
        private SuffixColorEditor colorEditor;
        private TextBox nameSpacing;
        private TextBox suffixSpacing;
        private ComboBox languageSelection;
        private Label languageLabel;
        private Label nameSpacingLabel;
        private Label suffixSpacingLabel;
        private TextBlock ruleInstruction;
        private TextBlock colorInstruction;
        private Button restoreRules;
        private TextBlock validation;
        private ScrollViewer page;
        private SettingsPreview mergePreview;
        private SettingsPreview rulesPreview;
        private SettingsPreview colorPreview;
        private SettingsPreview nameSpacingPreview;
        private SettingsPreview suffixSpacingPreview;
        private bool loading;
        private string focusedColorSuffix;

        public bool Enabled { get; set; } = true;
        public string SuffixRules { get; set; } = TabRules.DefaultText;
        public double NameSpacing { get; set; } = 4;
        public double SuffixSpacing { get; set; } = 2;
        public string SuffixColors { get; set; } = string.Empty;
        public string DisplayLanguage { get; set; } = LanguageResources.DefaultCode;
        internal event EventHandler Changed;

        protected override UIElement Child
        {
            get
            {
                if (page == null)
                    BuildPage();
                return page;
            }
        }

        protected override void OnActivate(System.ComponentModel.CancelEventArgs e)
        {
            base.OnActivate(e);
            if (page == null)
                BuildPage();
            loading = true;
            try
            {
                enabled.IsChecked = Enabled;
                rules.Text = SuffixRules;
                colorEditor.LoadColors(SuffixColors);
                nameSpacing.Text = NameSpacing.ToString(CultureInfo.CurrentCulture);
                suffixSpacing.Text = SuffixSpacing.ToString(CultureInfo.CurrentCulture);
                languageSelection.SelectedValue = LanguageResources.Find(DisplayLanguage).Code;
                focusedColorSuffix = null;
            }
            finally
            {
                loading = false;
            }
            UpdateLanguage();
        }

        protected override void OnApply(PageApplyEventArgs e)
        {
            double nameGap;
            double suffixGap;
            LanguageResources language = CurrentLanguage;
            try
            {
                ReadDraftRules();
            }
            catch (FormatException)
            {
                validation.Text = language.Get("Settings.Validation.Rules");
                e.ApplyBehavior = ApplyKind.Cancel;
                return;
            }
            if (!TryParseGap(nameSpacing.Text, out nameGap) || !TryParseGap(suffixSpacing.Text, out suffixGap))
            {
                validation.Text = language.Get("Settings.Validation.Spacing");
                e.ApplyBehavior = ApplyKind.Cancel;
                return;
            }

            Enabled = enabled.IsChecked == true;
            SuffixRules = rules.Text;
            SuffixColors = colorEditor.SerializeColors();
            NameSpacing = nameGap;
            SuffixSpacing = suffixGap;
            DisplayLanguage = language.Code;
            validation.Text = string.Empty;
            base.OnApply(e);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void BuildPage()
        {
            StackPanel content = new StackPanel { Margin = new Thickness(12) };
            page = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            languageSelection = new ComboBox
            {
                ItemsSource = LanguageResources.Available,
                DisplayMemberPath = "Name",
                SelectedValuePath = "Code",
                Width = 135
            };
            languageLabel = AddLabeledRow(content, languageSelection);
            enabled = new CheckBox { Margin = new Thickness(0, 12, 0, 0) };
            content.Children.Add(enabled);
            mergePreview = AddPreview(content);

            ruleInstruction = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 6)
            };
            content.Children.Add(ruleInstruction);
            rules = new TextBox
            {
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.NoWrap,
                Height = 126
            };
            content.Children.Add(rules);
            restoreRules = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 6, 0, 0)
            };
            restoreRules.Click += (sender, args) => rules.Text = TabRules.DefaultText;
            content.Children.Add(restoreRules);
            rulesPreview = AddPreview(content);

            colorInstruction = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 6)
            };
            content.Children.Add(colorInstruction);
            colorEditor = new SuffixColorEditor();
            content.Children.Add(colorEditor);
            colorPreview = AddPreview(content);

            nameSpacing = new TextBox { Width = 58 };
            nameSpacingLabel = AddLabeledRow(content, nameSpacing);
            nameSpacingPreview = AddPreview(content);
            suffixSpacing = new TextBox { Width = 58 };
            suffixSpacingLabel = AddLabeledRow(content, suffixSpacing);
            suffixSpacingPreview = AddPreview(content);
            validation = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            content.Children.Add(validation);

            languageSelection.SelectionChanged += (sender, args) => UpdateLanguage();
            enabled.Checked += (sender, args) => UpdatePreviews();
            enabled.Unchecked += (sender, args) => UpdatePreviews();
            rules.TextChanged += (sender, args) => UpdatePreviews();
            rules.SelectionChanged += (sender, args) => UpdatePreviews();
            nameSpacing.TextChanged += (sender, args) => UpdatePreviews();
            suffixSpacing.TextChanged += (sender, args) => UpdatePreviews();
            colorEditor.ColorChanged += suffix =>
            {
                focusedColorSuffix = suffix;
                UpdatePreviews();
            };
        }

        private LanguageResources CurrentLanguage =>
            languageSelection.SelectedItem as LanguageResources ?? LanguageResources.Find(DisplayLanguage);

        private void UpdateLanguage()
        {
            if (loading)
                return;
            LanguageResources language = CurrentLanguage;
            languageLabel.Content = language.Get("Settings.Language");
            enabled.Content = language.Get("Settings.Enabled");
            ruleInstruction.Text = language.Get("Settings.Rules");
            restoreRules.Content = language.Get("Settings.RestoreRules");
            colorInstruction.Text = language.Get("Settings.Colors");
            nameSpacingLabel.Content = language.Get("Settings.NameGap");
            suffixSpacingLabel.Content = language.Get("Settings.SuffixGap");
            colorEditor.SetLanguage(language);
            validation.Text = string.Empty;
            UpdatePreviews();
        }

        private void UpdatePreviews()
        {
            if (loading)
                return;

            LanguageResources language = CurrentLanguage;
            string caption = language.Get("Settings.Preview");
            List<string[]> draftRules;
            bool invalid = false;
            try
            {
                draftRules = ReadDraftRules();
                colorEditor.SetSuffixes(draftRules.SelectMany(rule => rule));
            }
            catch (FormatException)
            {
                invalid = true;
                draftRules = TabRules.Parse(TabRules.DefaultText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
            }

            double nameGap;
            double suffixGap;
            if (!TryParseGap(nameSpacing.Text, out nameGap))
                nameGap = NameSpacing;
            if (!TryParseGap(suffixSpacing.Text, out suffixGap))
                suffixGap = SuffixSpacing;
            TabAppearance appearance = new TabAppearance(nameGap, suffixGap, colorEditor.SerializeColors());
            string[] sample = SelectSample(draftRules.FirstOrDefault());
            mergePreview.ShowTab(caption, sample, appearance, enabled.IsChecked == true);

            string[] editedRule = ReadSelectedRule();
            if (invalid)
                rulesPreview.ShowMessage(caption, language.Get("Settings.Validation.Rules"));
            else if (draftRules.Count == 0)
                rulesPreview.ShowMessage(caption, language.Get("Settings.Preview.NoRules"));
            else
                rulesPreview.ShowTab(caption, SelectSample(editedRule ?? draftRules[0]), appearance, true);

            string[] colorRule = draftRules.FirstOrDefault(rule =>
                rule.Contains(focusedColorSuffix, StringComparer.OrdinalIgnoreCase));
            colorPreview.ShowTab(caption, SelectSample(colorRule ?? draftRules.FirstOrDefault(), focusedColorSuffix),
                appearance, true);
            nameSpacingPreview.ShowTab(caption, sample, appearance, true);
            suffixSpacingPreview.ShowTab(caption, sample, appearance, true);
        }

        private List<string[]> ReadDraftRules() =>
            TabRules.Parse(rules.Text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));

        private string[] ReadSelectedRule()
        {
            int line = rules.GetLineIndexFromCharacterIndex(rules.CaretIndex);
            if (line < 0 || line >= rules.LineCount)
                return null;
            try { return TabRules.Parse(new[] { rules.GetLineText(line) }).FirstOrDefault(); }
            catch (FormatException) { return null; }
        }

        private static string[] SelectSample(string[] rule, string preferred = null)
        {
            if (rule == null)
                return new[] { ".h", ".cpp" };
            if (preferred != null && rule.Contains(preferred))
                return rule.Where(suffix => suffix == preferred || suffix == rule.First(other => other != preferred)).ToArray();
            if (rule.Contains(".h") && rule.Contains(".cpp"))
                return new[] { ".h", ".cpp" };
            return rule.Take(2).ToArray();
        }

        private static bool TryParseGap(string text, out double gap) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out gap) && gap >= 0 && gap <= 48;

        private static Label AddLabeledRow(StackPanel panel, Control field)
        {
            DockPanel row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(field, Dock.Right);
            row.Children.Add(field);
            Label label = new Label { Target = field, Padding = new Thickness(0, 2, 8, 2) };
            row.Children.Add(label);
            panel.Children.Add(row);
            return label;
        }

        private static SettingsPreview AddPreview(Panel panel)
        {
            SettingsPreview preview = new SettingsPreview();
            panel.Children.Add(preview);
            return preview;
        }
    }
}
