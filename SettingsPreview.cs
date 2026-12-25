using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace RelatedTabs
{
    internal sealed class SettingsPreview : StackPanel
    {
        private const string SampleName = "Widget";
        private readonly TextBlock label = new TextBlock();
        private readonly StackPanel samples = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly object headerMarker = new object();
        private int activeSuffix;

        internal SettingsPreview()
        {
            Margin = new Thickness(0, 4, 0, 5);
            HorizontalAlignment = HorizontalAlignment.Stretch;
            Children.Add(label);
            samples.HorizontalAlignment = HorizontalAlignment.Center;
            samples.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(239, 241, 244)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(211, 214, 219)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                MinHeight = 48,
                Margin = new Thickness(0, 3, 0, 0),
                Padding = new Thickness(9, 6, 9, 6),
                Child = new ScrollViewer
                {
                    Content = samples,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
                }
            });
        }

        internal void ShowMessage(string caption, string message)
        {
            label.Text = caption;
            samples.Children.Clear();
            samples.Children.Add(new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(48, 53, 61))
            });
        }

        internal void ShowTab(string caption, string[] suffixes, TabAppearance appearance, bool merged)
        {
            label.Text = caption;
            samples.Children.Clear();
            if (!merged)
            {
                foreach (string suffix in suffixes)
                {
                    TextBlock title = new TextBlock { Text = SampleName + suffix };
                    title.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.FileTabTextBrushKey);
                    samples.Children.Add(AddBorder(title));
                }
                return;
            }

            activeSuffix = Math.Min(activeSuffix, suffixes.Length - 1);
            ContentControl preview = new ContentControl { Content = SampleName };
            List<HeaderButton> buttons = new List<HeaderButton>();
            for (int index = 0; index < suffixes.Length; index++)
            {
                int selected = index;
                string suffix = suffixes[index];
                buttons.Add(new HeaderButton(suffix, SampleName + suffix, () =>
                {
                    activeSuffix = selected;
                    preview.ContentTemplate = TabHeaderTemplate.Create(SampleName, buttons, activeSuffix, appearance, headerMarker);
                }));
            }
            preview.ContentTemplate = TabHeaderTemplate.Create(SampleName, buttons, activeSuffix, appearance, headerMarker);
            samples.Children.Add(AddBorder(preview));
        }

        private static Border AddBorder(UIElement content)
        {
            Border border = new Border
            {
                Child = content,
                Padding = new Thickness(6, 2, 6, 2),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(2, 0, 2, 0)
            };
            border.SetResourceReference(Border.BorderBrushProperty, SystemColors.ControlDarkBrushKey);
            border.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.FileTabBackgroundBrushKey);
            return border;
        }
    }
}
