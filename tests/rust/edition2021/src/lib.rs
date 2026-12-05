//! A library of edition 2021 that includes the generated code as a private module and uses only some of it, which
//! must build without warnings (RS-001).
#![deny(missing_docs)]

#[path = "../../src/generated/mod.rs"]
mod schema;

/// Writes a table and parses it back, returning the buffer's size.
pub fn round_trip() -> usize {
    let measure = schema::bequadro_::tests::equality::Measure { amount: 1.5, ..Default::default() };
    let buffer = measure.write().expect("the table is writable");
    let parsed = schema::bequadro_::tests::equality::Measure::parse(&buffer).expect("the buffer parses");
    assert_eq!(*parsed, measure);
    buffer.len()
}

#[cfg(test)]
mod tests {
    #[test]
    fn a_table_round_trips() {
        assert!(super::round_trip() > 0);
    }
}
