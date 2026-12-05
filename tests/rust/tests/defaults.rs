//! SCH-010, RS-004, RS-008 and SER-004: vectors that default to empty (= []) and strings with defaults are never
//! None. An absent one parses as its default, and one equal to its default isn't written.

use bequadro_tests::generated::bequadro_::tests::defaults::{Choice, Defaulted, Leaf, Pair, Plain};
use std::rc::Rc;

const ESCAPED: &str = "q\"\\/\n\r\t\u{8}\u{c}\0\u{1f}\u{7f}\u{85}\u{2028}\u{2029}\u{202e}\u{2066}\u{ad}\u{180e}\u{200b}\
    \u{200d}\u{2060}\u{206f}\u{feff}\u{fffb}é😀😀";

fn all_absent() -> Vec<u8> {
    Plain::default().write().unwrap()
}

fn assert_defaults(value: &Defaulted) {
    assert!(value.ints.is_empty());
    assert!(value.bytes.is_empty());
    assert!(value.names.is_empty());
    assert!(value.leaves.is_empty());
    assert!(value.pairs.is_empty());
    assert!(value.choices.is_empty());
    assert_eq!(&*value.title, "untitled");
    assert_eq!(&*value.blank, "");
    assert_eq!(&*value.escaped, ESCAPED);
}

#[test]
fn defaults_and_absent_fields_are_the_schema_defaults() {
    assert_defaults(&Defaulted::default());
    assert_defaults(&Defaulted::parse(&all_absent()).unwrap());
}

#[test]
fn vectors_present_but_empty_parse_as_empty() {
    let empty = Plain {
        ints: Some(Rc::from([])),
        bytes: Some(Rc::from([])),
        names: Some(Rc::from([])),
        leaves: Some(Rc::from([])),
        pairs: Some(Rc::from([])),
        choices: Some(Rc::from([])),
        ..Default::default()
    };
    assert_ne!(empty.write().unwrap(), all_absent());
    assert_defaults(&Defaulted::parse(&empty.write().unwrap()).unwrap());
}

#[test]
fn empty_vectors_and_strings_equal_to_their_defaults_are_not_written() {
    assert_eq!(Defaulted::default().write().unwrap(), all_absent());
    let equal = Defaulted { title: "untitled".to_string().into(), escaped: ESCAPED.into(), ..Default::default() };
    assert_eq!(equal.write().unwrap(), all_absent());
    let written = Plain {
        title: Some("untitled".into()),
        blank: Some("".into()),
        escaped: Some(ESCAPED.into()),
        ..Default::default()
    };
    let parsed = Defaulted::parse(&written.write().unwrap()).unwrap();
    assert_eq!(&*parsed.escaped, ESCAPED);
    assert_eq!(parsed.write().unwrap(), all_absent());
}

#[test]
fn strings_that_differ_from_their_defaults_are_written() {
    let value = Defaulted { title: "Untitled".into(), blank: " ".into(), escaped: "".into(), ..Default::default() };
    let parsed = Plain::parse(&value.write().unwrap()).unwrap();
    assert_eq!(parsed.title.as_deref(), Some("Untitled"));
    assert_eq!(parsed.blank.as_deref(), Some(" "));
    assert_eq!(parsed.escaped.as_deref(), Some(""));
}

#[test]
fn vectors_with_elements_round_trip() {
    let value = Defaulted {
        ints: Rc::from([1, -2]),
        bytes: Rc::from([0, 255]),
        pairs: Rc::from([Pair { a: 1, b: 2 }]),
        choices: Rc::from([Some(Choice::from(Rc::new(Leaf { n: 6 }))), None]),
        ..Default::default()
    };
    let parsed = Defaulted::parse(&value.write().unwrap()).unwrap();
    assert_eq!(&*parsed.ints, &[1, -2]);
    assert_eq!(&*parsed.bytes, &[0, 255]);
    assert_eq!(&*parsed.pairs, &[Pair { a: 1, b: 2 }]);
    let [Some(Choice::Leaf(leaf)), None] = &*parsed.choices else { panic!("expected a leaf and None") };
    assert_eq!(leaf.n, 6);
    assert!(parsed.names.is_empty());
}

/// Whether a type implements `Default`: the inherent method, which only exists when it does, takes precedence over the
/// trait's.
macro_rules! has_default {
    ($type:ty) => {{
        struct Probe<T>(std::marker::PhantomData<T>);
        #[allow(dead_code)]
        trait Fallback {
            fn has_default(&self) -> bool {
                false
            }
        }
        impl<T> Fallback for Probe<T> {}
        impl<T: Default> Probe<T> {
            #[allow(dead_code)]
            fn has_default(&self) -> bool {
                true
            }
        }
        Probe::<$type>(std::marker::PhantomData).has_default()
    }};
}

#[test]
fn a_table_implements_default_when_every_field_has_a_value_without_the_caller_giving_one() {
    use bequadro_tests::generated::bequadro_::tests::{equality, exhaustive, kitchen, shapes};
    use bequadro_tests::generated::rs_names::defaults::{NoZero, UsesNoZero};
    use bequadro_tests::generated_required::bequadro_::tests as required;
    assert!(!has_default!(kitchen::Sink), "a table with a required field");
    assert!(!has_default!(shapes::Circle));
    assert!(has_default!(kitchen::Node));
    assert!(has_default!(equality::Measure));
    assert!(has_default!(exhaustive::Gauge));
    assert!(has_default!(kitchen::SignedZero));
    assert!(has_default!(Defaulted));
    assert!(!has_default!(NoZero), "an exhaustive enum without a value 0");
    assert!(has_default!(UsesNoZero));
    // With --require-scalars-without-default, a scalar or enum field without a schema default needs a value too
    assert!(!has_default!(required::exhaustive::Gauge));
    assert!(!has_default!(required::kitchen::SignedZero));
    assert!(!has_default!(required::equality::Measure));
    assert!(has_default!(required::kitchen::Node));
    assert!(has_default!(required::kitchen::Empty));
    assert!(has_default!(required::defaults::Defaulted));
}
