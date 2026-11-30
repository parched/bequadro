"""SCH-010, PY-004, PY-008 and SER-004: vectors that default to empty (= []) and strings with defaults are never None.
An absent one parses as its default, a new empty list for a vector, one equal to its default isn't written, and None
can't be written."""

import pytest

from generated import bequadro
from generated.bequadro import FlatBufferWriteError
from generated.Bequadro_.Tests import Defaults

ALL_ABSENT = bequadro.write(Defaults.Plain())


def assert_all_empty(value: Defaults.Defaulted) -> None:
    assert value.ints == []
    assert value.bytes == bytearray()
    assert isinstance(value.bytes, bytearray)
    assert value.names == []
    assert value.leaves == []
    assert value.pairs == []
    assert value.choices == []


def test_construction_gives_each_instance_its_own_empty_vectors() -> None:
    a = Defaults.Defaulted()
    b = Defaults.Defaulted()
    assert_all_empty(a)
    a.ints.append(1)
    a.bytes.append(1)
    assert b.ints == []
    assert b.bytes == bytearray()


def test_absent_vectors_parse_as_new_empty_vectors() -> None:
    a = bequadro.parse(Defaults.Defaulted, ALL_ABSENT)
    b = bequadro.parse(Defaults.Defaulted, ALL_ABSENT)
    assert_all_empty(a)
    a.ints.append(1)
    assert b.ints == []


def test_vectors_present_but_empty_parse_as_empty() -> None:
    empty = Defaults.Plain(ints=[], bytes=bytearray(), names=[], leaves=[], pairs=[], choices=[])
    assert_all_empty(bequadro.parse(Defaults.Defaulted, bequadro.write(empty)))


def test_empty_vectors_are_not_written() -> None:
    assert bequadro.write(Defaults.Defaulted()) == ALL_ABSENT
    empty_others = Defaults.Defaulted(ints=(), bytes=memoryview(b""), names=(), choices=())  # type: ignore[arg-type]
    assert bequadro.write(empty_others) == ALL_ABSENT
    assert bequadro.write(Defaults.Defaulted(bytes=b"")) == ALL_ABSENT  # type: ignore[arg-type]


def test_vectors_with_elements_round_trip() -> None:
    value = Defaults.Defaulted(ints=[1, -2], bytes=bytearray(b"\x00\xff"), choices=[Defaults.Leaf(n=6), None])
    parsed = bequadro.parse(Defaults.Defaulted, bequadro.write(value))
    assert parsed.ints == [1, -2]
    assert parsed.bytes == bytearray(b"\x00\xff")
    assert isinstance(parsed.choices[0], Defaults.Leaf)
    assert parsed.choices[0].n == 6
    assert parsed.choices[1] is None
    assert parsed.names == []


@pytest.mark.parametrize(
    ("field", "expected"),
    [
        ("ints", "a list"),
        ("bytes", "a bytes-like object"),
        ("names", "a list"),
        ("leaves", "a list"),
        ("pairs", "a list"),
        ("choices", "a list"),
    ],
)
def test_none_is_rejected_naming_the_table_and_field(field: str, expected: str) -> None:
    value = Defaults.Defaulted()
    setattr(value, field, None)
    with pytest.raises(FlatBufferWriteError) as error:
        bequadro.write(value)
    assert str(error.value) == f"Expected {expected} for field '{field}' of 'Bequadro.Tests.Defaults.Defaulted', got NoneType."


ESCAPED = "q\"\\/\n\r\t\b\f\x00\x1f\x7f\x85\u2028\u2029\u202e\u2066\u00ad\u180e\u200b\u200d\u2060\u206f\ufeff\ufffbé\U0001f600\U0001f600"


def test_strings_with_defaults_start_as_and_parse_as_their_defaults_when_absent() -> None:
    for value in (Defaults.Defaulted(), bequadro.parse(Defaults.Defaulted, ALL_ABSENT)):
        assert value.title == "untitled"
        assert value.blank == ""
        assert value.escaped == ESCAPED


def test_strings_equal_to_their_defaults_are_not_written() -> None:
    equal = bequadro.write(Defaults.Plain(title="untitled", blank="", escaped=ESCAPED))
    parsed = bequadro.parse(Defaults.Defaulted, equal)
    assert parsed.escaped == ESCAPED
    assert bequadro.write(parsed) == ALL_ABSENT


def test_strings_that_differ_from_their_defaults_are_written() -> None:
    parsed = bequadro.parse(Defaults.Plain, bequadro.write(Defaults.Defaulted(title="Untitled", blank=" ", escaped="")))
    assert (parsed.title, parsed.blank, parsed.escaped) == ("Untitled", " ", "")


@pytest.mark.parametrize("field", ["title", "blank"])
def test_a_none_string_is_rejected_naming_the_table_and_field(field: str) -> None:
    value = Defaults.Defaulted()
    setattr(value, field, None)
    with pytest.raises(FlatBufferWriteError) as error:
        bequadro.write(value)
    assert str(error.value) == f"Expected a str for field '{field}' of 'Bequadro.Tests.Defaults.Defaulted', got NoneType."
