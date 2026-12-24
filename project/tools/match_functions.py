"""Finds the functions that the hooks replace, on any release of the disc, and writes their addresses for the build.

usage: python -I match_functions.py <tree> <signatures.json> <addresses.h>            find them
       python -I match_functions.py <tree> <signatures.json> --learn NAME=ADDRESS ...  add or renew signatures
       a global:       NAME=FUNCTION:ADDRESS, FUNCTION being a learned name whose code uses it
       a return point: NAME=FUNCTION@ADDRESS

<tree> is the folder that codegen wrote. Each release of the disc is a compile of its own: the program is the same, the
addresses are not. codegen leaves every instruction as a comment, so a function is known by its instructions without the
parts that depend on addresses. A signature holds only hashes of them, no code.

A function that is not found stays out of <addresses.h>, and the fixes that need it are not compiled in.
"""
import glob
import hashlib
import json
import os
import re
import sys

HASHES = 64


def read_tree(tree):
    functions, calls = {}, {}
    for path in glob.glob(os.path.join(tree, "*_recomp.*.cpp")):
        body = None
        with open(path, encoding="utf-8", errors="replace") as lines:
            for line in lines:
                if line.startswith("DEFINE_REX_FUNC("):
                    name = line[16:line.index(")")]
                    body = functions[name] = []
                    calls[name] = []
                elif body is None:
                    continue
                elif line.startswith("\t// "):
                    body.append(line[4:].strip())
                elif line.startswith("\tctx.lr = 0x"):
                    calls[name].append(line[12:line.index(";")])
                elif body and (system := re.search(r"\b__imp__([A-Z]\w+)\(ctx, base\)", line)):
                    body[-1] += " " + system[1]     # the name of a system function does not depend on the release
    return functions, calls


def analyze(body):
    """The instructions without addresses, and the global addresses that the function forms, in order."""
    page, out, data = {}, [], []
    for text in body:
        op, _, rest = text.partition(" ")
        args = rest.split(",") if rest else []
        memory = re.match(r"(-?\d+)\(r(\d+)\)$", args[-1]) if args else None
        if op == "lis":
            page[args[0]] = (int(args[1]) & 0xFFFF) << 16
            out.append(f"lis {args[0]}")
            continue
        if op in ("addi", "ori") and len(args) == 3 and args[1] in page:
            low = int(args[2])
            address = (page[args[1]] + low if op == "addi" else page[args[1]] | low) & 0xFFFFFFFF
            data.append(address)
            out.append(f"{op} {args[0]},{args[1]}")
            if op == "addi":
                page[args[0]] = address
            else:
                page.pop(args[0], None)
            continue
        if memory and "r" + memory[2] in page:
            data.append((page["r" + memory[2]] + int(memory[1])) & 0xFFFFFFFF)
            out.append(f"{op} {args[0]},(r{memory[2]})")
        else:
            out.append(re.sub(r"0x[0-9a-f]+", "@", text))
        if args and re.match(r"r\d+$", args[0]) and not op.startswith(("st", "cmp", "mt")):
            page.pop(args[0], None)
    return out, data


def digest(text):
    return int.from_bytes(hashlib.blake2b(text.encode(), digest_size=8).digest(), "big")


def sketch(code):
    """MinHash of the runs of four instructions: similar functions share most of the values."""
    runs = {digest("\n".join(code[i:i + 4])) for i in range(max(1, len(code) - 3))}
    mask = (1 << 64) - 1
    return [min((run * (2 * k * 0x9E3779B97F4A7C15 + 1) + k * 0xC2B2AE3D27D4EB4F & mask) >> 32 for run in runs) for k in range(HASHES)]


def exact(code):
    return "%016x" % digest("\n".join(code))


def main():
    tree, store = sys.argv[1], sys.argv[2]
    bodies, calls = read_tree(tree)
    functions = {name: analyze(body) for name, body in bodies.items() if name.startswith("sub_") and body}
    if not functions:
        sys.exit("no functions in " + tree)
    by_hash = {}
    for name, (code, _) in functions.items():
        by_hash.setdefault(exact(code), []).append(name)

    if sys.argv[3] == "--learn":
        known = json.load(open(store)) if os.path.exists(store) else {"functions": {}, "data": {}, "calls": {}}
        for item in sys.argv[4:]:
            name, _, value = item.partition("=")
            if ":" in value:                    # NAME=FUNCTION:ADDRESS, a global that the named function uses
                owner, _, address = value.partition(":")
                body = known["functions"][owner]["learned"]
                known["data"].setdefault(name, {})[owner] = functions[body][1].index(int(address, 16))
                continue
            if "@" in value:                    # NAME=FUNCTION@ADDRESS, where a call in the named function returns to
                owner, _, address = value.partition("@")
                known["calls"][name] = {"function": owner, "index": calls[known["functions"][owner]["learned"]].index(address)}
                continue
            code = functions["sub_" + value][0]
            same = by_hash[exact(code)]
            known["functions"][name] = {"learned": "sub_" + value, "size": len(code), "hash": exact(code), "sketch": sketch(code)}
            print(f"{name}: {len(code)} instructions, {len(same)} function(s) with this hash")
        json.dump(known, open(store, "w", newline="\n"), indent=1)
        return

    known, found, lines = json.load(open(store)), {}, []
    for name, want in known["functions"].items():
        same = by_hash.get(want["hash"], [])
        if len(same) == 1:
            found[name] = (same[0], True)
            continue
        scores = []
        for candidate, (code, _) in functions.items():
            if abs(len(code) - want["size"]) <= max(4, want["size"] // 8):
                have = sketch(code)
                scores.append((sum(a == b for a, b in zip(have, want["sketch"])) / HASHES, candidate))
        scores.sort(reverse=True)
        # Clearly similar, and clearly more so than any other function.
        if scores and scores[0][0] >= 0.6 and (len(scores) == 1 or scores[0][0] - scores[1][0] >= 0.25):
            found[name] = (scores[0][1], False)
    for name in known["functions"]:
        if name in found:
            address, sure = found[name]
            lines += [f"#define LIBERTY_FN_{name} {address}", f"#define LIBERTY_ORIGINAL_{name} __imp__{address}"]
            print(f"{name}: {address}" + ("" if sure else " (similar)"))
        else:
            print(f"{name}: not found, its fix is left out")
    # A position inside a function holds only where the function is the same instruction by instruction.
    for name, owners in known["data"].items():
        values = {functions[found[owner][0]][1][index] for owner, index in owners.items() if owner in found and found[owner][1]}
        if len(values) == 1:
            lines.append(f"#define LIBERTY_DATA_{name} 0x{min(values):08X}")
            print(f"{name}: 0x{min(values):08X}")
        else:
            print(f"{name}: not found")
    for name, want in known["calls"].items():
        owner = found.get(want["function"])
        if owner and owner[1]:
            address = calls[owner[0]][want["index"]]
            lines.append(f"#define LIBERTY_RETURN_{name} 0x{address}")
            print(f"{name}: 0x{address}")
        else:
            print(f"{name}: not found")
    text = "// Written by tools/match_functions.py for the disc of this build.\n#pragma once\n\n" + "\n".join(lines) + "\n"
    target = sys.argv[3]
    if not os.path.exists(target) or open(target).read() != text:   # an unchanged file does not start a new build
        with open(target, "w", newline="\n") as out:
            out.write(text)


main()
