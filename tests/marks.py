#!/usr/bin/env python3
"""The marks of the fast sessions (tests/Stage/sessions.txt), the worst of each kind first, with the metres. Arguments: the files that Stage.dll flicks and sideways wrote.

A mark that is only counted is one that nobody looks at: "another road end moved" stood in 110 of 525 sessions on 28 December 2026, and the owner found it by playing."""
import collections
import re
import sys

KINDS = {
    'OTHER-END': ('another road end moved along', r'OTHER-END moved ([\d.]+)', max), 'UNEQUAL': ('ramps of a kind became unequal', r'UNEQUAL .*?->([\d.]+)', max), 'KINK': ('a highway or street bends too sharply', r'KINK \w+ bends at ([\d.]+)', min),
    'NOT-BACK': ('brought back, the shape is another one', r'shape ([\d.]+) m from before', max), 'MISS': ('the point ends far from the mouse', r'(?:point|end) ([\d.]+) m from the mouse', max), 'MISS-NO-REASON': ('the same, and nothing says why', r'(?:point|end) ([\d.]+) m from the mouse', max),
    'UNDO-DIFFERS': ('Undo gives another shape', r'([\d.]+) m(?: from before)?(?= UNDO-DIFFERS| *$)|UNDO-DIFFERS by ([\d.]+)', max), 'CHANGED-WITHOUT-UNDO-STEP': ('a change that Undo does not know', r'CHANGED-WITHOUT-UNDO-STEP ([\d.]+)', max), 'POINT-GONE': ('the pulled point is gone', None, max)}

found = collections.defaultdict(list)
for path in sys.argv[1:]:
    head = ''
    for line in open(path, errors='replace'):
        if line.startswith('=='):
            head = line.strip('= \n').split(' road ')[0].split(' extremes')[0]
        if not line.startswith('  BAD'):
            continue
        for kind, (_, number, _) in KINDS.items():
            if re.search(r' ' + kind + r'(?![-\w])', line) or kind == 'UNDO-DIFFERS' and ' UNDO-DIFFERS-AFTER' in line:
                m = re.search(number, line) if number else None
                found[kind].append((float(next(g for g in m.groups() if g)) if m else 0, head, line.strip()[4:]))

print(f'MARKS of {len(sys.argv) - 1} fast sessions, the worst of each kind:')
for kind, (words, _, worst) in KINDS.items():
    some = sorted(found[kind], reverse=worst is max)
    if some:
        print(f'  {kind}, {words}: {len(some)}, in {len({s[1] for s in some})} sessions')
        for _, head, line in some[:3]:
            print(f'    {head} | {line[:230]}')
