namespace NScramble.Core;

/// <summary>WCA penalty; the values are the ones stored in the database and sent to the sync server.</summary>
public enum Penalty
{
    None = 0,
    PlusTwo = 1,
    Dnf = 2,
}

public sealed record ScrambleResult(string Scramble, string[] Moves);

/// <param name="Id">Lowercase UUID.</param>
/// <param name="CreatedAt">When the solve finished, in milliseconds since 1970.</param>
/// <param name="Date">Local calendar day, <c>YYYY-MM-DD</c>.</param>
/// <param name="TimeMs">Raw time, without the +2 penalty.</param>
/// <param name="Text"><c>12.34</c>, <c>14.34+</c> (penalty included) or <c>DNF</c>.</param>
/// <param name="TimeText">The time with any +2 included but unmarked (<c>14.34</c>), for layouts that show the penalty separately.</param>
public sealed record Solve(
    string Id, long CreatedAt, string Date, int TimeMs, string Scramble, Penalty Penalty, bool Deleted, string Text,
    string TimeText);

/// <param name="Kind"><c>time</c>, <c>dnf</c> or <c>none</c> (not enough solves).</param>
/// <param name="Text"><c>12.34</c>, <c>DNF</c> or <c>–</c>.</param>
public sealed record Stat(string Kind, int? Ms, string Text);

public sealed record StatsSummary(Stat Today, Stat Last7Days, Stat Last30Days, Stat Ao5, Stat Ao12, Stat Ao100);

/// <param name="Pushed">Local changes accepted by the server.</param>
/// <param name="Pulled">Solves added or updated locally from the server.</param>
public sealed record SyncResult(int Pushed, int Pulled);

/// <param name="State"><c>idle</c>, <c>holding</c>, <c>running</c> or <c>stopped</c> (waiting for release).</param>
/// <param name="Ready">Held long enough that releasing starts the timer.</param>
/// <param name="ElapsedMs">Time so far while running.</param>
/// <param name="Text"><paramref name="ElapsedMs"/> formatted (<c>0.00</c> when not running), for the running display.</param>
/// <param name="StoppedMs">After <see cref="SpeedTimer.Press"/>: the solve time, if that press stopped the timer.</param>
/// <param name="Started">After <see cref="SpeedTimer.Release"/>: whether that release started the timer.</param>
public sealed record TimerStatus(string State, bool Ready, int? ElapsedMs, string Text, int? StoppedMs, bool? Started)
{
    public bool IsIdle => State == "idle";
    public bool IsHolding => State == "holding";
    public bool IsRunning => State == "running";
    public bool IsStopped => State == "stopped";
}
