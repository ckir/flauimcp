// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using FlaUI.Mcp.Core.Perception;
using Xunit;

namespace FlaUI.Mcp.Tests.Perception;

public class SensitivityClassifierTests
{
    private static SensitivityClassifier Rules(params RedactionRule[] rules) =>
        SensitivityClassifier.ForRules(rules);

    [Fact]
    public void OsOnly_reports_no_rules_and_redacts_only_password_fields()
    {
        var c = SensitivityClassifier.OsOnly;
        Assert.False(c.HasRules);
        Assert.Equal(RedactionSource.Os, c.Classify("app", () => "aid", () => "name", () => true).Source);
        Assert.False(c.Classify("app", () => "aid", () => "name", () => false).Redact);
    }

    [Fact]
    public void Os_wins_over_a_matching_rule()
    {
        var c = Rules(new RedactionRule("r1", "app", false, "aid", null, null));
        var s = c.Classify("app", () => "aid", () => "name", () => true);
        Assert.True(s.Redact);
        Assert.Equal(RedactionSource.Os, s.Source);
        Assert.Null(s.RuleName);
    }

    [Fact]
    public void A_throwing_IsPassword_read_fails_closed()
    {
        var c = SensitivityClassifier.OsOnly;
        var s = c.Classify("app", () => "aid", () => "name", () => throw new InvalidOperationException());
        Assert.True(s.Redact);
        Assert.Equal(RedactionSource.Os, s.Source);
    }

    [Fact]
    public void Predicates_AND_together()
    {
        var c = Rules(new RedactionRule("r1", "app", false, "aid", null, "^nope$"));
        Assert.False(c.Classify("app", () => "aid", () => "name", () => false).Redact);
    }

    [Fact]
    public void A_rule_scoped_to_another_process_does_not_match()
    {
        var c = Rules(new RedactionRule("r1", "other", false, "aid", null, null));
        Assert.False(c.Classify("app", () => "aid", () => "name", () => false).Redact);
    }

    [Fact]
    public void First_matching_rule_wins_and_names_itself()
    {
        var c = Rules(new RedactionRule("first", "app", false, "aid", null, null),
                      new RedactionRule("second", "app", false, "aid", null, null));
        var s = c.Classify("app", () => "aid", () => "name", () => false);
        Assert.Equal(RedactionSource.Rule, s.Source);
        Assert.Equal("first", s.RuleName);
    }

    /// A null Name must NOT throw into fail-closed. Regex.IsMatch(null, ...) throws
    /// ArgumentNullException, and many UIA elements legitimately have no Name — under a naive
    /// fail-closed rule ONE namePattern rule would redact every nameless element in its process.
    /// Spec §5.2: an absent value normalises to empty and evaluates normally.
    [Fact]
    public void A_null_name_does_not_match_a_name_pattern_and_does_not_fail_closed()
    {
        var c = Rules(new RedactionRule("r1", "app", false, null, null, "secret"));
        Assert.False(c.Classify("app", () => null, () => null, () => false).Redact);
    }

    [Fact]
    public void An_empty_matching_pattern_still_matches_an_absent_name()
    {
        var c = Rules(new RedactionRule("r1", "app", false, null, null, "^$"));
        Assert.True(c.Classify("app", () => null, () => null, () => false).Redact);
    }

    /// A determinate FALSE makes the AND determinate regardless of the throwing predicate,
    /// so the element is correctly left unredacted (spec §5.2).
    [Fact]
    public void A_throwing_predicate_does_not_force_a_match_when_another_is_determinately_false()
    {
        var c = Rules(new RedactionRule("r1", "app", false, "nomatch", null, "whatever"));
        Assert.False(c.Classify("app", () => "aid", () => throw new InvalidOperationException(), () => false).Redact);
    }

    /// Spec §7.1 mandates a `global` handling test and an earlier draft of this plan had none.
    [Fact]
    public void A_global_rule_matches_regardless_of_process()
    {
        var c = Rules(new RedactionRule("g", null, true, "aid", null, null));
        Assert.True(c.Classify("anything", () => "aid", () => "n", () => false).Redact);
        Assert.True(c.Classify("other", () => "aid", () => "n", () => false).Redact);
        Assert.False(c.Classify("anything", () => "different", () => "n", () => false).Redact);
    }

    /// Cheapest-first: a false processName must short-circuit before any name thunk is pulled.
    [Fact]
    public void A_non_matching_process_never_evaluates_the_name_thunk()
    {
        bool pulled = false;
        var c = Rules(new RedactionRule("r1", "other", false, null, null, ".*"));
        c.Classify("app", () => "aid", () => { pulled = true; return "n"; }, () => false);
        Assert.False(pulled);
    }

    [Theory]
    [InlineData("chrome")]
    [InlineData("CHROME")]
    public void A_rule_finds_its_app_whatever_the_upper_or_lower_case(string process)
    {
        var s = Rules(new RedactionRule("r1", "Chrome", false, "aid", null, null))
            .Classify(process, () => "aid", () => "name", () => false);
        Assert.True(s.Redact);
        Assert.Equal(RedactionSource.Rule, s.Source);
    }

    [Theory]
    [InlineData(null, null, "secret", false)]
    [InlineData(null, null, "^$", true)]      // an unreadable value counts as empty
    [InlineData("aid", null, null, false)]
    [InlineData(null, "^$", null, true)]
    public void An_unreadable_property_counts_as_empty_and_never_throws(string? aid, string? aidPattern, string? namePattern, bool redact)
    {
        static string? Unreadable() => throw new InvalidOperationException();
        var c = Rules(new RedactionRule("r1", "app", false, aid, aidPattern, namePattern));
        Assert.Equal(redact, c.Classify("app", Unreadable, Unreadable, () => false).Redact);
    }

    /// The pattern tracks 200 characters at once, so finding no match here needs far more than the 100 ms a
    /// rule gets. Without an answer in time the text must be hidden.
    [Fact]
    public void A_pattern_that_runs_out_of_time_hides_the_text()
    {
        var random = new Random(1);
        var text = string.Create(5_000_000, random, static (chars, r) =>
        {
            for (int i = 0; i < chars.Length; i++) chars[i] = r.Next(2) == 0 ? 'a' : 'b';
        });
        var c = Rules(new RedactionRule("r1", "app", false, null, null, "[ab]*a[ab]{200}c"));
        Assert.True(c.Classify("app", () => "", () => text, () => false).Redact);
    }

    /// <summary>ROUND 4, finding Q-h2 — an over-redaction my own S1 fix introduced.
    ///
    /// The eager snapshot walk fails closed on an unreadable identity, but it must only do so when a rule
    /// COULD apply to that process. Gating on HasRules meant that configuring any rule for app A caused a
    /// benign control in unrelated app B to be withheld the moment one of its property reads threw — the
    /// operator sees [REDACTED] on Notepad because they wrote a rule for their billing system.
    ///
    /// `RedactionRule.Matches` short-circuits on the process predicate before touching an identity thunk,
    /// so the LAZY path was already immune; only the eager walk needed this. Pinned at the classifier,
    /// which is where the predicate now lives and where it is directly testable.</summary>
    [Fact]
    public void A_process_scoped_rule_cannot_apply_to_an_unrelated_process()
    {
        var scoped = SensitivityClassifier.ForRules(new[]
        {
            new RedactionRule("billing", processName: "Contoso.Billing", global: false,
                              automationId: "Acct", automationIdPattern: null, namePattern: null)
        });

        Assert.True(scoped.HasRules);                            // rules DO exist...
        Assert.False(scoped.CouldMatchProcess("notepad"));        // ...but none can apply here
        Assert.True(scoped.CouldMatchProcess("Contoso.Billing")); // and they do apply there
        Assert.True(scoped.CouldMatchProcess("CONTOSO.BILLING")); // process match is case-insensitive
    }

    /// <summary>The other direction: a GLOBAL rule opts into a machine-wide blast radius by design, so it
    /// could match anywhere and the eager walk must fail closed everywhere. Without this fact an
    /// implementation that simply answered "false" would pass the fact above.</summary>
    [Fact]
    public void A_global_rule_could_apply_to_any_process()
    {
        var global = SensitivityClassifier.ForRules(new[]
        {
            new RedactionRule("any-secret", processName: null, global: true,
                              automationId: null, automationIdPattern: null, namePattern: "(?i)secret")
        });

        Assert.True(global.CouldMatchProcess("notepad"));
        Assert.True(global.CouldMatchProcess("anything-at-all"));
        Assert.True(global.CouldMatchProcess(null));
    }

    /// <summary>No rules ⇒ nothing could ever match, so the eager fail-closed can never fire on the
    /// default path (spec §4.4). This is the invariant Q-h1 asked about, pinned rather than reasoned.</summary>
    [Fact]
    public void With_no_rules_nothing_could_match_any_process()
    {
        Assert.False(SensitivityClassifier.OsOnly.HasRules);
        Assert.False(SensitivityClassifier.OsOnly.CouldMatchProcess("notepad"));
        Assert.False(SensitivityClassifier.OsOnly.CouldMatchProcess(null));
    }

    /// <summary>ROUND 5, finding Q-j2 — the PROCESS identity was the third unknowable, and it fell open.
    /// `RedactionRule.Matches` asks `!Global &amp;&amp; !string.Equals(ProcessName, processName)`, and
    /// `string.Equals("Contoso.Billing", null)` is FALSE — so an unidentifiable process made every
    /// process-scoped rule silently NOT match, and the content went out in the clear. Unknown was being
    /// read as "does not apply".</summary>
    [Fact]
    public void An_unknown_process_cannot_rule_out_a_process_scoped_rule()
    {
        var scoped = SensitivityClassifier.ForRules(new[]
        {
            new RedactionRule("billing", processName: "Contoso.Billing", global: false,
                              automationId: "Acct", automationIdPattern: null, namePattern: null)
        });

        Assert.True(scoped.CannotEvaluateFor(null));   // unknowable, so it must withhold
        Assert.True(scoped.CannotEvaluateFor(""));
        Assert.True(scoped.CannotEvaluateFor("   "));
        Assert.True(scoped.CouldMatchProcess(null));   // and the eager walk sees it as "could match"

        Assert.False(scoped.CannotEvaluateFor("notepad")); // a KNOWN name is answerable, not unknowable
    }

    /// <summary>The anti-over-redaction half. A GLOBAL rule applies regardless of process, so an unknown
    /// process name makes nothing unknowable and must NOT trigger a fail-closed — withholding there would
    /// cost real content for zero security gain. Without this fact, an implementation that simply returned
    /// true whenever the name was empty would pass the fact above.</summary>
    [Fact]
    public void An_unknown_process_is_not_unknowable_when_every_rule_is_global()
    {
        var global = SensitivityClassifier.ForRules(new[]
        {
            new RedactionRule("any-secret", processName: null, global: true,
                              automationId: null, automationIdPattern: null, namePattern: "(?i)secret")
        });

        Assert.False(global.CannotEvaluateFor(null));
        Assert.True(global.CouldMatchProcess(null));  // still could match — because it is GLOBAL, not unknown
    }

    /// <summary>Default path: no rules ⇒ nothing is unknowable, so an unknown process changes nothing.</summary>
    [Fact]
    public void With_no_rules_an_unknown_process_is_not_unknowable()
    {
        Assert.False(SensitivityClassifier.OsOnly.CannotEvaluateFor(null));
        Assert.False(SensitivityClassifier.OsOnly.CouldMatchProcess(null));
    }
}
