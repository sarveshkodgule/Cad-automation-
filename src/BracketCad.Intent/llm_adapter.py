"""Optional OpenAI-compatible LLM adapter behind BaseIntentParser.

Never required for baseline operation: if no API key is configured or if the
provider times out / fails / returns invalid JSON, this adapter safely redacts
secrets and falls back to the deterministic ``RuleBasedIntentParser``.

Important safety contract:
- LLM output is ALWAYS validated against ``schema.json``.
- Missing required values remain missing (never hallucinated/invented).
- C# DesignValidator remains the authoritative DFM safety gate.
"""

from __future__ import annotations

import json
import os
import re
import urllib.error
import urllib.request
from typing import Any

from intent_parser import (
    BaseIntentParser,
    IntentParseResult,
    RuleBasedIntentParser,
    _load_schema_validator,
)

_SYSTEM_PROMPT = (
    "Extract L-bracket dimensions from the user request into a JSON object with keys: "
    "leg1LengthMm, leg2LengthMm, widthMm, thicknessMm, bendRadiusMm, holeDiameterMm, holesPerLeg. "
    "Convert cm/in/m to millimetres. Use null for any missing, ambiguous, or conflicting value. "
    "Never invent missing dimensions. Return JSON only."
)


def _fallback_update(text: str, current_parameters: dict[str, Any]) -> IntentParseResult:
    from intent_parser import parse_intent_update

    return parse_intent_update(text, current_parameters)


def _redact_secret(text: str, secret: str) -> str:
    if not secret:
        return text
    redacted = text.replace(secret, "[REDACTED]")
    return re.sub(r"Bearer\s+[A-Za-z0-9._\-]+", "Bearer [REDACTED]", redacted, flags=re.I)


class OpenAiCompatibleIntentParser(BaseIntentParser):
    """Schema-constrained LLM extractor with timeout, retries, redaction, and fallback."""

    def __init__(
        self,
        *,
        api_key: str | None = None,
        base_url: str | None = None,
        model: str | None = None,
        timeout_seconds: float | None = None,
        max_retries: int = 1,
        fallback_parser: BaseIntentParser | None = None,
        http_sender: Any | None = None,
    ) -> None:
        self._api_key = api_key if api_key is not None else os.getenv("BRACKETCAD_LLM_API_KEY", "")
        raw_base = base_url or os.getenv("BRACKETCAD_LLM_BASE_URL", "https://api.openai.com/v1")
        self._base_url = raw_base.rstrip("/")
        self._model = model or os.getenv("BRACKETCAD_LLM_MODEL", "gpt-4o-mini")
        env_timeout = os.getenv("BRACKETCAD_LLM_TIMEOUT_SECONDS", "10")
        self._timeout = timeout_seconds if timeout_seconds is not None else float(env_timeout)
        self._max_retries = max(0, max_retries)
        self._fallback = fallback_parser or RuleBasedIntentParser()
        self._http_sender = http_sender

    def parse(
        self,
        text: str,
        *,
        default_width_mm: float | None = None,
        allow_default_bend_radius_to_thickness: bool = False,
        current_parameters: dict[str, Any] | None = None,
    ) -> IntentParseResult:
        if not self._api_key.strip():
            fallback = (
                _fallback_update(text, current_parameters)
                if current_parameters is not None
                else self._fallback.parse(
                    text,
                    default_width_mm=default_width_mm,
                    allow_default_bend_radius_to_thickness=allow_default_bend_radius_to_thickness,
                )
            )
            fallback.warnings.append(
                "No BRACKETCAD_LLM_API_KEY configured; used deterministic rule-based parser."
            )
            return fallback

        user_content = (
            f"Current parameters JSON: {json.dumps(current_parameters)}\n"
            f"Apply this requested change and return the complete updated JSON: {text}"
            if current_parameters is not None
            else text
        )

        payload = {
            "model": self._model,
            "temperature": 0,
            "response_format": {"type": "json_object"},
            "messages": [
                {"role": "system", "content": _SYSTEM_PROMPT},
                {"role": "user", "content": user_content},
            ],
        }

        last_error = ""
        for _ in range(self._max_retries + 1):
            try:
                content = self._send_request(payload)
                extracted = json.loads(content)
                if not isinstance(extracted, dict):
                    raise ValueError("LLM response JSON must be an object.")
                return self._validate_and_finalize(
                    extracted,
                    default_width_mm=default_width_mm,
                    allow_default_bend_radius_to_thickness=allow_default_bend_radius_to_thickness,
                )
            except (
                urllib.error.URLError,
                TimeoutError,
                ValueError,
                KeyError,
                json.JSONDecodeError,
            ) as exc:
                last_error = _redact_secret(str(exc), self._api_key)

        fallback = (
            _fallback_update(text, current_parameters)
            if current_parameters is not None
            else self._fallback.parse(
                text,
                default_width_mm=default_width_mm,
                allow_default_bend_radius_to_thickness=allow_default_bend_radius_to_thickness,
            )
        )
        fallback.warnings.append(
            f"LLM extraction failed ({last_error}); fell back to deterministic rule-based parser."
        )
        return fallback

    def _send_request(self, payload: dict[str, Any]) -> str:
        if self._http_sender is not None:
            return str(self._http_sender(payload, self._timeout))

        endpoint = f"{self._base_url}/chat/completions"
        data = json.dumps(payload).encode("utf-8")
        req = urllib.request.Request(
            endpoint,
            data=data,
            headers={
                "Content-Type": "application/json",
                "Authorization": f"Bearer {self._api_key}",
                "User-Agent": "BracketCad/1.0",
            },
            method="POST",
        )
        with urllib.request.urlopen(req, timeout=self._timeout) as resp:  # noqa: S310
            body = json.loads(resp.read().decode("utf-8"))
        return str(body["choices"][0]["message"]["content"])

    def _validate_and_finalize(
        self,
        extracted: dict[str, Any],
        *,
        default_width_mm: float | None,
        allow_default_bend_radius_to_thickness: bool,
    ) -> IntentParseResult:
        assumptions: list[str] = []
        warnings: list[str] = []
        errors: list[str] = []

        allowed_keys = {
            "leg1LengthMm",
            "leg2LengthMm",
            "widthMm",
            "thicknessMm",
            "bendRadiusMm",
            "holeDiameterMm",
            "holesPerLeg",
        }
        unknown = sorted(set(extracted.keys()) - allowed_keys)
        if unknown:
            errors.append(f"LLM returned unexpected keys: {', '.join(unknown)}.")

        cleaned: dict[str, Any] = {k: extracted.get(k) for k in allowed_keys}

        if cleaned["widthMm"] is None and default_width_mm is not None:
            cleaned["widthMm"] = float(default_width_mm)
            assumptions.append(
                f"widthMm was omitted; applied explicit policy default {default_width_mm:g} mm."
            )

        if (
            cleaned["bendRadiusMm"] is None
            and allow_default_bend_radius_to_thickness
            and isinstance(cleaned["thicknessMm"], (int, float))
        ):
            cleaned["bendRadiusMm"] = float(cleaned["thicknessMm"])
            assumptions.append(
                "bendRadiusMm was omitted; applied explicit policy default "
                f"bendRadiusMm = thicknessMm ({cleaned['thicknessMm']:g} mm)."
            )

        for key in sorted(allowed_keys):
            if cleaned[key] is None:
                errors.append(f"Missing required parameter '{key}'.")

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
            for err in sorted(validator.iter_errors(cleaned), key=lambda e: list(e.path))
        ]
        if schema_errors:
            return IntentParseResult(
                status="error",
                parameters=None,
                assumptions=assumptions,
                warnings=warnings,
                errors=schema_errors,
            )

        warnings.append(f"Extracted via LLM adapter ({self._model}); re-validated against schema.")
        return IntentParseResult(
            status="ok",
            parameters=cleaned,
            assumptions=assumptions,
            warnings=warnings,
            errors=[],
        )
