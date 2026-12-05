"""QUA-003: Python counterparts of the C# ExhaustiveEnumTests. Values of an enum declared with bequadro_exhaustive must
be defined by it, when parsed (SER-009) and when written (SER-004), wherever the enum appears (PY-006)."""

import dataclasses
from pathlib import Path

import pytest

from generated import bequadro
from generated.bequadro import FlatBufferDataError, FlatBufferWriteError
from generated.Bequadro_.Tests import Common, Exhaustive
from generated.Bequadro_.Tests.Exhaustive import Gauge, Level, Mask, Reading

FIXTURES = Path(__file__).parents[3] / "artifacts" / "cross-language"
GAUGE = "'Bequadro.Tests.Exhaustive.Gauge'"
READING = "'Bequadro.Tests.Exhaustive.Reading'"


def full() -> Gauge:
    return Gauge(
        level=Level.Low,
        high=Level.Off,
        optional_level=Level.High,
        levels=[Level.Low, Level.Off, Level.High],
        reading=Reading(level=Level.High, value=1.5),
        readings=[Reading(level=Level.Low, value=2), Reading(level=Level.High, value=3)],
        mask=Mask.Full,
        masks=[Mask.Clear, Mask.Full],
    )


def test_defined_values_round_trip_and_absent_fields_read_as_defaults() -> None:
    assert dataclasses.astuple(bequadro.parse(Gauge, bequadro.write(full()))) == dataclasses.astuple(full())
    empty = bequadro.parse(Gauge, bequadro.write(Gauge()))
    assert (empty.level, empty.high, empty.optional_level) == (Level.Off, Level.High, None)


def test_an_exhaustive_enum_rejects_values_it_does_not_define_unlike_others() -> None:
    assert issubclass(Exhaustive.Level, bequadro.ExhaustiveIntEnum)
    with pytest.raises(ValueError):
        Level(2)
    assert Common.Color(9).value == 9


# The fixtures replace one value of the full gauge, at index 1 in vectors (ExhaustiveEnumTests.UndefinedBuffer)
@pytest.mark.parametrize(
    ("place", "value", "where"),
    [
        ("level", 2, f"field 'level' of {GAUGE}"),
        ("optional_level", 2, f"field 'optional_level' of {GAUGE}"),
        ("levels", 2, f"field 'levels[1]' of {GAUGE}"),
        ("reading", 2, f"field 'level' of {READING}"),
        ("readings", 2, f"field 'level' of {READING}"),
        ("mask", 5, f"field 'mask' of {GAUGE}"),
        ("masks", 5, f"field 'masks[1]' of {GAUGE}"),
    ],
)
def test_a_value_the_enum_does_not_define_is_malformed(place: str, value: int, where: str) -> None:
    data = (FIXTURES / f"gauge-undefined-{place}.parse.bin").read_bytes()
    with pytest.raises(FlatBufferDataError) as error:
        bequadro.parse(Gauge, data)
    assert str(error.value) == (
        f"The buffer contains the value {value} for {where}, which its enum, declared with bequadro_exhaustive, "
        "doesn't define."
    )


@pytest.mark.parametrize(
    ("field", "replacement", "value", "where"),
    [
        ("level", 2, 2, f"field 'level' of {GAUGE}"),
        ("optional_level", 2, 2, f"field 'optional_level' of {GAUGE}"),
        ("levels", [Level.Low, 2], 2, f"field 'levels[1]' of {GAUGE}"),
        ("reading", Reading(level=2), 2, f"field 'reading.level' of {GAUGE}"),  # type: ignore[arg-type]
        ("readings", [Reading(), Reading(level=2)], 2, f"field 'readings[1].level' of {GAUGE}"),  # type: ignore[arg-type]
        ("mask", 5, 5, f"field 'mask' of {GAUGE}"),
        ("masks", (Mask.Clear, 5), 5, f"field 'masks[1]' of {GAUGE}"),
    ],
)
def test_writing_a_value_the_enum_does_not_define_raises(field: str, replacement: object, value: int, where: str) -> None:
    gauge = full()
    setattr(gauge, field, replacement)
    with pytest.raises(FlatBufferWriteError) as error:
        bequadro.write(gauge)
    assert str(error.value) == (
        f"Cannot serialize the value {value} for {where}, which its enum, declared with bequadro_exhaustive, "
        "doesn't define."
    )


def test_a_value_of_the_wrong_type_or_range_is_rejected_as_for_any_enum() -> None:
    gauge = Gauge(level="Low")  # type: ignore[arg-type]
    with pytest.raises(FlatBufferWriteError, match="Expected an int for field 'level'"):
        bequadro.write(gauge)
    gauge = Gauge(level=70000)  # type: ignore[arg-type]
    with pytest.raises(FlatBufferWriteError, match="out of range for short field 'level'"):
        bequadro.write(gauge)
