using System.Text;
using System.Text.RegularExpressions;

namespace Noch.Core;

/// The summary written when listening in stops: what was decided, who does what, and what is still open.
public static class MeetingNotes
{
    /// Less than this was said, and there is nothing to sum up.
    public const int FewestWords = 80;
    /// About an hour and a half of talk; past that the start of the meeting is left out.
    public const int MostCharacters = 80_000;

    public static int Words(IEnumerable<string> said) => said.Sum(s => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);

    public static bool Worth(IEnumerable<string> said) => Words(said) >= FewestWords;

    /// How long it went on, the way someone would say it.
    public static string Length(TimeSpan t) =>
        t < TimeSpan.FromMinutes(1) ? "under a minute" : t < TimeSpan.FromHours(1) ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h {t.Minutes} min";

    public static string Prompt(IEnumerable<(string Who, string Text)> lines, TimeSpan length)
    {
        var all = lines.Select(l => $"[{l.Who}] {l.Text}").ToList();
        // Too long for one question: the latest part, which is where decisions usually end up.
        var kept = new List<string>();
        var size = 0;
        for (var i = all.Count - 1; i >= 0 && size + all[i].Length < MostCharacters; i--) { kept.Insert(0, all[i]); size += all[i].Length + 1; }
        var cut = kept.Count < all.Count ? "The start of the meeting is left out because it was long.\n" : "";
        return $"The meeting went on for {Length(length)}. {cut}The transcript, oldest first:\n{string.Join("\n", kept)}\n\nWrite the summary now.";
    }

    static readonly Regex Heading = new(@"^\s*#+\s*", RegexOptions.Compiled);
    static readonly Regex Bullet = new(@"^\s*([-*•]|\d+[.)])\s+", RegexOptions.Compiled);

    /// The reply as it should be shown: its way of saying there was nothing to sum up becomes empty, also while
    /// its first letters stream in, and any markdown that slipped through becomes plain text.
    public static string Clean(string reply)
    {
        var t = reply.Trim();
        var upper = t.ToUpperInvariant();
        if (Regex.IsMatch(upper, @"^SKIP\b") || t.Length < 6 && "SKIP".StartsWith(upper.TrimEnd('.'))) return "";
        var o = new StringBuilder();
        foreach (var raw in t.Replace("\r\n", "\n").Split('\n'))
        {
            var line = Heading.Replace(raw, "").Replace("**", "").Replace("__", "");
            if (Bullet.IsMatch(line)) line = "• " + Bullet.Replace(line, "");
            o.Append(line.TrimEnd()).Append('\n');
        }
        // No more than one empty line between parts.
        return Regex.Replace(o.ToString(), @"\n{3,}", "\n\n").Trim();
    }
}
