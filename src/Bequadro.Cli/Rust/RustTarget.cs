using Bequadro.Schema.Common;
using Bequadro.Schema.Naming;
using Bequadro.Schema.Semantics;

namespace Bequadro.Cli.Rust;

/// <summary>
/// Generates Rust (RS-002): the output directory's <c>mod.rs</c> declares the runtime, the fingerprint, the top-level
/// namespaces and the root namespace's declarations, each an inline module that <c>include!</c>s its file, with the
/// attributes a file included that way can't have. Each namespace is a directory with a <c>mod.rs</c>, which declares
/// the namespaces inside it the same way. No file has inner attributes, so the output can be included with
/// <c>include!</c> from <c>OUT_DIR</c> as well as with <c>mod</c>.
/// </summary>
internal static class RustTarget
{
    public const string RuntimeFile = "bequadro.rs";

    /// <summary>
    /// The module that holds the schema set's fingerprint (SER-015).
    /// </summary>
    public const string FingerprintModuleName = "bequadro_schema";

    /// <summary>
    /// The file of the root namespace's declarations, which the output module re-exports from a private module.
    /// </summary>
    public const string RootFile = "bequadro_root.rs";

    /// <summary>
    /// The private module of the root namespace's declarations. Renaming keeps names starting with <c>_bq</c> free.
    /// </summary>
    public const string RootModuleName = "_bq_root";

    public const string Header = "// " + OutputDirectory.GeneratedComment + "\n";

    /// <summary>
    /// The lints that the runtime's and the fingerprint's modules allow: their unused items, and their names, which can
    /// be those of the module the crate declares the output as.
    /// </summary>
    private const string ModuleLints = "dead_code, clippy::module_inception";

    /// <summary>
    /// The lints that a schema's names, documentation comments and types can trigger in a namespace's module, or that a
    /// crate using only some of its declarations triggers (RS-001). Any other warning is a bug in the generator.
    /// </summary>
    public const string AllowedLints =
        "dead_code, missing_docs, non_camel_case_types, non_snake_case, "
        + "rustdoc::all, clippy::approx_constant, clippy::doc_lazy_continuation, clippy::doc_suspicious_footnotes, "
        + "clippy::enum_variant_names, clippy::large_enum_variant, "
        + "clippy::module_inception, clippy::tabs_in_doc_comments, clippy::type_complexity, "
        + "clippy::upper_case_acronyms";

    /// <summary>
    /// The runtime module's documentation.
    /// </summary>
    private static readonly string[] RuntimeDocs =
    [
        "The Bequadro runtime for Rust. The CLI writes it next to the code it generates.",
        "",
        "Its public API is [`WriteOptions`], [`ParseOptions`], [`FlatBufferWriteError`] and [`FlatBufferDataError`].",
        "Everything else is for generated code only, and isn't visible outside the module the CLI generated.",
    ];

    public static IReadOnlyList<GeneratedFile> Generate(
        EquatableArray<DeclarationModel> models,
        string? fingerprint,
        GenerateOptions options
    )
    {
        var renamed = ModelRenamer.Rename(models, RustNamingRules.Instance);
        var declarations = renamed.Items.ToDictionary(m => m.FullName, StringComparer.Ordinal);
        var files = new List<GeneratedFile> { new(RuntimeFile, Runtime.Read(RuntimeFile)) };
        if (fingerprint is not null)
        {
            files.Add(new GeneratedFile(FingerprintModuleName + ".rs", FingerprintModule(fingerprint)));
        }

        // Every namespace on the way to one with declarations is a module too, in order of first appearance, documented
        // with its schema name. Renaming keeps the models in order and the segments of each namespace.
        var namespaces = new List<string> { "" };
        var children = new Dictionary<string, List<string>>(StringComparer.Ordinal) { [""] = [] };
        var schemaNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (model, original) in renamed.Items.Zip(models.Items))
        {
            // Once per namespace: every declaration in one has the same prefixes
            if (children.ContainsKey(model.Namespace))
            {
                continue;
            }

            foreach (var (ns, schemaName) in Prefixes(model.Namespace).Zip(Prefixes(original.Namespace)))
            {
                if (children.TryAdd(ns, []))
                {
                    namespaces.Add(ns);
                    children[Parent(ns)].Add(ns);
                    schemaNames[ns] = schemaName;
                }
            }
        }

        var byNamespace = renamed
            .Items.GroupBy(m => m.Namespace, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var rootDeclarations = byNamespace.GetValueOrDefault("") ?? [];
        files.Add(
            new GeneratedFile("mod.rs", RootModule(children[""], schemaNames, fingerprint, rootDeclarations.Count > 0))
        );
        foreach (var ns in namespaces)
        {
            // The root namespace's modules are declared in the output's mod.rs
            List<ModuleDeclaration> modules =
                ns.Length == 0 ? [] : children[ns].Select(child => NamespaceModule(child, schemaNames[child])).ToList();
            var emitter = new RustModuleEmitter(ns, declarations);
            var content = emitter.Emit(byNamespace.GetValueOrDefault(ns) ?? [], modules);
            if (ns.Length > 0)
            {
                files.Add(new GeneratedFile(ModulePath(ns), content));
            }
            else if (rootDeclarations.Count > 0)
            {
                files.Add(new GeneratedFile(RootFile, content));
            }
        }

        return files;
    }

    /// <summary>
    /// The module of a namespace: <c>a/b/c/mod.rs</c> for <c>a.b.c</c>. The root namespace's declarations are in
    /// <see cref="RootFile"/>.
    /// </summary>
    public static string ModulePath(string ns) => ns.Length == 0 ? RootFile : ns.Replace('.', '/') + "/mod.rs";

    /// <summary>
    /// An inline module that includes a file, with the attributes the file can't have itself. A file included with
    /// <c>include!</c> can't have inner attributes, and attributes on an <c>include!</c> are ignored.
    /// </summary>
    /// <param name="Name">The module's name, as written in Rust.</param>
    /// <param name="Docs">The module's documentation, as Markdown lines.</param>
    /// <param name="Lints">The lints it allows.</param>
    /// <param name="Path">The included file, relative to the file that declares the module.</param>
    /// <param name="IsPublic">Whether the module is <c>pub</c>.</param>
    internal sealed record ModuleDeclaration(
        string Name,
        IReadOnlyList<string> Docs,
        string Lints,
        string Path,
        bool IsPublic = true
    )
    {
        /// <param name="w">The file to write it to.</param>
        /// <param name="skipFormatting">
        /// Whether to mark it <c>#[rustfmt::skip]</c>, which only the output's <c>mod.rs</c> needs: rustfmt formats a
        /// file that a <c>mod</c> item loads, but not one that <c>include!</c> includes.
        /// </param>
        public void Write(SourceWriter w, bool skipFormatting)
        {
            if (skipFormatting)
            {
                w.Line("#[rustfmt::skip]");
            }

            w.Open($"{(IsPublic ? "pub " : "")}mod {Name} {{");
            foreach (var line in Docs)
            {
                w.Line(line.Length == 0 ? "//!" : "//! " + line);
            }

            w.Line("#![forbid(unsafe_code)]");
            w.Line($"#![allow({Lints})]");
            w.Line($"include!(\"{Path}\");");
            w.Close("}");
        }
    }

    /// <summary>
    /// The declaration of a namespace's module in its parent's file.
    /// </summary>
    private static ModuleDeclaration NamespaceModule(string ns, string schemaName)
    {
        var name = Last(ns);
        return new ModuleDeclaration(
            RustNamingRules.Identifier(name),
            [$"Namespace `{schemaName}`."],
            AllowedLints,
            name + "/mod.rs"
        );
    }

    /// <summary>
    /// The output directory's <c>mod.rs</c>, which has only outer attributes, so that it can be included with
    /// <c>include!</c> as well as loaded with <c>mod</c>. The root namespace's declarations are in a private module,
    /// whose public items it re-exports: they can't be in this file, because the lints they can trigger could only be
    /// allowed item by item. Renaming keeps them from colliding with the modules declared here.
    /// </summary>
    private static string RootModule(
        IReadOnlyList<string> namespaces,
        Dictionary<string, string> schemaNames,
        string? fingerprint,
        bool hasDeclarations
    )
    {
        var modules = new List<ModuleDeclaration> { new("bequadro", RuntimeDocs, ModuleLints, RuntimeFile) };
        if (fingerprint is not null)
        {
            modules.Add(
                new ModuleDeclaration(
                    FingerprintModuleName,
                    ["The schema set this module was generated from."],
                    ModuleLints,
                    FingerprintModuleName + ".rs"
                )
            );
        }

        modules.AddRange(namespaces.Select(ns => NamespaceModule(ns, schemaNames[ns])));
        if (hasDeclarations)
        {
            modules.Add(new ModuleDeclaration(RootModuleName, [], AllowedLints, RootFile, IsPublic: false));
        }

        var w = new SourceWriter("    ");
        w.Line(Header.TrimEnd('\n'));
        foreach (var module in modules)
        {
            w.Line();
            module.Write(w, skipFormatting: true);
        }

        if (hasDeclarations)
        {
            w.Line();
            w.Line("#[rustfmt::skip]");
            // A crate that includes the output privately and uses none of the root declarations doesn't use it
            w.Line("#[allow(unused_imports)]");
            w.Line($"pub use self::{RootModuleName}::*;");
        }

        return w.ToString();
    }

    private static string FingerprintModule(string fingerprint)
    {
        var writer = new SourceWriter("    ");
        writer.Line(Header.TrimEnd('\n'));
        writer.Line();
        writer.Line("/// A fingerprint of the schema set this code was generated from.");
        writer.Line("///");
        writer.Line(
            "/// Code generated from the same schemas, ignoring white space and comments, has the same fingerprint in"
        );
        writer.Line("/// every language and on every platform. It may change between Bequadro versions.");
        writer.Line($"pub const FINGERPRINT: &str = \"{fingerprint}\";");
        return writer.ToString();
    }

    private static IEnumerable<string> Prefixes(string ns)
    {
        if (ns.Length == 0)
        {
            yield break;
        }

        var segments = ns.Split('.');
        for (var i = 1; i <= segments.Length; i++)
        {
            yield return string.Join(".", segments[..i]);
        }
    }

    private static string Parent(string ns)
    {
        var dot = ns.LastIndexOf('.');
        return dot < 0 ? "" : ns[..dot];
    }

    private static string Last(string ns) => ns[(ns.LastIndexOf('.') + 1)..];
}
