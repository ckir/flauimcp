// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.Globalization;
using System.Linq;

namespace FlaUI.Mcp.Core.Interaction;

/// <summary>The out-of-band time-lease. Default-closed: synthetic input is OFF unless an unexpired
/// lease exists. Granted by the human via `flaui-mcp unlock`; never writable by an MCP-only agent.
/// Line format: <c>expiryUtc=&lt;ISO-8601 UTC&gt;;sid=&lt;granting SID&gt;;caps=&lt;comma-list&gt;</c>.</summary>
public sealed record InputLease(DateTime ExpiryUtc, string Sid, string[] Caps)
{
    public bool HasCapability(string cap) => Caps.Contains(cap, StringComparer.OrdinalIgnoreCase);

    public bool IsValidNow(DateTime utcNow, string currentSid) =>
        ExpiryUtc > utcNow
        && !string.IsNullOrWhiteSpace(currentSid)
        && !string.Equals(currentSid, "unknown", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Sid, "unknown", StringComparison.OrdinalIgnoreCase)
        && string.Equals(Sid, currentSid, StringComparison.OrdinalIgnoreCase);

    public static string Format(DateTime expiryUtc, string sid, string[] caps) =>
        $"expiryUtc={expiryUtc.ToUniversalTime():O};sid={sid};caps={string.Join(",", caps)}";

    public static bool TryParse(string? line, out InputLease lease)
    {
        lease = null!;
        if (string.IsNullOrWhiteSpace(line)) return false;
        var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in line.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)))
            if (p.Length == 2 && !kv.TryAdd(p[0].Trim(), p[1].Trim()))
                return false; // a repeated key is a damaged lease, so input stays locked
        if (!kv.TryGetValue("expiryUtc", out var exp) ||
            !DateTime.TryParse(exp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiry))
            return false;
        if (!kv.TryGetValue("sid", out var sid) || string.IsNullOrWhiteSpace(sid)) return false;
        var caps = kv.TryGetValue("caps", out var c) && !string.IsNullOrWhiteSpace(c)
            ? c.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : Array.Empty<string>();
        lease = new InputLease(expiry.ToUniversalTime(), sid, caps);
        return true;
    }
}
