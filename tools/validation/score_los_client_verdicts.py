"""Score LOS data against the 1.4.8 client's own line-of-sight verdicts.

While a target is selected the client sends F_PLAYER_INFO (0x18) about once a second. Its fifth
payload byte is the client's verdict from its own geometry: 96 = in sight, 32 = out of sight
(CombatHandlers.F_PLAYER_INFO). The captures record these reports beside the player's own
F_PLAYER_STATE2 (0x62) position and the target's F_OBJECT_STATE (0x09) position, both zone-local.
Each report becomes the server's LOSHit query (Unit.cs: both ends +72, terrain and normal test on)
run through WarZone64.dll against --los-root, and the answer is compared with the client's.

Positions go stale as the player and target move between frames, so only reports whose two
positions arrived within --max-age frames of the report are scored. Optional --compare-root scores
a second set on the same reports, for a head-to-head count.
"""
import argparse
import ctypes as C
import glob
import gzip
import importlib.util
import json
import os
import re
import subprocess
import sys
from collections import Counter
from multiprocessing import Pool
from pathlib import Path

HEX = re.compile(r'^\|([0-9A-Fa-f ]+)\|')
VISIBLE, HIDDEN = 96, 32


def frames(path):
    cur = None
    data = []
    with gzip.open(path, 'rt', errors='replace') as handle:
        for line in handle:
            if line.startswith('[') and 'packet : (0x' in line:
                if cur:
                    yield cur[0], cur[1], data
                i = line.index('(0x')
                cur = (line[1:7], int(line[i + 3:i + 5], 16))
                data = []
            elif cur and line.startswith('|') and '0123456789ABCDEF' not in line:
                match = HEX.match(line)
                if match:
                    data += [int(t, 16) for t in match.group(1).split() if len(t) == 2]
    if cur:
        yield cur[0], cur[1], data


def player_state(payload):
    """MovementHandlers.F_PLAYER_STATE2's decode of the 10-17 byte position form."""
    if not 9 < len(payload) < 18:
        return None
    d = bytes(payload) + bytes(18 - len(payload))
    s = int.from_bytes(d[2:10], 'big')
    s2 = int.from_bytes(d[10:18], 'big')
    x = ((s2 >> 56 & 1) << 15) | ((s & 0xFF) << 7) | (s >> 9 & 0x7F)
    y = ((s2 >> 40 & 1) << 15) | ((s2 >> 48 & 0xFF) << 7) | (s2 >> 57 & 0x7F)
    z = ((s2 >> 16 & 3) << 14) | ((s2 >> 24 & 0xFF) << 6) | (s2 >> 34 & 0x3F)
    zone = ((s2 >> 32 & 1) << 7) | (s2 >> 41 & 0x7F)
    return zone, x, y, z


def collect(path):
    """(zone, player xyz, target xyz, verdict, frames since player, frames since target)."""
    me = None
    targets = {}
    out = []
    seq = 0
    for direction, opcode, f in frames(path):
        seq += 1
        if direction == 'Client' and opcode == 0x62 and len(f) >= 12:
            state = player_state(f[10:10 + (f[0] << 8 | f[1])])
            if state and state[0]:
                me = (state, seq)
        elif direction == 'Server' and opcode == 0x09 and len(f) >= 14:
            p = f[3:]
            targets[p[0] << 8 | p[1]] = (p[10], p[2] << 8 | p[3], p[4] << 8 | p[5], p[6] << 8 | p[7], seq)
        elif direction == 'Server' and opcode == 0x49 and len(f) >= 5:
            targets.pop(f[3] << 8 | f[4], None)
        elif direction == 'Client' and opcode == 0x18 and len(f) >= 15:
            p = f[10:]
            target = targets.get(p[2] << 8 | p[3])
            if me and target and p[4] in (VISIBLE, HIDDEN) and target[0] == me[0][0]:
                out.append((me[0], target[1:4], p[4], seq - me[1], seq - target[4]))
    return out


def load_verifier():
    spec = importlib.util.spec_from_file_location('verify_native_los', Path(__file__).with_name('verify_native_los.py'))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def score(dll, root, reports, out):
    """Child-process entry: WarZone64.dll keeps one LOS root per process."""
    v = load_verifier()
    runtime = v.Runtime(Path(dll))
    runtime.initialize(Path(root))
    answers = {}
    for zone in sorted({r[0] for r in reports}):
        path = Path(root) / f'{zone}.bin'
        if not path.exists() or path.stat().st_size <= 32:
            continue
        occ = v.Occ(path)
        ox, oy = occ.ox, occ.oy
        del occ
        runtime.dll.LoadZone(zone)
        for r in reports:
            if r[0] != zone:
                continue
            _, px, py, pz, tx, ty, tz, _ = r
            hit = v.Hit()
            runtime.dll.SegmentIntersect(zone, zone, ox + px, oy + py, pz + 72.0, ox + tx, oy + ty, tz + 72.0,
                                         True, True, 190, C.byref(hit))
            answers[','.join(map(str, r))] = hit.result == 0
        runtime.dll.UnLoadZone(zone)
    Path(out).write_text(json.dumps(answers))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--captures', type=Path, required=True)
    parser.add_argument('--dll', type=Path, required=True)
    parser.add_argument('--los-root', type=Path, required=True)
    parser.add_argument('--compare-root', type=Path)
    parser.add_argument('--max-age', type=int, default=50)
    parser.add_argument('--min-agreement', type=float, default=0.0)
    parser.add_argument('--work', type=Path, required=True)
    parser.add_argument('--score-child', nargs=3, help=argparse.SUPPRESS)
    args = parser.parse_args()
    if args.score_child:
        root, reports, out = args.score_child
        score(args.dll, root, [tuple(r) for r in json.loads(Path(reports).read_text())], out)
        return 0

    files = sorted(glob.glob(str(args.captures / '*.gz')))
    if not files:
        raise SystemExit(f'No captures under {args.captures}')
    unique = set()
    with Pool(min(12, os.cpu_count() or 1)) as pool:
        for rows in pool.imap_unordered(collect, files):
            for (zone, px, py, pz), (tx, ty, tz), verdict, age_me, age_target in rows:
                if age_me <= args.max_age and age_target <= args.max_age:
                    unique.add((zone, px, py, pz, tx, ty, tz, verdict))
    reports = sorted(unique)
    args.work.mkdir(parents=True, exist_ok=True)
    report_file = args.work / 'reports.json'
    report_file.write_text(json.dumps(reports))

    roots = [('installed', args.los_root)] + ([('compare', args.compare_root)] if args.compare_root else [])
    answers = {}
    for label, root in roots:
        out = args.work / f'{label}.json'
        subprocess.run([sys.executable, '-I', __file__, '--captures', str(args.captures), '--dll', str(args.dll),
                        '--los-root', str(root), '--work', str(args.work),
                        '--score-child', str(root), str(report_file), str(out)],
                       check=True, stdout=subprocess.DEVNULL)
        answers[label] = json.loads(out.read_text())

    keys = [k for k in answers['installed'] if all(k in a for a in answers.values())]
    summary = {'reports': len(keys), 'client_hidden': sum(k.endswith(f',{HIDDEN}') for k in keys)}
    for label, a in answers.items():
        summary[label] = sum(a[k] == k.endswith(f',{VISIBLE}') for k in keys)
    if args.compare_root:
        split = [k for k in keys if answers['installed'][k] != answers['compare'][k]]
        sides = Counter('installed' if answers['installed'][k] == k.endswith(f',{VISIBLE}') else 'compare' for k in split)
        summary['sets_disagree'] = len(split)
        summary['client_sides_with_installed'] = sides['installed']
        summary['client_sides_with_compare'] = sides['compare']
    print(json.dumps(summary))
    if not keys:
        raise SystemExit('No scorable client LOS reports.')
    agreement = summary['installed'] / len(keys)
    if agreement < args.min_agreement:
        raise SystemExit(f'Installed LOS agrees with the client on {agreement:.2%}, below {args.min_agreement:.2%}.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
