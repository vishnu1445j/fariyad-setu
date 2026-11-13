# -*- coding: utf-8 -*-
"""
Loads the reference data the AI needs from /data - the same files the API seeds from, so the
two services can never disagree about what "water_no_supply" means.
"""
from __future__ import annotations

import csv
import json
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path


@dataclass(frozen=True)
class SubCategory:
    code: str
    category_code: str
    name_gu: str
    name_en: str
    default_priority: str


@dataclass(frozen=True)
class Category:
    code: str
    name_gu: str
    name_en: str


@dataclass(frozen=True)
class Village:
    code: str
    name_gu: str
    name_en: str
    gram_panchayat_code: str
    taluka_name_gu: str
    is_sample: bool


@dataclass(frozen=True)
class SafetyRule:
    code: str
    priority: str
    force_sub_category: str
    reason_gu: str
    reason_en: str
    gu: tuple[str, ...]
    roman: tuple[str, ...]


@dataclass(frozen=True)
class Masters:
    categories: dict[str, Category]
    sub_categories: dict[str, SubCategory]
    keywords_gu: dict[str, tuple[str, ...]]
    keywords_roman: dict[str, tuple[str, ...]]
    safety_rules: tuple[SafetyRule, ...]
    villages: tuple[Village, ...]
    roman_fuzzy_threshold: int
    version: str

    def category_of(self, sub_code: str) -> Category | None:
        sub = self.sub_categories.get(sub_code)
        return self.categories.get(sub.category_code) if sub else None


def load_masters(data_dir: Path) -> Masters:
    taxonomy = json.loads((data_dir / "taxonomy.json").read_text(encoding="utf-8"))
    keywords = json.loads((data_dir / "keywords.json").read_text(encoding="utf-8"))

    categories: dict[str, Category] = {}
    subs: dict[str, SubCategory] = {}
    for cat in taxonomy["categories"]:
        categories[cat["code"]] = Category(cat["code"], cat["name_gu"], cat["name_en"])
        for sub in cat["sub_categories"]:
            subs[sub["code"]] = SubCategory(
                sub["code"], cat["code"], sub["name_gu"], sub["name_en"], sub["default_priority"])

    kw_gu = {code: tuple(v.get("gu", [])) for code, v in keywords["sub_categories"].items()}
    kw_roman = {code: tuple(v.get("roman", [])) for code, v in keywords["sub_categories"].items()}

    safety = tuple(
        SafetyRule(
            code=r["code"], priority=r["priority"], force_sub_category=r["force_sub_category"],
            reason_gu=r["reason_gu"], reason_en=r["reason_en"],
            gu=tuple(r.get("gu", [])), roman=tuple(r.get("roman", [])))
        for r in keywords.get("safety_overrides", []))

    villages = _load_villages(data_dir / "masters" / "jurisdictions.csv")

    return Masters(
        categories=categories,
        sub_categories=subs,
        keywords_gu=kw_gu,
        keywords_roman=kw_roman,
        safety_rules=safety,
        villages=villages,
        roman_fuzzy_threshold=int(keywords.get("match", {}).get("roman_fuzzy_threshold", 82)),
        version=str(keywords.get("version", "unknown")),
    )


def _load_villages(path: Path) -> tuple[Village, ...]:
    with path.open(encoding="utf-8", newline="") as f:
        rows = list(csv.DictReader(f))

    by_code = {r["code"]: r for r in rows}

    def ancestor(row: dict, level: str) -> dict | None:
        current = row
        for _ in range(10):
            parent = by_code.get(current.get("parent_code", ""))
            if parent is None:
                return None
            if parent["level"] == level:
                return parent
            current = parent
        return None

    villages = []
    for r in rows:
        if r["level"] != "Village":
            continue
        gp = ancestor(r, "GramPanchayat")
        taluka = ancestor(r, "Taluka")
        villages.append(Village(
            code=r["code"], name_gu=r["name_gu"], name_en=r["name_en"],
            gram_panchayat_code=gp["code"] if gp else "",
            taluka_name_gu=taluka["name_gu"] if taluka else "",
            is_sample=r.get("is_sample", "").lower() == "true"))
    return tuple(villages)


@lru_cache(maxsize=4)
def get_masters(data_dir: str) -> Masters:
    return load_masters(Path(data_dir))
