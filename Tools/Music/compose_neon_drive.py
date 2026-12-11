"""
Neon Drive - original synthwave soundtrack for NEON BYTE, synthesized from code.

135 BPM, A minor, 64 bars (about 114 s), first beat at 0.0 s, and it loops seamlessly.
Every sound is generated here with numpy (no samples), so the track belongs to the project.

Usage:  python compose_neon_drive.py <out.wav>
Then:   ffmpeg -i out.wav -c:a libvorbis -q:a 6 NeonDrive.ogg
"""
import sys
import wave
import numpy as np
from scipy.signal import lfilter

SR = 44100
BPM = 135.0
BEAT = 60.0 / BPM
BAR = BEAT * 4
BARS = 64
LENGTH = int(round(BARS * BAR * SR))
rng = np.random.default_rng(1337)

L = np.zeros(LENGTH)
R = np.zeros(LENGTH)


def midi_hz(n):
    return 440.0 * 2 ** ((n - 69) / 12.0)


def env_adsr(n, a, d, s, r, sus_len):
    a, d, r = int(a * SR), int(d * SR), int(r * SR)
    sus = max(0, int(sus_len * SR) - a - d)
    e = np.concatenate([
        np.linspace(0, 1, max(a, 1), endpoint=False),
        np.linspace(1, s, max(d, 1), endpoint=False),
        np.full(sus, s),
        np.linspace(s, 0, max(r, 1)),
    ])
    if len(e) < n:
        e = np.pad(e, (0, n - len(e)))
    return e[:n]


def saw(f, t, detune=(0.0,)):
    out = np.zeros_like(t)
    for d in detune:
        ph = (t * f * (1 + d)) % 1.0
        out += 2 * ph - 1
    return out / len(detune)


def square(f, t, duty=0.5):
    return np.where((t * f) % 1.0 < duty, 1.0, -1.0)


def onepole_lp(x, cutoff):
    a = np.exp(-2 * np.pi * cutoff / SR)
    return lfilter([1 - a], [1, -a], x)


def add(buf_l, buf_r, start, sig, gain=1.0, pan=0.0):
    s = int(round(start * SR))
    if s >= LENGTH:
        return
    e = min(LENGTH, s + len(sig))
    seg = sig[: e - s] * gain
    gl = np.cos((pan + 1) * np.pi / 4)
    gr = np.sin((pan + 1) * np.pi / 4)
    buf_l[s:e] += seg * gl * 1.414
    buf_r[s:e] += seg * gr * 1.414


# ---------------------------------------------------------------- arrangement
# Sections (bars): intro 0-7, verse 8-23, chorus 24-39, break 40-47, final chorus 48-63
def section(bar):
    if bar < 8:
        return "intro"
    if bar < 24:
        return "verse"
    if bar < 40:
        return "chorus"
    if bar < 48:
        return "break"
    return "final"


# i - VI - III - VII  in A minor: Am F C G (root midi notes, octave 2 for bass)
PROG = [(45, [57, 60, 64]), (41, [53, 57, 60]), (48, [55, 60, 64]), (43, [55, 59, 62])]

# ---------------------------------------------------------------- drums
def kick():
    n = int(0.35 * SR)
    t = np.arange(n) / SR
    f = 48 + 110 * np.exp(-t * 28)
    ph = 2 * np.pi * np.cumsum(f) / SR
    body = np.sin(ph) * np.exp(-t * 7.5)
    click = rng.standard_normal(n) * np.exp(-t * 400) * 0.25
    return np.tanh((body + click) * 1.6)


def snare():
    n = int(0.28 * SR)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    noise = noise - onepole_lp(noise, 1800) * 0.7
    tone = np.sin(2 * np.pi * 190 * t) * np.exp(-t * 25)
    return (noise * np.exp(-t * 14) * 0.7 + tone * 0.5)


def hat(open_=False):
    n = int((0.22 if open_ else 0.05) * SR)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    noise = noise - onepole_lp(noise, 7000)
    return noise * np.exp(-t * (14 if open_ else 90))


KICK, SNARE, HAT_C, HAT_O = kick(), snare(), hat(), hat(True)

# sidechain envelope (duck everything melodic on each kick)
duck = np.ones(LENGTH)

for bar in range(BARS):
    sec = section(bar)
    t0 = bar * BAR
    for b in range(4):
        tb = t0 + b * BEAT
        drums_on = sec in ("verse", "chorus", "final") or (sec == "intro" and bar >= 4)
        if drums_on or (sec == "break" and bar >= 46):
            add(L, R, tb, KICK, 0.95)
            s = int(tb * SR)
            dn = int(0.22 * SR)
            e = min(LENGTH, s + dn)
            duck[s:e] = np.minimum(duck[s:e], 0.35 + 0.65 * np.linspace(0, 1, e - s) ** 0.6)
        if sec in ("verse", "chorus", "final") and b in (1, 3):
            add(L, R, tb, SNARE, 0.55, 0.05)
        if sec != "break" or bar >= 44:
            add(L, R, tb, HAT_C, 0.12, 0.3)
            add(L, R, tb + BEAT / 2, HAT_O if sec in ("chorus", "final") else HAT_C, 0.16, -0.3)
    # snare roll into the drops
    if bar in (23, 47):
        for k in range(8):
            add(L, R, t0 + 2 * BEAT + k * BEAT / 4, SNARE, 0.18 + 0.05 * k, 0.0)

# ---------------------------------------------------------------- melodic layers (rendered into a separate bus, then ducked)
ML = np.zeros(LENGTH)
MR = np.zeros(LENGTH)

# bass: driving 8th notes with octave jumps
for bar in range(BARS):
    sec = section(bar)
    if sec == "intro" and bar < 4:
        continue
    root, _ = PROG[bar % 4]
    for k in range(8):
        n = root + (12 if k % 4 == 3 else 0)
        dur = BEAT / 2 * 0.9
        ns = int(dur * SR)
        t = np.arange(ns) / SR
        f = midi_hz(n)
        sig = saw(f, t, (0.0, 0.006)) * 0.6 + np.sin(2 * np.pi * f / 2 * t) * 0.6
        sig = onepole_lp(sig, 900 if sec != "break" else 400) * env_adsr(ns, 0.003, 0.08, 0.6, 0.03, dur)
        add(ML, MR, bar * BAR + k * BEAT / 2, sig, 0.55)

# pad: wide detuned saw chords, a bar long
for bar in range(BARS):
    _, chord = PROG[bar % 4]
    dur = BAR
    ns = int(dur * SR) + int(0.3 * SR)
    t = np.arange(ns) / SR
    sig = np.zeros(ns)
    for n in chord:
        sig += saw(midi_hz(n), t, (-0.004, 0.0, 0.005))
    sig = onepole_lp(sig, 1600) * env_adsr(ns, 0.25, 0.3, 0.8, 0.3, dur)
    g = 0.11 if section(bar) != "break" else 0.16
    add(ML, MR, bar * BAR, sig, g, -0.45)
    add(ML, MR, bar * BAR + 0.012, sig, g, 0.45)

# arp: 16th notes cycling chord tones up an octave
ARP_PATTERN = [0, 1, 2, 1, 0, 2, 1, 2, 0, 1, 2, 3, 2, 1, 0, 1]
for bar in range(BARS):
    sec = section(bar)
    _, chord = PROG[bar % 4]
    tones = [chord[0] + 12, chord[1] + 12, chord[2] + 12, chord[0] + 24]
    for k in range(16):
        n = tones[ARP_PATTERN[k]]
        dur = BEAT / 4
        ns = int(dur * SR)
        t = np.arange(ns) / SR
        sig = square(midi_hz(n), t, 0.25) * env_adsr(ns, 0.002, 0.05, 0.3, 0.02, dur * 0.8)
        sig = onepole_lp(sig, 3500)
        pan = 0.35 if k % 2 == 0 else -0.35
        add(ML, MR, bar * BAR + k * dur, sig, 0.07 if sec == "intro" else 0.08, pan)

# lead melody: an 8-bar hook played in the choruses (midi note, start beat, length in beats)
HOOK = [
    (69, 0, 1.5), (72, 1.5, 0.5), (76, 2, 1), (74, 3, 1),
    (72, 4, 1.5), (69, 5.5, 0.5), (65, 6, 2),
    (67, 8, 1.5), (72, 9.5, 0.5), (76, 10, 1), (79, 11, 1),
    (76, 12, 3), (74, 15, 1),
    (69, 16, 1.5), (72, 17.5, 0.5), (76, 18, 1), (81, 19, 1),
    (79, 20, 1.5), (77, 21.5, 0.5), (76, 22, 2),
    (74, 24, 1), (72, 25, 1), (71, 26, 1), (67, 27, 1),
    (69, 28, 4),
]
for bar in range(BARS):
    sec = section(bar)
    if sec not in ("chorus", "final") or (bar - 24) % 8 != 0 and (bar - 48) % 8 != 0:
        continue
    for n, sb, lb in HOOK:
        dur = lb * BEAT
        ns = int((dur + 0.25) * SR)
        t = np.arange(ns) / SR
        vib = 1 + 0.004 * np.sin(2 * np.pi * 5.5 * t) * np.clip(t * 3, 0, 1)
        f = midi_hz(n)
        ph = np.cumsum(f * vib) / SR
        sig = (2 * (ph % 1.0) - 1) * 0.5 + (2 * ((ph * 1.007) % 1.0) - 1) * 0.5
        sig = onepole_lp(sig, 2600) * env_adsr(ns, 0.01, 0.15, 0.75, 0.22, dur)
        start = bar * BAR + sb * BEAT
        add(ML, MR, start, sig, 0.16 if sec == "final" else 0.14, 0.0)
        # simple stereo echo (dotted 8th)
        add(ML, MR, start + BEAT * 0.75, sig, 0.06, -0.6)
        add(ML, MR, start + BEAT * 1.5, sig, 0.035, 0.6)

# break riser: filtered noise sweep in the last 2 bars of the break
rs, re = int(46 * BAR * SR), int(48 * BAR * SR)
noise = rng.standard_normal(re - rs)
ramp = np.linspace(0, 1, re - rs)
riser = (noise - onepole_lp(noise, 2000)) * ramp ** 2 * 0.12
L[rs:re] += riser
R[rs:re] += riser

L += ML * duck
R += MR * duck

# ---------------------------------------------------------------- master: tame lows, soft clip, normalise
mix = np.stack([L, R], axis=1)
mix = np.tanh(mix * 1.1)
mix /= np.max(np.abs(mix)) + 1e-9
mix *= 0.89
pcm = (mix * 32767).astype(np.int16)

out = sys.argv[1] if len(sys.argv) > 1 else "NeonDrive.wav"
with wave.open(out, "wb") as w:
    w.setnchannels(2)
    w.setsampwidth(2)
    w.setframerate(SR)
    w.writeframes(pcm.tobytes())
print(f"wrote {out}: {LENGTH / SR:.2f}s, {BPM} BPM, {BARS} bars")
