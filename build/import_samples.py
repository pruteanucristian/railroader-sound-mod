"""
Imports a batch of raw sample cuts (samples/<batch>/) into mod/Sounds/<category>/.

Every file is resampled to 44.1 kHz mono 16-bit (polyphase, scipy), given a 1 ms fade-in and a 5 ms fade-out against
clicks, and level-matched: every file of one group (a sequence a..d, or a solo cut) gets the same gain, so the
sequence keeps its own dynamics and the group's loudest peak lands at the target.

Sequence naming read by the mod: <stem>_a.wav, <stem>_b.wav ... in one folder form a sequence played on consecutive
axles; any other name is a solo cut.

    python build/import_samples.py            (needs numpy, scipy, soundfile)
"""
import os
from math import gcd

import numpy as np
import soundfile as sf
from scipy.signal import resample_poly

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SR = 44100

# (source file in samples/v2, category folder, target name without .wav, group, target peak dBFS)
V2 = [
    ("low a.wav", "Joint_Low", "cioinica_low1_a", "low1", -3.0),
    ("lowb.wav", "Joint_Low", "cioinica_low1_b", "low1", -3.0),
    ("low-spd6a.wav", "Joint_Low", "cioinica_low6_a", "low6", -3.0),
    ("low-spd6b.wav", "Joint_Low", "cioinica_low6_b", "low6", -3.0),
    ("low spd2.wav", "Joint_Low", "cioinica_low_spd2", "low_spd2", -3.0),
    ("med spd1.wav", "Joint_Mid", "cioinica_med_spd1", "med_spd1", -3.0),
    ("med spd2a.wav", "Joint_Mid", "cioinica_med2_a", "med2", -3.0),
    ("med spd2b.wav", "Joint_Mid", "cioinica_med2_b", "med2", -3.0),
    ("med-spd2a.wav", "Joint_Mid", "cioinica_med2x_a", "med2x", -3.0),
    ("med-spd2b.wav", "Joint_Mid", "cioinica_med2x_b", "med2x", -3.0),
    ("med-spd2c.wav", "Joint_Mid", "cioinica_med2x_c", "med2x", -3.0),
    ("med-spd2d.wav", "Joint_Mid", "cioinica_med2x_d", "med2x", -3.0),
    ("med-spd3a.wav", "Joint_Mid", "cioinica_med3_a", "med3", -3.0),
    ("med-spd3b.wav", "Joint_Mid", "cioinica_med3_b", "med3", -3.0),
    ("med-spd3c.wav", "Joint_Mid", "cioinica_med3_c", "med3", -3.0),
    ("med-spd3d.wav", "Joint_Mid", "cioinica_med3_d", "med3", -3.0),
    ("sq1.wav", "Squeal", "cioinica_sq1", "sq1", -6.0),
    ("sq2.wav", "Squeal", "cioinica_sq2", "sq2", -6.0),
    ("sq3.wav", "Squeal", "cioinica_sq3", "sq3", -6.0),
]


def load(path):
    data, sr = sf.read(path, dtype="float64", always_2d=True)
    mono = data.mean(axis=1)
    if sr != SR:
        g = gcd(SR, sr)
        mono = resample_poly(mono, SR // g, sr // g)
    fi, fo = int(0.001 * SR), int(0.005 * SR)
    mono[:fi] *= np.linspace(0.0, 1.0, fi)
    mono[-fo:] *= np.linspace(1.0, 0.0, fo)
    return mono


def main(batch="v2", table=V2):
    src = os.path.join(ROOT, "samples", batch)
    loaded = {name: load(os.path.join(src, name)) for name, *_ in table}
    peaks = {}
    for name, _, _, group, _ in table:
        peaks[group] = max(peaks.get(group, 0.0), float(np.max(np.abs(loaded[name]))))
    for name, folder, target, group, peak_db in table:
        gain = 10 ** (peak_db / 20) / peaks[group]
        out = np.clip(loaded[name] * gain, -1.0, 1.0)
        dst_dir = os.path.join(ROOT, "mod", "Sounds", folder)
        os.makedirs(dst_dir, exist_ok=True)
        dst = os.path.join(dst_dir, target + ".wav")
        sf.write(dst, out, SR, subtype="PCM_16")
        print(f"{name:16s} -> {folder}/{target}.wav  gain {20 * np.log10(gain):+5.1f} dB  {len(out) / SR:.2f} s")


if __name__ == "__main__":
    main()
