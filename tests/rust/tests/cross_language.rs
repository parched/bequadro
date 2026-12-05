//! QUA-003, SER-005: parsing a buffer the C# tests wrote and writing it back gives exactly the bytes C# writes. The
//! fixtures come from CrossLanguageFixtureTests, which build.py runs first.

use bequadro_tests::fixtures::{self, Fixture};
use bequadro_tests::generated::bequadro::{FlatBufferDataError, ParseOptions, WriteOptions};
use bequadro_tests::generated::bequadro_::tests::shapes::{Holder, Marker, Shape};
use bequadro_tests::generated::bequadro_::tests::{defaults, equality, evolution, exhaustive, kitchen, limits};
use std::rc::Rc;

macro_rules! rewrite {
    ($table:ty, $data:expr, $share_strings:expr) => {{
        let parsed = <$table>::parse_with($data, ParseOptions { share_strings: $share_strings })
            .unwrap_or_else(|error| panic!("{error}"));
        parsed.write_with(WriteOptions { share_strings: $share_strings }).unwrap_or_else(|error| panic!("{error}"))
    }};
}

fn rewrite(fixture: &Fixture) -> Vec<u8> {
    let data = &fixture.input();
    let share = fixture.share_strings;
    match fixture.root.as_str() {
        "Bequadro.Tests.Kitchen.Sink" => rewrite!(kitchen::Sink, data, share),
        "Bequadro.Tests.Kitchen.Graph" => rewrite!(kitchen::Graph, data, share),
        "Bequadro.Tests.Kitchen.Node" => rewrite!(kitchen::Node, data, share),
        "Bequadro.Tests.Equality.Measure" => rewrite!(equality::Measure, data, share),
        "Bequadro.Tests.Limits.LargestHolder" => rewrite!(limits::LargestHolder, data, share),
        "Bequadro.Tests.Evolution.After" => rewrite!(evolution::After, data, share),
        "Bequadro.Tests.Defaults.Defaulted" => rewrite!(defaults::Defaulted, data, share),
        "Bequadro.Tests.Exhaustive.Gauge" => rewrite!(exhaustive::Gauge, data, share),
        other => panic!("no table for the root {other}"),
    }
}

#[test]
fn rewriting_a_fixture_gives_the_bytes_csharp_writes() {
    let mut failures = Vec::new();
    for fixture in fixtures::manifest() {
        if rewrite(&fixture) != fixture.expected() {
            failures.push(fixture.name);
        }
    }
    assert!(failures.is_empty(), "these fixtures were rewritten differently: {failures:?}");
}

fn parse<T>(name: &str, parse: fn(&[u8]) -> Result<Rc<T>, FlatBufferDataError>) -> Result<Rc<T>, FlatBufferDataError> {
    parse(&fixtures::read(name))
}

#[test]
fn parsing_a_csharp_buffer_keeps_shared_tables_shared() {
    let graph = parse("graph-shared-nodes.input.bin", kitchen::Graph::parse).unwrap();
    let [a, b, c, again] = &*graph.nodes else { panic!("expected four nodes") };
    assert_eq!(a.name.as_deref(), Some("a"));
    assert!(Rc::ptr_eq(again, a));
    assert!(Rc::ptr_eq(&b.neighbors.as_ref().unwrap()[0], a));
    assert!(Rc::ptr_eq(&c.neighbors.as_ref().unwrap()[1], b));
    assert!(Rc::ptr_eq(&graph.lines[0].end, b));
    assert!(Rc::ptr_eq(graph.root.as_ref().unwrap(), c));
}

#[test]
fn parsing_a_buffer_built_with_the_official_builder_reads_every_field_kind() {
    let sink = parse("google-sink.input.bin", kitchen::Sink::parse).unwrap();
    assert_eq!(sink.name.as_deref(), Some("google"));
    assert!(sink.flag);
    assert_eq!(sink.small, -9);
    assert_eq!(sink.count, 5);
    assert_eq!(sink.wide, 123);
    assert_eq!(sink.precise, 6.5);
    assert_eq!(sink.optional_int, Some(0));
    assert_eq!(sink.ratio, 0.5, "absent fields read as the schema default");
    assert_eq!(sink.doubles.as_deref(), Some(&[1.5, 2.5][..]));
    assert_eq!(sink.strings.as_deref(), Some(&["x".into(), "yz".into()][..]));
    let children = sink.children.as_ref().unwrap();
    assert!(Rc::ptr_eq(&children[0], &children[1]));
    assert!(Rc::ptr_eq(&children[0], sink.child.as_ref().unwrap()));
}

#[test]
fn parsing_a_buffer_with_deprecated_fields_reads_the_other_fields() {
    // SCH-005: a deprecated field isn't generated, so this pattern names every field
    let after = parse("deprecated-fields.input.bin", evolution::After::parse).unwrap();
    let evolution::After { kept, later } = &*after;
    assert_eq!((*kept, later.as_deref()), (7, Some("after")));
}

#[test]
fn unknown_discriminators_parse_as_unknown_unless_the_union_is_exhaustive() {
    let holder = parse("holder-unknown.parse.bin", Holder::parse).unwrap();
    assert_eq!(holder.required_shape, Shape::Unknown(201));
    assert_eq!(holder.shapes.as_deref(), Some(&[Some(Shape::Unknown(200)), Some(Shape::Marker(Marker { id: 1 }))][..]));
    let holder = parse("holder-none-in-vector.parse.bin", Holder::parse).unwrap();
    assert_eq!(holder.shapes.as_deref(), Some(&[None, Some(Shape::Marker(Marker { id: 1 }))][..]));
    assert_eq!(
        parse("holder-exhaustive-unknown.parse.bin", Holder::parse).unwrap_err().message(),
        "The buffer contains an unknown discriminator 200 for union 'Bequadro.Tests.Shapes.StrictShape'."
    );
    assert_eq!(
        parse("holder-none-in-strict-vector.parse.bin", Holder::parse).unwrap_err().message(),
        "The buffer contains a NONE element in a vector of union 'Bequadro.Tests.Shapes.StrictShape', which is \
         declared with bequadro_exclude_none."
    );
}
