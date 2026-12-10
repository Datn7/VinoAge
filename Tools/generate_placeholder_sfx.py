"""Synthesizes placeholder sound effects for VinoAge.

Run:  python Tools/generate_placeholder_sfx.py
Output: Assets/VinoAge/Resources/SFX/*.wav (replace any file, keeping its name).
"""
import math
import os
import random
import struct
import wave

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "VinoAge", "Resources", "SFX")
SR = 22050
random.seed(3)


def write(name, samples):
    os.makedirs(OUT, exist_ok=True)
    peak = max(1e-6, max(abs(s) for s in samples))
    gain = 0.85 / peak
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, s * gain)) * 32767)) for s in samples))
    print("wrote", name + ".wav", f"{len(samples) / SR:.2f}s")


def n(sec):
    return int(sec * SR)


def lowpass(x, k):
    y, out = 0.0, []
    for s in x:
        y += k * (s - y)
        out.append(y)
    return out


def noise(sec):
    return [random.uniform(-1, 1) for _ in range(n(sec))]


def env(i, total, attack=0.005, power=2.0):
    t = i / SR
    a = min(1.0, t / attack) if attack > 0 else 1.0
    return a * (1 - i / total) ** power


def sweep(f0, f1, sec, shape=math.sin):
    out, ph, N = [], 0.0, n(sec)
    for i in range(N):
        f = f0 + (f1 - f0) * i / N
        ph += 2 * math.pi * f / SR
        out.append(shape(ph))
    return out


def mix(*tracks):
    L = max(len(t) for t in tracks)
    return [sum(t[i] if i < len(t) else 0 for t in tracks) for i in range(L)]


def hit():
    N = n(0.16)
    thump = [math.sin(2 * math.pi * (140 - 80 * i / N) * i / SR) * env(i, N, 0.002, 3) for i in range(N)]
    crack = [s * env(i, N, 0.001, 6) * 0.7 for i, s in enumerate(lowpass(noise(0.16), 0.35))]
    return mix(thump, crack)


def crit():
    N = n(0.35)
    ping = [math.sin(2 * math.pi * 1320 * i / SR) * env(i, N, 0.002, 4) * 0.5 for i in range(N)]
    return mix(hit(), ping, [s * 0.6 for s in hit()])


def death():
    N = n(0.6)
    crumble = lowpass(noise(0.6), 0.12)
    return [crumble[i] * env(i, N, 0.01, 1.5) * (0.6 + 0.4 * math.sin(i / 300.0)) for i in range(N)]


def levelup():
    notes = [523.25, 659.25, 783.99, 1046.5]
    out = [0.0] * n(1.4)
    for k, f in enumerate(notes):
        start = n(0.11 * k)
        L = n(1.4) - start
        for i in range(L):
            e = env(i, L, 0.004, 2.5)
            out[start + i] += e * (math.sin(2 * math.pi * f * i / SR) + 0.3 * math.sin(4 * math.pi * f * i / SR)) * 0.5
    return out


def cast():
    N = n(0.4)
    wh = lowpass(noise(0.4), 0.25)
    tone = sweep(300, 900, 0.4)
    return [(wh[i] * 0.6 + tone[i] * 0.35) * math.sin(math.pi * i / N) for i in range(N)]


def boom():
    N = n(0.9)
    low = sweep(90, 35, 0.9)
    rumble = lowpass(noise(0.9), 0.05)
    return [(low[i] + rumble[i] * 2.5) * env(i, N, 0.003, 2) for i in range(N)]


def arrow():
    N = n(0.3)
    tw = [math.sin(2 * math.pi * 196 * i / SR) * math.exp(-i / (SR * 0.05)) for i in range(N)]
    wh = [s * math.sin(math.pi * i / N) * 0.4 for i, s in enumerate(lowpass(noise(0.3), 0.5))]
    return mix(tw, wh)


def slash():
    N = n(0.28)
    hp = noise(0.28)
    lp = lowpass(hp, 0.2)
    return [(hp[i] - lp[i]) * math.sin(math.pi * i / N) ** 2 for i in range(N)]


def charge():
    N = n(0.3)
    s = sweep(400, 1200, 0.3)
    return [s[i] * math.sin(math.pi * i / N) * 0.6 for i in range(N)]


if __name__ == "__main__":
    for fn in (hit, crit, death, levelup, cast, boom, arrow, slash, charge):
        write(fn.__name__, fn())
