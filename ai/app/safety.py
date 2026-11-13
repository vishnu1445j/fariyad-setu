# -*- coding: utf-8 -*-
"""
Safety-word rules that override the model (CLAUDE.md section 6).

Some complaints are dangerous whatever the classifier thinks they are about: a live wire on
the road, people drinking contaminated water, sewage beside a school, a village without
drinking water for three days or more. These always become P1. Whatever the model said,
these rules run after it and win.

Two kinds of rule:
  phrases   from safety_overrides in data/keywords.json, editable without touching code
  numbers   "3 દિવસથી", "ત્રણ દિવસથી", "chaar divas" ... plus "no water" - a phrase list
            cannot cover every number, so this one is code
"""
from __future__ import annotations

import re
from dataclasses import dataclass

from .masters import Masters
from .matching import gujarati_phrase_quality
from .normalize import fold_gujarati, gujarati_digits_to_ascii


@dataclass(frozen=True)
class SafetyHit:
    code: str
    priority: str
    force_sub_category: str
    reason_gu: str
    reason_en: str
    evidence: str


NO_WATER_DAYS = 3

_GU_NUMBERS = {
    "એક": 1, "બે": 2, "ત્રણ": 3, "ચાર": 4, "પાંચ": 5, "છ": 6, "સાત": 7, "આઠ": 8, "નવ": 9, "દસ": 10,
    "પંદર": 15, "વીસ": 20,
}
_ROMAN_NUMBERS = {
    "ek": 1, "be": 2, "tran": 3, "tri": 3, "char": 4, "chaar": 4, "panch": 5, "paanch": 5,
    "chha": 6, "saat": 7, "sat": 7, "aath": 8, "nav": 9, "das": 10,
    "one": 1, "two": 2, "three": 3, "four": 4, "five": 5,
}
# Longer units: "an week of no water" is more than three days.
_GU_UNITS = {"અઠવાડિયા": 7, "અઠવાડિયું": 7, "મહિના": 30, "મહિનો": 30}
_ROMAN_UNITS = {"athvadiya": 7, "athvadiyu": 7, "week": 7, "weeks": 7, "mahina": 30, "mahino": 30, "month": 30}

_GU_DAYS_RE = re.compile(r"(\d+|" + "|".join(sorted(_GU_NUMBERS, key=len, reverse=True)) + r")\s*દિવસ")
_ROMAN_DAYS_RE = re.compile(r"(\d+|" + "|".join(sorted(_ROMAN_NUMBERS, key=len, reverse=True)) + r")\s*(?:divas|din|days?)\b")

_NO_WATER_GU = re.compile(r"પાણી.{0,20}(નથી|બંધ|મળતું નથી)|(નથી|બંધ).{0,6}પાણી")
_NO_WATER_ROMAN = re.compile(r"pa+ni.{0,20}(nathi|nai|nahi|band)|(nathi|band).{0,6}pa+ni")


def days_mentioned(text_gu: str, text_original: str) -> int:
    best = 0
    gu = gujarati_digits_to_ascii(text_gu)
    for m in _GU_DAYS_RE.finditer(gu):
        token = m.group(1)
        best = max(best, int(token) if token.isdigit() else _GU_NUMBERS.get(token, 0))
    for unit, days in _GU_UNITS.items():
        if unit in gu:
            best = max(best, days)

    low = text_original.lower()
    for m in _ROMAN_DAYS_RE.finditer(low):
        token = m.group(1)
        best = max(best, int(token) if token.isdigit() else _ROMAN_NUMBERS.get(token, 0))
    for unit, days in _ROMAN_UNITS.items():
        if re.search(rf"\b{unit}\b", low):
            best = max(best, days)
    return best


def check(text_original: str, text_gu: str, masters: Masters) -> list[SafetyHit]:
    folded = fold_gujarati(text_gu)
    tokens = folded.split()
    low = text_original.lower()
    hits: list[SafetyHit] = []

    for rule in masters.safety_rules:
        # Same matcher as the classifier, so "વાયર તૂટીને રસ્તા પર પડ્યો" is caught too.
        evidence = next((p for p in rule.gu if gujarati_phrase_quality(p, folded, tokens) > 0), None)
        if evidence is None:
            evidence = next((p for p in rule.roman if re.search(rf"(?<![a-z]){re.escape(p.lower())}(?![a-z])", low)), None)
        if evidence is not None:
            hits.append(SafetyHit(rule.code, rule.priority, rule.force_sub_category,
                                  rule.reason_gu, rule.reason_en, evidence))

    # The numeric rule: no drinking water for NO_WATER_DAYS days or more.
    if not any(h.code == "no_water_3_days" for h in hits):
        days = days_mentioned(text_gu, text_original)
        no_water = bool(_NO_WATER_GU.search(text_gu) or _NO_WATER_ROMAN.search(low))
        if days >= NO_WATER_DAYS and no_water:
            rule = next((r for r in masters.safety_rules if r.code == "no_water_3_days"), None)
            if rule is not None:
                hits.append(SafetyHit(rule.code, rule.priority, rule.force_sub_category,
                                      rule.reason_gu, rule.reason_en, f"{days} days without water"))
    return hits
