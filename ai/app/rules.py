# -*- coding: utf-8 -*-
"""
The keyword classifier - what classifies complaints when no LLM is configured
(LLM_PROVIDER=none, CLAUDE.md section 6), and what an LLM answer is checked against.

How a complaint is scored:
  - every keyword of every sub-category in data/keywords.json is looked for in the text
    (see matching.py): Gujarati keywords in the folded Gujarati text, Romanised ones in the
    lower-cased original
  - a hit is worth the number of words in the keyword - a three-word phrase is much stronger
    evidence than one word - times how exactly it matched
  - a sub-category's score is its best hit plus half of its other hits
  - confidence = margin x strength
        margin    how far the winner is ahead of its rivals. A rival in the SAME category
                  counts only a quarter: "ગટર ઉભરાય ... ગંદકી" is a drainage complaint that
                  mentions filth, not a drainage-versus-garbage dispute - and both go to
                  the same branch anyway
        strength  how much evidence the winner has: 1 word 0.63, 2 words 0.86, 3 words 0.95

So a single clear phrase routes, two different subjects fighting go to triage, and a lone
word goes to triage - which is what the 0.75 auto-route rule is for.
"""
from __future__ import annotations

import math
import re
from dataclasses import dataclass

from rapidfuzz import fuzz

from .masters import Masters
from .matching import gujarati_phrase_quality, word_count
from .normalize import fold_gujarati

# Words like "ફરિયાદ" appear in every complaint; they may pick "other" only when nothing
# else matches, never outvote a real subject.
GENERIC_SUB_CATEGORIES = {"oth_general"}
GENERIC_WEIGHT = 0.25

SAME_CATEGORY_RIVAL_WEIGHT = 0.25
STRENGTH_SCALE = 1.0
AUTO_ROUTE_THRESHOLD = 0.75


@dataclass(frozen=True)
class Suggestion:
    sub_category: str
    category: str
    score: float
    confidence: float
    matched: tuple[str, ...]


@dataclass(frozen=True)
class RulesResult:
    suggestions: tuple[Suggestion, ...]     # best first, at most 3

    @property
    def top(self) -> Suggestion | None:
        return self.suggestions[0] if self.suggestions else None

    @property
    def confidence(self) -> float:
        return self.top.confidence if self.top else 0.0


def strength(score: float) -> float:
    return 1.0 - math.exp(-score / STRENGTH_SCALE)


def _roman_hit(keyword: str, lowered_text: str, threshold: int) -> float:
    k = keyword.lower().strip()
    if not k:
        return 0.0
    if re.search(rf"(?<![a-z]){re.escape(k)}(?![a-z])", lowered_text):
        return 1.0
    if word_count(k) >= 2:
        score = fuzz.partial_ratio(k, lowered_text)
        if score >= threshold:
            return score / 100.0
    return 0.0


def classify(text_original: str, text_gu: str, masters: Masters) -> RulesResult:
    folded = fold_gujarati(text_gu)
    tokens = folded.split()
    lowered = text_original.lower()
    has_latin = bool(re.search(r"[a-z]", lowered))

    scored: list[tuple[str, str, float, tuple[str, ...]]] = []   # code, category, score, matched

    for code, sub in masters.sub_categories.items():
        hits: list[tuple[float, str]] = []

        for kw in masters.keywords_gu.get(code, ()):
            q = gujarati_phrase_quality(kw, folded, tokens)
            if q:
                hits.append((word_count(kw) * q, kw))

        if has_latin:
            for kw in masters.keywords_roman.get(code, ()):
                q = _roman_hit(kw, lowered, masters.roman_fuzzy_threshold)
                if q:
                    hits.append((word_count(kw) * q, kw))

        if not hits:
            continue

        hits.sort(reverse=True)
        score = hits[0][0] + 0.5 * sum(h[0] for h in hits[1:])
        if code in GENERIC_SUB_CATEGORIES:
            score *= GENERIC_WEIGHT
        scored.append((code, sub.category_code, score, tuple(h[1] for h in hits)))

    if not scored:
        return RulesResult(())

    scored.sort(key=lambda s: s[2], reverse=True)

    def rival_weight(code: str, category: str) -> float:
        best = 0.0
        for other_code, other_cat, other_score, _ in scored:
            if other_code == code:
                continue
            weight = SAME_CATEGORY_RIVAL_WEIGHT if other_cat == category else 1.0
            best = max(best, other_score * weight)
        return best

    suggestions = []
    for code, category, score, matched in scored[:3]:
        rival = rival_weight(code, category)
        margin = score / (score + rival) if score + rival > 0 else 0.0
        confidence = round(margin * strength(score), 4)
        suggestions.append(Suggestion(code, category, round(score, 3), confidence, matched))

    # Re-sort: a rival discount can lift a second suggestion above the first.
    suggestions.sort(key=lambda s: s.confidence, reverse=True)
    return RulesResult(tuple(suggestions))
