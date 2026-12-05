using System.Text;
using Bequadro.Schema.Naming;
using Bequadro.Schema.Semantics;

namespace Bequadro.Cli.Rust;

/// <summary>
/// The names Rust can't use as written (RS-003). Keywords aren't among them: generated code writes them as raw
/// identifiers (<see cref="Identifier"/>). Every rule is satisfied by appending underscores, so renaming always ends.
/// </summary>
internal sealed class RustNamingRules : NamingRules
{
    public static RustNamingRules Instance { get; } = new();

    /// <summary>
    /// The strict and reserved keywords of edition 2024, which generated code writes as raw identifiers.
    /// </summary>
    public static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "as",
        "async",
        "await",
        "break",
        "const",
        "continue",
        "dyn",
        "else",
        "enum",
        "extern",
        "false",
        "fn",
        "for",
        "if",
        "impl",
        "in",
        "let",
        "loop",
        "match",
        "mod",
        "move",
        "mut",
        "pub",
        "ref",
        "return",
        "static",
        "struct",
        "trait",
        "true",
        "type",
        "unsafe",
        "use",
        "where",
        "while",
        "abstract",
        "become",
        "box",
        "do",
        "final",
        "gen",
        "macro",
        "override",
        "priv",
        "try",
        "typeof",
        "unsized",
        "virtual",
        "yield",
    };

    /// <summary>
    /// Names that can't be identifiers, even raw ones.
    /// </summary>
    private static readonly HashSet<string> NotIdentifiers = new(StringComparer.Ordinal)
    {
        "self",
        "Self",
        "super",
        "crate",
        "_",
    };

    /// <summary>
    /// The names the API in generated modules writes unqualified (RS-002), which a declaration or namespace would hide.
    /// </summary>
    private static readonly HashSet<string> ApiNames = new(StringComparer.Ordinal)
    {
        "Option",
        "Result",
        "Vec",
        "Rc",
        "bool",
        "char",
        "str",
        "i8",
        "i16",
        "i32",
        "i64",
        "i128",
        "isize",
        "u8",
        "u16",
        "u32",
        "u64",
        "u128",
        "usize",
        "f16",
        "f32",
        "f64",
        "f128",
    };

    /// <summary>
    /// The variant of enums and unions for values the schema doesn't define (RS-006, RS-007).
    /// </summary>
    public const string Unknown = "Unknown";

    /// <summary>
    /// The runtime's module and the fingerprint's module (RS-002), and the tool of the <c>#[rustfmt::skip]</c>
    /// attributes in the output's <c>mod.rs</c>, which a module or a re-exported declaration of that name would shadow.
    /// </summary>
    public override IEnumerable<string> FixedRootNames => ["bequadro", "bequadro_schema", "rustfmt"];

    public override bool NamespacesAreFiles => true;

    public override string NamespaceCandidate(string segment) => ToSnakeCase(segment);

    public override bool IsUsableNamespaceSegment(TargetNamespace parent, string segment) => IsUsableTypeName(segment);

    public override bool IsUsableDeclarationName(DeclarationModel declaration, TargetNamespace ns, string name) =>
        IsUsableTypeName(name);

    public override string FieldCandidate(string schemaName) => ToSnakeCase(schemaName);

    public override IEnumerable<string> FixedMemberNames(DeclarationModel declaration) =>
        declaration is UnionModel ? [Unknown] : [];

    public override bool IsUsableFieldName(DeclarationModel declaration, string name) => !NotIdentifiers.Contains(name);

    /// <summary>
    /// <c>Unknown</c> is renamed whether or not the enum has that variant, so <c>bequadro_exhaustive</c> never renames a
    /// value. Variants can't start with <c>_bq</c>, because a binding can't have the name of a variant of its type, and
    /// generated code binds values of enums and unions as <c>_bq_v</c> and the like.
    /// </summary>
    public override bool IsUsableEnumMember(EnumModel declaration, string name) =>
        !NotIdentifiers.Contains(name) && name != Unknown && !IsInternal(name);

    public override bool IsUsableUnionLabel(UnionModel declaration, string label) =>
        !NotIdentifiers.Contains(label) && !IsInternal(label);

    private static bool IsUsableTypeName(string name) =>
        !NotIdentifiers.Contains(name) && !ApiNames.Contains(name) && !IsInternal(name);

    /// <summary>
    /// Generated code names its internals with the <c>_bq</c> prefix, in any case, and never ends them with <c>_</c>.
    /// </summary>
    private static bool IsInternal(string name) =>
        name.StartsWith("_bq", StringComparison.OrdinalIgnoreCase) && !name.EndsWith('_');

    /// <summary>
    /// A name as generated code writes it: a keyword as a raw identifier.
    /// </summary>
    public static string Identifier(string name) => Keywords.Contains(name) ? "r#" + name : name;

    /// <summary>
    /// Inserts <c>_</c> before each ASCII uppercase letter that follows an ASCII lowercase letter or digit, or that follows
    /// an uppercase letter and is followed by a lowercase letter, then lower-cases every ASCII uppercase letter (RS-003).
    /// </summary>
    public static string ToSnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsAsciiLetterUpper(c) && i > 0)
            {
                var previous = name[i - 1];
                var next = i + 1 < name.Length ? name[i + 1] : '\0';
                if (
                    char.IsAsciiLetterLower(previous)
                    || char.IsAsciiDigit(previous)
                    || (char.IsAsciiLetterUpper(previous) && char.IsAsciiLetterLower(next))
                )
                {
                    builder.Append('_');
                }
            }

            builder.Append(char.IsAsciiLetterUpper(c) ? char.ToLowerInvariant(c) : c);
        }

        return builder.ToString();
    }
}
