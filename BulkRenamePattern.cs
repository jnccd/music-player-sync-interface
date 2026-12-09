using System;
using System.Linq;

namespace MusicPlayerSyncInterface;

/// <summary>
/// Wildcard find/replace helper for the clients' bulk rename feature (StatisticsView / Statistics
/// context menu). It transforms a song title:
/// - The find pattern may contain a single "*" which matches any (possibly empty) text. The title is
///   matched anchored (it has to start with the part before "*" and end with the part after it), and
///   the matched text is available to the replacement via "*".
/// - A find pattern without "*" is a plain substring search; the replacement then simply replaces the
///   substring in the title.
/// Example: find "Artist - * - Album" with replace "Album - *" turns
/// "Artist - Song - Album" into "Album - Song".
/// </summary>
public static class BulkRenamePattern
{
    /// <summary>
    /// Validates the patterns; returns an error message for the user, or null when they can be applied.
    /// </summary>
    public static string? Validate(string? findPattern, string? replacePattern)
    {
        string find = findPattern ?? "";
        string replace = replacePattern ?? "";

        int findWildcards = CountWildcards(find);
        int replaceWildcards = CountWildcards(replace);

        if (find.Length == 0)
            return "The search pattern must not be empty.";
        if (findWildcards > 1)
            return "The search pattern may contain at most one \"*\" wildcard.";
        if (replaceWildcards > 1)
            return "The replacement may contain at most one \"*\" wildcard.";
        if (findWildcards == 0 && replaceWildcards > 0)
            return "The replacement may only contain \"*\" when the search pattern contains one as well.";

        return null;
    }

    /// <summary>
    /// Applies the pattern to a song title. Returns the new title, or null when the title does not match
    /// the find pattern (the song is then skipped by the caller).
    /// </summary>
    public static string? Apply(string title, string findPattern, string replacePattern)
    {
        string replace = replacePattern ?? "";

        int wildcardIndex = findPattern.IndexOf('*');
        if (wildcardIndex < 0)
        {
            if (!title.Contains(findPattern, StringComparison.Ordinal))
                return null;
            return title.Replace(findPattern, replace, StringComparison.Ordinal);
        }

        string prefix = findPattern[..wildcardIndex];
        string suffix = findPattern[(wildcardIndex + 1)..];
        if (title.Length < prefix.Length + suffix.Length)
            return null;
        if (!title.StartsWith(prefix, StringComparison.Ordinal) || !title.EndsWith(suffix, StringComparison.Ordinal))
            return null;

        string captured = title.Substring(prefix.Length, title.Length - prefix.Length - suffix.Length);
        int replacementWildcard = replace.IndexOf('*');
        if (replacementWildcard < 0)
            return replace;
        return replace[..replacementWildcard] + captured + replace[(replacementWildcard + 1)..];
    }

    static int CountWildcards(string value) => value.Count(c => c == '*');
}
