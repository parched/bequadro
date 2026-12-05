//! A binary of edition 2024 that includes the generated code as a private module and uses only some of it, which must
//! build without warnings (RS-001).

#[path = "generated/mod.rs"]
mod schema;

// Its root declaration is unused, and so is the root's re-export
#[path = "generated_root/mod.rs"]
mod root_schema;

use schema::bequadro_::tests::shapes::{Circle, Holder, Marker, Shape, StrictShape};
use schema::bequadro_::tests::{common, kitchen};
use std::rc::Rc;

fn main() {
    let circle = Rc::new(Circle { center: common::Vec3 { x: 1.0, y: 2.0, z: 3.0 }, radius: 2.0 });
    // A table with required fields has no Default, so every field is given
    let holder = Holder {
        shape: Some(Shape::from(circle.clone())),
        required_shape: Shape::Circle(circle),
        shapes: None,
        strict: None,
        required_strict: StrictShape::from(Marker { id: 1 }),
        stricts: None,
        no_none: None,
        no_nones: None,
        exhaustive: None,
        exhaustives: None,
    };
    let buffer = holder.write().expect("the holder is writable");
    let parsed = Holder::parse(&buffer).expect("the buffer parses");
    println!("{} bytes, {:?}", buffer.len(), parsed.required_shape);
    println!("{}", kitchen::Empty::default().write().map(|b| b.len()).unwrap_or_default());
    println!("{}", root_schema::rs_root::Used { a: 1 }.write().map(|b| b.len()).unwrap_or_default());
}
