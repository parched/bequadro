using Bequadro.Schema.Semantics;

namespace Bequadro.Generator.Emit;

/// <summary>
/// Wraps the reads and writes of values of enums declared with <c>bequadro_exhaustive</c> in the runtime's checks that
/// the enum defines them (SER-004, SER-009). Other types are left as they are.
/// </summary>
internal static class EnumChecks
{
    private const string Helper = "global::Bequadro.Internal.EnumValueChecks";

    /// <summary>
    /// The expression that reads a field or struct member of the given type, checked.
    /// </summary>
    public static string Read(TypeModel type, string read, string owner, string field) =>
        Wrap(type, read, owner, field, "Read");

    /// <summary>
    /// The value to write for a field or struct member of the given type, checked.
    /// </summary>
    public static string Write(TypeModel type, string value, string owner, string field) =>
        Wrap(type, value, owner, field, "Write");

    private static string Wrap(TypeModel type, string expression, string owner, string field, string method) =>
        type switch
        {
            { Kind: TypeKind.Enum, EnumIsExhaustive: true } =>
                $"{Helper}.{method}({expression}, {TypeNames.Literal(owner)}, {TypeNames.Literal(field)})",
            { Kind: TypeKind.Vector, Element: { Kind: TypeKind.Enum, EnumIsExhaustive: true } } =>
                $"{Helper}.{method}Vector({expression}, {TypeNames.Literal(owner)}, {TypeNames.Literal(field)})",
            _ => expression,
        };
}
