# -*- coding: utf-8 -*-
"""
The duplicate threshold (CLAUDE.md section 6): cosine >= 0.85 after the API's SQL
pre-filter (same village + same sub-category + last 30 days).

These tests pin down where the default hashed n-gram embedder puts its line, because the
0.85 in the spec was written with sentence embeddings in mind.
"""
import pytest

from app.embeddings import HashingEmbedder, cosine
from app.main import DUPLICATE_THRESHOLD

DEMO = "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું"


@pytest.fixture(scope="module")
def embed():
    return HashingEmbedder().embed


@pytest.mark.parametrize("second", [
    DEMO,                                                      # the same words
    "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતુ",                   # a spelling slip
    "અમારા ગામમાં ત્રણ દિવસથી પાણી જ નથી આવતું",               # one word added
    "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું સાહેબ",           # a courtesy added
])
def test_near_identical_complaints_are_duplicates(embed, second):
    assert cosine(embed(DEMO), embed(second)) >= DUPLICATE_THRESHOLD


@pytest.mark.parametrize("other", [
    "પાઇપ લાઇન ફાટી ગઈ છે ને પાણી રસ્તામાં વહી જાય છે",        # water, but a different problem
    "નળમાંથી ગંદુ પાણી આવે છે",
    "ગામનો રસ્તો તૂટી ગયો છે",
    "શાળામાં શિક્ષક ગેરહાજર રહે છે",
])
def test_different_complaints_are_not(embed, other):
    assert cosine(embed(DEMO), embed(other)) < DUPLICATE_THRESHOLD


def test_vectors_are_stable_so_they_can_be_stored(embed):
    # The whole design depends on this: a vector saved today must match one made next month.
    assert embed(DEMO) == HashingEmbedder().embed(DEMO)


def test_vectors_are_unit_length_and_the_right_size(embed):
    v = embed(DEMO)
    assert len(v) == HashingEmbedder.dimensions
    assert abs(sum(x * x for x in v) - 1.0) < 1e-5


def test_empty_text_gives_a_zero_vector_not_a_crash(embed):
    assert cosine(embed(""), embed(DEMO)) == 0.0


# ------------------------------------------------------------------ the endpoint

def test_similar_flags_the_duplicate_and_returns_the_new_vector(client):
    first = client.post("/ai/embed", json={"text": DEMO}).json()
    r = client.post("/ai/similar", json={
        "text": "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતુ",
        "candidates": [
            {"ticket_id": "dup", "embedding": first["embedding"], "model": first["model"]},
            {"ticket_id": "other", "text": "ગામનો રસ્તો તૂટી ગયો છે"},
        ],
    }).json()

    assert r["matches"][0]["ticket_id"] == "dup"
    assert r["matches"][0]["is_duplicate"] is True
    assert next(m for m in r["matches"] if m["ticket_id"] == "other")["is_duplicate"] is False
    assert r["threshold"] == DUPLICATE_THRESHOLD
    assert len(r["embedding"]) == r["dimensions"]


def test_vectors_from_another_model_are_skipped_not_compared(client):
    r = client.post("/ai/similar", json={
        "text": DEMO,
        "candidates": [{"ticket_id": "old", "embedding": [0.1] * 768, "model": "sentence-transformers/LaBSE"}],
    }).json()
    assert r["compared"] == 0
    assert r["skipped"] == 1
    assert r["matches"] == []
