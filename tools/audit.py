import os, re, collections

root = r"C:\Mobile Ports\unrailed-android\extracted\decompiled"
dll_map = collections.defaultdict(list)
for dirpath, _, files in os.walk(root):
    for f in files:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(dirpath, f)
        rel = os.path.relpath(p, root)
        txt = open(p, "r", encoding="utf-8", errors="replace").read()
        for m in re.finditer(r'\[DllImport\s*\(\s*"([^"]+)"([^\]]*)\]', txt):
            dll_map[m.group(1)].append((rel, m.group(2).strip()))

print("=== UNIQUE DLLIMPORT TARGETS ===")
for dll, items in sorted(dll_map.items()):
    files_cnt = collections.Counter(x[0] for x in items)
    print(f"  {dll}: {dict(files_cnt)}")

print("\n=== SPECIAL STRINGS SEARCH ===")
patterns = [
    r"\.sdb", r"\.sym", r"shadowShader", r"SpecialFolder", r"BaseDirectory",
    r"--force-opengl", r"SDL_HINT", r"FNA3D_", r"EOSSDK", r"PhotonBridge",
    r"Environment\.OSVersion", r"PlatformID", r"Content[/\\]"
]
for pat in patterns:
    hits = []
    for dirpath, _, files in os.walk(root):
        for f in files:
            if not f.endswith(".cs"):
                continue
            p = os.path.join(dirpath, f)
            rel = os.path.relpath(p, root)
            for i, line in enumerate(open(p, "r", encoding="utf-8", errors="replace"), 1):
                if re.search(pat, line):
                    hits.append(f"{rel}:{i}: {line.strip()[:140]}")
                    if len(hits) >= 8:
                        break
        if len(hits) >= 8:
            break
    print(f"-- {pat} ({len(hits)}+) --")
    for h in hits[:8]:
        print("  ", h)
