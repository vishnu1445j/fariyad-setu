# -*- coding: utf-8 -*-
"""
How a keyword phrase is found in a complaint. Shared by the classifier and the safety rules,
so "is this phrase in the text?" has exactly one answer everywhere.

People do not say a keyword phrase the way it is written in keywords.json. They say
"વાયર તૂટીને રસ્તા પર પડ્યો" where the keyword is "વાયર તૂટીને પડ્યો", or add a suffix -
"ગટરનું" for "ગટર". So, best first:

  exact     the folded phrase is a substring of the folded text                  1.0
  window    every word of the phrase appears, in order, each inside a word of
            the text, with at most WINDOW_SLACK other words in between           0.85
  fuzzy     rapidfuzz partial_ratio >= threshold (phrases of 2+ words only)      score / 100
"""
from __future__ import annotations

from rapidfuzz import fuzz

from .normalize import fold_gujarati

WINDOW_SLACK = 3
WINDOW_QUALITY = 0.85
GU_FUZZY_THRESHOLD = 88


def word_count(phrase: str) -> int:
    return max(1, len(phrase.split()))


def _window_hit(phrase_tokens: list[str], text_tokens: list[str]) -> bool:
    n = len(phrase_tokens)
    if n < 2:
        return False
    for start, token in enumerate(text_tokens):
        if phrase_tokens[0] not in token:
            continue
        j = 1
        pos = start + 1
        limit = start + n + WINDOW_SLACK
        while j < n and pos < len(text_tokens) and pos < limit:
            if phrase_tokens[j] in text_tokens[pos]:
                j += 1
            pos += 1
        if j == n:
            return True
    return False


def gujarati_phrase_quality(phrase: str, folded_text: str, text_tokens: list[str] | None = None) -> float:
    """0 if the phrase is not in the text, otherwise how exactly it is there (0.85..1)."""
    k = fold_gujarati(phrase)
    if not k:
        return 0.0
    if k in folded_text:
        return 1.0

    tokens = text_tokens if text_tokens is not None else folded_text.split()
    if _window_hit(k.split(), tokens):
        return WINDOW_QUALITY

    if word_count(k) >= 2:
        score = fuzz.partial_ratio(k, folded_text)
        if score >= GU_FUZZY_THRESHOLD:
            return score / 100.0
    return 0.0
