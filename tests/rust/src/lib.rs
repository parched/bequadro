//! The code the CLI generates for the tests, which build.py writes: the runtime tests' schemas with the Rust tests'
//! own, the same with `--require-scalars-without-default`, and every random schema that has no errors. They are
//! public modules of a library that denies missing documentation (RS-001).
#![deny(missing_docs)]

pub mod fixtures;
/// The runtime tests' schemas with the Rust tests' own.
pub mod generated;
pub mod generated_random;
/// The same with `--require-scalars-without-default`.
pub mod generated_required;

// A copy of `generated` with tests inside it, where they can reach the runtime's internals
mod internal;
