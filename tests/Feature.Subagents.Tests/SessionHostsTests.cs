using System;
using System.IO;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="SessionHosts"/>: which record names an engine's id, and when the store is looked through again.</summary>
public sealed class SessionHostsTests
{
    private const string Id = "local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b";
    private const string Other = "local_03b846e4-5f76-450e-8dd9-a4dbc37d0883";
    private const string Engine = "0d62bd69-e8f3-4a8b-8d39-b6d195acea5f";
    private const string OtherEngine = "5b0e7c11-2f4d-4c36-9a5e-7d1f0a2b3c4d";

    private static readonly DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private static string Record(string id, string engine) => $$"""{"sessionId":"{{id}}","cliSessionId":"{{engine}}","title":"Made up"}""";

    // The desktop store's layout: <root>\<account>\<organization>\local_<uuid>.json.
    private static string Write(string root, string name, string text, DateTime? writtenUtc = null)
    {
        string folder = Path.Combine(root, "account", "organization");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name + ".json");
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, writtenUtc ?? Now);
        return path;
    }

    [Fact]
    public void A_session_is_found_by_the_engines_id_in_its_record()
    {
        string root = TestFolder.Create();
        Write(root, Id, Record(Id, Engine));
        Write(root, Other, Record(Other, OtherEngine));
        var hosts = new SessionHosts(root);

        Assert.Equal(Id, hosts.HostOf(Engine, Now));
        Assert.Equal(Other, hosts.HostOf(OtherEngine, Now));
    }

    [Fact]
    public void Without_an_id_a_store_or_a_record_there_is_no_session()
    {
        string root = TestFolder.Create();
        Write(root, Other, Record(Other, OtherEngine));

        Assert.Null(new SessionHosts(root).HostOf(null, Now));
        Assert.Null(new SessionHosts(root).HostOf(Engine, Now));
        Assert.Null(new SessionHosts(null).HostOf(Engine, Now));
        Assert.Null(new SessionHosts(Path.Combine(root, "gone")).HostOf(Engine, Now));
    }

    [Fact]
    public void An_id_not_found_is_looked_for_again_after_a_while()
    {
        string root = TestFolder.Create();
        var hosts = new SessionHosts(root);
        Assert.Null(hosts.HostOf(Engine, Now));

        Write(root, Id, Record(Id, Engine));

        Assert.Null(hosts.HostOf(Engine, Now + SessionHosts.LookEvery - TimeSpan.FromMilliseconds(1)));
        Assert.Equal(Id, hosts.HostOf(Engine, Now + SessionHosts.LookEvery));
    }

    [Fact]
    public void The_old_id_of_a_cleared_session_still_belongs_to_it()
    {
        string root = TestFolder.Create();
        Write(root, Id, Record(Id, Engine));
        var hosts = new SessionHosts(root);
        Assert.Equal(Id, hosts.HostOf(Engine, Now));

        DateTime later = Now + SessionHosts.LookEvery;
        Write(root, Id, Record(Id, OtherEngine), later);

        Assert.Equal(Id, hosts.HostOf(OtherEngine, later));
        Assert.Equal(Id, hosts.HostOf(Engine, later));
        Assert.Equal(Id, hosts.HostOf(Engine, later + SessionHosts.LookEvery));
    }

    [Fact]
    public void Of_two_records_with_one_engine_id_the_one_written_last_counts()
    {
        string first = TestFolder.Create();
        Write(first, Id, Record(Id, Engine), Now.AddHours(-1));
        Write(first, Other, Record(Other, Engine), Now.AddHours(-2));
        string second = TestFolder.Create();
        Write(second, Id, Record(Id, Engine), Now.AddHours(-2));
        Write(second, Other, Record(Other, Engine), Now.AddHours(-1));

        Assert.Equal(Id, new SessionHosts(first).HostOf(Engine, Now));
        Assert.Equal(Other, new SessionHosts(second).HostOf(Engine, Now));
    }

    [Fact]
    public void A_record_not_written_for_longer_than_the_maximum_age_is_passed_over()
    {
        string root = TestFolder.Create();
        Write(root, Id, Record(Id, Engine), Now - SessionHosts.MaxAge + TimeSpan.FromMinutes(1));
        Write(root, Other, Record(Other, OtherEngine), Now - SessionHosts.MaxAge - TimeSpan.FromMinutes(1));
        var hosts = new SessionHosts(root);

        Assert.Equal(Id, hosts.HostOf(Engine, Now));
        Assert.Null(hosts.HostOf(OtherEngine, Now));
    }

    [Fact]
    public void Only_the_beginning_of_a_record_is_needed()
    {
        string root = TestFolder.Create();
        Write(root, Id, $$"""{"sessionId":"{{Id}}","cliSessionId":"{{Engine}}","title":"Made up","rest":"{{new string('ж', 20_000)}}""");

        Assert.Equal(Id, new SessionHosts(root).HostOf(Engine, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"cliSessionId":null}""")]
    [InlineData("""{"cliSessionId":7}""")]
    [InlineData("""{"title":"\"cliSessionId\":\"0d62bd69-e8f3-4a8b-8d39-b6d195acea5f\""}""")]
    [InlineData("""{"inner":{"cliSessionId":"0d62bd69-e8f3-4a8b-8d39-b6d195acea5f"}}""")]
    public void A_record_that_does_not_name_the_id_as_its_own_is_passed_over(string text)
    {
        string root = TestFolder.Create();
        Write(root, Id, text);
        Write(root, Other, Record(Other, OtherEngine));
        var hosts = new SessionHosts(root);

        Assert.Null(hosts.HostOf(Engine, Now));
        Assert.Equal(Other, hosts.HostOf(OtherEngine, Now));
    }

    [Fact]
    public void A_file_that_is_no_session_record_is_passed_over()
    {
        string root = TestFolder.Create();
        Write(root, "settings", Record(Id, Engine));

        Assert.Null(new SessionHosts(root).HostOf(Engine, Now));
    }

    [Fact]
    public void A_record_held_by_another_is_read_at_the_next_look()
    {
        string root = TestFolder.Create();
        string path = Write(root, Id, Record(Id, Engine));
        var hosts = new SessionHosts(root);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(hosts.HostOf(Engine, Now));
        }

        Assert.Equal(Id, hosts.HostOf(Engine, Now + SessionHosts.LookEvery));
    }
}
