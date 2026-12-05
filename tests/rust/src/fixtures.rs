//! The cross-language fixtures that the C# tests write to `artifacts/cross-language` (QUA-003).

use std::path::PathBuf;

/// One entry of the fixtures' manifest.
pub struct Fixture {
    /// The fixture's name, which its files start with.
    pub name: String,
    /// The fully qualified schema name of the root table.
    pub root: String,
    /// Whether the fixture was written with string sharing.
    pub share_strings: bool,
}

impl Fixture {
    /// The buffer C# wrote from the test graph.
    pub fn input(&self) -> Vec<u8> {
        read(&format!("{}.input.bin", self.name))
    }

    /// The buffer C# writes after parsing the input.
    pub fn expected(&self) -> Vec<u8> {
        read(&format!("{}.expected.bin", self.name))
    }
}

/// The directory of the fixtures.
pub fn directory() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../artifacts/cross-language")
}

/// Reads a file of the fixtures' directory.
pub fn read(name: &str) -> Vec<u8> {
    let path = directory().join(name);
    std::fs::read(&path).unwrap_or_else(|error| panic!("{}: {error}; run the C# tests first", path.display()))
}

/// The fixtures the manifest lists. The manifest is a JSON array of flat objects with string and boolean values, which
/// is all this parses, so the tests need no crates.
pub fn manifest() -> Vec<Fixture> {
    let text = String::from_utf8(read("manifest.json")).expect("the manifest is UTF-8");
    let fixtures: Vec<Fixture> = text
        .split('{')
        .skip(1)
        .map(|object| Fixture {
            name: value(object, "name"),
            root: value(object, "root"),
            share_strings: value(object, "shareStrings") == "true",
        })
        .collect();
    assert!(!fixtures.is_empty(), "the manifest lists no fixtures");
    fixtures
}

fn value(object: &str, key: &str) -> String {
    let start = object.find(&format!("\"{key}\":")).unwrap_or_else(|| panic!("no {key} in {object}")) + key.len() + 3;
    let rest = object[start..].trim_start();
    let end = rest.find([',', '}', '\n']).unwrap_or(rest.len());
    rest[..end].trim().trim_matches('"').to_string()
}
