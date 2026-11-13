# -*- coding: utf-8 -*-
"""
Sentence vectors for duplicate detection (CLAUDE.md section 6).

Two embedders behind one interface:

  hashing   DEFAULT. Character 2-4-gram counts of the folded Gujarati text, hashed into 1024
            buckets, log-scaled and L2-normalised. No model, no download, no fitting - the
            same text always gives the same vector, which is what makes it safe to store in
            ticket_embedding and compare weeks later. It is the "TF-IDF fallback" of the spec
            without the IDF part: IDF needs a fitted vocabulary, and a vocabulary that changes
            would make old stored vectors incomparable with new ones.

  labse     OPTIONAL. sentence-transformers LaBSE, 768 dimensions, understands paraphrase
            ("પાણી નથી આવતું" ~ "નળ બંધ છે"). Needs requirements-embeddings.txt (~2.5 GB)
            and EMBEDDING_PROVIDER=labse.

Vectors from different models are never compared - each stored vector carries its model
name, and /ai/similar skips candidates whose model does not match.
"""
from __future__ import annotations

import logging
import math
from typing import Protocol

import numpy as np
from sklearn.feature_extraction.text import HashingVectorizer

from .normalize import fold_gujarati

log = logging.getLogger("fariyad.ai.embeddings")


class Embedder(Protocol):
    model: str
    dimensions: int

    def embed(self, text: str) -> list[float]: ...


class HashingEmbedder:
    model = "hashing-char2-4-1024-v1"
    dimensions = 1024

    def __init__(self) -> None:
        self._vectorizer = HashingVectorizer(
            analyzer="char_wb", ngram_range=(2, 4), n_features=self.dimensions,
            alternate_sign=False, norm=None, lowercase=False)

    def embed(self, text: str) -> list[float]:
        folded = fold_gujarati(text)
        counts = self._vectorizer.transform([folded]).toarray()[0]
        vec = np.log1p(counts)                      # damp repeated n-grams
        norm = float(np.linalg.norm(vec))
        if norm == 0.0:
            return [0.0] * self.dimensions
        return (vec / norm).astype(np.float32).tolist()


class LabseEmbedder:
    model = "sentence-transformers/LaBSE"
    dimensions = 768

    def __init__(self) -> None:
        from sentence_transformers import SentenceTransformer   # optional dependency
        self._model = SentenceTransformer(self.model)

    def embed(self, text: str) -> list[float]:
        vec = self._model.encode([text], normalize_embeddings=True)[0]
        return vec.astype(np.float32).tolist()


def build_embedder(provider: str) -> tuple[Embedder, str | None]:
    """(embedder, reason it is not the one asked for - or None)."""
    if provider == "labse":
        try:
            return LabseEmbedder(), None
        except Exception as e:   # ImportError, or the model download failing offline
            reason = f"LaBSE unavailable ({type(e).__name__}); using hashed n-grams"
            log.warning(reason)
            return HashingEmbedder(), reason
    return HashingEmbedder(), None


def cosine(a: list[float], b: list[float]) -> float:
    if len(a) != len(b) or not a:
        return 0.0
    va, vb = np.asarray(a, dtype=np.float64), np.asarray(b, dtype=np.float64)
    na, nb = float(np.linalg.norm(va)), float(np.linalg.norm(vb))
    if na == 0.0 or nb == 0.0 or math.isnan(na) or math.isnan(nb):
        return 0.0
    return float(np.dot(va, vb) / (na * nb))
