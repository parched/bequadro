//! QUA-003: the Rust runtime and generated code through their public API, mirroring the C# and Python runtime tests
//! (RS-004 to RS-011). Tests that build buffers with the writer's internals are in src/internal_tests.rs.

use bequadro_tests::generated::bequadro::{FlatBufferDataError, FlatBufferWriteError, ParseOptions, WriteOptions};
use bequadro_tests::generated::bequadro_::tests::shapes::{
    Circle, ExhaustiveShape, Holder, Marker, NoNoneShape, Polygon, Shape, StrictShape, Tag,
};
use bequadro_tests::generated::bequadro_::tests::{common, equality, kitchen, limits};
use bequadro_tests::generated::{bequadro_schema, rs_wide};
use std::collections::HashSet;
use std::hash::{BuildHasher, Hash, RandomState};
use std::rc::Rc;

use common::{Big, Color, Signed, Vec3};
use kitchen::{Graph, Line, Node, Sink};

/// A sink with every required field and every other field at its default. Sink has required fields, so it has no
/// `Default` (RS-004).
fn minimal_sink() -> Sink {
    Sink {
        name: None,
        title: "minimal".into(),
        flag: false,
        flag_default_true: true,
        small: -3,
        tiny: 200,
        medium: 0,
        unsigned_medium: 0,
        count: 42,
        unsigned_count: 0,
        wide: i64::MIN,
        unsigned_wide: u64::MAX,
        ratio: 0.5,
        precise: 0.925,
        not_a_number: f64::NAN,
        infinite: f32::NEG_INFINITY,
        optional_int: None,
        optional_color: None,
        color: Color::Blue,
        signed: Signed::Positive,
        big: Big::Small,
        position: None,
        required_position: Vec3 { x: 1.0, y: 2.0, z: 3.0 },
        mixed: None,
        child: None,
        shape: None,
        required_shape: Shape::Circle(Rc::new(Circle { center: Vec3::default(), radius: 1.0 })),
        bools: None,
        bytes: None,
        doubles: None,
        colors: None,
        strings: None,
        vectors: None,
        children: None,
        shapes: None,
        required_children: Rc::from([]),
        sbytes: None,
        shorts: None,
        ushorts: None,
        ints: None,
        uints: None,
        longs: None,
        ulongs: None,
        floats: None,
        signeds: None,
        bigs: None,
    }
}

fn minimal_holder() -> Holder {
    Holder {
        shape: None,
        required_shape: Shape::Marker(Marker { id: 1 }),
        shapes: None,
        strict: None,
        required_strict: StrictShape::Marker(Marker { id: 2 }),
        stricts: None,
        no_none: None,
        no_nones: None,
        exhaustive: None,
        exhaustives: None,
    }
}

fn write(sink: &Sink) -> Vec<u8> {
    sink.write().expect("the sink is writable")
}

fn round_trip(sink: &Sink) -> Rc<Sink> {
    Sink::parse(&write(sink)).expect("the buffer parses")
}

fn hash<T: Hash>(value: &T) -> u64 {
    // One RandomState hashes equal values equally
    thread_local!(static STATE: RandomState = RandomState::new());
    STATE.with(|state| state.hash_one(value))
}

fn contains(haystack: &[u8], needle: &[u8]) -> bool {
    haystack.windows(needle.len()).any(|window| window == needle)
}

#[test]
fn construction_with_defaults_round_trips() {
    let parsed = round_trip(&minimal_sink());
    assert_eq!(&*parsed.title, "minimal");
    assert_eq!(parsed.name, None);
    assert_eq!(parsed.count, 42);
    assert!(parsed.flag_default_true);
    assert_eq!(parsed.wide, i64::MIN);
    assert_eq!(parsed.unsigned_wide, u64::MAX);
    assert!(parsed.not_a_number.is_nan());
    assert_eq!(parsed.infinite, f32::NEG_INFINITY);
    assert_eq!(parsed.color, Color::Blue);
    assert_eq!(parsed.optional_int, None);
    assert_eq!(parsed.required_position, Vec3 { x: 1.0, y: 2.0, z: 3.0 });
    let Shape::Circle(circle) = &parsed.required_shape else { panic!("expected a circle") };
    assert_eq!(circle.radius, 1.0);
    assert!(parsed.required_children.is_empty());
}

#[test]
fn defaults_are_the_schema_defaults() {
    let measure = equality::Measure::default();
    assert_eq!(measure.color, Color::Blue, "a manual Default gives the schema default");
    assert_eq!(Color::default(), Color::Red);
    assert_eq!(Signed::default(), Signed::Zero);
    assert_eq!(Big::default(), Big::Unknown(0), "an enum without a value 0 defaults to Unknown(0)");
    let zero = kitchen::SignedZero::default();
    assert!(zero.negative == 0.0 && zero.negative.is_sign_negative());
    assert!(zero.negative_float.is_sign_negative());
    assert!(zero.positive.is_sign_positive());
}

#[test]
fn scalars_equal_to_their_defaults_are_not_written() {
    let sink = Sink { count: 42, small: -3, ratio: 0.5, not_a_number: -f64::NAN, ..minimal_sink() };
    assert_eq!(write(&sink), write(&minimal_sink()));
}

#[test]
fn negative_zero_equals_a_zero_default_and_nan_is_written() {
    let sink = Sink { medium: 0, precise: f64::NAN, ..minimal_sink() };
    assert_ne!(write(&sink), write(&minimal_sink()));
    let sink = Sink { precise: 0.925, ..sink };
    assert_eq!(write(&sink), write(&minimal_sink()));
}

#[test]
fn a_negative_zero_default_reads_as_negative_zero_and_a_zero_of_either_sign_equals_it() {
    let empty = kitchen::Empty::default().write().unwrap();
    let parsed = kitchen::SignedZero::parse(&empty).unwrap();
    assert!(parsed.negative.is_sign_negative());
    assert!(parsed.negative_float.is_sign_negative());
    let defaults = kitchen::SignedZero::default().write().unwrap();
    let zeros = kitchen::SignedZero { negative: 0.0, negative_float: 0.0, positive: -0.0 };
    assert_eq!(zeros.write().unwrap(), defaults);
    assert!(kitchen::SignedZero::parse(&defaults).unwrap().positive.is_sign_positive());
    let other = kitchen::SignedZero { negative: 1.5, ..Default::default() };
    assert_eq!(kitchen::SignedZero::parse(&other.write().unwrap()).unwrap().negative, 1.5);
}

#[test]
fn a_table_referred_to_twice_is_written_once_and_parses_as_one_rc() {
    let node = Rc::new(Node { name: Some("shared".into()), ..Default::default() });
    let graph = Graph {
        nodes: Rc::from([node.clone(), node.clone()]),
        lines: Rc::from([Rc::new(Line { start: node.clone(), end: node.clone() })]),
        root: Some(node),
    };
    let copy = || Rc::new(Node { name: Some("shared".into()), ..Default::default() });
    let copies = Graph {
        nodes: Rc::from([copy(), copy()]),
        lines: Rc::from([Rc::new(Line { start: copy(), end: copy() })]),
        root: Some(copy()),
    };

    let data = graph.write().unwrap();
    let parsed = Graph::parse(&data).unwrap();

    assert!(data.len() < copies.write().unwrap().len());
    assert!(Rc::ptr_eq(&parsed.nodes[0], &parsed.nodes[1]));
    assert!(Rc::ptr_eq(&parsed.lines[0].start, parsed.root.as_ref().unwrap()));
    let again = Graph::parse(&data).unwrap();
    assert!(!Rc::ptr_eq(again.root.as_ref().unwrap(), parsed.root.as_ref().unwrap()), "separate parses share nothing");
}

#[test]
fn editing_a_shared_graph_copies_the_changed_table_and_shares_the_rest() {
    let leaf = Rc::new(Node { name: Some("leaf".into()), ..Default::default() });
    let original = Rc::new(Node { name: Some("a".into()), neighbors: Some(Rc::from([leaf.clone()])), self_: None });
    let renamed = Rc::new(Node { name: Some("b".into()), ..Node::clone(&original) });
    assert!(Rc::ptr_eq(renamed.neighbors.as_ref().unwrap(), original.neighbors.as_ref().unwrap()));
    let mut changed = original.clone();
    Rc::make_mut(&mut changed).name = Some("c".into());
    assert_eq!(original.name.as_deref(), Some("a"), "make_mut copies a table that is shared");
    assert!(Rc::ptr_eq(&changed.neighbors.as_ref().unwrap()[0], &leaf));
}

#[test]
fn a_table_with_value_equality_is_written_for_each_reference_and_parses_as_separate_rcs() {
    let shared = Rc::new(equality::Unit { symbol: "m".repeat(1000).into() });
    let measure = equality::Measure {
        unit: Some(shared.clone()),
        units: Some(Rc::from([shared.clone(), shared.clone()])),
        item: Some(equality::Item::Unit(shared.clone())),
        ..Default::default()
    };
    let data = measure.write().unwrap();
    let parsed = equality::Measure::parse(&data).unwrap();

    assert!(data.len() > 4000, "the 1000 character unit must be written for each reference");
    let Some(equality::Item::Unit(item)) = &parsed.item else { panic!("expected a unit") };
    let units = parsed.units.as_ref().unwrap();
    let all = [parsed.unit.as_ref().unwrap(), &units[0], &units[1], item];
    assert!(all.iter().all(|unit| ***unit == *shared));
    for (i, a) in all.iter().enumerate() {
        for b in &all[i + 1..] {
            assert!(!Rc::ptr_eq(a, b));
        }
    }
}

fn chain(depth: usize) -> Rc<Node> {
    let mut node = Rc::new(Node { name: Some("leaf".into()), ..Default::default() });
    for _ in 1..depth {
        node = Rc::new(Node { self_: Some(node), ..Default::default() });
    }
    node
}

fn depth_error(table: &str) -> String {
    format!(
        "Cannot serialize tables nested more than 64 levels deep, because the buffer couldn't be parsed: an instance of \
         '{table}' is at level 65."
    )
}

#[test]
fn tables_nested_64_levels_deep_write_and_parse_and_deeper_ones_are_an_error() {
    let parsed = Node::parse(&chain(64).write().unwrap()).unwrap();
    let mut depth = 0;
    let mut node = Some(&parsed);
    while let Some(n) = node {
        depth += 1;
        node = n.self_.as_ref();
    }
    assert_eq!(depth, 64);
    let error = chain(65).write().unwrap_err();
    assert_eq!(error.message(), depth_error("Bequadro.Tests.Kitchen.Node"));
}

#[test]
fn a_table_with_value_equality_written_again_near_the_nesting_limit_counts_again() {
    // The root's first link holds a table at level 3. Its second link is a chain that reaches the same link at level
    // 64, where it is written again, so its table is at level 65
    let shared = Rc::new(equality::Link { next: Some(Rc::new(equality::Link::default())), ..Default::default() });
    let mut chain = shared.clone();
    for _ in 0..62 {
        chain = Rc::new(equality::Link { next: Some(chain), ..Default::default() });
    }
    let root = equality::Link { links: Some(Rc::from([shared, chain])), ..Default::default() };
    assert_eq!(root.write().unwrap_err().message(), depth_error("Bequadro.Tests.Equality.Link"));
}

/// RS-011: writing and parsing 64 levels, the most there can be, fits in wasm32's 1 MiB stack, which the tests run
/// with on wasm32-wasip1, in debug and release builds. Wide has 100 fields of every kind, and Largest is the largest
/// struct there can be.
#[test]
fn the_deepest_tables_and_the_largest_struct_fit_in_a_small_stack() {
    let mut wide = Rc::new(rs_wide::Wide::default());
    for i in 1..64 {
        wide = Rc::new(rs_wide::Wide { next: Some(wide), i0: i, ..Default::default() });
    }
    let data = wide.write().unwrap();
    assert_eq!(rs_wide::Wide::parse(&data).unwrap().write().unwrap(), data);

    let holder = limits::LargestHolder { largest: limits::Largest::default() };
    let data = holder.write().unwrap();
    assert_eq!(limits::LargestHolder::parse(&data).unwrap().write().unwrap(), data);
    let data = chain(64).write().unwrap();
    assert_eq!(Node::parse(&data).unwrap().write().unwrap(), data);
}

#[test]
fn a_table_whose_inline_fields_exceed_a_vtable_is_an_error_naming_the_table() {
    let fits = limits::TooLarge { largest: Some(limits::Largest::default()), extra: None };
    assert!(limits::TooLarge::parse(&fits.write().unwrap()).unwrap().largest.is_some());
    let too_large = limits::TooLarge { extra: Some(limits::S0::default()), ..fits };
    assert_eq!(
        too_large.write().unwrap_err().message(),
        "Cannot serialize an instance of 'Bequadro.Tests.Limits.TooLarge': a table's inline fields can take at most \
         65535 bytes, and its vtable at most 65535."
    );
}

#[test]
fn unions_round_trip_with_none_as_none() {
    let holder = Holder {
        required_strict: StrictShape::from(Tag { code: 9, weight: 1.5 }),
        shapes: Some(Rc::from([
            None,
            Some(Shape::from(Rc::new(Polygon { points: Rc::from([Vec3 { x: 1.0, ..Default::default() }]) }))),
        ])),
        stricts: Some(Rc::from([StrictShape::Marker(Marker { id: 3 })])),
        ..minimal_holder()
    };

    let parsed = Holder::parse(&holder.write().unwrap()).unwrap();

    assert_eq!(parsed.shape, None);
    let shapes = parsed.shapes.as_ref().unwrap();
    assert_eq!(shapes[0], None);
    let Some(Shape::Poly(polygon)) = &shapes[1] else { panic!("expected a polygon") };
    assert_eq!(&*polygon.points, &[Vec3 { x: 1.0, y: 0.0, z: 0.0 }]);
    assert_eq!(parsed.required_strict, StrictShape::Tag(Tag { code: 9, weight: 1.5 }));
    assert_eq!(parsed.stricts.as_deref(), Some(&[StrictShape::Marker(Marker { id: 3 })][..]));
}

fn describe(shape: Option<&Shape>) -> String {
    // No fallback arm: the match covers every variant, and None
    match shape {
        Some(Shape::Circle(circle)) => format!("circle {}", circle.radius),
        Some(Shape::Poly(polygon)) => format!("polygon {}", polygon.points.len()),
        Some(Shape::Marker(marker)) => format!("marker {}", marker.id),
        Some(Shape::Unknown(discriminator)) => format!("unknown {discriminator}"),
        None => "none".to_string(),
    }
}

fn describe_strict(shape: &StrictShape) -> &'static str {
    // An exhaustive union has no Unknown variant
    match shape {
        StrictShape::Circle(_) => "circle",
        StrictShape::Marker(_) => "marker",
        StrictShape::Tag(_) => "tag",
    }
}

#[test]
fn match_selects_union_members() {
    assert_eq!(describe(Some(&Shape::Marker(Marker { id: 7 }))), "marker 7");
    assert_eq!(describe(None), "none");
    assert_eq!(describe(Some(&Shape::Unknown(9))), "unknown 9");
    assert_eq!(describe_strict(&StrictShape::Tag(Tag::default())), "tag");
}

#[test]
fn single_attribute_unions_round_trip_values_and_none() {
    let center = Vec3 { x: 1.0, y: 2.0, z: 3.0 };
    let holder = Holder {
        no_none: Some(NoNoneShape::Marker(Marker { id: 5 })),
        no_nones: Some(Rc::from([
            NoNoneShape::from(Rc::new(Circle { center, radius: 1.0 })),
            NoNoneShape::Marker(Marker { id: 6 }),
        ])),
        exhaustives: Some(Rc::from([None, Some(ExhaustiveShape::Marker(Marker { id: 7 }))])),
        ..minimal_holder()
    };

    let data = holder.write().unwrap();
    let parsed = Holder::parse(&data).unwrap();

    assert_eq!(parsed.no_none, Some(NoNoneShape::Marker(Marker { id: 5 })));
    let no_nones = parsed.no_nones.as_ref().unwrap();
    let NoNoneShape::Circle(circle) = &no_nones[0] else { panic!("expected a circle") };
    assert_eq!(circle.center, center);
    assert_eq!(no_nones[1], NoNoneShape::Marker(Marker { id: 6 }));
    assert_eq!(parsed.exhaustive, None);
    assert_eq!(parsed.exhaustives.as_deref(), Some(&[None, Some(ExhaustiveShape::Marker(Marker { id: 7 }))][..]));
    assert_eq!(parsed.write().unwrap(), data);
}

fn unknown_member(union: &str, discriminator: u8) -> String {
    format!(
        "Cannot serialize the union '{union}' because it holds an unknown member (discriminator {discriminator}), \
         whose data is not kept when parsing."
    )
}

#[test]
fn writing_an_unknown_union_member_is_an_error() {
    // Parsing gives Unknown only for a discriminator the schema doesn't define, but code can build any
    for discriminator in [9, 0, 3] {
        let holder = Holder { required_shape: Shape::Unknown(discriminator), ..minimal_holder() };
        let error = holder.write().unwrap_err();
        assert_eq!(error.message(), unknown_member("Bequadro.Tests.Shapes.Shape", discriminator));
    }
    let holder = Holder { shapes: Some(Rc::from([None, Some(Shape::Unknown(200))])), ..minimal_holder() };
    assert_eq!(holder.write().unwrap_err().message(), unknown_member("Bequadro.Tests.Shapes.Shape", 200));
    let holder = Holder { no_nones: Some(Rc::from([NoNoneShape::Unknown(7)])), ..minimal_holder() };
    assert_eq!(holder.write().unwrap_err().message(), unknown_member("Bequadro.Tests.Shapes.NoNoneShape", 7));
}

#[test]
fn enum_values_the_schema_does_not_define_are_kept() {
    let value = Color::from(9);
    assert_eq!(value, Color::Unknown(9));
    assert_eq!(u8::from(value), 9);
    assert_eq!(Color::from(3), Color::Green, "defined values convert to their named variant");
    assert_eq!(Signed::from(-7), Signed::Unknown(-7));
    assert_eq!(Big::from(u64::MAX), Big::Huge);
    let sink = Sink { color: value, colors: Some(Rc::from([Color::Red, value])), ..minimal_sink() };
    let parsed = round_trip(&sink);
    assert_eq!(parsed.color, Color::Unknown(9));
    assert_eq!(parsed.colors.as_deref(), Some(&[Color::Red, Color::Unknown(9)][..]));
}

#[test]
fn unknown_holding_a_defined_value_is_that_value() {
    assert_eq!(Color::Unknown(3), Color::Green);
    assert_eq!(hash(&Color::Unknown(3)), hash(&Color::Green));
    assert_ne!(Color::Unknown(4), Color::Green);
    assert_eq!(u8::from(Color::Unknown(3)), 3);
    let unknown = Sink { color: Color::Unknown(3), ..minimal_sink() };
    let named = Sink { color: Color::Green, ..minimal_sink() };
    assert_eq!(write(&unknown), write(&named));
    assert_eq!(round_trip(&unknown).color, Color::Green);
    let default = Sink { color: Color::Unknown(4), ..minimal_sink() };
    assert_eq!(write(&default), write(&minimal_sink()), "Unknown(4) is Blue, the default");
}

fn measure(source: &Rc<equality::Source>) -> equality::Measure {
    equality::Measure {
        name: Some("m".into()),
        amount: f64::NAN,
        position: Some(Vec3 { x: 1.0, y: 2.0, z: 3.0 }),
        unit: Some(Rc::new(equality::Unit { symbol: "kg".into() })),
        source: Some(source.clone()),
        item: Some(equality::Item::Vec3(Vec3 { x: 1.0, y: 2.0, z: 3.0 })),
        values: Some(Rc::from([0.0, -0.0, f64::NAN])),
        units: Some(Rc::from([Rc::new(equality::Unit { symbol: "a".into() })])),
        ..Default::default()
    }
}

#[test]
fn value_equality_compares_values_nan_equals_nan_and_plain_tables_by_identity() {
    let source = Rc::new(equality::Source { name: Some("s".into()) });
    let a = equality::Measure::parse(&measure(&source).write().unwrap()).unwrap();
    let b = equality::Measure::parse(&measure(&source).write().unwrap()).unwrap();
    assert_ne!(a, b, "each parse has its own Source, which compares by identity");
    let b = equality::Measure { source: a.source.clone(), ..equality::Measure::clone(&b) };
    assert_eq!(*a, b);
    assert_eq!(hash(&*a), hash(&b));
    assert_ne!(*a, equality::Measure { values: Some(Rc::from([])), ..b.clone() });
    assert_ne!(*a, equality::Measure { values: None, ..b.clone() }, "None isn't equal to an empty vector");
    assert_ne!(*a, equality::Measure { values: Some(Rc::from([0.0, -0.0, 1.0])), ..b.clone() });
    assert_eq!(*a, equality::Measure { values: Some(Rc::from([-0.0, 0.0, -f64::NAN])), ..b.clone() });
    assert_eq!(
        equality::Measure { item: Some(equality::Item::Unknown(9)), ..Default::default() },
        equality::Measure { item: Some(equality::Item::Unknown(9)), ..Default::default() }
    );
    assert_ne!(
        equality::Measure { item: Some(equality::Item::Unknown(9)), ..Default::default() },
        equality::Measure { item: Some(equality::Item::Unknown(8)), ..Default::default() }
    );
    assert_ne!(
        equality::Measure { item: Some(equality::Item::Unknown(9)), ..Default::default() },
        equality::Measure { item: None, ..Default::default() }
    );
}

#[test]
fn floats_are_equal_when_both_are_nan_or_both_are_zero_and_hash_alike() {
    let nan = Vec3 { x: f64::NAN, ..Default::default() };
    let other_nan = Vec3 { x: -f64::from_bits(0x7ff0_0000_0000_0001), y: -0.0, z: 0.0 };
    assert_eq!(nan, other_nan);
    assert_eq!(hash(&nan), hash(&other_nan));
    assert_ne!(nan, Vec3::default());
    let mixed = common::Mixed { ratio: f32::NAN, ..Default::default() };
    assert_eq!(mixed, common::Mixed { ratio: -f32::NAN, ..mixed });
    assert_eq!(hash(&mixed), hash(&common::Mixed { ratio: -f32::NAN, ..mixed }));
    assert_eq!(hash(&common::Mixed::default()), hash(&common::Mixed { ratio: -0.0, ..Default::default() }));
}

#[test]
fn tables_without_value_equality_compare_and_hash_by_identity() {
    let a = Rc::new(Node { name: Some("n".into()), ..Default::default() });
    let b = Rc::new(Node::clone(&a));
    assert_eq!(a, a.clone());
    assert_ne!(a, b, "a copy is another table");
    let set: HashSet<Rc<Node>> = [a.clone(), a.clone(), b.clone()].into_iter().collect();
    assert_eq!(set.len(), 2);
    assert!(set.contains(&a));

    // A parsed graph's tables key a set by identity (SER-011)
    let shared = Rc::new(Node::default());
    let graph = Graph { nodes: Rc::from([shared.clone(), b, shared]), lines: Rc::from([]), root: None };
    let parsed = Graph::parse(&graph.write().unwrap()).unwrap();
    assert_eq!(parsed.nodes.iter().collect::<HashSet<_>>().len(), 2);

    // Value-equality tables hash by value, and can be keys because they can't change (RS-010)
    let units: HashSet<Rc<equality::Unit>> =
        ["a", "a", "b"].into_iter().map(|symbol| Rc::new(equality::Unit { symbol: symbol.into() })).collect();
    assert_eq!(units.len(), 2);
}

#[test]
fn parsing_with_shared_strings_gives_one_rc_per_string_position() {
    let node = || Rc::new(Node { name: Some("shared name".into()), ..Default::default() });
    let graph = Graph { nodes: Rc::from([node(), node()]), lines: Rc::from([]), root: None };
    let data = graph.write_with(WriteOptions { share_strings: true }).unwrap();
    assert!(data.len() < graph.write().unwrap().len(), "the string is written once");

    let shared = Graph::parse_with(&data, ParseOptions { share_strings: true }).unwrap();
    let separate = Graph::parse(&data).unwrap();
    let again = Graph::parse_with(&data, ParseOptions { share_strings: true }).unwrap();

    let name = |graph: &Graph, i: usize| graph.nodes[i].name.clone().unwrap();
    assert!(Rc::ptr_eq(&name(&shared, 0), &name(&shared, 1)));
    assert_eq!(name(&separate, 0), name(&separate, 1));
    assert!(!Rc::ptr_eq(&name(&separate, 0), &name(&separate, 1)));
    assert!(!Rc::ptr_eq(&name(&again, 0), &name(&shared, 0)), "separate parses never share strings");
}

#[test]
fn options_default_to_no_sharing() {
    assert!(!WriteOptions::default().share_strings);
    assert!(!ParseOptions::default().share_strings);
}

#[test]
fn vectors_of_every_scalar_type_round_trip_at_their_limits() {
    let sink = Sink {
        bools: Some(Rc::from([true, false])),
        bytes: Some(Rc::from([0, 255])),
        sbytes: Some(Rc::from([i8::MIN, i8::MAX])),
        shorts: Some(Rc::from([i16::MIN, i16::MAX])),
        ushorts: Some(Rc::from([0, u16::MAX])),
        ints: Some(Rc::from([i32::MIN, i32::MAX])),
        uints: Some(Rc::from([0, u32::MAX])),
        longs: Some(Rc::from([i64::MIN, i64::MAX])),
        ulongs: Some(Rc::from([0, u64::MAX])),
        floats: Some(Rc::from([0.5, f32::NEG_INFINITY, f32::MAX])),
        doubles: Some(Rc::from([std::f64::consts::PI, -0.0])),
        colors: Some(Rc::from([Color::Red, Color::Blue, Color::Unknown(7)])),
        signeds: Some(Rc::from([Signed::Negative, Signed::Unknown(i8::MIN)])),
        bigs: Some(Rc::from([Big::Huge, Big::Unknown(0)])),
        strings: Some(Rc::from(["".into(), "é".into()])),
        vectors: Some(Rc::from([Vec3 { x: 1.0, y: 2.0, z: 3.0 }, Vec3::default()])),
        ..minimal_sink()
    };
    let parsed = round_trip(&sink);
    assert_eq!(parsed.bools, sink.bools);
    assert_eq!(parsed.bytes, sink.bytes);
    assert_eq!(parsed.sbytes, sink.sbytes);
    assert_eq!(parsed.shorts, sink.shorts);
    assert_eq!(parsed.ushorts, sink.ushorts);
    assert_eq!(parsed.ints, sink.ints);
    assert_eq!(parsed.uints, sink.uints);
    assert_eq!(parsed.longs, sink.longs);
    assert_eq!(parsed.ulongs, sink.ulongs);
    assert_eq!(parsed.floats, sink.floats);
    assert_eq!(parsed.doubles, sink.doubles);
    assert!(parsed.doubles.as_ref().unwrap()[1].is_sign_negative());
    assert_eq!(parsed.colors, sink.colors);
    assert_eq!(parsed.signeds, sink.signeds);
    assert_eq!(parsed.bigs, sink.bigs);
    assert_eq!(parsed.strings, sink.strings);
    assert_eq!(parsed.vectors, sink.vectors);
    assert_eq!(write(&parsed), write(&sink));
}

#[test]
fn every_kind_of_field_round_trips() {
    let child = Rc::new(Sink { name: Some("child".into()), ..minimal_sink() });
    let sink = Sink {
        name: Some("full".into()),
        flag: true,
        optional_int: Some(0),
        optional_color: Some(Color::Red),
        signed: Signed::Negative,
        big: Big::Huge,
        position: Some(Vec3::default()),
        mixed: Some(common::Mixed { flag: true, small: -1, color: Color::Green, ratio: 2.5, ..Default::default() }),
        child: Some(child.clone()),
        shape: Some(Shape::Marker(Marker { id: -4 })),
        children: Some(Rc::from([child.clone(), child.clone()])),
        shapes: Some(Rc::from([None, Some(Shape::from(Marker { id: 2 }))])),
        required_children: Rc::from([child]),
        ..minimal_sink()
    };
    let parsed = round_trip(&sink);
    assert_eq!(parsed.optional_int, Some(0), "an optional scalar that is the zero is still written");
    assert_eq!(parsed.optional_color, Some(Color::Red));
    assert_eq!(parsed.mixed, sink.mixed);
    assert_eq!(parsed.shape, sink.shape);
    let children = parsed.children.as_ref().unwrap();
    assert!(Rc::ptr_eq(&children[0], &children[1]));
    assert!(Rc::ptr_eq(&children[0], parsed.child.as_ref().unwrap()));
    assert!(Rc::ptr_eq(&children[0], &parsed.required_children[0]));
    assert_eq!(parsed.shapes.as_deref(), Some(&[None, Some(Shape::Marker(Marker { id: 2 }))][..]));
    assert_eq!(write(&parsed), write(&sink));
}

#[test]
fn invalid_utf8_parses_with_replacement_characters() {
    let mut data = write(&Sink { name: Some("zzzz marker".into()), ..minimal_sink() });
    let position = data.windows(4).position(|w| w == b"zzzz").unwrap();
    data[position] = 0xFF;
    data[position + 2] = 0xC3;
    assert_eq!(Sink::parse(&data).unwrap().name.as_deref(), Some("\u{FFFD}z\u{FFFD}z marker"));
    let bom = Sink { name: Some("\u{FEFF}x".into()), ..minimal_sink() };
    assert_eq!(round_trip(&bom).name.as_deref(), Some("\u{FEFF}x"), "a leading U+FEFF is kept");
}

#[test]
fn fields_the_schema_does_not_have_are_ignored() {
    let sink = Sink {
        name: Some("n".into()),
        children: Some(Rc::from([Rc::new(minimal_sink())])),
        ints: Some(Rc::from([1, 2])),
        ..minimal_sink()
    };
    assert!(kitchen::Empty::parse(&write(&sink)).is_ok());
}

#[test]
fn a_buffer_parses_at_any_address() {
    let data = write(&minimal_sink());
    for offset in 0..8 {
        let mut padded = vec![0xAA; offset];
        padded.extend_from_slice(&data);
        padded.extend_from_slice(&[0x55; 8]);
        let parsed = Sink::parse(&padded[offset..offset + data.len()]).unwrap();
        assert_eq!(&*parsed.title, "minimal");
    }
}

#[test]
fn double_nans_are_written_with_their_bits() {
    let data = write(&Sink { precise: f64::NAN, ..minimal_sink() });
    assert_eq!(f64::NAN.to_bits().to_le_bytes(), [0, 0, 0, 0, 0, 0, 0xf8, 0x7f], "unlike .NET's double.NaN, f8ff");
    assert!(contains(&data, &f64::NAN.to_bits().to_le_bytes()));
    for bits in [0x7ff0_0000_0000_0001, 0xfff8_a000_0000_0001, 0xfff8_0000_0000_0000u64] {
        let sink = Sink { precise: f64::from_bits(bits), ..minimal_sink() };
        let data = write(&sink);
        assert!(contains(&data, &bits.to_le_bytes()), "{bits:x}");
        assert_eq!(write(&round_trip(&sink)), data);
    }
}

#[test]
fn float_nans_are_written_with_their_bits() {
    for bits in [0x7fc0_0001, 0xffff_ffff, 0x7fa0_0001, 0xffbf_ffffu32] {
        let sink = Sink { ratio: f32::from_bits(bits), ..minimal_sink() };
        let data = write(&sink);
        assert!(contains(&data, &bits.to_le_bytes()), "{bits:x}");
        assert_eq!(write(&round_trip(&sink)), data);
    }
}

#[test]
fn malformed_buffers_only_ever_return_errors() {
    // RS-011: no input makes parsing panic, which the test would report. A simple LCG keeps the cases the same on
    // every platform without a crate
    let original = std::fs::read(bequadro_tests::fixtures::directory().join("sink-full.input.bin")).unwrap();
    let mut state = 12345u64;
    let mut next = |bound: usize| {
        state = state.wrapping_mul(6364136223846793005).wrapping_add(1442695040888963407);
        ((state >> 33) as usize) % bound
    };
    let mut errors = 0;
    for case in 0..4000 {
        let data = if case % 2 == 0 {
            original[..next(original.len())].to_vec()
        } else {
            let mut data = original.clone();
            for _ in 0..1 + next(4) {
                let position = next(data.len());
                data[position] = next(256) as u8;
            }
            data
        };
        let result: Result<_, FlatBufferDataError> = Sink::parse(&data);
        errors += result.is_err() as usize;
        let _ = Holder::parse(&data);
        let _ = equality::Measure::parse(&data);
        let _ = Graph::parse_with(&data, ParseOptions { share_strings: true });
    }
    assert!(errors > 1000, "most truncated buffers are errors");
    for length in 0..64 {
        let data: Vec<u8> = (0..length).map(|_| next(256) as u8).collect();
        let _ = Sink::parse(&data);
        let _ = Sink::parse(&vec![0xFF; length]);
        let _ = Sink::parse(&vec![0; length]);
    }
}

#[test]
fn errors_hold_their_message() {
    let error: FlatBufferDataError = Sink::parse(&[]).unwrap_err();
    assert_eq!(error.message(), "The buffer is malformed: reading 4 bytes at position 0 is out of bounds.");
    assert_eq!(error.to_string(), error.message());
    assert_eq!(error.clone(), error);
    let dynamic: Box<dyn std::error::Error> = Box::new(error);
    assert!(dynamic.to_string().starts_with("The buffer is malformed"));
    let error: FlatBufferWriteError = chain(65).write().unwrap_err();
    assert_eq!(format!("{error}"), error.message());
    assert!(format!("{error:?}").contains("FlatBufferWriteError"));
}

#[test]
fn the_fingerprint_is_32_hexadecimal_digits() {
    assert_eq!(bequadro_schema::FINGERPRINT.len(), 32);
    assert!(bequadro_schema::FINGERPRINT.bytes().all(|b| b.is_ascii_hexdigit() && !b.is_ascii_uppercase()));
}
