# -*- coding: utf-8 -*-
"""
Finds which village a complaint is about by fuzzy-matching the text against the village
master (rapidfuzz, CLAUDE.md section 6).

The citizen app and the operator console usually know the village already, and when they
do, that wins. This matters for complaints that arrive as free text - a phone call written
down, a SWAGAT entry, a scanned letter - where the village is somewhere in the sentence.

Today the master holds only sample villages, named "નમૂના ગામ બોટાદ-૧" and so on, which no
real complaint will mention. The matcher is built and tested for the real LGD list.
"""
from __future__ import annotations

from dataclasses import dataclass

from rapidfuzz import fuzz

from .masters import Masters
from .normalize import fold_gujarati

# At or above this a match is trusted enough to route on; below it, it is only a suggestion.
ACCEPT_SCORE = 85
SUGGEST_SCORE = 60


@dataclass(frozen=True)
class VillageCandidate:
    code: str
    name_gu: str
    name_en: str
    score: float          # 0..100
    accepted: bool


def match(text_original: str, text_gu: str, masters: Masters, limit: int = 3) -> list[VillageCandidate]:
    folded = fold_gujarati(text_gu)
    lowered = text_original.lower()

    scored: list[VillageCandidate] = []
    for v in masters.villages:
        gu_name = fold_gujarati(v.name_gu)
        score = 0.0
        if gu_name and len(gu_name) >= 3:
            score = max(score, fuzz.partial_ratio(gu_name, folded))
        en_name = v.name_en.lower()
        if en_name and len(en_name) >= 3:
            score = max(score, fuzz.partial_ratio(en_name, lowered))
        if score >= SUGGEST_SCORE:
            scored.append(VillageCandidate(v.code, v.name_gu, v.name_en, round(score, 1), score >= ACCEPT_SCORE))

    scored.sort(key=lambda c: c.score, reverse=True)

    # Two villages scoring the same is no answer at all - "બોટાદ" alone matches every
    # village in Botad taluka equally. Only accept a winner that stands alone.
    if len(scored) >= 2 and scored[0].accepted and scored[0].score - scored[1].score < 3:
        scored = [VillageCandidate(c.code, c.name_gu, c.name_en, c.score, False) for c in scored]

    return scored[:limit]
