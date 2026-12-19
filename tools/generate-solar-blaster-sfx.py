#!/usr/bin/env python3
"""Generate the solar blaster bank through ElevenLabs on the development Mac."""
import os
from pathlib import Path
import runpy
import subprocess
from tempfile import TemporaryDirectory
from urllib.error import HTTPError

PROJECT = Path(__file__).resolve().parents[1]
BANK = PROJECT / "Assets/Game/Resources/Boundary/SolarBlaster"
CUES = {
    "DischargeA": (0.65, "Instant tight magnetic latch and a thick solar plasma pulse with a descending ion whistle."),
    "DischargeB": (0.65, "Punchy resonator pop, two harmonized metallic pings and a fast electrical zip."),
    "DischargeC": (0.65, "Deep capacitive thump, crackling saturated energy burst and a short bright vapor tail."),
    "DischargeD": (0.65, "Snappy coil discharge with a glassy overtone, low punch and brief sizzling decay."),
    "Intake": (0.7, "A small star is drawn into an alien induction chamber. Magnetic rising chirp, a precise locking click, then a warm harmonic bloom."),
    "Idle": (2, "Seamless restrained warm solar reactor idle. Low even pulsing hum and faint high harmonic interference, no attack."),
    "Charge": (2, "Seamless isolated alien capacitor under tension. Resonant electrical whine with a fine vibrating overtone, stable looping body."),
    "Vent": (0.55, "A controlled electrical bleed descending in pitch, with a short soft mechanical valve click."),
}


def main():
    key = os.environ.get("ELEVENLABS_API_KEY")
    if not key:
        raise SystemExit("Set ELEVENLABS_API_KEY in the development environment.")
    generate = runpy.run_path(str(PROJECT / "tools/generate-elevenlabs-sfx.py"))["generate"]
    with TemporaryDirectory(dir=PROJECT.parent) as directory:
        staging = Path(directory)
        for name, (duration, prompt) in CUES.items():
            try:
                data = generate(prompt + " Dry isolated mono sci-fi game effect. No voice, ambience or music.", duration, key)
            except HTTPError as error:
                raise SystemExit(f"ElevenLabs rejected {name} with HTTP {error.code}.") from None
            mp3 = staging / (name + ".mp3")
            mp3.write_bytes(data)
            subprocess.run(["afconvert", "-f", "WAVE", "-d", "LEI16@32000", "-c", "1",
                            str(mp3), str(staging / (name + ".wav"))], check=True)
        for name in CUES:
            (staging / (name + ".wav")).replace(BANK / (name + ".wav"))


if __name__ == "__main__":
    main()
