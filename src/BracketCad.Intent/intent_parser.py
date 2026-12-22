"""Deterministic rule-based NLP intent parser for parametric L-bracket requests.

Converts plain-English engineering requests into a strict JSON envelope validated
against ``schema.json``. No external LLM API key is required for baseline operation.

Safety guarantees:
- Extracts only contextually matched engineering dimensions (ignores unrelated numbers).
- Normalizes supported units (mm, cm, in/inch, m) to millimetres; rejects unknown units.
- Detects missing, ambiguous, conflicting, and non-positive values instead of guessing.
- Never silently applies defaults: omitted ``widthMm`` or ``bendRadiusMm`` are only
  defaulted when explicitly enabled via policy flags, and every default is disclosed
  in ``assumptions``.
- Output is always treated as untrusted input by the C# .NET domain boundary.
"""

from __future__ import annotations

import argparse
import json
import math
import os
import re
import sys
from abc import ABC, abstractmethod
from dataclasses import asdict, dataclass, field
from pathlib import Path
from typing import Any

from jsonschema import Draft202012Validator

_SCHEMA_PATH = Path(__file__).with_name("schema.json")
_REPO_ROOT = Path(__file__).resolve().parents[2]


def _load_dotenv(env_path: Path | None = None) -> None:
    """Load key=value pairs from repo-root .env without overriding existing OS env vars."""
    path = env_path or (_REPO_ROOT / ".env")
    if not path.is_file():
        return
    for raw in path.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        key = key.strip()
        value = value.strip().strip('"').strip("'")
        if key and key not in os.environ:
            os.environ[key] = value

_UNIT_TO_MM: dict[str, float] = {
    "mm": 1.0,
    "millimeter": 1.0,
    "millimeters": 1.0,
    "millimetre": 1.0,
    "millimetres": 1.0,
    "cm": 10.0,
    "centimeter": 10.0,
    "centimeters": 10.0,
    "centimetre": 10.0,
    "centimetres": 10.0,
    "m": 1000.0,
    "meter": 1000.0,
    "meters": 1000.0,
    "metre": 1000.0,
    "metres": 1000.0,
    "in": 25.4,
    "inch": 25.4,
    "inches": 25.4,
    '"': 25.4,
}


def _num(name: str) -> str:
    return rf"(?P<{name}>-?\d+(?:\.\d+)?)"


def _unit(name: str) -> str:
    return (
        rf"(?P<{name}>mm|millimet(?:er|re)s?|cm|centimet(?:er|re)s?|"
        r'inch(?:es)?|in|m|met(?:er|re)s?|"|ft|feet|foot|yd|yard|yards|px|pt)?'
    )


_PAIR_LEG_PATTERN = re.compile(
    rf"(?:l[- ]?bracket|bracket|legs?)\s*(?:of|size|measuring)?\s*"
    rf"{_num('a')}\s*{_unit('ua')}\s*(?:by|x|×)\s*{_num('b')}\s*{_unit('ub')}",
    re.IGNORECASE,
)

_EXPLICIT_L1_PATTERNS = (
    re.compile(
        rf"\b(?:l1|leg\s*1|vertical\s+leg)\s*(?:length)?\s*(?:is|of|=|:)?\s*"
        rf"{_num('v')}\s*{_unit('u')}",
        re.IGNORECASE,
    ),
)

_EXPLICIT_L2_PATTERNS = (
    re.compile(
        rf"\b(?:l2|leg\s*2|horizontal\s+leg)\s*(?:length)?\s*(?:is|of|=|:)?\s*"
        rf"{_num('v')}\s*{_unit('u')}",
        re.IGNORECASE,
    ),
)

_WIDTH_PATTERNS = (
    re.compile(
        rf"\b(?:width|w|extrusion\s+width)\s*(?:is|of|=|:)?\s*{_num('v')}\s*{_unit('u')}",
        re.IGNORECASE,
    ),
    re.compile(rf"{_num('v')}\s*{_unit('u')}\s*(?:wide|width)\b", re.IGNORECASE),
)

_THICKNESS_PATTERNS = (
    re.compile(
        rf"\b(?:thickness|sheet\s+thickness|wall\s+thickness|t)\s*(?:is|of|=|:)?\s*"
        rf"{_num('v')}\s*{_unit('u')}",
        re.IGNORECASE,
    ),
    re.compile(rf"{_num('v')}\s*{_unit('u')}\s*(?:thick|thickness)\b", re.IGNORECASE),
)

_BEND_RADIUS_PATTERNS = (
    re.compile(
        rf"\b(?:inner\s+)?bend\s+radius\s*(?:is|of|=|:)?\s*{_num('v')}\s*{_unit('u')}",
        re.IGNORECASE,
    ),
    re.compile(
        rf"\b(?:inner\s+)?radius\s*(?:is|of|=|:)?\s*{_num('v')}\s*{_unit('u')}",
        re.IGNORECASE,
    ),
    re.compile(rf"\br\s*(?:=|:)\s*{_num('v')}\s*{_unit('u')}", re.IGNORECASE),
)

_HOLE_DIAMETER_PATTERNS = (
    re.compile(
        rf"\b(?:mounting[- ]+)?holes?\s+(?:of|with|diameter|dia\.?)\s*"
        rf"{_num('v')}\s*{_unit('u')}(?:\s*(?:diameter|dia\.?|wide))?",
        re.IGNORECASE,
    ),
    re.compile(
        rf"\b(?:hole\s+)?(?:diameter|dia\.?|d)\s*(?:is|of|=|:)?\s*{_num('v')}\s*{_unit('u')}",
        re.IGNORECASE,
    ),
    re.compile(
        rf"{_num('v')}\s*{_unit('u')}\s*(?:diameter|dia\.?)\b",
        re.IGNORECASE,
    ),
    re.compile(
        rf"\b(?:-?\d+)\s*(?:x\s+)?(?:mounting[- ]+)?"
        rf"{_num('v')}\s*{_unit('u')}\s*(?:diameter\s+)?holes?\b",
        re.IGNORECASE,
    ),
)

_HOLE_COUNT_PATTERNS = (
    re.compile(
        r"\b(?P<v>-?\d+(?:\.\d+)?)\s*(?:mounting[- ]+)?holes?\b",
        re.IGNORECASE,
    ),
    re.compile(
        r"\b(?:holes?\s+per\s+leg|n)\s*(?:is|of|=|:)?\s*(?P<v>-?\d+(?:\.\d+)?)\b",
        re.IGNORECASE,
    ),
)


@dataclass(slots=True)
class IntentParseResult:
    """Structured result envelope returned by the intent parser."""

    status: str
    parameters: dict[str, Any] | None
    assumptions: list[str] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)
    errors: list[str] = field(default_factory=list)

    def to_dict(self) -> dict[str, Any]:
        return asdict(self)


class BaseIntentParser(ABC):
    """Provider-agnostic interface for natural-language to bracket JSON parsers."""

    @abstractmethod
    def parse(
        self,
        text: str,
        *,
        default_width_mm: float | None = None,
        allow_default_bend_radius_to_thickness: bool = False,
    ) -> IntentParseResult:
        """Extract bracket parameters from a natural-language request."""


def _load_schema_validator() -> Draft202012Validator:
    schema = json.loads(_SCHEMA_PATH.read_text(encoding="utf-8"))
    return Draft202012Validator(schema)


def _normalize_length_mm(
    raw_value: str,
    raw_unit: str | None,
    param_name: str,
    errors: list[str],
    warnings: list[str],
) -> float | None:
    try:
        value = float(raw_value)
    except ValueError:
        errors.append(f"Invalid numeric value '{raw_value}' for {param_name}.")
        return None

    if not math.isfinite(value):
        errors.append(f"Non-finite value '{raw_value}' for {param_name}.")
        return None

    if value <= 0:
        errors.append(f"Parameter '{param_name}' must be > 0 (found {raw_value}).")
        return None

    unit = (raw_unit or "").strip().lower()
    if not unit:
        errors.append(
            f"Missing unit for '{param_name}' (value {raw_value}). Specify mm, cm, in, or m."
        )
        return None

    if unit not in _UNIT_TO_MM:
        errors.append(
            f"Unsupported unit '{raw_unit}' for '{param_name}'. Supported units: mm, cm, in, m."
        )
        return None

    factor = _UNIT_TO_MM[unit]
    normalized = round(value * factor, 6)
    if factor != 1.0:
        warnings.append(f"Converted {param_name} from {raw_value} {unit} to {normalized:g} mm.")
    return normalized


def _dedupe_close(values: list[float], tol: float = 1e-4) -> list[float]:
    unique: list[float] = []
    for v in values:
        if not any(math.isclose(v, existing, abs_tol=tol) for existing in unique):
            unique.append(v)
    return unique


def _extract_length_field(
    text: str,
    patterns: tuple[re.Pattern[str], ...],
    param_name: str,
    errors: list[str],
    warnings: list[str],
) -> float | None:
    matches: list[float] = []
    for pattern in patterns:
        for match in pattern.finditer(text):
            normalized = _normalize_length_mm(
                match.group("v"),
                match.group("u"),
                param_name,
                errors,
                warnings,
            )
            if normalized is not None:
                matches.append(normalized)

    unique = _dedupe_close(matches)
    if len(unique) > 1:
        formatted = ", ".join(f"{v:g} mm" for v in unique)
        errors.append(
            f"Conflicting values detected for '{param_name}': {formatted}. Please clarify."
        )
        return None
    return unique[0] if unique else None


def _extract_hole_count(text: str, errors: list[str]) -> int | None:
    values: list[float] = []
    for pattern in _HOLE_COUNT_PATTERNS:
        for match in pattern.finditer(text):
            raw = match.group("v")
            try:
                val = float(raw)
            except ValueError:
                errors.append(f"Invalid hole count '{raw}'.")
                continue

            if not val.is_integer():
                errors.append(f"Parameter 'holesPerLeg' must be an integer (found {raw}).")
                continue

            ival = int(val)
            if ival < 1:
                errors.append(f"Parameter 'holesPerLeg' must be >= 1 (found {ival}).")
                continue

            values.append(float(ival))

    unique = _dedupe_close(values)
    if len(unique) > 1:
        formatted = ", ".join(str(int(v)) for v in unique)
        errors.append(
            f"Conflicting values detected for 'holesPerLeg': {formatted}. Please clarify."
        )
        return None
    return int(unique[0]) if unique else None


class RuleBasedIntentParser(BaseIntentParser):
    """Deterministic regex/rule-based parser requiring zero external API keys."""

    def parse(
        self,
        text: str,
        *,
        default_width_mm: float | None = None,
        allow_default_bend_radius_to_thickness: bool = False,
    ) -> IntentParseResult:
        errors: list[str] = []
        warnings: list[str] = []
        assumptions: list[str] = []

        if not text or not text.strip():
            return IntentParseResult(
                status="error",
                parameters=None,
                errors=["Input request text is empty."],
            )

        cleaned = text.strip()

        # 1. Leg lengths (explicit L1/L2 or "200mm by 120mm" pair)
        leg1 = _extract_length_field(
            cleaned, _EXPLICIT_L1_PATTERNS, "leg1LengthMm", errors, warnings
        )
        leg2 = _extract_length_field(
            cleaned, _EXPLICIT_L2_PATTERNS, "leg2LengthMm", errors, warnings
        )

        pair_values: list[tuple[float, float]] = []
        for match in _PAIR_LEG_PATTERN.finditer(cleaned):
            raw_ua = match.group("ua")
            raw_ub = match.group("ub")
            # Allow shorthand like "200 by 120mm" where the shared trailing unit applies to both
            unit_a = raw_ua or raw_ub
            unit_b = raw_ub or raw_ua
            val_a = _normalize_length_mm(match.group("a"), unit_a, "leg1LengthMm", errors, warnings)
            val_b = _normalize_length_mm(match.group("b"), unit_b, "leg2LengthMm", errors, warnings)
            if val_a is not None and val_b is not None:
                pair_values.append((val_a, val_b))

        unique_pairs: list[tuple[float, float]] = []
        for pair in pair_values:
            if not any(
                math.isclose(pair[0], p[0], abs_tol=1e-4)
                and math.isclose(pair[1], p[1], abs_tol=1e-4)
                for p in unique_pairs
            ):
                unique_pairs.append(pair)

        if len(unique_pairs) > 1:
            formatted = ", ".join(f"{a:g}x{b:g} mm" for a, b in unique_pairs)
            errors.append(f"Conflicting leg dimension pairs detected: {formatted}. Please clarify.")
        elif len(unique_pairs) == 1:
            pair_a, pair_b = unique_pairs[0]
            if leg1 is not None and not math.isclose(leg1, pair_a, abs_tol=1e-4):
                errors.append(
                    f"Conflicting values detected for 'leg1LengthMm': {leg1:g} mm vs {pair_a:g} mm."
                )
            elif leg1 is None:
                leg1 = pair_a

            if leg2 is not None and not math.isclose(leg2, pair_b, abs_tol=1e-4):
                errors.append(
                    f"Conflicting values detected for 'leg2LengthMm': {leg2:g} mm vs {pair_b:g} mm."
                )
            elif leg2 is None:
                leg2 = pair_b

        # 2. Other scalar parameters
        width = _extract_length_field(cleaned, _WIDTH_PATTERNS, "widthMm", errors, warnings)
        thickness = _extract_length_field(
            cleaned, _THICKNESS_PATTERNS, "thicknessMm", errors, warnings
        )
        bend_radius = _extract_length_field(
            cleaned, _BEND_RADIUS_PATTERNS, "bendRadiusMm", errors, warnings
        )
        hole_diameter = _extract_length_field(
            cleaned, _HOLE_DIAMETER_PATTERNS, "holeDiameterMm", errors, warnings
        )
        holes_per_leg = _extract_hole_count(cleaned, errors)

        # 3. Apply explicit, disclosed defaults only when enabled
        if width is None and default_width_mm is not None:
            if not math.isfinite(default_width_mm) or default_width_mm <= 0:
                errors.append(f"Configured default_width_mm must be > 0 (got {default_width_mm}).")
            else:
                width = round(float(default_width_mm), 6)
                assumptions.append(
                    f"widthMm was omitted; applied explicit policy default {width:g} mm."
                )

        if bend_radius is None and allow_default_bend_radius_to_thickness and thickness is not None:
            bend_radius = thickness
            assumptions.append(
                "bendRadiusMm was omitted; applied explicit policy default "
                f"bendRadiusMm = thicknessMm ({thickness:g} mm)."
            )

        # 4. Report missing required fields without guessing
        required_map = {
            "leg1LengthMm": leg1,
            "leg2LengthMm": leg2,
            "widthMm": width,
            "thicknessMm": thickness,
            "bendRadiusMm": bend_radius,
            "holeDiameterMm": hole_diameter,
            "holesPerLeg": holes_per_leg,
        }
        for name, val in required_map.items():
            if val is None and not any(name in err for err in errors):
                if name == "widthMm":
                    errors.append(
                        "Missing required parameter 'widthMm'. Specify width in the request "
                        "or pass --default-width."
                    )
                elif name == "bendRadiusMm":
                    errors.append(
                        "Missing required parameter 'bendRadiusMm'. Specify bend radius "
                        "or pass --default-bend-radius-to-thickness."
                    )
                else:
                    errors.append(f"Missing required parameter '{name}'.")

        if errors:
            return IntentParseResult(
                status="error",
                parameters=None,
                assumptions=assumptions,
                warnings=warnings,
                errors=errors,
            )

        parameters: dict[str, Any] = {
            "leg1LengthMm": leg1,
            "leg2LengthMm": leg2,
            "widthMm": width,
            "thicknessMm": thickness,
            "bendRadiusMm": bend_radius,
            "holeDiameterMm": hole_diameter,
            "holesPerLeg": holes_per_leg,
        }

        # 5. Validate output against strict JSON schema
        validator = _load_schema_validator()
        schema_errors = [
            f"Schema validation error at '{'/'.join(str(p) for p in err.path) or 'root'}': "
            f"{err.message}"
            for err in sorted(validator.iter_errors(parameters), key=lambda e: list(e.path))
        ]
        if schema_errors:
            return IntentParseResult(
                status="error",
                parameters=None,
                assumptions=assumptions,
                warnings=warnings,
                errors=schema_errors,
            )

        return IntentParseResult(
            status="ok",
            parameters=parameters,
            assumptions=assumptions,
            warnings=warnings,
            errors=[],
        )


def _extract_partial_fields(
    cleaned: str,
    errors: list[str],
    warnings: list[str],
) -> dict[str, Any]:
    """Extract any explicitly stated absolute fields (without requiring all 7)."""
    leg1 = _extract_length_field(cleaned, _EXPLICIT_L1_PATTERNS, "leg1LengthMm", errors, warnings)
    leg2 = _extract_length_field(cleaned, _EXPLICIT_L2_PATTERNS, "leg2LengthMm", errors, warnings)

    pair_values: list[tuple[float, float]] = []
    for match in _PAIR_LEG_PATTERN.finditer(cleaned):
        raw_ua = match.group("ua")
        raw_ub = match.group("ub")
        unit_a = raw_ua or raw_ub
        unit_b = raw_ub or raw_ua
        val_a = _normalize_length_mm(match.group("a"), unit_a, "leg1LengthMm", errors, warnings)
        val_b = _normalize_length_mm(match.group("b"), unit_b, "leg2LengthMm", errors, warnings)
        if val_a is not None and val_b is not None:
            pair_values.append((val_a, val_b))

    unique_pairs: list[tuple[float, float]] = []
    for pair in pair_values:
        if not any(
            math.isclose(pair[0], p[0], abs_tol=1e-4) and math.isclose(pair[1], p[1], abs_tol=1e-4)
            for p in unique_pairs
        ):
            unique_pairs.append(pair)

    if len(unique_pairs) > 1:
        formatted = ", ".join(f"{a:g}x{b:g} mm" for a, b in unique_pairs)
        errors.append(f"Conflicting leg dimension pairs detected: {formatted}. Please clarify.")
    elif len(unique_pairs) == 1:
        pair_a, pair_b = unique_pairs[0]
        if leg1 is not None and not math.isclose(leg1, pair_a, abs_tol=1e-4):
            errors.append(
                f"Conflicting values detected for 'leg1LengthMm': {leg1:g} mm vs {pair_a:g} mm."
            )
        elif leg1 is None:
            leg1 = pair_a

        if leg2 is not None and not math.isclose(leg2, pair_b, abs_tol=1e-4):
            errors.append(
                f"Conflicting values detected for 'leg2LengthMm': {leg2:g} mm vs {pair_b:g} mm."
            )
        elif leg2 is None:
            leg2 = pair_b

    return {
        "leg1LengthMm": leg1,
        "leg2LengthMm": leg2,
        "widthMm": _extract_length_field(cleaned, _WIDTH_PATTERNS, "widthMm", errors, warnings),
        "thicknessMm": _extract_length_field(
            cleaned, _THICKNESS_PATTERNS, "thicknessMm", errors, warnings
        ),
        "bendRadiusMm": _extract_length_field(
            cleaned, _BEND_RADIUS_PATTERNS, "bendRadiusMm", errors, warnings
        ),
        "holeDiameterMm": _extract_length_field(
            cleaned, _HOLE_DIAMETER_PATTERNS, "holeDiameterMm", errors, warnings
        ),
        "holesPerLeg": _extract_hole_count(cleaned, errors),
    }


_PARAM_ALIASES: list[tuple[str, str, bool]] = [
    (r"(?:l1|leg\s*1|vertical\s+leg)(?:\s+length)?", "leg1LengthMm", False),
    (r"(?:l2|leg\s*2|horizontal\s+leg)(?:\s+length)?", "leg2LengthMm", False),
    (r"(?:width|extrusion\s+width|w)", "widthMm", False),
    (r"(?:thickness|sheet\s+thickness|wall\s+thickness|t)", "thicknessMm", False),
    (r"(?:inner\s+bend\s+radius|bend\s+radius|inner\s+radius|radius|r)", "bendRadiusMm", False),
    (r"(?:hole\s+diameter|hole\s+size|hole\s+dia\.?|diameter|d)", "holeDiameterMm", False),
    (r"(?:holes?\s+per\s+leg|holes?|mounting\s+holes?|n)", "holesPerLeg", True),
]


def _apply_relative_updates(
    cleaned: str,
    params: dict[str, Any],
    errors: list[str],
    warnings: list[str],
) -> set[str]:
    """Apply natural relative deltas like 'increase width by 20mm' or 'add 1 more hole'."""
    changed: set[str] = set()
    for alias, field_name, is_int in _PARAM_ALIASES:
        # Pattern: (increase|decrease|reduce|add|remove|subtract) <param> by <val><unit>
        pat_by = re.compile(
            rf"\b(?P<op>increase|grow|raise|add|decrease|reduce|lower|subtract|shrink|remove)"
            rf"\s+(?:the\s+)?{alias}\s+(?:by\s+)?{_num('v')}\s*{_unit('u')}",
            re.IGNORECASE,
        )
        for m in pat_by.finditer(cleaned):
            op = m.group("op").lower()
            sign = 1.0 if op in {"increase", "grow", "raise", "add"} else -1.0
            if is_int:
                try:
                    delta_f = float(m.group("v"))
                except ValueError:
                    continue
                if not delta_f.is_integer() or delta_f <= 0:
                    errors.append(f"Relative change for '{field_name}' must be a positive integer.")
                    continue
                new_val = int(params[field_name]) + int(sign * delta_f)
                if new_val < 1:
                    errors.append(
                        f"Parameter '{field_name}' would become {new_val} (must be >= 1)."
                    )
                    continue
                params[field_name] = new_val
                warnings.append(f"Updated {field_name} by {int(sign * delta_f):+d} to {new_val}.")
                changed.add(field_name)
            else:
                delta_mm = _normalize_length_mm(
                    m.group("v"), m.group("u") or "mm", field_name, errors, warnings
                )
                if delta_mm is None:
                    continue
                new_val = round(float(params[field_name]) + sign * delta_mm, 6)
                if new_val <= 0:
                    errors.append(
                        f"Parameter '{field_name}' would become {new_val:g} mm (must be > 0)."
                    )
                    continue
                params[field_name] = new_val
                warnings.append(
                    f"Updated {field_name} by {sign * delta_mm:+g} mm to {new_val:g} mm."
                )
                changed.add(field_name)

        # Pattern: (double|halve) (the) <param>
        pat_scale = re.compile(
            rf"\b(?P<op>double|halve)\s+(?:the\s+)?{alias}\b",
            re.IGNORECASE,
        )
        for m in pat_scale.finditer(cleaned):
            op = m.group("op").lower()
            factor = 2.0 if op == "double" else 0.5
            raw_new = float(params[field_name]) * factor
            if is_int:
                new_int = max(1, round(raw_new))
                params[field_name] = new_int
                warnings.append(f"{op.capitalize()}d {field_name} to {new_int}.")
            else:
                params[field_name] = round(raw_new, 6)
                warnings.append(f"{op.capitalize()}d {field_name} to {params[field_name]:g} mm.")
            changed.add(field_name)

        # Pattern for "add/remove <N> (more) hole(s)"
        if is_int:
            pat_holes = re.compile(
                r"\b(?P<op>add|remove|delete)\s+(?P<v>\d+)\s+"
                r"(?:more\s+)?(?:mounting[- ]+)?holes?\b",
                re.IGNORECASE,
            )
            for m in pat_holes.finditer(cleaned):
                op = m.group("op").lower()
                sign = 1 if op == "add" else -1
                delta = int(m.group("v"))
                new_val = int(params[field_name]) + sign * delta
                if new_val < 1:
                    errors.append(
                        f"Parameter '{field_name}' would become {new_val} (must be >= 1)."
                    )
                    continue
                params[field_name] = new_val
                warnings.append(f"Updated {field_name} by {sign * delta:+d} to {new_val}.")
                changed.add(field_name)

        # Pattern for "make <param> <val><unit> longer/shorter/wider/thicker/bigger/smaller"
        if not is_int:
            pat_adj = re.compile(
                rf"\b{alias}\s+{_num('v')}\s*{_unit('u')}\s*"
                rf"(?P<dir>longer|shorter|wider|narrower|thicker|thinner|bigger|larger|smaller)\b",
                re.IGNORECASE,
            )
            for m in pat_adj.finditer(cleaned):
                direction = m.group("dir").lower()
                sign = (
                    1.0 if direction in {"longer", "wider", "thicker", "bigger", "larger"} else -1.0
                )
                delta_mm = _normalize_length_mm(
                    m.group("v"), m.group("u") or "mm", field_name, errors, warnings
                )
                if delta_mm is None:
                    continue
                new_val = round(float(params[field_name]) + sign * delta_mm, 6)
                if new_val <= 0:
                    errors.append(
                        f"Parameter '{field_name}' would become {new_val:g} mm (must be > 0)."
                    )
                    continue
                params[field_name] = new_val
                warnings.append(
                    f"Updated {field_name} by {sign * delta_mm:+g} mm to {new_val:g} mm."
                )
                changed.add(field_name)

    return changed


def parse_intent_update(
    text: str,
    current_parameters: dict[str, Any],
) -> IntentParseResult:
    """Apply incremental natural-language changes dynamically onto current parameters."""
    errors: list[str] = []
    warnings: list[str] = []
    assumptions: list[str] = []

    if not text or not text.strip():
        return IntentParseResult(
            status="error",
            parameters=None,
            errors=["Input update text is empty."],
        )

    cleaned = text.strip()
    updated = dict(current_parameters)

    # First apply relative deltas ("increase width by 20mm", "add 1 more hole", "double radius").
    changed = _apply_relative_updates(cleaned, updated, errors, warnings)

    # Support "swap legs" dynamically.
    if re.search(r"\bswap\s+(?:the\s+)?legs\b", cleaned, re.IGNORECASE):
        updated["leg1LengthMm"], updated["leg2LengthMm"] = (
            updated["leg2LengthMm"],
            updated["leg1LengthMm"],
        )
        warnings.append("Swapped leg1LengthMm and leg2LengthMm.")
        changed.update({"leg1LengthMm", "leg2LengthMm"})

    # Apply explicit absolute overrides for fields NOT already modified by a relative delta
    # (so mixed sentences like "increase width by 20mm and set thickness to 8mm" apply BOTH).
    partials = _extract_partial_fields(cleaned, errors, warnings)
    for key, val in partials.items():
        if val is not None and key not in changed:
            prev = updated.get(key)
            updated[key] = val
            changed.add(key)
            if prev != val:
                warnings.append(f"Changed {key} from {prev} to {val}.")

    if not changed and not errors:
        return IntentParseResult(
            status="error",
            parameters=None,
            warnings=warnings,
            errors=[
                "Could not identify which dimension to change. Try e.g. "
                "'make thickness 8mm', 'increase width by 20mm', or 'add 1 more hole'."
            ],
        )

    if errors:
        return IntentParseResult(
            status="error",
            parameters=None,
            assumptions=assumptions,
            warnings=warnings,
            errors=errors,
        )

    validator = _load_schema_validator()
    schema_errors = [
        f"Schema validation error at '{'/'.join(str(p) for p in err.path) or 'root'}': "
        f"{err.message}"
        for err in sorted(validator.iter_errors(updated), key=lambda e: list(e.path))
    ]
    if schema_errors:
        return IntentParseResult(
            status="error",
            parameters=None,
            assumptions=assumptions,
            warnings=warnings,
            errors=schema_errors,
        )

    return IntentParseResult(
        status="ok",
        parameters=updated,
        assumptions=assumptions,
        warnings=warnings,
        errors=[],
    )


def parse_intent(
    text: str,
    *,
    default_width_mm: float | None = None,
    allow_default_bend_radius_to_thickness: bool = False,
) -> IntentParseResult:
    """Convenience wrapper around the default deterministic rule-based parser."""
    parser = RuleBasedIntentParser()
    return parser.parse(
        text,
        default_width_mm=default_width_mm,
        allow_default_bend_radius_to_thickness=allow_default_bend_radius_to_thickness,
    )


def main(argv: list[str] | None = None) -> int:
    _load_dotenv()
    arg_parser = argparse.ArgumentParser(
        description="Parse a natural-language L-bracket request into strict JSON."
    )
    arg_parser.add_argument("--text", required=True, help="Plain-English bracket request.")
    arg_parser.add_argument(
        "--default-width",
        type=float,
        default=None,
        help="Optional explicit default width (mm) if omitted from text.",
    )
    arg_parser.add_argument(
        "--default-bend-radius-to-thickness",
        action="store_true",
        help="Allow omitted bendRadiusMm to default to thicknessMm (disclosed in assumptions).",
    )
    arg_parser.add_argument(
        "--current-json",
        type=str,
        default=None,
        help="Optional current parameters JSON to apply incremental natural-language edits.",
    )
    args = arg_parser.parse_args(argv)

    if args.current_json:
        try:
            current_params = json.loads(args.current_json)
            if not isinstance(current_params, dict):
                raise ValueError("--current-json must be a JSON object.")
        except (ValueError, json.JSONDecodeError) as exc:
            err_result = IntentParseResult(
                status="error", parameters=None, errors=[f"Invalid --current-json: {exc}"]
            )
            print(json.dumps(err_result.to_dict(), indent=2))
            return 1
        # Auto-select LLM adapter when API key is configured; deterministic fallback otherwise.
        if os.getenv("BRACKETCAD_LLM_API_KEY", "").strip():
            from llm_adapter import OpenAiCompatibleIntentParser

            result = OpenAiCompatibleIntentParser().parse(
                args.text,
                current_parameters=current_params,
            )
        else:
            result = parse_intent_update(args.text, current_params)
    elif os.getenv("BRACKETCAD_LLM_API_KEY", "").strip():
        from llm_adapter import OpenAiCompatibleIntentParser

        result = OpenAiCompatibleIntentParser().parse(
            args.text,
            default_width_mm=args.default_width,
            allow_default_bend_radius_to_thickness=args.default_bend_radius_to_thickness,
        )
    else:
        result = parse_intent(
            args.text,
            default_width_mm=args.default_width,
            allow_default_bend_radius_to_thickness=args.default_bend_radius_to_thickness,
        )
    print(json.dumps(result.to_dict(), indent=2))
    return 0 if result.status == "ok" else 1


if __name__ == "__main__":
    sys.exit(main())
