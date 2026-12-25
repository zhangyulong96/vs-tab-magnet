using System;
using System.Globalization;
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
        private TextBox colorRules;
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
            enabled.IsChecked = Enabled;
            rules.Text = SuffixRules;
            colorRules.Text = SuffixColors;
            nameSpacing.Text = NameSpacing.ToString(CultureInfo.CurrentCulture);
            suffixSpacing.Text = SuffixSpacing.ToString(CultureInfo.CurrentCulture);
            languageSelection.SelectedValue = LanguageResources.Find(DisplayLanguage).Code;
            UpdateLanguage();
            validation.Text = string.Empty;
        }

        protected override void OnApply(PageApplyEventArgs e)
        {
            double nameGap;
            double suffixGap;
            LanguageResources language = CurrentLanguage;
            try
            {
                TabRules.Parse(rules.Text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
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
            try { new TabAppearance(nameGap, suffixGap, colorRules.Text); }
            catch (FormatException)
            {
                validation.Text = language.Get("Settings.Validation.Colors");
                e.ApplyBehavior = ApplyKind.Cancel;
                return;
            }

            Enabled = enabled.IsChecked == true;
            SuffixRules = rules.Text;
            SuffixColors = colorRules.Text;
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
            enabled = new CheckBox { Margin = new Thickness(0, 10, 0, 10) };
            content.Children.Add(enabled);

            ruleInstruction = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            content.Children.Add(ruleInstruction);
            rules = CreateMultilineBox(126);
            content.Children.Add(rules);
            restoreRules = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 6, 0, 12)
            };
            restoreRules.Click += (sender, args) => rules.Text = TabRules.DefaultText;
            content.Children.Add(restoreRules);

            colorInstruction = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 5)
            };
            content.Children.Add(colorInstruction);
            colorRules = CreateMultilineBox(65);
            content.Children.Add(colorRules);
            nameSpacing = new TextBox { Width = 58 };
            nameSpacingLabel = AddLabeledRow(content, nameSpacing);
            suffixSpacing = new TextBox { Width = 58 };
            suffixSpacingLabel = AddLabeledRow(content, suffixSpacing);
            validation = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            content.Children.Add(validation);
            languageSelection.SelectionChanged += (sender, args) => UpdateLanguage();
            languageSelection.SelectedValue = LanguageResources.Find(DisplayLanguage).Code;
            UpdateLanguage();
        }

        private LanguageResources CurrentLanguage =>
            languageSelection.SelectedItem as LanguageResources ?? LanguageResources.Find(DisplayLanguage);

        private void UpdateLanguage()
        {
            LanguageResources language = CurrentLanguage;
            languageLabel.Content = language.Get("Settings.Language");
            enabled.Content = language.Get("Settings.Enabled");
            ruleInstruction.Text = language.Get("Settings.Rules");
            restoreRules.Content = language.Get("Settings.RestoreRules");
            colorInstruction.Text = language.Get("Settings.Colors");
            nameSpacingLabel.Content = language.Get("Settings.NameGap");
            suffixSpacingLabel.Content = language.Get("Settings.SuffixGap");
            validation.Text = string.Empty;
        }

        private static bool TryParseGap(string text, out double gap) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out gap) && gap >= 0 && gap <= 48;

        private static TextBox CreateMultilineBox(double height) => new TextBox
        {
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
            Height = height
        };

        private static Label AddLabeledRow(StackPanel panel, Control field)
        {
            DockPanel row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 7, 0, 0) };
            DockPanel.SetDock(field, Dock.Right);
            row.Children.Add(field);
            Label label = new Label { Target = field, Padding = new Thickness(0, 2, 8, 2) };
            row.Children.Add(label);
            panel.Children.Add(row);
            return label;
        }
    }
}
