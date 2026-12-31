// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

namespace FlaUI.Mcp.Core.Interaction;

/// <summary>Classifies a synthetic-input TARGET (owning process base-name + window class). Denied =
/// hard refuse (UAC/secure-desktop/credential stores). Interlocked = refuse unless the lease carries
/// the `shells` capability (terminals; Win+R and browser address bars are not detected). Same logic for the ref path and
/// the coordinate hit-test path.</summary>
public static class ActionPolicy
{
    public static ActionVerdict Classify(string? processName, string? windowClass) =>
        WindowsAppPolicy.Instance.Classify(processName, windowClass);
}
