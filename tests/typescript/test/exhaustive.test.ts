// QUA-003: TypeScript counterparts of the C# ExhaustiveEnumTests. Values of an enum declared with bequadro_exhaustive
// must be defined by it, when parsed (SER-009) and when written (SER-004), wherever the enum appears.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { fileURLToPath } from "node:url";
import { FlatBufferDataError, FlatBufferWriteError } from "../generated/bequadro.ts";
import * as Exhaustive from "../generated/Bequadro_/Tests/Exhaustive.ts";

const { Gauge, Level, Mask } = Exhaustive;
const fixtures = fileURLToPath(new URL("../../../artifacts/cross-language/", import.meta.url));
const gauge = "'Bequadro.Tests.Exhaustive.Gauge'";
const reading = "'Bequadro.Tests.Exhaustive.Reading'";

/** A value Level doesn't define, and one Mask doesn't. */
const undefinedLevel = 2 as Exhaustive.Level;
const undefinedMask = 5n as Exhaustive.Mask;

function full(): Exhaustive.GaugeInit {
  return {
    level: Level.Low,
    high: Level.Off,
    optionalLevel: Level.High,
    levels: [Level.Low, Level.Off, Level.High],
    reading: { level: Level.High, value: 1.5 },
    readings: [
      { level: Level.Low, value: 2 },
      { level: Level.High, value: 3 },
    ],
    mask: Mask.Full,
    masks: [Mask.Clear, Mask.Full],
  };
}

test("defined values round trip, and absent fields read as their defaults", () => {
  assert.deepEqual(Gauge.parse(Gauge.write(full())), Gauge.create(full() as Exhaustive.Gauge));
  const empty = Gauge.parse(Gauge.write({}));
  assert.equal(empty.level, Level.Off);
  assert.equal(empty.high, Level.High);
  assert.equal(empty.optionalLevel, undefined);
});

/** TS-006: a switch over every member needs no default, which tsc checks with noImplicitReturns. */
function levelName(level: Exhaustive.Level): string {
  switch (level) {
    case Level.Low:
      return "low";
    case Level.Off:
      return "off";
    case Level.High:
      return "high";
  }
}

test("a switch over every member of a parsed value needs no default", () => {
  const parsed = Gauge.parse(Gauge.write(full()));
  assert.deepEqual([parsed.level, parsed.high].map(levelName), ["low", "off"]);
});

// The fixtures replace one value of the full gauge, at index 1 in vectors (ExhaustiveEnumTests.UndefinedBuffer)
const undefinedPlaces: readonly (readonly [string, string, string])[] = [
  ["level", "2", `field 'level' of ${gauge}`],
  ["optional_level", "2", `field 'optional_level' of ${gauge}`],
  ["levels", "2", `field 'levels[1]' of ${gauge}`],
  ["reading", "2", `field 'level' of ${reading}`],
  ["readings", "2", `field 'level' of ${reading}`],
  ["mask", "5", `field 'mask' of ${gauge}`],
  ["masks", "5", `field 'masks[1]' of ${gauge}`],
];

for (const [place, value, where] of undefinedPlaces) {
  test(`a value the enum doesn't define in ${place} is malformed`, () => {
    const buffer = new Uint8Array(readFileSync(`${fixtures}gauge-undefined-${place}.parse.bin`));
    assert.throws(
      () => Gauge.parse(buffer),
      new FlatBufferDataError(
        `The buffer contains the value ${value} for ${where}, which its enum, declared with bequadro_exhaustive, doesn't define.`,
      ),
    );
  });
}

const unwritable: readonly (readonly [Exhaustive.GaugeInit, string, string])[] = [
  [{ level: undefinedLevel }, "2", `field 'level' of ${gauge}`],
  [{ optionalLevel: undefinedLevel }, "2", `field 'optional_level' of ${gauge}`],
  [{ levels: [Level.Low, undefinedLevel] }, "2", `field 'levels[1]' of ${gauge}`],
  [{ reading: { level: undefinedLevel } }, "2", `field 'reading.level' of ${gauge}`],
  [{ readings: [{}, { level: undefinedLevel }] }, "2", `field 'readings[1].level' of ${gauge}`],
  [{ mask: undefinedMask }, "5", `field 'mask' of ${gauge}`],
  [{ masks: [Mask.Clear, undefinedMask] }, "5", `field 'masks[1]' of ${gauge}`],
];

for (const [init, value, where] of unwritable) {
  test(`writing a value the enum doesn't define throws: ${where}`, () => {
    assert.throws(
      () => Gauge.write({ ...full(), ...init }),
      new FlatBufferWriteError(
        `Cannot serialize the value ${value} for ${where}, which its enum, declared with bequadro_exhaustive, doesn't define.`,
      ),
    );
  });
}

test("a value of the wrong type is rejected as for any enum", () => {
  assert.throws(() => Gauge.write({ level: "Low" as unknown as Exhaustive.Level }), /Expected a number for field 'level'/);
  assert.throws(() => Gauge.write({ mask: 1 as unknown as Exhaustive.Mask }), /Expected a bigint for field 'mask'/);
});
