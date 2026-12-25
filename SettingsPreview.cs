using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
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
            HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(label);
            Children.Add(new ScrollViewer
            {
                Content = samples,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            });
        }

        internal void ShowMessage(string caption, string message)
        {
            label.Text = caption;
            samples.Children.Clear();
            samples.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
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
                Margin = new Thickness(0, 3, 4, 0)
            };
            border.SetResourceReference(Border.BorderBrushProperty, SystemColors.ControlDarkBrushKey);
            border.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.FileTabBackgroundBrushKey);
            return border;
        }
    }
}
