# data/

Master data and reference files. The API seeder (Step 2) loads everything here into
PostgreSQL; the AI service (Step 4) reads `taxonomy.json` and `keywords.json` directly.

**None of this is real Botad data.** See the warning at the bottom.

## Files

| File | What it is |
|---|---|
| `taxonomy.json` | 9 categories → 39 sub-categories, Gujarati + English names, default priority |
| `sla.csv` | The routing rules table: sub-category → level + branch + SLA days + priority |
| `keywords.json` | Gujarati and Romanised keywords per sub-category, plus the P1 safety-word overrides |
| `templates.json` | Gujarati/English message templates for chat, push and SMS |
| `masters/branches.csv` | Panchayat branches and the levels each one works at |
| `masters/jurisdictions.csv` | District → taluka → Gram Panchayat → village, with coordinates |
| `masters/officers.csv` | One sample officer per branch per jurisdiction, plus TDOs, DDO, operators, admin |
| `masters/holidays_2026.csv` | Non-working days for the SLA clock |
| `samples/text/*.jsonl` | Labelled complaint examples for the classifier |
| `samples/audio/*.txt` | Transcripts used as the demo-mode speech-to-text fallback |

## Scripts

```powershell
python .\data\validate.py              # check everything parses and cross-references
python .\data\generate_sample_data.py  # regenerate the sample files (OVERWRITES them)
```

`validate.py` is the one to run often. It checks that every sub-category has a routing rule
*and* keywords, that every rule points at a branch that actually works at that level, that
every rule can find an officer, that villages are flagged as sample data, that message
templates only use known placeholders, and that Gujarati SMS text fits a 70-character
Unicode segment.

`generate_sample_data.py` holds the single source for the sample taxonomy, routing rules and
keywords, so those three can never drift apart. **Once real data arrives from the DDO office,
edit the generated files directly and stop running the generator** — re-running it would
overwrite the real data.

## Conventions

- Codes are lowercase `snake_case` (`water_no_supply`); jurisdiction codes are uppercase (`T-BOTAD`).
- Gujarati is the primary language: `name_gu` is what a citizen or officer sees, `name_en` is
  for dashboards, logs and exports.
- Priorities: `P1` અતિ તાકીદ · `P2` તાકીદ · `P3` સામાન્ય.
- Levels: `GramPanchayat`, `Taluka`, `District`, `External`.
- Boolean columns in CSV are the literal strings `true` / `false`.

## Sample-data warning

Villages, Gram Panchayats, officers, phone numbers and SLA days are **placeholders**:

- village and GP names are literally "નમૂના ગામ …" / "Sample Village …", all `is_sample=true`
- coordinates are random points around approximate taluka centres, for the heat map only
- officer phone numbers are fake (`99999xxxxx`) and emails use `example.com`
- only fixed-date holidays are listed — festival dates were left out rather than guessed,
  because a wrong holiday silently shifts every SLA due date

The district name and the four taluka names come from problem statement PS000190 and are
real; their LGD codes and coordinates still need confirming.

Everything awaiting confirmation is tracked in [../docs/open-questions.md](../docs/open-questions.md).
