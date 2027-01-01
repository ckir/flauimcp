// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using FlaUI.Mcp.Core.Errors;
using FlaUI.Mcp.Core.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

public class KeyChordParserTests
{
    [Fact]
    public void Parses_a_single_letter()
    {
        var c = KeyChordParser.Parse("a");
        Assert.Empty(c.ModifierVks);
        Assert.Equal((ushort)0x41, c.KeyVk); // VK_A
    }

    [Fact]
    public void Parses_modifiers_then_key_case_insensitively()
    {
        var c = KeyChordParser.Parse("Ctrl+Shift+S");
        Assert.Equal(new ushort[] { 0x11, 0x10 }, c.ModifierVks); // VK_CONTROL, VK_SHIFT
        Assert.Equal((ushort)0x53, c.KeyVk); // VK_S
    }

    [Theory]
    [InlineData("Enter", (ushort)0x0D)]
    [InlineData("Tab", (ushort)0x09)]
    [InlineData("Esc", (ushort)0x1B)]
    [InlineData("F5", (ushort)0x74)]
    [InlineData("Backspace", (ushort)0x08)]
    [InlineData("Delete", (ushort)0x2E)]
    [InlineData("Home", (ushort)0x24)]
    [InlineData("End", (ushort)0x23)]
    [InlineData("PageUp", (ushort)0x21)]
    [InlineData("PageDown", (ushort)0x22)]
    [InlineData("Up", (ushort)0x26)]
    [InlineData("Down", (ushort)0x28)]
    [InlineData("Left", (ushort)0x25)]
    [InlineData("Right", (ushort)0x27)]
    [InlineData("Space", (ushort)0x20)]
    [InlineData("0", (ushort)0x30)]
    [InlineData("Ctrl+1", (ushort)0x31)]
    [InlineData("9", (ushort)0x39)]
    [InlineData("z", (ushort)0x5A)]
    public void Parses_named_keys(string token, ushort expectedVk)
        => Assert.Equal(expectedVk, KeyChordParser.Parse(token).KeyVk);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]                // as raw codes these would press Delete, PageUp and others
    [InlineData("!")]
    [InlineData("Ctrl+/")]
    [InlineData(":")]
    [InlineData("@")]
    [InlineData("[")]
    [InlineData("\u00e9")]
    [InlineData("Ctrl")]              // modifier with no key
    [InlineData("Ctrl+Alt")]         // two modifiers, no key
    [InlineData("Nope")]             // unknown key token
    [InlineData("Ctrl+Ctrl+A")]      // duplicate modifier as key slot
    [InlineData("A+B")]              // two keys
    [InlineData("Ctrl++S")]          // an empty part in the middle, start or end
    [InlineData("+S")]
    [InlineData("S+")]
    [InlineData("Ctrl++")]
    [InlineData("+")]
    [InlineData("F 5")]              // function keys are F1 to F24, written exactly
    [InlineData("F05")]
    [InlineData("F+5")]
    [InlineData("F0")]
    [InlineData("F25")]
    public void Rejects_bad_grammar_with_InvalidArguments(string? chord)
    {
        var ex = Assert.Throws<ToolException>(() => KeyChordParser.Parse(chord));
        Assert.Equal(ToolErrorCode.InvalidArguments, ex.Code);
    }

    [Theory]
    [InlineData("F1", (ushort)0x70)]
    [InlineData("f10", (ushort)0x79)]
    [InlineData("F24", (ushort)0x87)]
    [InlineData(" Ctrl + F2 ", (ushort)0x71)]
    public void Parses_function_keys(string chord, ushort expectedVk)
        => Assert.Equal(expectedVk, KeyChordParser.Parse(chord).KeyVk);

    [Fact]
    public void MapModifiers_maps_every_modifier_case_insensitively()
        => Assert.Equal(new ushort[] { 0x11, 0x12, 0x10, 0x5B }, KeyChordParser.MapModifiers(new[] { "ctrl", "ALT", "Shift", "Win" }));

    [Fact]
    public void MapModifiers_accepts_none()
    {
        Assert.Empty(KeyChordParser.MapModifiers(null));
        Assert.Empty(KeyChordParser.MapModifiers(System.Array.Empty<string>()));
    }

    public static TheoryData<string?[]> BadModifierLists => new()
    {
        new[] { "Ctrl", null }, new[] { "" }, new[] { "Meta" }, new[] { "Ctrl", "ctrl" },
    };

    [Theory]
    [MemberData(nameof(BadModifierLists))]
    public void MapModifiers_rejects_unknown_missing_or_repeated_ones(string?[] tokens)
        => Assert.Equal(ToolErrorCode.InvalidArguments,
            Assert.Throws<ToolException>(() => KeyChordParser.MapModifiers(tokens!)).Code);
}
