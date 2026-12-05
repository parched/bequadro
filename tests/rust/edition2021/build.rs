//! RS-002: copies the generated code into OUT_DIR, as a build script that runs the CLI would write it, for the binary
//! to include with include!.

use std::path::Path;
use std::{env, fs, io};

fn copy(from: &Path, to: &Path) -> io::Result<()> {
    fs::create_dir_all(to)?;
    for entry in fs::read_dir(from)? {
        let entry = entry?;
        let target = to.join(entry.file_name());
        if entry.file_type()?.is_dir() {
            copy(&entry.path(), &target)?;
        } else {
            fs::copy(entry.path(), target)?;
        }
    }
    Ok(())
}

fn main() {
    let generated = Path::new(&env::var("CARGO_MANIFEST_DIR").unwrap()).join("../src/generated");
    println!("cargo::rerun-if-changed={}", generated.display());
    let out = Path::new(&env::var("OUT_DIR").unwrap()).join("schema");
    let _ = fs::remove_dir_all(&out);
    copy(&generated, &out).unwrap();
}
