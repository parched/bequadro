//! QUA-003: Rust counterparts of the C# ExhaustiveEnumTests. Values of an enum declared with bequadro_exhaustive must
//! be defined by it when parsed (SER-009), wherever the enum appears, and can't be written because the enum's type
//! can't hold them (RS-006).

use bequadro_tests::fixtures;
use bequadro_tests::generated::bequadro_::tests::common::Color;
use bequadro_tests::generated::bequadro_::tests::exhaustive::{Gauge, Level, Mask, Reading};
use std::rc::Rc;

fn full() -> Gauge {
    Gauge {
        level: Level::Low,
        high: Level::Off,
        optional_level: Some(Level::High),
        levels: Some(Rc::from([Level::Low, Level::Off, Level::High])),
        reading: Some(Reading { level: Level::High, value: 1.5 }),
        readings: Some(Rc::from([
            Reading { level: Level::Low, value: 2.0 },
            Reading { level: Level::High, value: 3.0 },
        ])),
        mask: Mask::Full,
        masks: Some(Rc::from([Mask::Clear, Mask::Full])),
    }
}

#[test]
fn defined_values_round_trip_and_absent_fields_read_as_defaults() {
    let data = full().write().unwrap();
    let parsed = Gauge::parse(&data).unwrap();
    assert_eq!(parsed.level, Level::Low);
    assert_eq!(parsed.high, Level::Off);
    assert_eq!(parsed.optional_level, Some(Level::High));
    assert_eq!(parsed.levels, full().levels);
    assert_eq!(parsed.reading, full().reading);
    assert_eq!(parsed.readings, full().readings);
    assert_eq!(parsed.mask, Mask::Full);
    assert_eq!(parsed.masks, full().masks);
    assert_eq!(parsed.write().unwrap(), data);
    let empty = Gauge::parse(&Gauge::default().write().unwrap()).unwrap();
    assert_eq!((empty.level, empty.high, empty.optional_level), (Level::Off, Level::High, None));
}

fn name(level: Level) -> &'static str {
    // No fallback arm: an exhaustive enum has no Unknown variant
    match level {
        Level::Low => "low",
        Level::Off => "off",
        Level::High => "high",
    }
}

#[test]
fn an_exhaustive_enum_converts_with_try_from_unlike_others() {
    assert_eq!(Level::try_from(4), Ok(Level::High));
    assert_eq!(Level::try_from(-1).map(name), Ok("low"));
    assert_eq!(Level::try_from(2), Err(2));
    assert_eq!(i16::from(Level::Low), -1);
    assert_eq!(Mask::try_from(u64::MAX), Ok(Mask::Full));
    assert_eq!(u64::from(Mask::Full), u64::MAX);
    assert_eq!(Color::from(9), Color::Unknown(9));
}

#[test]
fn a_value_the_enum_does_not_define_is_malformed() {
    // The fixtures replace one value of the full gauge, at index 1 in vectors (ExhaustiveEnumTests.UndefinedBuffer)
    let gauge = "'Bequadro.Tests.Exhaustive.Gauge'";
    let reading = "'Bequadro.Tests.Exhaustive.Reading'";
    for (place, value, location) in [
        ("level", 2, format!("field 'level' of {gauge}")),
        ("optional_level", 2, format!("field 'optional_level' of {gauge}")),
        ("levels", 2, format!("field 'levels[1]' of {gauge}")),
        ("reading", 2, format!("field 'level' of {reading}")),
        ("readings", 2, format!("field 'level' of {reading}")),
        ("mask", 5, format!("field 'mask' of {gauge}")),
        ("masks", 5, format!("field 'masks[1]' of {gauge}")),
    ] {
        let data = fixtures::read(&format!("gauge-undefined-{place}.parse.bin"));
        assert_eq!(
            Gauge::parse(&data).unwrap_err().message(),
            format!(
                "The buffer contains the value {value} for {location}, which its enum, declared with \
                 bequadro_exhaustive, doesn't define."
            ),
            "{place}"
        );
    }
}
