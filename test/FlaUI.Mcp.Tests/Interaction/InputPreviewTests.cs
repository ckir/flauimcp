// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FlaUI.Mcp.Core.Errors;
using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Server;
using FlaUI.Mcp.Server.Tools;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

/// <summary>The overlay announces an action, so it must not appear for one that will be refused.</summary>
public class InputPreviewTests
{
    private const string Sid = "S-1-5-21-1";
    private static readonly ActionTarget Notepad = new(nint.Zero, 0, "notepad", "Notepad");
    private static readonly ActionTarget Terminal = new(nint.Zero, 0, "WindowsTerminal", null);
    private static readonly OverlayRect Rect = new(1, 2, 30, 40);

    private sealed class Overlay(bool enabled) : IActionOverlay
    {
        public List<OverlayRect> Shown { get; } = new();
        public bool Enabled => enabled;
        public Task PreviewAsync(OverlayRect rect) { Shown.Add(rect); return Task.CompletedTask; }
    }

    private sealed class Leases(InputLease? lease) : ILeaseProvider
    {
        public InputLease? Read(out DateTime lastWriteUtc) { lastWriteUtc = default; return lease; }
    }

    private static (InputTools tools, Overlay overlay, ActionBudget budget) Build(bool enabled = true, bool leased = true)
    {
        var env = new FakePlatformEnvironment();
        var budget = new ActionBudget(1);
        var overlay = new Overlay(enabled);
        var guard = new InputGuard(new RecordingSyntheticInput(env), env,
            new Leases(leased ? new InputLease(DateTime.UtcNow.AddMinutes(5), Sid, []) : null), budget,
            new InputAudit(TextWriter.Null), WindowsAppPolicy.Instance, Sid, isElevated: false, allowElevation: false);
        return (new InputTools(null!, null!, ServerOptions.FromArgs([]), guard, env, overlay), overlay, budget);
    }

    [Fact]
    public async Task An_allowed_action_is_shown_and_spends_no_budget()
    {
        var (tools, overlay, budget) = Build();
        await tools.PreviewSyntheticAsync(Notepad, Rect, "click");
        Assert.Equal(Rect, Assert.Single(overlay.Shown));
        Assert.Equal(1, budget.Remaining(Notepad.Root, DateTime.UtcNow, default));
    }

    [Fact]
    public async Task A_refused_action_is_not_shown()
    {
        var (locked, overlay, _) = Build(leased: false);
        Assert.Equal(ToolErrorCode.InputNotLeased, (await Assert.ThrowsAsync<ToolException>(
            () => locked.PreviewSyntheticAsync(Notepad, Rect, "click"))).Code);
        Assert.Empty(overlay.Shown);
    }

    [Fact]
    public async Task A_drag_into_or_out_of_a_refused_window_is_not_shown()
    {
        var (tools, overlay, _) = Build();
        Assert.Equal(ToolErrorCode.SinkInterlocked, (await Assert.ThrowsAsync<ToolException>(
            () => tools.PreviewSyntheticAsync(Notepad, Rect, "drag", Terminal))).Code);
        Assert.Equal(ToolErrorCode.SinkInterlocked, (await Assert.ThrowsAsync<ToolException>(
            () => tools.PreviewSyntheticAsync(Terminal, Rect, "drag", Notepad))).Code);
        Assert.Empty(overlay.Shown);
    }

    /// The action itself is still checked. Without a lease, a check here would throw.
    [Theory]
    [InlineData(false, 30)]
    [InlineData(true, 0)]
    public async Task Nothing_to_show_means_no_early_check(bool enabled, int width)
    {
        var (tools, overlay, _) = Build(enabled, leased: false);
        await tools.PreviewSyntheticAsync(Notepad, new OverlayRect(0, 0, width, 40), "click");
        Assert.Empty(overlay.Shown);
    }
}
