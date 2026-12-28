using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

[assembly: AssemblyVersion("0.2.20.0")]
[assembly: AssemblyFileVersion("0.2.20.0")]

namespace RelatedTabs
{
    [Guid(RelatedTabsPackage.PackageId)]
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [ProvideOptionPage(typeof(MagnetOptions), "Tab Magnet", "Grouping", 0, 0, true)]
    public sealed class RelatedTabsPackage : AsyncPackage, IVsWindowFrameEvents
    {
#if TABMAGNET_EXPERIMENT
        internal const string PackageId = "bb290739-9295-4300-937f-94a948a2c54f";
        private const string ExperimentalSuffix = "TabMagnet2026Exp";
#else
        internal const string PackageId = "cc396934-a14b-4229-a6d5-85af01c64532";
#endif
        private const string LogSource = "Tab Magnet";
        private IVsUIShell shell;
        private IVsUIShell7 frameEvents;
        private uint subscription;
        private DispatcherTimer timer;
        private ShellTabAdapter tabs;
        private MagnetOptions options;
        private GroupedTabPresentation presentation;
        private TabRules rules;
        private TabAppearance appearance;
        private bool arranging;
        private bool loggedError;

        protected override async Task InitializeAsync(
            CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            object shellService = await GetServiceAsync(typeof(SVsShell));
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (!CanArrangeTabs(shellService as IVsShell))
                return;

            object uiService = await GetServiceAsync(typeof(SVsUIShell));
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            shell = uiService as IVsUIShell;
            frameEvents = uiService as IVsUIShell7;
            if (shell == null || frameEvents == null)
            {
                ActivityLog.LogWarning(LogSource, "The shell does not expose editor frame notifications.");
                return;
            }

            tabs = new ShellTabAdapter();
            presentation = new GroupedTabPresentation(Schedule, () => ArrangeTabs(true));
            options = (MagnetOptions)GetDialogPage(typeof(MagnetOptions));
            LoadRules();
            options.Changed += OptionsChanged;
            timer = new DispatcherTimer(DispatcherPriority.Background);
            timer.Interval = TimeSpan.FromMilliseconds(140);
            timer.Tick += ArrangeOpenTabs;
            subscription = frameEvents.AdviseWindowFrameEvents(this);
            ActivityLog.LogInformation(LogSource, "Listening for editor tabs.");
            Schedule();
        }

        private static bool CanArrangeTabs(IVsShell host)
        {
            if (host == null || ErrorHandler.Failed(host.GetProperty((int)__VSSPROPID5.VSSPROPID_ReleaseVersion,
                out object value)) || !(value is string version))
            {
                ActivityLog.LogWarning(LogSource, "Could not determine the Visual Studio release version.");
                return false;
            }

#if TABMAGNET_EXPERIMENT
            if (version.StartsWith("18.", StringComparison.Ordinal)
                && Environment.GetEnvironmentVariable("TABMAGNET_RUN_EXPERIMENT") == "1"
                && ErrorHandler.Succeeded(host.GetProperty((int)__VSSPROPID.VSSPROPID_VirtualRegistryRoot,
                    out object root)) && root is string profile
                && profile.EndsWith(ExperimentalSuffix, StringComparison.OrdinalIgnoreCase))
            {
                ActivityLog.LogInformation(LogSource, "Enabled the isolated Visual Studio " + version + " trial.");
                return true;
            }
#else
#if TABMAGNET_VS2026
            if (version.StartsWith("18.", StringComparison.Ordinal))
                return true;
#else
            if (version.StartsWith("17.", StringComparison.Ordinal))
                return true;
#endif
#endif

            ActivityLog.LogInformation(LogSource, "Tab layout is disabled in this Visual Studio " + version + " profile.");
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && timer != null)
            {
                timer.Stop();
                timer.Tick -= ArrangeOpenTabs;
                timer = null;
                options.Changed -= OptionsChanged;
                if (System.Windows.Application.Current?.Dispatcher.CheckAccess() == true
                    && !System.Windows.Application.Current.Dispatcher.HasShutdownStarted)
                    presentation.Reset();
                if (subscription != 0)
                {
                    try
                    {
                        frameEvents.UnadviseWindowFrameEvents(subscription);
                    }
                    catch (COMException)
                    {
                        // The Visual Studio shell can already be shutting down.
                    }
                }
            }
            base.Dispose(disposing);
        }

        void IVsWindowFrameEvents.OnFrameCreated(IVsWindowFrame frame)
        {
            ScheduleIfFile(frame);
        }

        void IVsWindowFrameEvents.OnFrameDestroyed(IVsWindowFrame frame)
        {
            Schedule();
        }

        void IVsWindowFrameEvents.OnFrameIsVisibleChanged(IVsWindowFrame frame, bool visible)
        {
            if (visible)
                ScheduleIfFile(frame);
        }

        void IVsWindowFrameEvents.OnFrameIsOnScreenChanged(IVsWindowFrame frame, bool onScreen)
        {
        }

        void IVsWindowFrameEvents.OnActiveFrameChanged(IVsWindowFrame oldFrame, IVsWindowFrame newFrame)
        {
            RememberFrameChange(oldFrame, newFrame);
        }

        private void RememberFrameChange(IVsWindowFrame oldFrame, IVsWindowFrame newFrame)
        {
            DispatcherTimer currentTimer = timer;
            if (currentTimer == null)
                return;
            if (!currentTimer.Dispatcher.CheckAccess())
            {
                currentTimer.Dispatcher.BeginInvoke(new Action(() => RememberFrameChange(oldFrame, newFrame)));
                return;
            }

            presentation.RememberActiveFrame(oldFrame);
            presentation.RememberActiveFrame(newFrame);
            Schedule();
        }

        private void ScheduleIfFile(IVsWindowFrame frame)
        {
            DispatcherTimer currentTimer = timer;
            if (currentTimer == null)
                return;
            if (!currentTimer.Dispatcher.CheckAccess())
            {
                currentTimer.Dispatcher.BeginInvoke(new Action(() => ScheduleIfFile(frame)));
                return;
            }
            // The shell can publish the frame before its document path is initialized.
            if (frame != null)
                Schedule();
        }

        private void Schedule()
        {
            DispatcherTimer currentTimer = timer;
            if (currentTimer == null)
                return;
            if (!currentTimer.Dispatcher.CheckAccess())
            {
                currentTimer.Dispatcher.BeginInvoke(new Action(Schedule));
                return;
            }
            if (!arranging && !currentTimer.IsEnabled)
                currentTimer.Start();
        }

        private void ArrangeOpenTabs(object sender, EventArgs args)
        {
            ArrangeTabs(false);
        }

        private void ArrangeTabs(bool editorActivated)
        {
            // Let the document well finish native tab dragging before laying out related tabs.
            if (!editorActivated && Mouse.LeftButton == MouseButtonState.Pressed)
                return;

            timer.Stop();
            arranging = true;
            try
            {
                if (!options.Enabled)
                {
                    presentation.Reset();
                    return;
                }
                presentation.Render(rules.FindGroups(ReadOpenTabs()), appearance, tabs);
            }
            catch (Exception error) when (!(error is OutOfMemoryException || error is StackOverflowException
                || error is AccessViolationException || error is ThreadAbortException))
            {
                presentation.Reset();
                if (!loggedError)
                {
                    loggedError = true;
                    ActivityLog.LogWarning(LogSource, error.GetType().Name + ": " + error.GetBaseException().Message);
                }
            }
            finally
            {
                arranging = false;
            }
        }

        private void OptionsChanged(object sender, EventArgs e)
        {
            LoadRules();
            presentation.Reset();
            Schedule();
        }

        private void LoadRules()
        {
            try { rules = new TabRules(options.SuffixRules); }
            catch (FormatException) { rules = new TabRules(TabRules.DefaultText); }
            try { appearance = new TabAppearance(options.NameSpacing, options.SuffixSpacing, options.SuffixColors); }
            catch (FormatException) { appearance = new TabAppearance(4, 2, string.Empty); }
        }

        private List<Tab> ReadOpenTabs()
        {
            List<Tab> result = new List<Tab>();
            IEnumWindowFrames frames;
            if (ErrorHandler.Failed(shell.GetDocumentWindowEnum(out frames)) || frames == null)
                return result;

            IVsWindowFrame[] next = new IVsWindowFrame[1];
            uint fetched;
            while (frames.Next(1, next, out fetched) == VSConstants.S_OK && fetched == 1)
            {
                IVsWindowFrame frame = next[0];
                string path = GetDocumentPath(frame);
                if (path == null)
                    continue;

                object view;
                object group;
                if (!tabs.TryGetRegularTab(frame, out view, out group))
                    continue;

                object project;
                if (ErrorHandler.Failed(frame.GetProperty((int)__VSFPROPID.VSFPROPID_Hierarchy, out project)))
                    project = null;
                result.Add(new Tab(path, group, view, project, frame));
            }
            return result;
        }

        private static string GetDocumentPath(IVsWindowFrame frame)
        {
            object moniker;
            if (frame == null || ErrorHandler.Failed(frame.GetProperty((int)__VSFPROPID.VSFPROPID_pszMkDocument, out moniker)))
                return null;
            string path = moniker as string;
            return !string.IsNullOrEmpty(path) && Path.IsPathRooted(path) ? path : null;
        }

    }

    internal sealed class Tab
    {
        internal readonly string Directory;
        internal readonly string FileName;
        internal readonly object Group;
        internal readonly object View;
        internal readonly object Project;
        internal readonly IVsWindowFrame Frame;

        internal Tab(string path, object group, object view, object project, IVsWindowFrame frame)
        {
            Directory = Path.GetDirectoryName(path);
            FileName = Path.GetFileName(path);
            Group = group;
            View = view;
            Project = project;
            Frame = frame;
        }

    }

    // The public VSSDK exposes frame notifications and enumeration. The native
    // document group's reorder operation is an implementation detail of the VS shell.
    // Keep that dependency here so the package can safely skip an unfamiliar shell.
    internal sealed class ShellTabAdapter
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const string DocumentGroupName = "Microsoft.VisualStudio.PlatformUI.Shell.DocumentGroup";
        private Type frameType;
        private PropertyInfo frameView;
        private PropertyInfo frameGroup;
        private PropertyInfo children;
        private PropertyInfo previewView;
        private PropertyInfo isPinned;
        private PropertyInfo isVisible;
        private MethodInfo canMove;
        private MethodInfo move;

        internal bool KeepPinnedFamilyTogether(TabFamily family, object currentHeader)
        {
            object group = family.Tabs[0].Group;
            if (isPinned == null || !isPinned.CanWrite ||
                !family.Tabs.Any(tab => (bool)isPinned.GetValue(tab.View)))
                return false;

            PropertyInfo pinnedViews = group.GetType().GetProperty("PinnedViews", Members);
            MethodInfo movePinned = group.GetType().GetMethod("MovePinnedView", Members);
            if (pinnedViews == null || movePinned == null)
                return false;

            List<object> order = ((IEnumerable)pinnedViews.GetValue(group)).Cast<object>().ToList();
            List<object> members = order.Where(view => family.Tabs.Any(tab => ReferenceEquals(tab.View, view))).ToList();
            if (members.Count == 0)
                return false;

            bool changed = false;
            if (members.Count < family.Tabs.Count)
            {
                currentHeader = null;
                foreach (Tab tab in family.Tabs.Where(tab => !(bool)isPinned.GetValue(tab.View)))
                {
                    isPinned.SetValue(tab.View, true);
                    changed = true;
                }
                order = ((IEnumerable)pinnedViews.GetValue(group)).Cast<object>().ToList();
            }

            object anchor = members.Any(view => ReferenceEquals(view, currentHeader)) ? currentHeader : members[0];
            members = order.Where(view => family.Tabs.Any(tab => ReferenceEquals(tab.View, view))).ToList();
            if (members.Count != family.Tabs.Count || order.IndexOf(members.Last()) - order.IndexOf(members[0]) == members.Count - 1)
                return changed;

            object previous = anchor;
            foreach (object member in members.Where(view => !ReferenceEquals(view, anchor)))
            {
                int from = order.IndexOf(member);
                int after = order.IndexOf(previous);
                int destination = from < after ? after : after + 1;
                if (from != destination)
                {
                    movePinned.Invoke(group, new[] { member, (object)destination });
                    order.RemoveAt(from);
                    order.Insert(destination, member);
                    changed = true;
                }
                previous = member;
            }
            return changed;
        }

        internal bool TryGetRegularTab(IVsWindowFrame frame, out object view, out object group)
        {
            view = null;
            group = null;
            Type type = frame.GetType();
            if (frameType != type)
                Bind(type);
            if (frameView == null || frameGroup == null || move == null || canMove == null
                || children == null || previewView == null || isPinned == null || isVisible == null)
                return false;

            view = frameView.GetValue(frame);
            group = frameGroup.GetValue(frame);
            return view != null && group != null && !ReferenceEquals(previewView.GetValue(group), view)
                && (bool)isVisible.GetValue(view);
        }

        internal bool PlaceAfter(object sourceView, object headerView, object group)
        {
            int sourceIndex = -1;
            int headerIndex = -1;
            int index = 0;
            foreach (object child in (IEnumerable)children.GetValue(group))
            {
                if (ReferenceEquals(child, sourceView))
                    sourceIndex = index;
                if (ReferenceEquals(child, headerView))
                    headerIndex = index;
                index++;
            }

            if (sourceIndex < 0 || headerIndex < 0 || sourceIndex == headerIndex + 1)
                return false;

            int destination = sourceIndex < headerIndex ? headerIndex : headerIndex + 1;
            object[] positions = { sourceIndex, destination };
            if (!(bool)canMove.Invoke(group, positions))
                return false;

            move.Invoke(group, positions);
            object previous = null;
            foreach (object child in (IEnumerable)children.GetValue(group))
            {
                if (ReferenceEquals(child, sourceView))
                    return ReferenceEquals(previous, headerView);
                previous = child;
            }
            return false;
        }

        private void Bind(Type type)
        {
            frameType = type;
            frameView = type.GetProperty("FrameView", Members);
            frameGroup = type.GetProperty("DocumentGroup", Members);
            Type groupType = frameGroup == null ? null : frameGroup.PropertyType;
            Type viewType = frameView == null ? null : frameView.PropertyType;
            if (groupType == null || groupType.FullName != DocumentGroupName || viewType == null)
            {
                move = null;
                return;
            }

            children = groupType.GetProperty("Children", Members);
            previewView = groupType.GetProperty("PreviewView", Members);
            isPinned = viewType.GetProperty("IsPinned", Members);
            isVisible = viewType.GetProperty("IsVisible", Members);
            Type[] indexParameters = { typeof(int), typeof(int) };
            canMove = groupType.GetMethod("CanMoveTab", Members, null, indexParameters, null);
            move = groupType.GetMethod("MoveChild", Members, null, indexParameters, null);
        }
    }
}
