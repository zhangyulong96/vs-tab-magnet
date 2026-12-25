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


        public CompositeHeader()
        {
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            HeaderLayout layout = GetValue(HeaderProperty) as HeaderLayout;
            if (layout != null && Children.Count > 0 && Children[0] is TextBlock title)
            {
                double suffixWidth = 0;
                for (int index = 1; index < Children.Count; index++)
                {
                    Children[index].Measure(new Size(double.PositiveInfinity, availableSize.Height));
                    suffixWidth += Children[index].DesiredSize.Width;
                }
                double remaining = Math.Max(0, Math.Min(availableSize.Width, MaxWidth) - suffixWidth
                    - title.Margin.Left - title.Margin.Right);
                title.Text = TrimMiddle(layout.Title, title, remaining);
            }
            return base.MeasureOverride(availableSize);
        }

        private static string TrimMiddle(string text, TextBlock style, double width)
        {
            Typeface face = new Typeface(style.FontFamily, style.FontStyle, style.FontWeight, style.FontStretch);
            Func<string, double> measure = value => new FormattedText(value,
                System.Globalization.CultureInfo.CurrentUICulture, style.FlowDirection, face, style.FontSize,
                Brushes.Black, VisualTreeHelper.GetDpi(style).PixelsPerDip).WidthIncludingTrailingWhitespace;
            if (measure(text) <= width)
                return text;
            int[] boundaries = System.Globalization.StringInfo.ParseCombiningCharacters(text);
            int low = 0;
            int high = boundaries.Length;
            string result = "…";
            while (low <= high)
            {
                int keep = (low + high) / 2;
                int left = (keep + 1) / 2;
                int right = keep / 2;
                string candidate = text.Substring(0, left < boundaries.Length ? boundaries[left] : text.Length)
                    + "…" + text.Substring(right > 0 ? boundaries[boundaries.Length - right] : text.Length);
                if (measure(candidate) <= width)
                {
                    result = candidate;
                    low = keep + 1;
                }
                else
                    high = keep - 1;
            }
            return result;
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
            new NativeTabTip(owner, content);
        }

        internal static IDisposable AttachNativeTip(FrameworkElement owner, string content) => new NativeTabTip(owner, content);

        private sealed class NativeTabTip : IDisposable
        {
            private readonly FrameworkElement owner;
            private readonly string content;
            private readonly System.Windows.Threading.DispatcherTimer delay;
            private System.Windows.Forms.ToolTip tip;
            private System.Windows.Forms.Control window;

            internal NativeTabTip(FrameworkElement owner, string content)
            {
                this.owner = owner;
                this.content = content;
                delay = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(550)
                };
                delay.Tick += Show;
                owner.MouseEnter += OnEnter;
                owner.MouseLeave += OnLeave;
                owner.PreviewMouseDown += OnDown;
                owner.Unloaded += OnUnloaded;
            }

            private void OnEnter(object sender, System.Windows.Input.MouseEventArgs args) => delay.Start();
            private void OnLeave(object sender, System.Windows.Input.MouseEventArgs args) => Hide();
            private void OnDown(object sender, System.Windows.Input.MouseButtonEventArgs args) => Hide();
            private void OnUnloaded(object sender, RoutedEventArgs args) => Hide();

            public void Dispose()
            {
                Hide();
                delay.Tick -= Show;
                owner.MouseEnter -= OnEnter;
                owner.MouseLeave -= OnLeave;
                owner.PreviewMouseDown -= OnDown;
                owner.Unloaded -= OnUnloaded;
            }

            private void Show(object sender, EventArgs args)
            {
                delay.Stop();
                if (!owner.IsVisible || !owner.IsMouseOver)
                    return;
                System.Windows.Interop.HwndSource source =
                    PresentationSource.FromVisual(owner) as System.Windows.Interop.HwndSource;
                NativePoint cursor;
                if (source == null || !GetCursorPos(out cursor))
                    return;
                Hide();
                window = new System.Windows.Forms.Control();
                SetParent(window.Handle, source.Handle);
                if (!ScreenToClient(window.Handle, ref cursor))
                {
                    window.Dispose();
                    window = null;
                    return;
                }
                tip = new System.Windows.Forms.ToolTip
                {
                    UseAnimation = false,
                    UseFading = false,
                    ShowAlways = true
                };
                tip.Show(content, window, cursor.X, cursor.Y + 20, 10000);
            }

            private void Hide()
            {
                delay.Stop();
                if (tip == null)
                    return;
                tip.Hide(window);
                tip.Dispose();
                tip = null;
                window.Dispose();
                window = null;
            }

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern IntPtr SetParent(IntPtr child, IntPtr parent);

            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct NativePoint
            {
                internal int X;
                internal int Y;
            }

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
            private static extern bool GetCursorPos(out NativePoint point);

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
            private static extern bool ScreenToClient(IntPtr window, ref NativePoint point);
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
