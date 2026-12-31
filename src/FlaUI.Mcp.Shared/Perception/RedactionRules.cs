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
        catch (RegexParseException ex)
        {
            throw new RedactionConfigException($"Rule '{ruleName}': {field} is not a valid pattern ({ex.Message}).");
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

public static class RedactionRuleFile
{
    public const int MaxRules = 64;
    private const int SupportedVersion = 1;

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
        try
        {
            // BOM-detecting decode, so a UTF-8 or UTF-16 BOM'd rule file behaves exactly as it did when
            // this was File.ReadAllText. System.Text.Json rejects a leading BOM outright, so handing it
            // raw bytes would turn a perfectly valid operator file into "could not parse".
            // Strict UTF-8: a lenient decode turns a bad byte into a replacement character, and the rule
            // then never matches. Its BOM is skipped here because the reader would answer it by switching to
            // the lenient decoder.
            var bom = System.Text.Encoding.UTF8.Preamble;
            int start = bytes.AsSpan().StartsWith(bom) ? bom.Length : 0;
            using var reader = new StreamReader(new MemoryStream(bytes, start, bytes.Length - start),
                                                new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true),
                                                detectEncodingFromByteOrderMarks: true);
            using var doc = JsonDocument.Parse(reader.ReadToEnd());
            return ReadFile(doc.RootElement, $"'{path}'");
        }
        catch (System.Text.DecoderFallbackException)
        {
            throw new RedactionConfigException($"'{path}' is not saved as UTF-8. Open it in an editor and save it as UTF-8.");
        }
        catch (Exception ex) when (ex is not RedactionConfigException)
        {
            throw new RedactionConfigException($"Could not parse '{path}': {ex.Message}");
        }
    }

    private static RedactionRule[] ReadFile(JsonElement root, string where)
    {
        // A newer file may carry settings, or types, this build does not know: its version is the useful complaint.
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var v)
            && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var number) && number != SupportedVersion)
            throw new RedactionConfigException(
                $"{where}: unsupported redaction rule file version {number} (this build supports {SupportedVersion}).");

        var file = ReadSettings(root, where, "version", "rules");
        if (!file.TryGetValue("version", out var version) || version.ValueKind == JsonValueKind.Null)
            throw new RedactionConfigException($"{where}: 'version' is missing. Write \"version\": {SupportedVersion}.");
        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out _))
            throw new RedactionConfigException($"{where}: 'version' must be a whole number. Write \"version\": {SupportedVersion}.");
        if (!file.TryGetValue("rules", out var rules) || rules.ValueKind == JsonValueKind.Null)
            throw new RedactionConfigException($"{where}: 'rules' is missing. Write \"rules\": [] if you want no rules.");
        if (rules.ValueKind != JsonValueKind.Array)
            throw new RedactionConfigException($"{where}: 'rules' must be a list, written [ ... ].");

        int count = rules.GetArrayLength();
        if (count > MaxRules)
            throw new RedactionConfigException(
                $"{where}: {count} rules exceeds the maximum of {MaxRules}. Combine or remove rules: more than {MaxRules} " +
                "is a policy problem, not a configuration problem.");

        var names = new HashSet<string>(StringComparer.Ordinal);
        var built = new List<RedactionRule>(count);
        foreach (var element in rules.EnumerateArray())
            built.Add(ReadRule(element, built.Count, names));
        return built.ToArray();
    }

    private static RedactionRule ReadRule(JsonElement element, int index, HashSet<string> names)
    {
        var where = $"Rule at index {index}";
        // Name the rule in every message below as soon as it has a name.
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("name", out var n)
            && n.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(n.GetString()))
            where = $"Rule '{n.GetString()}'";

        var settings = ReadSettings(element, where,
            "name", "processName", "global", "automationId", "automationIdPattern", "namePattern");
        var name = ReadText(settings, "name", where);
        var processName = ReadText(settings, "processName", where);
        var global = ReadFlag(settings, "global", where);
        var automationId = ReadText(settings, "automationId", where);
        // Blank counts as not set: kept, it would match only a blank id and switch the whole rule off.
        if (string.IsNullOrWhiteSpace(automationId)) automationId = null;
        var automationIdPattern = ReadPattern(settings, "automationIdPattern", where);
        var namePattern = ReadPattern(settings, "namePattern", where);

        if (string.IsNullOrWhiteSpace(name))
            throw new RedactionConfigException($"{where}: 'name' is required and must be non-empty.");
        if (!names.Add(name))
            throw new RedactionConfigException($"{where}: duplicate rule name.");
        if (global && !string.IsNullOrEmpty(processName))
            throw new RedactionConfigException($"{where}: 'global' and 'processName' are mutually exclusive.");
        if (!global && string.IsNullOrWhiteSpace(processName))
            throw new RedactionConfigException(
                $"{where}: needs 'processName', or 'global': true to opt into a machine-wide rule.");
        if (automationId is null && automationIdPattern is null && namePattern is null)
            throw new RedactionConfigException(
                $"{where}: needs at least one of automationId / automationIdPattern / namePattern. " +
                "A rule with no element predicate would redact an entire process.");

        // Trimmed: a padded name would load, never match, and silently redact nothing.
        processName = processName?.Trim();
        if (processName is not null && processName.IndexOfAny(['\\', '/', '*', '?']) >= 0)
            throw new RedactionConfigException(
                $"{where}: 'processName' takes a plain name with no folder or wildcard, such as \"notepad\". " +
                $"'{processName}' would never match.");
        if (processName is not null && processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new RedactionConfigException(
                $"{where}: write 'processName' without '.exe'. '{processName}' would never match.");

        return new RedactionRule(name, processName, global, automationId, automationIdPattern, namePattern);
    }

    /// <summary>Read an object's settings, refusing one this build does not know or one set twice. Skipping
    /// either would hide less than the operator wrote.</summary>
    private static Dictionary<string, JsonElement> ReadSettings(JsonElement obj, string where, params string[] known)
    {
        if (obj.ValueKind != JsonValueKind.Object)
            throw new RedactionConfigException($"{where}: must be an object, written {{ ... }}.");
        var settings = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var setting in obj.EnumerateObject())
        {
            if (!known.Contains(setting.Name, StringComparer.Ordinal))
            {
                var meant = known.FirstOrDefault(k => string.Equals(k, setting.Name, StringComparison.OrdinalIgnoreCase));
                throw new RedactionConfigException(
                    $"{where}: unknown setting '{setting.Name}'. " +
                    (meant is not null && obj.TryGetProperty(meant, out _) ? $"'{meant}' is already set, so remove this one."
                     : meant is not null ? $"Did you mean '{meant}'?" : $"Remove it, or use one of: {string.Join(", ", known)}."));
            }
            if (!settings.TryAdd(setting.Name, setting.Value))
                throw new RedactionConfigException($"{where}: '{setting.Name}' is set more than once. Keep only one.");
        }
        return settings;
    }

    // null counts as not set.
    private static string? ReadText(Dictionary<string, JsonElement> settings, string key, string where)
    {
        if (!settings.TryGetValue(key, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : throw new RedactionConfigException($"{where}: '{key}' must be text in quotes.");
    }

    private static bool ReadFlag(Dictionary<string, JsonElement> settings, string key, string where)
    {
        if (!settings.TryGetValue(key, out var value)) return false;
        return value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : throw new RedactionConfigException($"{where}: '{key}' must be true or false, without quotes.");
    }

    // An empty pattern counts as not set. A blank one would match almost nothing and, because every
    // condition must match, switch the whole rule off.
    private static string? ReadPattern(Dictionary<string, JsonElement> settings, string key, string where)
    {
        var pattern = ReadText(settings, key, where);
        if (string.IsNullOrEmpty(pattern)) return null;
        return !string.IsNullOrWhiteSpace(pattern)
            ? pattern
            : throw new RedactionConfigException(
                $"{where}: '{key}' is blank. Write a pattern or remove the setting.");
    }
}
