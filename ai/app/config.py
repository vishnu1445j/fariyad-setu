# -*- coding: utf-8 -*-
"""
Settings, read from infra/.env (CLAUDE.md section 9) - the same file the API reads.

Real environment variables win over the file, so a test or a one-off run can override a
single value without editing anything.
"""
from __future__ import annotations

import os
from dataclasses import dataclass, field
from functools import lru_cache
from pathlib import Path


def find_repo_root(start: Path | None = None) -> Path:
    """The repo root is the folder holding both infra/ and data/."""
    here = (start or Path(__file__)).resolve()
    for candidate in [here, *here.parents]:
        if (candidate / "infra").is_dir() and (candidate / "data").is_dir():
            return candidate
    raise RuntimeError("Could not find the repo root (a folder with infra/ and data/).")


def parse_dotenv(path: Path) -> dict[str, str]:
    values: dict[str, str] = {}
    if not path.exists():
        return values
    for raw in path.read_text(encoding="utf-8-sig").splitlines():
        line = raw.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        key, value = key.strip(), value.strip()
        if len(value) >= 2 and value[0] == value[-1] and value[0] in "\"'":
            value = value[1:-1]
        elif " #" in value:
            value = value.split(" #", 1)[0].strip()
        values[key] = value
    return values


@dataclass(frozen=True)
class Settings:
    repo_root: Path
    data_dir: Path
    prompts_dir: Path

    demo_mode: bool = True

    llm_provider: str = "none"          # gemini | azure_openai | none
    gemini_api_key: str = ""
    gemini_model: str = "gemini-2.5-flash"
    azure_openai_endpoint: str = ""
    azure_openai_key: str = ""
    azure_openai_deployment: str = ""
    azure_openai_api_version: str = "2024-10-21"

    bhashini_user_id: str = ""
    bhashini_api_key: str = ""
    bhashini_pipeline_id: str = "64392f96daac500b55c543cd"
    azure_speech_key: str = ""
    azure_speech_region: str = "centralindia"

    embedding_provider: str = "hashing"  # hashing | labse

    llm_timeout_seconds: float = 20.0
    extra: dict[str, str] = field(default_factory=dict)

    @property
    def llm_configured(self) -> bool:
        if self.llm_provider == "gemini":
            return bool(self.gemini_api_key)
        if self.llm_provider == "azure_openai":
            return bool(self.azure_openai_endpoint and self.azure_openai_key and self.azure_openai_deployment)
        return False


def _truthy(value: str | None, default: bool) -> bool:
    if value is None or value == "":
        return default
    return value.strip().lower() in {"1", "true", "yes", "on"}


def load_settings(env_file: Path | None = None) -> Settings:
    root = find_repo_root()
    file_values = parse_dotenv(env_file or root / "infra" / ".env")

    def get(key: str, default: str = "") -> str:
        value = os.environ.get(key)
        if value is None:
            value = file_values.get(key)
        return default if value is None or value == "" else value

    return Settings(
        repo_root=root,
        data_dir=root / "data",
        prompts_dir=root / "ai" / "prompts",
        demo_mode=_truthy(get("DEMO_MODE"), True),
        llm_provider=get("LLM_PROVIDER", "none").lower(),
        gemini_api_key=get("GEMINI_API_KEY"),
        gemini_model=get("GEMINI_MODEL", "gemini-2.5-flash"),
        azure_openai_endpoint=get("AZURE_OPENAI_ENDPOINT").rstrip("/"),
        azure_openai_key=get("AZURE_OPENAI_KEY"),
        azure_openai_deployment=get("AZURE_OPENAI_DEPLOYMENT"),
        azure_openai_api_version=get("AZURE_OPENAI_API_VERSION", "2024-10-21"),
        bhashini_user_id=get("BHASHINI_USER_ID"),
        bhashini_api_key=get("BHASHINI_API_KEY"),
        bhashini_pipeline_id=get("BHASHINI_PIPELINE_ID", "64392f96daac500b55c543cd"),
        azure_speech_key=get("AZURE_SPEECH_KEY"),
        azure_speech_region=get("AZURE_SPEECH_REGION", "centralindia"),
        embedding_provider=get("EMBEDDING_PROVIDER", "hashing").lower(),
        llm_timeout_seconds=float(get("LLM_TIMEOUT_SECONDS", "20")),
    )


@lru_cache(maxsize=1)
def get_settings() -> Settings:
    return load_settings()
