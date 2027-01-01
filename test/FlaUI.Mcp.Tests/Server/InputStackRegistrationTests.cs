// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System.IO;
using System.Security.Principal;
using FlaUI.Mcp.Core.Errors;
using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Server;
using FlaUI.Mcp.Tests.Interaction;
using FlaUI.Mcp.Tests.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlaUI.Mcp.Tests.Server;

/// <summary>Resolves the guard the way the server does, replacing only what touches the real desktop.</summary>
public class InputStackRegistrationTests
{
    private const string Sid = "S-1-5-21-1";
    private static readonly ActionTarget Notepad = new(nint.Zero, 0, "notepad", "Notepad");

    private sealed class Leases : ILeaseProvider
    {
        public InputLease? Read(out DateTime lastWriteUtc)
        { lastWriteUtc = default; return new InputLease(DateTime.UtcNow.AddMinutes(5), Sid, []); }
    }

    private static ServiceProvider Build(string[]? args = null, string sid = Sid, bool elevated = false)
    {
        var env = new FakePlatformEnvironment();
        return new ServiceCollection()
            .AddSingleton(ServerOptions.FromArgs(args ?? []))
            .AddInputStack()
            .AddSingleton<IPlatformEnvironment>(env)
            .AddSingleton<ISyntheticInput>(new RecordingSyntheticInput(env))
            .AddSingleton<ILeaseProvider>(new Leases())
            .AddSingleton(new ProcessIdentity(sid, elevated))
            .AddSingleton<ILogger<InputGuard>>(new CapturingLogger<InputGuard>())
            .BuildServiceProvider();
    }

    private static ToolErrorCode Refusal(ServiceProvider sp, ActionTarget target) =>
        Assert.Throws<ToolException>(() => sp.GetRequiredService<InputGuard>().KeyType("x", target)).Code;

    [Fact]
    public void The_guard_has_the_windows_app_lists_the_budget_and_the_decision_log()
    {
        var stderr = Console.Error;
        Console.SetError(TextWriter.Null);
        try
        {
            using var sp = Build();
            Assert.Equal(ToolErrorCode.TargetDenied, Refusal(sp, new(nint.Zero, 0, "keepass", null)));
            Assert.Equal(ToolErrorCode.SinkInterlocked, Refusal(sp, new(nint.Zero, 0, "WindowsTerminal", null)));
            for (int i = 0; i < 60; i++) sp.GetRequiredService<InputGuard>().KeyType("x", Notepad);
            Assert.Equal(ToolErrorCode.InputBudgetExceeded, Refusal(sp, Notepad));
            Assert.Equal(63, ((CapturingLogger<InputGuard>)sp.GetRequiredService<ILogger<InputGuard>>()).Inner.Events.Count);
        }
        finally { Console.SetError(stderr); }
    }

    /// Standard output is the protocol channel, so an audit line there would break the client.
    [Fact]
    public void The_audit_goes_to_standard_error()
    {
        var (stderr, captured) = (Console.Error, new StringWriter());
        Console.SetError(captured);
        try
        {
            using var sp = Build();
            sp.GetRequiredService<InputGuard>().KeyType("x", Notepad);
        }
        finally { Console.SetError(stderr); }
        Assert.Contains("process=notepad action=type len=1", captured.ToString());
    }

    [Fact]
    public void Another_users_unlock_does_not_count()
    {
        using var sp = Build(sid: "S-1-5-21-2");
        Assert.Equal(ToolErrorCode.InputNotLeased, Refusal(sp, Notepad));
    }

    [Fact]
    public void An_elevated_server_sends_input_only_with_the_unsafe_flag()
    {
        using (var refused = Build(elevated: true)) Assert.Equal(ToolErrorCode.AccessDeniedIntegrity, Refusal(refused, Notepad));
        using var allowed = Build(["--unsafe-allow-elevation"], elevated: true);
        allowed.GetRequiredService<InputGuard>().KeyType("x", Notepad);
    }

    /// The elevation half proves something only on an elevated machine. GitHub's Windows runners are.
    [Fact]
    public void The_server_reads_its_real_user_and_elevation()
    {
        using var sp = new ServiceCollection().AddInputStack().BuildServiceProvider();
        using var me = WindowsIdentity.GetCurrent();
        Assert.Equal(new ProcessIdentity(me.User!.Value, Environment.IsPrivilegedProcess), sp.GetRequiredService<ProcessIdentity>());
    }

    [Fact]
    public void The_server_uses_the_real_desktop_and_the_lease_file()
    {
        using var sp = new ServiceCollection().AddInputStack().BuildServiceProvider();
        Assert.IsType<Win32PlatformEnvironment>(sp.GetRequiredService<IPlatformEnvironment>());
        Assert.IsType<Win32SyntheticInput>(sp.GetRequiredService<ISyntheticInput>());
        Assert.IsType<FileLeaseProvider>(sp.GetRequiredService<ILeaseProvider>());
    }
}
