// End-to-end check of NScrambleCore.dll through NScramble.Core, the way the app will use it.
//
//   NScramble.Check [<sync server URL> <API key>]
//
// With a server (e.g. nscramble-server's `just run`), also syncs two databases through it. Exits non-zero on failure.

using NScramble.Core;

var failures = 0;
var directory = Path.Combine(Path.GetTempPath(), $"NScramble.Check-{Guid.NewGuid():N}");

void Check(string name, bool condition, string? detail = null)
{
    Console.WriteLine($"{(condition ? "ok  " : "FAIL")} {name}{(condition || detail is null ? "" : $": {detail}")}");
    if (!condition)
    {
        failures++;
    }
}

void Throws(string name, string expectedMessage, Action action)
{
    try
    {
        action();
        Check(name, false, "no error");
    }
    catch (CoreException e)
    {
        Check(name, e.Message == expectedMessage, e.Message);
    }
}

try
{
    var scramble = Scrambles.Random();
    Check("scramble", scramble.Moves.Length is >= 1 and <= 21 && scramble.Scramble == string.Join(' ', scramble.Moves), scramble.Scramble);

    using (var timer = new SpeedTimer(0.3))
    {
        Check("timer holds", timer.Press(100).State == "holding");
        Check("timer ready", timer.Status(100.4).Ready);
        Check("timer starts", timer.Release(100.5).Started == true);
        Check("timer runs", timer.Status(101.5) is { ElapsedMs: 1000, Text: "1.00", IsRunning: true });
        var stopped = timer.Press(110.5);
        Check("timer stops", stopped is { State: "stopped", StoppedMs: 10000 }, stopped.ToString());
        Check("timer idles", timer.Release(111).State == "idle");
        Check("timer clock", SpeedTimer.Now > 0);
    }

    // A file database, as the app uses: %LOCALAPPDATA%-style native path with a folder to create.
    var path = Path.Combine(directory, "local", "nscramble.sqlite");
    Solve added;
    using (var db = Database.Open(path))
    {
        added = db.AddSolve(10000, scramble.Scramble);
        Check("add solve", added is { TimeMs: 10000, Penalty: Penalty.None, Deleted: false, Text: "10.00" }, added.ToString());
        Check("+2", db.SetPenalty(added.Id, Penalty.PlusTwo) is { Penalty: Penalty.PlusTwo, Text: "12.00+", TimeText: "12.00" });
        Check("delete", db.DeleteSolve(added.Id)?.Deleted == true);
        Check("deleted hidden", db.SolvesOnDay().Count == 0);
        Check("mark ok", db.MarkOk(added.Id) is { Deleted: false, Penalty: Penalty.None });
        foreach (var ms in new[] { 11000, 12000, 13000, 14000 })
        {
            db.AddSolve(ms, "R U");
        }
        var today = db.SolvesOnDay();
        // Newest first by createdAt (milliseconds, so solves added this fast can tie).
        Check("today, newest first", today.Count == 5 && today.Any(s => s.Id == added.Id)
            && today.Zip(today.Skip(1)).All(pair => pair.First.CreatedAt >= pair.Second.CreatedAt));
        Check("today by date", db.SolvesOnDay(added.Date).Count == 5);
        var stats = db.Stats();
        Check("ao5", stats.Ao5 is { Kind: "time", Ms: 12000, Text: "12.00" }, stats.Ao5.ToString());
        Check("ao12 needs more", stats.Ao12 is { Kind: "none", Text: "–" });
        Check("missing solve", db.GetSolve(Guid.NewGuid().ToString()) is null);
        Throws("bad id", "Invalid solve id.", () => db.GetSolve("nope"));
        Throws("bad sync URL", "Enter an https:// URL (http:// only for localhost).", () => db.Sync("http://example.com", "key"));
    }
    using (var db = Database.Open(path))
    {
        Check("reopen keeps solves", db.GetSolve(added.Id)?.TimeMs == 10000);
    }

    var disposed = Database.OpenInMemory();
    disposed.Dispose();
    try
    {
        disposed.Stats();
        Check("disposed", false, "no error");
    }
    catch (ObjectDisposedException)
    {
        Check("disposed", true);
    }

    Check("validate URL", SyncSettings.ValidateUrl(" https://sync.example.com ") == "https://sync.example.com");

    // A throwaway entry, removed again.
    var target = $"hu.nxu.nscramble/check-{Guid.NewGuid():N}";
    Check("credential missing", CredentialStore.Read(target) is null);
    CredentialStore.Write(target, "check", "s3cret-ключ");
    Check("credential round trip", CredentialStore.Read(target) == "s3cret-ключ");
    CredentialStore.Write(target, "check", "replaced");
    Check("credential replace", CredentialStore.Read(target) == "replaced");
    CredentialStore.Delete(target);
    CredentialStore.Delete(target);
    Check("credential delete", CredentialStore.Read(target) is null);

    if (args is [var url, var apiKey])
    {
        using var a = Database.Open(Path.Combine(directory, "a.sqlite"));
        using var b = Database.Open(Path.Combine(directory, "b.sqlite"));
        var solve = a.AddSolve(15550, scramble.Scramble, Penalty.PlusTwo);

        var pushed = a.Sync(url, apiKey);
        Check("sync push", pushed.Pushed == 1, pushed.ToString());
        var pulled = b.Sync(url, apiKey);
        Check("sync pull", b.GetSolve(solve.Id) is { TimeMs: 15550, Penalty: Penalty.PlusTwo } && pulled.Pulled >= 1, pulled.ToString());

        b.DeleteSolve(solve.Id);
        b.Sync(url, apiKey);
        a.Sync(url, apiKey);
        Check("sync delete round trip", a.GetSolve(solve.Id)?.Deleted == true);

        // Last: the server locks a client out after 5 failures, and the next good sync clears the count.
        Throws("wrong API key", "The API key was rejected.", () => a.Sync(url, apiKey + "-wrong"));
    }
    else
    {
        Console.WriteLine("skip sync (pass a server URL and API key)");
    }
}
catch (Exception e)
{
    Check("unexpected exception", false, e.ToString());
}
finally
{
    try
    {
        Directory.Delete(directory, recursive: true);
    }
    catch (DirectoryNotFoundException)
    {
    }
}

Console.WriteLine(failures == 0 ? "all checks passed" : $"{failures} check(s) failed");
return failures == 0 ? 0 : 1;
