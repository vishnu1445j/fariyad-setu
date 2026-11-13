# -*- coding: utf-8 -*-
"""
The /ai/analyze pipeline, in the order CLAUDE.md section 6 gives it:

  normalise -> (strip personal data -> LLM, with the fixed schema)  or  keyword rules
            -> fuzzy-match the village -> safety words override -> confidence rule

What the LLM is trusted with and what it is not:
  - it may choose the sub-category and write the summaries
  - it may NOT lower a safety priority: the safety rules run after it and always win
  - it never sees personal data
  - if it is missing, slow, wrong or broken, the keyword rules answer instead, and the
    response says so (engine + fallback_reason), so nobody mistakes one for the other
"""
from __future__ import annotations

import time
from dataclasses import dataclass

from pydantic import BaseModel, Field

from . import rules, safety, villages
from .llm import LlmClient, Prompt, analyse_with_llm
from .masters import Masters
from .normalize import normalise
from .privacy import strip_pii

AUTO_ROUTE_THRESHOLD = rules.AUTO_ROUTE_THRESHOLD

# When a safety phrase is the ONLY evidence about the subject - the classifier found nothing
# at all - this is how sure we are: the phrases are specific multi-word danger signals.
SAFETY_FORCED_CONFIDENCE = 0.90

_PRIORITY_RANK = {"P1": 1, "P2": 2, "P3": 3}


# ------------------------------------------------------------------ response shape

class VillageCandidateOut(BaseModel):
    code: str
    name_gu: str
    name_en: str
    score: float
    accepted: bool


class SuggestionOut(BaseModel):
    sub_category: str
    category: str
    name_gu: str
    name_en: str
    confidence: float


class SafetyOut(BaseModel):
    code: str
    reason_gu: str
    reason_en: str
    evidence: str


class Entities(BaseModel):
    days_without_service: int | None = None
    landmarks: list[str] = Field(default_factory=list)
    personal_data_removed: list[str] = Field(default_factory=list)


class AnalyzeResponse(BaseModel):
    category: str | None
    category_name_gu: str | None
    sub_category: str | None
    sub_category_name_gu: str | None
    priority: str | None
    confidence: float
    auto_route: bool
    village_candidates: list[VillageCandidateOut]
    entities: Entities
    summary_gu: str
    summary_en: str
    text_gu: str
    script: str
    engine: str
    model_version: str
    safety_override: SafetyOut | None
    suggestions: list[SuggestionOut]
    llm_attempts: int = 0
    fallback_reason: str | None = None
    processing_ms: int = 0


@dataclass
class Analyzer:
    masters: Masters
    llm: LlmClient | None
    prompt: Prompt | None

    async def analyse(self, text: str) -> AnalyzeResponse:
        started = time.perf_counter()
        script, text_gu = normalise(text)
        redacted, pii_kinds = strip_pii(text)

        rules_result = rules.classify(text, text_gu, self.masters)

        engine = "rules"
        model_version = f"rules:{self.masters.version}"
        fallback_reason: str | None = None if self.llm else "no LLM configured (LLM_PROVIDER=none or key empty)"
        attempts = 0

        sub_code: str | None = rules_result.top.sub_category if rules_result.top else None
        confidence = rules_result.confidence
        llm_priority: str | None = None
        days: int | None = None
        landmarks: list[str] = []
        mentions: list[str] = []
        summary_gu = summary_en = ""
        suggestions = [(s.sub_category, s.confidence) for s in rules_result.suggestions]

        if self.llm is not None and self.prompt is not None:
            answer, attempts, error = await analyse_with_llm(self.llm, self.prompt, redacted, self.masters)
            if answer is not None:
                engine = self.llm.name
                model_version = f"{self.llm.name}:{self.llm.model}:{self.prompt.version}"
                fallback_reason = None
                sub_code = None if answer.sub_category == "unknown" else answer.sub_category
                confidence = answer.confidence if sub_code else 0.0
                llm_priority = answer.priority
                days = answer.days_without_service
                landmarks = answer.landmarks
                mentions = answer.village_mentions
                summary_gu, summary_en = answer.summary_gu, answer.summary_en
                if answer.text_gu and script in ("roman", "mixed"):
                    text_gu = answer.text_gu
                # The model's own top 3, then the rules' to fill any gap.
                llm_suggestions = ([(sub_code, confidence)] if sub_code else []) + \
                    [(a.sub_category, a.confidence) for a in answer.alternatives]
                seen = {c for c, _ in llm_suggestions}
                suggestions = llm_suggestions + [s for s in suggestions if s[0] not in seen]
            else:
                fallback_reason = f"LLM failed after {attempts} attempt(s): {error}"

        # ---- safety words override the model
        hits = safety.check(text, text_gu, self.masters)
        safety_hit = hits[0] if hits else None
        if safety_hit is not None:
            # The safety rule ALWAYS sets P1 (below). It changes the SUBJECT only when that
            # cannot make an honest doubt look like certainty:
            #   - the classifier found nothing at all: the danger phrase is the only evidence
            #   - the classifier picked a sibling in the same category: the safety subject is
            #     the more specific of the two ("sewage near a school" over "drainage"), and
            #     the confidence is left exactly as it was
            # If the classifier was torn between different categories - "dirty water ... the
            # children have diarrhoea" is water AND health - it stays torn: a human picks,
            # but at P1, at the top of the triage queue, with the safety subject offered.
            forced = safety_hit.force_sub_category
            forced_cat = self.masters.sub_categories[forced].category_code
            current_cat = self.masters.sub_categories[sub_code].category_code if sub_code else None

            if sub_code is None:
                sub_code, confidence = forced, SAFETY_FORCED_CONFIDENCE
                suggestions = [(forced, confidence)] + [s for s in suggestions if s[0] != forced]
            elif current_cat == forced_cat and sub_code != forced:
                sub_code = forced
                suggestions = [(forced, confidence)] + [s for s in suggestions if s[0] != forced]
            elif all(s[0] != forced for s in suggestions[:3]):
                suggestions = suggestions[:1] + [(forced, 0.0)] + suggestions[1:]

        # ---- priority: safety > model > the sub-category default
        priority: str | None = None
        if sub_code:
            priority = self.masters.sub_categories[sub_code].default_priority
        if llm_priority and (priority is None or _PRIORITY_RANK[llm_priority] < _PRIORITY_RANK[priority]):
            priority = llm_priority
        if safety_hit is not None:
            priority = safety_hit.priority

        # ---- village
        candidates = villages.match(text, text_gu, self.masters)
        for mention in mentions:
            for c in villages.match(mention, mention, self.masters, limit=1):
                if all(c.code != existing.code for existing in candidates):
                    candidates.append(c)
        candidates.sort(key=lambda c: c.score, reverse=True)

        # ---- summaries when the rules answered
        sub = self.masters.sub_categories.get(sub_code) if sub_code else None
        cat = self.masters.categories.get(sub.category_code) if sub else None
        if not summary_gu:
            summary_gu = sub.name_gu if sub else text_gu[:120]
        if not summary_en:
            summary_en = sub.name_en if sub else "Unclassified complaint"
        if days is None and safety_hit is not None and safety_hit.code == "no_water_3_days":
            days = safety.days_mentioned(text_gu, text) or None

        out_suggestions = []
        for code, conf in suggestions[:3]:
            s = self.masters.sub_categories.get(code)
            if s is None:
                continue
            out_suggestions.append(SuggestionOut(
                sub_category=code, category=s.category_code, name_gu=s.name_gu, name_en=s.name_en,
                confidence=round(float(conf), 4)))

        return AnalyzeResponse(
            category=cat.code if cat else None,
            category_name_gu=cat.name_gu if cat else None,
            sub_category=sub_code,
            sub_category_name_gu=sub.name_gu if sub else None,
            priority=priority,
            confidence=round(float(confidence), 4),
            auto_route=bool(sub_code) and confidence >= AUTO_ROUTE_THRESHOLD,
            village_candidates=[VillageCandidateOut(**c.__dict__) for c in candidates[:3]],
            entities=Entities(days_without_service=days, landmarks=landmarks, personal_data_removed=pii_kinds),
            summary_gu=summary_gu,
            summary_en=summary_en,
            text_gu=text_gu,
            script=script,
            engine=engine,
            model_version=model_version,
            safety_override=None if safety_hit is None else SafetyOut(
                code=safety_hit.code, reason_gu=safety_hit.reason_gu,
                reason_en=safety_hit.reason_en, evidence=safety_hit.evidence),
            suggestions=out_suggestions,
            llm_attempts=attempts,
            fallback_reason=fallback_reason,
            processing_ms=int((time.perf_counter() - started) * 1000),
        )
