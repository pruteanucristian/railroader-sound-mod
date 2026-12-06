"""
Procedural PLACEHOLDER samples for Dynamic Track & Brake Acoustics.

Synthesised (no recordings), deterministic (fixed seed), Mono / 44.1 kHz / 16-bit WAV, written to
mod/Sounds/<category>/ph_*.wav. They exist so the mod can be tested end to end before real recordings are made;
replace them by dropping real samples in the same folders and deleting the ph_* files.

Every category now holds real recordings or a silent file, so main() currently writes nothing; the synthesisers are
kept for reference and for future placeholders.

    python build/generate_placeholders.py          (needs numpy)
"""
import os
import wave

import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "mod", "Sounds")
rng = np.random.default_rng(20261204)


# ---------------------------------------------------------------- helpers

def t_axis(seconds):
    return np.arange(int(seconds * SR)) / SR


def biquad_bandpass(x, f0, q):
    """RBJ band-pass (constant 0 dB peak)."""
    w0 = 2 * np.pi * f0 / SR
    alpha = np.sin(w0) / (2 * q)
    b0, b1, b2 = alpha, 0.0, -alpha
    a0, a1, a2 = 1 + alpha, -2 * np.cos(w0), 1 - alpha
    b0, b1, b2, a1, a2 = b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0
    y = np.zeros_like(x)
    x1 = x2 = y1 = y2 = 0.0
    for i in range(len(x)):
        xi = x[i]
        yi = b0 * xi + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1, y2, y1 = x1, xi, y1, yi
        y[i] = yi
    return y


def one_pole_lowpass(x, fc):
    a = np.exp(-2 * np.pi * fc / SR)
    y = np.zeros_like(x)
    acc = 0.0
    for i in range(len(x)):
        acc = (1 - a) * x[i] + a * acc
        y[i] = acc
    return y


def modal_hit(seconds, modes, noise_amount, noise_decay, attack=0.0008):
    """Impact = sum of exponentially decaying partials (freq, amp, decay_s) + a short filtered noise transient."""
    t = t_axis(seconds)
    y = np.zeros_like(t)
    for f, a, d in modes:
        phase = rng.uniform(0, 2 * np.pi)
        y += a * np.sin(2 * np.pi * f * t + phase) * np.exp(-t / d)
    noise = rng.standard_normal(len(t)) * np.exp(-t / noise_decay)
    y += noise_amount * noise
    env_attack = np.clip(t / attack, 0, 1)
    return y * env_attack


def fade_out(y, seconds=0.01):
    n = min(len(y), int(seconds * SR))
    y[-n:] *= np.linspace(1, 0, n)
    return y


def normalize(y, peak_db):
    peak = np.max(np.abs(y))
    return y if peak == 0 else y * (10 ** (peak_db / 20) / peak)


def make_seamless(x, loop_seconds, fade_seconds):
    """x must be loop+fade long. The tail past the loop point is crossfaded (equal power) into the head."""
    n, f = int(loop_seconds * SR), int(fade_seconds * SR)
    y = x[:n].copy()
    k = np.linspace(0, np.pi / 2, f)
    y[:f] = x[:f] * np.sin(k) + x[n:n + f] * np.cos(k)
    return y


def write(category, name, y, peak_db):
    folder = os.path.join(ROOT, *category.split("/"))
    os.makedirs(folder, exist_ok=True)
    data = np.clip(normalize(y, peak_db), -1, 1)
    pcm = (data * 32767).astype("<i2").tobytes()
    path = os.path.join(folder, name)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm)
    print(f"  {category}/{name}  {len(y) / SR:.2f}s")


def jitter(v, amount):
    return v * (1 + rng.uniform(-amount, amount))


# ---------------------------------------------------------------- categories

def joint(heavy):
    """Rail joint: a 'clack' - wheel dropping onto the next rail end. Low bank heavier/longer, high bank drier."""
    if heavy:
        modes = [(jitter(95, .15), 1.0, .060), (jitter(180, .15), .6, .045), (jitter(520, .1), .35, .030),
                 (jitter(1150, .1), .20, .018), (jitter(2300, .1), .08, .010)]
        y = modal_hit(0.30, modes, .25, .006)
    else:
        modes = [(jitter(160, .15), .6, .030), (jitter(740, .1), .55, .020), (jitter(1650, .1), .4, .012),
                 (jitter(3100, .1), .25, .007)]
        y = modal_hit(0.20, modes, .45, .003)
    return fade_out(y)


def switch(heavy):
    """Frog/heel: harder hit plus a longer inharmonic steel ring, sometimes with a second bounce."""
    base = 1.0 if heavy else 1.4
    modes = [(jitter(110 * base, .1), .9, .070), (jitter(640 * base, .08), .5, .090),
             (jitter(1730 * base, .05), .35, .140), (jitter(2890 * base, .05), .2, .110),
             (jitter(4170 * base, .05), .1, .060)]
    secs = 0.42 if heavy else 0.32
    y = modal_hit(secs, modes, .35, .004)
    if rng.uniform() < 0.7:  # second wheel-flange bounce
        d = int(jitter(0.045, .3) * SR)
        y[d:] += 0.45 * modal_hit(secs, modes, .3, .003)[:len(y) - d]
    return fade_out(y)


def rattle(loaded):
    """Brake rigging / draft gear rattle: a burst of small metallic knocks after the joint."""
    secs = 0.6
    y = np.zeros(int(secs * SR))
    knocks = rng.integers(5, 9) if loaded else rng.integers(9, 16)
    for _ in range(knocks):
        start = int(rng.uniform(0, 0.45) * SR)
        if loaded:
            modes = [(jitter(260, .3), .7, .020), (jitter(900, .3), .4, .012), (jitter(2100, .3), .15, .006)]
        else:
            modes = [(jitter(520, .3), .6, .015), (jitter(1600, .3), .5, .010), (jitter(3600, .3), .3, .006)]
        k = modal_hit(0.08, modes, .3, .002) * rng.uniform(.3, 1.0) * np.exp(-start / SR / 0.25)
        end = min(len(y), start + len(k))
        y[start:end] += k[:end - start]
    return fade_out(y, 0.05)


def rub_loop():
    """Rough shoe-on-tread rubbing: band-passed noise with slow grain, made seamless."""
    loop, fade = 1.8, 0.25
    n = int(loop * SR) + int(fade * SR)
    noise = rng.standard_normal(n)
    y = 0.6 * biquad_bandpass(noise, 420, 0.9) + 0.4 * biquad_bandpass(noise, 1250, 1.4)
    t = np.arange(n) / SR
    grain = 1 + 0.25 * one_pole_lowpass(rng.standard_normal(n), 12) * 8
    y *= grain * (1 + 0.1 * np.sin(2 * np.pi * (5 / loop) * t))
    return make_seamless(y, loop, fade)


def squeal_loop():
    """Stick-slip groan/squeal: tonal partials with vibrato (whole cycles per loop) plus a little hiss."""
    loop, fade = 2.0, 0.25
    n = int(loop * SR) + int(fade * SR)
    t = np.arange(n) / SR
    f0 = 820.0
    vib = 0.012 * np.sin(2 * np.pi * (7 / loop) * t)          # 3.5 Hz vibrato, 7 cycles per loop
    wobble = 0.004 * one_pole_lowpass(rng.standard_normal(n), 3) * 30
    phase = 2 * np.pi * np.cumsum(f0 * (1 + vib + wobble)) / SR
    y = (np.sin(phase) + .45 * np.sin(2 * phase + 0.3) + .25 * np.sin(3 * phase + 1.1) + .12 * np.sin(5 * phase))
    y *= 1 + 0.2 * np.sin(2 * np.pi * (3 / loop) * t)
    y += 0.08 * biquad_bandpass(rng.standard_normal(n), 2400, 1.0)
    return make_seamless(y, loop, fade)


def settle_clunk():
    """Suspension and shoes settling at standstill: a short low thud."""
    modes = [(jitter(55, .15), 1.0, .045), (jitter(130, .15), .5, .030), (jitter(420, .15), .25, .015)]
    return fade_out(modal_hit(0.16, modes, .15, .004, attack=0.002))


# ---------------------------------------------------------------- main

def main():
    print("Writing placeholder samples to", ROOT)
    for i in range(4):
        # Joint_Low / Joint_High hold real recordings (from review/Joint). The synthetic joints are still generated,
        # and thrown away, so the random stream and therefore every other placeholder stay identical.
        joint(True)
        joint(False)
    for i in range(3):
        # Switch_Low / Switch_High hold the bxl_* recordings; the synthetic switches are generated and thrown away.
        switch(True)
        switch(False)
        # Rattle/Empty and Rattle/Loaded hold silent files until real recordings are found; the synthetic rattles are
        # generated and thrown away.
        rattle(False)
        rattle(True)
    for i in range(2):
        # The brake loops (Brakes/Loop_*) come from real recordings, and Brakes/Settle_Clunk holds a silent file until
        # a real clunk is found. The synthetic ones are still generated, and thrown away, so the random stream and
        # therefore every other placeholder stay identical.
        rub_loop()
        squeal_loop()
        settle_clunk()


if __name__ == "__main__":
    main()
