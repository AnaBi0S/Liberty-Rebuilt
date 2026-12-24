"""Finds the functions that the game reaches only through pointers and that codegen did not list.

usage: python -I find_functions.py <image.bin> <tree>/liberty_register.cpp <out.toml> [v]

image.bin is the unpacked executable (run liberty.exe with LIBERTY_DUMP_IMAGE=<file>). A candidate is a code address
that a data word holds, or that a lis/addi (lis/ori) pair in the code builds. It becomes a [functions] entry when
it is no known function, is not inside the body that .pdata gives to another function, and the code before it ends
(a branch, a return or padding).

The tree must be one that codegen wrote with an empty includes list in the manifest: the labels in its functions tell
a case of a switch, which is a code pointer too, from a function.
"""
import bisect
import glob
import os
import re
import struct
import sys

BASE = 0x82000000


def main():
    image = open(sys.argv[1], "rb").read()
    known = {int(m, 16) for m in re.findall(r"SetFunction\(0x([0-9A-F]{8})", open(sys.argv[2]).read())}
    word = lambda at: struct.unpack_from(">I", image, at - BASE)[0]

    # The code range that codegen wrote into liberty_pch.h, next to the registrations.
    header = open(sys.argv[2].replace("liberty_register.cpp", "liberty_pch.h")).read()
    limit = lambda name: int(re.search(rf"#define {name} 0x([0-9A-F]+)", header)[1], 16)
    first, last = limit("REX_CODE_BASE"), limit("REX_CODE_BASE") + limit("REX_CODE_SIZE")
    end_of_image = BASE + len(image)
    code = [(first, last)]
    in_code = lambda a: first <= a < last

    # .pdata: begin address, then prolog length (8 bits), function length in instructions (22 bits), flags. The loader
    # keeps no section headers in memory, so take the longest run of ascending code addresses with a stride of 8.
    best, run, at = (0, 0), BASE, BASE
    while at < end_of_image - 7:
        if not in_code(word(at)) or (at > run and word(at) <= word(at - 8)):
            if at - run > best[1] - best[0]:
                best = (run, at)
            run = at + 4 if (at == run or not in_code(word(at))) else at
            at = run
            continue
        at += 8
    pdata = {word(a): word(a) + ((word(a + 4) >> 8) & 0x3FFFFF) * 4 for a in range(*best, 8)}
    print(f".pdata {best[0]:08X}..{best[1]:08X}")
    print(len(known), "known functions,", len(pdata), "in .pdata")
    sections = [("low", BASE, first - BASE), ("high", last, end_of_image - last)]

    starts = sorted(pdata)

    def owner(a):
        i = bisect.bisect_right(starts, a) - 1
        return starts[i] if i >= 0 and a < pdata[starts[i]] else None

    # How far each function of the tree goes, by its last label, and the cases of its switches.
    reach, cases = {}, {}
    for path in glob.glob(os.path.join(os.path.dirname(sys.argv[2]), "liberty_recomp.*.cpp")):
        for body in open(path).read().split("DEFINE_REX_FUNC(sub_")[1:]:
            begin = int(body[:8], 16)
            labels = [int(m, 16) for m in re.findall(r"^loc_([0-9A-F]{8}):", body, re.M)]
            reach[begin] = max(labels + [begin])
            cases[begin] = [int(m, 16) for m in re.findall(r"case \d+:\s*goto loc_([0-9A-F]{8})", body)]
    bodies = sorted(reach)

    # Whether branches tie the code at a to the function around it. A plain b to a itself does not: a this-adjusting
    # thunk (addi r3,r3,-4 / b target) in front of its target looks like that.
    def in_body(a):
        i = bisect.bisect_right(bodies, a) - 1
        for f in bodies[max(0, i - 8):i + 1]:
            if reach[f] < a or f == a:
                continue
            if any(c >= a for c in cases[f]):
                return True
            j = bisect.bisect_right(bodies, reach[f])
            stop = bodies[j] if j < len(bodies) else last
            for at in range(f, min(stop, reach[f] + 0x400), 4):
                w = word(at)
                if w >> 26 == 16 and not w & 3:
                    target = at + ((w & 0xFFFC) - (0x10000 if w & 0x8000 else 0))
                    if f <= target < stop and (at < a) != (target < a):
                        return True
                elif w >> 26 == 18 and not w & 3:
                    target = at + ((w & 0x3FFFFFC) - (0x4000000 if w & 0x2000000 else 0))
                    if f <= target < stop and (at < a) != (target < a) and target != a:
                        return True
        return False
    sources = {}
    for name, start, size in sections:
        for at in range(start, start + size - 3, 4):
            if best[0] <= at < best[1]:
                continue
            value = word(at)
            if value & 3 == 0 and in_code(value):
                sources.setdefault(value, ("data", at))
    for start, end in code:
        high = {}
        for at in range(start, end - 3, 4):
            w = word(at)
            op, d, a, low = w >> 26, (w >> 21) & 31, (w >> 16) & 31, w & 0xFFFF
            if op == 15 and a == 0:
                high[d] = low << 16
            elif op == 14 and a in high:
                value = (high[a] + (low - 0x10000 if low & 0x8000 else low)) & 0xFFFFFFFF
                if value & 3 == 0 and in_code(value):
                    sources.setdefault(value, ("code", at))
                if d == a:
                    high.pop(a)
            elif op == 24 and d in high:
                value = high[d] | low
                if value & 3 == 0 and in_code(value):
                    sources.setdefault(value, ("code", at))
            elif w == 0x4E800020:
                high.clear()

    found, inside, midway = [], 0, 0
    for value in sorted(sources):
        if value in known:
            continue
        if (owner(value) is not None and owner(value) != value) or in_body(value):
            inside += 1
            continue
        before = word(value - 4) if in_code(value - 4) else 0
        ends = before in (0, 0x4E800020, 0x4E800420) or (before >> 26 == 18 and not before & 1)
        if word(value) == 0 or not ends:
            midway += 1
            if len(sys.argv) > 4:
                print(f"  skipped {value:08X} from {sources[value][0]} {sources[value][1]:08X}, before it {before:08X}")
            continue
        found.append(value)
    print(f"{len(sources)} code pointers: {len(found)} missing functions, {inside} inside another function, {midway} not after an end")
    for kind in ("data", "code"):
        print(kind, sum(sources[v][0] == kind for v in found))
    with open(sys.argv[3], "w", newline="\n") as out:
        out.write("# Functions reached only through pointers. Written by tools/find_functions.py.\n\n[functions]\n")
        for value in found:
            out.write(f"0x{value:08X} = {{}}\n")


main()
