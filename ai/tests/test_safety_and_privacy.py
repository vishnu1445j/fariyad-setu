# -*- coding: utf-8 -*-
"""Safety words override the model; personal data never leaves the machine."""
import pytest

from app import safety
from app.normalize import normalise
from app.privacy import strip_pii


def hits(text, masters):
    _, gu = normalise(text)
    return [h.code for h in safety.check(text, gu, masters)]


# ------------------------------------------------------------------ safety words

@pytest.mark.parametrize("text, code", [
    ("વીજળીનો વાયર તૂટીને રસ્તા પર પડ્યો છે", "fallen_live_wire"),
    ("live wire padyo chhe road par", "fallen_live_wire"),
    ("દૂષિત પાણી આવે છે, છોકરાં બીમાર પડ્યા", "contaminated_drinking_water"),
    ("શાળા પાસે ગટર ઉભરાય છે", "sewage_near_school"),
    ("અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું", "no_water_3_days"),
    ("ગામમાં ઝાડા ઉલટીનો રોગચાળો ફેલાયો છે", "disease_outbreak"),
])
def test_each_danger_is_recognised(text, code, masters):
    assert code in hits(text, masters)


@pytest.mark.parametrize("text", [
    "5 દિવસથી પાણી નથી આવતું",
    "૪ દિવસથી નળમાં પાણી નથી",           # Gujarati digits
    "પાંચ દિવસથી પાણી બંધ છે",
    "અઠવાડિયાથી પાણી મળતું નથી",
    "char divas thi pani nathi",
    "10 days thi pani nathi aavtu",
])
def test_no_water_for_three_days_or_more_whatever_the_number(text, masters):
    assert "no_water_3_days" in hits(text, masters)


@pytest.mark.parametrize("text", [
    "બે દિવસથી પાણી નથી આવતું",           # two days is not three
    "આજે પાણી નથી આવ્યું",
    "ત્રણ દિવસથી રસ્તો બંધ છે",           # three days, but not about water
    "ત્રણ દિવસ પહેલાં પાણીની પાઇપ બદલી",  # water and three days, but nobody is without water
])
def test_does_not_cry_wolf(text, masters):
    assert "no_water_3_days" not in hits(text, masters)


def test_an_ordinary_complaint_triggers_nothing(masters):
    assert hits("અમારી શેરીની સ્ટ્રીટ લાઇટ બંધ છે", masters) == []


# ------------------------------------------------------------------ personal data

@pytest.mark.parametrize("text", [
    "મારો નંબર 9876543210 છે",
    "call me on +91 98765 43210",
    "ફોન 09876543210",
    "મારો નંબર ૯૮૭૬૫૪૩૨૧૦ છે",              # Gujarati digits
    "98765-43210 par phone karo",
])
def test_mobile_numbers_are_removed(text):
    out, kinds = strip_pii(text)
    assert "mobile" in kinds
    assert "[MOBILE]" in out
    assert not any(d in out for d in ["9876543210", "98765 43210", "98765-43210", "૯૮૭૬૫૪૩૨૧૦"])


def test_aadhaar_like_numbers_are_removed():
    out, kinds = strip_pii("મારો આધાર 1234 5678 9012 છે")
    assert "id_number" in kinds
    assert "1234" not in out


@pytest.mark.parametrize("text, name", [
    ("મારું નામ રમેશભાઈ પટેલ છે અને પાણી નથી આવતું", "રમેશભાઈ"),
    ("હું સવિતાબેન બોલું છું", "સવિતાબેન"),
    ("શ્રી મગનલાલ પરમારની જમીન", "મગનલાલ"),
    ("my name is Ramesh Patel, pani nathi", "Ramesh"),
    ("maru naam Suresh chhe", "Suresh"),
])
def test_introduced_names_are_removed(text, name):
    out, kinds = strip_pii(text)
    assert "name" in kinds
    assert name not in out
    assert "[NAME]" in out


def test_the_complaint_itself_survives_redaction():
    out, _ = strip_pii("મારું નામ રમેશ છે, 9876543210, અમારા ગામમાં પાણી નથી આવતું")
    assert "પાણી નથી આવતું" in out


def test_ordinary_numbers_are_left_alone():
    out, kinds = strip_pii("3 દિવસથી પાણી નથી, 15 ઘરમાં")
    assert kinds == []
    assert out == "3 દિવસથી પાણી નથી, 15 ઘરમાં"
