using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace RelatedTabs
{
    internal sealed class GroupedTabPresentation
    {
        private const string DocumentTabItemType = "Microsoft.VisualStudio.PlatformUI.Shell.Controls.DocumentTabItem";
        private const string DragHeaderType = "Microsoft.VisualStudio.PlatformUI.Shell.Controls.DragUndockHeader";
        private readonly List<GroupVisual> applied = new List<GroupVisual>();
        private readonly HashSet<UIElement> inputRoots = new HashSet<UIElement>();
        private readonly HashSet<string> reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly ConditionalWeakTable<IVsWindowFrame, Activation> activations =
            new ConditionalWeakTable<IVsWindowFrame, Activation>();
        private long activationOrder;
        private bool templateUnavailableReported;
        private bool discoveryReported;
        private TitlePress titlePress;
        private bool nativeButtonPress;
        private readonly Action schedule;
        private readonly Action refresh;

        internal GroupedTabPresentation(Action schedule, Action refresh = null)
        {
            this.schedule = schedule;
            this.refresh = refresh ?? schedule;
        }

        internal void Render(IEnumerable<TabFamily> families, TabAppearance appearance, ShellTabAdapter nativeTabs)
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
#if TABMAGNET_EXPERIMENT
                foreach (KeyValuePair<object, TabItem> entry in items.Take(1))
                {
                    object view = entry.Key;
                    Diag("viewType=" + view?.GetType().FullName
                        + " props=" + string.Join(",", view?.GetType().GetProperties().Select(p => p.Name).Take(40) ?? new string[0]));
                    ItemsControl owner = ItemsControl.ItemsControlFromItemContainer(entry.Value);
                    Diag("ownerType=" + owner?.GetType().FullName
                        + " base=" + owner?.GetType().BaseType?.FullName
                        + " selectedIndex=" + (owner as Selector)?.SelectedIndex
                        + " selectedContent=" + (owner as TabControl)?.SelectedContent?.GetType().Name);
                }
#endif
            }
#if TABMAGNET_EXPERIMENT
            foreach (KeyValuePair<object, TabItem> entry in items)
            {
                TabItem item = entry.Value;
                ItemsControl owner = ItemsControl.ItemsControlFromItemContainer(item);
                Diag("tab=" + Describe(entry.Key) + " isSelected=" + item.IsSelected
                    + " ownerSelected=" + Describe((owner as Selector)?.SelectedItem)
                    + " width=" + item.ActualWidth.ToString("F0")
                    + " maxWidth=" + item.MaxWidth.ToString("F0")
                    + " visibility=" + item.Visibility
                    + " isVisible=" + item.IsVisible
                    + " opacity=" + item.Opacity
                    + " dataContext=" + Describe(item.DataContext)
                    + " owner=" + owner?.GetType().Name);
            }
#endif

            bool pinnedOrderChanged = false;
            foreach (TabFamily family in familyList)
            {
                if (family.Tabs.Any(tab => !items.ContainsKey(tab.View)))
                    continue;
                GroupVisual current = applied.FirstOrDefault(group => family.Tabs.All(tab =>
                    group.Family.Tabs.Any(old => ReferenceEquals(old.View, tab.View))));
                pinnedOrderChanged |= nativeTabs.KeepPinnedFamilyTogether(family, current?.RepresentativeView);
            }
            if (pinnedOrderChanged)
                items = FindNativeTabs();

            List<GroupVisual> next = new List<GroupVisual>();
            foreach (TabFamily family in familyList)
            {
                if (family.Tabs.Any(tab => !items.ContainsKey(tab.View)))
                    continue;

                TabItem[] siblings = family.Tabs.Select(tab => items[tab.View]).ToArray();
                int selected = Array.FindIndex(siblings, item => item.IsSelected);
                int representative = FindRepresentative(family, selected);
#if TABMAGNET_EXPERIMENT
                Diag("family=" + family.Name + " selected=" + selected + " representative=" + representative
                    + " members=" + string.Join(",", family.Tabs.Select(Describe)));
#endif
                GroupVisual existing = applied.FirstOrDefault(group =>
                    group.Matches(family, siblings, representative, selected >= 0));
                next.Add(existing ?? new GroupVisual(family, siblings, representative, selected >= 0, appearance, schedule));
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
#if TABMAGNET_EXPERIMENT
                Diag("apply=" + group.Family.Name + " rep=" + group.RepresentativeDescription);
#endif
                try
                {
                    if (!group.Apply(OpenTab, ResolveLastFile))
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
            UpdateInputRoots();
        }

        internal void Reset()
        {
            foreach (GroupVisual group in applied)
                group.Restore();
            applied.Clear();
            titlePress = null;
            UpdateInputRoots();
        }

        private void UpdateInputRoots()
        {
            HashSet<UIElement> current = new HashSet<UIElement>(applied.Select(group => group.InputRoot)
                .Where(root => root != null));
            foreach (UIElement root in inputRoots)
                if (!current.Contains(root))
                {
                    root.RemoveHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(HandleHeaderPress));
                    root.RemoveHandler(Mouse.PreviewMouseMoveEvent, new MouseEventHandler(HandleHeaderMove));
                    root.RemoveHandler(Mouse.PreviewMouseUpEvent, new MouseButtonEventHandler(HandleHeaderRelease));
                }
            foreach (UIElement root in current)
                if (!inputRoots.Contains(root))
                {
                    root.AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(HandleHeaderPress), true);
                    root.AddHandler(Mouse.PreviewMouseMoveEvent, new MouseEventHandler(HandleHeaderMove), true);
                    root.AddHandler(Mouse.PreviewMouseUpEvent, new MouseButtonEventHandler(HandleHeaderRelease), true);
                }
            if (titlePress != null && !current.Contains(titlePress.Root))
                titlePress = null;
            inputRoots.Clear();
            inputRoots.UnionWith(current);
        }

        private void HandleHeaderPress(object sender, MouseButtonEventArgs args)
        {
            if (args.ChangedButton != MouseButton.Left)
                return;

            titlePress = null;
            nativeButtonPress = false;
            DependencyObject element = args.OriginalSource as DependencyObject;
            bool buttonFound = false;
            bool pinFound = false;
            while (element != null)
            {
                buttonFound |= element is ButtonBase;
                pinFound |= element is ButtonBase button && button.Name.IndexOf("PinButton", StringComparison.OrdinalIgnoreCase) >= 0;
                if (pinFound && element is TabItem pinTab)
                {
                    GroupVisual pinnedGroup = applied.FirstOrDefault(group => group.Contains(pinTab));
                    if (pinnedGroup != null)
                    {
                        args.Handled = true;
                        UIElement root = (UIElement)sender;
                        titlePress = new TitlePress(root, args.GetPosition(root), () => ToggleGroupPin(pinnedGroup), true);
                        return;
                    }
                }
                if (buttonFound && element is TabItem nativeTab &&
                    applied.Any(group => group.Contains(nativeTab)))
                    nativeButtonPress = true;
                HeaderNavigation navigation = (HeaderNavigation)element.GetValue(CompositeHeader.NavigationProperty);
                if (navigation != null)
                {
                    if (!(navigation.Marker is GroupVisual group) || !applied.Contains(group))
                        return;

                    // Capture the target before native tab selection can replace the header.
                    Action activate = navigation.Resolve();
                    if (navigation.AllowDrag)
                    {
                        UIElement root = (UIElement)sender;
                        titlePress = new TitlePress(root, args.GetPosition(root), activate);
                        schedule();
                        return;
                    }

                    args.Handled = true;
                    if (args.ClickCount == 1)
                    {
                        UIElement root = (UIElement)sender;
                        titlePress = new TitlePress(root, args.GetPosition(root), activate, true);
                    }
                    return;
                }
                element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            }
        }

        private void HandleHeaderMove(object sender, MouseEventArgs args)
        {
            if (titlePress != null && (!ReferenceEquals(titlePress.Root, sender)
                || titlePress.HasMoved(args.GetPosition(titlePress.Root))))
                titlePress = null;
        }

        private void HandleHeaderRelease(object sender, MouseButtonEventArgs args)
        {
            if (args.ChangedButton != MouseButton.Left)
                return;

            if (nativeButtonPress)
            {
                nativeButtonPress = false;
                ((UIElement)sender).Dispatcher.BeginInvoke(DispatcherPriority.Loaded, refresh);
            }
            TitlePress press = titlePress;
            titlePress = null;
            if (press?.Suffix == true)
                args.Handled = true;
            if (press != null && ReferenceEquals(press.Root, sender)
                && !press.HasMoved(args.GetPosition(press.Root)))
                press.Root.Dispatcher.BeginInvoke(DispatcherPriority.Input, press.Activate);
        }

        internal void RememberActiveFrame(IVsWindowFrame frame)
        {
            if (frame != null)
                activations.GetValue(frame, key => new Activation()).Order = ++activationOrder;
        }

        private void ToggleGroupPin(GroupVisual group)
        {
            List<Tab> members = group.Family.Tabs;
            PropertyInfo[] properties = members.Select(tab => tab.View.GetType().GetProperty("IsPinned")).ToArray();
            if (properties.Any(property => property == null || !property.CanWrite))
                return;
            bool[] previous = members.Select((tab, index) => (bool)properties[index].GetValue(tab.View)).ToArray();
            bool pinned = !previous.All(value => value);
            Reset();
            try
            {
                for (int index = 0; index < members.Count; index++)
                    properties[index].SetValue(members[index].View, pinned);
            }
            catch (Exception error) when (error is TargetInvocationException || error is System.Runtime.InteropServices.COMException)
            {
                for (int index = 0; index < members.Count; index++)
                    properties[index].SetValue(members[index].View, previous[index]);
                ActivityLog.LogWarning("Tab Magnet", "Could not pin the composite tab: " + error.GetBaseException().Message);
            }
            finally
            {
                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, refresh);
            }
        }

        private int FindRepresentative(TabFamily family, int selected)
        {
            if (selected >= 0)
            {
                RememberActiveFrame(family.Tabs[selected].Frame);
                return selected;
            }
            int representative = 0;
            long highestOrder = 0;
            for (int index = 0; index < family.Tabs.Count; index++)
            {
                Activation activation;
                if (activations.TryGetValue(family.Tabs[index].Frame, out activation)
                    && activation.Order > highestOrder)
                {
                    highestOrder = activation.Order;
                    representative = index;
                }
            }
            return representative;
        }

        private Action ResolveLastFile(TabFamily family)
        {
            Tab lastFile = family.Tabs[FindRepresentative(family, -1)];
            return () => OpenTab(lastFile);
        }

        private void OpenTab(Tab tab)
        {
            PropertyInfo selected = tab.View.GetType().GetProperty("IsSelected");
            if (selected?.GetValue(tab.View) is bool active && active)
                return;
            // Let the shell activate the editor with its native tab fully restored.
            foreach (GroupVisual group in applied.Where(group => group.Family.Tabs.Any(member => ReferenceEquals(member.Frame, tab.Frame))).ToList())
            {
                group.Restore();
                applied.Remove(group);
            }
            UpdateInputRoots();
            try
            {
                int result = tab.Frame.Show();
                if (ErrorHandler.Succeeded(result))
                {
                    RememberActiveFrame(tab.Frame);
                    return;
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // The editor may have been closed since the input was queued.
            }
            finally
            {
                // Wait for queued activation and layout work to finish before regrouping.
                // Rebuilding while Show is still changing selection can hide the editor.
                System.Windows.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, refresh);
            }
            ActivityLog.LogWarning("Tab Magnet", "Visual Studio could not activate the selected editor.");
        }

        private sealed class Activation
        {
            internal long Order;
        }

        private sealed class TitlePress
        {
            internal readonly UIElement Root;
            private readonly Point origin;
            internal readonly Action Activate;
            internal readonly bool Suffix;

            internal TitlePress(UIElement root, Point origin, Action activate, bool suffix = false)
            {
                Root = root;
                this.origin = origin;
                Activate = activate;
                Suffix = suffix;
            }

            internal bool HasMoved(Point position) =>
                Math.Abs(origin.X - position.X) >= SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(origin.Y - position.Y) >= SystemParameters.MinimumVerticalDragDistance;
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

        private static void Diag(string message)
        {
#if TABMAGNET_EXPERIMENT
            ActivityLog.LogInformation("Tab Magnet diag", message);
#endif
        }

        private static string Describe(object view)
        {
            if (view == null)
                return "null";
            string title = view.GetType().GetProperty("Title")?.GetValue(view) as string;
            if (!string.IsNullOrEmpty(title))
                return title;
#if TABMAGNET_EXPERIMENT
            return view.GetType().Name + "#" + (view.GetHashCode() & 0xffff).ToString("x4");
#else
            return "?";
#endif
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

        private static ContentPresenter FindTitlePresenter(TabItem item, object view)
        {
            object title = view.GetType().GetProperty("Title")?.GetValue(view);
            if (title == null)
                return null;

            ContentPresenter result = null;
            foreach (ContentPresenter presenter in VisualDescendants(item).OfType<ContentPresenter>())
            {
                if (presenter.ContentTemplate == null || !ReferenceEquals(presenter.Content, title)
                    || !HasDragHeader(presenter, item))
                    continue;
                if (result != null)
                    return null;
                result = presenter;
            }
            return result;
        }

        private static bool HasDragHeader(DependencyObject visual, TabItem tab)
        {
            for (DependencyObject parent = VisualTreeHelper.GetParent(visual); parent != null && parent != tab;
                parent = VisualTreeHelper.GetParent(parent))
                if (parent.GetType().FullName == DragHeaderType)
                    return true;
            return false;
        }

        private sealed class GroupVisual
        {
            internal readonly TabFamily Family;
            private readonly TabItem[] items;
            private readonly int representative;
            private readonly bool selected;
            private readonly TabAppearance appearance;
            private readonly Action schedule;
            private ContentPresenter titlePresenter;
            private DataTemplate previousTitle;
            private DataTemplate compositeTitle;
            private ItemContainerGenerator generator;
            private bool refreshingHiddenTabs;
            private object previousToolTipTarget;
            private object previousToolTipPlacement;
            private object previousNativeTip;
            private bool nativeTipWasLocal;
            private bool tipOverridden;
            private double originalMaxWidth;
            private bool maxWidthChanged;
            private readonly List<KeyValuePair<FrameworkElement, bool>> suppressedTips = new List<KeyValuePair<FrameworkElement, bool>>();
            private readonly List<IDisposable> nativeButtonTips = new List<IDisposable>();
            private readonly List<HiddenTab> hidden = new List<HiddenTab>();
            internal UIElement InputRoot => PresentationSource.FromVisual(items[representative])?.RootVisual as UIElement;
            internal bool Contains(TabItem item) => items.Contains(item);
            internal object RepresentativeView => Family.Tabs[representative].View;
            internal string RepresentativeDescription => Describe(Family.Tabs[representative].View)
                + " isSelected=" + items[representative].IsSelected
                + " ownerSelected=" + Describe((ItemsControl.ItemsControlFromItemContainer(items[representative]) as Selector)?.SelectedItem);

            internal GroupVisual(TabFamily family, TabItem[] items, int representative, bool selected,
                TabAppearance appearance, Action schedule)
            {
                Family = family;
                this.items = items;
                this.representative = representative;
                this.selected = selected;
                this.appearance = appearance;
                this.schedule = schedule;
            }

            internal bool Matches(TabFamily family, TabItem[] siblings, int currentRepresentative, bool isSelected)
            {
                return representative == currentRepresentative && selected == isSelected
                    && Family.Name == family.Name && items.SequenceEqual(siblings)
                    && titlePresenter != null && items[representative].IsAncestorOf(titlePresenter)
                    && ReferenceEquals(titlePresenter.ContentTemplate, compositeTitle)
                    && Family.Tabs.Select(tab => tab.FileName).SequenceEqual(family.Tabs.Select(tab => tab.FileName));
            }

            internal bool Apply(Action<Tab> open, Func<TabFamily, Action> resolveLastFile)
            {
                Tab anchor = Family.Tabs[representative];
                TabItem visible = items[representative];
                titlePresenter = FindTitlePresenter(visible, anchor.View);
                if (titlePresenter == null)
                    return false;
                double chromeWidth = Math.Max(0, visible.ActualWidth - titlePresenter.ActualWidth);

                // The view's title template is also used by the tab list, previews, and other shell surfaces.
                previousTitle = titlePresenter.ContentTemplate;
                compositeTitle = CreateHeader(open, resolveLastFile);
                titlePresenter.SetCurrentValue(ContentPresenter.ContentTemplateProperty, compositeTitle);

                titlePresenter.ApplyTemplate();
                int count = VisualDescendants(titlePresenter).OfType<Button>().Count(button => ReferenceEquals(button.Tag, this));
                if (count != items.Length)
                    return false;

                CompositeHeader composite = VisualDescendants(titlePresenter).OfType<CompositeHeader>().Single();
                if (!double.IsInfinity(visible.MaxWidth))
                {
                    originalMaxWidth = visible.MaxWidth;
                    double suffixWidth = 0;
                    for (int index = 1; index < composite.Children.Count; index++)
                    {
                        composite.Children[index].Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        suffixWidth += composite.Children[index].DesiredSize.Width;
                    }
                    double extraWidth = suffixWidth + appearance.NameGap;
                    composite.MaxWidth = Math.Max(1, originalMaxWidth - chromeWidth + extraWidth);
                    visible.SetCurrentValue(FrameworkElement.MaxWidthProperty, originalMaxWidth + extraWidth);
                    maxWidthChanged = true;
                }
                previousToolTipTarget = visible.ReadLocalValue(ToolTipService.PlacementTargetProperty);
                previousToolTipPlacement = visible.ReadLocalValue(ToolTipService.PlacementProperty);
                visible.SetValue(ToolTipService.PlacementTargetProperty, visible);
                visible.SetValue(ToolTipService.PlacementProperty, PlacementMode.Bottom);
                previousNativeTip = visible.GetValue(ToolTipService.ToolTipProperty);
                nativeTipWasLocal = visible.ReadLocalValue(ToolTipService.ToolTipProperty) != DependencyProperty.UnsetValue;
                if (previousNativeTip is ToolTip oldTip)
                    oldTip.IsOpen = false;
                visible.SetCurrentValue(ToolTipService.ToolTipProperty, null);
                tipOverridden = true;
                SuppressNativeTips();
                visible.LayoutUpdated += OnTabLayoutUpdated;
                for (int index = 0; index < items.Length; index++)
                {
                    if (index == representative)
                        continue;
                    hidden.Add(new HiddenTab(Family.Tabs[index].View, items[index]));
                }
                generator = ItemsControl.ItemsControlFromItemContainer(visible)?.ItemContainerGenerator;
                if (generator != null)
                {
                    generator.ItemsChanged += OnItemsChanged;
                    generator.StatusChanged += OnGeneratorStatusChanged;
                }
                RefreshHiddenTabs();
                foreach (TabItem item in items)
                    item.Unloaded += OnContainerUnloaded;
#if TABMAGNET_EXPERIMENT
                Diag("applied=" + Family.Name + " rep=" + representative + " titlePresenter=" + (titlePresenter != null)
                    + " originalMaxWidth=" + originalMaxWidth + " maxWidthChanged=" + maxWidthChanged
                    + " hidden=" + hidden.Count);
#endif
                return true;
            }

            private void OnTabLayoutUpdated(object sender, EventArgs args) => SuppressNativeTips();

            private void SuppressNativeTips()
            {
                foreach (FrameworkElement element in items.SelectMany(VisualDescendants).OfType<FrameworkElement>().Distinct())
                {
                    if (element.GetValue(ToolTipService.ToolTipProperty) is ToolTip existingTip)
                        existingTip.IsOpen = false;
                    if (suppressedTips.Any(entry => ReferenceEquals(entry.Key, element)))
                    {
                        element.SetCurrentValue(ToolTipService.IsEnabledProperty, false);
                        continue;
                    }
                    suppressedTips.Add(new KeyValuePair<FrameworkElement, bool>(element, ToolTipService.GetIsEnabled(element)));
                    element.SetCurrentValue(ToolTipService.IsEnabledProperty, false);
                    element.ToolTipOpening += SuppressTipOpening;
                    if (element is ButtonBase nativeButton && !ReferenceEquals(nativeButton.Tag, this))
                    {
                        string text = System.Windows.Automation.AutomationProperties.GetName(nativeButton);
                        if (string.IsNullOrWhiteSpace(text))
                            text = nativeButton.ToolTip as string;
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            LanguageResources language = LanguageResources.Find(LanguageResources.DefaultCode);
                            if (nativeButton.Name.IndexOf("PinButton", StringComparison.OrdinalIgnoreCase) >= 0)
                                text = language.Get("Tab.PinGroup");
                            else if (nativeButton.Name.IndexOf("Close", StringComparison.OrdinalIgnoreCase) >= 0
                                || nativeButton.Name == "HideButton")
                                text = language.Get("Tab.Close");
                        }
                        if (!string.IsNullOrWhiteSpace(text))
                            nativeButtonTips.Add(CompositeHeader.AttachNativeTip(nativeButton, text));
                    }
                }
            }

            internal void RefreshHiddenTabs()
            {
                if (refreshingHiddenTabs)
                    return;

                refreshingHiddenTabs = true;
                try
                {
                    foreach (HiddenTab sibling in hidden)
                        sibling.Hide(generator?.ContainerFromItem(sibling.View) as TabItem);
                }
                finally
                {
                    refreshingHiddenTabs = false;
                }
            }

            internal void Restore()
            {
                items[representative].LayoutUpdated -= OnTabLayoutUpdated;
                if (maxWidthChanged)
                {
                    items[representative].SetCurrentValue(FrameworkElement.MaxWidthProperty, originalMaxWidth);
                    maxWidthChanged = false;
                }
                foreach (IDisposable tip in nativeButtonTips)
                    tip.Dispose();
                nativeButtonTips.Clear();
                foreach (KeyValuePair<FrameworkElement, bool> entry in suppressedTips)
                {
                    entry.Key.ToolTipOpening -= SuppressTipOpening;
                    entry.Key.SetCurrentValue(ToolTipService.IsEnabledProperty, entry.Value);
                }
                suppressedTips.Clear();
                if (generator != null)
                {
                    generator.ItemsChanged -= OnItemsChanged;
                    generator.StatusChanged -= OnGeneratorStatusChanged;
                    generator = null;
                }
                foreach (TabItem item in items)
                    item.Unloaded -= OnContainerUnloaded;
                foreach (HiddenTab sibling in hidden)
                    sibling.Restore();
                hidden.Clear();
                if (titlePresenter != null)
                {
                    TabItem visible = items[representative];
                    if (tipOverridden)
                    {
                        if (nativeTipWasLocal)
                            visible.SetCurrentValue(ToolTipService.ToolTipProperty, previousNativeTip);
                        else
                            visible.ClearValue(ToolTipService.ToolTipProperty);
                        tipOverridden = false;
                    }
                    if (ReferenceEquals(visible.GetValue(ToolTipService.PlacementTargetProperty), visible))
                    {
                        if (previousToolTipTarget == DependencyProperty.UnsetValue)
                            visible.ClearValue(ToolTipService.PlacementTargetProperty);
                        else
                            visible.SetValue(ToolTipService.PlacementTargetProperty, previousToolTipTarget);
                        if (previousToolTipPlacement == DependencyProperty.UnsetValue)
                            visible.ClearValue(ToolTipService.PlacementProperty);
                        else
                            visible.SetValue(ToolTipService.PlacementProperty, previousToolTipPlacement);
                    }
                    if (ReferenceEquals(titlePresenter.ContentTemplate, compositeTitle))
                        titlePresenter.SetCurrentValue(ContentPresenter.ContentTemplateProperty, previousTitle);
                    titlePresenter = null;
                    previousTitle = null;
                    compositeTitle = null;
                }
            }

            private void OnContainerUnloaded(object sender, RoutedEventArgs args) => schedule();

            private static void SuppressTipOpening(object sender, ToolTipEventArgs args) => args.Handled = true;

            // Moving tabs can regenerate the hidden member's WPF container before the drag ends.
            private void OnItemsChanged(object sender, ItemsChangedEventArgs args) => RefreshHiddenTabs();

            private void OnGeneratorStatusChanged(object sender, EventArgs args)
            {
                if (generator?.Status == GeneratorStatus.ContainersGenerated)
                    RefreshHiddenTabs();
            }

            private DataTemplate CreateHeader(Action<Tab> open, Func<TabFamily, Action> resolveLastFile)
            {
                List<HeaderButton> buttons = Family.Tabs.Select(tab =>
                    new HeaderButton(Family.SuffixOf(tab), System.IO.Path.Combine(tab.Directory, tab.FileName), () => open(tab))).ToList();
                return TabHeaderTemplate.Create(Family.Name, buttons, representative, appearance, this,
                    selected, () => resolveLastFile(Family));
            }
        }

        private sealed class HiddenTab
        {
            // The native panel can reset Visibility when recomputing tab overflow.
            // Suppress drawing and its layout slot independently of that state.
            private static readonly KeyValuePair<DependencyProperty, object>[] Overrides =
            {
                // Keep the measured row height so native dragging can place this hidden item in its row.
                // VS 2026 overflow collapses a zero-width tab to Visibility=Collapsed, which blanks the
                // document group's editor; a 1px slot avoids that collapse while remaining invisible.
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MinWidthProperty, 0.0),
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MaxWidthProperty, 1.0),
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.WidthProperty, 1.0),
                new KeyValuePair<DependencyProperty, object>(FrameworkElement.MarginProperty, new Thickness(0)),
                new KeyValuePair<DependencyProperty, object>(UIElement.OpacityProperty, 0.0),
                new KeyValuePair<DependencyProperty, object>(UIElement.IsHitTestVisibleProperty, false),
                new KeyValuePair<DependencyProperty, object>(Control.IsTabStopProperty, false)
            };

            internal readonly object View;
            private TabItem item;
            private object[] originals;

            internal HiddenTab(object view, TabItem item)
            {
                View = view;
                Capture(item);
            }

            internal void Hide(TabItem replacement)
            {
                if (replacement != null && !ReferenceEquals(item, replacement))
                {
                    Restore();
                    Capture(replacement);
                }
                if (item == null)
                    return;
                if (item.DataContext != null && !ReferenceEquals(item.DataContext, View))
                {
                    Restore();
                    return;
                }
                if (item.IsSelected)
                {
                    TabItem selectedContainer = item;
                    Restore();
                    Capture(selectedContainer);
#if TABMAGNET_EXPERIMENT
                    Diag("skipSelected=" + Describe(View) + " isSelected=" + item.IsSelected);
#endif
                    return;
                }
#if TABMAGNET_EXPERIMENT
                Diag("hide=" + Describe(View) + " isSelected=" + item.IsSelected + " width=" + item.ActualWidth.ToString("F0"));
#endif
                bool layoutChanged = false;
                foreach (KeyValuePair<DependencyProperty, object> entry in Overrides)
                {
                    if (!Equals(item.GetValue(entry.Key), entry.Value))
                    {
                        item.SetCurrentValue(entry.Key, entry.Value);
                        layoutChanged = true;
                    }
                }
                if (layoutChanged && VisualTreeHelper.GetParent(item) is Panel panel)
                    panel.InvalidateMeasure();
            }

            internal void Restore()
            {
                if (item == null)
                    return;
                for (int index = Overrides.Length - 1; index >= 0; index--)
                {
                    KeyValuePair<DependencyProperty, object> entry = Overrides[index];
                    if (Equals(item.GetValue(entry.Key), entry.Value))
                        item.SetCurrentValue(entry.Key, originals[index]);
                }
                item = null;
                originals = null;
            }

            private void Capture(TabItem container)
            {
                item = container;
                originals = Overrides.Select(entry => container.GetValue(entry.Key)).ToArray();
            }
        }
    }
}
