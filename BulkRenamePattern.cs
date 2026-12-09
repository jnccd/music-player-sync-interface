using System;
using System.Linq;
using System.Text.RegularExpressions;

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

    /// <summary>
    /// Validates a regular-expression find/replacement pair; returns an error message for the user, or
    /// null when they can be applied.
    /// </summary>
    public static string? ValidateRegex(string? findPattern, string? replacePattern)
    {
        string find = findPattern ?? "";
        string replace = replacePattern ?? "";
        if (find.Length == 0)
            return "The search pattern must not be empty.";

        try
        {
            var regex = new Regex(find);
            // .NET only validates the replacement template when it is applied, so try it on an empty
            // input to report e.g. references to undefined capture groups right away.
            _ = regex.Replace(string.Empty, replace);
        }
        catch (ArgumentException ex)
        {
            return "Invalid regular expression: " + ex.Message;
        }

        return null;
    }

    /// <summary>
    /// Applies the regular expression to a song title. Returns the new title, or null when the title
    /// does not match (the song is then skipped by the caller). The pattern is matched where it hits
    /// (anchor it with ^ and $ to require a full-title match); capture groups are available to the
    /// replacement as $1, $2, ${name}.
    /// </summary>
    public static string? ApplyRegex(string title, string findPattern, string replacePattern)
    {
        var regex = new Regex(findPattern);
        if (!regex.IsMatch(title))
            return null;
        return regex.Replace(title, replacePattern ?? "");
    }

    /// <summary>
    /// Builds a regular expression suggestion for a set of song titles: the common prefix and suffix
    /// of the titles (see SuggestFindPattern), escaped as literals, with the varying part captured as
    /// a "$1" group: "^Artist - (.*) - Album$".
    /// </summary>
    public static string SuggestRegexPattern(IReadOnlyList<string> titles)
    {
        string wildcardSuggestion = SuggestFindPattern(titles);
        int wildcardIndex = wildcardSuggestion.IndexOf('*');
        if (wildcardIndex < 0)
            return Regex.Escape(wildcardSuggestion);

        string prefix = wildcardSuggestion[..wildcardIndex];
        string suffix = wildcardSuggestion[(wildcardIndex + 1)..];
        return "^" + Regex.Escape(prefix) + "(.*)" + Regex.Escape(suffix) + "$";
    }

    /// <summary>
    /// Builds a find pattern suggestion for a set of song titles: the common prefix and common suffix
    /// of all titles with a "*" wildcard in between (e.g. "Artist - * - Album"). The shared parts are
    /// trimmed back to word boundaries, so the wildcard never swallows part of the varying segment.
    /// Titles without anything in common just get "*".
    /// </summary>
    public static string SuggestFindPattern(IReadOnlyList<string> titles)
    {
        if (titles.Count == 0)
            return "*";

        string first = titles[0];

        // Longest common prefix (character-wise, then trimmed back to the last word boundary).
        int prefixLength = first.Length;
        foreach (string title in titles)
            prefixLength = Math.Min(prefixLength, CommonPrefixLength(first, title));
        while (prefixLength > 0 && !IsBoundaryChar(first[prefixLength - 1]))
            prefixLength--;

        // Longest common suffix, but only over the part that is left in the shortest title after the
        // prefix (prefix and suffix must not overlap) and trimmed to a word boundary as well. Shared
        // suffixes that start in the middle of a word are dropped: the wildcard should capture them.
        int minLength = first.Length;
        foreach (string title in titles)
            minLength = Math.Min(minLength, title.Length);
        int suffixLimit = minLength - prefixLength;
        int suffixLength = first.Length;
        foreach (string title in titles)
            suffixLength = Math.Min(suffixLength, CommonSuffixLength(first, title));
        suffixLength = Math.Min(suffixLength, suffixLimit);
        while (suffixLength > 0 && !IsBoundaryChar(first[first.Length - suffixLength]))
            suffixLength--;

        string prefix = first[..prefixLength];
        string suffix = suffixLength > 0 ? first[^suffixLength..] : "";
        return prefix + "*" + suffix;
    }

    static int CommonPrefixLength(string a, string b)
    {
        int maxLength = Math.Min(a.Length, b.Length);
        int index = 0;
        while (index < maxLength && a[index] == b[index])
            index++;
        return index;
    }

    static int CommonSuffixLength(string a, string b)
    {
        int maxLength = Math.Min(a.Length, b.Length);
        int index = 0;
        while (index < maxLength && a[a.Length - 1 - index] == b[b.Length - 1 - index])
            index++;
        return index;
    }

    static bool IsBoundaryChar(char c) =>
        c == ' ' || c == '-' || c == '_' || c == '.' || c == ',' || c == '(' || c == ')' ||
        c == '[' || c == ']' || c == '/' || c == '\\' || c == ':' || c == '|' || c == '&' || c == '+';
}
