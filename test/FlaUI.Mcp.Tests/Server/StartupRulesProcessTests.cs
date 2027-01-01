// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace FlaUI.Mcp.Tests.Server;

/// <summary>Starts the real program, because only its exit code proves that a server given a bad rules file
/// does not run without the protection it was asked for. Needs no desktop: the program stops before it opens
/// one. Each refusal also adds a line to the real startup-errors.log, whose folder cannot be redirected, and
/// the test looks for its own line there.</summary>
public class StartupRulesProcessTests
{
    [Theory]
    [InlineData("{ not json", "Correct '")]
    [InlineData(null, "holds the file open")]   // no such file
    public async Task A_server_given_a_bad_rules_file_exits_2_and_says_why(string? content, string expected)
    {
        var rules = Path.Combine(Path.GetTempPath(), "flaui-startup-" + Guid.NewGuid().ToString("N") + ".json");
        if (content is not null) File.WriteAllText(rules, content);
        try
        {
            var psi = new ProcessStartInfo(LocateExe())
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            };
            psi.ArgumentList.Add("--no-log");
            psi.ArgumentList.Add("--redaction-rules");
            psi.ArgumentList.Add(rules);

            using var p = Process.Start(psi)!;
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30_000))
            {
                p.Kill(entireProcessTree: true);
                Assert.Fail("the server kept running with a bad rules file");
            }

            Assert.Equal(2, p.ExitCode);
            var message = await stderr;
            Assert.Contains("refusing to start", message);
            Assert.Contains(expected, message);
            Assert.Contains(rules, message);
            Assert.Empty(await stdout);   // stdout carries only the protocol
            var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "flaui-mcp", "startup-errors.log");
            Assert.Contains(rules, File.ReadAllText(log));
        }
        finally { File.Delete(rules); }
    }

    private static string LocateExe()
    {
        var config = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Debug{Path.DirectorySeparatorChar}",
            StringComparison.OrdinalIgnoreCase) ? "Debug" : "Release";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlaUI.Mcp.slnx"))) dir = dir.Parent;
        Assert.True(dir is not null, "could not find FlaUI.Mcp.slnx above the test assembly");
        var exe = Path.Combine(dir!.FullName, "src", "FlaUI.Mcp.Server", "bin", config,
            "net10.0-windows10.0.19041.0", "win-x64", "flaui-mcp.exe");
        Assert.True(File.Exists(exe), $"no program at {exe}: build FlaUI.Mcp.Server first");
        return exe;
    }
}
