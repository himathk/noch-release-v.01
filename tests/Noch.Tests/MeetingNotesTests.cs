using Noch.Core;
using Xunit;

namespace Noch.Tests;

public class MeetingNotesTests
{
    static string Talk(int words) => string.Join(" ", Enumerable.Repeat("word", words));

    [Fact]
    public void A_few_words_are_not_worth_summing_up()
    {
        Assert.False(MeetingNotes.Worth(["Can you hear me?", "Yes, all good."]));
        Assert.True(MeetingNotes.Worth([Talk(50), Talk(40)]));
    }

    [Fact]
    public void The_prompt_has_every_line_with_who_said_it()
    {
        var p = MeetingNotes.Prompt([("Them", "Shall we ship on Friday?"), ("You", "Yes, I'll do the release.")], TimeSpan.FromMinutes(23));
        Assert.Contains("23 min", p);
        Assert.Contains("[Them] Shall we ship on Friday?\n[You] Yes, I'll do the release.", p);
        Assert.DoesNotContain("left out", p);
    }

    [Fact]
    public void A_very_long_meeting_keeps_its_latest_part()
    {
        var lines = Enumerable.Range(0, 2000).Select(i => ("Them", $"line {i} " + Talk(10))).ToList();
        var p = MeetingNotes.Prompt(lines, TimeSpan.FromHours(2));
        Assert.True(p.Length < MeetingNotes.MostCharacters + 500);
        Assert.Contains("line 1999 ", p);
        Assert.DoesNotContain("line 0 ", p);
        Assert.Contains("left out", p);
        Assert.Contains("2 h 0 min", p);
    }

    [Theory]
    [InlineData("SKIP")]
    [InlineData("SKIP.")]
    [InlineData("SK")]
    [InlineData("  skip ")]
    public void Nothing_to_sum_up_comes_out_empty(string reply) => Assert.Equal("", MeetingNotes.Clean(reply));

    [Fact]
    public void Markdown_that_slips_through_becomes_plain_text()
    {
        var reply = "## Summary\nWe planned the **launch**.\n\n\n\n**Decided**\n- Ship on Friday\n* Keep the old icon\n1. Write notes";
        Assert.Equal("Summary\nWe planned the launch.\n\nDecided\n• Ship on Friday\n• Keep the old icon\n• Write notes", MeetingNotes.Clean(reply));
    }

    [Fact]
    public void Plain_replies_stay_as_they_are()
    {
        const string reply = "The team planned the launch.\n\nTo do\n• Sam: write the notes";
        Assert.Equal(reply, MeetingNotes.Clean(reply));
        Assert.Equal("Skipping ahead was agreed.", MeetingNotes.Clean("Skipping ahead was agreed."));
    }
}
