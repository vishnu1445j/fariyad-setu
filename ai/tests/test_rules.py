# -*- coding: utf-8 -*-
"""The fallback classifier: what answers when LLM_PROVIDER=none (CLAUDE.md section 6)."""
import pytest

from app import rules
from app.normalize import normalise


def classify(text, masters):
    _, gu = normalise(text)
    return rules.classify(text, gu, masters)


@pytest.mark.parametrize("text, expected", [
    ("અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું", "water_no_supply"),          # the jury demo sentence
    ("મારી ફરિયાદ છે કે નળમાં પાણી નથી આવતું", "water_no_supply"),
    ("નળમાંથી ગંદુ પાણી આવે છે", "water_contaminated"),
    ("હેન્ડપંપ ખરાબ થઈ ગયો છે", "water_handpump_repair"),
    ("ગામનો રસ્તો તૂટી ગયો છે", "road_damaged"),
    ("શેરીમાં ગટર ઉભરાય છે અને ગંદકી ફેલાઈ છે", "san_drainage_block"),
    ("વીજળીનો વાયર તૂટીને રસ્તા પર પડ્યો છે", "elec_wire_fallen"),
    ("અમારી શેરીની સ્ટ્રીટ લાઇટ બંધ છે", "elec_streetlight"),
    ("મારી બાનું વૃદ્ધ પેન્શન નથી આવ્યું", "pen_oldage"),
    ("આવાસ યોજનાનો હપ્તો નથી આવ્યો", "sch_housing"),
    ("શાળામાં શિક્ષક ગેરહાજર રહે છે", "edu_teacher_absent"),
])
def test_routes_clear_gujarati_complaints(text, expected, masters):
    r = classify(text, masters)
    assert r.top is not None
    assert r.top.sub_category == expected
    assert r.confidence >= rules.AUTO_ROUTE_THRESHOLD, f"{text} -> {r.confidence}"


@pytest.mark.parametrize("text, expected", [
    ("amara gaam ma pani nathi aavtu", "water_no_supply"),
    ("gutter jam thai gayu chhe", "san_drainage_block"),
    ("street light band chhe", "elec_streetlight"),
    ("rasto kharab chhe khada padya", "road_damaged"),
])
def test_understands_romanised_gujarati(text, expected, masters):
    r = classify(text, masters)
    assert r.top.sub_category == expected


def test_spelling_slips_do_not_matter(masters):
    # આવતુ without anusvara, પાણિ with the short i - the commonest phone-keyboard slips.
    r = classify("નળમાં પાણિ નથી આવતુ", masters)
    assert r.top.sub_category == "water_no_supply"
    assert r.confidence >= rules.AUTO_ROUTE_THRESHOLD


def test_words_in_between_still_match(masters):
    # The keyword is "વાયર તૂટીને પડ્યો"; people say "વાયર તૂટીને રસ્તા પર પડ્યો".
    r = classify("લાઇટનો વાયર તૂટીને છેક રસ્તા પર પડ્યો", masters)
    assert r.top.sub_category == "elec_wire_fallen"


def test_two_different_problems_go_to_a_human(masters):
    r = classify("ગામમાં લાઇટ નથી આવતી અને રસ્તો પણ ખરાબ છે", masters)
    assert r.confidence < rules.AUTO_ROUTE_THRESHOLD
    codes = {s.sub_category for s in r.suggestions}
    assert {"elec_no_power", "road_damaged"} <= codes       # both offered to the operator


def test_a_sibling_mention_does_not_cause_doubt(masters):
    # Drainage overflowing and the filth it causes are one sanitation complaint, not two.
    r = classify("ગટર ઉભરાય છે, બધે ગંદકી છે", masters)
    assert r.top.sub_category == "san_drainage_block"
    assert r.confidence >= rules.AUTO_ROUTE_THRESHOLD


def test_a_generic_word_never_auto_routes(masters):
    r = classify("મારે એક અરજી કરવી છે", masters)
    assert r.confidence < rules.AUTO_ROUTE_THRESHOLD


def test_the_word_complaint_does_not_outvote_the_subject(masters):
    r = classify("આ મારી ફરિયાદ છે: ગટર જામ છે", masters)
    assert r.top.sub_category == "san_drainage_block"


def test_nothing_recognisable_means_no_answer_at_all(masters):
    r = classify("નમસ્તે સાહેબ", masters)
    assert r.top is None
    assert r.confidence == 0.0


def test_offers_at_most_three_suggestions_best_first(masters):
    r = classify("પાણી નથી આવતું, રસ્તો તૂટેલો છે, ગટર જામ છે, લાઇટ નથી", masters)
    assert 1 <= len(r.suggestions) <= 3
    confidences = [s.confidence for s in r.suggestions]
    assert confidences == sorted(confidences, reverse=True)


def test_confidence_is_always_between_0_and_1(masters):
    for text in ["પાણી", "પાણી નથી આવતું પાણી નથી આવતું પાણી નથી આવતું", "x", "ગટર ગટર ગટર"]:
        r = classify(text, masters)
        assert 0.0 <= r.confidence <= 1.0


# ------------------------------------------------------------------ everyday words (2026-11-14)
# "ગંદું પાણી" on its own is sewage water in the street (drainage branch); with tap or
# drinking context it is contaminated drinking water (water branch).

@pytest.mark.parametrize("text, expected", [
    ("અમારી શેરીમાં ગંદું પાણી ભરાઈ રહે છે", "san_drainage_block"),
    ("ગંદુ પાણી રસ્તા પર ફેલાય છે", "san_drainage_block"),
    ("ગંદું પાણી", "san_drainage_block"),
    ("gandu pani sheri ma bharay che", "san_drainage_block"),
    ("નળમાં ગંદું અને ડહોળું પાણી આવે છે", "water_contaminated"),
    ("પીવાનું પાણી ગંદું આવે છે", "water_contaminated"),
    ("પાણી ગંદું આવે છે, છોકરાં બીમાર પડે છે", "water_contaminated"),
])
def test_dirty_water_goes_to_drainage_unless_it_is_drinking_water(text, expected, masters):
    r = classify(text, masters)
    assert r.top is not None and r.top.sub_category == expected, r.suggestions


@pytest.mark.parametrize("text, expected", [
    ("ડંકી બગડી ગઈ છે", "water_handpump_repair"),          # Kathiawadi for hand pump
    ("ડીપી બળી ગઈ છે, ગામમાં વીજળી નથી", "elec_transformer"),
    ("થાંભલા પરની બત્તી બંધ છે", "elec_streetlight"),
    ("રોડ પર ગાબડાં પડી ગયાં છે", "road_potholes"),
    ("ઉકરડા પડ્યા છે, બહુ ગંદવાડ છે", "san_garbage"),
    ("ખાળકૂવો ભરાઈ ગયો છે", "san_drainage_block"),
    ("રખડતા આખલાથી લોકો ઘાયલ થાય છે", "oth_stray_cattle"),
])
def test_everyday_and_kathiawadi_words(text, expected, masters):
    r = classify(text, masters)
    assert r.top is not None and r.top.sub_category == expected, r.suggestions


def test_the_more_specific_phrase_wins(masters):
    # "પેન્શન" alone is old-age pension, but inside "વિધવા પેન્શન" it is the widow scheme.
    r = classify("વિધવા પેન્શન નથી મળતું", masters)
    assert r.top.sub_category == "pen_widow"
    assert all(s.sub_category != "pen_oldage" for s in r.suggestions)


def test_a_lone_branch_word_suggests_the_branch_but_asks_a_human(masters):
    # One word is a clue, not proof: the right branch comes first, and a person confirms it.
    r = classify("ગટર", masters)
    assert r.top.sub_category == "san_drainage_block"
    assert r.confidence < rules.AUTO_ROUTE_THRESHOLD
