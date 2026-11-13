# -*- coding: utf-8 -*-
import sys
from dataclasses import replace
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

AI_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(AI_DIR))

from app.config import Settings, find_repo_root  # noqa: E402
from app.masters import load_masters  # noqa: E402

ROOT = find_repo_root(AI_DIR)


@pytest.fixture(scope="session")
def masters():
    return load_masters(ROOT / "data")


@pytest.fixture
def settings():
    """No keys at all - the state the demo must survive (CLAUDE.md section 9)."""
    return Settings(repo_root=ROOT, data_dir=ROOT / "data", prompts_dir=ROOT / "ai" / "prompts",
                    demo_mode=True, llm_provider="none")


@pytest.fixture
def client(settings):
    from app.main import create_app
    with TestClient(create_app(settings)) as c:
        yield c


@pytest.fixture
def make_client():
    """A client with some settings changed, e.g. make_client(demo_mode=False)."""
    from app.main import create_app
    opened = []

    def _make(**changes):
        s = Settings(repo_root=ROOT, data_dir=ROOT / "data", prompts_dir=ROOT / "ai" / "prompts",
                     demo_mode=True, llm_provider="none")
        c = TestClient(create_app(replace(s, **changes)))
        c.__enter__()
        opened.append(c)
        return c

    yield _make
    for c in opened:
        c.__exit__(None, None, None)
