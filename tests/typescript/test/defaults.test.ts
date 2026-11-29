// SCH-010, TS-004, TS-008 and SER-004: vectors that default to empty (= []) are always present on the table type, an
// absent one parses as a new empty array, and an empty one, like a missing or undefined one, isn't written.
import assert from "node:assert/strict";
import { test } from "node:test";
import * as Defaults from "../generated/Bequadro_/Tests/Defaults.ts";

const allAbsent = Defaults.Plain.write({});

function assertAllEmpty(value: Defaults.Defaulted): void {
  assert.deepEqual(value.ints, []);
  assert.deepEqual(value.bytes, new Uint8Array(0));
  assert.deepEqual(value.names, []);
  assert.deepEqual(value.leaves, []);
  assert.deepEqual(value.pairs, []);
  assert.deepEqual(value.choices, []);
}

test("create fills in a new empty array for each vector that defaults to empty", () => {
  const a = Defaults.Defaulted.create();
  const b = Defaults.Defaulted.create();
  assertAllEmpty(a);
  assert.notEqual(a.ints, b.ints);
  assert.notEqual(a.bytes, b.bytes);
  assert.deepEqual(Defaults.Defaulted.create({ ints: [1] }).ints, [1]);
});

test("absent vectors that default to empty parse as new empty arrays", () => {
  const a = Defaults.Defaulted.parse(allAbsent);
  const b = Defaults.Defaulted.parse(allAbsent);
  assertAllEmpty(a);
  assert.notEqual(a.ints, b.ints);
  a.ints.push(1);
  assert.deepEqual(b.ints, []);
});

test("vectors present but empty parse as empty", () => {
  const empty = Defaults.Plain.write({ ints: [], bytes: new Uint8Array(0), names: [], leaves: [], pairs: [], choices: [] });
  assertAllEmpty(Defaults.Defaulted.parse(empty));
});

test("empty, missing, undefined and null vectors that default to empty aren't written", () => {
  assert.deepEqual(Defaults.Defaulted.write(Defaults.Defaulted.create()), allAbsent);
  assert.deepEqual(Defaults.Defaulted.write({}), allAbsent);
  assert.deepEqual(Defaults.Defaulted.write({ ints: undefined, bytes: undefined }), allAbsent);
  const untyped = { ints: null, bytes: null, names: null, leaves: null, pairs: null, choices: null } as unknown;
  assert.deepEqual(Defaults.Defaulted.write(untyped as Defaults.DefaultedInit), allAbsent);
  assert.deepEqual(Defaults.Defaulted.write({ bytes: Buffer.alloc(0) }), allAbsent);
});

test("an empty vector of the wrong kind is rejected, not taken as empty", () => {
  const write = (value: unknown) => () => Defaults.Defaulted.write(value as Defaults.DefaultedInit);
  assert.throws(write({ bytes: [] }), {
    name: "FlatBufferWriteError",
    message: "Expected a Uint8Array for field 'bytes' of 'Bequadro.Tests.Defaults.Defaulted', got an object.",
  });
  for (const field of ["ints", "names", "leaves", "pairs", "choices"]) {
    assert.throws(write({ [field]: new Uint8Array(0) }), {
      name: "FlatBufferWriteError",
      message: `Expected an array for field '${field}' of 'Bequadro.Tests.Defaults.Defaulted', got an object.`,
    });
  }
});

test("vectors with elements that default to empty round trip", () => {
  const parsed = Defaults.Defaulted.parse(
    Defaults.Defaulted.write({
      ints: [1, -2],
      bytes: new Uint8Array([0, 255]),
      choices: [{ kind: "Leaf", value: { n: 6 } }, undefined],
    }),
  );
  assert.deepEqual(parsed.ints, [1, -2]);
  assert.deepEqual(parsed.bytes, new Uint8Array([0, 255]));
  assert.deepEqual(parsed.choices, [{ kind: "Leaf", value: { n: 6 } }, undefined]);
  assert.deepEqual(parsed.names, []);
});

// Compile-time checks: the table type's vectors are never undefined, and the input type's are optional
const parsed: Defaults.Defaulted = Defaults.Defaulted.parse(allAbsent);
const count: number = parsed.ints.length + parsed.bytes.length + parsed.choices.length;
// @ts-expect-error A vector that defaults to empty is always present on the table type
const missing: Defaults.Defaulted = { bytes: new Uint8Array(0), names: [], leaves: [], pairs: [], choices: [] };
void count;
void missing;
