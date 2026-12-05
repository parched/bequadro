using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Bequadro.Schema.Common;
using Bequadro.Schema.Semantics;

namespace Bequadro.Cli.Rust;

/// <summary>
/// Emits the module of one namespace (RS-002 to RS-010). Generated code refers to the runtime as <c>_bq</c>, and names
/// its parameters and locals <c>_bq_w</c>, <c>_bq_o3</c> and so on: renaming keeps declarations from starting with
/// <c>_bq</c> (RS-003), and locals are in the value namespace, which declarations, being structs with named fields and
/// enums, don't enter. Everything else is written with an absolute path or one of the names renaming reserves.
/// </summary>
internal sealed partial class RustModuleEmitter(string ns, Dictionary<string, DeclarationModel> declarations)
{
    private const string WriteError = "_bq::FlatBufferWriteError";
    private const string DataError = "_bq::FlatBufferDataError";

    /// <summary>
    /// The namespace's file, which <see cref="RustTarget.ModuleDeclaration"/> includes into a module with its
    /// attributes and documentation.
    /// </summary>
    /// <param name="models">The namespace's declarations, in declaration order.</param>
    /// <param name="modules">The modules directly inside the namespace's module.</param>
    public string Emit(IReadOnlyList<DeclarationModel> models, IReadOnlyList<RustTarget.ModuleDeclaration> modules)
    {
        var w = new SourceWriter("    ");
        w.Line(RustTarget.Header.TrimEnd('\n'));
        foreach (var module in modules)
        {
            w.Line();
            module.Write(w, skipFormatting: false);
        }

        if (models.Count == 0)
        {
            return w.ToString();
        }

        w.Line();
        if (
            models.Any(m => m is TableModel || (m is UnionModel u && u.Members.Any(x => x.Type.Kind == TypeKind.Table)))
        )
        {
            w.Line("use ::std::rc::Rc;");
        }

        w.Line($"use {RootPath()}::bequadro as _bq;");
        foreach (var model in models)
        {
            w.Line();
            switch (model)
            {
                case EnumModel enumModel:
                    EmitEnum(w, enumModel);
                    break;
                case StructModel structModel:
                    EmitStruct(w, structModel);
                    break;
                case TableModel table:
                    EmitTable(w, table);
                    break;
                case UnionModel union:
                    EmitUnion(w, union);
                    break;
            }
        }

        w.Line();
        w.Line("// " + OutputDirectory.CodecsComment);
        foreach (var model in models)
        {
            w.Line();
            switch (model)
            {
                case EnumModel enumModel:
                    EmitEnumCodec(w, enumModel);
                    break;
                case StructModel structModel:
                    EmitStructCodec(w, structModel);
                    break;
                case TableModel table:
                    EmitTableCodec(w, table);
                    break;
                case UnionModel union:
                    EmitUnionCodec(w, union);
                    break;
            }
        }

        return w.ToString();
    }

    /// <summary>
    /// The path of the output module from this one: one <c>super</c> per segment from a namespace's module, and one from
    /// the private module of the root namespace's declarations.
    /// </summary>
    private string RootPath() =>
        ns.Length == 0 ? "super" : string.Join("::", Enumerable.Repeat("super", ns.Split('.').Length));

    // Enums (RS-006)

    private static void EmitEnum(SourceWriter w, EnumModel model)
    {
        var name = Id(model.Name);
        var zero = model.Members.FirstOrDefault(m => m.Value == 0);
        Docs(w, model.Documentation, model.RenamedFrom);
        var derives = "Clone, Copy, Debug";
        if (zero is not null)
        {
            derives += ", Default";
        }

        if (model.IsExhaustive)
        {
            derives += ", PartialEq, Eq, Hash";
        }

        w.Line($"#[derive({derives})]");
        w.Open($"pub enum {name} {{");
        foreach (var member in model.Members)
        {
            Docs(w, member.Documentation, member.RenamedFrom);
            if (member == zero)
            {
                w.Line("#[default]");
            }

            w.Line($"{Id(member.Name)},");
        }

        var underlying = ScalarType(model.Underlying);
        if (!model.IsExhaustive)
        {
            w.Line("/// A value the schema doesn't define, such as one that a newer version of the schema adds.");
            w.Line($"{RustNamingRules.Unknown}({underlying}),");
        }

        w.Close("}");

        if (zero is null && !model.IsExhaustive)
        {
            w.Line();
            w.Open($"impl ::core::default::Default for {name} {{");
            w.Open("fn default() -> Self {");
            w.Line($"Self::{RustNamingRules.Unknown}(0)");
            w.Close("}");
            w.Close("}");
        }

        if (!model.IsExhaustive)
        {
            // By value, so an Unknown holding a defined value equals the named variant (RS-010)
            w.Line();
            w.Open($"impl ::core::cmp::PartialEq for {name} {{");
            w.Open("fn eq(&self, _bq_other: &Self) -> bool {");
            w.Line($"{underlying}::from(*self) == {underlying}::from(*_bq_other)");
            w.Close("}");
            w.Close("}");
            w.Line();
            w.Line($"impl ::core::cmp::Eq for {name} {{}}");
            w.Line();
            w.Open($"impl ::core::hash::Hash for {name} {{");
            w.Open("fn hash<_BqH: ::core::hash::Hasher>(&self, _bq_state: &mut _BqH) {");
            w.Line($"::core::hash::Hash::hash(&{underlying}::from(*self), _bq_state);");
            w.Close("}");
            w.Close("}");
        }

        // A fallback arm is unreachable when the enum defines every value of its underlying type
        var coversAll =
            model.Underlying is ScalarKind.Int8 or ScalarKind.UInt8 or ScalarKind.Int16 or ScalarKind.UInt16
            && model.Members.Select(m => m.Value).Distinct().Count() == 1 << (8 * ScalarInfo.Size(model.Underlying));
        w.Line();
        if (model.IsExhaustive)
        {
            w.Open($"impl ::core::convert::TryFrom<{underlying}> for {name} {{");
            w.Line($"type Error = {underlying};");
            w.Line();
            w.Open($"fn try_from(_bq_v: {underlying}) -> Result<Self, {underlying}> {{");
            w.Open("match _bq_v {");
            foreach (var member in model.Members)
            {
                w.Line($"{IntegerLiteral(model.Underlying, member.Value)} => Ok(Self::{Id(member.Name)}),");
            }

            if (!coversAll)
            {
                w.Line("_bq_v => Err(_bq_v),");
            }
        }
        else
        {
            w.Open($"impl ::core::convert::From<{underlying}> for {name} {{");
            w.Open($"fn from(_bq_v: {underlying}) -> Self {{");
            w.Open("match _bq_v {");
            foreach (var member in model.Members)
            {
                w.Line($"{IntegerLiteral(model.Underlying, member.Value)} => Self::{Id(member.Name)},");
            }

            if (!coversAll)
            {
                w.Line($"_bq_v => Self::{RustNamingRules.Unknown}(_bq_v),");
            }
        }

        w.Close("}");
        w.Close("}");
        w.Close("}");
        w.Line();
        w.Open($"impl ::core::convert::From<{name}> for {underlying} {{");
        w.Open($"fn from(_bq_v: {name}) -> Self {{");
        w.Open("match _bq_v {");
        foreach (var member in model.Members)
        {
            w.Line($"{name}::{Id(member.Name)} => {IntegerLiteral(model.Underlying, member.Value)},");
        }

        if (!model.IsExhaustive)
        {
            w.Line($"{name}::{RustNamingRules.Unknown}(_bq_v) => _bq_v,");
        }

        w.Close("}");
        w.Close("}");
        w.Close("}");
    }

    private static void EmitEnumCodec(SourceWriter w, EnumModel model)
    {
        var underlying = ScalarType(model.Underlying);
        var read = model.IsExhaustive ? "read_exhaustive_enum" : "read_enum";
        var size = ScalarInfo.Size(model.Underlying);
        w.Open($"impl _bq::Inline for {Id(model.Name)} {{");
        w.Line($"const SIZE: usize = {size};");
        w.Line($"const ALIGNMENT: usize = {size};");
        w.Line();
        w.Open("fn write_inline(&self, _bq_out: &mut [u8]) {");
        w.Line($"_bq::write_enum::<Self, {underlying}>(self, _bq_out);");
        w.Close("}");
        w.Line();
        w.Open($"fn read_inline(_bq_data: &[u8], _bq_site: &_bq::Site) -> Result<Self, {DataError}> {{");
        w.Line($"_bq::{read}::<Self, {underlying}>(_bq_data, _bq_site)");
        w.Close("}");
        w.Close("}");
    }

    // Structs (RS-005)

    private void EmitStruct(SourceWriter w, StructModel model)
    {
        var name = Id(model.Name);
        Docs(w, model.Documentation, model.RenamedFrom);
        w.Line("#[derive(Clone, Copy, Debug, Default)]");
        w.Open($"pub struct {name} {{");
        foreach (var field in model.Fields)
        {
            Docs(w, field.Documentation, field.RenamedFrom);
            w.Line($"pub {Id(field.Name)}: {ValueType(field.Type)},");
        }

        w.Close("}");
        EmitValueEquality(w, name, model.Fields.Select(f => (f.Name, IsFloatValue(f.Type))).ToList());
    }

    private void EmitStructCodec(SourceWriter w, StructModel model)
    {
        var owner = Literal(model.SchemaFullName);
        var name = Id(model.Name);
        w.Open($"impl _bq::Inline for {name} {{");
        w.Line($"const SIZE: usize = {model.Size};");
        w.Line($"const ALIGNMENT: usize = {model.Alignment};");
        w.Line();
        w.Open("fn write_inline(&self, _bq_out: &mut [u8]) {");
        foreach (var field in model.Fields)
        {
            w.Line($"_bq::put(_bq_out, {field.Offset}, &self.{Id(field.Name)});");
        }

        w.Close("}");
        w.Line();
        w.Open($"fn read_inline(_bq_data: &[u8], _: &_bq::Site) -> Result<Self, {DataError}> {{");
        w.Line("_bq::Struct::read_struct(_bq_data)");
        w.Close("}");
        w.Close("}");
        w.Line();
        w.Open($"impl _bq::Struct for {name} {{");
        w.Open("const ZERO: Self = Self {");
        foreach (var field in model.Fields)
        {
            var zero = field.Type.Kind switch
            {
                TypeKind.Struct => $"<{TypeRef(field.Type)} as _bq::Struct>::ZERO",
                TypeKind.Enum => EnumValue(field.Type, null),
                _ => ScalarLiteral(field.Type.Scalar, null),
            };
            w.Line($"{Id(field.Name)}: {zero},");
        }

        w.Close("};");
        w.Line();
        w.Open($"fn read_into(&mut self, _bq_data: &[u8]) -> Result<(), {DataError}> {{");
        foreach (var field in model.Fields)
        {
            w.Line(
                field.Type.Kind == TypeKind.Struct
                    ? $"_bq::get_into(&mut self.{Id(field.Name)}, _bq_data, {field.Offset})?;"
                    : $"self.{Id(field.Name)} = _bq::get(_bq_data, {field.Offset}, {owner}, {Literal(field.SchemaName)})?;"
            );
        }

        w.Line("Ok(())");
        w.Close("}");
        w.Close("}");
    }

    // Tables (RS-004)

    private void EmitTable(SourceWriter w, TableModel model)
    {
        var name = Id(model.Name);
        var hasDefault = model.Fields.All(f => !f.IsRequiredMember);
        var derivable = hasDefault && model.Fields.All(IsZeroDefault);
        Docs(w, model.Documentation, model.RenamedFrom);
        w.Line(derivable ? "#[derive(Clone, Debug, Default)]" : "#[derive(Clone, Debug)]");
        w.Open($"pub struct {name} {{");
        foreach (var field in model.Fields)
        {
            Docs(w, field.Documentation, field.RenamedFrom);
            w.Line($"pub {Id(field.Name)}: {FieldType(field)},");
        }

        w.Close("}");

        if (hasDefault && !derivable)
        {
            w.Line();
            w.Open($"impl ::core::default::Default for {name} {{");
            w.Open("fn default() -> Self {");
            w.Open("Self {");
            foreach (var field in model.Fields)
            {
                w.Line($"{Id(field.Name)}: {DefaultValue(field)},");
            }

            w.Close("}");
            w.Close("}");
            w.Close("}");
        }

        if (model.HasValueEquality)
        {
            EmitValueEquality(w, name, model.Fields.Select(f => (f.Name, IsFloatValue(f.Type))).ToList());
        }
        else
        {
            // By address, so Rc<T> compares and hashes by identity (RS-010)
            w.Line();
            w.Open($"impl ::core::cmp::PartialEq for {name} {{");
            w.Open("fn eq(&self, _bq_other: &Self) -> bool {");
            w.Line("::core::ptr::eq(self, _bq_other)");
            w.Close("}");
            w.Close("}");
            w.Line();
            w.Line($"impl ::core::cmp::Eq for {name} {{}}");
            w.Line();
            w.Open($"impl ::core::hash::Hash for {name} {{");
            w.Open("fn hash<_BqH: ::core::hash::Hasher>(&self, _bq_state: &mut _BqH) {");
            w.Line("::core::ptr::hash(self, _bq_state);");
            w.Close("}");
            w.Close("}");
        }

        w.Line();
        w.Open($"impl {name} {{");
        w.Line("/// Serializes this table as the root of a new buffer, and returns exactly the buffer.");
        w.Open($"pub fn write(&self) -> Result<Vec<u8>, {WriteError}> {{");
        w.Line("_bq::write(self, _bq::WriteOptions { share_strings: false })");
        w.Close("}");
        w.Line();
        w.Line("/// Serializes this table as the root of a new buffer with options, and returns exactly the buffer.");
        w.Open($"pub fn write_with(&self, options: _bq::WriteOptions) -> Result<Vec<u8>, {WriteError}> {{");
        w.Line("_bq::write(self, options)");
        w.Close("}");
        w.Line();
        w.Line($"/// Parses a buffer whose root is a `{model.Name}`.");
        w.Open($"pub fn parse(buffer: &[u8]) -> Result<Rc<Self>, {DataError}> {{");
        w.Line("_bq::parse(buffer, _bq::ParseOptions { share_strings: false })");
        w.Close("}");
        w.Line();
        w.Line($"/// Parses a buffer whose root is a `{model.Name}`, with options.");
        w.Open($"pub fn parse_with(buffer: &[u8], options: _bq::ParseOptions) -> Result<Rc<Self>, {DataError}> {{");
        w.Line("_bq::parse(buffer, options)");
        w.Close("}");
        w.Close("}");
    }

    /// <summary>
    /// Whether a field's default is its type's <c>Default</c>, so that a table whose fields all have one can derive
    /// <c>Default</c>.
    /// </summary>
    private bool IsZeroDefault(TableFieldModel field)
    {
        if (!IsAlwaysPresent(field))
        {
            return true;
        }

        return field.Type.Kind switch
        {
            TypeKind.Scalar or TypeKind.Enum => field.Default is null,
            TypeKind.String => field.StringDefault?.Length == 0,
            TypeKind.Vector => field.HasEmptyDefault,
            _ => false,
        };
    }

    private string DefaultValue(TableFieldModel field)
    {
        if (!IsAlwaysPresent(field))
        {
            return "None";
        }

        return field.Type.Kind switch
        {
            TypeKind.String => $"_bq::string({Literal(field.StringDefault!)})",
            TypeKind.Vector => "_bq::empty()",
            TypeKind.Enum => EnumValue(field.Type, field.Default),
            _ => ScalarLiteral(field.Type.Scalar, field.Default),
        };
    }

    private void EmitTableCodec(SourceWriter w, TableModel model)
    {
        w.Open($"impl _bq::Table for {Id(model.Name)} {{");
        w.Line($"const NAME: &'static str = {Literal(model.SchemaFullName)};");
        w.Line($"const VALUE_EQUALITY: bool = {(model.HasValueEquality ? "true" : "false")};");
        w.Line();
        EmitTableWrite(w, model);
        w.Line();
        EmitTableRead(w, model);
        w.Close("}");
    }

    private static void EmitTableWrite(SourceWriter w, TableModel model)
    {
        w.Open($"fn write_table<'a>(&'a self, _bq_w: &mut _bq::Writer<'a>) -> Result<usize, {WriteError}> {{");

        // Out-of-line children first, in declaration order, as the C# writer does (SER-005)
        foreach (var field in model.Fields.Where(f => !f.Type.IsInline))
        {
            var slot = field.Slot;
            var isPair = field.Type.Kind == TypeKind.Union || field.Type.Element?.Kind == TypeKind.Union;
            var target = isPair ? $"(_bq_d{slot}, _bq_o{slot})" : $"_bq_o{slot}";
            var none = isPair ? "(0, 0)" : "0";
            var value = $"self.{Id(field.Name)}";
            if (field.IsRequired)
            {
                w.Line($"let {target} = {WriteChild(field.Type, value, isReference: false)};");
            }
            else if (field.HasEmptyDefault)
            {
                var write = WriteChild(field.Type, value, isReference: false);
                w.Line($"let {target} = if {value}.is_empty() {{ {none} }} else {{ {write} }};");
            }
            else if (field.StringDefault is { } text)
            {
                var write = WriteChild(field.Type, value, isReference: false);
                var isDefault = text.Length == 0 ? $"{value}.is_empty()" : $"&*{value} == {Literal(text)}";
                w.Line($"let {target} = if {isDefault} {{ {none} }} else {{ {write} }};");
            }
            else
            {
                var write = WriteChild(field.Type, "_bq_v", isReference: true);
                w.Line($"let {target} = match &{value} {{ Some(_bq_v) => {write}, None => {none} }};");
            }
        }

        w.Line($"_bq_w.start_table({model.SlotCount});");
        var parts = model
            .Fields.SelectMany(f =>
                f.Type.Kind == TypeKind.Union
                    ? new[] { (Field: f, Slot: f.Slot - 1, Alignment: 1), (Field: f, f.Slot, Alignment: 4) }
                    : [(Field: f, f.Slot, Alignment: f.Type.InlineAlignment)]
            )
            .OrderByDescending(p => p.Alignment)
            .ThenBy(p => p.Slot);
        foreach (var (field, slot, _) in parts)
        {
            EmitAddField(w, field, slot);
        }

        w.Line("_bq_w.end_table(Self::NAME)");
        w.Close("}");
    }

    /// <summary>
    /// The expression that writes a child, given it or, with <paramref name="isReference"/>, a reference to it. Generic
    /// writer functions take what the <c>Rc</c> points to, because deref coercion doesn't infer type parameters.
    /// </summary>
    private static string WriteChild(TypeModel type, string value, bool isReference)
    {
        var reference = isReference ? value : "&" + value;
        var target = isReference ? "&**" + value : "&*" + value;
        return type.Kind switch
        {
            TypeKind.String => $"_bq_w.write_string({reference})?",
            TypeKind.Table => $"_bq_w.write_table({target})?",
            TypeKind.Union => $"_bq::Union::write_union({reference}, _bq_w)?",
            TypeKind.Vector => type.Element!.Kind switch
            {
                TypeKind.Scalar when type.IsBytes => $"_bq_w.write_bytes({reference})?",
                TypeKind.Scalar or TypeKind.Enum or TypeKind.Struct => $"_bq_w.write_inline_vector({reference})?",
                TypeKind.String => $"_bq_w.write_string_vector({reference})?",
                TypeKind.Table => $"_bq_w.write_table_vector({reference})?",
                TypeKind.Union => $"_bq_w.write_union_vector({reference})?",
                _ => throw new InvalidOperationException($"Unexpected vector element {type.Element.Kind}."),
            },
            _ => throw new InvalidOperationException($"Unexpected child type {type.Kind}."),
        };
    }

    private static void EmitAddField(SourceWriter w, TableFieldModel field, int slot)
    {
        var value = $"self.{Id(field.Name)}";
        switch (field.Type.Kind)
        {
            case TypeKind.Scalar or TypeKind.Enum when field.IsOptionalScalar:
            case TypeKind.Struct when !field.IsRequired:
                w.Line($"if let Some(_bq_v) = &{value} {{ _bq_w.add_inline({slot}, _bq_v)?; }}");
                break;
            case TypeKind.Struct:
                w.Line($"_bq_w.add_inline({slot}, &{value})?;");
                break;
            case TypeKind.Enum:
            {
                // Compared as the underlying value, which is what is written, so Unknown holding the default isn't
                // written either (RS-006)
                var underlying = ScalarType(field.Type.Scalar);
                var local = $"_bq_c{slot}";
                w.Line($"let {local}: {underlying} = ::core::convert::From::from({value});");
                var literal = IntegerLiteral(field.Type.Scalar, field.Default?.Integer ?? 0);
                w.Line($"if {local} != {literal} {{ _bq_w.add_inline({slot}, &{local})?; }}");
                break;
            }

            case TypeKind.Scalar:
                w.Line($"if {NotDefault(field, value)} {{ _bq_w.add_inline({slot}, &{value})?; }}");
                break;
            case TypeKind.Union when slot != field.Slot:
                w.Line($"if _bq_o{field.Slot} != 0 {{ _bq_w.add_inline({slot}, &_bq_d{field.Slot})?; }}");
                break;
            case TypeKind.Vector when field.Type.Element!.Kind == TypeKind.Union:
                w.Line(
                    $"if _bq_o{slot} != 0 {{ _bq_w.add_offset({slot - 1}, _bq_d{slot})?; _bq_w.add_offset({slot}, _bq_o{slot})?; }}"
                );
                break;
            default:
                w.Line($"if _bq_o{slot} != 0 {{ _bq_w.add_offset({slot}, _bq_o{slot})?; }}");
                break;
        }
    }

    /// <summary>
    /// The condition under which a scalar differs from the field's default and is written, matching the C# writer
    /// (SER-004): a NaN default skips only NaN, and <c>-0.0</c> equals a zero default.
    /// </summary>
    private static string NotDefault(TableFieldModel field, string value)
    {
        var scalar = field.Type.Scalar;
        if (scalar == ScalarKind.Bool)
        {
            return field.Default is null ? value : "!" + value;
        }

        if (field.Default is { } constant && ScalarInfo.IsFloat(scalar) && double.IsNaN(constant.Float))
        {
            return $"!{value}.is_nan()";
        }

        return $"{value} != {ScalarLiteral(scalar, field.Default)}";
    }

    /// <summary>
    /// Reads each field into a local, in declaration order, so a malformed buffer fails at the same field as in the
    /// other runtimes, then moves them into the table's <c>Rc</c>. Structs are read into place (<c>_bq::Struct</c>).
    /// </summary>
    private void EmitTableRead(SourceWriter w, TableModel model)
    {
        w.Open($"fn read_table(_bq_r: &mut _bq::Reader<'_>, _bq_t: usize) -> Result<Rc<Self>, {DataError}> {{");
        foreach (var field in model.Fields)
        {
            var slot = field.Slot;
            var local = $"_bq_f{slot}";
            var name = Literal(field.SchemaName);
            if (field.Type.Kind == TypeKind.Struct)
            {
                if (field.IsRequired)
                {
                    w.Line($"let mut {local} = <{TypeRef(field.Type)} as _bq::Struct>::ZERO;");
                    w.Line($"_bq_r.required_struct(&mut {local}, _bq_t, {slot}, Self::NAME, {name})?;");
                }
                else
                {
                    w.Line($"let mut {local} = None;");
                    w.Line($"_bq_r.optional_struct(&mut {local}, _bq_t, {slot})?;");
                }

                continue;
            }

            var read = field.Type.Kind switch
            {
                TypeKind.Scalar or TypeKind.Enum => $"_bq_r.inline(_bq_t, {slot}, Self::NAME, {name})?",
                TypeKind.String => $"_bq_r.string(_bq_t, {slot})?",
                TypeKind.Table => $"_bq_r.table(_bq_t, {slot})?",
                TypeKind.Union => $"_bq_r.union(_bq_t, {slot})?",
                TypeKind.Vector when field.Type.IsBytes => $"_bq_r.bytes(_bq_t, {slot})?",
                TypeKind.Vector when field.Type.Element!.Kind == TypeKind.Union =>
                    $"_bq_r.union_vector(_bq_t, {slot})?",
                TypeKind.Vector => $"_bq_r.vector(_bq_t, {slot}, Self::NAME, {name})?",
                _ => throw new InvalidOperationException($"Unexpected field type {field.Type.Kind}."),
            };
            if (field.IsRequired)
            {
                read = $"_bq::required({read}, Self::NAME, {name})?";
            }
            else if (field.HasEmptyDefault)
            {
                read = $"_bq::or_empty({read})";
            }
            else if (field.StringDefault is { } text)
            {
                read = $"_bq::or_string({read}, {Literal(text)})";
            }
            else if (field.HasValueWhenAbsent)
            {
                read = $"{read}.unwrap_or({DefaultValue(field)})";
            }

            w.Line($"let {local}: {FieldType(field)} = {read};");
        }

        if (model.Fields.Count == 0)
        {
            w.Line("Ok(Rc::new(Self {}))");
        }
        else
        {
            w.Open("Ok(Rc::new(Self {");
            foreach (var field in model.Fields)
            {
                // A field named like its local, such as _bq_f0, takes the shorthand, which clippy requires
                var local = $"_bq_f{field.Slot}";
                w.Line(Id(field.Name) == local ? $"{local}," : $"{Id(field.Name)}: {local},");
            }

            w.Close("}))");
        }

        w.Close("}");
    }

    // Unions (RS-007)

    private void EmitUnion(SourceWriter w, UnionModel model)
    {
        var name = Id(model.Name);
        Docs(w, model.Documentation, model.RenamedFrom);
        w.Line("#[derive(Clone, Debug, PartialEq, Eq, Hash)]");
        w.Open($"pub enum {name} {{");
        foreach (var member in model.Members)
        {
            Docs(w, member.Documentation, member.RenamedFrom);
            w.Line($"{Id(member.Label)}({ValueType(member.Type)}),");
        }

        if (model.AllowsUnknown)
        {
            w.Line(
                "/// A member the schema doesn't define, read from a buffer written with a newer version of the schema."
            );
            w.Line("/// Only its discriminator is kept, so it can't be written.");
            w.Line($"{RustNamingRules.Unknown}(u8),");
        }

        w.Close("}");
        foreach (var member in model.Members)
        {
            var type = ValueType(member.Type);
            w.Line();
            w.Open($"impl ::core::convert::From<{type}> for {name} {{");
            w.Open($"fn from(_bq_v: {type}) -> Self {{");
            w.Line($"Self::{Id(member.Label)}(_bq_v)");
            w.Close("}");
            w.Close("}");
        }
    }

    private static void EmitUnionCodec(SourceWriter w, UnionModel model)
    {
        w.Open($"impl _bq::Union for {Id(model.Name)} {{");
        w.Line($"const NAME: &'static str = {Literal(model.SchemaFullName)};");
        w.Line();
        w.Open($"fn write_union<'a>(&'a self, _bq_w: &mut _bq::Writer<'a>) -> Result<(u8, usize), {WriteError}> {{");
        if (model.Members.Count == 0 && !model.AllowsUnknown)
        {
            w.Line("match *self {}");
        }
        else
        {
            w.Open("match self {");
            foreach (var member in model.Members)
            {
                var write =
                    member.Type.Kind == TypeKind.Table ? "_bq_w.write_table(&**_bq_v)?" : "_bq_w.write_struct(_bq_v)?";
                w.Line($"Self::{Id(member.Label)}(_bq_v) => Ok(({member.Discriminator}, {write})),");
            }

            if (model.AllowsUnknown)
            {
                w.Line(
                    $"Self::{RustNamingRules.Unknown}(_bq_d) => Err(_bq::unknown_union_member(<Self as _bq::Union>::NAME, *_bq_d)),"
                );
            }

            w.Close("}");
        }

        w.Close("}");
        w.Line();
        w.Open($"fn read_union(_bq_r: &mut _bq::Reader<'_>, _bq_d: u8, _bq_p: usize) -> Result<Self, {DataError}> {{");
        var fallback = model.AllowsUnknown
            ? $"Ok(Self::{RustNamingRules.Unknown}(_bq_d))"
            : "Err(_bq::unknown_discriminator(<Self as _bq::Union>::NAME, _bq_d))";
        if (model.Members.Count == 0)
        {
            w.Line(fallback);
        }
        else
        {
            w.Open("match _bq_d {");
            foreach (var member in model.Members)
            {
                var read =
                    member.Type.Kind == TypeKind.Table
                        ? "_bq_r.table_member(_bq_p)?"
                        : $"_bq_r.struct_at(_bq_p, <Self as _bq::Union>::NAME, {Literal(member.Label)})?";
                w.Line($"{member.Discriminator} => Ok(Self::{Id(member.Label)}({read})),");
            }

            w.Line($"_bq_d => {fallback},");
            w.Close("}");
        }

        w.Close("}");
        w.Close("}");
    }

    // Equality (RS-010)

    /// <summary>
    /// <c>PartialEq</c>, <c>Eq</c> and <c>Hash</c> by value, comparing floats with the runtime's <c>ValueEq</c>, which
    /// makes NaN equal to NaN, and everything else with its own <c>PartialEq</c> and <c>Hash</c>.
    /// </summary>
    private static void EmitValueEquality(
        SourceWriter w,
        string name,
        IReadOnlyList<(string Name, bool IsFloat)> fields
    )
    {
        w.Line();
        w.Open($"impl ::core::cmp::PartialEq for {name} {{");
        w.Open("fn eq(&self, _bq_other: &Self) -> bool {");
        if (fields.Count == 0)
        {
            w.Line("true");
        }

        for (var i = 0; i < fields.Count; i++)
        {
            var field = Id(fields[i].Name);
            var comparison = fields[i].IsFloat
                ? $"_bq::ValueEq::value_eq(&self.{field}, &_bq_other.{field})"
                : $"self.{field} == _bq_other.{field}";
            w.Line((i == 0 ? "" : "&& ") + comparison);
        }

        w.Close("}");
        w.Close("}");
        w.Line();
        w.Line($"impl ::core::cmp::Eq for {name} {{}}");
        w.Line();
        w.Open($"impl ::core::hash::Hash for {name} {{");
        w.Open("fn hash<_BqH: ::core::hash::Hasher>(&self, _bq_state: &mut _BqH) {");
        foreach (var (fieldName, isFloat) in fields)
        {
            var field = Id(fieldName);
            w.Line(
                isFloat
                    ? $"_bq::ValueEq::value_hash(&self.{field}, _bq_state);"
                    : $"::core::hash::Hash::hash(&self.{field}, _bq_state);"
            );
        }

        w.Close("}");
        w.Close("}");
    }

    /// <summary>
    /// Whether a type holds floats directly, as a float or a vector of them, so it compares with <c>ValueEq</c>.
    /// </summary>
    private static bool IsFloatValue(TypeModel type) =>
        (type.Kind == TypeKind.Scalar && ScalarInfo.IsFloat(type.Scalar))
        || (
            type.Kind == TypeKind.Vector && type.Element is { Kind: TypeKind.Scalar } e && ScalarInfo.IsFloat(e.Scalar)
        );

    // Types and references (RS-009)

    private static bool IsAlwaysPresent(TableFieldModel field) => field.IsRequired || field.HasValueWhenAbsent;

    private string FieldType(TableFieldModel field) =>
        IsAlwaysPresent(field) ? ValueType(field.Type) : $"Option<{ValueType(field.Type)}>";

    private string ValueType(TypeModel type) =>
        type.Kind switch
        {
            TypeKind.Scalar => ScalarType(type.Scalar),
            TypeKind.String => "Rc<str>",
            TypeKind.Enum or TypeKind.Struct or TypeKind.Union => TypeRef(type),
            TypeKind.Table => $"Rc<{TypeRef(type)}>",
            TypeKind.Vector => type.Element!.Kind == TypeKind.Union && type.Element.UnionAllowsNone
                ? $"Rc<[Option<{TypeRef(type.Element)}>]>"
                : $"Rc<[{ValueType(type.Element)}]>",
            _ => throw new InvalidOperationException($"Unexpected type {type.Kind}."),
        };

    /// <summary>
    /// A declaration by name in this namespace, and by its path from the output module in any other.
    /// </summary>
    private string TypeRef(TypeModel type)
    {
        var fullName = type.FullName!;
        var dot = fullName.LastIndexOf('.');
        var other = dot < 0 ? "" : fullName[..dot];
        var name = Id(fullName[(dot + 1)..]);
        if (other == ns)
        {
            return name;
        }

        var path = other.Length == 0 ? "" : string.Concat(other.Split('.').Select(s => Id(s) + "::"));
        return $"{RootPath()}::{path}{name}";
    }

    private static string ScalarType(ScalarKind scalar) =>
        scalar switch
        {
            ScalarKind.Bool => "bool",
            ScalarKind.Int8 => "i8",
            ScalarKind.UInt8 => "u8",
            ScalarKind.Int16 => "i16",
            ScalarKind.UInt16 => "u16",
            ScalarKind.Int32 => "i32",
            ScalarKind.UInt32 => "u32",
            ScalarKind.Int64 => "i64",
            ScalarKind.UInt64 => "u64",
            ScalarKind.Float32 => "f32",
            ScalarKind.Float64 => "f64",
            _ => throw new ArgumentOutOfRangeException(nameof(scalar)),
        };

    private static string Id(string name) => RustNamingRules.Identifier(name);

    // Literals

    /// <summary>
    /// The variant a default names, or the variant whose value is 0 without a default, or <c>Unknown</c> holding the
    /// value when the enum doesn't define it.
    /// </summary>
    private string EnumValue(TypeModel type, ConstantModel? constant)
    {
        var value = constant?.Integer ?? 0;
        var model = (EnumModel)declarations[type.FullName!];
        var member = constant?.EnumMember ?? model.Members.FirstOrDefault(m => m.Value == value)?.Name;
        return member is null
            ? $"{TypeRef(type)}::{RustNamingRules.Unknown}({IntegerLiteral(model.Underlying, value)})"
            : $"{TypeRef(type)}::{Id(member)}";
    }

    private static string ScalarLiteral(ScalarKind scalar, ConstantModel? constant) =>
        scalar switch
        {
            ScalarKind.Bool => constant is { Bool: true } ? "true" : "false",
            ScalarKind.Float32 or ScalarKind.Float64 => FloatLiteral(scalar, constant?.Float ?? 0),
            _ => IntegerLiteral(scalar, constant?.Integer ?? 0),
        };

    /// <summary>
    /// An integer literal, or the type's <c>MIN</c> for its minimum, whose literal would overflow before negation.
    /// </summary>
    private static string IntegerLiteral(ScalarKind scalar, decimal value)
    {
        var (min, _) = ScalarInfo.IntegerRange(scalar);
        return value != 0 && value == min ? $"{ScalarType(scalar)}::MIN" : value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The shortest literal that parses to the value at the field's precision, so clippy finds no excessive precision.
    /// </summary>
    private static string FloatLiteral(ScalarKind scalar, double value)
    {
        var type = ScalarType(scalar);
        if (double.IsNaN(value))
        {
            return $"{type}::NAN";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? $"{type}::INFINITY" : $"{type}::NEG_INFINITY";
        }

        var text =
            scalar == ScalarKind.Float32
                ? ((float)value).ToString("R", CultureInfo.InvariantCulture)
                : value.ToString("R", CultureInfo.InvariantCulture);
        return text.Contains('.', StringComparison.Ordinal) || text.Contains('E', StringComparison.Ordinal)
            ? text
            : text + ".0";
    }

    /// <summary>
    /// A Rust string literal. Everything but printable ASCII is escaped, so no literal holds a character that rustc
    /// warns about, such as a bidirectional override.
    /// </summary>
    public static string Literal(string text)
    {
        var builder = new StringBuilder(text.Length + 2);
        builder.Append('"');
        foreach (var rune in text.EnumerateRunes())
        {
            switch (rune.Value)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case >= 0x20 and < 0x7F:
                    builder.Append((char)rune.Value);
                    break;
                default:
                    builder.Append(CultureInfo.InvariantCulture, $"\\u{{{rune.Value:x}}}");
                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }

    // Documentation

    /// <summary>
    /// Writes schema documentation lines as <c>///</c> comments, noting the schema name of a renamed element (NAM-002).
    /// Lines are Markdown to rustdoc, so the constructs that could make one a code block, which <c>cargo test</c> would
    /// compile as a doctest, are escaped: fences, and the list items, block quotes and footnote definitions that can
    /// hold code. Lines never start with white space, which the parser trims.
    /// </summary>
    private static void Docs(SourceWriter w, EquatableArray<string> lines, string? renamedFrom)
    {
        var text = lines.Items.All(string.IsNullOrWhiteSpace) ? [] : lines.Items.Select(EscapeMarkdown).ToList();
        if (renamedFrom is not null)
        {
            if (text.Count > 0)
            {
                text.Add("");
            }

            text.Add($"Schema name: `{renamedFrom}`.");
        }

        foreach (var line in text)
        {
            w.Line(line.Length == 0 ? "///" : "/// " + line);
        }
    }

    private static string EscapeMarkdown(string text)
    {
        // rustc rejects bidirectional formatting characters in comments, and can't be told otherwise below the crate root
        var line = BidiCharacter().Replace(text, m => $"&#x{(int)m.Value[0]:X};");
        if (Fence().Match(line) is { Success: true } fence)
        {
            return string.Concat(fence.Value.Select(c => "\\" + c)) + line[fence.Length..];
        }

        if (line.StartsWith('>'))
        {
            return "\\" + line;
        }

        if (FootnoteDefinition().IsMatch(line))
        {
            return "\\" + line;
        }

        if (BulletItem().IsMatch(line))
        {
            return "\\" + line;
        }

        return OrderedItem().Match(line) is { Success: true } item
            ? item.Groups[1].Value + "\\" + line[item.Groups[1].Length..]
            : line;
    }

    [GeneratedRegex("[\u202A-\u202E\u2066-\u2069]")]
    private static partial Regex BidiCharacter();

    [GeneratedRegex("^(`{3,}|~{3,})")]
    private static partial Regex Fence();

    [GeneratedRegex(@"^[-+*](\s|$)")]
    private static partial Regex BulletItem();

    [GeneratedRegex(@"^\[\^")]
    private static partial Regex FootnoteDefinition();

    [GeneratedRegex(@"^([0-9]{1,9})[.)](\s|$)")]
    private static partial Regex OrderedItem();
}
