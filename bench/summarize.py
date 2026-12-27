"""Read only compare.py measurements and print fixed-label Markdown. Python 3.8+."""
import json
import math
import re
import sys
from pathlib import Path
from statistics import median

BUILDS = ('baseline', 'candidate')
PAIRS = 6
LAYOUTS = {
    'first_wpf_layout': 1, 'home_layout': 24, 'settings_home_roundtrip': 24,
    'changed_sample_layout': 96, 'unchanged_sample_layout': 96,
    'changed_sample_raster': 24, 'meters_home_cycle': 24, 'full_metrics': 28,
    'totals_only': 28, 'system_accent_100': 100, 'audio_read': 35,
}


def require(ok):
    if not ok:
        raise ValueError()


def number(value):
    require(type(value) in (int, float) and math.isfinite(value) and value >= 0)
    return value


def summarize(runs, idle):
    order = [(i + 1, build) for i in range(PAIRS)
             for build in (BUILDS if i % 2 == 0 else BUILDS[::-1])]
    require([(r['pair'], r['build']) for r in runs] == order)
    require([r['build'] for r in idle] == list(BUILDS + BUILDS[::-1]))
    require(all(r['startup']['hwnd_released'] == 1 for r in runs))
    # A dispatcher timer may fire slightly early at system timer resolution.
    require(all(r['hwnd_released'] == 1 and number(r['elapsed_ms']) >= 11950 for r in idle))
    groups = [[r for r in runs if r['build'] == b] for b in BUILDS]
    lines = ['## Paired observations', '',
             'Each cell gives baseline / candidate. Times are in ms. Percentiles are medians of six run percentiles per build. Wins count pairs with a lower candidate p50. Single observations per run omit p95.',
             '', '| Work | p50 | Change | Wins | p95 | Allocated B/op | Timing |',
             '|---|---:|---:|---:|---:|---:|---|']

    def row(label, key, field, tail=None, alloc=None, scale=1):
        def values(f):
            return [[number(r[key][f]) for r in g] for g in groups]

        def cell(f, factor, fmt):
            return ' / '.join(format(median(v) / factor, fmt) for v in values(f)) if f else '-'

        a, b = values(field)
        require(min(a + b) > 0)
        delta = 100 * (median(b) / median(a) - 1)
        wins = sum(y < x for x, y in zip(a, b))
        losses = sum(y > x for x, y in zip(a, b))
        direction = 'mixed or small'
        if wins >= 5 and delta <= -5:
            direction = 'faster'
        elif losses >= 5 and delta >= 5:
            direction = 'slower'
        lines.append('| {} | {} | {:+.1f}% | {}/6 | {} | {} | {} |'.format(
            label, cell(field, scale, '.4g'), delta, wins, cell(tail, scale, '.4g'),
            cell(alloc, 1, ',.0f'), direction))

    row('Process to hidden ready', 'startup', 'process_to_ready_ms')
    row('Managed startup', 'startup', 'managed_ms')
    for key, count in LAYOUTS.items():
        label = key.replace('_', ' ')
        if key == 'audio_read' and any(key not in r for r in runs):
            lines.append('| Audio | - | - | - | - | - | incomplete |')
            continue
        require(all(r[key]['count'] == count for r in runs))
        row(label, key, 'p50_ms', 'p95_ms' if count > 1 else None, 'alloc_bytes_per_op')
    for mode in ('sparse', 'idle', 'dense'):
        key = 'gpu_' + mode
        samples = [r[key] for r in runs]
        require(all(s['mode'] == mode and s['keys'] == 4096 and s['iterations'] == 64
                    and s['checks'] == 9 for s in samples))
        digests = {s['digest'] for s in samples}
        require(len(digests) == 1 and re.fullmatch('[0-9A-Fa-f]{64}', digests.pop()))
        row('GPU ' + mode, key, 'p50_us', 'p95_us', 'bytes_per_replay', 1000)

    lines.extend(['', 'The timing labels require at least five matching pairs and a change of at least 5% in median p50. This descriptive rule does not establish significance. Zero recorded allocations or CPU time can reflect counter resolution. All three GPU replay digests matched across builds.',
                  '', '## Hidden idle trials', '',
                  '| Build | Elapsed ms | CPU ms | Handles start / end | Private bytes start / end | Working set bytes start / end |',
                  '|---|---:|---:|---:|---:|---:|'])
    for r in idle:
        def span(name):
            return ' / '.join(format(number(r[name + '_' + k]), ',.0f') for k in ('start', 'end'))
        lines.append('| {} | {:.1f} | {:.2f} | {} | {} | {} |'.format(
            r['build'], r['elapsed_ms'], number(r['cpu_ms']), span('handles'), span('private'), span('ws')))
    return '\n'.join(lines)


if __name__ == '__main__':
    folder = Path(sys.argv[1]) if len(sys.argv) == 2 else Path(__file__).resolve().parent / 'out'
    try:
        print(summarize(*(json.loads((folder / name).read_text(encoding='utf-8'))
                          for name in ('pairs.json', 'idle.json'))))
    except (OSError, TypeError, ValueError, KeyError, OverflowError):
        sys.exit('Incomplete or inconsistent measurements. Check trial counts, order, window cleanup and GPU digests.')
