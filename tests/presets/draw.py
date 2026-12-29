#!/usr/bin/env python3
"""Draws the icons of the panel's squares from the plans that Pre.cs wrote, in the style of the tiles: by height, cropped to the ramps. Arguments: that folder, and the folder of the icons."""
import json, math, pathlib, sys

MAIN = {'A+', 'A-', 'B+', 'B-', 'A', 'B', 'A+-', 'B+-', 'road', 'road in', 'road out', 'A+ on', 'A- on', 'B+ on', 'B- on'}
# Colour, width and width of the dark edge: highways, roads, ramps, roundabouts and dogbones, which are thinner so that a small one keeps its hole.
LOOK = {'h': ('#9aa3aa', 5, 7.4), 'o': ('#d9a441', 5, 7.4), 'r': ('#f4f8fa', 3.2, 5.6), 'c': ('#d9a441', 3.4, 5.4)}
# Where ramps lie close beside each other they are drawn finer, so that one still sees two of them.
FINE = {'stack-through-the-middle': (2.4, 4.1)}
LIFT = {'h': 0, 'o': .3, 'c': .3, 'r': .7}  # on the same height a ramp lies on top
LEVEL = 3.5  # metres: pieces closer in height than this don't cut each other
PIECE = 5


def thin(line, off=0.12):
    """Leaves out the points that a straight line comes as close to as this."""
    if len(line) < 3:
        return line
    (ax, ay), (bx, by) = line[0], line[-1]
    d = math.hypot(bx - ax, by - ay)
    far = [abs((bx - ax) * (ay - y) - (ax - x) * (by - ay)) / d if d > 1e-9 else math.hypot(x - ax, y - ay) for x, y in line]
    i = max(range(len(line)), key=far.__getitem__)
    return [line[0], line[-1]] if far[i] <= off else thin(line[:i + 1], off)[:-1] + thin(line[i:], off)


def round_part(plan):
    found = []
    for t in plan['tracks']:
        if t['n'] not in MAIN:
            continue
        for s in t['s']:
            for a, b, c in zip(s, s[1:], s[2:]):
                turn = math.atan2(c[1] - b[1], c[0] - b[0]) - math.atan2(b[1] - a[1], b[0] - a[0])
                if abs(math.remainder(turn, 2 * math.pi)) > 0.0025 * math.dist(a[:2], c[:2]):
                    found.append(b)
    x, y = [sorted(p[i] for p in found) for i in (0, 1)]
    mx, my, r = (x[0] + x[-1]) / 2, (y[0] + y[-1]) / 2, max(x[-1] - x[0], y[-1] - y[0]) * 0.72
    return [(mx - r, my - r), (mx + r, my + r)]


def icon(plan, fine=None):
    ramps = [p for t in plan['tracks'] if t['n'] not in MAIN for s in t['s'] for p in s]
    if plan.get('round'):  # a spiral: its circles, and as much of the legs as fits around them
        ramps = round_part(plan)
    x0, x1 = min(p[0] for p in ramps), max(p[0] for p in ramps)
    y0, y1 = min(p[1] for p in ramps), max(p[1] for p in ramps)
    scale = 100 / (max(x1 - x0, y1 - y0) * 1.1)
    at = lambda p: (50 + (p[0] - (x0 + x1) / 2) * scale, 50 - (p[1] - (y0 + y1) / 2) * scale)
    seen = lambda q: any(-9 < x < 109 and -9 < y < 109 for x, y in q)
    pieces = []
    for t in plan['tracks']:
        name = t['n']
        kind = 'h' if name.split(' ')[0] in ('A+', 'A-', 'B+', 'B-', 'A+-', 'B+-') else 'r' if 'highway' in t['prefab'].lower() else 'c' if name.startswith(('ring', 'dogbone')) else 'o'
        runs = []
        for s in t['s']:
            if runs and math.dist(runs[-1][-1][:2], s[0][:2]) < 2:
                runs[-1] += s[1:]
            else:
                runs.append(list(s))
        for run in runs:
            q = [run[0]]
            for p in run[1:]:
                if math.dist(at(p), at(q[-1])) >= 1.1:
                    q.append(p)
            if q[-1] is not run[-1]:
                q.append(run[-1])
            i = 0
            while i < len(q) - 1:
                j = min(len(q) - 1, i + PIECE)
                if len(q) - 1 - j < 2:
                    j = len(q) - 1
                part = q[i:j + 1]
                pieces.append((sum(p[2] for p in part) / len(part) + LIFT[kind], kind, [at(p) for p in part], [at(p) for p in q[max(0, i - 1):j + 2]]))
                i = j
    levels = []
    for p in sorted((p for p in pieces if seen(p[3])), key=lambda p: p[0]):
        if levels and p[0] - levels[-1][0][0] < LEVEL:
            levels[-1].append(p)
        else:
            levels.append([p])
    # All lines of one look on one level are one path, which keeps the files small.
    path = lambda lines: ''.join('M' + ' '.join(f'{x:.1f},{y:.1f}' for x, y in thin(l)) for l in lines)
    out = ''
    for level in levels:
        for edge in (True, False):
            for kind in 'hocr':
                lines = [p[2 if edge else 3] for p in level if p[1] == kind]
                if lines:
                    colour, wide, dark = LOOK[kind]
                    if fine and kind == 'r':
                        wide, dark = fine
                    out += f'<path d="{path(lines)}" fill="none" ' + (f'stroke="#1b242c" stroke-width="{dark}" stroke-opacity=".55"/>' if edge else f'stroke="{colour}" stroke-width="{wide}" stroke-linejoin="round"/>')
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="100" height="100">{out}</svg>\n'


def shapes(files, known):
    """src/Tool/PresetShapes.cs: with which sizes the solver made each icon. known: the lines that stay, by the names of their icons."""
    known.update({f.stem: f'            {{ "{f.stem}", "{json.dumps(json.loads(f.read_text())["shape"], separators=(",", ":")).replace(chr(34), chr(39))}" }},\n' for f in files})
    lines = [known[k] for k in sorted(known)]
    return ('using System.Collections.Generic;\n\nnamespace Instachange\n{\n    /// <summary>The shapes on the icons of the squares, by the names of the icons: see Preset.shape. Written by tests/presets/run.sh, not by hand.</summary>\n'
            '    internal static class PresetShapes\n    {\n        internal static readonly Dictionary<string, string> all = new Dictionary<string, string>\n        {\n' + ''.join(lines) + '        };\n    }\n}\n')


if __name__ == '__main__':
    files = sorted(pathlib.Path(sys.argv[1]).glob('*.json'))
    for f in files:
        if json.loads(f.read_text())['hidden']:
            continue
        (pathlib.Path(sys.argv[2]) / (f.stem + '.svg')).write_text(icon(json.loads(f.read_text()), FINE.get(f.stem)))
    # A fourth argument: only some were solved, and the others stay as they are.
    table = pathlib.Path(sys.argv[3])
    kept = {l.split('"')[1]: l for l in table.read_text().splitlines(True) if l.startswith('            { "')} if len(sys.argv) > 4 else {}
    table.write_text(shapes(files, kept))
