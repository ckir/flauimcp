// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System.Security.Principal;
using FlaUI.Mcp.Core.Interaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlaUI.Mcp.Server;

/// <summary>Who this server runs as: the facts about the process that the input guard decides on.</summary>
public sealed record ProcessIdentity(string Sid, bool IsElevated)
{
    public static ProcessIdentity Current() => new(CurrentUserSid(), ElevationGuard.IsElevated());

    private static string CurrentUserSid()
    {
        // Fail-soft to "unknown" here (NOT a throw — the server must still start for perception tools);
        // an "unknown" SID is rejected by InputLease.IsValidNow (F1), so input stays locked rather than
        // mis-binding. The lease WRITER (LeaseWriter, CLI) is the side that hard-fails on an unresolved SID.
        try { using var id = WindowsIdentity.GetCurrent(); return id.User?.Value ?? "unknown"; }
        catch { return "unknown"; }
    }
}

/// <summary>The synthetic-input services. Here rather than in Program.cs so a test can resolve the same guard
/// the server uses. Needs ServerOptions registered.</summary>
public static class InputStackRegistration
{
    public static IServiceCollection AddInputStack(this IServiceCollection services)
    {
        services.AddSingleton<IPlatformEnvironment, Win32PlatformEnvironment>();
        services.AddSingleton<ISyntheticInput>(sp => new Win32SyntheticInput(sp.GetRequiredService<IPlatformEnvironment>()));
        services.AddSingleton<ILeaseProvider, FileLeaseProvider>();
        services.AddSingleton(_ => new ActionBudget());            // defaults: 60 / 60s (spec §3.4)
        services.AddSingleton(_ => new InputAudit(Console.Error)); // event-only, stderr (spec §3.4)
        services.AddSingleton(_ => ProcessIdentity.Current());
        return services.AddSingleton(sp =>
        {
            var identity = sp.GetRequiredService<ProcessIdentity>();
            return new InputGuard(
                sp.GetRequiredService<ISyntheticInput>(),
                sp.GetRequiredService<IPlatformEnvironment>(),
                sp.GetRequiredService<ILeaseProvider>(),
                sp.GetRequiredService<ActionBudget>(),
                sp.GetRequiredService<InputAudit>(),
                WindowsAppPolicy.Instance,
                currentSid: identity.Sid,
                isElevated: identity.IsElevated,
                allowElevation: sp.GetRequiredService<ServerOptions>().AllowElevation,
                logger: sp.GetService<ILogger<InputGuard>>());
        });
    }
}
