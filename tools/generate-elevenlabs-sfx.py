#!/usr/bin/env python3
"""Generate the Phase 2 spatial audio cues for the Coliseum audio bank."""

import argparse
import json
import math
import os
from pathlib import Path
import sys
from tempfile import NamedTemporaryFile
from urllib.error import HTTPError
from urllib.request import Request, urlopen


PROJECT = Path(__file__).resolve().parents[1]
MANIFEST = PROJECT / "Docs" / "PHASE_2_AUDIO_MANIFEST.md"
AUDIO_DIR = PROJECT / "Assets" / "SFX"
ENDPOINT = "https://api.elevenlabs.io/v1/sound-generation"
STYLE = " Dry, isolated game sound effect. No music, speech, or room reverb."
TABLE_HEADER = "| Path | Timing | Integration | Duration (seconds) | Prompt |"


def parse_manifest(manifest):
    lines = manifest.read_text(encoding="utf-8").splitlines()
    header = next((i for i, line in enumerate(lines) if line.strip() == TABLE_HEADER), None)
    if header is None:
        raise ValueError("Expected the sound effects table")

    cues = {}
    for line_number, line in enumerate(lines[header + 2:], start=header + 3):
        if not line.strip().startswith("|"):
            break
        try:
            relative_path, _, _, duration_text, prompt = (
                cell.strip() for cell in line.strip().strip("|").split("|")
            )
            path = PROJECT / relative_path
            if path.parent != AUDIO_DIR or path.suffix != ".mp3":
                raise ValueError("Expected an MP3 path directly under Assets/SFX")
            if not prompt or path in cues:
                raise ValueError("Expected a unique path and a nonempty prompt")
            duration = float(duration_text) if duration_text else None
            if duration is not None and (not math.isfinite(duration) or duration <= 0):
                raise ValueError("Expected a positive duration in seconds")
        except ValueError as error:
            raise ValueError(f"Line {line_number}: {error}") from error
        cues[path] = (prompt + STYLE, duration)

    if not cues:
        raise ValueError("The sound effects table is empty")
    return cues


def generate(prompt, duration, api_key):
    payload = {"text": prompt, "prompt_influence": 0.35}
    if duration is not None:
        payload["duration_seconds"] = duration
    request = Request(
        ENDPOINT,
        data=json.dumps(payload).encode("utf-8"),
        headers={
            "xi-api-key": api_key,
            "Content-Type": "application/json",
            "Accept": "audio/mpeg",
        },
        method="POST",
    )
    with urlopen(request, timeout=120) as response:
        audio = response.read()
        if response.headers.get_content_type() != "audio/mpeg" or not audio:
            raise ValueError("ElevenLabs returned no MP3 audio")
        return audio


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--force", action="store_true", help="regenerate existing MP3 files")
    args = parser.parse_args()

    try:
        cues = parse_manifest(MANIFEST)
    except (OSError, ValueError) as error:
        parser.exit(1, f"{MANIFEST.relative_to(PROJECT)}: {error}\n")

    api_key = None
    generated = skipped = 0
    for path, (prompt, duration) in cues.items():
        relative_path = path.relative_to(PROJECT)
        if path.exists() and not args.force:
            print(f"Skipped {relative_path} ({path.stat().st_size:,} bytes)", flush=True)
            skipped += 1
            continue
        try:
            if api_key is None:
                api_key = os.environ["ELEVENLABS_API_KEY"]
            audio = generate(prompt, duration, api_key)
            with NamedTemporaryFile(dir=path.parent, prefix=".", delete=False) as temp:
                temp_path = Path(temp.name)
                try:
                    temp.write(audio)
                    temp.close()
                    temp_path.replace(path)
                finally:
                    temp_path.unlink(missing_ok=True)
        except KeyError:
            parser.exit(1, "Set ELEVENLABS_API_KEY before generating audio.\n")
        except HTTPError as error:
            parser.exit(1, f"Failed {relative_path}: HTTP {error.code}.\n")
        except (OSError, ValueError) as error:
            parser.exit(1, f"Failed {relative_path}: {error}\n")
        print(f"Generated {relative_path} ({len(audio):,} bytes)", flush=True)
        generated += 1

    print(f"{generated} generated, {skipped} skipped.")


if __name__ == "__main__":
    sys.exit(main())
