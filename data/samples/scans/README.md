# data/samples/scans

Demo-mode fallback for `POST /ai/ocr` (CLAUDE.md section 1: "OCR - 1 or 2 sample scans").

No OCR engine has been chosen yet, so the AI service does not read images. It returns the
transcript of a known sample scan, matched by file name - `demo-letter-water.jpg` gets
`demo-letter-water.txt` - and marks the response `is_demo: true`.

Put a synthetic letter (written by the team, never a real citizen) here as an image, with
its transcript beside it under the same name. Never commit a scan of a real person's letter.
