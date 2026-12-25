using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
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
        private readonly Action schedule;

        internal GroupedTabPresentation(Action schedule)
        {
            this.schedule = schedule;
        }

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
                next.Add(existing ?? new GroupVisual(family, siblings, representative, appearance, schedule));
            }

            foreach (GroupVisual previous in applied)
                if (!next.Contains(previous))
                    previous.Restore();
            applied.RemoveAll(previous => !next.Contains(previous));

            foreach (GroupVisual group in next)
            {
                if (applied.Contains(group))
                {
                    group.RefreshHiddenTabs();
                    continue;
                }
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
            private readonly Action schedule;
            private PropertyInfo titleProperty;
            private object previousTitle;
            private bool templateApplied;
            private readonly List<HiddenTab> hidden = new List<HiddenTab>();

            internal GroupVisual(TabFamily family, TabItem[] items, int representative, TabAppearance appearance,
                Action schedule)
            {
                Family = family;
                this.items = items;
                this.representative = representative;
                this.appearance = appearance;
                this.schedule = schedule;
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
                    hidden.Add(new HiddenTab(items[index]));
                }
                RefreshHiddenTabs();
                foreach (TabItem item in items)
                    item.Unloaded += OnContainerUnloaded;
                return true;
            }

            internal void RefreshHiddenTabs()
            {
                foreach (HiddenTab sibling in hidden)
                    sibling.Hide();
            }

            internal void Restore()
            {
                foreach (TabItem item in items)
                    item.Unloaded -= OnContainerUnloaded;
                foreach (HiddenTab sibling in hidden)
                    sibling.Restore();
                hidden.Clear();
                if (templateApplied)
                {
                    templateApplied = false;
                    titleProperty.SetValue(Family.Tabs[representative].View, previousTitle);
                }
            }

            private void OnContainerUnloaded(object sender, RoutedEventArgs args) => schedule();

            private DataTemplate CreateHeader(Action<Tab> open)
            {
                List<HeaderButton> buttons = Family.Tabs.Select(tab =>
                    new HeaderButton(Family.SuffixOf(tab), tab.FileName, () => open(tab))).ToList();
                return TabHeaderTemplate.Create(Family.Name, buttons, representative, appearance, this,
                    items[representative].IsSelected);
            }
        }

        private sealed class HiddenTab
        {
            // The native panel can reset Visibility when recomputing tab overflow.
            // Suppress drawing and its layout slot independently of that state.
            private static readonly KeyValuePair<DependencyProperty, object>[] Overrides =
            {
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MinWidthProperty, 0.0),
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MinHeightProperty, 0.0),
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MaxWidthProperty, 0.0),
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MaxHeightProperty, 0.0),
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MarginProperty, new Thickness(0)),
                new KeyValuePair<DependencyProperty, object>(UIElement.OpacityProperty, 0.0),
                new KeyValuePair<DependencyProperty, object>(UIElement.IsHitTestVisibleProperty, false),
                new KeyValuePair<DependencyProperty, object>(Control.IsTabStopProperty, false)
            };

            private readonly TabItem item;
            private readonly object[] originals;

            internal HiddenTab(TabItem item)
            {
                this.item = item;
                originals = Overrides.Select(entry => item.GetValue(entry.Key)).ToArray();
            }

            internal void Hide()
            {
                foreach (KeyValuePair<DependencyProperty, object> entry in Overrides)
                    if (!Equals(item.GetValue(entry.Key), entry.Value))
                        item.SetCurrentValue(entry.Key, entry.Value);
            }

            internal void Restore()
            {
                for (int index = Overrides.Length - 1; index >= 0; index--)
                {
                    KeyValuePair<DependencyProperty, object> entry = Overrides[index];
                    if (Equals(item.GetValue(entry.Key), entry.Value))
                        item.SetCurrentValue(entry.Key, originals[index]);
                }
            }
        }
    }
}
