#!/usr/bin/env python3
"""Original procedural notification chime. Reproducible, offline, stdlib-only."""
import math
import random
import struct
import wave
from pathlib import Path

rate = 44100
duration = .36
rng = random.Random(802)
# Inharmonic metal/glass partials, plus a restrained lower bell body.
modes = [(1567.98, .36, .088, .0), (2318.0, .28, .10, .0),
         (3168.0, .16, .055, .0), (4135.0, .085, .042, .0),
         (5382.0, .035, .028, .0), (1975.53, .125, .092, .035),
         (2959.96, .08, .055, .035)]
values = []
last_noise = 0.0
for i in range(round(rate * duration)):
    t = i / rate
    sample = 0.0
    for freq, amp, decay, delay in modes:
        u = t-delay
        if u >= 0:
            # Raised-cosine attack prevents an unnatural hard digital click.
            attack = .5-.5*math.cos(math.pi*min(u/.0018,1))
            sample += amp * attack * math.exp(-u/decay) * math.sin(2*math.pi*freq*u)
    noise = rng.uniform(-1,1)
    sample += .012*(noise-last_noise)*math.exp(-t/.006)*min(t/.0008,1)
    last_noise = noise
    fade = min(1.0, max(0.0,(duration-t)/.035))
    values.append(sample * fade)
peak = max(abs(v) for v in values)
pcm = [round(v/peak*.76*32767) for v in values]
output = Path(__file__).resolve().parents[1]/"Assets"/"HighlightTink.wav"
with wave.open(str(output),"wb") as w:
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(rate)
    w.writeframes(struct.pack("<"+"h"*len(pcm),*pcm))
print(f"{output.name}: {duration:.2f}s, {rate} Hz, peak {max(abs(s) for s in pcm)/32767:.2f}")
