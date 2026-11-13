# -*- coding: utf-8 -*-
"""
The AI service (CLAUDE.md section 6). Internal only: it listens on 127.0.0.1:8000 and only
the API talks to it. It holds no database connection and no citizen data - the API sends
text in and gets an answer back, and that is all.

    POST /ai/analyze      text -> category, sub-category, priority, village, confidence
    POST /ai/transcribe   audio -> Gujarati text
    POST /ai/similar      text + candidate embeddings -> duplicate scores
    POST /ai/embed        text -> embedding (for back-filling stored tickets)
    POST /ai/ocr          scanned letter -> Gujarati text (sample scans only for now)
    GET  /health          which engines are live and which are on fallback

Run:  .venv\\Scripts\\python.exe -m uvicorn app.main:app --port 8000
"""
from __future__ import annotations

import logging
from contextlib import asynccontextmanager
from dataclasses import dataclass, field

from fastapi import FastAPI, File, Form, HTTPException, Request, UploadFile
from pydantic import BaseModel, Field

from .analyze import AnalyzeResponse, Analyzer
from .config import Settings, get_settings
from .embeddings import Embedder, build_embedder, cosine
from .llm import build_client, load_prompt
from .masters import load_masters
from .speech import (AsrEngine, AsrError, DemoOcr, build_asr_chain, ffmpeg_available,
                     transcribe as run_asr)

logging.basicConfig(level=logging.INFO, format="[%(asctime)s %(levelname).3s] %(name)s: %(message)s",
                    datefmt="%H:%M:%S")
log = logging.getLogger("fariyad.ai")

# CLAUDE.md section 6: same village + same sub-category + last 30 days (filtered by the API
# in SQL), then cosine >= this here.
DUPLICATE_THRESHOLD = 0.85
MAX_AUDIO_BYTES = 10 * 1024 * 1024      # 2 minutes of opus is well under 1 MB
MAX_IMAGE_BYTES = 10 * 1024 * 1024


# ------------------------------------------------------------------ request / response shapes
# Module level on purpose: with `from __future__ import annotations`, FastAPI resolves
# annotations against module globals, so models nested in create_app() would be
# mistaken for query parameters.

class AnalyzeRequest(BaseModel):
    text: str = Field(min_length=1, max_length=5000)

class EmbedRequest(BaseModel):
    text: str = Field(min_length=1, max_length=5000)

class EmbedResponse(BaseModel):
    embedding: list[float]
    model: str
    dimensions: int

class Candidate(BaseModel):
    ticket_id: str
    embedding: list[float] | None = None
    model: str | None = None
    text: str | None = None           # embedded on the fly when no stored vector exists

class SimilarRequest(BaseModel):
    text: str = Field(min_length=1, max_length=5000)
    candidates: list[Candidate] = Field(default_factory=list, max_length=500)
    threshold: float = Field(default=DUPLICATE_THRESHOLD, ge=0, le=1)
    top_k: int = Field(default=5, ge=1, le=50)

class Match(BaseModel):
    ticket_id: str
    score: float
    is_duplicate: bool

class SimilarResponse(BaseModel):
    embedding: list[float]
    model: str
    dimensions: int
    threshold: float
    compared: int
    skipped: int
    matches: list[Match]

class TranscribeResponse(BaseModel):
    text_gu: str
    confidence: float
    engine: str
    is_demo: bool
    engines_tried: list[str]


@dataclass
class Engines:
    settings: Settings
    analyzer: Analyzer
    embedder: Embedder
    embedder_note: str | None
    asr: list[AsrEngine]
    ocr: DemoOcr
    notes: dict[str, str] = field(default_factory=dict)


def build_engines(settings: Settings) -> Engines:
    masters = load_masters(settings.data_dir)
    llm = build_client(settings)
    prompt = load_prompt(settings.prompts_dir, masters) if llm else None
    embedder, note = build_embedder(settings.embedding_provider)
    return Engines(
        settings=settings,
        analyzer=Analyzer(masters, llm, prompt),
        embedder=embedder,
        embedder_note=note,
        asr=build_asr_chain(settings),
        ocr=DemoOcr(settings.data_dir / "samples" / "scans"),
    )


def create_app(settings: Settings | None = None) -> FastAPI:
    @asynccontextmanager
    async def lifespan(app: FastAPI):
        s = settings or get_settings()
        app.state.engines = build_engines(s)
        e = app.state.engines
        log.info("AI service ready: classifier=%s, embeddings=%s, asr=%s, demo_mode=%s",
                 e.analyzer.llm.name if e.analyzer.llm else "rules (no LLM)",
                 e.embedder.model, [a.name for a in e.asr] or "none", s.demo_mode)
        yield

    app = FastAPI(title="Fariyad Setu AI", version="1.0", lifespan=lifespan)

    def engines(request: Request) -> Engines:
        return request.app.state.engines

    # ---------------------------------------------------------------- analyze

    @app.post("/ai/analyze", response_model=AnalyzeResponse)
    async def analyze(body: AnalyzeRequest, request: Request) -> AnalyzeResponse:
        return await engines(request).analyzer.analyse(body.text)

    # ---------------------------------------------------------------- embeddings + duplicates

    @app.post("/ai/embed", response_model=EmbedResponse)
    async def embed(body: EmbedRequest, request: Request) -> EmbedResponse:
        e = engines(request).embedder
        return EmbedResponse(embedding=e.embed(body.text), model=e.model, dimensions=e.dimensions)

    @app.post("/ai/similar", response_model=SimilarResponse)
    async def similar(body: SimilarRequest, request: Request) -> SimilarResponse:
        """
        The API has already done the SQL pre-filter (same village, same sub-category, last
        30 days) and sends what is left. We embed the new complaint, score every candidate
        and say which clear the threshold. The new embedding comes back too, so the API can
        store it without a second call.
        """
        e = engines(request).embedder
        query = e.embed(body.text)

        compared = skipped = 0
        matches: list[Match] = []
        for c in body.candidates:
            if c.embedding is not None and c.model == e.model and len(c.embedding) == e.dimensions:
                vector = c.embedding
            elif c.text:
                vector = e.embed(c.text)
            else:
                skipped += 1          # vector from another model, and no text to re-embed
                continue
            compared += 1
            score = round(cosine(query, vector), 4)
            matches.append(Match(ticket_id=c.ticket_id, score=score, is_duplicate=score >= body.threshold))

        matches.sort(key=lambda m: m.score, reverse=True)
        return SimilarResponse(embedding=query, model=e.model, dimensions=e.dimensions,
                               threshold=body.threshold, compared=compared, skipped=skipped,
                               matches=matches[:body.top_k])

    # ---------------------------------------------------------------- speech + OCR

    @app.post("/ai/transcribe", response_model=TranscribeResponse)
    async def transcribe_audio(request: Request, audio: UploadFile = File(...),
                               hint: str | None = Form(default=None)) -> TranscribeResponse:
        data = await audio.read()
        if not data:
            raise HTTPException(400, "The audio file is empty.")
        if len(data) > MAX_AUDIO_BYTES:
            raise HTTPException(413, "The audio file is larger than 10 MB.")
        e = engines(request)
        try:
            result, failures = await run_asr(e.asr, data, audio.filename or "", audio.content_type or "", hint)
        except AsrError as err:
            raise HTTPException(503, f"Speech could not be transcribed: {err}") from err
        return TranscribeResponse(text_gu=result.text_gu, confidence=result.confidence,
                                  engine=result.engine, is_demo=result.is_demo, engines_tried=failures)

    @app.post("/ai/ocr", response_model=TranscribeResponse)
    async def ocr(request: Request, image: UploadFile = File(...),
                  hint: str | None = Form(default=None)) -> TranscribeResponse:
        data = await image.read()
        if len(data) > MAX_IMAGE_BYTES:
            raise HTTPException(413, "The image is larger than 10 MB.")
        try:
            result = engines(request).ocr.read(image.filename or "", hint)
        except AsrError as err:
            raise HTTPException(501, str(err)) from err
        return TranscribeResponse(text_gu=result.text_gu, confidence=result.confidence,
                                  engine=result.engine, is_demo=result.is_demo, engines_tried=[])

    # ---------------------------------------------------------------- health

    @app.get("/health")
    async def health(request: Request) -> dict:
        """What is real and what is a fallback - shown on the demo health page."""
        e = engines(request)
        s = e.settings
        llm = e.analyzer.llm
        asr_names = [a.name for a in e.asr]
        real_asr = [n for n in asr_names if n != "demo-transcript"]
        return {
            "status": "ok",
            "demo_mode": s.demo_mode,
            "classifier": {
                "engine": llm.name if llm else "rules",
                "state": "live" if llm else "fallback",
                "model": f"{llm.name}:{llm.model}:{e.analyzer.prompt.version}" if llm and e.analyzer.prompt
                         else f"rules:{e.analyzer.masters.version}",
                "note": None if llm else f"LLM_PROVIDER={s.llm_provider}; keyword rules from data/keywords.json",
            },
            "embeddings": {
                "engine": e.embedder.model,
                "state": "live" if e.embedder.model != "hashing-char2-4-1024-v1" else "fallback",
                "note": e.embedder_note,
            },
            "asr": {
                "engines": asr_names,
                "state": "live" if real_asr else ("fallback" if asr_names else "unavailable"),
                "note": None if real_asr else "no Bhashini or Azure key - demo transcripts only, the audio is not listened to",
                "ffmpeg": ffmpeg_available(),
            },
            "ocr": {"engine": e.ocr.name, "state": "fallback", "note": "sample scans only"},
            "masters": {
                "sub_categories": len(e.analyzer.masters.sub_categories),
                "villages": len(e.analyzer.masters.villages),
                "villages_are_sample_data": all(v.is_sample for v in e.analyzer.masters.villages),
            },
        }

    return app


app = create_app()
