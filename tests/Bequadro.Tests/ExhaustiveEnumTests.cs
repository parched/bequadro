using System.Buffers.Binary;
using Bequadro.Tests.Exhaustive;
using Bequadro.Tests.Interop;

namespace Bequadro.Tests;

/// <summary>
/// SCH-007, SER-004 and SER-009: values of an enum declared with bequadro_exhaustive must be defined by it, when parsed
/// and when written, wherever the enum appears: a field, an optional field, a vector, and a struct, in a field or in a
/// vector.
/// </summary>
public class ExhaustiveEnumTests
{
    private static class GaugeSlot
    {
        public const int Level = 0;
        public const int OptionalLevel = 2;
        public const int Levels = 3;
        public const int Reading = 4;
        public const int Readings = 5;
        public const int Mask = 6;
        public const int Masks = 7;
    }

    /// <summary>
    /// A value <c>Level</c> doesn't define.
    /// </summary>
    private const short UndefinedLevel = 2;

    /// <summary>
    /// The size of <c>Reading</c>: a short, two bytes of padding and a float.
    /// </summary>
    private const int ReadingSize = 8;

    /// <summary>
    /// A Gauge with every field present, and every value one the enums define, so none is the default.
    /// </summary>
    internal static Gauge Full() =>
        new()
        {
            Level = Level.Low,
            High = Level.Off,
            OptionalLevel = Level.High,
            Levels = [Level.Low, Level.Off, Level.High],
            Reading = new Reading { Level = Level.High, Value = 1.5f },
            Readings = [new Reading { Level = Level.Low, Value = 2 }, new Reading { Level = Level.High, Value = 3 }],
            Mask = Mask.Full,
            Masks = [Mask.Clear, Mask.Full],
        };

    [Fact]
    public void RoundTrip_DefinedValues_AreKept()
    {
        var parsed = Gauge.Serializer.Parse(Gauge.Serializer.WriteToArray(Full()));

        parsed.Level.Should().Be(Level.Low);
        parsed.High.Should().Be(Level.Off);
        parsed.OptionalLevel.Should().Be(Level.High);
        parsed.Levels.Should().Equal(Level.Low, Level.Off, Level.High);
        parsed.Reading.Should().Be(new Reading { Level = Level.High, Value = 1.5f });
        parsed.Readings.Should().Equal(Full().Readings);
        parsed.Mask.Should().Be(Mask.Full);
        parsed.Masks.Should().Equal(Mask.Clear, Mask.Full);
    }

    [Fact]
    public void RoundTrip_AbsentFields_ReadAsDefaults()
    {
        var parsed = Gauge.Serializer.Parse(Gauge.Serializer.WriteToArray(new Gauge()));

        parsed.Level.Should().Be(Level.Off);
        parsed.High.Should().Be(Level.High);
        parsed.OptionalLevel.Should().BeNull();
    }

    public static TheoryData<string, string> UndefinedPlaces =>
        new()
        {
            { "level", "field 'level' of 'Bequadro.Tests.Exhaustive.Gauge'" },
            { "optional_level", "field 'optional_level' of 'Bequadro.Tests.Exhaustive.Gauge'" },
            { "levels", "field 'levels[1]' of 'Bequadro.Tests.Exhaustive.Gauge'" },
            { "reading", "field 'level' of 'Bequadro.Tests.Exhaustive.Reading'" },
            { "readings", "field 'level' of 'Bequadro.Tests.Exhaustive.Reading'" },
            { "mask", "field 'mask' of 'Bequadro.Tests.Exhaustive.Gauge'" },
            { "masks", "field 'masks[1]' of 'Bequadro.Tests.Exhaustive.Gauge'" },
        };

    [Theory]
    [MemberData(nameof(UndefinedPlaces))]
    public void Parse_UndefinedValue_ThrowsInvalidData(string place, string where)
    {
        var bytes = UndefinedBuffer(place);

        var parse = () => Gauge.Serializer.Parse(bytes);

        var value = place.StartsWith("mask", StringComparison.Ordinal) ? "5" : "2";
        parse
            .Should()
            .Throw<InvalidDataException>()
            .WithMessage(
                $"The buffer contains the value {value} for {where}, which its enum, declared with bequadro_exhaustive, doesn't define."
            );
    }

    [Theory]
    [MemberData(nameof(UndefinedPlaces))]
    public void Write_UndefinedValue_ThrowsInvalidOperation(string place, string where)
    {
        var gauge = Full();
        var level = (Level)UndefinedLevel;
        var mask = (Mask)5;
        switch (place)
        {
            case "level":
                gauge.Level = level;
                break;
            case "optional_level":
                gauge.OptionalLevel = level;
                break;
            case "levels":
                gauge.Levels = [Level.Low, level];
                break;
            case "reading":
                gauge.Reading = new Reading { Level = level };
                break;
            case "readings":
                gauge.Readings = [default, new Reading { Level = level }];
                break;
            case "mask":
                gauge.Mask = mask;
                break;
            case "masks":
                gauge.Masks = [Mask.Clear, mask];
                break;
        }

        var write = () => Gauge.Serializer.WriteToArray(gauge);

        var value = place.StartsWith("mask", StringComparison.Ordinal) ? "5" : "2";
        write
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage(
                $"Cannot serialize the value {value} for {where}, which its enum, declared with bequadro_exhaustive, doesn't define."
            );
    }

    /// <summary>
    /// Writes <see cref="Full"/>, then replaces the value in one place with one its enum doesn't define: 2 for a
    /// <c>Level</c>, 5 for a <c>Mask</c>. Vectors get it at index 1.
    /// </summary>
    internal static byte[] UndefinedBuffer(string place)
    {
        var bytes = Gauge.Serializer.WriteToArray(Full());
        var table = GoogleTable.Root(bytes);
        var position = place switch
        {
            "level" => table.FieldPosition(GaugeSlot.Level),
            "optional_level" => table.FieldPosition(GaugeSlot.OptionalLevel),
            "levels" => table.VectorStart(GaugeSlot.Levels) + sizeof(short),
            "reading" => table.FieldPosition(GaugeSlot.Reading),
            "readings" => table.VectorStart(GaugeSlot.Readings) + ReadingSize,
            "mask" => table.FieldPosition(GaugeSlot.Mask),
            "masks" => table.VectorStart(GaugeSlot.Masks) + sizeof(ulong),
            _ => throw new ArgumentOutOfRangeException(nameof(place)),
        };

        if (place.StartsWith("mask", StringComparison.Ordinal))
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(position), 5);
        }
        else
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(position), UndefinedLevel);
        }

        return bytes;
    }
}
