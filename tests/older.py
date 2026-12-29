#!/usr/bin/env python3
"""Puts older solvers beside today's, so that a build with GameTest can switch between them (src/Test/Older.cs).

They are taken from the history of this repository into src/Test/Older, which git ignores, each in a namespace of its own. Run it before a build with -p:GameTest=true. Without it that build has no switch.
"""
import os
import re
import shutil
import subprocess

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# The name in the code, and the commit.
OLDER = {"First": "81da12c", "Evening": "bc7f7134"}
SHARED = ("Town.cs", "Api.cs")  # what both sides speak of: the city, places, roads


def git(*what):
    return subprocess.run(["git", "-C", HERE, *what], capture_output=True, text=True, encoding="utf-8", check=True).stdout


def without(text, about, start):
    """Takes one struct out, with the comment lines before it: today's is used."""
    text, n = re.subn(about + r"    public struct " + start + r"\n    \{.*?\n    \}\n", "", text, flags=re.S)
    if n != 1:
        raise SystemExit(f"struct {start} is not where it was")
    return text


def take(name, commit):
    to = os.path.join(HERE, "src", "Test", "Older", name)
    os.makedirs(to)
    for path in git("ls-tree", "--name-only", commit, "src/Solver/", "src/Api/").split():
        file = os.path.basename(path)
        if not file.endswith(".cs") or file in SHARED:
            continue
        text = git("show", f"{commit}:{path}").replace("\r\n", "\n")
        text = re.sub(r"^namespace (RampSolver|Instachange)\b", rf"namespace \1.{name}", text, flags=re.M)
        text = re.sub(r"^using RampSolver;", f"using RampSolver.{name}; using V = RampSolver.V; using P = RampSolver.P;", text, flags=re.M)
        text = re.sub(r"\bRampSolver\.(?=(Settings|Highway)\b)", f"RampSolver.{name}.", text)
        text = re.sub(r"\bInstachange\.(?=(Star|Street|Mainline)\.)", f"Instachange.{name}.", text)
        if file == "Track.cs":
            text = without(text, "", "V")
        if file == "Pieces.cs":
            text = without(text, r"    /// <summary>A place with its height\.</summary>\n", "P")
        with open(os.path.join(to, file), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)


shutil.rmtree(os.path.join(HERE, "src", "Test", "Older"), ignore_errors=True)
for name, commit in OLDER.items():
    take(name, commit)
    print(f"{name}: the solver of {commit}")
