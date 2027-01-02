// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Core.Perception;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace FlaUI.Mcp.Tests.Perception;

/// <summary>Windows gives process 0 for a window that has closed, and a lookup of 0 answers "Idle", which no
/// deny-list contains. Only ProcessIdentity.OfPid answers "unknown" for it, so nothing may look a name up itself.</summary>
public class ProcessNameLookupTests
{
    [Fact]
    public void A_window_that_has_closed_has_no_process_name()
    {
        var hwnd = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, -3, 0, 0, 0); // -3: message-only, never shown
        Assert.NotEqual(0, hwnd);
        var env = new Win32PlatformEnvironment();
        try { Assert.Equal(ProcessIdentity.OfPid(Environment.ProcessId), env.ResolveRoot(hwnd).ProcessName); }
        finally { Assert.True(DestroyWindow(hwnd)); }
        Assert.Null(env.ResolveRoot(hwnd).ProcessName);
    }

    /// Every method that looks a process up is listed, so a new one has to be added here on purpose. An element must go
    /// through OfElement, which also tries its window handle; OfPid is for code that has only a number.
    [Fact]
    public void Only_ProcessIdentity_turns_a_process_number_into_a_name()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlaUI.Mcp.slnx"))) dir = dir.Parent;
        Assert.True(dir is not null, "could not find FlaUI.Mcp.slnx above the test assembly");
        var sep = Path.DirectorySeparatorChar;
        var uses = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"))
            .SelectMany(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f)).GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(n => n.Identifier.Text is "GetProcessById" or "GetProcesses" or "GetProcessesByName" or "OfPid" or "OfElement")
                .Select(n => $"{Path.GetFileNameWithoutExtension(f)}.{n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text}: {n.Identifier.Text}"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(
        [
            "CallSensitivity.ForegroundProcess: OfPid",
            "CheckRedactionRulesCommand.MatchWindow: OfElement",
            "InputTargeting.ResolveElementTarget: OfElement",
            "InputTargeting.ResolveRefTarget: OfElement",
            "JsonlFileLoggerProvider.DefaultIsAlive: GetProcessById", // reads the start time
            "PerceptionManager.SafeProcessName: OfElement",
            "ProcessIdentity.OfElement: OfPid",
            "ProcessIdentity.OfPid: GetProcessById",
            "ServerStateFile.Liveness: GetProcessById",               // reads the start time
            "TrayManager.ClassifyNewWindowsAsync: OfPid",
            "TrayManager.ClassifyNewWindowsAsync: OfPid",
            "TrayManager.RightClickAsync: OfPid",
            "WakeTools.SafeProcessName: OfElement",
            "WatchPump.SafeProcessName: OfElement",
            "WatchService.SafeProcessName: OfElement",
            "Win32PlatformEnvironment.ResolveRoot: OfPid",
            "WindowManager.LaunchAppAsync: GetProcesses",             // names only words a timeout message
            "WindowManager.ResolveFocusedIdentityAsync: OfElement",
            "WindowManager.SafeProcessName: OfPid",
            "WindowManager.TryWatchProcessExit: GetProcessById",      // waits for the exit
        ], uses);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string cls, string? name, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
}
