# -*- coding: utf-8 -*-
"""
The endpoints, and the LLM path: a good answer is used, a bad one is retried once, a
second bad one or a dead provider falls back to the rules. No real key is needed - the
provider is a mocked HTTP transport.
"""
import json

import httpx
import pytest

from app.analyze import Analyzer
from app.llm import GeminiClient, load_prompt, validate_answer

DEMO = "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું"


# ------------------------------------------------------------------ /ai/analyze with no keys

def test_the_demo_sentence_is_classified_and_routable_with_no_keys(client):
    r = client.post("/ai/analyze", json={"text": DEMO}).json()

    assert r["engine"] == "rules"
    assert r["category"] == "water"
    assert r["sub_category"] == "water_no_supply"
    assert r["priority"] == "P1"
    assert r["auto_route"] is True
    assert r["confidence"] >= 0.75
    assert r["safety_override"]["code"] == "no_water_3_days"
    assert r["entities"]["days_without_service"] == 3
    assert r["fallback_reason"]                       # it says why it used the rules


def test_a_low_confidence_complaint_is_not_auto_routed_but_offers_three_choices(client):
    r = client.post("/ai/analyze", json={"text": "ગામમાં લાઇટ નથી આવતી અને રસ્તો પણ ખરાબ છે"}).json()
    assert r["auto_route"] is False
    assert 2 <= len(r["suggestions"]) <= 3


def test_safety_forces_P1_on_a_subject_that_is_normally_P2(client):
    # Drainage is P2 by default; beside a school it is P1 and the specific safety subject.
    r = client.post("/ai/analyze", json={"text": "શાળા પાસે ગટર ઉભરાય છે"}).json()
    assert r["priority"] == "P1"
    assert r["sub_category"] == "san_sewage_near_school"
    assert r["auto_route"] is True


def test_a_danger_word_never_turns_honest_doubt_into_false_certainty(client):
    # Dirty water AND an illness: water and health are both plausible. The safety rule must
    # make it P1 - but leave it for a human to route, not invent a confident answer.
    r = client.post("/ai/analyze", json={"text": "નળમાં ગંદુ પાણી આવે છે, પીધા પછી છોકરાંવને ઝાડા ઉલટી થઈ ગઈ"}).json()
    assert r["priority"] == "P1"
    assert r["auto_route"] is False
    codes = [s["sub_category"] for s in r["suggestions"]]
    assert "water_contaminated" in codes and "hea_epidemic" in codes


def test_a_danger_phrase_alone_is_enough_to_route(client):
    # Nothing in the keywords, only the safety phrase: that phrase is the evidence.
    r = client.post("/ai/analyze", json={"text": "આંગણવાડી પાસે ગટર"}).json()
    assert r["sub_category"] == "san_sewage_near_school"
    assert r["priority"] == "P1"


def test_romanised_text_comes_back_in_gujarati_too(client):
    r = client.post("/ai/analyze", json={"text": "amara gaam ma pani nathi aavtu"}).json()
    assert r["script"] == "roman"
    assert "પાણી" in r["text_gu"]
    assert r["sub_category"] == "water_no_supply"


def test_personal_data_found_is_reported(client):
    r = client.post("/ai/analyze", json={"text": "મારું નામ રમેશ છે, 9876543210, પાણી નથી આવતું"}).json()
    assert set(r["entities"]["personal_data_removed"]) == {"mobile", "name"}


def test_empty_text_is_rejected(client):
    assert client.post("/ai/analyze", json={"text": ""}).status_code == 422


def test_health_says_what_is_real_and_what_is_fallback(client):
    h = client.get("/health").json()
    assert h["classifier"]["state"] == "fallback"
    assert h["embeddings"]["state"] == "fallback"
    assert h["asr"]["state"] == "fallback"
    assert h["masters"]["villages_are_sample_data"] is True


# ------------------------------------------------------------------ speech and OCR

def test_demo_transcription_uses_the_matching_sample_and_admits_it(client):
    r = client.post("/ai/transcribe", files={"audio": ("demo-fallen-wire.webm", b"\x1aE\xdf\xa3", "audio/webm")})
    body = r.json()
    assert r.status_code == 200
    assert "વાયર" in body["text_gu"]
    assert body["is_demo"] is True
    assert body["engine"] == "demo-transcript"


def test_unknown_audio_in_demo_mode_gets_the_demo_sentence_with_low_confidence(client):
    body = client.post("/ai/transcribe", files={"audio": ("recording.webm", b"abc", "audio/webm")}).json()
    assert body["text_gu"] == DEMO
    assert body["confidence"] < 0.5
    assert body["is_demo"] is True


def test_without_demo_mode_and_without_keys_transcription_is_a_clear_error(make_client):
    c = make_client(demo_mode=False)
    r = c.post("/ai/transcribe", files={"audio": ("recording.webm", b"abc", "audio/webm")})
    assert r.status_code == 503
    assert "no speech engine" in r.json()["detail"]


def test_ocr_reads_a_sample_scan_by_name(client):
    r = client.post("/ai/ocr", files={"image": ("demo-letter-water.jpg", b"\xff\xd8\xff", "image/jpeg")})
    assert r.status_code == 200
    assert "પાણી" in r.json()["text_gu"]
    assert r.json()["is_demo"] is True


def test_ocr_says_plainly_when_it_cannot_read_an_image(client):
    r = client.post("/ai/ocr", files={"image": ("letter.jpg", b"\xff\xd8\xff", "image/jpeg")})
    assert r.status_code == 501


# ------------------------------------------------------------------ the LLM path

def gemini_answer(payload) -> httpx.Response:
    text = payload if isinstance(payload, str) else json.dumps(payload, ensure_ascii=False)
    return httpx.Response(200, json={"candidates": [{"content": {"parts": [{"text": text}]}}]})


GOOD = {
    "sub_category": "water_pipeline_leak", "confidence": 0.9, "priority": "P2",
    "village_mentions": [], "days_without_service": None, "landmarks": ["રામજી મંદિર"],
    "summary_gu": "પાઇપલાઇન લીકેજ", "summary_en": "Pipeline leak", "text_gu": None,
    "alternatives": [{"sub_category": "water_no_supply", "confidence": 0.1}],
}


def analyzer_with(masters, settings, responses):
    """An Analyzer whose Gemini client answers from a script of canned responses."""
    calls = []

    def handler(request: httpx.Request) -> httpx.Response:
        calls.append(json.loads(request.content))
        r = responses[min(len(calls), len(responses)) - 1]
        if isinstance(r, Exception):
            raise r
        return r

    client = GeminiClient("test-key", "gemini-test", transport=httpx.MockTransport(handler))
    return Analyzer(masters, client, load_prompt(settings.prompts_dir, masters)), calls


@pytest.mark.anyio
async def test_a_valid_llm_answer_is_used(masters, settings):
    analyzer, calls = analyzer_with(masters, settings, [gemini_answer(GOOD)])
    r = await analyzer.analyse("પાઇપ ફાટી ગઈ છે, રામજી મંદિર પાસે")

    assert r.engine == "gemini"
    assert r.sub_category == "water_pipeline_leak"
    assert r.model_version == "gemini:gemini-test:analyze-v1"
    assert r.entities.landmarks == ["રામજી મંદિર"]
    assert r.llm_attempts == 1
    assert len(calls) == 1


@pytest.mark.anyio
async def test_a_bad_answer_is_retried_once_with_the_error_shown(masters, settings):
    analyzer, calls = analyzer_with(masters, settings, [
        gemini_answer({**GOOD, "sub_category": "water_broken_pipe"}),   # not a real code
        gemini_answer(GOOD),
    ])
    r = await analyzer.analyse("પાઇપ ફાટી ગઈ છે")

    assert r.engine == "gemini"
    assert r.llm_attempts == 2
    retry_text = calls[1]["contents"][0]["parts"][0]["text"]
    assert "water_broken_pipe" in retry_text and "rejected" in retry_text


@pytest.mark.anyio
async def test_two_bad_answers_fall_back_to_the_rules(masters, settings):
    analyzer, calls = analyzer_with(masters, settings, [gemini_answer("this is not json")] * 2)
    r = await analyzer.analyse(DEMO)

    assert len(calls) == 2
    assert r.engine == "rules"
    assert r.sub_category == "water_no_supply"
    assert "2 attempt" in r.fallback_reason


@pytest.mark.anyio
async def test_a_dead_provider_falls_back_at_once_without_a_pointless_retry(masters, settings):
    analyzer, calls = analyzer_with(masters, settings, [httpx.ConnectError("no internet")])
    r = await analyzer.analyse(DEMO)

    assert len(calls) == 1
    assert r.engine == "rules"
    assert r.auto_route is True


@pytest.mark.anyio
async def test_the_llm_cannot_lower_a_safety_priority(masters, settings):
    calm = {**GOOD, "sub_category": "water_no_supply", "priority": "P3", "confidence": 0.95}
    analyzer, _ = analyzer_with(masters, settings, [gemini_answer(calm)])
    r = await analyzer.analyse(DEMO)

    assert r.engine == "gemini"
    assert r.priority == "P1"
    assert r.safety_override.code == "no_water_3_days"


@pytest.mark.anyio
async def test_the_llm_never_sees_the_mobile_number(masters, settings):
    analyzer, calls = analyzer_with(masters, settings, [gemini_answer(GOOD)])
    await analyzer.analyse("મારો નંબર 9876543210 છે, પાઇપ ફાટી ગઈ છે")

    sent = json.dumps(calls[0], ensure_ascii=False)
    assert "9876543210" not in sent
    assert "[MOBILE]" in sent


def test_the_prompt_lists_every_sub_category(masters, settings):
    prompt = load_prompt(settings.prompts_dir, masters)
    assert prompt.version == "analyze-v1"
    assert "{{SUB_CATEGORIES}}" not in prompt.system
    assert all(code in prompt.system for code in masters.sub_categories)


def test_validation_accepts_a_fenced_answer_and_drops_invented_alternatives(masters):
    raw = "```json\n" + json.dumps({**GOOD, "alternatives": [
        {"sub_category": "made_up", "confidence": 0.3},
        {"sub_category": "water_no_supply", "confidence": 0.1}]}) + "\n```"
    answer = validate_answer(raw, masters)
    assert [a.sub_category for a in answer.alternatives] == ["water_no_supply"]


@pytest.mark.parametrize("bad", [
    {**GOOD, "confidence": 1.5},
    {**GOOD, "priority": "urgent"},
    {k: v for k, v in GOOD.items() if k != "sub_category"},
])
def test_validation_rejects_answers_outside_the_schema(masters, bad):
    with pytest.raises(ValueError):
        validate_answer(json.dumps(bad), masters)
