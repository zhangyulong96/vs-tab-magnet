using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;

namespace RelatedTabs
{
    internal sealed class GroupedTabPresentation
    {
        private const string DocumentTabItemType = "Microsoft.VisualStudio.PlatformUI.Shell.Controls.DocumentTabItem";
        private readonly List<GroupVisual> applied = new List<GroupVisual>();
        private readonly HashSet<string> reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool templateUnavailableReported;
        private bool discoveryReported;

        internal void Render(IEnumerable<TabFamily> families, TabAppearance appearance)
        {
            List<TabFamily> familyList = families.ToList();
            if (familyList.Count == 0)
            {
                Reset();
                return;
            }

            Dictionary<object, TabItem> items = FindNativeTabs();
            if (!discoveryReported)
            {
                discoveryReported = true;
                ActivityLog.LogInformation("Tab Magnet", "Native editor tab containers: " + items.Count);
            }
            List<GroupVisual> next = new List<GroupVisual>();
            foreach (TabFamily family in familyList)
            {
                if (family.Tabs.Any(tab => !items.ContainsKey(tab.View)))
                    continue;

                TabItem[] siblings = family.Tabs.Select(tab => items[tab.View]).ToArray();
                int selected = Array.FindIndex(siblings, item => item.IsSelected);
                int representative = selected < 0 ? 0 : selected;
                GroupVisual existing = applied.FirstOrDefault(group => group.Matches(family, siblings, representative));
                next.Add(existing ?? new GroupVisual(family, siblings, representative, appearance));
            }

            foreach (GroupVisual previous in applied)
                if (!next.Contains(previous))
                    previous.Restore();
            applied.RemoveAll(previous => !next.Contains(previous));

            foreach (GroupVisual group in next)
            {
                if (applied.Contains(group))
                    continue;
                try
                {
                    if (!group.Apply(OpenTab))
                    {
                        if (!templateUnavailableReported)
                        {
                            templateUnavailableReported = true;
                            ActivityLog.LogInformation("Tab Magnet", "A native tab did not expose a compatible title presenter.");
                        }
                        group.Restore();
                        continue;
                    }
                    applied.Add(group);
                    string suffixes = string.Join(" / ", group.Family.Tabs.Select(group.Family.SuffixOf));
                    if (reported.Add(suffixes))
                        ActivityLog.LogInformation("Tab Magnet", "Verified composite editor tab: " + suffixes);
                }
                catch
                {
                    group.Restore();
                    throw;
                }
            }
        }

        internal void Reset()
        {
            foreach (GroupVisual group in applied)
                group.Restore();
            applied.Clear();
        }

        private static void OpenTab(Tab tab)
        {
            int result = tab.Frame.Show();
            if (ErrorHandler.Failed(result))
                ActivityLog.LogWarning("Tab Magnet", "Visual Studio could not activate the selected editor.");
        }

        private static Dictionary<object, TabItem> FindNativeTabs()
        {
            Dictionary<object, TabItem> found = new Dictionary<object, TabItem>();
            HashSet<DependencyObject> roots = new HashSet<DependencyObject>();
            foreach (PresentationSource source in PresentationSource.CurrentSources)
                if (source.RootVisual != null)
                    roots.Add(source.RootVisual);
            if (Application.Current != null)
                foreach (Window window in Application.Current.Windows)
                    roots.Add(window);

            foreach (DependencyObject root in roots)
            {
                foreach (DependencyObject element in VisualDescendants(root))
                {
                    TabItem item = element as TabItem;
                    if (item == null || item.GetType().FullName != DocumentTabItemType)
                        continue;
                    PropertyInfo member = item.GetType().GetProperty("View");
                    object view = member?.GetValue(item);
                    if (view != null)
                        found[view] = item;
                }
            }
            return found;
        }

        private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject root)
        {
            Stack<DependencyObject> pending = new Stack<DependencyObject>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                DependencyObject current = pending.Pop();
                yield return current;
                for (int index = VisualTreeHelper.GetChildrenCount(current) - 1; index >= 0; index--)
                    pending.Push(VisualTreeHelper.GetChild(current, index));
            }
        }

        private sealed class GroupVisual
        {
            internal readonly TabFamily Family;
            private readonly TabItem[] items;
            private readonly int representative;
            private readonly TabAppearance appearance;
            private PropertyInfo titleProperty;
            private object previousTitle;
            private bool templateApplied;
            private readonly Dictionary<TabItem, Visibility> hidden = new Dictionary<TabItem, Visibility>();

            internal GroupVisual(TabFamily family, TabItem[] items, int representative, TabAppearance appearance)
            {
                Family = family;
                this.items = items;
                this.representative = representative;
                this.appearance = appearance;
            }

            internal bool Matches(TabFamily family, TabItem[] siblings, int selected)
            {
                return representative == selected && Family.Name == family.Name && items.SequenceEqual(siblings)
                    && Family.Tabs.Select(tab => tab.FileName).SequenceEqual(family.Tabs.Select(tab => tab.FileName));
            }

            internal bool Apply(Action<Tab> open)
            {
                Tab anchor = Family.Tabs[representative];
                TabItem visible = items[representative];
                titleProperty = anchor.View.GetType().GetProperty("DocumentTabTitleTemplate");
                if (titleProperty == null || !titleProperty.CanWrite)
                    return false;

                previousTitle = titleProperty.GetValue(anchor.View);
                titleProperty.SetValue(anchor.View, CreateHeader(open));
                templateApplied = true;

                visible.UpdateLayout();
                int count = VisualDescendants(visible).OfType<Button>().Count(button => ReferenceEquals(button.Tag, this));
                if (count != items.Length)
                    return false;

                for (int index = 0; index < items.Length; index++)
                {
                    if (index == representative)
                        continue;
                    TabItem sibling = items[index];
                    hidden.Add(sibling, sibling.Visibility);
                    sibling.SetCurrentValue(UIElement.VisibilityProperty, Visibility.Collapsed);
                }
                return hidden.Keys.All(sibling => sibling.Visibility == Visibility.Collapsed);
            }

            internal void Restore()
            {
                foreach (KeyValuePair<TabItem, Visibility> sibling in hidden)
                    sibling.Key.SetCurrentValue(UIElement.VisibilityProperty, sibling.Value);
                hidden.Clear();
                if (templateApplied)
                {
                    templateApplied = false;
                    titleProperty.SetValue(Family.Tabs[representative].View, previousTitle);
                }
            }

            private DataTemplate CreateHeader(Action<Tab> open)
            {
                FrameworkElementFactory row = new FrameworkElementFactory(typeof(StackPanel));
                row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
                row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                FrameworkElementFactory name = new FrameworkElementFactory(typeof(TextBlock));
                name.SetValue(TextBlock.TextProperty, Family.Name);
                name.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, appearance.NameGap, 0));
                name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                row.AppendChild(name);

                for (int index = 0; index < Family.Tabs.Count; index++)
                {
                    Tab tab = Family.Tabs[index];
                    string suffix = Family.SuffixOf(tab);
                    FrameworkElementFactory button = new FrameworkElementFactory(typeof(Button));
                    button.SetValue(FrameworkElement.TagProperty, this);
                    button.SetValue(AutomationProperties.NameProperty, "Open " + tab.FileName);
                    button.SetValue(ContentControl.ContentProperty, suffix);
                    button.SetValue(FrameworkElement.ToolTipProperty, tab.FileName);
                    button.SetValue(Control.TemplateProperty, CreateButtonTemplate());
                    if (index > 0)
                        button.SetValue(FrameworkElement.MarginProperty, new Thickness(appearance.SuffixGap, 0, 0, 0));
                    Brush color;
                    if (appearance.Colors.TryGetValue(suffix, out color))
                        button.SetValue(Control.ForegroundProperty, color);
                    else
                        button.SetBinding(Control.ForegroundProperty, new Binding("Foreground")
                    {
                        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), 1)
                    });
                    if (ReferenceEquals(tab, Family.Tabs[representative]))
                        button.SetValue(Control.FontWeightProperty, FontWeights.Bold);
                    button.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((sender, args) =>
                    {
                        args.Handled = true;
                        open(tab);
                    }));
                    row.AppendChild(button);
                }
                return new DataTemplate { VisualTree = row };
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
                Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Border.BackgroundProperty,
                    new SolidColorBrush(Color.FromArgb(54, 128, 128, 128)), "MagnetButtonBorder"));
                template.Triggers.Add(hover);
                return template;
            }
        }
    }
}
