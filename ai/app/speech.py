# -*- coding: utf-8 -*-
"""
Speech-to-text for Gujarati (CLAUDE.md sections 3 and 6), and the scanned-letter OCR stub.

ASR engines, tried in order, first success wins:
  1. Bhashini      free, Government of India, primary          (BHASHINI_USER_ID + _API_KEY)
  2. Azure gu-IN   free tier F0, 5 audio hours a month          (AZURE_SPEECH_KEY)
  3. demo          DEMO_MODE only: returns the matching transcript from data/samples/audio/

The demo engine NEVER listens to the audio. It exists so the demo flow works on a laptop
with no keys and no internet, and every response from it says is_demo=true so the screen
can say so. If the jury should see real recognition, configure Bhashini or Azure.

Audio formats: the PWA's MediaRecorder produces webm/opus in Chrome. Bhashini and Azure's
short-audio REST API want WAV (or OGG/opus for Azure), so webm is converted to 16 kHz mono
WAV with ffmpeg when ffmpeg is on PATH. Without ffmpeg, webm can only go to the demo engine.

NOTE: the Bhashini and Azure request formats follow their public documentation but have not
been run against a live key yet - no key is configured. Treat the first real call as a check.
"""
from __future__ import annotations

import base64
import logging
import shutil
import subprocess
from dataclasses import dataclass
from pathlib import Path
from typing import Protocol

import httpx

from .config import Settings

log = logging.getLogger("fariyad.ai.speech")

DEFAULT_DEMO_TRANSCRIPT = "demo-water-no-supply"


@dataclass(frozen=True)
class Transcript:
    text_gu: str
    confidence: float
    engine: str
    is_demo: bool


class AsrError(Exception):
    pass


class AsrEngine(Protocol):
    name: str

    async def transcribe(self, audio: bytes, filename: str, content_type: str, hint: str | None) -> Transcript: ...


# ------------------------------------------------------------------ audio conversion

def ffmpeg_available() -> bool:
    return shutil.which("ffmpeg") is not None


def to_wav_16k(audio: bytes) -> bytes:
    """Any format ffmpeg reads -> 16 kHz mono 16-bit WAV. Raises AsrError without ffmpeg."""
    if not ffmpeg_available():
        raise AsrError("ffmpeg is not installed, so this audio cannot be converted to WAV")
    proc = subprocess.run(
        ["ffmpeg", "-hide_banner", "-loglevel", "error", "-i", "pipe:0",
         "-ac", "1", "-ar", "16000", "-sample_fmt", "s16", "-f", "wav", "pipe:1"],
        input=audio, capture_output=True, timeout=60, check=False)
    if proc.returncode != 0 or not proc.stdout:
        raise AsrError(f"ffmpeg could not convert the audio: {proc.stderr.decode(errors='replace')[:200]}")
    return proc.stdout


def _is_wav(content_type: str, filename: str) -> bool:
    return "wav" in content_type or filename.lower().endswith(".wav")


# ------------------------------------------------------------------ engines

@dataclass
class BhashiniAsr:
    user_id: str
    api_key: str
    pipeline_id: str
    transport: httpx.AsyncBaseTransport | None = None
    name: str = "bhashini"

    CONFIG_URL = "https://meity-auth.ulcacontrib.org/ulca/apis/v0/model/getModelsPipeline"

    async def transcribe(self, audio, filename, content_type, hint):
        wav = audio if _is_wav(content_type, filename) else to_wav_16k(audio)

        async with httpx.AsyncClient(timeout=30, transport=self.transport) as client:
            # Step 1: ask which ASR service and endpoint to use for Gujarati.
            config = await client.post(self.CONFIG_URL, headers={
                "userID": self.user_id, "ulcaApiKey": self.api_key,
            }, json={
                "pipelineTasks": [{"taskType": "asr", "config": {"language": {"sourceLanguage": "gu"}}}],
                "pipelineRequestConfig": {"pipelineId": self.pipeline_id},
            })
            if config.status_code != 200:
                raise AsrError(f"bhashini config: HTTP {config.status_code}")
            try:
                c = config.json()
                endpoint = c["pipelineInferenceAPIEndPoint"]
                service_id = c["pipelineResponseConfig"][0]["config"][0]["serviceId"]
                auth_name = endpoint["inferenceApiKey"]["name"]
                auth_value = endpoint["inferenceApiKey"]["value"]
                url = endpoint["callbackUrl"]
            except (KeyError, IndexError, TypeError, ValueError) as e:
                raise AsrError("bhashini config: unexpected response shape") from e

            # Step 2: send the audio.
            r = await client.post(url, headers={auth_name: auth_value}, json={
                "pipelineTasks": [{"taskType": "asr", "config": {
                    "language": {"sourceLanguage": "gu"}, "serviceId": service_id,
                    "audioFormat": "wav", "samplingRate": 16000}}],
                "inputData": {"audio": [{"audioContent": base64.b64encode(wav).decode("ascii")}]},
            })
        if r.status_code != 200:
            raise AsrError(f"bhashini: HTTP {r.status_code}")
        try:
            text = r.json()["pipelineResponse"][0]["output"][0]["source"].strip()
        except (KeyError, IndexError, TypeError, ValueError) as e:
            raise AsrError("bhashini: unexpected response shape") from e
        if not text:
            raise AsrError("bhashini returned an empty transcript")
        # Bhashini does not return a confidence; 0.8 says "machine transcript, please confirm".
        return Transcript(text, 0.8, self.name, False)


@dataclass
class AzureAsr:
    key: str
    region: str
    transport: httpx.AsyncBaseTransport | None = None
    name: str = "azure_speech"

    async def transcribe(self, audio, filename, content_type, hint):
        if "ogg" in content_type or filename.lower().endswith(".ogg"):
            body, ctype = audio, "audio/ogg; codecs=opus"
        else:
            body = audio if _is_wav(content_type, filename) else to_wav_16k(audio)
            ctype = "audio/wav; codecs=audio/pcm; samplerate=16000"

        url = (f"https://{self.region}.stt.speech.microsoft.com/speech/recognition/conversation/"
               f"cognitiveservices/v1")
        async with httpx.AsyncClient(timeout=30, transport=self.transport) as client:
            r = await client.post(url, params={"language": "gu-IN", "format": "detailed"},
                                  headers={"Ocp-Apim-Subscription-Key": self.key, "Content-Type": ctype},
                                  content=body)
        if r.status_code != 200:
            raise AsrError(f"azure speech: HTTP {r.status_code}")
        data = r.json()
        if data.get("RecognitionStatus") != "Success":
            raise AsrError(f"azure speech: {data.get('RecognitionStatus')}")
        best = (data.get("NBest") or [{}])[0]
        text = (best.get("Display") or data.get("DisplayText") or "").strip()
        if not text:
            raise AsrError("azure speech returned an empty transcript")
        return Transcript(text, float(best.get("Confidence", 0.8)), self.name, False)


@dataclass
class DemoAsr:
    audio_dir: Path
    name: str = "demo-transcript"

    def available(self) -> list[str]:
        return sorted(p.stem for p in self.audio_dir.glob("*.txt"))

    async def transcribe(self, audio, filename, content_type, hint):
        # A matching name is a deliberate choice of clip; anything else gets the jury-demo
        # sentence, with low confidence so the screen asks the citizen to confirm it.
        for stem, confidence in ((hint, 1.0), (Path(filename or "").stem, 1.0), (DEFAULT_DEMO_TRANSCRIPT, 0.3)):
            if not stem:
                continue
            path = self.audio_dir / f"{stem}.txt"
            if path.is_file():
                return Transcript(path.read_text(encoding="utf-8").strip(), confidence, self.name, True)
        raise AsrError("no demo transcripts in data/samples/audio")


def build_asr_chain(settings: Settings) -> list[AsrEngine]:
    chain: list[AsrEngine] = []
    if settings.bhashini_user_id and settings.bhashini_api_key:
        chain.append(BhashiniAsr(settings.bhashini_user_id, settings.bhashini_api_key, settings.bhashini_pipeline_id))
    if settings.azure_speech_key:
        chain.append(AzureAsr(settings.azure_speech_key, settings.azure_speech_region))
    if settings.demo_mode:
        chain.append(DemoAsr(settings.data_dir / "samples" / "audio"))
    return chain


async def transcribe(chain: list[AsrEngine], audio: bytes, filename: str, content_type: str,
                     hint: str | None) -> tuple[Transcript, list[str]]:
    """First engine that succeeds, plus the reasons the earlier ones did not."""
    failures: list[str] = []
    for engine in chain:
        try:
            return await engine.transcribe(audio, filename, content_type, hint), failures
        except (AsrError, httpx.HTTPError, subprocess.TimeoutExpired) as e:
            log.warning("ASR engine %s failed: %s", engine.name, e)
            failures.append(f"{engine.name}: {e}")
    raise AsrError("; ".join(failures) or
                   "no speech engine configured - set BHASHINI_* or AZURE_SPEECH_KEY, or DEMO_MODE=true")


# ------------------------------------------------------------------ OCR

@dataclass
class DemoOcr:
    """
    "OCR (1-2 sample scans)" is in the keep-it-simple column of CLAUDE.md section 1. No OCR
    engine is chosen yet, so this returns the transcript of a known sample scan from
    data/samples/scans/ by file name, and says plainly that it did not read the image.
    """
    scans_dir: Path
    name: str = "demo-scan-transcript"

    def read(self, filename: str, hint: str | None) -> Transcript:
        for stem in (hint, Path(filename or "").stem):
            if stem and (self.scans_dir / f"{stem}.txt").is_file():
                return Transcript((self.scans_dir / f"{stem}.txt").read_text(encoding="utf-8").strip(),
                                  1.0, self.name, True)
        raise AsrError("no OCR engine is configured, and this is not one of the sample scans "
                       f"in data/samples/scans ({', '.join(sorted(p.stem for p in self.scans_dir.glob('*.txt'))) or 'none'})")
