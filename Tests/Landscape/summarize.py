"""Validate the paired #783 measurements. Trial zero is warmup only."""
import argparse
import json
import math
from pathlib import Path
from statistics import median

CASES = ('trench', 'plateau', 'pit', 'gate', 'removed', 'repair', 'burst')
MODES = ('before', 'local')
TIMES = ('select', 'field', 'mesh', 'upload', 'collider', 'paths', 'main', 'block', 'latency')
COUNTS = ('raw', 'columns', 'tiles', 'published', 'discarded', 'triangles',
          'gridBytes', 'meshBytes', 'snapshotBytes', 'peakRSS')


def summarize(path, host):
    lines = path.read_text(errors='replace').splitlines()
    stamps = [line for line in lines if line.startswith('783 host=')]
    if (len(stamps) != 1 or not stamps[0].startswith(f'783 host={host} ')
            or 'Landscape 783 passed' not in lines):
        raise SystemExit(f'{path}: wrong host or incomplete run')
    print(stamps[0])
    rows = {}
    for line in lines:
        if not line.startswith('783 row '):
            continue
        row = json.loads(line[len('783 row '):])
        key = row['scenario'], row['mode'], row['trial']
        if key in rows or any(not math.isfinite(row[m]) or row[m] < 0 for m in TIMES + COUNTS):
            raise SystemExit(f'{path}: duplicate or invalid measurement {key}')
        rows[key] = row
    if set(rows) != {(s, m, i) for s in CASES for m in MODES for i in range(11)}:
        raise SystemExit(f'{path}: expected warmup and ten pairs per case')
    print('case mode n', *TIMES, *COUNTS, '(median/max, ms or counts/bytes)')
    for case in CASES:
        for mode in MODES:
            values = [rows[case, mode, i] for i in range(1, 11)]
            def pair(name):
                samples = [v[name] for v in values]
                return f'{median(samples):.3f}/{max(samples):.3f}' if name in TIMES else f'{median(samples):.0f}/{max(samples)}'
            print(case, mode, len(values), *map(pair, TIMES + COUNTS))
    for metric in ('tiles', 'triangles', 'block'):
        gains = [rows['pit', 'before', i][metric] - rows['pit', 'local', i][metric]
                 for i in range(1, 11)]
        print('pit', metric, 'improved pairs', sum(g > 0 for g in gains), '/ 10')
        if min(gains) <= 0:
            raise SystemExit(f'{path}: not all pit pairs improved for {metric}')
    return stamps[0].split(' unity=', 1)[1]


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('editor', type=Path)
    parser.add_argument('player', type=Path)
    args = parser.parse_args()
    if summarize(args.editor, 'OSXEditor') != summarize(args.player, 'OSXPlayer'):
        raise SystemExit('Unity, CPU or seed differ')
