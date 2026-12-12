using System.Runtime.InteropServices;
using System.Text.Json;

namespace NScramble.Core;

/// <summary>An error reported by NScrambleCore; the message is meant for users.</summary>
public sealed class CoreException(string message) : Exception(message);

/// <summary>
/// The raw C API of NScrambleCore.dll. Every function returns a UTF-8 JSON string owned by the DLL,
/// <c>{"ok": value}</c> or <c>{"error": "message"}</c>, which must be handed back to ns_free; <see cref="Call"/>
/// does both. See Packages/NScrambleCore/Sources/NScrambleCore/CAPI.swift for the conventions.
/// </summary>
internal static partial class Native
{
    private const string Library = "NScrambleCore";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Decodes a response, freeing it. Returns default for <c>"ok": null</c>; throws for an error.</summary>
    public static T? Call<T>(nint response)
    {
        if (response == 0)
        {
            throw new OutOfMemoryException("NScrambleCore returned no response.");
        }
        try
        {
            using var document = JsonDocument.Parse(Marshal.PtrToStringUTF8(response)!);
            var root = document.RootElement;
            if (root.TryGetProperty("error", out var error))
            {
                throw new CoreException(error.GetString() ?? "Unknown error.");
            }
            var ok = root.GetProperty("ok");
            return ok.ValueKind == JsonValueKind.Null ? default : ok.Deserialize<T>(JsonOptions);
        }
        finally
        {
            ns_free(response);
        }
    }

    /// <summary>Like <see cref="Call"/>, for functions that never return <c>"ok": null</c>.</summary>
    public static T CallRequired<T>(nint response) =>
        Call<T>(response) ?? throw new CoreException("NScrambleCore returned an empty response.");

    public sealed record HandleResponse(long Handle);

    [LibraryImport(Library)]
    private static partial void ns_free(nint response);

    [LibraryImport(Library)]
    public static partial nint ns_close(long handle);

    [LibraryImport(Library)]
    public static partial nint ns_random_scramble();

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_db_open(string path);

    [LibraryImport(Library)]
    public static partial nint ns_db_open_in_memory();

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_add_solve(long db, long timeMs, string scramble, int penalty);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_set_penalty(long db, string id, int penalty);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_mark_ok(long db, string id);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_delete_solve(long db, string id);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_solve(long db, string id);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_solves_on_day(long db, string? day);

    [LibraryImport(Library)]
    public static partial nint ns_stats_summary(long db);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_validate_sync_url(string url);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ns_sync(long db, string url, string apiKey);

    [LibraryImport(Library)]
    public static partial nint ns_timer_new(double holdDuration);

    [LibraryImport(Library)]
    public static partial nint ns_timer_press(long timer, double time);

    [LibraryImport(Library)]
    public static partial nint ns_timer_release(long timer, double time);

    [LibraryImport(Library)]
    public static partial nint ns_timer_cancel_hold(long timer, double time);

    [LibraryImport(Library)]
    public static partial nint ns_timer_status(long timer, double time);
}
