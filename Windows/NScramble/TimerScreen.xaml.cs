using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using NScramble.Core;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Text;

namespace NScramble;

public sealed partial class TimerScreen : UserControl
{
    /// <summary>The stats sidebar shows when the window is at least this wide (timer area + 280 sidebar).</summary>
    private const double SidebarMinWidth = 480 + 280;

    private enum Tab { Timer, Stats, Sync }

    private AppModel? model;
    private Tab tab = Tab.Timer;
    private bool showsSidebar = true;
    private bool isSwappingScramble;
    private bool isRendering;
    private readonly DispatcherTimer dayTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private DateTime shownDay = DateTime.Today;
    private StatsSummary? renderedStats;
    private IReadOnlyList<Solve>? renderedSolves;
    private DateTime renderedDay;
    private bool renderedMini;

    public TimerScreen()
    {
        InitializeComponent();
        Sync.SyncNowClicked += () =>
        {
            if (model is not null)
            {
                _ = model.SyncNow();
            }
            Refocus();
        };
        Sync.SettingsClicked += ShowSyncSettings;
        // Colors set from code don't follow a theme change on their own.
        ActualThemeChanged += (_, _) =>
        {
            renderedStats = null;
            ApplyLayout();
            Render();
        };
        // Recompute the stats when the day changes; keep the date header current.
        dayTimer.Tick += (_, _) =>
        {
            if (DateTime.Today != shownDay)
            {
                shownDay = DateTime.Today;
                model?.RefreshStats();
            }
        };
    }

    internal AppModel? Model
    {
        get => model;
        set
        {
            if (model is not null)
            {
                model.Changed -= Render;
                model.NewScrambleRequested -= AnimateNewScramble;
            }
            model = value;
            if (model is not null)
            {
                model.Changed += Render;
                model.NewScrambleRequested += AnimateNewScramble;
                Render();
            }
        }
    }

    private bool IsTiming => model?.IsTiming == true;

    /// <summary>Whether the timer is on screen (keyboard input only drives it then).</summary>
    private bool ShowsTimer => IsMini || showsSidebar || tab == Tab.Timer;

    private bool IsMini => model?.IsMiniMode == true;

    /// <summary>The mini layout's background was pressed: the window should follow the pointer.</summary>
    internal event Action? WindowDragRequested;

    private void Screen_Loaded(object sender, RoutedEventArgs e)
    {
        Focus(FocusState.Programmatic);
        dayTimer.Start();
    }

    /// <summary>Gives focus back to the screen, e.g. after a click elsewhere.</summary>
    internal void Refocus() => Focus(FocusState.Programmatic);

    // MARK: Rendering

    private void Render()
    {
        if (model is null)
        {
            return;
        }
        var timing = model.IsTiming;
        var idle = model.Timer.IsIdle;

        if (model.IsMiniMode != renderedMini)
        {
            renderedMini = model.IsMiniMode;
            ApplyLayout();
        }

        ScrambleText.Text = MiniScrambleText.Text = model.Scramble?.Scramble ?? "…";
        foreach (var element in new UIElement[] { ScrambleHost, MiniScrambleHost, Footer, Divider, Sidebar, TabBar })
        {
            element.Opacity = timing ? 0 : 1;
            element.IsHitTestVisible = !timing;
        }

        var solve = idle ? model.LastSolve : null;
        SolveActions.Visibility = solve is null ? Visibility.Collapsed : Visibility.Visible;
        if (solve is not null)
        {
            SetActive(OkButton, solve.Penalty == Penalty.None && !solve.Deleted);
            SetActive(PlusTwoButton, solve.Penalty == Penalty.PlusTwo && !solve.Deleted);
            SetActive(DnfButton, solve.Penalty == Penalty.Dnf && !solve.Deleted);
            SetActive(DeleteButton, solve.Deleted);
        }
        RenderBadge(solve);
        ErrorText.Text = model.ErrorMessage ?? "";
        ErrorText.Visibility = model.ErrorMessage is null ? Visibility.Collapsed : Visibility.Visible;

        // Rebuilt only when the stats change (RefreshStats replaces them) or the day does.
        if (!ReferenceEquals(model.Stats, renderedStats) || !ReferenceEquals(model.TodaysSolves, renderedSolves)
            || renderedDay != DateTime.Today)
        {
            (renderedStats, renderedSolves, renderedDay) = (model.Stats, model.TodaysSolves, DateTime.Today);
            Stats.Update(model.Stats, model.TodaysSolves, DateTime.Now);
        }
        Sync.Update(model);
        RenderTime();

        // Redraw every frame while timing, for the running time and the hold color.
        if (timing && !isRendering)
        {
            CompositionTarget.Rendering += OnFrame;
            isRendering = true;
        }
        else if (!timing && isRendering)
        {
            CompositionTarget.Rendering -= OnFrame;
            isRendering = false;
        }
    }

    private void OnFrame(object? sender, object e) => RenderTime();

    private void RenderTime()
    {
        if (model is null)
        {
            return;
        }
        var status = model.TimerStatus(SpeedTimer.Now);
        var showsDeleted = status.IsIdle && model.LastSolve?.Deleted == true;

        var timing = status.IsRunning || status.IsHolding;
        var solve = timing ? null : model.LastSolve;
        // The normal layout shows the penalty in the time (14.34+, DNF); the mini one has a badge for it.
        TimeText.Text = solve?.Text ?? status.Text;
        MiniTimeText.Text = solve?.TimeText ?? status.Text;

        var decorations = showsDeleted ? TextDecorations.Strikethrough : TextDecorations.None;
        var color = Brush(
            showsDeleted ? "TextFillColorSecondaryBrush"
            : !status.IsHolding ? "TextFillColorPrimaryBrush"
            : status.Ready ? "SystemFillColorSuccessBrush"
            : "SystemFillColorCriticalBrush");
        foreach (var text in new[] { TimeText, MiniTimeText })
        {
            text.TextDecorations = decorations;
            text.Foreground = color;
        }
    }

    /// <summary>Mini layout: the last solve's status (OK, +2, DNF, DELETED) while idle.</summary>
    private void RenderBadge(Solve? solve)
    {
        MiniBadge.Visibility = solve is null ? Visibility.Collapsed : Visibility.Visible;
        if (solve is null)
        {
            return;
        }
        var (title, key) = solve switch
        {
            { Deleted: true } => ("DELETED", "TextFillColorSecondaryBrush"),
            { Penalty: Penalty.PlusTwo } => ("+2", "SystemFillColorCautionBrush"),
            { Penalty: Penalty.Dnf } => ("DNF", "SystemFillColorCriticalBrush"),
            _ => ("OK", "SystemFillColorSuccessBrush"),
        };
        MiniBadgeText.Text = title;
        MiniBadgeText.Foreground = Brush(key);
        MiniBadge.BorderBrush = Brush(key);
    }

    private void SetActive(Button button, bool active) =>
        button.Foreground = Brush(active ? "TextFillColorPrimaryBrush" : "TextFillColorTertiaryBrush");

    private Brush Brush(string key) => ThemeBrushes.Get(this, key);

    // MARK: Layout

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var wide = e.NewSize.Width >= SidebarMinWidth;
        if (wide != showsSidebar)
        {
            showsSidebar = wide;
            ApplyLayout();
        }
    }

    /// <summary>Sidebar when there's room; otherwise the timer, the stats or sync, with a tab bar.</summary>
    private void ApplyLayout()
    {
        MiniLayout.Visibility = IsMini ? Visibility.Visible : Visibility.Collapsed;
        if (IsMini)
        {
            TimerArea.Visibility = Divider.Visibility = Sidebar.Visibility = TabBar.Visibility = Visibility.Collapsed;
            SidebarColumn.Width = new GridLength(0);
            return;
        }

        var wide = showsSidebar;
        TimerArea.Visibility = Show(wide || tab == Tab.Timer);
        Divider.Visibility = Show(wide);
        TabBar.Visibility = Show(!wide);
        SidebarColumn.Width = new GridLength(wide ? 280 : 0);

        // The sidebar's column, or the whole width (up to the sidebar's width plus a little) in the Stats and Sync tabs.
        Sidebar.Visibility = Show(wide || tab != Tab.Timer);
        Grid.SetColumn(Sidebar, wide ? 2 : 0);
        Grid.SetColumnSpan(Sidebar, wide ? 1 : 3);
        Sidebar.MaxWidth = wide ? double.PositiveInfinity : 320;
        Stats.Visibility = Show(wide || tab == Tab.Stats);

        // Below the stats in the sidebar; alone and centered in the Sync tab.
        var syncAlone = !wide && tab == Tab.Sync;
        Sync.Visibility = Show(wide || syncAlone);
        Sync.ShowsTopDivider = !syncAlone;
        Grid.SetRow(Sync, syncAlone ? 0 : 1);
        Grid.SetRowSpan(Sync, syncAlone ? 2 : 1);
        Sync.VerticalAlignment = syncAlone ? VerticalAlignment.Center : VerticalAlignment.Bottom;

        foreach (var (button, buttonTab) in new[] { (TimerTabButton, Tab.Timer), (StatsTabButton, Tab.Stats), (SyncTabButton, Tab.Sync) })
        {
            button.Foreground = Brush(tab == buttonTab ? "TextFillColorPrimaryBrush" : "TextFillColorTertiaryBrush");
        }
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void TimerTab_Click(object sender, RoutedEventArgs e) => SelectTab(Tab.Timer);

    private void StatsTab_Click(object sender, RoutedEventArgs e) => SelectTab(Tab.Stats);

    private void SyncTab_Click(object sender, RoutedEventArgs e) => SelectTab(Tab.Sync);

    private void SelectTab(Tab selected)
    {
        tab = selected;
        ApplyLayout();
        Refocus();
    }

    // MARK: Actions

    private bool isShowingSyncSettings;

    private async void ShowSyncSettings()
    {
        if (model is null || isShowingSyncSettings)
        {
            return;
        }
        isShowingSyncSettings = true;
        model.CancelHold();
        await new SyncSettingsDialog(model, XamlRoot, ActualTheme).ShowAsync();
        isShowingSyncSettings = false;
        Refocus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => model?.MarkLastSolveOk();

    private void PlusTwo_Click(object sender, RoutedEventArgs e) => model?.TogglePenalty(Penalty.PlusTwo);

    private void Dnf_Click(object sender, RoutedEventArgs e) => model?.TogglePenalty(Penalty.Dnf);

    private void Delete_Click(object sender, RoutedEventArgs e) => model?.DeleteLastSolve();

    private void Scramble_Tapped(object sender, TappedRoutedEventArgs e)
    {
        AnimateNewScramble();
        Refocus();
    }

    /// <summary>Slides the current scramble out to the right, then slides the new one in from the left.</summary>
    private async void AnimateNewScramble()
    {
        // One swap at a time; a request during the animation is dropped.
        if (model is null || isSwappingScramble || !model.Timer.IsIdle)
        {
            return;
        }
        isSwappingScramble = true;
        var (text, transform) = IsMini ? (MiniScrambleText, MiniScrambleOffset) : (ScrambleText, ScrambleOffset);
        var distance = IsMini ? 300 : 600;
        await Animate(text, transform, toOffset: distance, toOpacity: 0, TimeSpan.FromMilliseconds(140),
            new ExponentialEase { EasingMode = EasingMode.EaseIn, Exponent = 2 });
        model.SkipScramble();
        transform.X = -80;
        text.Opacity = 0.75;
        await Animate(text, transform, toOffset: 0, toOpacity: 1, TimeSpan.FromMilliseconds(350),
            new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.2 });
        isSwappingScramble = false;
    }

    private static Task Animate(
        TextBlock text, TranslateTransform transform, double toOffset, double toOpacity, TimeSpan duration,
        EasingFunctionBase easing)
    {
        var offset = new DoubleAnimation { To = toOffset, Duration = duration, EasingFunction = easing };
        Storyboard.SetTarget(offset, transform);
        Storyboard.SetTargetProperty(offset, "X");
        var opacity = new DoubleAnimation { To = toOpacity, Duration = duration, EasingFunction = easing };
        Storyboard.SetTarget(opacity, text);
        Storyboard.SetTargetProperty(opacity, "Opacity");

        var storyboard = new Storyboard { Children = { offset, opacity } };
        var done = new TaskCompletionSource();
        storyboard.Completed += (_, _) =>
        {
            // Keep the final values once the storyboard lets go of them.
            storyboard.Stop();
            transform.X = toOffset;
            text.Opacity = toOpacity;
            done.SetResult();
        };
        storyboard.Begin();
        return done.Task;
    }

    private void MiniLayout_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || IsWithin(e.OriginalSource, MiniScrambleHost))
        {
            return;
        }
        e.Handled = true;
        WindowDragRequested?.Invoke();
    }

    private static bool IsWithin(object source, DependencyObject ancestor)
    {
        for (var node = source as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node == ancestor)
            {
                return true;
            }
        }
        return false;
    }

    // MARK: Keyboard

    private static bool IsControlDown() =>
        InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);

    private void Screen_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (model is null)
        {
            return;
        }
        var timer = model.Timer;
        if (timer.IsRunning)
        {
            // Any key stops the timer; Esc records a DNF. Repeats of the key that started it are swallowed.
            if (!e.KeyStatus.WasKeyDown)
            {
                model.Press(e.Key == VirtualKey.Escape ? Penalty.Dnf : Penalty.None);
            }
            e.Handled = true;
            return;
        }

        // Solve and view shortcuts (Cmd on the Mac): they work from any tab and in both layouts.
        if (IsControlDown() && !IsTiming)
        {
            e.Handled = true;
            switch (e.Key)
            {
                case VirtualKey.Right: model.RequestNewScramble(); break;
                case VirtualKey.Number1 or VirtualKey.NumberPad1: model.MarkLastSolveOk(); break;
                case VirtualKey.Number2 or VirtualKey.NumberPad2: model.TogglePenalty(Penalty.PlusTwo); break;
                case VirtualKey.Number3 or VirtualKey.NumberPad3: model.TogglePenalty(Penalty.Dnf); break;
                case VirtualKey.Delete or VirtualKey.Back: model.DeleteLastSolve(); break;
                case VirtualKey.I: model.IsMiniMode = true; break;
                case VirtualKey.O: model.IsMiniMode = false; break;
                default: e.Handled = false; break;
            }
            if (e.Handled)
            {
                return;
            }
        }

        // Stats and Sync tabs: leave keys alone (the timer can't be running there; the tab bar hides while timing).
        if (!(ShowsTimer || IsTiming || timer.IsStopped))
        {
            return;
        }
        var isSpace = e.Key == VirtualKey.Space;
        if (e.KeyStatus.WasKeyDown)
        {
            e.Handled = isSpace;
            return;
        }
        if (e.Key == VirtualKey.Escape && timer.IsHolding)
        {
            model.CancelHold();
            e.Handled = true;
            return;
        }
        if (isSpace)
        {
            model.Press();
            e.Handled = true;
        }
    }

    private void Screen_PreviewKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (model is null || !(ShowsTimer || IsTiming || model.Timer.IsStopped))
        {
            return;
        }
        if (e.Key == VirtualKey.Space || model.Timer.IsStopped)
        {
            model.Release();
            e.Handled = true;
        }
    }
}
