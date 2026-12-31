// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using FlaUI.Mcp.Core.Interaction;

namespace FlaUI.Mcp.Tests.Interaction;

/// <summary>Scriptable IPlatformEnvironment for headless guard + fake-reverify tests.</summary>
public sealed class FakePlatformEnvironment : IPlatformEnvironment
{
    public nint ForegroundRoot { get; set; }
    public PointTarget PointResult { get; set; }
    public bool CanDeliver { get; set; } = true;

    public PointTarget RootResult { get; set; }
    public nint GetForegroundRoot() => ForegroundRoot;
    public PointTarget HitTestRoot(int x, int y) => HitTest?.Invoke(x, y) ?? PointResult;
    /// <summary>Set when different points belong to different windows.</summary>
    public System.Func<int, int, PointTarget>? HitTest { get; set; }
    public PointTarget ResolveRoot(nint root) => RootResult;
    public SessionInputState SessionState() => new(CanDeliver);
}
