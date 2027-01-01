// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FlaUI.Mcp.Core.Perception;
using Xunit;

namespace FlaUI.Mcp.Tests.Perception;

public class RedactionStartupTests : IDisposable
{
    private const string Rules = """{ "version": 1, "rules": [ { "name": "r", "processName": "app", "automationId": "acct" } ] }""";

    private readonly string _path = Path.Combine(Path.GetTempPath(), "flaui-startup-" + Guid.NewGuid().ToString("N") + ".json");
    private readonly StringWriter _stderr = new();
    private readonly List<string> _log = new();
    public void Dispose() => File.Delete(_path);

    private int? Load(string? path, out SensitivityClassifier classifier, out string? sha, Func<string, byte[]>? read = null) =>
        RedactionStartup.TryLoad(path, _stderr, _log.Add, out classifier, out sha, read);

    private static bool Hides(SensitivityClassifier c) => c.Classify("app", () => "acct", () => "", () => false).Redact;

    [Fact]
    public void Without_the_flag_the_server_starts_with_no_rules_and_reads_nothing()
    {
        Assert.Null(Load(null, out var classifier, out var sha, _ => throw new InvalidOperationException("read")));
        Assert.Same(SensitivityClassifier.OsOnly, classifier);
        Assert.Null(sha);
        Assert.Empty(_stderr.ToString());
        Assert.Empty(_log);
    }

    [Fact]
    public void A_valid_file_is_enforced_and_its_hash_recorded()
    {
        File.WriteAllText(_path, Rules);
        Assert.Null(Load(_path, out var classifier, out var sha));
        Assert.True(Hides(classifier));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_path))), sha);
        Assert.Empty(_stderr.ToString());
        Assert.Empty(_log);
    }

    /// Two reads could record the hash of a file that is not the one being enforced.
    [Fact]
    public void The_file_is_read_once()
    {
        int reads = 0;
        Assert.Null(Load(_path, out _, out _, p => { Assert.Equal(_path, p); reads++; return Encoding.UTF8.GetBytes(Rules); }));
        Assert.Equal(1, reads);
    }

    private void AssertRefused(int? exitCode, SensitivityClassifier classifier, string? sha, string advice, string notAdvice)
    {
        Assert.Equal(2, exitCode);
        Assert.Same(SensitivityClassifier.OsOnly, classifier);
        Assert.Null(sha);
        var logged = Assert.Single(_log);
        Assert.Equal(logged + Environment.NewLine, _stderr.ToString());   // the same message reaches both
        Assert.Contains("refusing to start", logged);
        Assert.Contains(advice, logged);
        Assert.DoesNotContain(notAdvice, logged);
    }

    [Fact]
    public void A_malformed_file_refuses_to_start_and_says_to_correct_it()
    {
        File.WriteAllText(_path, "{ not json");
        AssertRefused(Load(_path, out var c, out var sha), c, sha, $"Correct '{_path}'", "holds the file open");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_that_cannot_be_read_refuses_to_start_and_says_to_check_the_path(bool emptyPath) =>
        AssertRefused(Load(emptyPath ? "" : _path, out var c, out var sha), c, sha, "holds the file open", "Correct '");
}
