using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace RelatedTabs
{
    internal static class TabHeaderTemplate
    {
        internal static DataTemplate Create(string title, IReadOnlyList<HeaderButton> suffixes, int active,
            TabAppearance appearance, object marker, bool selected = false, Func<Action> openTitle = null)
        {
            FrameworkElementFactory factory = new FrameworkElementFactory(typeof(CompositeHeader));
            factory.SetValue(CompositeHeader.HeaderProperty, new HeaderLayout(title, suffixes, active, appearance,
                marker, selected ? EnvironmentColors.FileTabSelectedTextBrushKey : EnvironmentColors.FileTabTextBrushKey,
                openTitle));
            return new DataTemplate { VisualTree = factory };
        }
    }

    public sealed class CompositeHeader : StackPanel
    {
        internal static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
            "Header", typeof(HeaderLayout), typeof(CompositeHeader), new PropertyMetadata(null, HeaderChanged));
        internal static readonly DependencyProperty NavigationProperty = DependencyProperty.RegisterAttached(
            "Navigation", typeof(HeaderNavigation), typeof(CompositeHeader), new PropertyMetadata(null));

        private static readonly ControlTemplate ButtonTemplate = CreateButtonTemplate();
        private static readonly ControlTemplate TipTemplate = CreateTipTemplate();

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
            AttachTip(title, string.Join(Environment.NewLine, System.Linq.Enumerable.Select(layout.Suffixes, entry => entry.Description)));
            if (layout.OpenTitle != null)
                title.SetValue(NavigationProperty, new HeaderNavigation(layout.Marker, layout.OpenTitle, allowDrag: true));
            header.Children.Add(title);
            for (int index = 0; index < layout.Suffixes.Count; index++)
            {
                HeaderButton entry = layout.Suffixes[index];
                TextBlock text = new TextBlock { Text = entry.Suffix, VerticalAlignment = VerticalAlignment.Center };
                Button button = new Button
                {
                    Content = text,
                    Tag = layout.Marker,
                    Template = ButtonTemplate,
                    Margin = new Thickness(index == 0 ? 0 : layout.Appearance.SuffixGap, 0, 0, 0),
                    FontWeight = index == layout.Active ? FontWeights.Bold : FontWeights.Normal
                };
                AttachTip(button, entry.Description);
                if (layout.OpenTitle != null)
                    button.SetValue(NavigationProperty, new HeaderNavigation(layout.Marker, () => entry.Activate));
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

        private static void AttachTip(FrameworkElement owner, string content)
        {
            ToolTip tip = new ToolTip
            {
                Content = content,
                Template = TipTemplate,
                Placement = PlacementMode.Custom,
                PlacementTarget = owner,
                HorizontalOffset = 0,
                VerticalOffset = 0,
                Padding = new Thickness(8, 5, 8, 5)
            };
            tip.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.ToolTipBrushKey);
            tip.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolTipTextBrushKey);
            tip.SetResourceReference(Control.BorderBrushProperty, EnvironmentColors.ToolTipBorderBrushKey);
            owner.ToolTip = tip;
            tip.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
            {
                Point mouse = System.Windows.Input.Mouse.GetPosition(owner);
                return new[] { new CustomPopupPlacement(new Point(mouse.X, mouse.Y + 20), PopupPrimaryAxis.None) };
            };
            ToolTipService.SetPlacement(owner, PlacementMode.Custom);
            ToolTipService.SetPlacementTarget(owner, owner);
            tip.Opened += (sender, args) =>
            {
                tip.PlacementTarget = owner;
                tip.Placement = PlacementMode.Custom;
                if (!owner.IsVisible || PresentationSource.FromVisual(owner) == null)
                    tip.IsOpen = false;
            };
            owner.Unloaded += (sender, args) => tip.IsOpen = false;
        }

        private static ControlTemplate CreateTipTemplate()
        {
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Content")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            text.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.AppendChild(text);
            return new ControlTemplate(typeof(ToolTip)) { VisualTree = border };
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
        internal readonly Func<Action> OpenTitle;

        internal HeaderLayout(string title, IReadOnlyList<HeaderButton> suffixes, int active,
            TabAppearance appearance, object marker, object foregroundKey, Func<Action> openTitle)
        {
            Title = title;
            Suffixes = suffixes;
            Active = active;
            Appearance = appearance;
            Marker = marker;
            ForegroundKey = foregroundKey;
            OpenTitle = openTitle;
        }
    }

    internal sealed class HeaderNavigation
    {
        internal readonly object Marker;
        internal readonly Func<Action> Resolve;
        internal readonly bool AllowDrag;

        internal HeaderNavigation(object marker, Func<Action> resolve, bool allowDrag = false)
        {
            Marker = marker;
            Resolve = resolve;
            AllowDrag = allowDrag;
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
