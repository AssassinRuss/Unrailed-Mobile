import os, re

root = r"C:\Mobile Ports\unrailed-android\extracted\decompiled"
out_dir = r"C:\Mobile Ports\unrailed-android\native\src"

files = [
    r"B\BR.cs", r"B\BS.cs", r"B\BT.cs", r"B\BU.cs", r"B\BV.cs", r"B\BW.cs",
    r"O\OA.cs",
    r"C\CQ.cs", r"C\CR.cs", r"C\CS.cs", r"C\CT.cs",
]

entries = {"libfmod": {}, "libfmodstudio": {}}
pat = re.compile(
    r'\[DllImport\("([^"]+)"[^\]]*EntryPoint\s*=\s*"([^"]+)"[^\]]*\)\](?:\s*\[[^\]]+\])*\s*([^\n;]+;)'
)

for rel in files:
    txt = open(os.path.join(root, rel), encoding="utf-8").read()
    for m in pat.finditer(txt):
        dll, ep, sig = m.group(1), m.group(2), m.group(3).strip()
        if dll in entries:
            entries[dll][ep] = sig

print("Found libfmod symbols:", len(entries["libfmod"]))
print("Found libfmodstudio symbols:", len(entries["libfmodstudio"]))

def map_param(p_str, idx):
    p_str = p_str.strip()
    is_out_ref = p_str.startswith("out ") or p_str.startswith("ref ")
    # strip attributes like [MarshalAs(...)]
    p_clean = re.sub(r'\[[^\]]+\]\s*', '', p_str).strip()
    parts = p_clean.split()
    if parts[0] in ("out", "ref"):
        t = parts[1]
        if t == "IntPtr":
            return f"void** a{idx}", True, t
        if t in ("int", "uint", "float"):
            return f"{'uint32_t' if t=='uint' else t}* a{idx}", True, t
        return f"void* a{idx}", True, t
    t = parts[0]
    if t == "float":
        return f"float a{idx}", False, t
    if t == "double":
        return f"double a{idx}", False, t
    if t in ("ulong", "long"):
        return f"{'uint64_t' if t=='ulong' else 'int64_t'} a{idx}", False, t
    if t in ("uint", "int"):
        return f"{'uint32_t' if t=='uint' else 'int32_t'} a{idx}", False, t
    if t == "bool":
        return f"int32_t a{idx}", False, t
    # IntPtr, byte[], enums, structs passed by ref/IntPtr
    # Check for Guid or small value structs passed by value
    if t in ("Guid",):
        return f"struct {{ uint8_t b[16]; }} a{idx}", False, t
    if t in ("be", "bE", "Bg", "bg", "bH", "bh"):
        # Inspect if any struct is passed by value; fallback void* or uintptr_t
        return f"uintptr_t a{idx}", False, t
    return f"uintptr_t a{idx}", False, t

def gen_c(dll_name, syms, out_path):
    lines = [
        "#include <stdint.h>",
        "#include <stddef.h>",
        "#include <string.h>",
        "",
    ]
    for ep in sorted(syms):
        sig = syms[ep]
        # parse args inside (...)
        m = re.search(r'\((.*)\)\s*;$', sig)
        args_str = m.group(1).strip() if m else ""
        params = [x.strip() for x in args_str.split(",") if x.strip()] if args_str else []
        c_params = []
        out_ptrs = []
        for i, p in enumerate(params):
            cp, is_out, csharp_t = map_param(p, i)
            c_params.append(cp)
            if is_out:
                out_ptrs.append((i, csharp_t))
        c_sig = ", ".join(c_params) if c_params else "void"
        ret_type = "int32_t"
        # Check return type in sig
        before_paren = sig[:sig.find("(")].strip().split()
        cs_ret = before_paren[-2] if len(before_paren) >= 2 else "ap"
        if cs_ret == "void":
            ret_type = "void"
        elif cs_ret == "IntPtr":
            ret_type = "void*"
        elif cs_ret == "bool":
            ret_type = "int32_t"

        lines.append(f"__attribute__((visibility(\"default\"))) {ret_type} {ep}({c_sig}) {{")
        # Zero/populate out pointers safely
        for i, csharp_t in out_ptrs:
            if csharp_t == "IntPtr":
                if "Create" in ep or "GetCoreSystem" in ep or "LoadBank" in ep or "GetEvent" in ep or "GetBus" in ep or "GetVCA" in ep or "CreateSound" in ep or "GetMasterChannelGroup" in ep or "CreateChannelGroup" in ep or "CreateDSP" in ep:
                    lines.append(f"    if (a{i}) *a{i} = (void*)0x1000;")
                else:
                    lines.append(f"    if (a{i}) *a{i} = (void*)0x1000;")
            elif csharp_t in ("int", "uint", "float"):
                if "GetPlaybackState" in ep:
                    lines.append(f"    if (a{i}) *a{i} = 2;") # FMOD_STUDIO_PLAYBACK_STOPPED
                else:
                    lines.append(f"    if (a{i}) *a{i} = 0;")
        if ret_type == "void*":
            lines.append("    return (void*)0;")
        elif ret_type != "void":
            lines.append("    return 0;")
        lines.append("}")
    with open(out_path, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print(f"Wrote {out_path} ({len(syms)} functions)")

gen_c("libfmod", entries["libfmod"], os.path.join(out_dir, "fmod_stub.c"))
gen_c("libfmodstudio", entries["libfmodstudio"], os.path.join(out_dir, "fmodstudio_stub.c"))
