# -*- coding: utf-8 -*-
"""
The LLM behind one interface (CLAUDE.md section 3): Gemini free tier, Azure OpenAI, or none.

The contract with the model is a FIXED JSON schema (LlmAnalysis below). Every answer is
validated against it and against the taxonomy. A bad answer gets exactly one retry, with the
validation error shown to the model; a second bad answer, a timeout, a network error or a
missing key all mean the same thing - return None, and the caller uses the keyword rules.
The demo never waits on, or breaks because of, an LLM.

Before anything is sent, personal data is stripped (privacy.py). Free-tier providers may use
prompts to improve their products, so the policy in CLAUDE.md is also: only synthetic or
sample text, never real citizen data.

NOTE: the Gemini and Azure request formats here follow their public REST documentation but
have not yet been run against a live key - nobody on the team has one configured. The tests
exercise them through a mocked transport. Treat the first real call as a check.
"""
from __future__ import annotations

import json
import logging
import re
from dataclasses import dataclass
from pathlib import Path
from typing import Literal, Protocol

import httpx
from pydantic import BaseModel, Field, ValidationError, field_validator

from .config import Settings
from .masters import Masters

log = logging.getLogger("fariyad.ai.llm")


# ------------------------------------------------------------------ the fixed schema

class LlmAlternative(BaseModel):
    sub_category: str
    confidence: float = Field(ge=0, le=1)


class LlmAnalysis(BaseModel):
    sub_category: str
    confidence: float = Field(ge=0, le=1)
    priority: Literal["P1", "P2", "P3"] | None = None
    village_mentions: list[str] = Field(default_factory=list, max_length=5)
    days_without_service: int | None = Field(default=None, ge=0, le=3650)
    landmarks: list[str] = Field(default_factory=list, max_length=5)
    summary_gu: str = Field(default="", max_length=400)
    summary_en: str = Field(default="", max_length=400)
    text_gu: str | None = Field(default=None, max_length=5000)
    alternatives: list[LlmAlternative] = Field(default_factory=list, max_length=3)

    @field_validator("sub_category")
    @classmethod
    def _strip(cls, v: str) -> str:
        return v.strip()


def validate_answer(raw: str, masters: Masters) -> LlmAnalysis:
    """Parses and checks one model answer. Raises ValueError with a message the model can act on."""
    text = raw.strip()
    # Models sometimes wrap JSON in a ```json fence even when told not to.
    fence = re.match(r"^```(?:json)?\s*(.*?)\s*```$", text, re.DOTALL)
    if fence:
        text = fence.group(1)

    try:
        data = json.loads(text)
    except json.JSONDecodeError as e:
        raise ValueError(f"The answer was not valid JSON ({e.msg} at position {e.pos}).") from e

    try:
        answer = LlmAnalysis.model_validate(data)
    except ValidationError as e:
        problems = "; ".join(f"{'.'.join(str(p) for p in err['loc'])}: {err['msg']}" for err in e.errors())
        raise ValueError(f"The JSON did not match the schema: {problems}") from e

    if answer.sub_category != "unknown" and answer.sub_category not in masters.sub_categories:
        raise ValueError(
            f"sub_category '{answer.sub_category}' is not one of the allowed codes. "
            "Use exactly one code from the list, or 'unknown'.")

    # Alternatives the model made up are dropped rather than failing the whole answer.
    answer.alternatives = [a for a in answer.alternatives if a.sub_category in masters.sub_categories]
    return answer


# ------------------------------------------------------------------ clients

class LlmClient(Protocol):
    name: str
    model: str

    async def complete_json(self, system: str, user: str) -> str: ...


class LlmUnavailable(Exception):
    """The provider could not be reached or refused the call. Never shown to a citizen."""


@dataclass
class GeminiClient:
    api_key: str
    model: str
    timeout: float = 20.0
    transport: httpx.AsyncBaseTransport | None = None
    name: str = "gemini"

    async def complete_json(self, system: str, user: str) -> str:
        url = f"https://generativelanguage.googleapis.com/v1beta/models/{self.model}:generateContent"
        body = {
            "systemInstruction": {"parts": [{"text": system}]},
            "contents": [{"role": "user", "parts": [{"text": user}]}],
            "generationConfig": {"temperature": 0, "responseMimeType": "application/json"},
        }
        async with httpx.AsyncClient(timeout=self.timeout, transport=self.transport) as client:
            try:
                r = await client.post(url, json=body, headers={"x-goog-api-key": self.api_key})
            except httpx.HTTPError as e:
                raise LlmUnavailable(f"gemini: {type(e).__name__}") from e
        if r.status_code != 200:
            raise LlmUnavailable(f"gemini: HTTP {r.status_code}")
        try:
            return r.json()["candidates"][0]["content"]["parts"][0]["text"]
        except (KeyError, IndexError, TypeError, ValueError) as e:
            raise LlmUnavailable("gemini: unexpected response shape") from e


@dataclass
class AzureOpenAIClient:
    endpoint: str
    api_key: str
    deployment: str
    api_version: str
    timeout: float = 20.0
    transport: httpx.AsyncBaseTransport | None = None
    name: str = "azure_openai"

    @property
    def model(self) -> str:
        return self.deployment

    async def complete_json(self, system: str, user: str) -> str:
        url = f"{self.endpoint}/openai/deployments/{self.deployment}/chat/completions"
        body = {
            "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}],
            "temperature": 0,
            "response_format": {"type": "json_object"},
        }
        async with httpx.AsyncClient(timeout=self.timeout, transport=self.transport) as client:
            try:
                r = await client.post(url, json=body, params={"api-version": self.api_version},
                                      headers={"api-key": self.api_key})
            except httpx.HTTPError as e:
                raise LlmUnavailable(f"azure_openai: {type(e).__name__}") from e
        if r.status_code != 200:
            raise LlmUnavailable(f"azure_openai: HTTP {r.status_code}")
        try:
            return r.json()["choices"][0]["message"]["content"]
        except (KeyError, IndexError, TypeError, ValueError) as e:
            raise LlmUnavailable("azure_openai: unexpected response shape") from e


def build_client(settings: Settings, transport: httpx.AsyncBaseTransport | None = None) -> LlmClient | None:
    """None means 'use the keyword rules' - the normal state with LLM_PROVIDER=none."""
    if not settings.llm_configured:
        return None
    if settings.llm_provider == "gemini":
        return GeminiClient(settings.gemini_api_key, settings.gemini_model,
                            settings.llm_timeout_seconds, transport)
    if settings.llm_provider == "azure_openai":
        return AzureOpenAIClient(settings.azure_openai_endpoint, settings.azure_openai_key,
                                 settings.azure_openai_deployment, settings.azure_openai_api_version,
                                 settings.llm_timeout_seconds, transport)
    return None


# ------------------------------------------------------------------ the prompt

@dataclass(frozen=True)
class Prompt:
    version: str
    system: str


def load_prompt(prompts_dir: Path, masters: Masters) -> Prompt:
    """Reads prompts/analyze.md and fills in the list of allowed sub-category codes."""
    text = (prompts_dir / "analyze.md").read_text(encoding="utf-8")
    m = re.search(r"<!--\s*version:\s*([\w.\-]+)\s*-->", text)
    version = m.group(1) if m else "analyze-unversioned"

    lines = []
    for sub in masters.sub_categories.values():
        cat = masters.categories[sub.category_code]
        lines.append(f"- {sub.code} | {cat.name_en} / {sub.name_en} | {sub.name_gu} | default {sub.default_priority}")
    system = text.replace("{{SUB_CATEGORIES}}", "\n".join(lines))
    return Prompt(version, system)


async def analyse_with_llm(
    client: LlmClient, prompt: Prompt, redacted_text: str, masters: Masters,
) -> tuple[LlmAnalysis | None, int, str | None]:
    """
    (answer or None, attempts made, last error). Two attempts at most: the first, and one
    retry that tells the model what was wrong with its first answer.
    """
    user = f"Complaint:\n{redacted_text}"
    last_error: str | None = None

    for attempt in (1, 2):
        message = user if attempt == 1 else (
            f"{user}\n\nYour previous answer was rejected: {last_error}\n"
            "Answer again with ONLY the JSON object described in the instructions.")
        try:
            raw = await client.complete_json(prompt.system, message)
        except LlmUnavailable as e:
            # A network or provider failure is not something a retry with feedback can fix.
            log.warning("LLM unavailable (%s); falling back to rules", e)
            return None, attempt, str(e)

        try:
            return validate_answer(raw, masters), attempt, None
        except ValueError as e:
            last_error = str(e)
            log.warning("LLM answer rejected on attempt %d: %s", attempt, last_error)

    return None, 2, last_error
