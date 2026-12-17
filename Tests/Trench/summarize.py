"""Validate complete V4 pairs before reporting nearest-rank p95 and maxima."""
import argparse
import json
import math
from pathlib import Path
from statistics import median

MODES = ('before', 'local')
FIELDS = ('tiles', 'block', 'latency', 'main', 'gridBytes', 'meshBytes', 'snapshotBytes',
          'peakRSS', 'raw', 'triangles', 'select', 'field', 'mesh', 'upload', 'collider', 'paths')
REQUIRED = ('missing (0,0) rejected before simulation', 'height, overhang and stale plan rejected',
            'burst discarded=1 built=6 published=4 columns=36', 'reload retained=54 discarded=1',
            'cancel retained=54 discarded=1', 'T2 +32 passed', 'passed')


def summarize(path, host):
    lines = path.read_text(errors='replace').splitlines()
    stamps = [s for s in lines if s.startswith('812 host=')]
    prefix = f'812 host={host} '
    if len(stamps) != 1 or not stamps[0].startswith(prefix):
        raise ValueError(f'{path}: wrong host or mixed runs')
    for marker in REQUIRED:
        if lines.count('812 ' + marker) != 1:
            raise ValueError(f'{path}: missing or duplicate {marker}')
    rows = {}
    for line in lines:
        if not line.startswith('812 row '):
            continue
        row = json.loads(line[len('812 row '):])
        key = row['scenario'], row['mode'], row['trial']
        if key in rows or any(not math.isfinite(row[m]) or row[m] < 0 for m in FIELDS):
            raise ValueError(f'{path}: duplicate or invalid row {key}')
        if (row['discarded'] or row['tiles'] != row['published'] or row['columns'] != 9
                or row['scenario'] != f"T1-{row['revision']}" or not 0 < row['block'] <= row['latency']):
            raise ValueError(f'{path}: inconsistent publication {key}')
        rows[key] = row
    if set(rows) != {(f'T1-{s}', mode, i) for s in range(1, 5) for mode in MODES for i in range(11)}:
        raise ValueError(f'{path}: expected warmup and ten complete pairs per section')

    print(stamps[0])
    print('section mode n', *FIELDS, '(median/p95/max, ms, counts, bytes)')
    for step in range(1, 5):
        case = f'T1-{step}'
        modes = {}
        for mode in MODES:
            values = [rows[case, mode, i] for i in range(1, 11)]
            expected = (2, 4, 4, 2) if mode == 'local' else (12, 16, 16, 12)
            if any(row['tiles'] != expected[step - 1] for row in values):
                raise ValueError(f'{path}: unexpected footprint {case} {mode}')
            modes[mode] = [row['block'] for row in values]

            def stats(name):
                samples = sorted(v[name] for v in values)
                if name == 'meshBytes' and not samples[0]:
                    return 'n/a'
                p95 = samples[math.ceil(0.95 * len(samples)) - 1]
                return '/'.join(f'{v:.3f}' if isinstance(v, float) else str(v)
                                for v in (median(samples), p95, samples[-1]))

            print(case, mode, len(values), *map(stats, FIELDS))
        if median(modes['local']) >= median(modes['before']):
            raise ValueError(f'{path}: no reduction of median blocking time for {case}')
        print(case, 'block improved', sum(a > b for a, b in zip(*modes.values())), '/ 10')
    return stamps[0][len(prefix):]


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('editor', type=Path)
    parser.add_argument('player', type=Path)
    args = parser.parse_args()
    if summarize(args.editor, 'OSXEditor') != summarize(args.player, 'OSXPlayer'):
        raise SystemExit('Unity, V4, CPU or seed differ')
