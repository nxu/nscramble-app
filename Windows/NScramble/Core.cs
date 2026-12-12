using System.Runtime.InteropServices;
using System.Text.Json;

namespace NScramble;

/// <summary>
/// Calls into NScrambleCore.dll (Packages/NScrambleCore). Each native function returns a UTF-8 JSON string
/// owned by the DLL, which must be handed back to ns_free.
/// </summary>
internal static partial class Core
{
    private const string Library = "NScrambleCore";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [LibraryImport(Library)]
    private static partial nint ns_random_scramble();

    [LibraryImport(Library)]
    private static partial void ns_free(nint str);

    public static ScrambleResult RandomScramble() => Decode<ScrambleResult>(ns_random_scramble(), nameof(ns_random_scramble));

    private static T Decode<T>(nint json, string function)
    {
        if (json == 0)
        {
            throw new InvalidOperationException($"{function} failed");
        }
        try
        {
            return JsonSerializer.Deserialize<T>(Marshal.PtrToStringUTF8(json)!, JsonOptions)
                ?? throw new InvalidOperationException($"{function} returned null");
        }
        finally
        {
            ns_free(json);
        }
    }
}

internal sealed record ScrambleResult(string Scramble, string[] Moves);
