# -*- coding: utf-8 -*-
"""
Strip personal data before text leaves this machine (CLAUDE.md section 6).

Free-tier LLM providers may use prompts to improve their products, so nothing that can
identify a citizen goes to one: mobile numbers, Aadhaar-like numbers, email addresses, and
names introduced in the usual ways ("મારું નામ ... છે", "my name is ...", "શ્રી ...").

Name detection is pattern-based, so it cannot catch every name - which is why the policy in
CLAUDE.md is also "send only synthetic or sample text to a free-tier LLM". This is the
second line of defence, not the first.
"""
from __future__ import annotations

import re

MOBILE = "[MOBILE]"
ID_NUMBER = "[ID]"
EMAIL = "[EMAIL]"
NAME = "[NAME]"

_DIGIT = r"[0-9૦-૯]"

# Indian mobile: optional +91 / 91 / 0, then 10 digits starting 6-9, spaces or dashes allowed.
_MOBILE_RE = re.compile(
    rf"(?<!{_DIGIT})(?:\+?91[\s-]?|0)?[6-9૬-૯](?:[\s-]?{_DIGIT}){{9}}(?!{_DIGIT})")

# Aadhaar: 12 digits, often in groups of four.
_AADHAAR_RE = re.compile(rf"(?<!{_DIGIT}){_DIGIT}{{4}}[\s-]?{_DIGIT}{{4}}[\s-]?{_DIGIT}{{4}}(?!{_DIGIT})")

_EMAIL_RE = re.compile(r"[\w.+-]+@[\w-]+\.[\w.-]+")

_GU_WORD = r"[઀-૿]+"
_LATIN_WORD = r"[A-Za-z]+"

_NAME_PATTERNS = [
    # મારું નામ રમેશ પટેલ છે  /  મારું નામ રમેશ છે
    re.compile(rf"(મારું\s+નામ|મારુ\s+નામ|નામ\s*:)\s*({_GU_WORD}(?:\s+{_GU_WORD})?)(?=\s+છે|\s*[,.।]|\s*$)"),
    # હું રમેશ પટેલ બોલું છું
    re.compile(rf"(હું)\s+({_GU_WORD}(?:\s+{_GU_WORD})?)(?=\s+બોલું)"),
    # શ્રી / શ્રીમતી / સ્વ. + up to two words
    re.compile(rf"(શ્રીમતી|શ્રી|સ્વ\.)\s*({_GU_WORD}(?:\s+{_GU_WORD})?)"),
    # my name is Ramesh Patel / mera naam Ramesh / maru naam Ramesh
    re.compile(rf"(?i)(my\s+name\s+is|mera\s+naam|maru\s+naam|name\s*:)\s*({_LATIN_WORD}(?:\s+{_LATIN_WORD})?)"),
]


def strip_pii(text: str) -> tuple[str, list[str]]:
    """Returns the redacted text and the kinds of data that were removed."""
    found: list[str] = []

    def sub(pattern: re.Pattern, replacement: str, kind: str, s: str) -> str:
        new, n = pattern.subn(replacement, s)
        if n:
            found.append(kind)
        return new

    out = sub(_EMAIL_RE, EMAIL, "email", text)
    out = sub(_AADHAAR_RE, ID_NUMBER, "id_number", out)
    out = sub(_MOBILE_RE, MOBILE, "mobile", out)

    for pattern in _NAME_PATTERNS:
        new, n = pattern.subn(lambda m: f"{m.group(1)} {NAME}", out)
        if n:
            found.append("name")
            out = new

    return out, sorted(set(found))
