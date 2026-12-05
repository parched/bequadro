using System.ComponentModel;

namespace Bequadro.Internal;

/// <summary>
/// Checks the values of enums declared with <c>bequadro_exhaustive</c>, which must be defined when parsed (SER-009) and
/// when written (SER-004). Used by generated code; not intended for direct use.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class EnumValueChecks
{
    /// <summary>
    /// Returns a value read from a buffer, or throws <see cref="InvalidDataException"/> if the enum doesn't define it.
    /// </summary>
    public static T Read<T>(T value, string owner, string field)
        where T : struct, Enum => Enum.IsDefined(value) ? value : throw Undefined(value, owner, field, -1);

    /// <summary>
    /// Returns a vector read from a buffer, or throws <see cref="InvalidDataException"/> if the enum doesn't define one
    /// of its elements.
    /// </summary>
    public static T[] ReadVector<T>(T[] values, string owner, string field)
        where T : struct, Enum
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (!Enum.IsDefined(values[i]))
            {
                throw Undefined(values[i], owner, field, i);
            }
        }

        return values;
    }

    /// <summary>
    /// Returns a value to write, or throws <see cref="InvalidOperationException"/> if the enum doesn't define it.
    /// </summary>
    public static T Write<T>(T value, string owner, string field)
        where T : struct, Enum => Enum.IsDefined(value) ? value : throw Unwritable(value, owner, field, -1);

    /// <summary>
    /// Returns a vector to write, or throws <see cref="InvalidOperationException"/> if the enum doesn't define one of its
    /// elements.
    /// </summary>
    public static IReadOnlyList<T> WriteVector<T>(IReadOnlyList<T> values, string owner, string field)
        where T : struct, Enum
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (!Enum.IsDefined(values[i]))
            {
                throw Unwritable(values[i], owner, field, i);
            }
        }

        return values;
    }

    private static InvalidDataException Undefined<T>(T value, string owner, string field, int index)
        where T : struct, Enum =>
        new(
            $"The buffer contains the value {value} for {Where(owner, field, index)}, which its enum, declared with bequadro_exhaustive, doesn't define."
        );

    private static InvalidOperationException Unwritable<T>(T value, string owner, string field, int index)
        where T : struct, Enum =>
        new(
            $"Cannot serialize the value {value} for {Where(owner, field, index)}, which its enum, declared with bequadro_exhaustive, doesn't define."
        );

    private static string Where(string owner, string field, int index) =>
        index < 0 ? $"field '{field}' of '{owner}'" : $"field '{field}[{index}]' of '{owner}'";
}
