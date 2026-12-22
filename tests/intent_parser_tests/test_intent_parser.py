"""Unit tests for the deterministic Python NLP intent parser (Test Matrix P01-P12)."""

from __future__ import annotations

import json
from pathlib import Path

from intent_parser import main, parse_intent
from jsonschema import Draft202012Validator

_REPO_ROOT = Path(__file__).resolve().parents[2]
_SCHEMA_PATH = _REPO_ROOT / "src" / "BracketCad.Intent" / "schema.json"
_SOURCE_EXAMPLE = (
    "Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, "
    "with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg."
)


def test_p01_source_example_with_explicit_default_width() -> None:
    result = parse_intent(_SOURCE_EXAMPLE, default_width_mm=60.0)

    assert result.status == "ok"
    assert result.errors == []
    assert result.parameters == {
        "leg1LengthMm": 200.0,
        "leg2LengthMm": 120.0,
        "widthMm": 60.0,
        "thicknessMm": 5.0,
        "bendRadiusMm": 4.0,
        "holeDiameterMm": 10.0,
        "holesPerLeg": 3,
    }
    assert any("widthMm" in note and "60" in note for note in result.assumptions)


def test_p02_alternate_wording_and_order() -> None:
    text = (
        "Need 4 holes per leg, 16mm diameter, width 100mm, thickness of 8mm, "
        "vertical leg 400mm, horizontal leg 250mm, R=10mm."
    )
    result = parse_intent(text)

    assert result.status == "ok"
    assert result.parameters == {
        "leg1LengthMm": 400.0,
        "leg2LengthMm": 250.0,
        "widthMm": 100.0,
        "thicknessMm": 8.0,
        "bendRadiusMm": 10.0,
        "holeDiameterMm": 16.0,
        "holesPerLeg": 4,
    }
    assert result.assumptions == []


def test_p03_decimal_dimensions() -> None:
    text = (
        "L-bracket 125.5mm by 85.25mm, 40.5mm wide, 3.2mm thick, "
        "bend radius 3.5mm, 2 holes of 8.5mm diameter on each leg."
    )
    result = parse_intent(text)

    assert result.status == "ok"
    assert result.parameters is not None
    assert result.parameters["leg1LengthMm"] == 125.5
    assert result.parameters["leg2LengthMm"] == 85.25
    assert result.parameters["widthMm"] == 40.5
    assert result.parameters["thicknessMm"] == 3.2
    assert result.parameters["bendRadiusMm"] == 3.5
    assert result.parameters["holeDiameterMm"] == 8.5
    assert result.parameters["holesPerLeg"] == 2


def test_p04_unit_conversion_and_unsupported_unit() -> None:
    text = (
        "L-bracket 20cm by 10cm, width 2in, thickness 0.5cm, "
        "radius 4mm, 2 holes of 0.5in diameter on each leg."
    )
    result = parse_intent(text)

    assert result.status == "ok"
    assert result.parameters == {
        "leg1LengthMm": 200.0,
        "leg2LengthMm": 100.0,
        "widthMm": 50.8,
        "thicknessMm": 5.0,
        "bendRadiusMm": 4.0,
        "holeDiameterMm": 12.7,
        "holesPerLeg": 2,
    }
    assert len(result.warnings) >= 4

    bad_unit = (
        "L-bracket 2ft by 1ft, width 40mm, 3mm thick, radius 3mm, "
        "2 holes of 8mm diameter on each leg."
    )
    bad_result = parse_intent(bad_unit)
    assert bad_result.status == "error"
    assert any("Unsupported unit" in err for err in bad_result.errors)


def test_p05_missing_width_rejected_without_explicit_default() -> None:
    result = parse_intent(_SOURCE_EXAMPLE)

    assert result.status == "error"
    assert result.parameters is None
    assert any("widthMm" in err for err in result.errors)


def test_p06_missing_required_fields_reported() -> None:
    result = parse_intent("Design an L-bracket 200mm by 120mm, width 60mm.")

    assert result.status == "error"
    assert result.parameters is None
    for field in ("thicknessMm", "bendRadiusMm", "holeDiameterMm", "holesPerLeg"):
        assert any(field in err for err in result.errors)


def test_p07_conflicting_leg_dimensions() -> None:
    text = (
        "L-bracket 200mm by 120mm, L1=150mm, width 60mm, 5mm thick, "
        "radius 4mm, 3 holes of 10mm diameter on each leg."
    )
    result = parse_intent(text)

    assert result.status == "error"
    assert any("Conflicting" in err and "leg1LengthMm" in err for err in result.errors)


def test_p08_conflicting_thickness_values() -> None:
    text = (
        "L-bracket 200mm by 120mm, width 60mm, 5mm thick, thickness of 8mm, "
        "radius 4mm, 3 holes of 10mm diameter on each leg."
    )
    result = parse_intent(text)

    assert result.status == "error"
    assert any("Conflicting" in err and "thicknessMm" in err for err in result.errors)


def test_p09_negative_and_zero_values_rejected() -> None:
    text = (
        "L-bracket 200mm by -120mm, width 60mm, -5mm thick, radius 4mm, "
        "0 holes of 10mm diameter on each leg."
    )
    result = parse_intent(text)

    assert result.status == "error"
    assert any("leg2LengthMm" in err for err in result.errors)
    assert any("thicknessMm" in err for err in result.errors)
    assert any("holesPerLeg" in err for err in result.errors)


def test_p10_irrelevant_numbers_ignored() -> None:
    text = (
        "Order 50 units of rev 3 ISO 9001 part #12345: L-bracket 100mm by 80mm, "
        "width 40mm, 3mm thick, bend radius 3mm, 2 mounting holes of 8mm diameter on each leg."
    )
    result = parse_intent(text)

    assert result.status == "ok"
    assert result.parameters == {
        "leg1LengthMm": 100.0,
        "leg2LengthMm": 80.0,
        "widthMm": 40.0,
        "thicknessMm": 3.0,
        "bendRadiusMm": 3.0,
        "holeDiameterMm": 8.0,
        "holesPerLeg": 2,
    }


def test_p11_conflicting_hole_counts() -> None:
    text = (
        "L-bracket 200mm by 120mm, width 60mm, 5mm thick, radius 4mm, "
        "3 mounting holes of 10mm diameter, 4 holes per leg."
    )
    result = parse_intent(text)

    assert result.status == "error"
    assert any("Conflicting" in err and "holesPerLeg" in err for err in result.errors)


def test_p12_output_matches_strict_json_schema_and_optional_bend_default() -> None:
    text = (
        "L-bracket 100mm by 80mm, width 40mm, 3mm thick, "
        "2 mounting holes of 8mm diameter on each leg."
    )
    strict = parse_intent(text)
    assert strict.status == "error"
    assert any("bendRadiusMm" in err for err in strict.errors)

    with_default = parse_intent(text, allow_default_bend_radius_to_thickness=True)
    assert with_default.status == "ok"
    assert with_default.parameters is not None
    assert with_default.parameters["bendRadiusMm"] == 3.0
    assert any("bendRadiusMm" in note for note in with_default.assumptions)

    schema = json.loads(_SCHEMA_PATH.read_text(encoding="utf-8"))
    validator = Draft202012Validator(schema)
    assert list(validator.iter_errors(with_default.parameters)) == []


def test_cli_exit_codes(capsys) -> None:
    code_ok = main(["--text", _SOURCE_EXAMPLE, "--default-width", "60"])
    out_ok = json.loads(capsys.readouterr().out)
    assert code_ok == 0
    assert out_ok["status"] == "ok"

    code_err = main(["--text", _SOURCE_EXAMPLE])
    out_err = json.loads(capsys.readouterr().out)
    assert code_err == 1
    assert out_err["status"] == "error"
