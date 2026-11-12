# data/samples/audio

Demo-mode fallback for speech-to-text.

When no ASR key is configured (`BHASHINI_*` and `AZURE_SPEECH_*` empty) and `DEMO_MODE=true`,
`POST /ai/transcribe` does not call any cloud service. It looks for a transcript file here
instead, so the demo still works on a laptop with no internet.

**Naming convention:** an audio clip and its transcript share a base name.

```
demo-water-no-supply.webm     the recording (NOT committed - see .gitignore)
demo-water-no-supply.txt      the Gujarati transcript (committed)
```

The AI service matches on the uploaded file name first; if the upload has no usable name it
falls back to `demo-water-no-supply.txt`, which is the complaint used in the jury demo
(CLAUDE.md section 12).

**Never commit audio of a real person without their consent.** `.gitignore` excludes
`*.webm`, `*.ogg`, `*.wav` and `*.m4a` in this folder for exactly that reason - keep the
clips on the team drive and commit only the transcripts.
