// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.IO;
using System.Linq;
using FlaUI.Mcp.Core.Perception;
using Xunit;

namespace FlaUI.Mcp.Tests.Perception;

public class RedactionRuleLoaderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sp3rules").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private string Write(string json)
    {
        var p = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(p, json);
        return p;
    }

    private static RedactionConfigException Rejects(string path) =>
        Assert.Throws<RedactionConfigException>(() => RedactionRuleFile.Load(path));

    [Fact]
    public void A_valid_file_loads_its_rules_in_order()
    {
        var p = Write("""
        { "version": 1, "rules": [
          { "name": "a", "processName": "devenv", "automationId": "tokenBox" },
          { "name": "b", "processName": "chrome", "automationIdPattern": "^cc_" } ] }
        """);
        var rules = RedactionRuleFile.Load(p);
        Assert.Equal(new[] { "a", "b" }, Array.ConvertAll(rules, r => r.Name));
    }

    [Fact] public void A_missing_file_is_rejected() =>
        Assert.Contains("not found", Rejects(Path.Combine(_dir, "nope.json")).Message, StringComparison.OrdinalIgnoreCase);

    [Fact] public void Malformed_json_is_rejected() =>
        Assert.Contains("parse", Rejects(Write("{ not json")).Message, StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    [InlineData(-1)]
    public void An_unknown_version_is_rejected(int version) =>
        Assert.Contains($"version {version} ", Rejects(Write($$"""{ "version": {{version}}, "rules": [] }""")).Message, StringComparison.Ordinal);

    [Fact] public void A_duplicate_rule_name_is_rejected_and_named() =>
        Assert.Contains("dup", Rejects(Write("""
        { "version": 1, "rules": [
          { "name": "dup", "processName": "a", "automationId": "x" },
          { "name": "dup", "processName": "b", "automationId": "y" } ] }
        """)).Message, StringComparison.Ordinal);

    [Fact] public void A_rule_with_no_element_predicate_is_rejected_and_named() =>
        Assert.Contains("bare", Rejects(Write("""
        { "version": 1, "rules": [ { "name": "bare", "processName": "a" } ] }
        """)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("", "namePattern")]
    [InlineData("  ", "namePattern")]
    [InlineData("", "automationIdPattern")]
    [InlineData("  ", "automationIdPattern")]
    public void A_blank_automationId_counts_as_not_set(string automationId, string otherField)
    {
        var rule = Assert.Single(RedactionRuleFile.Load(Write($$"""
        { "version": 1, "rules": [ { "name": "r", "processName": "app", "automationId": "{{automationId}}", "{{otherField}}": "secret" } ] }
        """)));
        Assert.True(rule.Matches("app", () => "secretBox", () => "my secret"));
        Assert.False(rule.Matches("app", () => "other", () => "other"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_rule_whose_only_condition_is_a_blank_automationId_is_rejected_and_named(string automationId) =>
        Assert.Contains("hollow", Rejects(Write($$"""
        { "version": 1, "rules": [ { "name": "hollow", "processName": "a", "automationId": "{{automationId}}" } ] }
        """)).Message, StringComparison.Ordinal);

    [Fact] public void An_automationId_keeps_its_own_spaces() =>
        Assert.Equal(" x ", Assert.Single(RedactionRuleFile.Load(Write("""
        { "version": 1, "rules": [ { "name": "r", "processName": "a", "automationId": " x " } ] }
        """))).AutomationId);

    [Theory]
    [InlineData("")]
    [InlineData("\"name\": null,")]
    [InlineData("\"name\": \"\",")]
    [InlineData("\"name\": \"  \",")]
    public void A_missing_or_blank_rule_name_is_rejected_and_located(string name)
    {
        var message = Rejects(Write($$"""
        { "version": 1, "rules": [ { {{name}} "processName": "a", "automationId": "x" } ] }
        """)).Message;
        Assert.Contains("at index 0", message, StringComparison.Ordinal);
        Assert.Contains("'name' is required", message, StringComparison.Ordinal);
    }

    [Fact] public void A_null_rule_is_rejected_and_located() =>
        Assert.Contains("at index 1", Rejects(Write("""
        { "version": 1, "rules": [ { "name": "ok", "processName": "a", "automationId": "x" }, null ] }
        """)).Message, StringComparison.Ordinal);

    [Fact] public void Global_together_with_processName_is_rejected_and_named() =>
        Assert.Contains("both", Rejects(Write("""
        { "version": 1, "rules": [ { "name": "both", "global": true, "processName": "a", "automationId": "x" } ] }
        """)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\\t")]
    public void A_blank_processName_is_rejected_and_named(string processName) =>
        Assert.Contains("blank", Rejects(Write($$"""
        { "version": 1, "rules": [ { "name": "blank", "processName": "{{processName}}", "automationId": "x" } ] }
        """)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData(" chrome ")]
    [InlineData("\\tchrome\\n")]
    public void Spaces_around_processName_do_not_stop_a_rule_from_matching(string processName)
    {
        var rule = Assert.Single(RedactionRuleFile.Load(Write($$"""
        { "version": 1, "rules": [ { "name": "padded", "processName": "{{processName}}", "automationId": "x" } ] }
        """)));
        Assert.Equal("chrome", rule.ProcessName);
        Assert.True(rule.Matches("chrome", () => "x", () => null));
        Assert.False(rule.Matches("notepad", () => "x", () => null));
    }

    [Fact] public void A_rule_that_is_neither_global_nor_process_scoped_is_rejected_and_named() =>
        Assert.Contains("floating", Rejects(Write("""
        { "version": 1, "rules": [ { "name": "floating", "automationId": "x" } ] }
        """)).Message, StringComparison.Ordinal);

    // Strictness: each of these used to load without a warning and hide less than the operator wrote.
    // The message must name the setting, and the rule it is in, so the operator knows what to correct.

    [Theory]
    [InlineData("""{ "version": 1, "Rules": [] }""", "Rules")]
    [InlineData("""{ "version": 1, "rules": [], "comment": "x" }""", "comment")]
    [InlineData("""{ "Version": 1, "rules": [] }""", "Version")]
    public void An_unknown_top_level_setting_is_rejected_and_named(string json, string setting) =>
        Assert.Contains($"unknown setting '{setting}'", Rejects(Write(json)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("namepattern")]
    [InlineData("comment")]
    public void An_unknown_setting_in_a_rule_is_rejected_and_named(string setting)
    {
        var message = Rejects(Write($$"""
        { "version": 1, "rules": [ { "name": "typo", "processName": "a", "automationId": "x", "{{setting}}": "y" } ] }
        """)).Message;
        Assert.Contains("'typo'", message, StringComparison.Ordinal);
        Assert.Contains($"unknown setting '{setting}'", message, StringComparison.Ordinal);
    }

    [Fact] public void A_wrongly_cased_setting_is_answered_with_the_right_spelling() =>
        Assert.Contains("Did you mean 'namePattern'?", Rejects(Write("""
        { "version": 1, "rules": [ { "name": "typo", "processName": "a", "automationId": "x", "NAMEPATTERN": "y" } ] }
        """)).Message, StringComparison.Ordinal);

    [Fact] public void An_unknown_setting_in_an_unnamed_rule_is_located_by_position()
    {
        var message = Rejects(Write("""
        { "version": 1, "rules": [ { "name": "ok", "processName": "a", "automationId": "x" },
                                   { "Name": "typo", "processName": "a", "automationId": "x" } ] }
        """)).Message;
        Assert.Contains("at index 1", message, StringComparison.Ordinal);
        Assert.Contains("unknown setting 'Name'", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "version": 1 }""")]
    [InlineData("""{ "version": 1, "rules": null }""")]
    public void A_missing_or_null_rule_list_is_rejected(string json) =>
        Assert.Contains("'rules' is missing", Rejects(Write(json)).Message, StringComparison.Ordinal);

    /// An empty list is a deliberate statement, unlike a missing one.
    [Fact] public void An_explicitly_empty_rule_list_loads() =>
        Assert.Empty(RedactionRuleFile.Load(Write("""{ "version": 1, "rules": [] }""")));

    /// A newer file may carry settings this build does not know; the version is the useful complaint.
    [Fact] public void An_unsupported_version_is_reported_before_its_unknown_settings() =>
        Assert.Contains("version 2", Rejects(Write("""{ "version": 2, "rules": [], "new": 1 }""")).Message, StringComparison.Ordinal);

    [Fact] public void A_repeated_rule_list_is_rejected_and_named() =>
        Assert.Contains("'rules' is set more than once", Rejects(Write("""
        { "version": 1, "rules": [ { "name": "a", "processName": "a", "automationId": "x" } ], "rules": [] }
        """)).Message, StringComparison.Ordinal);

    [Fact] public void A_repeated_setting_in_a_rule_is_rejected_and_named()
    {
        var message = Rejects(Write("""
        { "version": 1, "rules": [ { "name": "twice", "processName": "a", "automationId": "x", "automationId": "y" } ] }
        """)).Message;
        Assert.Contains("'twice'", message, StringComparison.Ordinal);
        Assert.Contains("'automationId' is set more than once", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("namePattern", "  ")]
    [InlineData("namePattern", "\\t")]
    [InlineData("automationIdPattern", "  ")]
    public void A_pattern_of_only_spaces_is_rejected_and_named(string field, string pattern)
    {
        var message = Rejects(Write($$"""
        { "version": 1, "rules": [ { "name": "blank", "processName": "a", "automationId": "x", "{{field}}": "{{pattern}}" } ] }
        """)).Message;
        Assert.Contains("'blank'", message, StringComparison.Ordinal);
        Assert.Contains($"'{field}'", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("namePattern")]
    [InlineData("automationIdPattern")]
    public void An_empty_pattern_counts_as_not_set(string field)
    {
        var rule = Assert.Single(RedactionRuleFile.Load(Write($$"""
        { "version": 1, "rules": [ { "name": "r", "processName": "a", "automationId": "x", "{{field}}": "" } ] }
        """)));
        Assert.True(rule.Matches("a", () => "x", () => "anything"));
    }

    [Theory]
    [InlineData("app.exe")]
    [InlineData("APP.EXE")]
    [InlineData(" app.exe ")]
    public void A_processName_with_exe_is_rejected_and_named(string processName)
    {
        var message = Rejects(Write($$"""
        { "version": 1, "rules": [ { "name": "suffix", "processName": "{{processName}}", "automationId": "x" } ] }
        """)).Message;
        Assert.Contains("'suffix'", message, StringComparison.Ordinal);
        Assert.Contains("without '.exe'", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("C:\\\\Tools\\\\app")]
    [InlineData("C:\\\\Tools\\\\app.exe")]
    [InlineData("tools/app")]
    [InlineData("app*")]
    [InlineData("ap?")]
    public void A_processName_with_a_path_or_wildcard_is_rejected_and_named(string processName)
    {
        var message = Rejects(Write($$"""
        { "version": 1, "rules": [ { "name": "pathy", "processName": "{{processName}}", "automationId": "x" } ] }
        """)).Message;
        Assert.Contains("'pathy'", message, StringComparison.Ordinal);
        Assert.Contains("no folder or wildcard", message, StringComparison.Ordinal);
    }

    /// Decoded leniently, the bad byte becomes a replacement character and the rule never matches.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_that_is_not_utf8_is_rejected(bool withUtf8Bom)
    {
        var p = Path.Combine(_dir, "latin1.json");
        var body = System.Text.Encoding.Latin1.GetBytes("""{ "version": 1, "rules": [ { "name": "r", "processName": "a", "namePattern": "Café" } ] }""");
        File.WriteAllBytes(p, withUtf8Bom ? [0xEF, 0xBB, 0xBF, .. body] : body);
        Assert.Contains("not saved as UTF-8", Rejects(p).Message, StringComparison.Ordinal);
    }

    public static TheoryData<string> UnicodeEncodings => new() { "utf-8", "utf-8 bom", "utf-16", "utf-16BE" };

    [Theory]
    [MemberData(nameof(UnicodeEncodings))]
    public void Accented_and_greek_letters_load_from_every_unicode_encoding(string encoding)
    {
        var p = Path.Combine(_dir, "unicode.json");
        File.WriteAllText(p, """{ "version": 1, "rules": [ { "name": "r", "processName": "a", "namePattern": "Café Αθήνα" } ] }""",
            encoding == "utf-8" ? new System.Text.UTF8Encoding(false)
            : encoding == "utf-8 bom" ? new System.Text.UTF8Encoding(true) : System.Text.Encoding.GetEncoding(encoding));
        Assert.True(Assert.Single(RedactionRuleFile.Load(p)).Matches("a", () => null, () => "Café Αθήνα"));
    }

    [Fact] public void A_rule_using_every_setting_with_dots_in_its_processName_loads()
    {
        var rule = Assert.Single(RedactionRuleFile.Load(Write("""
        { "version": 1, "rules": [ { "name": "all", "processName": "Contoso.Billing", "global": false,
          "automationId": "x", "automationIdPattern": "x", "namePattern": "y" } ] }
        """)));
        Assert.True(rule.Matches("Contoso.Billing", () => "x", () => "y"));
    }

    /// A newer version may also change what a setting holds.
    [Fact] public void An_unsupported_version_is_reported_before_changed_types() =>
        Assert.Contains("version 2", Rejects(Write("""{ "version": 2, "rules": { "a": 1 } }""")).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("""{ "rules": [] }""")]
    [InlineData("""{ "version": null, "rules": [] }""")]
    public void A_missing_or_null_version_is_rejected(string json) =>
        Assert.Contains("'version' is missing", Rejects(Write(json)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("""{ "version": "1", "rules": [] }""", "'version' must be a whole number")]
    [InlineData("""{ "version": 1.5, "rules": [] }""", "'version' must be a whole number")]
    [InlineData("""{ "version": 1, "rules": {} }""", "'rules' must be a list")]
    [InlineData("""{ "version": 1, "rules": [ 5 ] }""", "Rule at index 0")]
    [InlineData("[]", "must be an object")]
    [InlineData("null", "must be an object")]
    public void A_setting_of_the_wrong_type_is_rejected_and_named(string json, string expected) =>
        Assert.Contains(expected, Rejects(Write(json)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("global", "\"true\"", "'global' must be true or false")]
    [InlineData("global", "null", "'global' must be true or false")]
    [InlineData("namePattern", "5", "'namePattern' must be text")]
    [InlineData("automationIdPattern", "[]", "'automationIdPattern' must be text")]
    [InlineData("automationId", "true", "'automationId' must be text")]
    public void A_rule_setting_of_the_wrong_type_is_rejected_and_named(string setting, string value, string expected)
    {
        var message = Rejects(Write($$"""
        { "version": 1, "rules": [ { "name": "typed", "processName": "a", "{{setting}}": {{value}} } ] }
        """)).Message;
        Assert.Contains("'typed'", message, StringComparison.Ordinal);
        Assert.Contains(expected, message, StringComparison.Ordinal);
    }

    /// Half of a two-part character cannot be read as text.
    [Theory]
    [InlineData("""{ "version": 1, "rules": [ { "name": "a", "global": true, "namePattern": "\ud800" } ] }""")]
    [InlineData("""{ "version": 1, "rules": [], "\ud800": 1 }""")]
    public void Unreadable_text_is_rejected(string json) =>
        Assert.Contains("parse", Rejects(Write(json)).Message, StringComparison.OrdinalIgnoreCase);

    [Fact] public void A_null_text_setting_counts_as_not_set()
    {
        var rule = Assert.Single(RedactionRuleFile.Load(Write("""
        { "version": 1, "rules": [ { "name": "r", "processName": null, "global": true,
          "automationId": null, "automationIdPattern": null, "namePattern": "x" } ] }
        """)));
        Assert.True(rule.Matches("any", () => null, () => "x"));
    }

    [Fact] public void A_pattern_that_is_not_valid_is_not_blamed_on_unsupported_features()
    {
        var message = Rejects(Write("""
        { "version": 1, "rules": [ { "name": "open", "global": true, "namePattern": "[unclosed" } ] }
        """)).Message;
        Assert.Contains("'open'", message, StringComparison.Ordinal);
        Assert.Contains("not a valid pattern", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Backreferences", message, StringComparison.Ordinal);
    }

    /// NonBacktracking cannot compile a backreference. Rejecting at LOAD is the whole point:
    /// a per-match timeout is charged per rule PER NODE, so one pathological pattern would burn
    /// 100ms x N nodes on every snapshot.
    [Fact] public void A_pattern_NonBacktracking_cannot_compile_is_rejected_and_named() =>
        Assert.Contains("backref", Rejects(Write("""
        { "version": 1, "rules": [ { "name": "backref", "global": true, "namePattern": "(a)\\1" } ] }
        """)).Message, StringComparison.Ordinal);

    [Fact]
    public void More_than_MaxRules_is_rejected()
    {
        var items = string.Join(",", Enumerable.Range(0, RedactionRuleFile.MaxRules + 1)
            .Select(i => $$"""{ "name": "r{{i}}", "global": true, "automationId": "x" }"""));
        Assert.Contains("64", Rejects(Write($$"""{ "version": 1, "rules": [ {{items}} ] }""")).Message, StringComparison.Ordinal);
    }

    /// The dry run prints only the message, so a refusal of the file as a whole must name the file.
    [Fact]
    public void A_refusal_of_the_whole_file_names_the_file()
    {
        var many = string.Join(",", Enumerable.Repeat("{}", RedactionRuleFile.MaxRules + 1));
        foreach (var json in new[] { "[]", """{ "version": 2, "rules": [] }""", """{ "version": 1 }""",
                                     $$"""{ "version": 1, "rules": [ {{many}} ] }""" })
        {
            var p = Write(json);
            Assert.Contains(p, Rejects(p).Message, StringComparison.Ordinal);
        }
    }

    [Fact] public void A_wrongly_cased_repeat_of_a_setting_is_not_answered_with_its_right_spelling()
    {
        var message = Rejects(Write("""
        { "version": 1, "rules": [ { "name": "r", "Name": "y", "processName": "a", "automationId": "x" } ] }
        """)).Message;
        Assert.Contains("'name' is already set", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Did you mean", message, StringComparison.Ordinal);
    }

    /// Startup reads the rule file ONCE and both hashes and parses those same bytes, so parsing moved off
    /// File.ReadAllText onto a byte overload. ReadAllText detected a BOM; System.Text.Json REJECTS a
    /// leading BOM outright. Without BOM-detecting decode, every BOM'd rule file — what Notepad and many
    /// editors produce by default on Windows — would become "could not parse" and refuse server startup.
    [Fact]
    public void A_rule_file_saved_with_a_utf8_bom_still_loads()
    {
        var p = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(p, """{ "version": 1, "rules": [ { "name": "a", "global": true, "automationId": "x" } ] }""",
                          new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Assert.Equal("a", Assert.Single(RedactionRuleFile.Load(p)).Name);
    }

    /// The byte overload and the path overload must agree — the server and the check-redaction-rules
    /// CLI both use Parse, and these tests mostly use Load.
    [Fact]
    public void Parse_over_bytes_agrees_with_Load_over_the_same_file()
    {
        const string json = """
        { "version": 1, "rules": [
          { "name": "a", "processName": "devenv", "automationId": "tokenBox" },
          { "name": "b", "processName": "chrome", "automationIdPattern": "^cc_" } ] }
        """;
        var p = Write(json);
        Assert.Equal(Array.ConvertAll(RedactionRuleFile.Load(p), r => r.Name),
                     Array.ConvertAll(RedactionRuleFile.Parse(File.ReadAllBytes(p), p), r => r.Name));
    }
}
