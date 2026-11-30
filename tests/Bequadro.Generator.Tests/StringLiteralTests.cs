using Bequadro.Schema.Common;

namespace Bequadro.Generator.Tests;

/// <summary>
/// SCH-010: generated code escapes the characters of a string default that would break, hide in or reorder a line of
/// it, and keeps every other character as it is.
/// </summary>
public class StringLiteralTests
{
    [Theory]
    [InlineData('\u0000')]
    [InlineData('\u001f')]
    [InlineData('\u007f')]
    [InlineData('\u009f')]
    [InlineData('\u00ad')]
    [InlineData('\u061c')]
    [InlineData('\u180e')]
    [InlineData('\u200b')]
    [InlineData('\u200c')]
    [InlineData('\u200d')]
    [InlineData('\u200e')]
    [InlineData('\u200f')]
    [InlineData('\u2028')]
    [InlineData('\u202e')]
    [InlineData('\u2060')]
    [InlineData('\u2064')]
    [InlineData('\u2066')]
    [InlineData('\u2069')]
    [InlineData('\u206f')]
    [InlineData('\ufeff')]
    [InlineData('\ufff9')]
    [InlineData('\ufffb')]
    public void Quote_InvisibleOrReorderingCharacter_IsEscaped(char c)
    {
        StringLiteral.Quote($"a{c}b").Should().Be($"\"a\\u{(int)c:x4}b\"");
    }

    [Theory]
    [InlineData('\u00a0')]
    [InlineData('\u00e9')]
    [InlineData('\u200a')]
    [InlineData('\u2010')]
    [InlineData('\u2027')]
    [InlineData('\u202f')]
    [InlineData('\u205f')]
    [InlineData('\u2070')]
    [InlineData('\ufe0f')]
    [InlineData('\ufefe')]
    [InlineData('\ufff8')]
    [InlineData('\ufffc')]
    public void Quote_OtherCharacter_IsKept(char c)
    {
        StringLiteral.Quote($"a{c}b").Should().Be($"\"a{c}b\"");
    }
}
