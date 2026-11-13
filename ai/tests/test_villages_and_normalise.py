# -*- coding: utf-8 -*-
"""Village fuzzy matching (rapidfuzz) and script normalisation."""
from dataclasses import replace

import pytest

from app import villages
from app.masters import Village
from app.normalize import detect_script, fold_gujarati, normalise, transliterate_roman


def with_villages(masters, *rows):
    """The sample master names every village 'નમૂના ગામ ...', which no complaint mentions,
    so matching is tested against a small realistic-looking list instead. These names are
    test fixtures only - they are not in data/ and are not claims about Botad."""
    vs = tuple(Village(code, gu, en, "GP-X", "તાલુકો", True) for code, gu, en in rows)
    return replace(masters, villages=vs)


@pytest.fixture
def town(masters):
    return with_villages(masters,
                         ("V-A", "રામપુરા", "Rampura"),
                         ("V-B", "ખોડિયારનગર", "Khodiyarnagar"),
                         ("V-C", "સીતાપુર", "Sitapur"))


def test_finds_the_village_named_in_gujarati(town):
    c = villages.match("રામપુરા ગામમાં પાણી નથી", "રામપુરા ગામમાં પાણી નથી", town)
    assert c[0].code == "V-A"
    assert c[0].accepted


def test_finds_it_with_a_spelling_slip(town):
    c = villages.match("ખોડીયારનગરમાં ગટર જામ છે", "ખોડીયારનગરમાં ગટર જામ છે", town)
    assert c[0].code == "V-B"
    assert c[0].accepted


def test_finds_it_in_romanised_text(town):
    text = "sitapur ma light nathi"
    c = villages.match(text, normalise(text)[1], town)
    assert c[0].code == "V-C"


def test_no_village_mentioned_means_no_answer(town):
    assert villages.match("પાણી નથી આવતું", "પાણી નથી આવતું", town) == []


def test_two_equally_good_matches_are_not_accepted(masters):
    twins = with_villages(masters, ("V-1", "નવાગામ", "Navagam"), ("V-2", "નવાગામ", "Navagam"))
    c = villages.match("નવાગામમાં પાણી નથી", "નવાગામમાં પાણી નથી", twins)
    assert len(c) == 2
    assert not any(x.accepted for x in c)    # a human must choose which Navagam


def test_the_real_master_loads_and_is_all_sample_data(masters):
    assert len(masters.villages) == 24
    assert all(v.is_sample for v in masters.villages)


# ------------------------------------------------------------------ normalisation

@pytest.mark.parametrize("text, script", [
    ("પાણી નથી આવતું", "gujarati"),
    ("pani nathi aavtu", "roman"),
    ("પાણી nathi aavtu", "mixed"),
    ("12345", "unknown"),
])
def test_detects_the_script(text, script):
    assert detect_script(text) == script


def test_transliterates_the_words_that_matter():
    assert transliterate_roman("amara gaam ma pani nathi aavtu") == "અમારા ગામમાં પાણી નથી આવતું"


def test_transliterates_unknown_words_roughly_rather_than_dropping_them():
    out = transliterate_roman("kapas")
    assert out and all(0x0A80 <= ord(ch) <= 0x0AFF for ch in out)


def test_folding_makes_common_slips_equal():
    assert fold_gujarati("આવતું") == fold_gujarati("આવતુ")
    assert fold_gujarati("પાણી") == fold_gujarati("પાણિ")


def test_gujarati_text_is_left_as_it_is():
    assert normalise("  પાણી   નથી  ") == ("gujarati", "પાણી નથી")
