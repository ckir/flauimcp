// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace FlaUI.Mcp.Tests.Server;

/// <summary>Reads Program.cs itself, because no headless test can start the server and look inside. Covers only
/// the lines that hand a tested part to the server: each of these, lost, would switch a protection off while
/// every other test passes.</summary>
public class ProgramWiringTests
{
    [Fact]
    public void Program_uses_the_tested_guard_rules_and_log_mask()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlaUI.Mcp.slnx"))) dir = dir.Parent;
        Assert.True(dir is not null, "could not find FlaUI.Mcp.slnx above the test assembly");
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(
            Path.Combine(dir!.FullName, "src", "FlaUI.Mcp.Server", "Program.cs"))).GetRoot();

        var calls = root.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(c => c.NormalizeWhitespace().ToString()).ToList();
        Assert.Single(calls, "builder.Services.AddInputStack()");
        Assert.Single(calls, "builder.Services.AddSingleton(classifier)");
        Assert.Single(calls, "builder.Services.AddSingleton(startupOptions)");

        // The rules that are enforced are the ones loaded from the file the operator named, and a refused file stops the server.
        var load = Assert.Single(root.DescendantNodes().OfType<InvocationExpressionSyntax>(), c => c.Expression.ToString().EndsWith("RedactionStartup.TryLoad"));
        Assert.Equal(["startupOptions.RedactionRules", "Console.Error", "ServerStateFile.TryLogStartupError", "out var classifier", "out var rulesSha"],
            load.ArgumentList.Arguments.Select(a => a.NormalizeWhitespace().ToString()));
        Assert.Equal("return refused;", load.Ancestors().OfType<IfStatementSyntax>().First().Statement.ToString());
        Assert.DoesNotContain(root.DescendantNodes().OfType<AssignmentExpressionSyntax>(), a => a.Left.ToString() == "classifier");

        // Program.cs may ask for these services and nothing else: a second registration, however it is written, would
        // replace the tested one.
        string[] stack = ["InputGuard", "ActionBudget", "InputAudit", "ProcessIdentity", "ILeaseProvider", "IPlatformEnvironment", "ISyntheticInput"];
        Assert.DoesNotContain(root.DescendantNodes().OfType<IdentifierNameSyntax>(), n => stack.Contains(n.Identifier.Text)
            && n.Parent?.Parent is not GenericNameSyntax { Identifier.Text: "GetRequiredService" });

        var mask = Assert.Single(root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>(), n => n.Type.ToString() == "LogMasker");
        Assert.Equal("p => CallSensitivity.IsSensitiveProcess(p, classifier)", mask.ArgumentList!.Arguments[1].NormalizeWhitespace().ToString());
    }
}
