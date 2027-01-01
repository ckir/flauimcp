// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.IO;
using System.Threading;
using FlaUI.Mcp.Core.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

// Changes the process-wide FLAUI_MCP_DATA_DIR env var, so nothing that reads it may run in parallel.
// LeaseCliTests does the same in FlaUI.Mcp.Tests, which is a separate process.
[CollectionDefinition("LeaseEnv")] public class LeaseEnvCollection { }

[Collection("LeaseEnv")]
public class FileLeaseProviderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "flaui-lease-" + Guid.NewGuid().ToString("N"));
    public FileLeaseProviderTests() => Environment.SetEnvironmentVariable("FLAUI_MCP_DATA_DIR", _dir);
    public void Dispose() { Environment.SetEnvironmentVariable("FLAUI_MCP_DATA_DIR", null); try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void No_file_means_no_lease()
    {
        var p = new FileLeaseProvider();
        Assert.Null(p.Read(out _));
    }

    [Fact]
    public void Reads_a_written_lease_and_its_write_time()
    {
        Directory.CreateDirectory(_dir);
        var line = InputLease.Format(DateTime.UtcNow.AddMinutes(5), "S-1-5-21-99", new[] { "shells" });
        File.WriteAllText(Path.Combine(_dir, "input.lease"), line);
        var p = new FileLeaseProvider();
        var lease = p.Read(out var writeTime);
        Assert.NotNull(lease);
        Assert.True(lease!.HasCapability("shells"));
        Assert.NotEqual(default, writeTime);
    }

    private string WriteLease(string? text = null)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "input.lease");
        File.WriteAllText(path, text ?? InputLease.Format(DateTime.UtcNow.AddMinutes(5), "S-1-5-21-99", Array.Empty<string>()));
        return path;
    }

    /// A new unlock rewrites the same file, and that time is what resets the input budget.
    [Fact]
    public void The_reported_time_is_when_the_file_was_last_written()
    {
        var path = WriteLease();
        var written = new DateTime(2031, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, written);
        Assert.NotNull(new FileLeaseProvider().Read(out var reported));
        Assert.Equal(written, reported);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    public void An_empty_or_damaged_file_means_no_lease(string text)
    {
        WriteLease(text);
        Assert.Null(new FileLeaseProvider().Read(out _));
    }

    /// The `unlock` command may be writing at the same moment. Five rounds, because a busy machine can hold the
    /// file past every retry of one round.
    [Fact]
    public void A_file_locked_for_a_moment_is_read_again()
    {
        var path = WriteLease();
        InputLease? lease = null;
        for (int round = 0; round < 5 && lease is null; round++)
        {
            var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var release = new Thread(() => { Thread.Sleep(30); held.Dispose(); });
            release.Start();
            lease = new FileLeaseProvider().Read(out _);
            release.Join();
        }
        Assert.NotNull(lease);
    }

    [Fact]
    public void A_file_open_for_writing_elsewhere_can_still_be_read()
    {
        using var writer = new FileStream(WriteLease(), FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        Assert.NotNull(new FileLeaseProvider().Read(out _));
    }

    /// Linux and macOS only: Windows has no file modes, and root may read anything.
    [Fact]
    public void A_file_we_may_not_read_means_no_lease()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess) return;
        File.SetUnixFileMode(WriteLease(), UnixFileMode.None);
        Assert.Null(new FileLeaseProvider().Read(out _));
    }

    [Fact]
    public void A_blank_data_folder_setting_counts_as_not_set()
    {
        Environment.SetEnvironmentVariable("FLAUI_MCP_DATA_DIR", "   ");
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlaUI.Mcp"),
            FileLeaseProvider.LeaseDir());
    }
}
