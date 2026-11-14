# -*- coding: utf-8 -*-
"""
Measures the classifier and the duplicate detector, and writes docs/metrics.md
(CLAUDE.md section 11).

    .venv\\Scripts\\python.exe scripts\\evaluate.py

What it reports:
  - top-1 and top-3 sub-category accuracy, macro-F1, auto-route rate, priority accuracy
  - a category-level confusion matrix (sub-category is too wide to read)
  - duplicate precision and recall on pairs built from the samples
  - average processing time per complaint
  - ASR word error rate - only once recorded clips with reference transcripts exist

The held-out rule: every sample is assigned to train or test by a hash of its id (20% test),
so the split never changes between runs. The test texts must never appear in the LLM prompt;
this script refuses to run if one does. Test-set numbers are the headline; numbers on all
samples are shown beside them, labelled.
"""
from __future__ import annotations

import asyncio
import csv
import hashlib
import json
import random
import statistics
import sys
import time
from collections import Counter
from datetime import date
from pathlib import Path

AI_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(AI_DIR))

from sklearn.metrics import confusion_matrix, f1_score  # noqa: E402

from app.analyze import Analyzer  # noqa: E402
from app.config import get_settings  # noqa: E402
from app.embeddings import build_embedder, cosine  # noqa: E402
from app.llm import build_client, load_prompt  # noqa: E402
from app.main import DUPLICATE_THRESHOLD  # noqa: E402
from app.masters import load_masters  # noqa: E402

TEST_SHARE = 5          # 1 in 5 = 20% held out


def is_test(sample_id: str) -> bool:
    return int(hashlib.sha1(sample_id.encode("utf-8")).hexdigest(), 16) % TEST_SHARE == 0


def load_samples(text_dir: Path) -> list[dict]:
    samples = []
    for path in sorted(text_dir.glob("*.jsonl")):
        for line in path.read_text(encoding="utf-8").splitlines():
            if line.strip():
                rec = json.loads(line)
                rec["_source"] = path.name
                samples.append(rec)
    return samples


def guard_prompt(test: list[dict], prompt_path: Path) -> None:
    prompt = prompt_path.read_text(encoding="utf-8")
    leaked = [s["id"] for s in test if s["text"].strip() and s["text"].strip() in prompt]
    if leaked:
        raise SystemExit(f"Refusing to evaluate: held-out test text appears in {prompt_path.name}: {leaked}")


async def classify_all(analyzer: Analyzer, samples: list[dict]) -> list[dict]:
    out = []
    for s in samples:
        t0 = time.perf_counter()
        r = await analyzer.analyse(s["text"])
        out.append({
            "sample": s,
            "pred": r.sub_category or "unknown",
            "top3": [x.sub_category for x in r.suggestions[:3]],
            "priority": r.priority,
            "auto_route": r.auto_route,
            "confidence": r.confidence,
            "ms": (time.perf_counter() - t0) * 1000,
            "engine": r.engine,
        })
    return out


def load_routes(data_dir: Path) -> dict[str, tuple[str, str]]:
    """sub-category -> (level, branch) from data/sla.csv: where a complaint actually goes."""
    with (data_dir / "sla.csv").open(encoding="utf-8", newline="") as f:
        return {r["sub_category_code"]: (r["level"], r["branch_code"]) for r in csv.DictReader(f)}


def metrics(results: list[dict], masters, routes: dict[str, tuple[str, str]]) -> dict:
    if not results:
        return {"n": 0}
    y_true = [r["sample"]["sub_category"] for r in results]
    y_pred = [r["pred"] for r in results]
    labels = sorted(set(y_true))
    routed = [r for r in results if r["auto_route"]]
    # Two sub-categories handled by the same branch at the same level reach the same desk:
    # that disagreement is a labelling question, not a routing mistake.
    same_desk = [routes.get(r["sample"]["sub_category"]) == routes.get(r["pred"]) for r in results]
    wrong_desk_routed = [r for r, ok in zip(results, same_desk) if r["auto_route"] and not ok]
    return {
        "n": len(results),
        "top1": sum(t == p for t, p in zip(y_true, y_pred)) / len(results),
        "top3": sum(r["sample"]["sub_category"] in r["top3"] for r in results) / len(results),
        "macro_f1": f1_score(y_true, y_pred, labels=labels, average="macro", zero_division=0),
        "auto_route_rate": len(routed) / len(results),
        "routing_accuracy": sum(same_desk) / len(results),
        "wrong_desk_auto_routed": len(wrong_desk_routed),
        "accuracy_when_auto_routed": (sum(r["sample"]["sub_category"] == r["pred"] for r in routed) / len(routed)) if routed else None,
        "priority_accuracy": sum(r["priority"] == r["sample"].get("priority") for r in results) / len(results),
        "avg_ms": statistics.mean(r["ms"] for r in results),
        "errors": [(r["sample"]["id"], r["sample"]["sub_category"], r["pred"], r["confidence"])
                   for r in results if r["sample"]["sub_category"] != r["pred"]],
    }


def category_confusion(results: list[dict], masters) -> tuple[list[str], list[list[int]]]:
    def cat(code):
        sub = masters.sub_categories.get(code)
        return sub.category_code if sub else "unknown"

    y_true = [cat(r["sample"]["sub_category"]) for r in results]
    y_pred = [cat(r["pred"]) for r in results]
    labels = sorted(set(y_true) | set(y_pred))
    return labels, confusion_matrix(y_true, y_pred, labels=labels).tolist()


# ------------------------------------------------------------------ duplicates

_SLIPS = [("ી", "િ"), ("ં", ""), ("ૂ", "ુ")]
_FILLERS = ["સાહેબ", "જલદી", "કૃપા કરીને", "હજુ"]


def perturb(text: str, rng: random.Random) -> str:
    """A believable re-telling of the same complaint: a spelling slip and an added word."""
    out = text
    a, b = rng.choice(_SLIPS)
    if a in out:
        out = out.replace(a, b, 1)
    return f"{out} {rng.choice(_FILLERS)}"


def duplicate_eval(samples: list[dict], embedder) -> dict:
    """
    Positive pairs: a sample and a perturbed re-telling of it.
    Negative pairs: two different samples with the SAME sub-category - the hard case, since
    the SQL pre-filter only ever compares complaints about the same subject in the same village.
    """
    rng = random.Random(20261113)
    pos = [(s["text"], perturb(s["text"], rng)) for s in samples]
    by_sub: dict[str, list[str]] = {}
    for s in samples:
        by_sub.setdefault(s["sub_category"], []).append(s["text"])
    neg = [(a, b) for texts in by_sub.values() for i, a in enumerate(texts) for b in texts[i + 1:]]

    def flagged(a, b):
        return cosine(embedder.embed(a), embedder.embed(b)) >= DUPLICATE_THRESHOLD

    tp = sum(flagged(a, b) for a, b in pos)
    fn = len(pos) - tp
    fp = sum(flagged(a, b) for a, b in neg)
    return {
        "positives": len(pos), "negatives": len(neg), "tp": tp, "fn": fn, "fp": fp,
        "precision": tp / (tp + fp) if tp + fp else None,
        "recall": tp / len(pos) if pos else None,
        "pos_scores": [round(cosine(embedder.embed(a), embedder.embed(b)), 3) for a, b in pos],
        "neg_scores": [round(cosine(embedder.embed(a), embedder.embed(b)), 3) for a, b in neg],
    }


# ------------------------------------------------------------------ report

def pct(x) -> str:
    return "n/a" if x is None else f"{x * 100:.0f}%"


def write_report(path: Path, engine: str, model: str, test: dict, all_: dict, conf, dup: dict,
                 sources: Counter, styles: Counter, embedder_model: str) -> None:
    labels, matrix = conf
    lines = [
        "# Metrics",
        "",
        f"Generated by `ai/scripts/evaluate.py` on {date.today().isoformat()}. Re-run it after any change",
        "to `data/keywords.json`, `ai/prompts/analyze.md` or the classifier, and commit the result.",
        "",
        "## Read this first",
        "",
        f"- **Classifier measured:** `{engine}` (`{model}`). With `LLM_PROVIDER=none` this is the",
        "  keyword fallback, not an LLM.",
        f"- **The data is small and team-written.** {all_['n']} labelled complaints "
        f"({', '.join(f'{n} from {s}' for s, n in sources.items())}). The same",
        "  team wrote the keywords, so these numbers are an optimistic upper bound until real,",
        "  anonymised complaints from the DDO office are labelled (open question 5.1).",
        f"- **Held-out test set:** {test['n']} complaints (20%, chosen by a hash of the id, never in the",
        "  prompt). With so few, one mistake moves accuracy by a large step.",
        "- Targets from CLAUDE.md section 11: top-1 >= 85%, top-3 >= 95%, duplicate precision >= 90%.",
        "",
        "## Classification",
        "",
        "| Metric | Held-out test | All labelled | Target |",
        "|---|---|---|---|",
        f"| Complaints | {test['n']} | {all_['n']} | |",
        f"| Top-1 accuracy (sub-category) | {pct(test.get('top1'))} | {pct(all_.get('top1'))} | 85% |",
        f"| Top-3 accuracy | {pct(test.get('top3'))} | {pct(all_.get('top3'))} | 95% |",
        f"| Routed to the right branch and level | {pct(test.get('routing_accuracy'))} | {pct(all_.get('routing_accuracy'))} | |",
        f"| **Sent to the wrong desk with no human check** | **{test.get('wrong_desk_auto_routed', 0)}** | **{all_.get('wrong_desk_auto_routed', 0)}** | 0 |",
        f"| Macro-F1 | {test.get('macro_f1', 0):.2f} | {all_.get('macro_f1', 0):.2f} | |",
        f"| Auto-routed (confidence >= 0.75) | {pct(test.get('auto_route_rate'))} | {pct(all_.get('auto_route_rate'))} | |",
        f"| Accuracy of the auto-routed ones | {pct(test.get('accuracy_when_auto_routed'))} | {pct(all_.get('accuracy_when_auto_routed'))} | |",
        f"| Priority correct | {pct(test.get('priority_accuracy'))} | {pct(all_.get('priority_accuracy'))} | |",
        f"| Average processing time | {test.get('avg_ms', 0):.1f} ms | {all_.get('avg_ms', 0):.1f} ms | |",
        "",
        "\"Auto-routed\" matters as much as accuracy: a complaint below 0.75 is not wrong, it goes",
        "to a human in the triage queue with the top 3 suggestions. The number to watch is the",
        "one in bold - a complaint sent to the wrong desk that nobody looked at first.",
        "",
        f"Styles in the data: {', '.join(f'{k} {v}' for k, v in styles.most_common())}.",
        "",
        "### Category confusion matrix (all labelled; rows = truth, columns = prediction)",
        "",
        "| | " + " | ".join(labels) + " |",
        "|---|" + "---|" * len(labels),
    ]
    for label, row in zip(labels, matrix):
        lines.append(f"| **{label}** | " + " | ".join(str(v) if v else "·" for v in row) + " |")

    lines += ["", "### Mistakes (all labelled)", ""]
    if all_["errors"]:
        lines += ["| Sample | Truth | Predicted | Confidence |", "|---|---|---|---|"]
        lines += [f"| {i} | {t} | {p} | {c:.2f} |" for i, t, p, c in all_["errors"]]
    else:
        lines.append("None.")

    lines += [
        "",
        "## Duplicate detection",
        "",
        f"Embedder: `{embedder_model}`. Threshold: cosine >= {DUPLICATE_THRESHOLD} (CLAUDE.md section 6).",
        "",
        "| | |",
        "|---|---|",
        f"| Positive pairs (a complaint and a re-telling with a slip and an added word) | {dup['positives']} |",
        f"| Negative pairs (two different complaints, same sub-category) | {dup['negatives']} |",
        f"| **Precision** | **{pct(dup['precision'])}** (target 90%) |",
        f"| Recall | {pct(dup['recall'])} |",
        f"| False positives | {dup['fp']} |",
        f"| Lowest positive score | {min(dup['pos_scores']) if dup['pos_scores'] else 'n/a'} |",
        f"| Highest negative score | {max(dup['neg_scores']) if dup['neg_scores'] else 'n/a'} |",
        "",
        "The positive pairs are generated, so recall here is about spelling slips, not real",
        "paraphrase. The hashed n-gram embedder will NOT link \"પાણી નથી આવતું\" with \"નળ બંધ છે\";",
        "LaBSE (`requirements-embeddings.txt`) would, and should be measured the same way.",
        "",
        "## Speech recognition",
        "",
        "Word error rate: **not measured.** No recorded clips with reference transcripts exist yet,",
        "and no Bhashini or Azure key is configured. Record 20+ team clips (with consent), put",
        "each beside its reference `.txt` in `data/samples/audio/`, and extend this script.",
        "",
    ]

    # The whole system under load is measured by infra/load-test.ps1, which writes
    # docs/load-test.md. Its summary is copied in here so metrics.md stays the one place
    # to read every number (re-running this script must not drop it).
    load_test = path.parent / "load-test.md"
    lines += ["## Whole system: processing time and load", ""]
    if load_test.exists():
        body = load_test.read_text(encoding="utf-8").split("\n")
        # Skip the file's own title; keep its sections one level down.
        lines += [("#" + ln) if ln.startswith("## ") else ln for ln in body if not ln.startswith("# ")]
    else:
        lines.append("Not measured yet - run `infra\\load-test.ps1`.")
    lines.append("")
    path.write_text("\n".join(lines), encoding="utf-8")


async def main() -> int:
    settings = get_settings()
    masters = load_masters(settings.data_dir)
    samples = load_samples(settings.data_dir / "samples" / "text")
    if not samples:
        print("No labelled samples in data/samples/text/.")
        return 1

    unknown = [s["id"] for s in samples if s["sub_category"] not in masters.sub_categories]
    if unknown:
        print(f"Samples labelled with sub-categories that do not exist: {unknown}")
        return 1

    test = [s for s in samples if is_test(s["id"])]
    guard_prompt(test, settings.prompts_dir / "analyze.md")

    llm = build_client(settings)
    analyzer = Analyzer(masters, llm, load_prompt(settings.prompts_dir, masters) if llm else None)
    embedder, _ = build_embedder(settings.embedding_provider)

    results = await classify_all(analyzer, samples)
    test_ids = {s["id"] for s in test}
    test_results = [r for r in results if r["sample"]["id"] in test_ids]

    routes = load_routes(settings.data_dir)
    m_test, m_all = metrics(test_results, masters, routes), metrics(results, masters, routes)
    conf = category_confusion(results, masters)
    dup = duplicate_eval(samples, embedder)

    engine = results[0]["engine"]
    model = f"{llm.name}:{llm.model}" if llm else f"rules:{masters.version}"
    out = settings.repo_root / "docs" / "metrics.md"
    write_report(out, engine, model, m_test, m_all, conf, dup,
                 Counter(s["_source"] for s in samples), Counter(s.get("style", "?") for s in samples),
                 embedder.model)

    print(f"Classifier {engine}: top-1 {pct(m_test.get('top1'))} on {m_test['n']} held-out, "
          f"{pct(m_all['top1'])} on all {m_all['n']}; top-3 {pct(m_all['top3'])}; macro-F1 {m_all['macro_f1']:.2f}")
    print(f"Right branch+level {pct(m_all['routing_accuracy'])}; wrong desk with no human check: {m_all['wrong_desk_auto_routed']}")
    print(f"Auto-routed {pct(m_all['auto_route_rate'])}; priority correct {pct(m_all['priority_accuracy'])}; "
          f"{m_all['avg_ms']:.1f} ms per complaint")
    print(f"Duplicates: precision {pct(dup['precision'])}, recall {pct(dup['recall'])} "
          f"({dup['positives']} positive / {dup['negatives']} negative pairs)")
    for e in m_all["errors"]:
        print(f"  miss: {e[0]} truth={e[1]} predicted={e[2]} conf={e[3]:.2f}")
    print(f"Wrote {out.relative_to(settings.repo_root)}")
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
