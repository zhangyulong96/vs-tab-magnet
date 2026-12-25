using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace RelatedTabs
{
    internal static class TabHeaderTemplate
    {
        internal static DataTemplate Create(string title, IReadOnlyList<HeaderButton> suffixes, int active,
            TabAppearance appearance, object marker, bool selected = false)
        {
            FrameworkElementFactory factory = new FrameworkElementFactory(typeof(CompositeHeader));
            factory.SetValue(CompositeHeader.HeaderProperty, new HeaderLayout(title, suffixes, active, appearance,
                marker, selected ? EnvironmentColors.FileTabSelectedTextBrushKey : EnvironmentColors.FileTabTextBrushKey));
            return new DataTemplate { VisualTree = factory };
        }
    }

    public sealed class CompositeHeader : StackPanel
    {
        internal static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
            "Header", typeof(HeaderLayout), typeof(CompositeHeader), new PropertyMetadata(null, HeaderChanged));

        private static readonly ControlTemplate ButtonTemplate = CreateButtonTemplate();

        public CompositeHeader()
        {
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;
        }

        private static void HeaderChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
            CompositeHeader header = (CompositeHeader)element;
            header.Children.Clear();
            HeaderLayout layout = args.NewValue as HeaderLayout;
            if (layout == null)
                return;

            TextBlock title = new TextBlock
            {
                Text = layout.Title,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, layout.Appearance.NameGap, 0)
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, layout.ForegroundKey);
            header.Children.Add(title);
            for (int index = 0; index < layout.Suffixes.Count; index++)
            {
                HeaderButton entry = layout.Suffixes[index];
                TextBlock text = new TextBlock { Text = entry.Suffix, VerticalAlignment = VerticalAlignment.Center };
                Button button = new Button
                {
                    Content = text,
                    Tag = layout.Marker,
                    ToolTip = entry.Description,
                    Template = ButtonTemplate,
                    Margin = new Thickness(index == 0 ? 0 : layout.Appearance.SuffixGap, 0, 0, 0),
                    FontWeight = index == layout.Active ? FontWeights.Bold : FontWeights.Normal
                };
                AutomationProperties.SetName(button, entry.Description);
                Brush color;
                if (layout.Appearance.Colors.TryGetValue(entry.Suffix, out color))
                    text.Foreground = color;
                else
                    text.SetResourceReference(TextBlock.ForegroundProperty, layout.ForegroundKey);
                button.Click += (sender, routed) =>
                {
                    routed.Handled = true;
                    entry.Activate();
                };
                header.Children.Add(button);
            }
        }

        private static ControlTemplate CreateButtonTemplate()
        {
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border), "MagnetButtonBorder");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.PaddingProperty, new Thickness(3, 0, 3, 0));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            border.AppendChild(content);
            ControlTemplate template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            Trigger hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty,
                new SolidColorBrush(Color.FromArgb(54, 128, 128, 128)), "MagnetButtonBorder"));
            template.Triggers.Add(hover);
            return template;
        }
    }

    internal sealed class HeaderLayout
    {
        internal readonly string Title;
        internal readonly IReadOnlyList<HeaderButton> Suffixes;
        internal readonly int Active;
        internal readonly TabAppearance Appearance;
        internal readonly object Marker;
        internal readonly object ForegroundKey;

        internal HeaderLayout(string title, IReadOnlyList<HeaderButton> suffixes, int active,
            TabAppearance appearance, object marker, object foregroundKey)
        {
            Title = title;
            Suffixes = suffixes;
            Active = active;
            Appearance = appearance;
            Marker = marker;
            ForegroundKey = foregroundKey;
        }
    }

    internal sealed class HeaderButton
    {
        internal readonly string Suffix;
        internal readonly string Description;
        internal readonly Action Activate;

        internal HeaderButton(string suffix, string description, Action activate)
        {
            Suffix = suffix;
            Description = description;
            Activate = activate;
        }
    }
}
