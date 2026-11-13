# -*- coding: utf-8 -*-
"""
Text normalisation (CLAUDE.md section 6): work out which script a complaint is in, tidy up
the Gujarati, and turn Romanised Gujarati ("pani nathi aavtu") into Gujarati script.

Three kinds of input arrive:
  gujarati   typed or transcribed in Gujarati script
  roman      Gujarati words typed in Latin letters - very common on phones
  mixed      both in one message, or English words dropped into Gujarati

The transliteration here is deliberately simple: a dictionary of the words that actually
carry meaning in complaints, then a rough letter-by-letter mapping for everything else. It
does not have to be beautiful - the keyword classifier also matches the Romanised text
directly - it has to give an officer something readable and the classifier something to use.
When an LLM is configured, it is asked to do better.
"""
from __future__ import annotations

import re
import unicodedata

GUJARATI_START, GUJARATI_END = 0x0A80, 0x0AFF

_GU_DIGITS = str.maketrans("૦૧૨૩૪૫૬૭૮૯", "0123456789")


def detect_script(text: str) -> str:
    """'gujarati', 'roman', 'mixed' or 'unknown', from the share of letters in each script."""
    gu = latin = 0
    for ch in text:
        if not ch.isalpha():
            continue
        code = ord(ch)
        if GUJARATI_START <= code <= GUJARATI_END:
            gu += 1
        elif ch.isascii():
            latin += 1
    total = gu + latin
    if total == 0:
        return "unknown"
    if gu / total >= 0.85:
        return "gujarati"
    if latin / total >= 0.85:
        return "roman"
    return "mixed"


def gujarati_digits_to_ascii(text: str) -> str:
    return text.translate(_GU_DIGITS)


def clean(text: str) -> str:
    """NFC, no zero-width joiners, single spaces. Keeps the meaning, loses the noise."""
    text = unicodedata.normalize("NFC", text)
    text = text.replace("‌", "").replace("‍", "").replace("﻿", "")
    text = re.sub(r"\s+", " ", text)
    return text.strip()


# Things people type differently for the same word. Folding them makes "આવતુ" match
# "આવતું" and "પાણિ" match "પાણી" - the commonest phone-keyboard slips.
_FOLD = str.maketrans({
    "ં": None,   # ં anusvara
    "ઁ": None,   # ઁ chandrabindu
    "઼": None,   # ઼ nukta
    "ી": "િ",   # ી -> િ
    "ૂ": "ુ",   # ૂ -> ુ
    "ઈ": "ઇ",   # ઈ -> ઇ
    "ઊ": "ઉ",   # ઊ -> ઉ
    "ઃ": None,   # ઃ visarga
})


def fold_gujarati(text: str) -> str:
    """For matching only - never shown to anyone."""
    return clean(text).translate(_FOLD).lower()


# ------------------------------------------------------------------ Romanised -> Gujarati

# The words that carry meaning in complaints, as people actually type them.
_WORDS = {
    "pani": "પાણી", "paani": "પાણી", "pa ni": "પાણી",
    "nathi": "નથી", "nai": "નથી", "nahi": "નથી",
    "aavtu": "આવતું", "avtu": "આવતું", "aavatu": "આવતું", "aave": "આવે", "aavyu": "આવ્યું", "avyu": "આવ્યું",
    "aavti": "આવતી", "avti": "આવતી", "aavta": "આવતા",
    "gam": "ગામ", "gaam": "ગામ", "gamma": "ગામમાં", "gaam ma": "ગામમાં", "gamma ma": "ગામમાં",
    "amara": "અમારા", "amaru": "અમારું", "maru": "મારું", "mari": "મારી", "mara": "મારા",
    "divas": "દિવસ", "divasthi": "દિવસથી", "thi": "થી", "tran": "ત્રણ", "be": "બે", "char": "ચાર",
    "rasto": "રસ્તો", "rasta": "રસ્તા", "road": "રોડ", "khada": "ખાડા", "kharab": "ખરાબ", "tuti": "તૂટી", "tutyo": "તૂટ્યો",
    "gutter": "ગટર", "gatar": "ગટર", "kachro": "કચરો", "safai": "સફાઈ", "gandu": "ગંદું", "gandaki": "ગંદકી",
    "light": "લાઇટ", "lite": "લાઇટ", "vijli": "વીજળી", "wire": "વાયર", "vayar": "વાયર", "current": "કરંટ",
    "street": "સ્ટ્રીટ", "band": "બંધ", "chalu": "ચાલુ",
    "pension": "પેન્શન", "sahay": "સહાય", "vidhva": "વિધવા", "awas": "આવાસ", "yojana": "યોજના",
    "hapto": "હપ્તો", "ration": "રેશન", "card": "કાર્ડ",
    "shala": "શાળા", "school": "સ્કૂલ", "shikshak": "શિક્ષક", "dava": "દવા", "doctor": "ડોક્ટર",
    "davakhana": "દવાખાનું", "ambulance": "એમ્બ્યુલન્સ",
    "chhe": "છે", "che": "છે", "ane": "અને", "pan": "પણ", "ma": "માં", "mathi": "માંથી",
    "nal": "નળ", "tanker": "ટેન્કર", "pipeline": "પાઇપલાઇન", "pipe": "પાઇપ", "leak": "લીક",
    "sheri": "શેરી", "mahina": "મહિના", "mahine": "મહિને", "hajuy": "હજુય", "haju": "હજુ",
    "thai": "થઈ", "gaya": "ગયા", "gayu": "ગયું", "padyo": "પડ્યો", "padi": "પડી",
    "please": "કૃપા કરી", "sir": "સાહેબ", "saheb": "સાહેબ",
}

# Rough consonant + vowel mapping for words not in the dictionary. Longest match first.
_CONSONANTS = [
    ("chh", "છ"), ("ksh", "ક્ષ"), ("gn", "જ્ઞ"), ("kh", "ખ"), ("gh", "ઘ"), ("ch", "ચ"), ("jh", "ઝ"),
    ("th", "થ"), ("dh", "ધ"), ("ph", "ફ"), ("bh", "ભ"), ("sh", "શ"),
    ("k", "ક"), ("g", "ગ"), ("c", "ક"), ("j", "જ"), ("t", "ત"), ("d", "દ"), ("n", "ન"),
    ("p", "પ"), ("f", "ફ"), ("b", "બ"), ("m", "મ"), ("y", "ય"), ("r", "ર"), ("l", "લ"),
    ("v", "વ"), ("w", "વ"), ("s", "સ"), ("h", "હ"), ("z", "ઝ"), ("x", "ક્સ"), ("q", "ક"),
]
_VOWELS = [  # (latin, independent, matra)
    ("aa", "આ", "ા"), ("ai", "ઐ", "ૈ"), ("au", "ઔ", "ૌ"), ("ee", "ઈ", "ી"), ("ii", "ઈ", "ી"),
    ("oo", "ઊ", "ૂ"), ("uu", "ઊ", "ૂ"), ("a", "અ", ""), ("i", "ઇ", "િ"), ("u", "ઉ", "ુ"),
    ("e", "એ", "ે"), ("o", "ઓ", "ો"),
]
_VIRAMA = "્"


def _transliterate_word(word: str) -> str:
    lower = word.lower()
    if lower in _WORDS:
        return _WORDS[lower]
    if not lower.isalpha() or not lower.isascii():
        return word

    out: list[str] = []
    i = 0
    pending_consonant = False
    while i < len(lower):
        for latin, gu in _CONSONANTS:
            if lower.startswith(latin, i):
                if pending_consonant:
                    out.append(_VIRAMA)          # consonant cluster
                out.append(gu)
                pending_consonant = True
                i += len(latin)
                break
        else:
            for latin, independent, matra in _VOWELS:
                if lower.startswith(latin, i):
                    out.append(matra if pending_consonant else independent)
                    pending_consonant = False
                    i += len(latin)
                    break
            else:
                out.append(lower[i])
                pending_consonant = False
                i += 1
    return "".join(out)


def transliterate_roman(text: str) -> str:
    """'amara gaam ma pani nathi aavtu' -> 'અમારા ગામમાં પાણી નથી આવતું' (roughly)."""
    # Two-word phrases first ("gaam ma" is one Gujarati word).
    for phrase in ("gaam ma", "gamma ma", "pa ni"):
        text = re.sub(rf"\b{phrase}\b", _WORDS[phrase], text, flags=re.IGNORECASE)
    tokens = re.findall(r"[A-Za-z]+|[^A-Za-z]+", text)
    return "".join(_transliterate_word(t) if t.isascii() and t.isalpha() else t for t in tokens)


def normalise(text: str) -> tuple[str, str]:
    """(script, Gujarati text) for a complaint as it arrived."""
    text = clean(text)
    script = detect_script(text)
    if script in ("roman", "mixed"):
        return script, clean(transliterate_roman(text))
    return script, text
