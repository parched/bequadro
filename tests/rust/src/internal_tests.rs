//! QUA-003: tests that need the runtime's internals, which are visible only inside the generated module. build.py
//! includes this module in a copy of the generated module.

// SER-005: the writer starts with 1024 bytes, so most fixtures never make it grow. Starting from every smaller capacity
// makes each allocation in turn be the one that grows the buffer, which must not change the bytes.

use super::bequadro::{self, ParseOptions, Table, WriteOptions};
use super::bequadro_::tests::{defaults, equality, evolution, exhaustive, kitchen, limits, shapes};
use crate::fixtures;

fn every_capacity<T: Table>(fixture: &fixtures::Fixture) {
    let share_strings = fixture.share_strings;
    let expected = fixture.expected();
    let value = bequadro::parse::<T>(&fixture.input(), ParseOptions { share_strings }).expect("the fixture parses");
    for capacity in 0..=expected.len() {
        let actual = bequadro::write_with_capacity(&*value, WriteOptions { share_strings }, capacity);
        assert_eq!(actual.as_deref(), Ok(&expected[..]), "{} starting with {capacity} bytes", fixture.name);
    }
}

#[test]
fn rewriting_a_fixture_gives_the_bytes_csharp_writes_whenever_the_buffer_grows() {
    let mut tested = 0;
    for fixture in fixtures::manifest() {
        if fixture.expected().len() > 2048 {
            continue;
        }

        tested += 1;
        match fixture.root.as_str() {
            "Bequadro.Tests.Kitchen.Sink" => every_capacity::<kitchen::Sink>(&fixture),
            "Bequadro.Tests.Kitchen.Graph" => every_capacity::<kitchen::Graph>(&fixture),
            "Bequadro.Tests.Kitchen.Node" => every_capacity::<kitchen::Node>(&fixture),
            "Bequadro.Tests.Equality.Measure" => every_capacity::<equality::Measure>(&fixture),
            "Bequadro.Tests.Limits.LargestHolder" => every_capacity::<limits::LargestHolder>(&fixture),
            "Bequadro.Tests.Evolution.After" => every_capacity::<evolution::After>(&fixture),
            "Bequadro.Tests.Defaults.Defaulted" => every_capacity::<defaults::Defaulted>(&fixture),
            "Bequadro.Tests.Exhaustive.Gauge" => every_capacity::<exhaustive::Gauge>(&fixture),
            other => panic!("no table for the root {other}"),
        }
    }

    assert!(tested > 0);
}

// Parse errors (SER-009), with buffers built from the writer's primitives, as the C# tests build them with the official
// builder

use super::bequadro::{FlatBufferDataError, Writer};
use super::bequadro_::tests::shapes::{ExhaustiveShape, Holder, Marker, NoNoneShape, Shape};
use std::rc::Rc;

fn writer() -> Writer<'static> {
    Writer::new(false, 0).unwrap()
}

/// A table with no fields.
fn leaf(writer: &mut Writer<'_>) -> usize {
    writer.start_table(0);
    writer.end_table("test").unwrap()
}

fn message<T>(result: Result<T, FlatBufferDataError>) -> String {
    match result {
        Ok(_) => panic!("the buffer parsed"),
        Err(error) => error.message().to_string(),
    }
}

#[test]
fn a_missing_required_field_is_an_error_naming_it() {
    let mut writer = writer();
    let root = leaf(&mut writer);
    let data = writer.finish(root).unwrap();
    assert_eq!(
        message(bequadro::parse::<shapes::Circle>(&data, ParseOptions::default())),
        "The buffer is malformed: required field 'center' of table 'Bequadro.Tests.Shapes.Circle' is missing."
    );
}

#[test]
fn a_table_position_read_as_two_tables_is_an_error() {
    // Graph's nodes and lines both refer to one table, which can't be both a Node and a Line
    let mut writer = writer();
    let table = leaf(&mut writer);
    let nodes = writer.write_offset_vector(&[table]).unwrap();
    let lines = writer.write_offset_vector(&[table]).unwrap();
    writer.start_table(3);
    writer.add_offset(0, nodes).unwrap();
    writer.add_offset(1, lines).unwrap();
    let root = writer.end_table("test").unwrap();
    let data = writer.finish(root).unwrap();
    let error = message(bequadro::parse::<kitchen::Graph>(&data, ParseOptions::default()));
    assert!(
        error.ends_with("is read as both 'Bequadro.Tests.Kitchen.Node' and 'Bequadro.Tests.Kitchen.Line'."),
        "{error}"
    );
}

#[test]
fn a_table_position_read_as_a_table_with_value_equality_and_another_reads_as_both() {
    // Measure's unit and source both refer to one table, whose first field is Unit's symbol and Source's name. Unit has
    // value equality, so it isn't in the identity map, and only tables in it are checked
    let mut writer = writer();
    let text = writer.write_string("m").unwrap();
    writer.start_table(1);
    writer.add_offset(0, text).unwrap();
    let table = writer.end_table("test").unwrap();
    writer.start_table(7);
    writer.add_offset(5, table).unwrap();
    writer.add_offset(6, table).unwrap();
    let root = writer.end_table("test").unwrap();
    let parsed = bequadro::parse::<equality::Measure>(&writer.finish(root).unwrap(), ParseOptions::default()).unwrap();
    assert_eq!(&*parsed.unit.as_ref().unwrap().symbol, "m");
    assert_eq!(parsed.source.as_ref().unwrap().name.as_deref(), Some("m"));
}

#[test]
fn a_table_with_value_equality_referred_to_twice_parses_as_separate_rcs() {
    // The root's next and both of its links point at one table
    let mut writer = writer();
    let table = leaf(&mut writer);
    let links = writer.write_offset_vector(&[table, table]).unwrap();
    writer.start_table(2);
    writer.add_offset(0, table).unwrap();
    writer.add_offset(1, links).unwrap();
    let root = writer.end_table("test").unwrap();
    let parsed = bequadro::parse::<equality::Link>(&writer.finish(root).unwrap(), ParseOptions::default()).unwrap();
    let links = parsed.links.as_ref().unwrap();
    let every = [parsed.next.as_ref().unwrap(), &links[0], &links[1]];
    assert!(every.iter().all(|link| ***link == equality::Link::default()));
    assert!(!Rc::ptr_eq(every[0], every[1]) && !Rc::ptr_eq(every[1], every[2]) && !Rc::ptr_eq(every[0], every[2]));
}

#[test]
fn every_uoffset_referring_to_one_table_with_value_equality_parses_within_the_limit() {
    // 1,000 uoffsets to one table, which parse into 1,001 tables from a buffer of about 4,030 bytes: close to the limit
    // of one per 4 bytes, which only uoffsets read more than once can exceed
    let mut writer = writer();
    let table = leaf(&mut writer);
    let links = writer.write_offset_vector(&[table; 1000]).unwrap();
    writer.start_table(2);
    writer.add_offset(1, links).unwrap();
    let root = writer.end_table("test").unwrap();
    let parsed = bequadro::parse::<equality::Link>(&writer.finish(root).unwrap(), ParseOptions::default()).unwrap();
    assert_eq!(parsed.links.as_ref().unwrap().len(), 1000);
}

const TOO_DEEP: &str = "The buffer exceeds the maximum table nesting depth of 64.";

#[test]
fn a_table_with_value_equality_read_again_near_the_nesting_limit_counts_again() {
    // The root's links point at one table directly and through a chain, which reaches it at level 64, where it is read
    // again, so its table is at level 65
    let mut writer = writer();
    let table = leaf(&mut writer);
    writer.start_table(1);
    writer.add_offset(0, table).unwrap();
    let shared = writer.end_table("test").unwrap();
    let mut chain = shared;
    for _ in 0..62 {
        writer.start_table(1);
        writer.add_offset(0, chain).unwrap();
        chain = writer.end_table("test").unwrap();
    }
    let links = writer.write_offset_vector(&[shared, chain]).unwrap();
    writer.start_table(2);
    writer.add_offset(1, links).unwrap();
    let root = writer.end_table("test").unwrap();
    let data = writer.finish(root).unwrap();
    assert_eq!(message(bequadro::parse::<equality::Link>(&data, ParseOptions::default())), TOO_DEEP);
}

#[test]
fn tables_with_value_equality_referred_to_exponentially_are_an_error() {
    // Each level refers to the level below three times, so the 30 levels would parse into 3^29 tables
    let mut writer = writer();
    let mut current = leaf(&mut writer);
    for _ in 1..30 {
        let links = writer.write_offset_vector(&[current, current]).unwrap();
        writer.start_table(2);
        writer.add_offset(0, current).unwrap();
        writer.add_offset(1, links).unwrap();
        current = writer.end_table("test").unwrap();
    }
    let data = writer.finish(current).unwrap();
    assert_eq!(
        message(bequadro::parse::<equality::Link>(&data, ParseOptions::default())),
        "The buffer refers to tables with value equality more than once per 4 bytes of buffer, so it would parse into \
         too many tables."
    );
}

/// A buffer of Node tables nested levels deep through self, built without the writer's depth limit.
fn nested_tables(levels: usize) -> Vec<u8> {
    let mut writer = writer();
    let mut current = leaf(&mut writer);
    for _ in 1..levels {
        writer.start_table(3);
        writer.add_offset(2, current).unwrap();
        current = writer.end_table("test").unwrap();
    }
    writer.finish(current).unwrap()
}

#[test]
fn tables_nested_64_levels_deep_the_limit_parse_and_deeper_ones_are_an_error() {
    let mut node = Some(bequadro::parse::<kitchen::Node>(&nested_tables(64), ParseOptions::default()).unwrap());
    let mut depth = 0;
    while let Some(n) = node {
        depth += 1;
        node = n.self_.clone();
    }
    assert_eq!(depth, 64);
    for levels in [65, 1100] {
        let data = nested_tables(levels);
        assert_eq!(message(bequadro::parse::<kitchen::Node>(&data, ParseOptions::default())), TOO_DEEP);
    }
}

#[test]
fn a_parse_that_fails_after_reading_a_long_chain_of_tables_returns_the_error() {
    // The graph's nodes list a chain 100,000 tables long, each referring to the one before through self, so each is read
    // one level deep. Then its required lines are missing, and the reader drops the only references to the chain
    let mut writer = writer();
    let mut nodes = vec![leaf(&mut writer)];
    for _ in 1..100_000 {
        writer.start_table(3);
        writer.add_offset(2, *nodes.last().unwrap()).unwrap();
        nodes.push(writer.end_table("test").unwrap());
    }
    let nodes = writer.write_offset_vector(&nodes).unwrap();
    writer.start_table(1);
    writer.add_offset(0, nodes).unwrap();
    let root = writer.end_table("test").unwrap();
    let data = writer.finish(root).unwrap();
    assert_eq!(
        message(bequadro::parse::<kitchen::Graph>(&data, ParseOptions::default())),
        "The buffer is malformed: required field 'lines' of table 'Bequadro.Tests.Kitchen.Graph' is missing."
    );
}

// Discriminators of Marker in each union of Holder
const MARKER: u8 = 3;
const STRICT_MARKER: u8 = 2;
const NO_NONE_MARKER: u8 = 2;
const EXHAUSTIVE_MARKER: u8 = 2;

/// The union fields of a Holder buffer, as the C# tests' HolderBuffer builds it: every union value is a Marker with
/// id 1, or no value (offset 0) for discriminator 0, so discriminators the schema doesn't define can be written. A
/// field with discriminator 0 is left out.
struct HolderBuffer {
    required_shape_type: u8,
    required_strict_type: u8,
    shape_types: Option<Vec<u8>>,
    strict_types: Option<Vec<u8>>,
    no_none_type: u8,
    no_none_types: Option<Vec<u8>>,
    exhaustive_type: u8,
    exhaustive_types: Option<Vec<u8>>,
    shape_type_without_value: u8,
    shape_value_without_type: bool,
}

impl Default for HolderBuffer {
    fn default() -> Self {
        Self {
            required_shape_type: MARKER,
            required_strict_type: STRICT_MARKER,
            shape_types: None,
            strict_types: None,
            no_none_type: 0,
            no_none_types: None,
            exhaustive_type: 0,
            exhaustive_types: None,
            shape_type_without_value: 0,
            shape_value_without_type: false,
        }
    }
}

impl HolderBuffer {
    fn build(&self) -> Vec<u8> {
        let mut writer = writer();
        let marker = |writer: &mut Writer<'_>, discriminator: u8| {
            if discriminator == 0 { 0 } else { writer.write_struct(&Marker { id: 1 }).unwrap() }
        };
        let fields = [
            (2, self.required_shape_type),
            (8, self.required_strict_type),
            (12, self.no_none_type),
            (16, self.exhaustive_type),
        ]
        .map(|(slot, discriminator)| (slot, discriminator, marker(&mut writer, discriminator)));
        let mut vectors = Vec::new();
        for (slot, types) in
            [(4, &self.shape_types), (10, &self.strict_types), (14, &self.no_none_types), (18, &self.exhaustive_types)]
        {
            if let Some(types) = types {
                let values: Vec<usize> = types.iter().map(|&t| marker(&mut writer, t)).collect();
                let values = writer.write_offset_vector(&values).unwrap();
                vectors.push((slot, writer.write_bytes(types).unwrap(), values));
            }
        }
        let shape_value = if self.shape_value_without_type { marker(&mut writer, MARKER) } else { 0 };
        writer.start_table(20);
        if shape_value != 0 {
            writer.add_offset(1, shape_value).unwrap();
        }
        if self.shape_type_without_value != 0 {
            writer.add_inline(0, &self.shape_type_without_value).unwrap();
        }
        for (slot, discriminator, offset) in fields {
            if discriminator != 0 {
                writer.add_inline(slot, &discriminator).unwrap();
                writer.add_offset(slot + 1, offset).unwrap();
            }
        }
        for (slot, types, values) in vectors {
            writer.add_offset(slot, types).unwrap();
            writer.add_offset(slot + 1, values).unwrap();
        }
        let root = writer.end_table("test").unwrap();
        writer.finish(root).unwrap()
    }

    fn parse(&self) -> Result<Rc<Holder>, FlatBufferDataError> {
        bequadro::parse::<Holder>(&self.build(), ParseOptions::default())
    }
}

const ONE: Marker = Marker { id: 1 };

#[test]
fn the_holder_buffer_reads_as_markers() {
    let parsed = HolderBuffer::default().parse().unwrap();
    assert_eq!(parsed.required_shape, Shape::Marker(ONE));
    assert_eq!(parsed.required_strict, shapes::StrictShape::Marker(ONE));
}

#[test]
fn a_union_field_with_only_its_discriminator_or_its_value_parses_as_none() {
    for buffer in [
        HolderBuffer { shape_type_without_value: MARKER, ..Default::default() },
        HolderBuffer { shape_value_without_type: true, ..Default::default() },
    ] {
        let holder = buffer.parse().unwrap();
        assert_eq!(holder.shape, None);
        assert_eq!(holder.required_shape, Shape::Marker(ONE));
    }
}

#[test]
fn a_required_union_that_is_absent_is_an_error() {
    let error = message(HolderBuffer { required_shape_type: 0, ..Default::default() }.parse());
    assert_eq!(
        error,
        "The buffer is malformed: required field 'required_shape' of table 'Bequadro.Tests.Shapes.Holder' is missing."
    );
}

#[test]
fn unknown_discriminators_in_an_exclude_none_only_union_read_as_unknown() {
    let holder =
        HolderBuffer { no_none_type: 200, no_none_types: Some(vec![201, NO_NONE_MARKER]), ..Default::default() }
            .parse()
            .unwrap();
    assert_eq!(holder.no_none, Some(NoNoneShape::Unknown(200)));
    assert_eq!(holder.no_nones.as_deref(), Some(&[NoNoneShape::Unknown(201), NoNoneShape::Marker(ONE)][..]));
}

#[test]
fn a_none_element_in_an_exclude_none_only_union_vector_is_an_error() {
    let error = message(HolderBuffer { no_none_types: Some(vec![NO_NONE_MARKER, 0]), ..Default::default() }.parse());
    assert_eq!(
        error,
        "The buffer contains a NONE element in a vector of union 'Bequadro.Tests.Shapes.NoNoneShape', which is \
         declared with bequadro_exclude_none."
    );
}

#[test]
fn an_unknown_discriminator_in_an_exhaustive_only_union_is_an_error() {
    for buffer in [
        HolderBuffer { exhaustive_types: Some(vec![EXHAUSTIVE_MARKER, 200]), ..Default::default() },
        HolderBuffer { exhaustive_type: 200, ..Default::default() },
    ] {
        assert_eq!(
            message(buffer.parse()),
            "The buffer contains an unknown discriminator 200 for union 'Bequadro.Tests.Shapes.ExhaustiveShape'."
        );
    }
}

#[test]
fn a_none_element_in_an_exhaustive_only_union_vector_reads_as_none() {
    let holder = HolderBuffer { exhaustive_types: Some(vec![0, EXHAUSTIVE_MARKER]), ..Default::default() }.parse();
    assert_eq!(holder.unwrap().exhaustives.as_deref(), Some(&[None, Some(ExhaustiveShape::Marker(ONE))][..]));
}

#[test]
fn a_union_vector_whose_discriminators_and_values_differ_in_length_is_an_error() {
    let mut writer = writer();
    let types = writer.write_bytes(&[MARKER, MARKER]).unwrap();
    let marker = writer.write_struct(&ONE).unwrap();
    let values = writer.write_offset_vector(&[marker]).unwrap();
    let required = writer.write_struct(&ONE).unwrap();
    let strict = writer.write_struct(&ONE).unwrap();
    writer.start_table(20);
    writer.add_inline(2, &MARKER).unwrap();
    writer.add_offset(3, required).unwrap();
    writer.add_inline(8, &STRICT_MARKER).unwrap();
    writer.add_offset(9, strict).unwrap();
    writer.add_offset(4, types).unwrap();
    writer.add_offset(5, values).unwrap();
    let root = writer.end_table("test").unwrap();
    let data = writer.finish(root).unwrap();
    assert!(bequadro::parse::<Holder>(&data, ParseOptions::default()).is_err());
}

/// SER-012: the writer checks the size before it copies anything, so the zeroed pages of this vector are never
/// touched. 32-bit targets may not have the address space for it.
#[cfg(target_pointer_width = "64")]
#[test]
fn a_buffer_larger_than_the_limit_is_an_error_before_it_is_built() {
    let bytes = vec![0u8; 2_147_483_591];
    let mut writer = writer();
    let error = writer.write_bytes(&bytes).unwrap_err();
    assert_eq!(error.message(), "The serialized buffer would exceed the maximum size of 2147483591 bytes.");
}

/// RS-011: a union is as large as its largest struct member, 65,520 bytes here, and a NONE element takes 5 bytes in
/// the buffer, so this buffer of about 200 KB describes a vector of more than `isize::MAX` bytes on 32-bit targets,
/// where `Vec::with_capacity` would panic. On 64-bit targets it would allocate gigabytes.
#[cfg(target_pointer_width = "32")]
#[test]
fn a_vector_too_large_to_allocate_is_an_error() {
    use super::rs_large::{LargeUnion, LargeUnions};
    let count = 40_000;
    let mut writer = writer();
    let values = writer.write_offset_vector(&vec![0; count]).unwrap();
    let types = writer.write_bytes(&vec![0; count]).unwrap();
    writer.start_table(2);
    writer.add_offset(0, types).unwrap();
    writer.add_offset(1, values).unwrap();
    let root = writer.end_table("test").unwrap();
    let data = writer.finish(root).unwrap();
    let size = std::mem::size_of::<Option<LargeUnion>>();
    assert_eq!(
        message(bequadro::parse::<LargeUnions>(&data, ParseOptions::default())),
        format!("Cannot allocate {count} elements of {size} bytes for a parsed vector.")
    );
}

/// A union element that takes no memory, so a vector of it can have any length.
#[derive(Clone)]
struct Nothing;

impl bequadro::UnionElement for Nothing {
    fn write_element<'a>(&'a self, _: &mut Writer<'a>) -> Result<(u8, usize), bequadro::FlatBufferWriteError> {
        panic!("an element was written");
    }

    fn read_element(_: &mut bequadro::Reader<'_>, _: u8, _: usize) -> Result<Self, FlatBufferDataError> {
        unreachable!()
    }
}

/// RS-011: each element of a vector of unions takes a 4-byte uoffset and a 1-byte discriminator, so one with more
/// elements than a fifth of the size limit is an error before anything is allocated for it. On 32-bit targets, its
/// offsets wouldn't fit in memory, and on 64-bit ones they would take gigabytes.
#[test]
fn a_vector_of_more_unions_than_the_size_limit_allows_is_an_error_before_it_is_written() {
    let values = vec![Nothing; 2_147_483_591 / 5 + 1];
    let mut writer = writer();
    let error = writer.write_union_vector(&values).unwrap_err();
    assert_eq!(error.message(), "The serialized buffer would exceed the maximum size of 2147483591 bytes.");
}
