using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace RelatedTabs
{
    internal sealed class SuffixColorEditor : StackPanel
    {
        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        private readonly StackPanel rows = new StackPanel();
        private readonly TextBlock objectHeader = new TextBlock();
        private readonly TextBlock colorHeader = new TextBlock();
        private LanguageResources language;
        private string[] suffixes = Array.Empty<string>();

        internal event Action<string> ColorChanged;

        internal SuffixColorEditor()
        {
            Grid header = CreateColumns();
            objectHeader.FontWeight = FontWeights.SemiBold;
            colorHeader.FontWeight = FontWeights.SemiBold;
            header.Children.Add(objectHeader);
            Grid.SetColumn(colorHeader, 1);
            header.Children.Add(colorHeader);
            Children.Add(header);
            Children.Add(new ScrollViewer
            {
                Content = rows,
                MaxHeight = 160,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            });
        }

        internal void LoadColors(string serialized)
        {
            colors.Clear();
            try
            {
                foreach (KeyValuePair<string, Brush> pair in new TabAppearance(0, 0, serialized).Colors)
                    colors.Add(pair.Key, ((SolidColorBrush)pair.Value).Color);
            }
            catch (FormatException)
            {
                // A malformed old setting uses the theme colors.
            }
            Rebuild();
        }

        internal void SetSuffixes(IEnumerable<string> values)
        {
            string[] next = values.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (suffixes.SequenceEqual(next))
                return;
            suffixes = next;
            Rebuild();
        }

        internal void SetLanguage(LanguageResources value)
        {
            language = value;
            objectHeader.Text = language.Get("Settings.Colors.Object");
            colorHeader.Text = language.Get("Settings.Colors.Color");
            Rebuild();
        }

        internal string SerializeColors() =>
            string.Join(Environment.NewLine, colors.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => pair.Key + " " + Hex(pair.Value)));

        private void Rebuild()
        {
            if (language == null)
                return;
            rows.Children.Clear();
            foreach (string suffix in suffixes)
                rows.Children.Add(CreateRow(suffix));
        }

        private UIElement CreateRow(string suffix)
        {
            Grid row = CreateColumns();
            row.Margin = new Thickness(0, 1, 0, 1);
            TextBlock caption = new TextBlock { Text = suffix, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(caption);

            DockPanel selectors = new DockPanel();
            Grid.SetColumn(selectors, 1);
            row.Children.Add(selectors);
            Button reset = new Button
            {
                Content = language.Get("Settings.Colors.Reset"),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(4, 0, 0, 0)
            };
            DockPanel.SetDock(reset, Dock.Right);
            selectors.Children.Add(reset);

            Border swatch = new Border
            {
                Width = 15,
                Height = 13,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 0)
            };
            swatch.SetResourceReference(Border.BorderBrushProperty, SystemColors.ControlDarkBrushKey);
            TextBlock value = new TextBlock();
            StackPanel display = new StackPanel { Orientation = Orientation.Horizontal };
            display.Children.Add(swatch);
            display.Children.Add(value);
            Button select = new Button { Content = display, Padding = new Thickness(5, 1, 5, 1) };
            selectors.Children.Add(select);
            Action refresh = () =>
            {
                Color selected;
                bool custom = colors.TryGetValue(suffix, out selected);
                swatch.Background = custom ? new SolidColorBrush(selected) : Brushes.Transparent;
                value.Text = custom ? Hex(selected) : language.Get("Settings.Colors.Theme");
                reset.IsEnabled = custom;
            };
            select.Click += (sender, args) =>
            {
                Color selected;
                using (Forms.ColorDialog picker = new Forms.ColorDialog { FullOpen = true, AnyColor = true })
                {
                    if (colors.TryGetValue(suffix, out selected))
                        picker.Color = System.Drawing.Color.FromArgb(selected.R, selected.G, selected.B);
                    if (picker.ShowDialog() != Forms.DialogResult.OK)
                        return;
                    colors[suffix] = Color.FromRgb(picker.Color.R, picker.Color.G, picker.Color.B);
                }
                refresh();
                ColorChanged?.Invoke(suffix);
            };
            reset.Click += (sender, args) =>
            {
                colors.Remove(suffix);
                refresh();
                ColorChanged?.Invoke(suffix);
            };
            refresh();
            return row;
        }

        private static Grid CreateColumns()
        {
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(178) });
            return grid;
        }

        private static string Hex(Color color) =>
            string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
    }
}
