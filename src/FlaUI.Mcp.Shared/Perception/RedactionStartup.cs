// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.IO;
using System.Security.Cryptography;

namespace FlaUI.Mcp.Core.Perception;

/// <summary>Loads the operator's redaction rules when a server starts. ABSENT flag means the feature is off
/// and the server starts normally. Flag PRESENT but the file missing or malformed means refuse to start: an
/// operator who wrote a rule file depends on it, and starting without rules silently voids that.</summary>
public static class RedactionStartup
{
    public const int RefusedExitCode = 2;

    /// <summary>Returns null when the server may start, otherwise the exit code. A refusal goes to
    /// <paramref name="stderr"/> AND <paramref name="durableLog"/>: a server that refused to start has no
    /// tools to report through, and the operator may never open stderr.</summary>
    public static int? TryLoad(string? path, TextWriter stderr, Action<string> durableLog,
        out SensitivityClassifier classifier, out string? rulesSha, Func<string, byte[]>? readFile = null)
    {
        classifier = SensitivityClassifier.OsOnly;
        rulesSha = null;
        if (path is null) return null;
        try
        {
            // ONE read: the bytes hashed are the bytes parsed. Reading twice (parse, then hash) lets the file
            // change in between, and this hash is what check-redaction-rules compares to decide whether the
            // running server is enforcing the file on disk.
            byte[] bytes = (readFile ?? File.ReadAllBytes)(path);
            classifier = SensitivityClassifier.ForRules(RedactionRuleFile.Parse(bytes, path));
            rulesSha = Convert.ToHexString(SHA256.HashData(bytes));
            return null;
        }
        catch (RedactionConfigException ex)
        {
            // For the HUMAN. Name both exits so recovery needs no guesswork.
            return Refuse($"flaui-mcp: refusing to start — {ex.Message}\n" +
                          $"Correct '{path}', or remove --redaction-rules to start without rules.");
        }
        catch (Exception ex)
        {
            // The file could not be READ AT ALL: locked by an editor, permissions, or deleted meanwhile.
            // Deliberately a DIFFERENT message from the one above: telling someone to correct a file that is
            // perfectly valid names a cause they cannot act on.
            return Refuse($"flaui-mcp: refusing to start — could not read the redaction rule file " +
                          $"'{path}': {ex.Message}\n" +
                          "Check the path and that no other process holds the file open, or remove " +
                          "--redaction-rules to start without rules.");
        }

        int Refuse(string message)
        {
            stderr.WriteLine(message);
            durableLog(message);
            return RefusedExitCode;
        }
    }
}
