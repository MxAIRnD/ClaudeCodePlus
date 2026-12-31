using System;
using System.IO;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="FeedFile"/>: what of a feed file's text is read, and what reads as null.</summary>
public sealed class FeedFileTests
{
    private const string Host = "local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b";

    private const string Full = """
        {"sessionId":"abc","hostSessionId":"local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b","cwd":"C:\\Work","at":1798675110000,"agents":[
          {"id":"a1","title":"Code review","description":"Code review | Opus 5.6 high","type":"opus56-high","source":"list","model":"claude-opus-5-6","effort":"high","status":"running","startedAt":1798675100000,"endedAt":null,"activeAt":1798675109000,"tokens":84200,"costUsd":0.42,"activity":"Reading launcher.ts","result":""},
          {"id":"w1","title":"Probe","type":"workflow","source":"workflow","model":null,"effort":null,"status":"completed","startedAt":1798675000000,"endedAt":1798675050000,"activeAt":1798675050000,"tokens":12,"costUsd":null,"activity":"","result":"Done."}]}
        """;

    private static AgentEntry OnlyAgent(string agentJson)
    {
        SessionFeed? feed = FeedFile.Parse("abc", """{"sessionId":"abc","agents":[""" + agentJson + "]}");

        Assert.NotNull(feed);
        return Assert.Single(feed!.Agents);
    }

    [Fact]
    public void A_full_feed_parses_to_its_session_and_agents_in_order()
    {
        SessionFeed? feed = FeedFile.Parse(Host, Full);

        Assert.NotNull(feed);
        Assert.Equal(Host, feed!.Name);
        Assert.Equal("abc", feed.SessionId);
        Assert.Equal(Host, feed.HostSessionId);
        Assert.Equal(@"C:\Work", feed.Cwd);
        Assert.Equal(1798675110000, feed.AtMs);
        Assert.Equal(2, feed.Agents.Count);
        Assert.Equal(
            new AgentEntry("a1", "Code review", "opus56-high", true, "claude-opus-5-6", "high", AgentStatus.Running, 1798675100000, null, 1798675109000, 84200, 0.42, "Reading launcher.ts", ""),
            feed.Agents[0]);
        Assert.Equal(
            new AgentEntry("w1", "Probe", "workflow", false, null, null, AgentStatus.Completed, 1798675000000, 1798675050000, 1798675050000, 12, null, "", "Done."),
            feed.Agents[1]);
    }

    [Fact]
    public void Absent_optional_fields_read_as_nothing_and_the_title_as_the_id()
    {
        SessionFeed? feed = FeedFile.Parse("abc", """{"sessionId":"abc","agents":[{"id":"a1","startedAt":5000}]}""");

        Assert.NotNull(feed);
        Assert.Null(feed!.HostSessionId);
        Assert.Equal(string.Empty, feed.Cwd);
        Assert.Equal(0, feed.AtMs);
        Assert.Equal(
            new AgentEntry("a1", "a1", "", false, null, null, AgentStatus.Completed, 5000, null, 5000, 0, null, "", ""),
            Assert.Single(feed.Agents));
    }

    [Theory]
    [InlineData("list", true)]
    [InlineData("workflow", false)]
    [InlineData("List", false)]
    public void Only_an_agent_of_the_engines_list_is_stoppable(string source, bool expected)
    {
        Assert.Equal(expected, OnlyAgent($$"""{"id":"a1","startedAt":1,"source":"{{source}}"}""").IsStoppable);
    }

    [Theory]
    [InlineData("running", AgentStatus.Running, true)]
    [InlineData("waiting", AgentStatus.Waiting, true)]
    [InlineData("completed", AgentStatus.Completed, false)]
    [InlineData("failed", AgentStatus.Failed, false)]
    [InlineData("killed", AgentStatus.Killed, false)]
    [InlineData("paused", AgentStatus.Completed, false)]
    [InlineData("", AgentStatus.Completed, false)]
    public void Each_status_word_reads_as_its_status_and_any_other_as_completed(string word, AgentStatus expected, bool isLive)
    {
        AgentEntry agent = OnlyAgent($$"""{"id":"a1","startedAt":1,"status":"{{word}}"}""");

        Assert.Equal(expected, agent.Status);
        Assert.Equal(isLive, agent.IsLive);
    }

    [Fact]
    public void Fractional_numbers_read_as_the_whole_part()
    {
        SessionFeed? feed = FeedFile.Parse("abc", """{"sessionId":"abc","at":1798675110000.9,"agents":[{"id":"a1","startedAt":1798675104425.75,"endedAt":1798675105000.5,"activeAt":1798675104999.25,"tokens":12.9}]}""");

        AgentEntry agent = Assert.Single(feed!.Agents);
        Assert.Equal(1798675110000, feed.AtMs);
        Assert.Equal(1798675104425, agent.StartedAtMs);
        Assert.Equal(1798675105000, agent.EndedAtMs);
        Assert.Equal(1798675104999, agent.ActiveAtMs);
        Assert.Equal(12, agent.Tokens);
    }

    [Fact]
    public void Items_that_are_not_agents_are_skipped()
    {
        SessionFeed? feed = FeedFile.Parse("abc", """
            {"sessionId":"abc","agents":[null,7,"a0",[],{},{"id":"","startedAt":1},{"id":3,"startedAt":1},{"id":"a1"},{"id":"a2","startedAt":"1"},{"id":"a3","startedAt":1}]}
            """);

        Assert.Equal("a3", Assert.Single(feed!.Agents).Id);
    }

    [Fact]
    public void A_feed_without_agents_in_its_list_is_a_feed()
    {
        Assert.Empty(FeedFile.Parse("abc", """{"sessionId":"abc","agents":[]}""")!.Agents);
    }

    [Theory]
    [InlineData("""[1,2,3]""")]
    [InlineData("null")]
    [InlineData("""{"agents":[]}""")]
    [InlineData("""{"sessionId":"","agents":[]}""")]
    [InlineData("""{"sessionId":7,"agents":[]}""")]
    [InlineData("""{"sessionId":"abc"}""")]
    [InlineData("""{"sessionId":"abc","agents":{}}""")]
    [InlineData("""{"sessionId":"abc","agents":[""")]
    [InlineData("")]
    public void Anything_else_is_null(string json)
    {
        Assert.Null(FeedFile.Parse("abc", json));
    }

    // JSON.stringify writes half a surrogate pair, as a cut through an emoji leaves, as a lone escape.
    [Fact]
    public void Half_an_emoji_in_a_text_reads_as_absent_and_the_rest_is_kept()
    {
        SessionFeed? feed = FeedFile.Parse("abc", """
            {"sessionId":"abc","hostSessionId":"h\ud83d","cwd":"C:\\Work","at":7,"agents":[
              {"id":"a1","title":"Review","type":"opus56-high","source":"list","model":"claude-opus-5-6","effort":"high","status":"failed","startedAt":1,"endedAt":3,"activeAt":2,"tokens":5,"costUsd":0.5,"activity":"","result":"cut \ud83d"},
              {"id":"a2","title":"cut \ud83d","model":"\ude00","status":"running","startedAt":2,"activity":"Reading"}]}
            """);

        Assert.NotNull(feed);
        Assert.Null(feed!.HostSessionId);
        Assert.Equal(@"C:\Work", feed.Cwd);
        Assert.Equal(7, feed.AtMs);
        Assert.Equal(
            new[]
            {
                new AgentEntry("a1", "Review", "opus56-high", true, "claude-opus-5-6", "high", AgentStatus.Failed, 1, 3, 2, 5, 0.5, "", ""),
                new AgentEntry("a2", "a2", "", false, null, null, AgentStatus.Running, 2, null, 2, 0, null, "Reading", ""),
            },
            feed.Agents);
    }

    [Fact]
    public void Half_an_emoji_in_an_id_skips_that_agent_and_in_the_session_id_the_feed()
    {
        SessionFeed? feed = FeedFile.Parse("abc", """{"sessionId":"abc","agents":[{"id":"a\ud83d","startedAt":1},{"id":"a2","startedAt":1}]}""");

        Assert.Equal("a2", Assert.Single(feed!.Agents).Id);
        Assert.Null(FeedFile.Parse("abc", """{"sessionId":"abc\ud83d","agents":[]}"""));
    }

    [Fact]
    public void Half_an_emoji_in_a_propertys_name_does_not_throw()
    {
        Exception? error = Record.Exception(() => FeedFile.Parse("abc", """{"sessionId":"abc","agents":[{"id":"a1","startedAt":1,"\ud83d":1}],"\ud83d":1}"""));

        Assert.Null(error);
    }

    [Fact]
    public void A_whole_emoji_is_text()
    {
        Assert.Equal("done \U0001F600", OnlyAgent("""{"id":"a1","startedAt":1,"result":"done \ud83d\ude00"}""").Result);
    }

    [Fact]
    public void A_missing_file_reads_as_null_and_an_existing_one_under_its_files_name()
    {
        string file = Path.Combine(TestFolder.Create(), Host + ".json");

        Assert.Null(FeedFile.TryRead(file));
        File.WriteAllText(file, Full);
        Assert.Equal(Host, FeedFile.TryRead(file)!.Name);
    }

    [Fact]
    public void A_file_held_open_for_writing_is_read_and_one_locked_whole_reads_as_null()
    {
        string file = Path.Combine(TestFolder.Create(), "abc.json");
        File.WriteAllText(file, Full);

        using (new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            Assert.NotNull(FeedFile.TryRead(file));
        }

        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(FeedFile.TryRead(file));
        }
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => FeedFile.Parse(null!, "{}"));
        Assert.Throws<ArgumentNullException>(() => FeedFile.Parse("abc", null!));
        Assert.Throws<ArgumentNullException>(() => FeedFile.TryRead(null!));
    }
}
