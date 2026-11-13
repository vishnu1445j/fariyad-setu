# -*- coding: utf-8 -*-
"""
Creates labelled SYNTHETIC complaints with the LLM, for measuring the classifier
(CLAUDE.md section 11). Every one is invented - no real citizen text goes in or comes out.

    .venv\\Scripts\\python.exe scripts\\generate_dataset.py --per-style 2
    .venv\\Scripts\\python.exe scripts\\generate_dataset.py --dry-run      # show the request, send nothing

It needs a configured LLM (LLM_PROVIDER + key in infra/.env) and refuses to run without one.
There is deliberately no keyword-based fallback: complaints built from data/keywords.json and
then classified BY data/keywords.json would score near 100% and prove nothing.

For each sub-category and each style it asks for a few complaints, checks every one against
the taxonomy, drops duplicates and anything containing a phone number, and writes
data/samples/text/synthetic_<date>.jsonl. Review the file before committing it - a model can
mislabel, and a wrong label quietly corrupts every metric computed from it.
"""
from __future__ import annotations

import argparse
import asyncio
import json
import re
import sys
from datetime import date
from pathlib import Path

AI_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(AI_DIR))

from app.config import get_settings  # noqa: E402
from app.llm import LlmUnavailable, build_client  # noqa: E402
from app.masters import load_masters  # noqa: E402
from app.privacy import strip_pii  # noqa: E402

STYLES = {
    "formal": "formal written Gujarati, as in a letter to an officer",
    "kathiawadi": "spoken Kathiawadi dialect of the Botad area, as a villager would say it",
    "romanised": "Gujarati typed in Latin letters on a phone, e.g. 'amara gaam ma pani nathi aavtu'",
    "mixed": "Gujarati mixed with English words, as people really speak",
    "typos": "Gujarati with realistic phone-keyboard spelling mistakes and missing anusvara",
}

SYSTEM = """You write realistic but entirely INVENTED citizen complaints for testing a complaint
classifier used by a district office in Gujarat, India. Never use real people's names, phone
numbers, ID numbers or addresses. Do not name specific real villages. Vary length (one to three
sentences), detail and tone. Reply with ONLY a JSON object: {"complaints": ["...", "..."]}"""


def user_prompt(sub, cat, style_desc: str, n: int) -> str:
    return (f"Write {n} different complaints about: {cat.name_en} / {sub.name_en} "
            f"(in Gujarati: {sub.name_gu}).\nStyle: {style_desc}.\n"
            "Each must clearly be about this subject, but do not all start the same way.")


async def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--per-style", type=int, default=2, help="complaints per sub-category per style")
    parser.add_argument("--only", help="comma-separated sub-category codes")
    parser.add_argument("--dry-run", action="store_true", help="print one request and stop")
    args = parser.parse_args()

    settings = get_settings()
    masters = load_masters(settings.data_dir)
    subs = [s for s in masters.sub_categories.values()
            if not args.only or s.code in args.only.split(",")]

    if args.dry_run:
        sub = subs[0]
        print("SYSTEM:\n" + SYSTEM + "\n\nUSER:\n" +
              user_prompt(sub, masters.categories[sub.category_code], STYLES["kathiawadi"], args.per_style))
        return 0

    client = build_client(settings)
    if client is None:
        print("No LLM is configured (LLM_PROVIDER=none or the key is empty in infra/.env).\n"
              "This script only works with an LLM - see the docstring for why there is no fallback.")
        return 2

    out_path = settings.data_dir / "samples" / "text" / f"synthetic_{date.today().isoformat()}.jsonl"
    seen: set[str] = set()
    for path in (settings.data_dir / "samples" / "text").glob("*.jsonl"):
        for line in path.read_text(encoding="utf-8").splitlines():
            if line.strip():
                seen.add(json.loads(line)["text"].strip())

    written = dropped = failed = 0
    with out_path.open("a", encoding="utf-8", newline="\n") as out:
        for sub in subs:
            cat = masters.categories[sub.category_code]
            for style, desc in STYLES.items():
                try:
                    raw = await client.complete_json(SYSTEM, user_prompt(sub, cat, desc, args.per_style))
                    texts = json.loads(re.sub(r"^```(?:json)?|```$", "", raw.strip()))["complaints"]
                except (LlmUnavailable, ValueError, KeyError, TypeError) as e:
                    print(f"  {sub.code}/{style}: failed ({e})")
                    failed += 1
                    continue

                for i, text in enumerate(t.strip() for t in texts if isinstance(t, str)):
                    _, pii = strip_pii(text)
                    if not text or text in seen or pii:
                        dropped += 1          # empty, a repeat, or the model put in a number
                        continue
                    seen.add(text)
                    rec = {"id": f"syn-{date.today():%Y%m%d}-{sub.code}-{style}-{i}", "text": text,
                           "sub_category": sub.code, "priority": sub.default_priority, "style": style,
                           "note": f"synthetic, {client.name}:{client.model}"}
                    out.write(json.dumps(rec, ensure_ascii=False) + "\n")
                    written += 1
            print(f"  {sub.code}: done")

    print(f"Wrote {written} complaints to {out_path.relative_to(settings.repo_root)} "
          f"({dropped} dropped, {failed} requests failed). Review the labels before committing.")
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
