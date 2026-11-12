# -*- coding: utf-8 -*-
"""
Fariyad Setu - checks that every data file exists, parses, and agrees with the others.

Run:  python data/validate.py
Exit code 0 = all good, 1 = at least one error. Warnings never fail the run.

This is the Step 1 "all data files exist and parse" check, and it is worth re-running
after any hand edit to data/ - the API seeder in Step 2 assumes these invariants hold.
"""
import csv
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MASTERS = os.path.join(HERE, "masters")

errors = []
warnings = []
VALID_LEVELS = {"GramPanchayat", "Taluka", "District", "External"}
VALID_PRIORITIES = {"P1", "P2", "P3"}
VALID_ROLES = {"citizen", "operator", "talati", "branch_officer", "tdo", "ddo",
               "admin", "external_contact"}
# A Gujarati SMS is Unicode, so one segment is 70 characters (CLAUDE.md section 7).
SMS_SEGMENT_CHARS = 70


def err(msg):
    errors.append(msg)


def warn(msg):
    warnings.append(msg)


def load_json(name):
    path = os.path.join(HERE, name)
    if not os.path.exists(path):
        err("missing file: data/%s" % name)
        return None
    try:
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    except ValueError as e:
        err("data/%s is not valid JSON: %s" % (name, e))
        return None


def load_csv(relpath):
    path = os.path.join(HERE, relpath)
    if not os.path.exists(path):
        err("missing file: data/%s" % relpath.replace("\\", "/"))
        return []
    with open(path, encoding="utf-8", newline="") as f:
        rows = list(csv.DictReader(f))
    if not rows:
        warn("data/%s has a header but no rows" % relpath.replace("\\", "/"))
    return rows


def main():
    taxonomy = load_json("taxonomy.json")
    keywords = load_json("keywords.json")
    templates = load_json("templates.json")
    sla = load_csv("sla.csv")
    branches = load_csv(os.path.join("masters", "branches.csv"))
    jurisdictions = load_csv(os.path.join("masters", "jurisdictions.csv"))
    officers = load_csv(os.path.join("masters", "officers.csv"))
    holidays = load_csv(os.path.join("masters", "holidays_2026.csv"))

    # ---- taxonomy ----
    sub_codes = set()
    cat_codes = set()
    if taxonomy:
        for cat in taxonomy.get("categories", []):
            if cat["code"] in cat_codes:
                err("duplicate category code: %s" % cat["code"])
            cat_codes.add(cat["code"])
            for field in ("name_gu", "name_en"):
                if not cat.get(field):
                    err("category %s has no %s" % (cat["code"], field))
            if not cat.get("sub_categories"):
                err("category %s has no sub-categories" % cat["code"])
            for sub in cat.get("sub_categories", []):
                if sub["code"] in sub_codes:
                    err("duplicate sub-category code: %s" % sub["code"])
                sub_codes.add(sub["code"])
                for field in ("name_gu", "name_en"):
                    if not sub.get(field):
                        err("sub-category %s has no %s" % (sub["code"], field))
                if sub.get("default_priority") not in VALID_PRIORITIES:
                    err("sub-category %s has bad priority %r" % (sub["code"], sub.get("default_priority")))

    # ---- branches ----
    branch_codes = {b["code"] for b in branches}
    for b in branches:
        for lvl in b["levels"].split("|"):
            if lvl not in VALID_LEVELS:
                err("branch %s has unknown level %r" % (b["code"], lvl))

    # ---- routing rules / SLA ----
    sla_codes = set()
    for r in sla:
        code = r["sub_category_code"]
        if code in sla_codes:
            err("duplicate routing rule for %s" % code)
        sla_codes.add(code)
        if code not in sub_codes:
            err("sla.csv row %s is not a sub-category in taxonomy.json" % code)
        if r["category_code"] not in cat_codes:
            err("sla.csv row %s has unknown category %s" % (code, r["category_code"]))
        if r["level"] not in VALID_LEVELS:
            err("sla.csv row %s has unknown level %r" % (code, r["level"]))
        if r["branch_code"] not in branch_codes:
            err("sla.csv row %s points at unknown branch %s" % (code, r["branch_code"]))
        if r["priority"] not in VALID_PRIORITIES:
            err("sla.csv row %s has bad priority %r" % (code, r["priority"]))
        try:
            if int(r["sla_days"]) < 1:
                err("sla.csv row %s has sla_days < 1" % code)
        except ValueError:
            err("sla.csv row %s has non-numeric sla_days %r" % (code, r["sla_days"]))
        # The branch must actually operate at the level the rule routes to.
        branch = next((b for b in branches if b["code"] == r["branch_code"]), None)
        if branch and r["level"] not in branch["levels"].split("|"):
            err("sla.csv routes %s to %s at level %s, but that branch only works at %s"
                % (code, r["branch_code"], r["level"], branch["levels"]))

    for code in sorted(sub_codes - sla_codes):
        err("sub-category %s has no routing rule in sla.csv" % code)

    # ---- keywords ----
    if keywords:
        kw_subs = keywords.get("sub_categories", {})
        for code in sorted(sub_codes - set(kw_subs)):
            err("sub-category %s has no keywords (the LLM_PROVIDER=none fallback needs them)" % code)
        for code in sorted(set(kw_subs) - sub_codes):
            err("keywords.json has unknown sub-category %s" % code)
        for code, entry in kw_subs.items():
            if not entry.get("gu"):
                err("keywords for %s have no Gujarati terms" % code)
            if not entry.get("roman"):
                warn("keywords for %s have no Romanised terms" % code)
        for ov in keywords.get("safety_overrides", []):
            if ov.get("priority") != "P1":
                warn("safety override %s is not P1" % ov.get("code"))
            if ov.get("force_sub_category") not in sub_codes:
                err("safety override %s forces unknown sub-category %s"
                    % (ov.get("code"), ov.get("force_sub_category")))

    # ---- jurisdictions ----
    jur_codes = {j["code"] for j in jurisdictions}
    villages = [j for j in jurisdictions if j["level"] == "Village"]
    for j in jurisdictions:
        if j["level"] not in {"District", "Taluka", "GramPanchayat", "Village"}:
            err("jurisdiction %s has unknown level %r" % (j["code"], j["level"]))
        if j["level"] != "District":
            if not j["parent_code"]:
                err("jurisdiction %s has no parent" % j["code"])
            elif j["parent_code"] not in jur_codes:
                err("jurisdiction %s points at unknown parent %s" % (j["code"], j["parent_code"]))
        if not j["name_gu"]:
            err("jurisdiction %s has no Gujarati name" % j["code"])
        try:
            lat, lng = float(j["lat"]), float(j["lng"])
            # Rough bounding box for Botad district - catches a swapped lat/lng or a typo.
            if not (21.5 <= lat <= 23.0 and 71.0 <= lng <= 72.5):
                warn("jurisdiction %s has coordinates outside the Botad area (%s, %s)"
                     % (j["code"], lat, lng))
        except ValueError:
            err("jurisdiction %s has non-numeric coordinates" % j["code"])
    if not villages:
        err("no Village rows in jurisdictions.csv - routing has nothing to attach tickets to")
    for v in villages:
        if v.get("is_sample") != "true":
            err("village %s is not marked is_sample=true - CLAUDE.md forbids presenting "
                "invented villages as real data" % v["code"])

    # ---- officers ----
    seen_officer = set()
    for o in officers:
        if o["code"] in seen_officer:
            err("duplicate officer code %s" % o["code"])
        seen_officer.add(o["code"])
        if o["role"] not in VALID_ROLES:
            err("officer %s has unknown role %r" % (o["code"], o["role"]))
        if o["jurisdiction_code"] not in jur_codes:
            err("officer %s sits in unknown jurisdiction %s" % (o["code"], o["jurisdiction_code"]))
        if o["branch_code"] and o["branch_code"] not in branch_codes:
            err("officer %s belongs to unknown branch %s" % (o["code"], o["branch_code"]))
        if not re.match(r"^\d{10}$", o["mobile"] or ""):
            err("officer %s has a mobile that is not 10 digits: %r" % (o["code"], o["mobile"]))

    # Every routing rule must be able to find an officer, or tickets would hang unassigned.
    jur_by_code = {j["code"]: j for j in jurisdictions}

    def jurisdictions_at(level):
        return [j["code"] for j in jurisdictions if j["level"] == level]

    for r in sla:
        if r["level"] == "External":
            if not any(o["branch_code"] == r["branch_code"] for o in officers):
                err("external rule %s has no contact officer for branch %s"
                    % (r["sub_category_code"], r["branch_code"]))
            continue
        target_level = "GramPanchayat" if r["level"] == "GramPanchayat" else r["level"]
        missing = []
        for jcode in jurisdictions_at(target_level):
            ok = any(o["jurisdiction_code"] == jcode and
                     (o["branch_code"] == r["branch_code"] or o["role"] == "talati")
                     for o in officers)
            if not ok:
                missing.append(jcode)
        if missing:
            err("rule %s (%s / %s) has no officer in: %s"
                % (r["sub_category_code"], r["level"], r["branch_code"], ", ".join(missing[:5])))

    # ---- holidays ----
    for h in holidays:
        if not re.match(r"^\d{4}-\d{2}-\d{2}$", h["date"]):
            err("holiday %r has a bad date" % h["date"])
        elif not h["date"].startswith("2026-"):
            warn("holiday %s is not in 2026" % h["date"])
        if h.get("is_confirmed") != "true":
            warn("holiday %s (%s) is not confirmed yet - see docs/open-questions.md"
                 % (h["date"], h["name_en"]))

    # ---- templates ----
    if templates:
        ph_pattern = re.compile(r"\{([a-z_]+)\}")
        known = set(templates.get("placeholders", {}))
        for name, ev in templates.get("events", {}).items():
            for channel in ev.get("channels", []):
                if channel == "sms" and not ev.get("sms_gu"):
                    err("template %s lists the sms channel but has no sms_gu" % name)
                if channel == "chat" and not ev.get("chat_gu"):
                    err("template %s lists the chat channel but has no chat_gu" % name)
                if channel == "push" and not ev.get("push_body_gu"):
                    err("template %s lists the push channel but has no push_body_gu" % name)
            for key, value in ev.items():
                if not isinstance(value, str):
                    continue
                for ph in ph_pattern.findall(value):
                    if ph not in known:
                        err("template %s.%s uses unknown placeholder {%s}" % (name, key, ph))
            sms = ev.get("sms_gu")
            if sms:
                # Placeholders expand at send time; this is the fixed part only.
                bare = ph_pattern.sub("", sms)
                if len(bare) > SMS_SEGMENT_CHARS:
                    warn("template %s: sms_gu is %d chars before placeholders expand "
                         "(one Unicode SMS segment is %d)" % (name, len(bare), SMS_SEGMENT_CHARS))

    # ---- labelled text samples ----
    sample_dir = os.path.join(HERE, "samples", "text")
    sample_count = 0
    if os.path.isdir(sample_dir):
        for fname in sorted(os.listdir(sample_dir)):
            if not fname.endswith(".jsonl"):
                continue
            with open(os.path.join(sample_dir, fname), encoding="utf-8") as f:
                for lineno, line in enumerate(f, 1):
                    line = line.strip()
                    if not line:
                        continue
                    try:
                        rec = json.loads(line)
                    except ValueError as e:
                        err("samples/text/%s line %d is not valid JSON: %s" % (fname, lineno, e))
                        continue
                    sample_count += 1
                    if rec.get("sub_category") not in sub_codes:
                        err("samples/text/%s line %d is labelled with unknown sub-category %r"
                            % (fname, lineno, rec.get("sub_category")))
                    if rec.get("priority") not in VALID_PRIORITIES:
                        err("samples/text/%s line %d has bad priority %r"
                            % (fname, lineno, rec.get("priority")))
                    if not rec.get("text"):
                        err("samples/text/%s line %d has no text" % (fname, lineno))

    # ---- report ----
    print("Checked: taxonomy %d categories / %d sub-categories, %d routing rules, "
          "%d branches, %d jurisdictions (%d villages), %d officers, %d holidays, "
          "%d templates, %d labelled samples."
          % (len(cat_codes), len(sub_codes), len(sla), len(branches), len(jurisdictions),
             len(villages), len(officers), len(holidays),
             len(templates.get("events", {})) if templates else 0, sample_count))
    for w in warnings:
        print("  WARN  %s" % w)
    for e in errors:
        print("  ERROR %s" % e)
    if errors:
        print("\n%d error(s)." % len(errors))
        return 1
    print("\nAll data files parse and cross-reference correctly (%d warning(s))." % len(warnings))
    return 0


if __name__ == "__main__":
    sys.exit(main())
