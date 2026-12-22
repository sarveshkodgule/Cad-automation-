"""Offline unit tests for the optional LLM adapter (no external network calls)."""

from __future__ import annotations

import json

from llm_adapter import OpenAiCompatibleIntentParser

_SOURCE_EXAMPLE = (
    "Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, "
    "with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg."
)


def test_llm_adapter_falls_back_when_no_api_key() -> None:
    parser = OpenAiCompatibleIntentParser(api_key="")
    result = parser.parse(_SOURCE_EXAMPLE, default_width_mm=60.0)

    assert result.status == "ok"
    assert result.parameters is not None
    assert result.parameters["leg1LengthMm"] == 200.0
    assert any("deterministic rule-based parser" in w for w in result.warnings)


def test_llm_adapter_accepts_valid_schema_constrained_response() -> None:
    fake_json = json.dumps(
        {
            "leg1LengthMm": 200.0,
            "leg2LengthMm": 120.0,
            "widthMm": None,
            "thicknessMm": 5.0,
            "bendRadiusMm": 4.0,
            "holeDiameterMm": 10.0,
            "holesPerLeg": 3,
        }
    )
    parser = OpenAiCompatibleIntentParser(
        api_key="sk-test-secret-12345",
        model="mock-model",
        http_sender=lambda _payload, _timeout: fake_json,
    )
    result = parser.parse(_SOURCE_EXAMPLE, default_width_mm=60.0)

    assert result.status == "ok"
    assert result.parameters is not None
    assert result.parameters["widthMm"] == 60.0
    assert any("mock-model" in w for w in result.warnings)
    assert any("widthMm" in a for a in result.assumptions)


def test_llm_adapter_redacts_secret_and_falls_back_on_error() -> None:
    secret = "sk-super-secret-value-999"

    def failing_sender(_payload, _timeout):
        raise ValueError(f"Auth error with Bearer {secret}")

    parser = OpenAiCompatibleIntentParser(
        api_key=secret,
        max_retries=0,
        http_sender=failing_sender,
    )
    result = parser.parse(_SOURCE_EXAMPLE, default_width_mm=60.0)

    assert result.status == "ok"
    joined = " ".join(result.warnings)
    assert secret not in joined
    assert "[REDACTED]" in joined
    assert "fell back to deterministic rule-based parser" in joined


def test_llm_adapter_rejects_missing_required_fields() -> None:
    incomplete = json.dumps(
        {
            "leg1LengthMm": 200.0,
            "leg2LengthMm": 120.0,
            "widthMm": 60.0,
            "thicknessMm": None,
            "bendRadiusMm": 4.0,
            "holeDiameterMm": 10.0,
            "holesPerLeg": 3,
        }
    )
    parser = OpenAiCompatibleIntentParser(
        api_key="sk-mock",
        http_sender=lambda _payload, _timeout: incomplete,
    )
    result = parser.parse("incomplete")

    assert result.status == "error"
    assert result.parameters is None
    assert any("thicknessMm" in e for e in result.errors)
