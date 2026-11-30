using Bequadro.Tests.Defaults;

namespace Bequadro.Tests;

/// <summary>
/// SCH-010, API-005 and SER-004: a vector that defaults to empty (<c>= []</c>) is never null. An absent one reads as
/// empty, an empty one isn't written, and a null one can't be written.
/// </summary>
public class EmptyVectorDefaultTests
{
    private static readonly byte[] AllAbsent = Plain.Serializer.WriteToArray(new Plain());

    internal static Defaulted Full() =>
        new()
        {
            Ints = [1, -2],
            Bytes = [0, 255],
            Names = ["a", ""],
            Leaves = [new Leaf { N = 3 }],
            Pairs = [new Pair { A = 4, B = 5 }],
            Choices = [new Choice(new Leaf { N = 6 }), new Choice(new Pair { A = 7 }), default],
            Title = "t",
            Blank = " ",
            Escaped = "",
        };

    internal static Plain AllEmpty() =>
        new()
        {
            Ints = [],
            Bytes = [],
            Names = [],
            Leaves = [],
            Pairs = [],
            Choices = [],
        };

    [Fact]
    public void Generate_FieldsWithDefaults_AreNotNullable()
    {
        var properties = typeof(Defaulted).GetProperties(
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
        );
        var nullability = new System.Reflection.NullabilityInfoContext();

        properties.Should().HaveCount(9);
        properties
            .Should()
            .AllSatisfy(p => nullability.Create(p).ReadState.Should().Be(System.Reflection.NullabilityState.NotNull));
    }

    [Fact]
    public void Construct_EmptyVectorDefaults_AreEmpty()
    {
        var value = new Defaulted();

        AssertAllEmpty(value);
    }

    [Fact]
    public void Parse_AbsentFields_ReadAsEmpty()
    {
        AssertAllEmpty(Defaulted.Serializer.Parse(AllAbsent));
    }

    [Fact]
    public void Parse_GoogleBufferWithoutTheFields_ReadsThemAsEmpty()
    {
        var builder = new Google.FlatBuffers.FlatBufferBuilder(64);
        builder.StartTable(0);
        builder.Finish(builder.EndTable());

        AssertAllEmpty(Defaulted.Serializer.Parse(builder.SizedByteArray()));
    }

    [Fact]
    public void Parse_EmptyFields_ReadAsEmpty()
    {
        AssertAllEmpty(Defaulted.Serializer.Parse(Plain.Serializer.WriteToArray(AllEmpty())));
    }

    [Fact]
    public void Write_EmptyFields_AreNotWritten()
    {
        var bytes = Defaulted.Serializer.WriteToArray(new Defaulted());

        bytes.Should().Equal(AllAbsent);
        Defaulted
            .Serializer.WriteToArray(Defaulted.Serializer.Parse(Plain.Serializer.WriteToArray(AllEmpty())))
            .Should()
            .Equal(AllAbsent);
    }

    [Fact]
    public void Write_NonEmptyFields_RoundTrip()
    {
        var parsed = Defaulted.Serializer.Parse(Defaulted.Serializer.WriteToArray(Full()));

        parsed.Ints.Should().Equal(1, -2);
        parsed.Bytes.Should().Equal((byte)0, (byte)255);
        parsed.Names.Should().Equal("a", "");
        parsed.Leaves.Select(l => l.N).Should().Equal(3);
        parsed.Pairs.Should().Equal(new Pair { A = 4, B = 5 });
        parsed
            .Choices.Select(c => c.Kind)
            .Should()
            .Equal(Choice.ItemKind.Leaf, Choice.ItemKind.Pair, Choice.ItemKind.NONE);
    }

    [Fact]
    public void Write_NonEmptyFields_ReadByTableWithoutDefaults()
    {
        var parsed = Plain.Serializer.Parse(Defaulted.Serializer.WriteToArray(Full()));

        parsed.Ints.Should().Equal(1, -2);
        parsed.Choices.Should().HaveCount(3);
    }

    [Theory]
    [InlineData(nameof(Defaulted.Ints), "ints")]
    [InlineData(nameof(Defaulted.Bytes), "bytes")]
    [InlineData(nameof(Defaulted.Names), "names")]
    [InlineData(nameof(Defaulted.Leaves), "leaves")]
    [InlineData(nameof(Defaulted.Pairs), "pairs")]
    [InlineData(nameof(Defaulted.Choices), "choices")]
    public void Write_NullField_ThrowsNamingTableAndField(string property, string field)
    {
        var value = new Defaulted();
        typeof(Defaulted).GetProperty(property)!.SetValue(value, null);

        var write = () => Defaulted.Serializer.WriteToArray(value);

        write
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage($"Field '{field}' of table 'Bequadro.Tests.Defaults.Defaulted' is null.");
    }

    private static void AssertAllEmpty(Defaulted value)
    {
        value.Ints.Should().BeEmpty();
        value.Bytes.Should().BeEmpty();
        value.Names.Should().BeEmpty();
        value.Leaves.Should().BeEmpty();
        value.Pairs.Should().BeEmpty();
        value.Choices.Should().BeEmpty();
    }
}
