// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using FlaUI.Mcp.Core.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

public class InputLeaseTests
{
    [Fact]
    public void Round_trips_with_caps()
    {
        var expiry = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var line = InputLease.Format(expiry, "S-1-5-21-1", new[] { "shells" });
        Assert.True(InputLease.TryParse(line, out var lease));
        Assert.Equal(expiry, lease.ExpiryUtc);
        Assert.Equal("S-1-5-21-1", lease.Sid);
        Assert.True(lease.HasCapability("shells"));
    }

    [Fact]
    public void Empty_caps_means_no_shells()
    {
        var line = InputLease.Format(DateTime.UtcNow.AddMinutes(5), "S-1-5-21-1", System.Array.Empty<string>());
        Assert.True(InputLease.TryParse(line, out var lease));
        Assert.False(lease.HasCapability("shells"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("expiryUtc=not-a-date;sid=x;caps=")]
    [InlineData("expiryUtc=2030-01-01T00:00:00Z;caps=")]
    [InlineData("expiryUtc=2030-01-01T00:00:00Z;sid=  ;caps=")]
    [InlineData("expiryUtc=2030-01-01T00:00:00Z;sid=a;sid=b;caps=")]
    [InlineData("expiryUtc=2030-01-01T00:00:00Z;sid=a;SID=a;caps=")]
    [InlineData("expiryUtc=2030-01-01T00:00:00Z;expiryUtc=2031-01-01T00:00:00Z;sid=a;caps=")]
    [InlineData("expiryUtc=2030-01-01T00:00:00Z;sid=a;caps=;caps=shells")]
    public void Unparseable_is_rejected(string? line) => Assert.False(InputLease.TryParse(line, out _));

    [Fact]
    public void IsValidNow_checks_expiry_and_sid()
    {
        var now = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var lease = new InputLease(now.AddMinutes(5), "S-1-5-21-1", System.Array.Empty<string>());
        Assert.True(lease.IsValidNow(now, "S-1-5-21-1"));
        Assert.True(lease.IsValidNow(now.AddMinutes(5).AddTicks(-1), "S-1-5-21-1"));
        Assert.False(lease.IsValidNow(now.AddMinutes(5), "S-1-5-21-1"));  // expired the moment it ends
        Assert.False(lease.IsValidNow(now, "S-1-5-21-OTHER"));            // foreign sid
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unknown")]
    public void A_lease_is_invalid_when_the_current_sid_is_unresolved(string? currentSid)
    {
        var sid = "S-1-5-21-7";
        var lease = new InputLease(new DateTime(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc), sid, Array.Empty<string>());
        Assert.False(lease.IsValidNow(DateTime.UtcNow, currentSid!));
    }

    /// Read as written, an expiry with an offset would keep input unlocked for hours too long.
    [Fact]
    public void An_expiry_with_an_offset_is_read_as_the_same_moment_in_utc()
    {
        Assert.True(InputLease.TryParse("expiryUtc=2030-01-01T05:00:00+05:00;sid=S-1-5-21-1;caps=", out var lease));
        Assert.Equal(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc), lease.ExpiryUtc);
        Assert.Equal(DateTimeKind.Utc, lease.ExpiryUtc.Kind);
    }

    [Theory]
    [InlineData("shells", true)]
    [InlineData("SHELLS", true)]
    [InlineData("shell", false)]
    [InlineData("shellsX", false)]
    public void A_capability_must_match_in_full(string granted, bool expected) =>
        Assert.Equal(expected, new InputLease(DateTime.MaxValue, "S-1-5-21-1", new[] { granted }).HasCapability("shells"));

    [Fact]
    public void A_lease_whose_own_sid_is_unknown_never_validates()
    {
        var lease = new InputLease(new DateTime(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc), "unknown", Array.Empty<string>());
        Assert.False(lease.IsValidNow(DateTime.UtcNow, "unknown"));
    }
}
