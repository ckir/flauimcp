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

    /// Code that has an element asks PidOfElement or OfElement, which also try its window handle; code that has only a
    /// number asks OfPid. Everything else that reads a process number or looks one up is listed, with its reason.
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
                .Where(n => n.Identifier.Text is "GetProcessById" or "GetProcesses" or "GetProcessesByName"
                    || n is { Identifier.Text: "ProcessId", Parent: MemberAccessExpressionSyntax m } && m.Name == n && m.Expression.ToString() != "Environment")
                .Select(n => $"{Path.GetFileNameWithoutExtension(f)}.{n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text}: {n.Identifier.Text}"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(
        [
            "JsonlFileLoggerProvider.DefaultIsAlive: GetProcessById", // reads the start time
            "PopupFinder.FindOwnerPopups: ProcessId",                 // has its own answer for 0
            "PopupFinder.FindOwnerPopups: ProcessId",                 // compared with the line above
            "ProcessIdentity.OfPid: GetProcessById",
            "ProcessIdentity.PidOfElement: ProcessId",
            "ServerStateFile.Liveness: GetProcessById",               // reads the start time
            "Uia3EventSource.Handle: ProcessId",                      // may read only cached values
            "Uia3EventSource.RegisterOnSta: ProcessId",               // asks for the value to be cached
            "WindowManager.LaunchAppAsync: GetProcesses",             // names only words a timeout message
            "WindowManager.TryWatchProcessExit: GetProcessById",      // waits for the exit
        ], uses);
    }

    /// Null is how an unknown process is refused, so a stand-in such as "unknown" would let it through.
    [Fact]
    public void An_unknown_process_name_is_never_replaced_before_it_is_judged()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlaUI.Mcp.slnx"))) dir = dir.Parent;
        Assert.True(dir is not null, "could not find FlaUI.Mcp.slnx above the test assembly");
        foreach (var (file, method) in new[] { ("FlaUI.Mcp.Core/Watch/WatchService.cs", "WatchAsync"), ("FlaUI.Mcp.Server/Tools/WakeTools.cs", "DesktopWakeAccessibility") })
        {
            var methods = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(dir!.FullName, "src", file))).GetRoot()
                .DescendantNodes().OfType<MethodDeclarationSyntax>().ToList();
            Assert.Equal("ProcessIdentity.OfElement(el)", Assert.Single(methods, m => m.Identifier.Text == "SafeProcessName").ExpressionBody!.Expression.ToString());

            var body = Assert.Single(methods, m => m.Identifier.Text == method);
            var name = Assert.Single(body.DescendantNodes().OfType<VariableDeclaratorSyntax>(), v => v.Identifier.Text == "procName");
            Assert.Equal("SafeProcessName(win)", name.Initializer!.Value.ToString());
            var check = Assert.Single(body.DescendantNodes().OfType<IfStatementSyntax>(), i => i.Condition.ToString() == "PerceptionPolicy.IsDenied(procName)");
            Assert.Contains("ToolErrorCode.TargetDenied", Assert.IsType<ThrowStatementSyntax>(check.Statement).ToString());
            Assert.DoesNotContain(body.DescendantNodes().OfType<AssignmentExpressionSyntax>(), a => a.Left.ToString() == "procName");
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string cls, string? name, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
}
