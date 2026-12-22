"""Unit tests for dynamic incremental natural-language bracket updates."""

from __future__ import annotations

from intent_parser import parse_intent_update

_BASE = {
    "leg1LengthMm": 200.0,
    "leg2LengthMm": 120.0,
    "widthMm": 60.0,
    "thicknessMm": 5.0,
    "bendRadiusMm": 4.0,
    "holeDiameterMm": 10.0,
    "holesPerLeg": 3,
}


def test_absolute_partial_update_preserves_other_fields() -> None:
    res = parse_intent_update("make thickness 8mm", _BASE)
    assert res.status == "ok"
    assert res.parameters is not None
    assert res.parameters["thicknessMm"] == 8.0
    assert res.parameters["leg1LengthMm"] == 200.0
    assert res.parameters["widthMm"] == 60.0
    assert res.parameters["holesPerLeg"] == 3


def test_relative_increase_width_and_unit_conversion() -> None:
    res = parse_intent_update("increase width by 2cm", _BASE)
    assert res.status == "ok"
    assert res.parameters is not None
    assert res.parameters["widthMm"] == 80.0


def test_relative_add_and_remove_holes() -> None:
    added = parse_intent_update("add 1 more hole", _BASE)
    assert added.status == "ok"
    assert added.parameters is not None
    assert added.parameters["holesPerLeg"] == 4

    removed = parse_intent_update("remove 2 holes", _BASE)
    assert removed.status == "ok"
    assert removed.parameters is not None
    assert removed.parameters["holesPerLeg"] == 1


def test_relative_double_radius_and_longer_leg() -> None:
    doubled = parse_intent_update("double the bend radius", _BASE)
    assert doubled.status == "ok"
    assert doubled.parameters is not None
    assert doubled.parameters["bendRadiusMm"] == 8.0

    longer = parse_intent_update("make leg 1 50mm longer", _BASE)
    assert longer.status == "ok"
    assert longer.parameters is not None
    assert longer.parameters["leg1LengthMm"] == 250.0


def test_invalid_delta_making_value_non_positive_rejected() -> None:
    res = parse_intent_update("reduce thickness by 10mm", _BASE)
    assert res.status == "error"
    assert res.parameters is None
    assert any("thicknessMm" in e for e in res.errors)


def test_unrecognized_update_returns_helpful_error() -> None:
    res = parse_intent_update("paint it neon purple", _BASE)
    assert res.status == "error"
    assert res.parameters is None


def test_mixed_multi_edit_and_swap_legs() -> None:
    mixed = parse_intent_update("increase width by 20mm and make thickness 8mm", _BASE)
    assert mixed.status == "ok"
    assert mixed.parameters is not None
    assert mixed.parameters["widthMm"] == 80.0
    assert mixed.parameters["thicknessMm"] == 8.0

    swapped = parse_intent_update("swap the legs", _BASE)
    assert swapped.status == "ok"
    assert swapped.parameters is not None
    assert swapped.parameters["leg1LengthMm"] == 120.0
    assert swapped.parameters["leg2LengthMm"] == 200.0
