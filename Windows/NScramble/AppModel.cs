using NScramble.Core;

namespace NScramble;

/// <summary>
/// App state and actions, as in the Apple app's AppModel (App/Sources/AppModel.swift). Lives on the UI thread;
/// raises <see cref="Changed"/> after anything the screen shows changes.
/// </summary>
internal sealed class AppModel : IDisposable
{
    private readonly Database database;
    private readonly SpeedTimer timer = new();
    private readonly Settings settings = Settings.Load();
    /// <summary>The next scramble, generated in the background while the current one is shown.</summary>
    private Task<ScrambleResult>? upcoming;

    public AppModel()
    {
        try
        {
            database = Database.Open(DefaultDatabasePath);
        }
        catch (CoreException e)
        {
            database = Database.OpenInMemory();
            ErrorMessage = $"Couldn't open the database; solves won't be saved. {e.Message}";
        }
        Timer = timer.Status(SpeedTimer.Now);
        RefreshStats();
        _ = AdvanceScramble();
    }

    /// <summary><c>%LOCALAPPDATA%\NScramble\nscramble.sqlite</c>.</summary>
    public static string DefaultDatabasePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NScramble", "nscramble.sqlite");

    public event Action? Changed;

    /// <summary>"New scramble" was asked for; the screen animates the old one out, then calls <see cref="SkipScramble"/>.</summary>
    public event Action? NewScrambleRequested;

    /// <summary>Null while the next one is being generated.</summary>
    public ScrambleResult? Scramble { get; private set; }

    /// <summary>The timer as of the last input event; use <see cref="TimerStatus(double)"/> for the live time.</summary>
    public TimerStatus Timer { get; private set; }

    public Solve? LastSolve { get; private set; }

    public StatsSummary? Stats { get; private set; }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Solve> TodaysSolves { get; private set; } = [];

    public string? ErrorMessage { get; private set; }

    public bool IsTiming => Timer.IsHolding || Timer.IsRunning;

    /// <summary>The small always-on-top window (Ctrl+I) instead of the normal one (Ctrl+O). Remembered.</summary>
    public bool IsMiniMode
    {
        get => settings.IsMiniMode;
        set
        {
            if (settings.IsMiniMode == value)
            {
                return;
            }
            settings.IsMiniMode = value;
            settings.Save();
            MiniModeChanged?.Invoke();
            Changed?.Invoke();
        }
    }

    public event Action? MiniModeChanged;

    public TimerStatus TimerStatus(double now) => timer.Status(now);

    // Timer input

    /// <summary>Key down. <paramref name="penalty"/> applies if this stops the timer (Esc records a DNF).</summary>
    public void Press(Penalty penalty = Penalty.None)
    {
        // Don't start a solve before there is a scramble to record.
        if (Scramble is null && !Timer.IsRunning)
        {
            return;
        }
        Timer = timer.Press(SpeedTimer.Now);
        if (Timer.StoppedMs is int timeMs)
        {
            FinishSolve(timeMs, penalty);
        }
        Changed?.Invoke();
    }

    public void Release()
    {
        Timer = timer.Release(SpeedTimer.Now);
        Changed?.Invoke();
    }

    /// <summary>Abandons a hold, e.g. when the window loses focus.</summary>
    public void CancelHold()
    {
        Timer = timer.CancelHold(SpeedTimer.Now);
        Changed?.Invoke();
    }

    private void FinishSolve(int timeMs, Penalty penalty)
    {
        if (Scramble is null)
        {
            return;
        }
        Update("Couldn't save the solve.", () => LastSolve = database.AddSolve(timeMs, Scramble.Scramble, penalty));
        _ = AdvanceScramble();
    }

    // Last solve

    /// <summary>Sets <paramref name="penalty"/> on the last solve, or clears it if already set.</summary>
    public void TogglePenalty(Penalty penalty)
    {
        if (LastSolve is { } solve)
        {
            Update("Couldn't update the solve.",
                () => LastSolve = database.SetPenalty(solve.Id, solve.Penalty == penalty ? Penalty.None : penalty));
        }
    }

    /// <summary>Clears any penalty and restores the last solve if it was deleted.</summary>
    public void MarkLastSolveOk()
    {
        if (LastSolve is { } solve)
        {
            Update("Couldn't update the solve.", () => LastSolve = database.MarkOk(solve.Id));
        }
    }

    /// <summary>Soft-deletes the last solve; it stays on screen so it can be restored with OK.</summary>
    public void DeleteLastSolve()
    {
        if (LastSolve is { } solve)
        {
            Update("Couldn't delete the solve.", () => LastSolve = database.DeleteSolve(solve.Id));
        }
    }

    private void Update(string failure, Action change)
    {
        try
        {
            change();
            RefreshStats();
        }
        catch (CoreException e)
        {
            ErrorMessage = $"{failure} {e.Message}";
        }
        Changed?.Invoke();
    }

    // Stats

    public void RefreshStats()
    {
        try
        {
            Stats = database.Stats();
            TodaysSolves = database.SolvesOnDay();
        }
        catch (CoreException e)
        {
            ErrorMessage = $"Couldn't load statistics. {e.Message}";
        }
        Changed?.Invoke();
    }

    // Scrambles

    public void RequestNewScramble()
    {
        if (Timer.IsIdle)
        {
            NewScrambleRequested?.Invoke();
        }
    }

    public void SkipScramble()
    {
        if (Timer.IsIdle)
        {
            _ = AdvanceScramble();
        }
    }

    /// <summary>Shows the pre-generated scramble and starts generating the next one off the UI thread.</summary>
    private async Task AdvanceScramble()
    {
        Scramble = null;
        Changed?.Invoke();
        // The first call also builds the solver tables, which takes a moment.
        upcoming ??= Task.Run(Scrambles.Random);
        try
        {
            Scramble = await upcoming;
        }
        catch (CoreException e)
        {
            ErrorMessage = $"Couldn't generate a scramble. {e.Message}";
        }
        upcoming = Task.Run(Scrambles.Random);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        timer.Dispose();
        database.Dispose();
    }
}
