#!/usr/bin/env python3
"""Mix the ElevenLabs cue stems and encode Unity's rendered victory frames."""

import argparse
from pathlib import Path
import subprocess


# Source cue, start time, gain in dB, pan and filter.
CUES = {
    "beard": [("ting", 1.84, 15, 0, "highpass=f=400,lowpass=f=7800,afade=t=out:st=0.10:d=0.34")],
    "sun_ducker": [
        ("release", .633, -13, .20, "highpass=f=145"),
        ("flight", .93, -5, .25, "highpass=f=225"),
        ("flight", 1.31, -7, -.16, "asetrate=42900,aresample=48000,highpass=f=280"),
        ("flight", 1.76, -8, -.32, "asetrate=52500,aresample=48000,highpass=f=370"),
        ("descent", 2.30, -6, -.35, "highpass=f=195"),
        ("strike", 2.633, 1, -.28, "equalizer=f=290:t=q:w=1:g=3"),
        ("ring", 2.69, 1, -.30, "highpass=f=440"),
        ("rubble", 2.69, 4, -.27, "highpass=f=180"),
    ],
    "turtle": [
        ("puff", .667, -15, .03, "highpass=f=110"),
        ("spin", .85, -15, -.08, "highpass=f=170"),
        ("spin", 1.23, -16, .16, "asetrate=42600,aresample=48000,highpass=f=215"),
        ("spin", 1.56, -22, -.10, "highpass=f=245,afade=t=out:st=0.16:d=0.24"),
        ("land", 2.067, 5, 0, "equalizer=f=270:t=q:w=1:g=4"),
    ],
    "stripes": [
        ("void", .08, -19, 0, "highpass=f=100,lowpass=f=3000"),
        ("ignite", 1.267, -6, .27, "highpass=f=100"),
        ("solar", 1.87, -17, .23, "afade=t=in:d=0.32,afade=t=out:st=1.6:d=0.7"),
        ("solar", 3.30, -15, .27, "afade=t=in:d=0.48,afade=t=out:st=1.20:d=1.02"),
        ("throw", 4.067, -7, .18, "highpass=f=110"),
        ("throw", 4.49, -13, -.22, "asetrate=41200,aresample=48000,lowpass=f=4800"),
        ("gravity", 4.62, -6, -.21, "highpass=f=75,afade=t=out:st=0.75:d=0.19"),
        ("eruption", 6.267, -6, -.15, "highpass=f=42,equalizer=f=430:t=q:w=1:g=3"),
    ],
}

COLOR_METADATA = [
    "-bsf:v", "h264_metadata=colour_primaries=1:transfer_characteristics=1:"
    "matrix_coefficients=1:video_full_range_flag=0",
    "-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709",
    "-color_range", "tv", "-movflags", "+faststart+write_colr",
]


def run(ffmpeg, args):
    subprocess.run([ffmpeg, "-hide_banner", "-loglevel", "error", "-y", *args], check=True)


def finish(ffmpeg, frames, stems, destination, previews, name):
    frame_folder = frames / name
    count = len(list(frame_folder.glob("*.png")))
    if not count:
        raise ValueError(f"No frames for {name} in {frame_folder}")
    duration = count / 30
    inputs = []
    track_filters = []
    for index, (stem, start, gain, pan, fx) in enumerate(CUES[name], 1):
        inputs.extend(["-i", str(stems / f"{stem}.mp3")])
        left = min(1, 1 - pan)
        right = min(1, 1 + pan)
        delay = round(start * 1000)
        track_filters.append(
            f"[{index}:a]aresample=48000,aformat=channel_layouts=mono,{fx},"
            f"volume={gain}dB,pan=stereo|c0={left:.2f}*c0|c1={right:.2f}*c0,"
            f"adelay={delay}:all=1[a{index}]"
        )
    labels = "".join(f"[a{i}]" for i in range(1, len(track_filters) + 1))
    track_filters.append(
        f"{labels}amix=inputs={len(track_filters)}:normalize=0,"
        f"volume=6dB,alimiter=limit=.89:level=false:latency=true,apad,atrim=duration={duration:.6f}[mix]"
    )
    movie = destination / f"{name}.mp4"
    run(ffmpeg, [
        "-framerate", "30", "-i", str(frame_folder / "%04d.png"), *inputs,
        "-filter_complex", ";".join(track_filters), "-map", "0:v", "-map", "[mix]",
        "-c:v", "libx264", "-preset", "slow", "-crf", "17", "-profile:v", "main",
        "-pix_fmt", "yuv420p", "-g", "30", "-c:a", "aac", "-b:a", "192k",
        *COLOR_METADATA, "-t", f"{duration:.6f}", str(movie),
    ])
    if previews:
        # Add the same opening and closing fades seen in the game.
        run(ffmpeg, [
            "-i", str(movie), "-vf", f"fade=t=in:d=0.18,fade=t=out:st={duration-.80:.6f}:d=0.32",
            "-c:v", "libx264", "-crf", "18", "-pix_fmt", "yuv420p", "-c:a", "copy",
            *COLOR_METADATA, str(previews / f"{name}.mp4"),
        ])
    print(f"{name} • {count} frames • {duration:.2f}s • {movie.stat().st_size:,} bytes", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("frames", type=Path)
    parser.add_argument("stems", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("--previews", type=Path)
    parser.add_argument("--ffmpeg", default="ffmpeg")
    args = parser.parse_args()
    args.destination.mkdir(parents=True, exist_ok=True)
    if args.previews:
        args.previews.mkdir(parents=True, exist_ok=True)
    for name in CUES:
        finish(args.ffmpeg, args.frames, args.stems, args.destination, args.previews, name)


if __name__ == "__main__":
    main()
