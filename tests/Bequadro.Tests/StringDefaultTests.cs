using Bequadro.Tests.Defaults;

namespace Bequadro.Tests;

/// <summary>
/// SCH-010, API-005 and SER-004: a string with a default is never null. An absent one reads as the default, one equal
/// to the default isn't written, and a null one can't be written. Defaults keep every character, whatever generated code
/// has to escape.
/// </summary>
public class StringDefaultTests
{
    internal const string Escaped =
        "q\"\\/\n\r\t\b\f\0\u001f\u007f\u0085\u2028\u2029\u202e\u2066\u00ad\u180e\u200b\u200d\u2060\u206f\ufeff\ufffbé😀😀";

    private static readonly byte[] AllAbsent = Plain.Serializer.WriteToArray(new Plain());

    /// <summary>A buffer with every string field present and equal to its default.</summary>
    internal static Plain EqualToDefaults() =>
        new()
        {
            Title = "untitled",
            Blank = "",
            Escaped = Escaped,
        };

    [Fact]
    public void Construct_StringDefaults_AreTheDefaults()
    {
        var value = new Defaulted();

        (value.Title, value.Blank, value.Escaped).Should().Be(("untitled", "", Escaped));
    }

    [Fact]
    public void Parse_AbsentStrings_ReadAsTheDefaults()
    {
        var parsed = Defaulted.Serializer.Parse(AllAbsent);

        (parsed.Title, parsed.Blank, parsed.Escaped).Should().Be(("untitled", "", Escaped));
    }

    [Fact]
    public void Write_StringsEqualToTheDefaults_AreNotWritten()
    {
        var parsed = Defaulted.Serializer.Parse(Plain.Serializer.WriteToArray(EqualToDefaults()));

        (parsed.Title, parsed.Blank, parsed.Escaped).Should().Be(("untitled", "", Escaped));
        Defaulted.Serializer.WriteToArray(parsed).Should().Equal(AllAbsent);
        Defaulted
            .Serializer.WriteToArray(new Defaulted { Title = new string("untitled".ToCharArray()) })
            .Should()
            .Equal(AllAbsent, "strings are compared by value");
    }

    [Fact]
    public void Write_OtherStrings_AreWritten()
    {
        var bytes = Defaulted.Serializer.WriteToArray(
            new Defaulted
            {
                Title = "Untitled",
                Blank = " ",
                Escaped = "",
            }
        );

        var plain = Plain.Serializer.Parse(bytes);
        (plain.Title, plain.Blank, plain.Escaped).Should().Be(("Untitled", " ", ""));
    }

    [Theory]
    [InlineData(nameof(Defaulted.Title), "title")]
    [InlineData(nameof(Defaulted.Blank), "blank")]
    public void Write_NullString_ThrowsNamingTableAndField(string property, string field)
    {
        var value = new Defaulted();
        typeof(Defaulted).GetProperty(property)!.SetValue(value, null);

        var write = () => Defaulted.Serializer.WriteToArray(value);

        write
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage($"Field '{field}' of table 'Bequadro.Tests.Defaults.Defaulted' is null.");
    }
}
