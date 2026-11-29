"""NAM-001, PY-003: declarations with names Python reserves, or that generated code could use itself, generate code
that writes and parses (schemas/Locals.fbs and schemas/Names.fbs). pyright and mypy check the same code."""

import enum
import importlib
from typing import Any

import pytest

import generated
from generated import PyNames, bequadro
from generated.PyNames import Enums, Tables

from .values import Builder, check_round_trip, tables

MODULES = [
    "generated.bequadro_root",
    "generated.PyNames",
    "generated.PyNames.Tables",
    "generated.PyNames.Enums",
    "generated.PyNames.Sub",
    "generated.PyNames.Sub.annotations_",
    "generated.PyNames.Shared_",
    "generated.PyNames.bytearray_",
    "generated.PyNames.isinstance_",
]


@pytest.mark.parametrize("module", MODULES)
@pytest.mark.parametrize("populate", [False, True], ids=["defaults", "populated"])
def test_tables_named_like_generated_locals_write_and_parse(module: str, populate: bool) -> None:
    classes = tables(importlib.import_module(module), bequadro)
    assert classes
    for cls in classes:
        check_round_trip(bequadro, cls, populate)


def test_value_equality_works_for_classes_named_self_and_other() -> None:
    builder = Builder(bequadro, populate=True)
    a: Any = builder.table(Tables.UsesTables)
    b: Any = builder.table(Tables.UsesTables)
    assert a == b
    assert Tables.self(a=1) == Tables.self(a=1)
    assert Tables.other(a=1) != Tables.other(a=2)
    parsed = bequadro.parse(Tables.UsesTables, bequadro.write(a))
    assert parsed == a


def test_enum_values_named_like_int_attributes_are_renamed() -> None:
    """The schema's IntAttributes lists every public attribute of an IntEnum class and its members in the Python
    running the test, so a version that adds one fails here until PY-003's list has it too."""
    reserved = {n for n in dir(int) + dir(enum.IntEnum) + dir(type) if not n.startswith("_")} | {"name", "value"}
    assert {n + "_" for n in reserved} <= set(PyNames.IntAttributes.__members__)
    assert PyNames.IntAttributes.real_.real == 9
    assert PyNames.UsesNames().attribute is PyNames.IntAttributes.imag_


def test_renamed_underscore_members_have_the_enum_type() -> None:
    value = PyNames.UsesNames(
        mangled=PyNames.Mangled.__b___,
        flag=PyNames.Flag._x__,  # pyright: ignore[reportPrivateUsage]
    )
    parsed = bequadro.parse(PyNames.UsesNames, bequadro.write(value))
    assert parsed.mangled is PyNames.Mangled(1)
    assert parsed.flag is PyNames.Flag(0)
    mixed: PyNames.Mixed = PyNames.Mixed.__x___
    assert mixed is PyNames.Mixed(1)


def test_declarations_named_like_module_bindings_are_renamed() -> None:
    assert PyNames.annotations_(a=1).a == 1
    assert importlib.import_module("generated.PyNames.Sub.annotations_").Inner(a=1).a == 1
    assert isinstance(generated.bequadro_(), bequadro.Table)
    assert isinstance(generated.bequadro_root_(), bequadro.Table)
    assert importlib.import_module("generated.bequadro") is bequadro, "the runtime module keeps its name"
    assert "bequadro" not in vars(generated) or vars(generated)["bequadro"] is bequadro
    assert PyNames.Shared(a=1).a == 1
    assert importlib.import_module("generated.PyNames.Shared_").InShared(a=1).a == 1


def test_namespaces_named_like_built_ins_are_renamed_below_the_top_level() -> None:
    """Importing a subpackage binds its name in the parent package, whose generated code calls bytearray and
    isinstance."""
    first = importlib.import_module("generated.PyNames.bytearray_").Item(a=1)
    second = importlib.import_module("generated.PyNames.isinstance_").Item(a=2)
    assert PyNames.UsesBuiltIns().data == bytearray()
    value = PyNames.UsesBuiltIns(first=first, second=second)
    parsed = bequadro.parse(PyNames.UsesBuiltIns, bequadro.write(value))
    assert parsed.data == bytearray()
    assert parsed == PyNames.UsesBuiltIns(first=parsed.first, second=parsed.second)
    assert parsed.first is not None and parsed.first.a == 1
    assert parsed.second is not None and parsed.second.a == 2


def test_a_field_without_a_default_named_like_a_class_attribute_is_required() -> None:
    with pytest.raises(TypeError):
        PyNames.ClassAttributes()  # type: ignore[call-arg]
    value = PyNames.ClassAttributes(mro=PyNames.annotations_(a=1))
    parsed = bequadro.parse(PyNames.ClassAttributes, bequadro.write(value))
    assert parsed.mro.a == 1


def test_enums_named_like_generated_locals_read_their_values() -> None:
    value = Enums.UsesEnumsTable(v_x=[Enums.x.B], e_p=Enums.p.A)
    parsed = bequadro.parse(Enums.UsesEnumsTable, bequadro.write(value))
    assert parsed.v_x == [Enums.x.B]
    assert parsed.e_p is Enums.p.A
    assert parsed.e_d is Enums.d.B
