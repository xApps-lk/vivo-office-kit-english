import os
import gzip
import json
import time
import struct
import hashlib
import argparse
from collections import deque

def read_asar_map(path):
    f = open(path, "rb")
    _, hs, _, js = struct.unpack("<IIII", f.read(16))
    h = json.loads(f.read(js).decode("utf-8"))
    base = 8 + hs
    ent = {}
    def walk(n, p=""):
        if "files" in n:
            for k, v in n["files"].items():
                walk(v, p + "/" + k if p else k)
        elif not n.get("unpacked", False):
            ent[p] = (base + int(n["offset"]), int(n["size"]))
    walk(h)
    return f, ent

def encode_fast_delta(old_b: bytes, new_b: bytes) -> bytes:
    """
    O(N) 24-byte anchored block-delta encoder:
      Op 0: COPY   [0x00][uint32 old_off][uint32 len]
      Op 1: INSERT [0x01][uint32 len][bytes...]
    """
    n_old = len(old_b)
    n_new = len(new_b)
    if n_old == 0:
        return b"\x01" + struct.pack("<I", n_new) + new_b

    p = 0
    lim = min(n_old, n_new)
    while p < lim and old_b[p] == new_b[p]:
        p += 1
    if p == n_old and p == n_new:
        return b"\x00" + struct.pack("<II", 0, n_old)

    s = 0
    max_s = min(n_old - p, n_new - p)
    while s < max_s and old_b[n_old - 1 - s] == new_b[n_new - 1 - s]:
        s += 1

    ops = bytearray()
    if p > 0:
        ops.append(0)
        ops.extend(struct.pack("<II", 0, p))

    mid_old_end = n_old - s
    mid_new_end = n_new - s

    STEP = 24
    table = {}
    for k in range(p, mid_old_end - STEP + 1, STEP):
        blk = old_b[k:k + STEP]
        lst = table.get(blk)
        if lst is None:
            table[blk] = deque([k])
        elif len(lst) < 8:
            lst.append(k)

    cur_old = p
    j = p
    ins_start = p

    while j <= mid_new_end - STEP:
        blk = new_b[j:j + STEP]
        lst = table.get(blk)
        match_k = -1
        if lst:
            while lst and lst[0] < cur_old:
                lst.popleft()
            if lst and lst[0] - cur_old < 65536:
                match_k = lst[0]
        if match_k != -1:
            while j > ins_start and match_k > cur_old and new_b[j - 1] == old_b[match_k - 1]:
                j -= 1
                match_k -= 1
            if j > ins_start:
                chunk = new_b[ins_start:j]
                ops.append(1)
                ops.extend(struct.pack("<I", len(chunk)))
                ops.extend(chunk)
            ml = STEP
            max_ml = min(mid_old_end - match_k, mid_new_end - j)
            while ml + 64 <= max_ml and old_b[match_k + ml:match_k + ml + 64] == new_b[j + ml:j + ml + 64]:
                ml += 64
            while ml < max_ml and old_b[match_k + ml] == new_b[j + ml]:
                ml += 1
            ops.append(0)
            ops.extend(struct.pack("<II", match_k, ml))
            cur_old = match_k + ml
            j += ml
            ins_start = j
        else:
            j += 1

    if ins_start < mid_new_end:
        chunk = new_b[ins_start:mid_new_end]
        ops.append(1)
        ops.extend(struct.pack("<I", len(chunk)))
        ops.extend(chunk)

    if s > 0:
        ops.append(0)
        ops.extend(struct.pack("<II", n_old - s, s))

    return bytes(ops)

def apply_fast_delta(old_b: bytes, ops: bytes) -> bytes:
    out = bytearray()
    i = 0
    n = len(ops)
    while i < n:
        op = ops[i]
        i += 1
        if op == 0:
            off, ln = struct.unpack_from("<II", ops, i)
            i += 8
            out.extend(old_b[off:off + ln])
        elif op == 1:
            (ln,) = struct.unpack_from("<I", ops, i)
            i += 4
            out.extend(ops[i:i + ln])
            i += ln
        else:
            raise ValueError(f"Unknown delta opcode {op}")
    return bytes(out)

def main():
    repo_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    parser = argparse.ArgumentParser(description="Build XAP1 binary delta patchpack from stock (.bak) + localized pcsuite.")
    parser.add_argument("--pcsuite", default=r"C:\Program Files (x86)\pcsuite", help="Path to pcsuite directory containing .bak stock backups and localized files")
    parser.add_argument("--out", default=os.path.join(repo_root, "src", "Resources", "xapps_patchpack.gz"), help="Output GZip patchpack path")
    args = parser.parse_args()

    t0 = time.time()
    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    records = []

    for ttype, rel in [(1, r"resources\app.asar"), (2, r"vivoControl\resources\app.asar")]:
        fb, eb = read_asar_map(os.path.join(args.pcsuite, rel + ".bak"))
        fc, ec = read_asar_map(os.path.join(args.pcsuite, rel))
        cnt = 0
        for p, (oc, sc) in sorted(ec.items()):
            fc.seek(oc); dc = fc.read(sc)
            if p not in eb:
                db = b""
            else:
                ob, sb = eb[p]
                fb.seek(ob); db = fb.read(sb)
            if db != dc:
                ops = encode_fast_delta(db, dc)
                assert apply_fast_delta(db, ops) == dc, f"Delta verification failed on {p}!"
                records.append((ttype, p, hashlib.sha256(dc).digest(), ops))
                cnt += 1
        fb.close(); fc.close()
        print(f"Encoded ASAR type={ttype} ({rel}): {cnt} entries")

    standalone_files = [
        ("pc_toast.exe", True),
        (r"vivoScreen\vivoScreenUI.dll", True),
        (r"vivoCamera\vivoScreen.rcc", True),
        (r"phoneCall\languages\zh-CN.ini", True),
        (r"phoneCall\languages\en-US.ini", False),
        (r"skills\office-suite-notes\SKILL.md", True),
        (r"vbs\JsonSafeTest.wsf", True),
    ]
    for rel_f, has_bak in standalone_files:
        dc = open(os.path.join(args.pcsuite, rel_f), "rb").read()
        db = open(os.path.join(args.pcsuite, rel_f + ".bak"), "rb").read() if has_bak else b""
        ops = encode_fast_delta(db, dc)
        assert apply_fast_delta(db, ops) == dc, f"Standalone delta failed on {rel_f}!"
        records.append((3, rel_f.replace("\\", "/"), hashlib.sha256(dc).digest(), ops))

    buf = bytearray(b"XAP1")
    buf.extend(struct.pack("<I", len(records)))
    for ttype, path_str, sha_dig, ops in records:
        pb = path_str.encode("utf-8")
        buf.append(ttype)
        buf.extend(struct.pack("<H", len(pb)))
        buf.extend(pb)
        buf.extend(sha_dig)
        buf.extend(struct.pack("<I", len(ops)))
        buf.extend(ops)

    with gzip.open(args.out, "wb", compresslevel=9) as gf:
        gf.write(buf)

    print(f"SUCCESS! Wrote {len(records)} entries ({os.path.getsize(args.out)/1048576:.2f} MB) in {time.time()-t0:.2f}s -> {args.out}")

if __name__ == "__main__":
    main()
