"""Generates the starter sounds, so none of them is a copyrighted clip.

Needs numpy and espeak-ng. Run: python tools/generate_sounds.py
"""
import io
import subprocess
import wave
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np

SR = 48000
OUT = Path(__file__).parent.parent / "src/MemeBoard.App/Assets/Sounds"


def t(seconds):
    return np.arange(int(seconds * SR)) / SR


def phase(freq):
    """Phase for a frequency that changes over time."""
    return 2 * np.pi * np.cumsum(freq) / SR


def brass(freq, harmonics=14, bright=0.75):
    """A buzzy, horn-like tone."""
    p = phase(freq)
    return sum(np.sin(k * p) * bright**k for k in range(1, harmonics + 1))


def fade(x, attack=0.01, release=0.05):
    x = x.copy()
    a, r = int(attack * SR), int(release * SR)
    x[:a] *= np.linspace(0, 1, a)
    x[-r:] *= np.linspace(1, 0, r)
    return x


def echo(x, delay=0.11, amount=0.35, repeats=4):
    d = int(delay * SR)
    out = np.zeros(len(x) + d * repeats)
    for i in range(repeats + 1):
        out[i * d : i * d + len(x)] += x * amount**i
    return out


def place(total, parts):
    out = np.zeros(int(total * SR))
    for start, x in parts:
        s = int(start * SR)
        x = x[: len(out) - s]
        out[s : s + len(x)] += x
    return out


def say(text, pitch, speed, voice="en-us", rate=1.0):
    """Speech. rate below 1 makes it deeper and slower."""
    raw = subprocess.run(
        ["espeak-ng", "-v", voice, "-p", str(pitch), "-s", str(speed), "-a", "180", "--stdout", text],
        check=True, capture_output=True).stdout
    with wave.open(io.BytesIO(raw)) as w:
        sr = w.getframerate()
        x = np.frombuffer(raw[44:], dtype="<i2").astype(float) / 32768
    loud = np.flatnonzero(np.abs(x) > 0.01)
    x = x[loud[0] : loud[-1]]
    n = int(len(x) * SR / sr / rate)
    x = np.interp(np.linspace(0, len(x) - 1, n), np.arange(len(x)), x)
    return fade(np.tanh(x / np.abs(x).max() * 2.5), 0.003, 0.02)  # punchier


def noise(seconds, seed=1):
    return np.random.default_rng(seed).uniform(-1, 1, int(seconds * SR))


def airhorn():
    def blast(sec):
        f = 1 + 0.03 * np.exp(-t(sec) * 25)
        return fade(np.tanh(sum(brass(b * f, 16, 0.88) for b in (466, 554, 698)) * 0.5), 0.005, 0.04)
    return echo(place(1.75, [(0, blast(0.13)), (0.19, blast(0.13)), (0.38, blast(0.13)), (0.57, blast(1.1))]), 0.07, 0.25, 3)


def sad_trombone():
    parts = []
    for i, (f, sec) in enumerate([(311, 0.42), (294, 0.42), (277, 0.42), (262, 1.6)]):
        x = t(sec)
        vib = 1 + (0.035 if i == 3 else 0.006) * np.sin(2 * np.pi * 5.5 * x)
        bend = 1 - (0.08 * x / sec if i == 3 else 0)
        wah = 0.65 + 0.35 * np.sin(np.pi * np.minimum(x / sec, 1))
        parts.append((i * 0.47, fade(brass(f * vib * bend) * wah, 0.04, 0.12)))
    return place(3.2, parts)


def ba_dum_tss():
    def drum(f):
        x = t(0.3)
        return np.sin(phase(f * (1 + 0.8 * np.exp(-x * 40)))) * np.exp(-x * 14) + 0.3 * noise(0.3) * np.exp(-x * 60)
    x = t(1.5)
    cymbal = np.diff(noise(1.5, 2), prepend=0) * np.exp(-x * 3.2) * 0.8
    return place(2.0, [(0, drum(190)), (0.17, drum(130)), (0.45, drum(75)), (0.45, cymbal)])


def wrong_buzzer():
    def buzz(sec):
        return fade(np.sign(np.sin(phase(np.full(int(sec * SR), 110.0)))) + 0.7 * np.sign(np.sin(phase(np.full(int(sec * SR), 116.0)))), 0.005, 0.03)
    return place(1.1, [(0, buzz(0.22)), (0.3, buzz(0.7))])


def victory():
    notes = [(523, 0, 0.12), (523, 0.15, 0.12), (523, 0.3, 0.12), (659, 0.45, 0.3), (587, 0.78, 0.15), (659, 0.95, 0.15), (784, 1.12, 1.1)]
    parts = [(s, fade(sum(brass(np.full(int(d * SR), f * m), 10, 0.65) for m in (1, 0.75, 0.5)), 0.01, 0.06)) for f, s, d in notes]
    return echo(place(2.3, parts), 0.09, 0.3, 3)


def dramatic_sting():
    def hit(freqs, sec):
        x = t(sec)
        return fade(sum(brass(np.full(len(x), f), 18, 0.8) for f in freqs) * np.exp(-x * 1.6), 0.005, 0.2)
    return echo(place(3.0, [(0, hit((147, 175, 208), 0.35)), (0.4, hit((139, 165, 196), 0.35)), (0.8, hit((98, 117, 139, 196), 2.1))]), 0.13, 0.35, 4)


def boing():
    x = t(0.9)
    f = 170 + 130 * x + 90 * np.sin(2 * np.pi * (16 - 6 * x) * x) * np.exp(-x * 2)
    return fade(brass(f, 6, 0.5) * np.exp(-x * 3.5), 0.003, 0.1)


def crickets():
    x = t(0.045)
    pulse = np.sin(2 * np.pi * 4300 * x) * np.sin(np.pi * x / 0.045) ** 2
    parts = [(c + p * 0.06, pulse) for c in (0.1, 0.8, 1.5, 2.2, 2.9) for p in range(4)]
    parts += [(c + p * 0.055, pulse * 0.3) for c in (0.45, 1.2, 1.95, 2.6) for p in range(3)]
    return place(3.4, parts)


SOUNDS = {
    "holy-shit": lambda: echo(say("Holy shit!", 25, 125, rate=0.82), 0.12, 0.4),
    "oh-my-god": lambda: echo(say("Oh! My! God!", 70, 130), 0.1, 0.3),
    "get-rekt": lambda: echo(say("Get wrecked!", 15, 130, rate=0.75), 0.14, 0.45),
    "run-away": lambda: say("Run away! Run away!", 95, 210, rate=1.15),
    "are-you-kidding-me": lambda: say("Are you kidding me?!", 60, 150, "en-gb"),
    "nice-one": lambda: say("Nice one!", 50, 135, "en-gb"),
    "good-game": lambda: echo(say("Good game. Easy.", 10, 120, rate=0.85), 0.12, 0.3),
    "airhorn": airhorn, "sad-trombone": sad_trombone, "ba-dum-tss": ba_dum_tss, "wrong-buzzer": wrong_buzzer,
    "victory": victory, "dramatic-sting": dramatic_sting, "boing": boing, "crickets": crickets,
}


def build(name):
    x = SOUNDS[name]()
    x = np.round(x / np.abs(x).max() * 0.8 * 32767).astype("<i2")
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(np.repeat(x, 2).tobytes())


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    with ThreadPoolExecutor() as pool:
        list(pool.map(build, SOUNDS))
