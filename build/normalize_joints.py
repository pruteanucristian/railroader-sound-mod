"""Brings every joint sample (Joint_Low, Joint_Mid, Joint_High) to one impact loudness, so the hand-over between speed
bands does not jump in level.

Loudness = RMS of the loudest 50 ms window (the impact itself). Solo cuts are set to TARGET_DB each; the letters of a
sequence (<stem>_a, _b, ...) share one gain, from their average loudness, so the natural wheel-to-wheel differences
inside a sequence stay. A gain never pushes a peak above PEAK_CEILING_DB.

Usage:  python build/normalize_joints.py [--dry-run] [--target -16]
Writes the files in place (same sample rate and format); back them up first.
"""
import argparse
import glob
import os
import re
from collections import defaultdict

import numpy as np
import soundfile as sf

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'mod', 'Sounds')
FOLDERS = ['Joint_Low', 'Joint_Mid', 'Joint_High']
PEAK_CEILING_DB = -1.0
SEQ = re.compile(r'^(.*)_([a-z])$')


def db(x):
    return 20.0 * np.log10(max(x, 1e-12))


def loudness(x, sr):
    w = max(1, int(0.05 * sr))
    if len(x) < w:
        return db(np.sqrt(np.mean(x * x)))
    e = np.convolve(x * x, np.ones(w) / w, mode='valid')
    return db(np.sqrt(e.max()))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--target', type=float, default=-16.0, help='impact loudness in dBFS (loudest 50 ms RMS)')
    ap.add_argument('--dry-run', action='store_true')
    args = ap.parse_args()

    for folder in FOLDERS:
        files = sorted(glob.glob(os.path.join(ROOT, folder, '*.wav')))
        data = {}
        for f in files:
            x, sr = sf.read(f, always_2d=True)
            info = sf.info(f)
            mono = x.mean(axis=1)
            data[f] = (x, sr, info.subtype, loudness(mono, sr), db(np.max(np.abs(x))))

        # Sequences: stems with consecutive letters from 'a' (at least two), as SampleSet.FromNames reads them.
        stems = defaultdict(dict)
        for f in files:
            m = SEQ.match(os.path.splitext(os.path.basename(f))[0])
            if m:
                stems[m.group(1)][m.group(2)] = f
        groups = []
        grouped = set()
        for stem, letters in stems.items():
            seq = []
            c = 'a'
            while c in letters:
                seq.append(letters[c])
                c = chr(ord(c) + 1)
            if len(seq) >= 2:
                groups.append(seq)
                grouped.update(seq)
        groups += [[f] for f in files if f not in grouped]

        print(folder)
        for g in groups:
            level = float(np.mean([data[f][3] for f in g]))
            peak = max(data[f][4] for f in g)
            gain = args.target - level
            limited = gain > PEAK_CEILING_DB - peak
            if limited:
                gain = PEAK_CEILING_DB - peak
            names = ', '.join(os.path.basename(f) for f in g)
            print(f'  {gain:+6.1f} dB{" (peak-limited)" if limited else "":16s} {level:6.1f} -> {level + gain:6.1f} dBFS  {names}')
            if args.dry_run:
                continue
            k = 10.0 ** (gain / 20.0)
            for f in g:
                x, sr, subtype, _, _ = data[f]
                sf.write(f, np.clip(x * k, -1.0, 1.0), sr, subtype=subtype)


if __name__ == '__main__':
    main()
