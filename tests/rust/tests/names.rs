//! QUA-003, RS-003: names Rust can't use as written are renamed, and keywords are raw identifiers. Each table of
//! schemas/Names.fbs is built, written and parsed by the names Rust gives it, so a wrong name doesn't compile.

use bequadro_tests::generated::rs_names::{self, ExhaustiveValues, Fields, Holder, Members, Values};
// Namespace Bequadro.Tests is the module bequadro_, so the root table bequadro becomes bequadro__
use bequadro_tests::generated::{bequadro__, bequadro_schema_};
use std::rc::Rc;

macro_rules! round_trip {
    ($($table:ty),* $(,)?) => {
        $(
            let table = <$table>::default();
            let data = table.write().unwrap();
            assert_eq!(<$table>::parse(&data).unwrap().write().unwrap(), data, stringify!($table));
        )*
    };
}

#[test]
fn tables_named_like_runtime_modules_api_names_internals_and_keywords_are_renamed_or_raw() {
    round_trip!(
        bequadro__,
        bequadro_schema_,
        rs_names::Option_,
        rs_names::Result_,
        rs_names::Vec_,
        rs_names::Rc_,
        rs_names::str_,
        rs_names::u8_,
        rs_names::f128_,
        rs_names::_bq_,
        rs_names::_BQ_x_,
        rs_names::_bq__,
        rs_names::r#match,
        rs_names::shared,
        rs_names::shared_::Inner,
        rs_names::r#type::InKeyword,
        rs_names::r#mod::InMod,
        rs_names::self_::InSelf,
        rs_names::i32_::InPrimitive,
        rs_names::mixed_case::InMixedCase,
        rs_names::mixed_case_::InSnakeCase,
    );
}

#[test]
fn fields_are_snake_case_and_keep_keywords_as_raw_identifiers() {
    let fields = Fields {
        r#type: 1,
        type_: 2,
        self_: 3,
        self__: 4,
        super_: 5,
        crate_: 6,
        __: 7,
        r#gen: 8,
        r#async: 9,
        union: 10,
        write: 11,
        parse: 12,
        foo_bar: 13,
        foo_bar_: 14,
        parent_index: 15,
        http_server: 16,
        x2_y: 17,
        _1: 18,
        __x: 19,
    };
    // Fields named like the inherent functions don't hide them
    let parsed = Fields::parse(&fields.write().unwrap()).unwrap();
    let values = [
        parsed.r#type,
        parsed.type_,
        parsed.self_,
        parsed.self__,
        parsed.super_,
        parsed.crate_,
        parsed.__,
        parsed.r#gen,
        parsed.r#async,
        parsed.union,
        parsed.write,
        parsed.parse,
        parsed.foo_bar,
        parsed.foo_bar_,
        parsed.parent_index,
        parsed.http_server,
        parsed.x2_y,
        parsed._1,
        parsed.__x,
    ];
    assert_eq!(values, std::array::from_fn(|i| i as i32 + 1));
    let debug = format!("{parsed:?}");
    assert!(debug.starts_with("Fields { type: 1, type_: 2, self_: 3,"), "a raw identifier is the keyword: {debug}");
}

#[test]
fn enum_values_and_union_labels_are_renamed_or_raw() {
    let values = [
        Values::Unknown_,
        Values::Unknown__,
        Values::self_,
        Values::Self_,
        Values::r#match,
        Values::None,
        Values::Some,
        Values::Ok,
        Values::_bq_v_,
        Values::_bq_other_,
    ];
    for (i, value) in values.into_iter().enumerate() {
        assert_eq!(u8::from(value), i as u8);
        assert_eq!(Values::from(i as u8), value);
    }
    assert_eq!(Values::from(10), Values::Unknown(10));
    assert_eq!(ExhaustiveValues::try_from(2), Ok(ExhaustiveValues::Self_));
    assert_eq!(ExhaustiveValues::default(), ExhaustiveValues::Unknown_);

    let holder = Holder {
        values: Values::None,
        exhaustive: ExhaustiveValues::r#match,
        members: Some(Members::from(Rc::new(rs_names::r#match::default()))),
        member_list: Some(Rc::from([
            Some(Members::Unknown_(Rc::new(Fields { r#type: 5, ..Default::default() }))),
            Some(Members::self_(Rc::new(rs_names::Option_ { a: 1 }))),
            Some(Members::None(Rc::new(rs_names::Result_ { a: 2 }))),
            None,
            Some(Members::NAME(Rc::new(rs_names::Vec_ { a: 4 }))),
            Some(Members::_bq_v_(Rc::new(rs_names::Rc_ { a: 5 }))),
        ])),
        keyword: Some(Rc::new(rs_names::r#match { a: 3 })),
    };
    let data = holder.write().unwrap();
    let parsed = Holder::parse(&data).unwrap();
    assert_eq!(parsed.values, Values::None);
    assert_eq!(parsed.exhaustive, ExhaustiveValues::r#match);
    assert!(matches!(parsed.members, Some(Members::r#match(_))));
    let list = parsed.member_list.as_ref().unwrap();
    let Some(Members::Unknown_(fields)) = &list[0] else { panic!("expected Unknown_") };
    assert_eq!(fields.r#type, 5);
    assert!(matches!(&list[1], Some(Members::self_(option)) if option.a == 1));
    assert!(matches!(&list[2], Some(Members::None(result)) if result.a == 2));
    assert_eq!(list[3], None);
    assert!(matches!(&list[4], Some(Members::NAME(vec)) if vec.a == 4));
    assert!(matches!(&list[5], Some(Members::_bq_v_(rc)) if rc.a == 5));
    assert_eq!(parsed.write().unwrap(), data);
    let defaults = Holder::default();
    assert_eq!((defaults.values, defaults.exhaustive), (Values::r#match, ExhaustiveValues::Self_));
}

#[test]
fn declarations_in_snake_case_and_renamed_namespaces_are_reachable_through_their_modules() {
    let users = rs_names::users::Users {
        inner: Some(Rc::new(rs_names::shared_::Inner { a: 1 })),
        keyword: Some(Rc::new(rs_names::r#type::InKeyword { a: 2 })),
        module: Some(Rc::new(rs_names::r#mod::InMod { a: 3 })),
        self_: Some(Rc::new(rs_names::self_::InSelf { a: 4 })),
        primitive: Some(Rc::new(rs_names::i32_::InPrimitive { a: 5 })),
        mixed: Some(Rc::new(rs_names::mixed_case::InMixedCase { a: 6 })),
        snake: Some(Rc::new(rs_names::mixed_case_::InSnakeCase { a: 7 })),
        root: Some(Rc::new(bequadro__ { a: 8 })),
    };
    let parsed = rs_names::users::Users::parse(&users.write().unwrap()).unwrap();
    let a = [
        parsed.inner.as_ref().unwrap().a,
        parsed.keyword.as_ref().unwrap().a,
        parsed.module.as_ref().unwrap().a,
        parsed.self_.as_ref().unwrap().a,
        parsed.primitive.as_ref().unwrap().a,
        parsed.mixed.as_ref().unwrap().a,
        parsed.snake.as_ref().unwrap().a,
        parsed.root.as_ref().unwrap().a,
    ];
    assert_eq!(a, [1, 2, 3, 4, 5, 6, 7, 8]);
}

#[test]
fn fields_named_like_the_readers_locals_keep_their_values() {
    let locals = rs_names::Locals { _bq_f0: 1, _bq_f2: 2, c: 3 };
    let parsed = rs_names::Locals::parse(&locals.write().unwrap()).unwrap();
    assert_eq!([parsed._bq_f0, parsed._bq_f2, parsed.c], [1, 2, 3]);
}
