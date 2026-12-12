using System.Diagnostics;

namespace NScramble.Core;

/// <summary>A handle to an object living in NScrambleCore, released on dispose.</summary>
public abstract class CoreHandle : IDisposable
{
    private long handle;

    private protected CoreHandle(nint response)
    {
        handle = Native.CallRequired<Native.HandleResponse>(response).Handle;
    }

    private protected long Handle =>
        handle != 0 ? handle : throw new ObjectDisposedException(GetType().Name);

    public void Dispose()
    {
        var current = Interlocked.Exchange(ref handle, 0);
        if (current != 0)
        {
            Native.CallRequired<bool>(Native.ns_close(current));
        }
    }
}

public static class Scrambles
{
    /// <summary>A random-state 3x3x3 scramble. The first call builds the solver tables: call it off the UI thread.</summary>
    public static ScrambleResult Random() => Native.CallRequired<ScrambleResult>(Native.ns_random_scramble());
}

/// <summary>The solves database. Thread-safe; every call blocks briefly except <see cref="Sync"/>.</summary>
public sealed class Database : CoreHandle
{
    private Database(nint response) : base(response) { }

    /// <summary>Opens the database at <paramref name="path"/>, creating it (and its folder) if needed.</summary>
    public static Database Open(string path) => new(Native.ns_db_open(path));

    /// <summary>A database that lives only until disposed.</summary>
    public static Database OpenInMemory() => new(Native.ns_db_open_in_memory());

    /// <summary>Records a solve finished now.</summary>
    public Solve AddSolve(int timeMs, string scramble, Penalty penalty = Penalty.None) =>
        Native.CallRequired<Solve>(Native.ns_add_solve(Handle, timeMs, scramble, (int)penalty));

    /// <summary>The updated solve, or null if there is no such solve.</summary>
    public Solve? SetPenalty(string id, Penalty penalty) =>
        Native.Call<Solve>(Native.ns_set_penalty(Handle, id, (int)penalty));

    /// <summary>Clears the penalty and restores the solve if deleted.</summary>
    public Solve? MarkOk(string id) => Native.Call<Solve>(Native.ns_mark_ok(Handle, id));

    /// <summary>Soft-deletes the solve; <see cref="MarkOk"/> restores it.</summary>
    public Solve? DeleteSolve(string id) => Native.Call<Solve>(Native.ns_delete_solve(Handle, id));

    public Solve? GetSolve(string id) => Native.Call<Solve>(Native.ns_solve(Handle, id));

    /// <summary>Non-deleted solves of a local calendar day (<c>YYYY-MM-DD</c>, null for today), newest first.</summary>
    public IReadOnlyList<Solve> SolvesOnDay(string? day = null) =>
        Native.CallRequired<Solve[]>(Native.ns_solves_on_day(Handle, day));

    public StatsSummary Stats() => Native.CallRequired<StatsSummary>(Native.ns_stats_summary(Handle));

    /// <summary>Pushes local changes and pulls remote ones. Blocks on the network: call it off the UI thread.</summary>
    public SyncResult Sync(string url, string apiKey) =>
        Native.CallRequired<SyncResult>(Native.ns_sync(Handle, url, apiKey));
}

public static class SyncSettings
{
    /// <summary>The trimmed URL if acceptable (https, or http for localhost); otherwise throws a <see cref="CoreException"/> to show.</summary>
    public static string ValidateUrl(string url) => Native.CallRequired<string>(Native.ns_validate_sync_url(url));
}

/// <summary>Stackmat-style timer: hold to arm, release to start, press to stop. Times are from <see cref="Now"/>.</summary>
public sealed class SpeedTimer : CoreHandle
{
    /// <param name="holdDuration">Seconds to hold before releasing starts the timer.</param>
    public SpeedTimer(double holdDuration = 0.3) : base(Native.ns_timer_new(holdDuration)) { }

    /// <summary>Monotonic time in seconds, the clock every timer call expects.</summary>
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>Key down. <see cref="TimerStatus.StoppedMs"/> is set if this stopped the timer.</summary>
    public TimerStatus Press(double time) => Native.CallRequired<TimerStatus>(Native.ns_timer_press(Handle, time));

    /// <summary>Key up. <see cref="TimerStatus.Started"/> says whether this started the timer.</summary>
    public TimerStatus Release(double time) => Native.CallRequired<TimerStatus>(Native.ns_timer_release(Handle, time));

    /// <summary>Abandons a hold (e.g. focus lost). A running timer keeps running.</summary>
    public TimerStatus CancelHold(double time) => Native.CallRequired<TimerStatus>(Native.ns_timer_cancel_hold(Handle, time));

    public TimerStatus Status(double time) => Native.CallRequired<TimerStatus>(Native.ns_timer_status(Handle, time));
}
