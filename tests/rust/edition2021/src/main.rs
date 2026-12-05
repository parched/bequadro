//! A binary of edition 2021 that includes the generated code from OUT_DIR with include!, where its build script puts
//! it, as a private module, and uses only some of it, which must build without warnings (RS-001, RS-002).

// Each named like a module inside it, the fingerprint's and the runtime's, which clippy's module_inception would
// otherwise reject
mod bequadro_schema {
    include!(concat!(env!("OUT_DIR"), "/schema/mod.rs"));
}

mod bequadro {
    include!(concat!(env!("OUT_DIR"), "/schema/mod.rs"));
}

fn main() {
    let level = bequadro_schema::bequadro_::tests::exhaustive::Level::try_from(4).expect("4 is High");
    let empty = bequadro::bequadro_::tests::kitchen::Empty::default();
    println!("{level:?}, {}, {:?}", bequadro_tests_2021::round_trip(), empty.write());
}
