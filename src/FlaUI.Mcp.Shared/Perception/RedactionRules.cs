// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FlaUI.Mcp.Core.Perception;

/// <summary>One operator rule. All specified predicates must match (AND). Evaluated
/// cheapest-first — processName, then exact automationId, then regexes — so a false cheap predicate
/// short-circuits before any regex runs.</summary>
public sealed class RedactionRule
{
    private readonly Regex? _aidPattern, _namePattern;

    public RedactionRule(string name, string? processName, bool global,
                         string? automationId, string? automationIdPattern, string? namePattern)
    {
        Name = name; ProcessName = processName; Global = global; AutomationId = automationId;
        _aidPattern = Compile(automationIdPattern, name, nameof(automationIdPattern));
        _namePattern = Compile(namePattern, name, nameof(namePattern));
    }

    public string Name { get; }
    public string? ProcessName { get; }
    public bool Global { get; }
    public string? AutomationId { get; }

    private static Regex? Compile(string? pattern, string ruleName, string field)
    {
        if (string.IsNullOrEmpty(pattern)) return null;
        try
        {
            // NonBacktracking guarantees linear time and has no catastrophic backtracking by
            // construction. It rejects backreferences/lookaround — rejecting expressive-but-unbounded
            // patterns at LOAD is the design, not a limitation to work around.
            return new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
                             TimeSpan.FromMilliseconds(100));
        }
        catch (Exception ex)
        {
            throw new RedactionConfigException(
                $"Rule '{ruleName}': {field} cannot be compiled with RegexOptions.NonBacktracking " +
                $"({ex.Message}). Backreferences, lookaround and atomic groups are not supported — " +
                "rewrite the pattern without them.");
        }
    }

    public bool Matches(string? processName, Func<string?> automationId, Func<string?> rawName)
    {
        if (!Global && !string.Equals(ProcessName, processName, StringComparison.OrdinalIgnoreCase))
            return false;                                    // cheapest predicate, short-circuits

        if (AutomationId is not null &&
            !string.Equals(AutomationId, Safe(automationId), StringComparison.Ordinal)) return false;

        if (_aidPattern is not null && !IsMatch(_aidPattern, Safe(automationId))) return false;
        if (_namePattern is not null && !IsMatch(_namePattern, Safe(rawName))) return false;
        return true;
    }

    // An ABSENT value is not an exception: Regex.IsMatch(null, ...) throws, and many UIA elements
    // legitimately have no Name. Normalising to "" keeps one namePattern rule from redacting every
    // nameless element in its scoped process.
    private static string Safe(Func<string?> read)
    {
        try { return read() ?? string.Empty; } catch { return string.Empty; }
    }

    // A genuinely UNEXPECTED failure (regex timeout on pathological input) fails closed at THIS
    // predicate only; the rule's AND still applies.
    private static bool IsMatch(Regex re, string value)
    {
        try { return re.IsMatch(value); } catch { return true; }
    }
}

/// <summary>A malformed rule file is FATAL at startup: an operator who authored a rule file is
/// depending on a shield, and starting with an empty rule set silently voids protection they asked
/// for.</summary>
public sealed class RedactionConfigException(string message) : Exception(message);

internal sealed record RuleDto(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("processName")] string? ProcessName,
    [property: JsonPropertyName("global")] bool Global,
    [property: JsonPropertyName("automationId")] string? AutomationId,
    [property: JsonPropertyName("automationIdPattern")] string? AutomationIdPattern,
    [property: JsonPropertyName("namePattern")] string? NamePattern);

internal sealed record RuleFileDto(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("rules")] List<RuleDto>? Rules);

public static class RedactionRuleFile
{
    public const int MaxRules = 64;
    private const int SupportedVersion = 1;

    // The settings RuleFileDto and RuleDto read. A setting added to a DTO must be added here too, or a
    // file that uses it is refused.
    private static readonly string[] FileSettings = { "version", "rules" };
    private static readonly string[] RuleSettings =
        { "name", "processName", "global", "automationId", "automationIdPattern", "namePattern" };

    public static RedactionRule[] Load(string path)
    {
        if (!File.Exists(path))
            throw new RedactionConfigException($"Redaction rule file not found: '{path}'.");
        return Parse(File.ReadAllBytes(path), path);
    }

    /// <summary>Parse rules from bytes the caller has ALREADY read. <paramref name="path"/> only names the
    /// file in error messages.
    ///
    /// This overload exists so a caller that needs both the rules and the file's HASH can read once.
    /// Reading twice — once to parse, once to hash — lets the file change in between, and the recorded
    /// hash then describes content that was never loaded. That hash is exactly what check-redaction-rules
    /// compares to decide whether a running server is enforcing the file on disk, so a second read makes
    /// that diagnostic lie in BOTH directions: "in sync" when it is not, and "out of sync" when it is.</summary>
    public static RedactionRule[] Parse(byte[] bytes, string path)
    {
        RuleFileDto? dto;
        JsonElement root;
        try
        {
            // BOM-detecting decode, so a UTF-8 or UTF-16 BOM'd rule file behaves exactly as it did when
            // this was File.ReadAllText. System.Text.Json rejects a leading BOM outright, so handing it
            // raw bytes would turn a perfectly valid operator file into "could not parse".
            using var reader = new StreamReader(new MemoryStream(bytes), System.Text.Encoding.UTF8,
                                                detectEncodingFromByteOrderMarks: true);
            root = JsonSerializer.Deserialize<JsonElement>(reader.ReadToEnd());
            dto = root.Deserialize<RuleFileDto>();
        }
        catch (Exception ex) { throw new RedactionConfigException($"Could not parse '{path}': {ex.Message}"); }

        if (dto is null) throw new RedactionConfigException($"Could not parse '{path}': empty document.");
        // A newer file may carry settings this build does not know, so its version is the useful complaint.
        // With no version at all, a misspelt one is.
        if (!root.TryGetProperty("version", out _)) CheckSettings(root, FileSettings, $"'{path}'");
        if (dto.Version != SupportedVersion)
            throw new RedactionConfigException(
                $"Unsupported redaction rule file version {dto.Version} (this build supports {SupportedVersion}).");

        CheckSettings(root, FileSettings, $"'{path}'");

        var rules = dto.Rules ?? throw new RedactionConfigException(
            $"'{path}': 'rules' is missing. Write \"rules\": [] if you want no rules.");
        if (rules.Count > MaxRules)
            throw new RedactionConfigException(
                $"{rules.Count} rules exceeds the maximum of {MaxRules}. More than {MaxRules} rules is a policy " +
                "problem, not a configuration problem.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var built = new List<RedactionRule>(rules.Count);
        for (int i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            if (r is null)
                throw new RedactionConfigException($"Rule at index {i}: is null. Remove it or write a rule in its place.");
            // Blank counts as not set: kept, it would match only a blank id and switch the whole rule off.
            var automationId = string.IsNullOrWhiteSpace(r.AutomationId) ? null : r.AutomationId;
            var label = string.IsNullOrWhiteSpace(r.Name) ? $"at index {i}" : $"'{r.Name}'";
            CheckSettings(root.GetProperty("rules")[i], RuleSettings, $"Rule {label}");
            if (string.IsNullOrWhiteSpace(r.Name))
                throw new RedactionConfigException($"Rule {label}: 'name' is required and must be non-empty.");
            if (!seen.Add(r.Name!))
                throw new RedactionConfigException($"Rule '{r.Name}': duplicate rule name.");
            if (r.Global && !string.IsNullOrEmpty(r.ProcessName))
                throw new RedactionConfigException(
                    $"Rule '{r.Name}': 'global' and 'processName' are mutually exclusive.");
            if (!r.Global && string.IsNullOrWhiteSpace(r.ProcessName))
                throw new RedactionConfigException(
                    $"Rule '{r.Name}': needs 'processName', or 'global': true to opt into a machine-wide rule.");
            if (automationId is null && string.IsNullOrEmpty(r.AutomationIdPattern)
                && string.IsNullOrEmpty(r.NamePattern))
                throw new RedactionConfigException(
                    $"Rule '{r.Name}': needs at least one of automationId / automationIdPattern / namePattern. " +
                    "A rule with no element predicate would redact an entire process.");

            RejectBlankPattern(r.AutomationIdPattern, "automationIdPattern", label);
            RejectBlankPattern(r.NamePattern, "namePattern", label);

            // Trimmed: a padded name would load, never match, and silently redact nothing.
            var processName = r.ProcessName?.Trim();
            if (processName is not null && processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new RedactionConfigException(
                    $"Rule '{r.Name}': write 'processName' without '.exe'. '{processName}' would never match.");

            built.Add(new RedactionRule(r.Name!, processName, r.Global,
                                        automationId, r.AutomationIdPattern, r.NamePattern));
        }
        return built.ToArray();
    }

    /// <summary>Refuse a setting this build does not know, or one set twice. The JSON reader skips the first
    /// and keeps only the last of the second, so either would hide less than the operator wrote.</summary>
    private static void CheckSettings(JsonElement obj, string[] known, string where)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var setting in obj.EnumerateObject())
        {
            if (!known.Contains(setting.Name, StringComparer.Ordinal))
            {
                var meant = known.FirstOrDefault(k => string.Equals(k, setting.Name, StringComparison.OrdinalIgnoreCase));
                throw new RedactionConfigException(
                    $"{where}: unknown setting '{setting.Name}'. " +
                    (meant is not null ? $"Did you mean '{meant}'?" : $"Remove it, or use one of: {string.Join(", ", known)}."));
            }
            if (!seen.Add(setting.Name))
                throw new RedactionConfigException($"{where}: '{setting.Name}' is set more than once. Keep only one.");
        }
    }

    // An empty pattern counts as not set. One of only spaces would match almost nothing and, because every
    // condition must match, switch the whole rule off.
    private static void RejectBlankPattern(string? pattern, string field, string label)
    {
        if (!string.IsNullOrEmpty(pattern) && string.IsNullOrWhiteSpace(pattern))
            throw new RedactionConfigException(
                $"Rule {label}: '{field}' contains only spaces. Write a pattern or remove the setting.");
    }
}
