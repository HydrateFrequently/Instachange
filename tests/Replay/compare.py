"""Compares the lines of two builds that tests/replay.sh has written. A pull that ran more than once counts with its middle run. --names: only the pulls that got worse. Ends with 1 when something got worse, with 2 when only the replay itself failed somewhere."""
import collections
import statistics
import sys

ORDER = {'ok': 0, 'RED': 1, 'NONE': 2, 'NOREST': 3}


def read(path):
    runs, skipped, failed = collections.defaultdict(list), {}, {}
    for line in open(path):
        if not line.startswith('PULL'):
            continue
        parts = line.rstrip('\n').split('\t')
        name = parts[0][5:]
        if parts[1].startswith(('FAULT', 'ERROR')):
            failed[name] = parts[1][:300]
            continue
        if 'SKIP' in line:
            skipped[name] = ' '.join(parts[1:])[:160]
            continue
        field = {p.split(' ')[0]: p.split(' ')[1:] for p in parts}
        runs[name].append(dict(what=f'{parts[1]}, {parts[2]}', state=parts[4], after=float(field['after'][0]), still=float(field['still'][0]),
                               side=max(map(float, field['side'])), miss=float(field['miss'][0]), far=float(field['far'][0]), began=field['began'][0]))
    middle = {}
    for name, all_ in runs.items():
        one = dict(all_[0])
        one['state'] = sorted((r['state'] for r in all_), key=ORDER.get)[len(all_) // 2]
        for k in ('after', 'still', 'side', 'miss'):
            one[k] = statistics.median(r[k] for r in all_)
        middle[name] = one
    return middle, skipped, failed


def jumps(a, b):
    return b['side'] > a['side'] + 50 and b['side'] > a['side'] * 1.5


def freed(a, b):
    """Began red in both, stayed red in the first and fits in the second. There the first moved nothing because it found nothing, so what the second moves is the way out and no fault by itself."""
    return a['began'] == b['began'] == 'RED' and a['state'] != 'ok' and b['state'] == 'ok'


def worse(a, b):
    why = []
    if ORDER[b['state']] > ORDER[a['state']]:
        why.append(f"{a['state']} became {b['state']}")
    if b['after'] > a['after'] + max(0.3, 0.1 * a['after']) and b['after'] > 0.5:
        why.append(f"after letting go {a['after']:.2f} to {b['after']:.2f} s")
    if b['still'] > a['still'] * 1.5 + 0.3:
        why.append(f"longest standstill {a['still']:.2f} to {b['still']:.2f} s")
    if jumps(a, b) and not freed(a, b):
        why.append(f"largest jump {a['side']:.0f} to {b['side']:.0f} m")
    # Of a red one, or one that is gone, it says nothing.
    if a['state'] == b['state'] == 'ok' and a['miss'] >= 0 and b['miss'] > a['miss'] + max(20, 0.2 * a['far']):
        why.append(f"ends {a['miss']:.0f} to {b['miss']:.0f} m from the mouse")
    return why


def main():
    (a, skip_a, fail_a), (b, skip_b, fail_b) = read(sys.argv[1]), read(sys.argv[2])
    both = sorted(set(a) & set(b))
    bad = {n: worse(a[n], b[n]) for n in both}
    bad = {n: w for n, w in bad.items() if w}
    lost = sorted(set(a) - set(b))
    ours = {n: w for f in (fail_a, fail_b) for n, w in f.items() if w.startswith('ERROR')}
    faults = [(side, n, w) for side, f in (('before', fail_a), ('after', fail_b)) for n, w in sorted(f.items()) if w.startswith('FAULT')]
    if '--names' in sys.argv:
        print('\n'.join(list(bad) + lost)) if bad or lost else None
        return 0
    good = {n: worse(b[n], a[n]) for n in both}
    good = {n: w for n, w in good.items() if w}
    print(f'{len(both)} pulls in both builds, {len(set(skip_a) & set(skip_b))} could not be repeated in either')
    if ours:
        print(f'ERRORS OF THE REPLAY ITSELF: {len(ours)}. These say nothing about either build')
        for n, w in sorted(ours.items()):
            print(f'  {n} {w}')
    if faults:
        print(f'FAULTS OF THE MOD: {len(faults)}')
        for side, n, w in faults:
            print(f'  {side} {n} {w}')
    for title, runs in (('before', a), ('after', b)):
        r = [runs[n] for n in both]
        count = collections.Counter(x['state'] for x in r)
        print(f"  {title:6} fits {count['ok']}, red {count['RED']}, nothing on the map {count['NONE']}, no rest {count['NOREST']}; wait: middle {statistics.median(x['after'] for x in r):.2f}, "
              f"longest {max(x['after'] for x in r):.2f} s, over 1 s {sum(x['after'] > 1 for x in r)}; jumps over 50 m {sum(x['side'] > 50 for x in r)}, {sum(x['side'] > 50 and x['began'] == 'RED' for x in r)} of them out of red")
    print(f'WORSE: {len(bad) + len(lost)}')
    for n, w in bad.items():
        print(f"  {n} {a[n]['what']}: {'; '.join(w)}")
    for n in lost:
        print(f"  {n} {a[n]['what']}: only before ({fail_b.get(n) or skip_b.get(n, 'no line')})")
    out = [n for n in both if jumps(a[n], b[n]) and freed(a[n], b[n])]
    print(f'OUT OF RED WITH A JUMP: {len(out)}. Red before and after in the first build, so nothing moved there')
    for n in out:
        print(f"  {n} {a[n]['what']}: largest jump {a[n]['side']:.0f} to {b[n]['side']:.0f} m")
    print(f'BETTER: {len(good)} (ran only once, so some of it is chance)')
    for n, w in good.items():
        print(f"  {n} {a[n]['what']}: the other way round {'; '.join(w)}")
    return 1 if bad or lost or set(fail_b) - set(fail_a) - set(ours) else 2 if ours else 0


sys.exit(main())
