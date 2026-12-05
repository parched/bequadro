# Rust Requirements

How the CLI ([cli.md](cli.md)) maps schema declarations to Rust, and how the Rust runtime behaves. The mapping is fixed by convention.

Rust differs from the other targets in one respect: parsed objects are immutable. Tables are shared through `Rc`, and nothing that an `Rc` refers to can be changed, so a graph is edited by building new tables that reuse the unchanged ones (RS-004). Everything else (identity preservation, the wire format, defaults, unions, value equality, the errors and their messages) follows the same requirements as C#, TypeScript and Python.

## RS-001 Supported Environments

Acceptance criteria:

- Generated code and the runtime are Rust of edition 2024, and compile in crates of edition 2021 and 2024. They need the toolchain that `rust-toolchain.toml` pins (Rust 1.100) or a later one, and may use anything stable in it.
- They use only `std`: consumers add no crates (CLI-006).
- They contain no `unsafe` code. Every module the output declares, the runtime included, has `#![forbid(unsafe_code)]` (RS-002).
- They build for any target with `std`, 32-bit or 64-bit, little-endian or big-endian. They are tested on the host, built for `wasm32-unknown-unknown`, and their tests run on `wasm32-wasip1` (QUA-003).
- A crate that includes the output, as a private or public module of a library or a binary, with `mod` or with `include!` (RS-002), compiles without warnings with `-D warnings` and `#![deny(missing_docs)]`, and `cargo clippy -- -D warnings` (the default lint groups) and `cargo doc` with `RUSTDOCFLAGS="-D warnings"` report nothing in it, whatever the schema's names and documentation comments, whichever generated items the crate uses, and whatever the crate names the output module, `bequadro` and `bequadro_schema` included. To do so, each module the output declares allows, with an inner `#![allow(...)]`, the lints that the schema's names, documentation comments and types, or unused items, can trigger, and no others: other warnings are bugs in the generator. The runtime's and the fingerprint's modules allow `dead_code`, and `clippy::module_inception`, which an output module of the same name would trigger. The rustdoc lints are allowed as one group, `rustdoc::all`. The output module itself is the crate's, so a crate that makes it public documents it, as it would any module it declares.
- The runtime's source is formatted as `rustfmt` formats it with `tests/rust/rustfmt.toml`, which the tests check (QUA-003).
- `cargo fmt` leaves generated files and the runtime unchanged, whatever the crate's `rustfmt.toml` says, except for its `newline_style`. It formats only the output's `mod.rs`, whose items are each marked `#[rustfmt::skip]`, because it doesn't follow `include!`. A `newline_style` of `Windows`, or `Native` on Windows, still changes that file's line endings, which `--check` then reports; the default, `Auto`, keeps them.

Design decisions:

- The supported toolchain moves forward with Bequadro, and nothing is tested on an older one. Generated code is regenerated with each Bequadro version anyway, and a minimum version kept low would cost features for projects that update their toolchain regularly, as most Rust projects do. Edition 2021 costs nothing extra: it only needs the keywords of 2024 escaped, which they are anyway (RS-003).
- `std` only, not `no_std` with `alloc`: identity preservation needs hash maps, which `alloc` doesn't have, and every target that matters, `wasm32-unknown-unknown` included, has `std`.
- No `unsafe`, because the runtime parses untrusted buffers. Reading scalars with `from_le_bytes` from checked slices is endian-independent and fast enough, so big-endian targets work as a side effect, unlike the C# runtime (INC-004).
- The lints allowed are those a schema author controls, such as `non_snake_case` for a field `foo__bar`, `dead_code` for declarations a binary doesn't use, `clippy::large_enum_variant` for a union with a large struct member, and rustdoc lints for comments that happen to look like Markdown links, so the output never breaks a build that denies warnings. Lints that only generator bugs can trigger stay on, so the tests find them.
- One lint a comment can trigger, `text_direction_codepoint_in_comment`, can only be allowed for a whole crate, so comments have no bidirectional formatting characters instead (RS-002).
- Without `#[rustfmt::skip]`, `cargo fmt` would reformat the output's `mod.rs` with the crate's settings, and `--check` (CLI-005) would then report it out of date. Generated code isn't required to be formatted as rustfmt formats it.

## RS-002 Files and Modules

Given `--out src/schema` and a schema set with declarations in the root namespace and in `MyGame` and `MyGame.Sample`, the output directory contains:

```text
src/schema/
  mod.rs                    declares every module below
  bequadro.rs               the runtime
  bequadro_schema.rs        the fingerprint
  bequadro_root.rs          the root namespace's declarations
  my_game/mod.rs            namespace MyGame
  my_game/sample/mod.rs     namespace MyGame.Sample
```

and its `mod.rs` is:

```rust
// Code generated by Bequadro. DO NOT EDIT.

#[rustfmt::skip]
pub mod bequadro {
    //! The Bequadro runtime for Rust. [...]
    #![forbid(unsafe_code)]
    #![allow(dead_code, clippy::module_inception)]
    include!("bequadro.rs");
}

#[rustfmt::skip]
pub mod bequadro_schema { /* the same, including bequadro_schema.rs */ }

#[rustfmt::skip]
pub mod my_game {
    //! Namespace `MyGame`.
    #![forbid(unsafe_code)]
    #![allow(dead_code, missing_docs, /* and the other lints of RS-001 */)]
    include!("my_game/mod.rs");
}

#[rustfmt::skip]
mod _bq_root { /* the same, including bequadro_root.rs */ }

#[rustfmt::skip]
pub use self::_bq_root::*;
```

Acceptance criteria:

- The output directory is one module, whose file is `mod.rs`. A crate includes it with `mod schema;` in the parent module, or `#[path = "..."] mod schema;`, or makes it a crate's root with `[lib] path = "src/schema/mod.rs"` in `Cargo.toml`. A build script can write it into `OUT_DIR`, from where a crate includes it with `mod schema { include!(concat!(env!("OUT_DIR"), "/schema/mod.rs")); }`.
- No generated file has inner attributes or inner documentation, which `include!` rejects. Each module is declared inline in its parent's file, with its documentation and attributes, and includes its file with `include!` and a path relative to that file.
- Namespace `a.b.c` is the module `a::b::c`, in `a/b/c/mod.rs`, with each segment converted to snake_case (RS-003). Every namespace on the way has a `mod.rs`, so intermediate namespaces exist even without declarations. Each `mod.rs` declares the namespaces directly inside it, documented with their schema names, before its own declarations.
- The root namespace's declarations are in `bequadro_root.rs`, included in the private module `_bq_root`, whose public items the output's `mod.rs` re-exports with `pub use self::_bq_root::*;`. Without root declarations, there is no such file, module or re-export.
- Every item in the output's `mod.rs` is marked `#[rustfmt::skip]` (RS-001).
- The runtime is the module `bequadro`, in `bequadro.rs` (CLI-006). Its public API is the error types and the options types (RS-011). Everything else in it, which generated code uses, is visible only inside the output module (`pub(super)`), so a crate can't come to depend on it.
- The module `bequadro_schema`, in `bequadro_schema.rs`, holds the schema set's fingerprint as `pub const FINGERPRINT: &str` (SER-015). A schema set with no files has no fingerprint module, and the output's `mod.rs` declares only the runtime.
- Generated code refers to the runtime, and to declarations in other namespaces, by paths relative to its own module through `super` (`super::super::items::Weapon`), never through `crate`, so the output works wherever it is placed in a crate.
- Generated code refers to `std` items through absolute paths (`::core::fmt::Debug`, `::std::collections::HashMap`), except for the names that the API in generated modules writes unqualified: `Option`, `Result`, `Vec`, the primitive types, and `Rc`, which a module that uses it imports with `use ::std::rc::Rc;`. A module that uses the runtime imports it as `_bq`. Renaming keeps declarations and namespaces from taking any of these names (RS-003).
- A module declares the schema's declarations in declaration order, each followed by the trait implementations that are part of its API (`Default`, `PartialEq`, `Eq`, `Hash`, `From`, `TryFrom`) and its inherent methods. The trait implementations that write and parse them follow at the end, after a comment saying that they aren't part of the API.
- A run of `///` comments becomes a `///` comment on the item, field or variant. Renamed elements get the note of NAM-002.
- Comments are escaped so that rustdoc finds no code in them, which it would run as a doctest: a line that starts with a code fence (```` ``` ```` or `~~~`) has each of the fence's characters escaped with a backslash, and a line that starts with `>`, `[^` (as a footnote definition does, such as `[^1]:` or `[^a\]b]:`), a bullet (`-`, `+` or `*` followed by white space or nothing) or an ordered list marker (`1.` or `1)`) has a backslash before the `>`, the `[`, the bullet or the `.` or `)`. A block quote or list item could otherwise hold an indented code block, and a footnote definition a fence after its label. The bidirectional formatting characters U+202A to U+202E and U+2066 to U+2069, which rustc rejects in comments, are written as HTML character references, such as `&#x202E;`.

Design decisions:

- One module per namespace, like TypeScript and Python, so paths follow the schema: `schema::my_game::sample::Monster`.
- Every namespace is a directory with a `mod.rs`, rather than `a.rs` beside `a/`, so a namespace's file is always in the same place, whether or not it has namespaces inside it.
- Generating into `OUT_DIR` from a build script is how Rust code generators are usually used (`prost`, `bindgen`), so that generated code needn't be committed. `#[path]` can't name a file in `OUT_DIR`, because its value must be a literal, and modules declared with `mod a;` in an included file are looked for next to the file that includes it. So modules are declared inline and include their files, which works the same whether the output is in `src` or in `OUT_DIR`. One layout serves both, rather than an option for a single file, as `prost` writes it, so the output looks the same either way and there is one layout to test.
- The root namespace's declarations are in a file of their own, as Python's are in `bequadro_root.py`, because the output's `mod.rs` can't allow lints for them: it can't have inner attributes, and an attribute on an `include!` is ignored. The glob re-export can't be shadowed, because renaming keeps root declarations from colliding with the modules `mod.rs` declares (RS-003), and `_bq_root` starts with `_bq`.
- Each level of a namespace nests one more `include!`, so a namespace of more than about 120 segments exceeds rustc's default macro recursion limit of 128, and a crate that includes it needs a higher `#![recursion_limit]`. A file per level also makes the output's paths grow with the square of the depth, as Python's packages do. Structs nested more than about 120 deep, each holding the next as a field, exceed the same limit when rustc works out their layout, and need the same attribute. No real schema nests that deep.
- Relative paths, so generated code doesn't need to know where the crate puts it, as with Python's relative imports. Rust allows cycles between modules, so namespaces may refer to each other freely.
- Internals are `pub(super)` from the runtime, which makes them visible to the output module and everything inside it, and to nothing else.
- The codecs are trait implementations of runtime traits, so they add no names to a module's scope, and are last, so that people and coding agents reading a module find its API first.

## RS-003 Naming

Acceptance criteria:

- Table, struct, enum and union names, enum value names and union member labels are used as written.
- Namespace segments and table and struct field names become snake_case: an `_` is inserted before each ASCII uppercase letter that follows an ASCII lowercase letter or digit, or that follows an uppercase letter and is followed by a lowercase letter, and then every ASCII uppercase letter is lower-cased. Everything else is kept as written, underscores included. For example, `MyGame` becomes `my_game`, `parentIndex` becomes `parent_index`, `YAxis` becomes `y_axis`, `HTTPServer` becomes `http_server`, `x2Y` becomes `x2_y`, and `force_11`, `_1` and `__x` stay as written.
- A name that is a Rust keyword in edition 2024, strict or reserved, is written as a raw identifier, such as `r#type`, `r#match` or `r#gen`. Like C#'s `@class`, that isn't a rename: `r#type` is the identifier `type`. The keywords are `as`, `async`, `await`, `break`, `const`, `continue`, `dyn`, `else`, `enum`, `extern`, `false`, `fn`, `for`, `if`, `impl`, `in`, `let`, `loop`, `match`, `mod`, `move`, `mut`, `pub`, `ref`, `return`, `static`, `struct`, `trait`, `true`, `type`, `unsafe`, `use`, `where`, `while`, `abstract`, `become`, `box`, `do`, `final`, `gen`, `macro`, `override`, `priv`, `try`, `typeof`, `unsized`, `virtual` and `yield`. Weak keywords, such as `union`, `raw` and `safe`, are used as written.
- Names that Rust can't use as written are renamed (NAM-002). They are:
  - any name that is `self`, `Self`, `super` or `crate`, which can't be raw identifiers, and a field named `_`;
  - an enum value or union member labelled `Unknown`, which is the variant for values the schema doesn't define (RS-006, RS-007). It is renamed whether or not the enum or union has that variant, so adding or removing `bequadro_exhaustive` never renames a value;
  - a declaration or namespace segment named like a name the API writes unqualified (RS-002), after snake_case for a segment: `Option`, `Result`, `Vec`, `Rc`, or a primitive type (`bool`, `char`, `str`, `i8`, `i16`, `i32`, `i64`, `i128`, `isize`, `u8`, `u16`, `u32`, `u64`, `u128`, `usize`, `f16`, `f32`, `f64` or `f128`);
  - a declaration, namespace segment, enum value or union member label that starts with `_bq`, ignoring case, and doesn't end with `_`. Generated code names its internals that way, starting with the runtime's alias `_bq`, and binds values of enums and unions as `_bq_v` and the like, which a variant of the same name would make an error;
  - a top-level namespace named `bequadro`, `bequadro_schema` or `rustfmt`, ignoring case, and a declaration in the root namespace with one of those names. The first two are the runtime's and the fingerprint's modules. The output's `mod.rs` marks its items `#[rustfmt::skip]`, and a module or a re-exported declaration named `rustfmt` would shadow the tool's name, which is an error.
- A namespace's declarations and the namespaces directly inside it share one scope (NAM-002), because types and modules share Rust's type namespace. The later of the two by NAM-002's order is renamed: with `namespace a; table b {}` first, namespace `a.b` becomes the module `a::b_`, in `a/b_/mod.rs`, and so does `a.B`.
- Two namespaces that convert to the same snake_case segment collide, and the later is renamed: `my_game` after `MyGame` becomes `my_game_`. The declarations in it get NAM-002's note, "Schema name: `my_game.Monster`", which declarations in a namespace that was only converted to snake_case don't.
- Two fields that convert to the same snake_case name collide in the table's scope, and the later is renamed: `fooBar` after `foo_bar` becomes `foo_bar_`.
- Two namespaces whose directories are equal ignoring case are renamed at the first segment that differs (NAM-002).
- There are no derived names: Rust needs no input types (RS-004).

Design decisions:

- Declaration names are used as written, and namespaces and fields become snake_case, which is the Rust convention and what `flatc`'s Rust generator does. Schemas usually name types in PascalCase and fields in snake_case already, so most of those names come out unchanged. Namespaces are usually PascalCase, as in C#, but Rust modules are snake_case, which `use` statements, paths in code and rustdoc's index all show, so they are converted like fields rather than kept so that paths match the schema.
- A namespace named `mod` is the raw identifier `r#mod`, in `mod/mod.rs`. Its parent includes it by that path, so it can't be taken for the parent's own `mod.rs`, as rustc could if it looked for the module's file itself.
- Raw identifiers keep keywords as written, as `@` does in C#, rather than appending `_`, so a field named `type` is still `type` in code and in `Debug` output.
- Generated code can't collide with schema names in ways the rules above don't cover. Fields, methods and variants live in their own scopes, except that a variant shadows an associated item of the same name, so the codecs of unions name the trait's constant in full (`<Self as _bq::Union>::NAME`). Locals and parameters of generated functions are in the value namespace, which declarations don't enter, because tables and structs are structs with named fields and enums and unions are enums. A field can have the name of a local, such as `_bq_f0`, which the reader reads a field's value into, and a field initialized from the local of its own name is written in shorthand, which clippy requires. Everything else generated code names is written with an absolute path, a `_bq` prefix or one of the names above.
- The fixed variant `Unknown` claims its name first, as TypeScript's `unknown` kind does (TS-003), so a schema value named `Unknown` becomes `Unknown_`.

## RS-004 Tables

Given:

```fbs
table Monster { name: string; hp: short = 100; weapons: [Weapon]; equipped: Equipment; }
```

the module contains:

```rust
#[derive(Clone, Debug)]
pub struct Monster {
    pub name: Option<Rc<str>>,
    pub hp: i16,
    pub weapons: Option<Rc<[Rc<Weapon>]>>,
    pub equipped: Option<Equipment>,
}

impl Default for Monster { /* name: None, hp: 100, weapons: None, equipped: None */ }

impl Monster {
    pub fn write(&self) -> Result<Vec<u8>, _bq::FlatBufferWriteError>;
    pub fn write_with(&self, options: _bq::WriteOptions) -> Result<Vec<u8>, _bq::FlatBufferWriteError>;
    pub fn parse(buffer: &[u8]) -> Result<Rc<Monster>, _bq::FlatBufferDataError>;
    pub fn parse_with(buffer: &[u8], options: _bq::ParseOptions) -> Result<Rc<Monster>, _bq::FlatBufferDataError>;
}
```

and `PartialEq`, `Eq` and `Hash` by identity (RS-010). Code builds and edits tables like this:

```rust
let sword = Rc::new(Weapon { name: Some("Sword".into()), damage: 3 });
let orc = Rc::new(Monster {
    name: Some("Orc".into()),
    weapons: Some(Rc::from([sword.clone(), sword])),
    ..Default::default()
});
let hurt = Rc::new(Monster { hp: 50, ..Monster::clone(&orc) }); // shares the weapons with orc
```

Acceptance criteria:

- A table is a struct with one `pub` field per field of the schema, in declaration order, of the types of RS-009. It derives `Clone` and `Debug`.
- Wherever a table is referred to, in a field, a vector, a union or as the root, it is an `Rc` of the table: `Rc<Weapon>`. That includes tables with `bequadro_value_equality`, which are still never shared on write or parse (SER-003, SER-011).
- Tables are immutable once shared: no field has interior mutability (`Cell`, `RefCell` and the like), so nothing that more than one `Rc` refers to can be changed. A table is changed by building a new one, with the unchanged fields taken from a clone (`..Monster::clone(&orc)`), or with `Rc::make_mut`, which changes it in place when nothing else refers to it and otherwise changes a copy. Cloning a table copies its fields only: the tables, strings and vectors it refers to are shared by the copy. The copy is a new table, with an identity of its own: unless the table has value equality, it compares unequal to the original (`Monster::clone(&orc) != *orc`, RS-010, except for an empty table that isn't behind `Rc`), and a graph that holds both writes two tables.
- Field types:
  - A scalar or enum field is its type. An optional scalar (`= null`) is `Option<T>`.
  - A string, table, struct, union or vector field is `Option<...>`, unless it is `required`, a vector that defaults to empty (`= []`, SCH-010), or a string with a default, which are the type itself.
- `Default` is implemented when every field has a value without the caller giving one: scalar and enum fields get their schema default, or zero (`0`, `0.0`, `false`, the enum's value 0); optional scalars and other `Option`s get `None`; a vector that defaults to empty gets an empty `Rc<[T]>`; a string with a default gets it. A table with a `required` field doesn't implement `Default`, so a struct literal must give every field. With `--require-scalars-without-default`, neither does a table with a scalar or enum field that has no default in the schema.
- Every table has the inherent functions `write`, `write_with`, `parse` and `parse_with` (RS-011). Fields named like them don't clash with them, because fields and methods are in different scopes.

Design decisions:

- Immutability is the Rust target's one departure from the other targets' mutable objects (SER-010). Rust can share mutable data only through `Rc<RefCell<T>>`, which makes every access a runtime-checked borrow, and lets code create reference cycles, which `Rc` leaks and FlatBuffers can't write. With immutable tables behind `Rc`, sharing is free to read, a cycle can't be built (RS-011), and a table that is shared is safe to change by copy, as in persistent data structures.
- `Rc`, not `Arc`, because its reference counts aren't atomic, and most programs that parse a message use it on one thread. The cost is that parsed graphs are neither `Send` nor `Sync`: to pass a message to another thread, pass its bytes.
- Tables with value equality are behind `Rc` too, rather than plain values, so that a table can refer to itself through its fields without an infinitely large type, and so every table is used one way.
- Strings and vectors are `Rc<str>` and `Rc<[T]>`, not `String` and `Vec<T>`, so cloning a table to change a field is cheap whatever it holds, and parsing with `share_strings` can share strings (SER-011). They are immutable like everything else, and `"text".into()`, `Rc::from([a, b])` and `vec.into()` build them.
- `Option` only where the wire format allows absence. A `required` field can't be `None`, so writing can't fail for its absence (SER-004), and a vector or string with a default can't be either.
- Struct literals are how Rust code builds plain data, and `..Default::default()` leaves fields at their defaults. Rust has no way yet to give some fields defaults and not others: when default field values (`field: T = value`, RFC 3681) are stable, tables with required fields can use them instead of having no `Default`.
- Tables aren't `#[non_exhaustive]`: the attribute has no effect inside the crate that defines a type, and generated code always is in the consumer's crate.

## RS-005 Structs

Acceptance criteria:

- A struct is a Rust struct with one `pub` field per field, in declaration order. It derives `Clone`, `Copy`, `Debug` and `Default`, which is zero for every field, the enum's value 0 for an enum field, and a zero struct for a nested struct.
- It implements `PartialEq`, `Eq` and `Hash` by value (RS-010).
- A struct field of a table is `S`, or `Option<S>` unless it is `required`. Structs are values: assigning one copies it, so the same value in two places is two values, and writing writes each occurrence (SER-003).

Design decisions:

- Struct fields are scalars, enums and structs, so every struct can be `Copy`, like a C# struct (API-004).
- An enum field of a struct always has a zero: BQ2026 rejects an exhaustive enum without 0 there, and every other enum can hold 0 (RS-006).

## RS-006 Enums

Given `enum Color : ubyte { Red, Green = 3 }`, the module contains:

```rust
#[derive(Clone, Copy, Debug, Default)]
pub enum Color {
    #[default]
    Red,
    Green,
    Unknown(u8),
}

impl From<u8> for Color { /* 0 => Red, 3 => Green, v => Unknown(v) */ }
impl From<Color> for u8 { /* Red => 0, Green => 3, Unknown(v) => v */ }
```

and `PartialEq`, `Eq` and `Hash` by value. Given `enum Level : short (bequadro_exhaustive) { Low = -1, Off, High = 4 }`:

```rust
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Hash)]
pub enum Level {
    Low,
    #[default]
    Off,
    High,
}

impl TryFrom<i16> for Level { type Error = i16; /* -1 => Low, 0 => Off, 4 => High, v => Err(v) */ }
impl From<Level> for i16 { /* Low => -1, Off => 0, High => 4 */ }
```

Acceptance criteria:

- An enum is a Rust `enum` with one unit variant per value, in declaration order, converted to and from the underlying type with `From` and `TryFrom` as above.
- Without `bequadro_exhaustive`, it has a last variant `Unknown(T)`, where `T` is the underlying type, which holds a value the schema doesn't define. Parsing such a value isn't an error (SER-009): it parses as `Unknown`. `From<T>` maps every defined value to its named variant, and only undefined ones to `Unknown`. Code that matches on the enum needs an `Unknown` arm, which handles values added by newer schemas.
- `Unknown` holding a defined value, which only code can build, is written as that value, and is equal to the named variant and hashes like it (RS-010). Parsing never produces one.
- With `bequadro_exhaustive` (SCH-007), there is no `Unknown` variant, and the conversion from the underlying type is `TryFrom`, whose error is the value. Parsing a value the enum doesn't define returns `FlatBufferDataError` (SER-009). Writing can't produce one, because the type has no way to hold it. A `match` over every variant needs no fallback arm.
- `Default` is the variant whose value is 0. An enum without one has `Unknown(0)` as its default, and an exhaustive enum without one has no `Default`. A table field without a schema default needs the enum to have 0 anyway (BQ2014).

Design decisions:

- A Rust `enum` gives `match` exhaustiveness checking, which is the reason to use one. `Unknown` keeps FlatBuffers' tolerance for values from newer schemas visible in the type, so code has to decide what to do with them, and `bequadro_exhaustive` removes it where the schema promises there are none (SCH-007).
- `From` and `TryFrom` rather than inherent methods, so no value name is reserved for a method, and conversions read as they do for any Rust type: `u8::from(color)`, `Level::try_from(v)`.
- Equality by value, so a value from a newer schema and the same value once the schema defines it compare equal.

## RS-007 Unions

Given `union Equipment { Weapon, Armor: Shield }`, where `Weapon` is a table and `Shield` a struct, the module contains:

```rust
#[derive(Clone, Debug, PartialEq, Eq, Hash)]
pub enum Equipment {
    Weapon(Rc<Weapon>),
    Armor(Shield),
    Unknown(u8),
}

impl From<Rc<Weapon>> for Equipment { /* Equipment::Weapon */ }
impl From<Shield> for Equipment { /* Equipment::Armor */ }
```

Acceptance criteria:

- A union is a Rust `enum` with one variant per member, named by its label, in declaration order, holding `Rc<T>` for a table member and `S` for a struct member. Each member type converts into the union with `From`, which member types being unique allows (BQ4002).
- The `Unknown(u8)` variant holds a discriminator the schema doesn't define, and is left out for a union declared with `bequadro_exhaustive`. Writing it returns `FlatBufferWriteError` (SER-004), and so does writing `Unknown` with a discriminator of 0 or of a member, which code can build but parsing never produces.
- `NONE` is `None`:
  - A union field that isn't `required` is `Option<Equipment>`. That includes unions declared with `bequadro_exclude_none`, where an absent field is still valid.
  - A `required` union field is `Equipment`.
  - A vector of unions is `Rc<[Option<Equipment>]>`, or `Rc<[Equipment]>` for a union declared with `bequadro_exclude_none`.
- A `match` on the union checks exhaustiveness, `None` included when the field is an `Option`.
- Unions implement `PartialEq`, `Eq` and `Hash` (RS-010).

Design decisions:

- A Rust `enum` is the native tagged union, so the variant is the member's label, as in TypeScript's `kind` (TS-007), and its value is the member itself.
- `NONE` is `Option::None`, as absent fields are, so a union field reads like any other optional field, and a required one can't be `NONE` at all, which makes the write error of SER-004 for it impossible.

## RS-008 Vectors and Strings

Acceptance criteria:

- A vector of `T` is `Rc<[T]>`, with tables as `Rc<Table>` and strings as `Rc<str>`. A vector of `ubyte` is `Rc<[u8]>`. A string is `Rc<str>`.
- Parsed vectors and strings are new allocations that don't refer to the input buffer (SER-010). Each reference to a vector parses as its own `Rc`, and so does each reference to a string unless `share_strings` is on (SER-011).
- An absent vector that defaults to empty (SCH-010) parses as an empty `Rc<[T]>`, and an empty one isn't written (SER-004). An absent string with a default parses as the default, and one equal to it, byte for byte, isn't written.
- Strings are written as their UTF-8 bytes. Parsing decodes invalid UTF-8 with U+FFFD for each maximal invalid subsequence, as `String::from_utf8_lossy` does and as the other runtimes do (SER-008), and keeps a leading U+FEFF as part of the string.

Design decisions:

- Vectors aren't shared on parse, though they are immutable in Rust and sharing them would be safe, so that a buffer parses to the same allocations in every runtime (SER-009). Sharing them could be an option later.
- A Rust `str` is always valid UTF-8, so the writer has no surrogates to handle, unlike TypeScript and Python (TS-011, PY-011).

## RS-009 Type Mapping

| Schema type | Rust type |
| --- | --- |
| `bool` | `bool` |
| `byte`, `ubyte` (`int8`, `uint8`) | `i8`, `u8` |
| `short`, `ushort` (`int16`, `uint16`) | `i16`, `u16` |
| `int`, `uint` (`int32`, `uint32`) | `i32`, `u32` |
| `long`, `ulong` (`int64`, `uint64`) | `i64`, `u64` |
| `float`, `double` (`float32`, `float64`) | `f32`, `f64` |
| `string` | `Rc<str>` |
| enum `E` | `E` |
| struct `S` | `S` |
| table `T` | `Rc<T>` |
| union `U` | `U` |
| `[X]` | `Rc<[X]>` |

Optionality follows RS-004 and RS-007.

## RS-010 Equality and Hashing

Acceptance criteria:

- A table without `bequadro_value_equality` implements `PartialEq`, `Eq` and `Hash` by its address, so `Rc<T>`, which compares and hashes what it points to, compares by identity: `a == b` is `Rc::ptr_eq(&a, &b)`. Parsed tables can therefore key a `HashMap` or `HashSet` by identity (SER-011), and the map keeps them alive.
- Structs, enums, unions and tables declared with `bequadro_value_equality` implement `PartialEq`, `Eq` and `Hash` by value, following API-004, API-005 and API-006:
  - floats are equal when `a == b` or both are NaN, so NaN equals NaN and `0.0` equals `-0.0`. Hashing treats every NaN as one value and `-0.0` as `0.0`, so equal values hash equally;
  - integers, booleans and enums compare as values; strings compare by their bytes;
  - vectors are equal when both are `None`, or when they have the same length and equal elements. `None` isn't equal to an empty vector;
  - a struct field compares by value; a table field compares by that table's equality, which is by identity unless the table has value equality;
  - unions are equal when both are `None`, or are the same variant with equal values. Two `Unknown` variants are equal when their discriminators are.
- Tables with value equality are hashable, unlike in Python (PY-010), because they can't change while they are keys.
- No `PartialOrd` or `Ord` is implemented.

Design decisions:

- Identity equality through `PartialEq` on the table type, rather than a wrapper type, so `==` means the same as in C# and Python, union and value-equality code compares every table field with `==`, and `Rc<T>` works as a key with no ceremony. Comparing two tables that aren't behind `Rc`, such as two locals, compares their addresses, which is only equal for the same value, except for a table with no fields: it takes no memory, so two owned ones can have the same address. Behind `Rc`, each has an allocation of its own. For the same reason, an owned table isn't a usable key: a `HashSet<T>` or `HashMap<T, V>` moves its keys after hashing them, which changes their addresses, so they aren't found again. Keys are `Rc<T>`, whose tables don't move.
- `Eq` and `Hash` are sound because NaN equals NaN, which makes equality reflexive.
- Equality and hashing recurse through the fields, so comparing graphs with value equality deeper than the stack allows overflows it, as in C#. Parsed graphs are at most 64 levels deep (SER-009).

## RS-011 Serialization

Acceptance criteria:

- `write(&self)` serializes the table as the root and returns a new `Vec<u8>` holding exactly the buffer. `parse(buffer: &[u8])` parses a buffer whose root is the table, at any address and of any length, and returns `Rc<Self>`. `write_with` and `parse_with` take `WriteOptions` and `ParseOptions`, plain `Copy` structs with a `pub share_strings: bool`, defaulting to `false`, that turn on string sharing (SER-003, SER-011). `write` and `parse` use the defaults.
- The runtime exports `FlatBufferWriteError` and `FlatBufferDataError`. Each holds its message, returned by `message()` and by `Display`, and implements `Debug`, `Clone`, `PartialEq`, `Eq` and `std::error::Error`.
- The runtime meets SER-002 to SER-013, with these substitutions:
  - `InvalidDataException` is `FlatBufferDataError`, and `InvalidOperationException` is `FlatBufferWriteError`, returned as `Err`. Messages are the same as in the other runtimes.
  - `null` is `None`. The write errors for a `None` that the field's type doesn't allow can't happen, because the types don't allow it.
  - Identity is the address of a table, which `Rc` keeps fixed: one table is written once, and one table position parses as one `Rc`, except for tables with value equality, which aren't shared (SER-003, SER-011).
  - A cycle of tables can't be built, because tables are immutable and refer to each other only through `Rc` (RS-004), so the writer needs no check for one. The nesting limit (SER-003) still applies.
  - Every uoffset points at or after its own position, which is after the start of the table that holds it, so no path through a buffer reaches the table it started from, even in a malformed buffer. The reader builds each table once its fields are read, and needs no instance of a table that is still being read (SER-011).
  - The size limit of SER-012 is the same number, 2,147,483,591 bytes, on 32-bit and 64-bit targets. The writer grows its buffer with `try_reserve`, so a buffer that can't be allocated below the limit, as can happen on `wasm32`, returns `FlatBufferWriteError` rather than aborting.
  - The returned `Vec<u8>` has no particular alignment in memory. Readers accept a buffer at any address (SER-002), and SER-007's alignment of the address is C# only.
- No input to `parse` and no graph given to `write` makes them panic, in debug or release builds: no index out of bounds, no `unwrap` of a malformed value, and no arithmetic overflow, which debug builds check. A vector whose elements can't be allocated returns `FlatBufferDataError`, and a vector of tables, strings or unions with more elements than the size limit could hold, at 4 bytes each or 5 for a union, returns `FlatBufferWriteError` before anything is allocated for it. Running out of memory otherwise aborts, as any Rust allocation does.
- Dropping a parsed graph can overflow the stack, which aborts the process. The nesting limit bounds how deep `parse` recurses, but not how long a chain of tables referring to each other can be: a vector can hold tables that each refer to the one before, each of which is already parsed when the next refers to it. Dropping the last one drops the chain recursively, as dropping any chain of `Rc`s does. A parse that fails doesn't: the reader releases the tables it read in the reverse of the order it read them, so each is released after every table that refers to it, and returns the error. A buffer of 1.2 MB holding 100,000 such tables overflows a 2 MiB stack. Code that parses untrusted buffers runs `parse`, and drops what it returns, on a thread with a stack large enough for the buffers it accepts, or limits their size.
- Writing and parsing tables nested 64 levels deep, the limit (SER-003, SER-009), fits in a 1 MiB stack, the default main-thread stack of `wasm32` targets, in debug and release builds. Each level takes a fixed amount of stack plus a small multiple of the size of its table's Rust struct, so the limit holds for tables up to the sizes the tests check: a chain of 64 tables with a hundred fields of every kind, and one table holding the largest struct there can be, of 65,520 bytes (SCH-006). A chain of 64 tables that each hold a struct of more than a few KB, or a hundred such fields, needs more stack than that. So does a chain through unions or union vectors with such a struct as a member, even when the elements on the chain are tables: a union value is as large as its largest member, and a debug build keeps several such values on the stack per level, over 256 KB for a union of the largest struct on `wasm32`. Holding struct members of unions on the heap would bound that, at the cost of an allocation per element, so it is documented instead.
- NaN values are written with exactly their bits, so parsing then writing keeps any NaN's sign and payload, as in C#. `f32::NAN` and `f64::NAN` have the sign bit clear, while .NET's `double.NaN` has it set, so a NaN Rust creates is written with different bits from one C# creates (SER-005).
- Values are little-endian on every platform.
- Two output directories in one crate have separate runtimes and types. A table of one can't be written by the other: the types differ, so it doesn't compile.

Design decisions:

- Inherent functions on each table, not runtime functions generic over a trait, so they need no import, and `orc.write()` works through `Rc` by auto-deref. Fields named `write` or `parse` don't clash with them (RS-004).
- `parse` returns `Rc<Self>`, so the root is used like any other table, even if it has value equality.
- Options are structs rather than parameters, so a later option doesn't change every call, and `write` and `parse` keep the common case short.
- The writer is a port of the C# writer, like the TypeScript and Python ones, so the four produce identical bytes (SER-005), which the cross-language tests check (QUA-003).
- `try_reserve` for the writer's buffer, because on `wasm32` the address space is 4 GiB and a buffer near the size limit, plus the copy `write` returns, may not fit. Parsing allocates at most a small multiple of the buffer's size for anything but the copies SER-009 describes and vectors of unions with a struct member, so it uses ordinary allocation except for vectors. A union holds its struct members inline, as in C#, so it is as large as its largest one, up to 65,520 bytes (SCH-006), while each element of its vector takes 5 bytes in the buffer: a buffer of 200 KB can describe a vector of gigabytes. Each vector reserves its elements with `try_reserve_exact`, so one that can't be allocated, as on `wasm32`, where `Vec::with_capacity` would panic, is an error. The copy into its `Rc` can still run out of memory.
- No panics, because a panic in a parser of untrusted input is a denial of service, and in `wasm32-unknown-unknown` it is an abort that takes the whole module down.
- Dropping long chains is documented rather than prevented for now. Dropping without recursion would need a `Drop` implementation on tables, which would make struct update syntax (`..Monster::clone(&orc)`), the way tables are edited, an error. Bounding the depth of chains through shared tables in every runtime's reader and writer, as nesting is bounded, would prevent it, and may be done later: it changes SER-003 and SER-009 for every runtime, and rejects buffers from other writers with such chains.
- The stack limit is checked on `wasm32`, which has the smallest default stack of the supported targets. Native main threads have 8 MiB, but other threads have 2 MiB by default.
- Structs are written from a reference and parsed into a value already in place, rather than passed and returned by value, so a large struct is on the stack about once rather than once for each function it passes through. Debug builds don't optimize those copies away.
