#!/usr/bin/env python3
"""Generates the USB Helper test tune: original, made from math only, so there is no third-party licence.
Several instruments with a deep bass, 8 bars at 120 bpm (16 s), seamless loop: every note's tail that runs past
the end is wrapped onto the start. Output: 48 kHz, 16-bit, stereo WAV. Usage: make_tune.py out.wav"""
import sys, wave
import numpy as np

SR = 48000
BPM = 120
BEAT = 60 / BPM
BARS = 8
N = int(SR * BEAT * 4 * BARS)
rng = np.random.default_rng(7)
L = np.zeros(N); R = np.zeros(N)

def hz(m): return 440 * 2 ** ((m - 69) / 12)

def put(buf, start, sig, pan=0.0):
    """Add sig at start, wrapping past the end so the loop has no seam."""
    idx = (start + np.arange(len(sig))) % N
    np.add.at(L, idx, sig * (1 - pan) / 2 * 2 ** 0.5 * 0.7071 * (1 if buf is None else 1))
    np.add.at(R, idx, sig * (1 + pan) / 2 * 2 ** 0.5 * 0.7071)

def env(n, a, d, s, r_len):
    t = np.arange(n) / SR
    e = np.minimum(t / max(a, 1e-4), 1) * (s + (1 - s) * np.exp(-t / max(d, 1e-4)))
    rel = int(r_len * SR); e[-rel:] *= np.linspace(1, 0, rel)
    return e

def bass(m, dur):
    n = int((dur + 0.15) * SR); t = np.arange(n) / SR; f = hz(m)
    sig = np.sin(2 * np.pi * f * t) + 0.35 * np.sin(2 * np.pi * 2 * f * t) + 0.12 * np.sin(2 * np.pi * 3 * f * t)
    return sig * env(n, 0.01, 0.6, 0.8, 0.12) * 0.9

def kick():
    n = int(0.35 * SR); t = np.arange(n) / SR
    f = 45 + 110 * np.exp(-t * 28)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 9) * 0.9

def hat(open_=False):
    n = int((0.25 if open_ else 0.06) * SR); t = np.arange(n) / SR
    x = rng.standard_normal(n); x = np.diff(x, prepend=0)  # high-passed noise
    return x * np.exp(-t * (14 if open_ else 70)) * 0.18

def snare():
    n = int(0.25 * SR); t = np.arange(n) / SR
    return (rng.standard_normal(n) * 0.5 + np.sin(2 * np.pi * 190 * t)) * np.exp(-t * 20) * 0.35

def pad(ms, dur):
    n = int((dur + 0.6) * SR); t = np.arange(n) / SR; sig = 0
    for m in ms:
        for det in (-0.07, 0.07):  # two slightly detuned saws per note = warm, wide
            f = hz(m) * 2 ** (det / 12)
            sig = sig + (2 * ((f * t) % 1) - 1) * 0.5
    sig = np.convolve(sig, np.ones(24) / 24, mode="same")  # soften the saws
    return sig * env(n, 0.25, 5, 0.9, 0.5) * 0.07

def pluck(m, dur=0.5):
    n = int(dur * SR); t = np.arange(n) / SR; f = hz(m)
    sig = np.sin(2 * np.pi * f * t) + 0.4 * np.sin(2 * np.pi * 2 * f * t) * np.exp(-t * 8) + 0.2 * np.sin(2 * np.pi * 3 * f * t) * np.exp(-t * 14)
    return sig * np.exp(-t * 7) * 0.22

def lead(m, dur):
    n = int((dur + 0.2) * SR); t = np.arange(n) / SR; f = hz(m)
    vib = 1 + 0.004 * np.sin(2 * np.pi * 5.5 * t)
    sig = np.sin(2 * np.pi * f * vib * t) + 0.3 * np.sin(2 * np.pi * 2 * f * t) + 0.1 * np.sin(2 * np.pi * 3 * f * t)
    return sig * env(n, 0.03, 3, 0.8, 0.18) * 0.2

# chords per bar (Am F C G, twice): root note for bass (low), pad notes
prog = [(33, [57, 60, 64]), (29, [53, 57, 60]), (36, [55, 60, 64]), (31, [55, 59, 62])] * 2
melody = {  # (bar, beat, midi, beats) a simple singable line over bars 2..8; bar 0 and 1 stay open for the loop point
    2: [(0, 76, 1.5), (1.5, 72, .5), (2, 74, 1), (3, 71, 1)],
    3: [(0, 71, 2), (2, 72, 1), (3, 74, 1)],
    4: [(0, 76, 1.5), (1.5, 79, .5), (2, 76, 1), (3, 72, 1)],
    5: [(0, 74, 2), (2, 71, 1), (3, 69, 1)],
    6: [(0, 72, 1), (1, 76, 1), (2, 79, 1.5), (3.5, 76, .5)],
    7: [(0, 74, 3), (3, 71, 1)],
}
for bar in range(BARS):
    b0 = bar * 4 * BEAT; root, notes = prog[bar]
    S = lambda beat: int(SR * (b0 + beat * BEAT))
    put(None, S(0), pad(notes, 4 * BEAT), pan=0.0)
    for k in range(4):  # four on the floor kick, backbeat snare, eighth hats
        put(None, S(k), kick())
        if k in (1, 3): put(None, S(k), snare(), 0.1)
    for e in range(8):
        put(None, S(e / 2), hat(e == 7), 0.25 if e % 2 else -0.25)
    # bass: root on 1, octave pump on the "and" of 2 and 4
    put(None, S(0), bass(root, 1.4 * BEAT)); put(None, S(1.5), bass(root + 12, 0.45 * BEAT)); put(None, S(2), bass(root, 1.4 * BEAT)); put(None, S(3.5), bass(root + 12, 0.45 * BEAT))
    # arpeggio on sixteenths (offset left/right so it moves)
    arp = [notes[0] + 12, notes[1] + 12, notes[2] + 12, notes[1] + 12]
    for s in range(16):
        put(None, S(s / 4), pluck(arp[s % 4]), -0.5 if s % 2 else 0.5)
    for beat, m, ln in melody.get(bar, []):
        put(None, S(beat), lead(m, ln * BEAT), 0.15)

peak = max(np.abs(L).max(), np.abs(R).max())
out = np.stack([L, R], 1) / peak * 0.8  # headroom: nothing near clipping
pcm = (np.clip(out, -1, 1) * 32767).astype("<i2")
with wave.open(sys.argv[1], "wb") as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
print(f"{N / SR:.1f} s, peak {20 * np.log10(0.8):.1f} dBFS")
