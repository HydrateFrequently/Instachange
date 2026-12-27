"""Adds up the results of run.sh. Usage: python3 sum.py <folder>"""
import re, glob, os, sys
runs = {}
for f in sorted(glob.glob(os.path.join(sys.argv[1], '*.txt'))):
    m = re.match(r'(\w+?)_(\d+)_(\d+)_(.+)\.txt', os.path.basename(f)); runs[m.groups()] = open(f, errors='replace').read()
# Only what every way finished is compared.
ways = sorted({k[0] for k in runs}); cases = {k[1:] for k in runs}
whole = {c for c in cases if all((w,) + c in runs and 'drag/ ' in runs[(w,) + c] and 'xception' not in runs[(w,) + c] for w in ways)}
print('cases', len(cases), 'compared', len(whole), 'left out', sorted(cases - whole))
def line(name, w, want):
    n = sh = way = o20 = o50 = big = back = e = eo = e50 = ew = ebig = rp = rr = gave = un = long = 0; wait = []; got = []
    for c in sorted(whole):
        if not want(c): continue
        t = runs[(w,) + c]
        for l in t.split('\n'):
            m = re.match(r'^ +([\d.]+) s (.{10}) moves +(\d+) m \((\w*)', l)
            if m:
                d = int(m[3]); road = d > 20 and not (m[4] or 'x').startswith(('left', 'right')); long += road
                if ' end' in m[2]: e += 1; gave += 'gave' in m[2]; ew += d; eo += d > 20; e50 += d > 50; ebig = max(ebig, d); rr += 'red' in l
                else: sh += 1; way += d; o20 += d > 20; o50 += d > 50; big = max(big, d); back += 'BACK' in l; rp += 'red' in l
            if l.startswith('drag/'): n += 1; wait.append(float(re.search(r'longest wait ([\d.]+)', l)[1])); un += 'NOT SETTLED' in l
        for x in re.findall(r'^GOT (\d+) of (\d+)', t, re.M): got.append(min(1, int(x[0]) / max(1, int(x[1]))))
    if n: print(f'{name:28}{w:6} pulls {n:3} | pulling: shapes {sh:4} >20m {o20:3} >50m {o50:3} largest {big:3} way {way:5} back {back:2} red {rp:3} | release: >20m {eo:2} >50m {e50:2} of {e:3} largest {ebig:3} way {ew:5} red {rr} gave {gave} | wait max {max(wait):.1f} mean {sum(wait)/n:.2f} unsettled {un} | of all >20m roads that only got longer {long} | reached {100*sum(got)/max(1,len(got)):.0f} % stuck {sum(x < .1 for x in got)}')
for w in ways: line('all', w, lambda c: True)
for r in sorted({c[0] for c in whole}, key=int):
    for w in ways: line('land ' + r, w, lambda c: c[0] == r)
for t in sorted({c[2] for c in whole}):
    for w in ways: line(t, w, lambda c: c[2] == t)
