"""Fetch Google Noto Color Emoji (2D 128px + region flags) matching data/catalog.tsv."""
import concurrent.futures
import json
import pathlib
import sys
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parent.parent
CATALOG = ROOT / "data" / "catalog.tsv"
DEFAULT_TARGET = ROOT / "runtime" / "Emoji-Noto"
REPO = "googlefonts/noto-emoji"
BRANCH = "main"


def build_url_map():
    tree_url = f"https://api.github.com/repos/{REPO}/git/trees/{BRANCH}?recursive=1"
    req = urllib.request.Request(tree_url, headers={"User-Agent": "bopo-mac-fo-noto-fetcher"})
    tree = json.loads(urllib.request.urlopen(req, timeout=30).read().decode("utf-8"))
    noto_2d = {}
    flags = {}
    for item in tree.get("tree", []):
        p = item.get("path", "")
        if p.startswith("2D/png/128/emoji_u") and p.endswith(".png"):
            noto_2d[p.rsplit("/", 1)[-1]] = p
        elif p.startswith("third_party/region-flags/png/") and p.endswith(".png"):
            flags[p.rsplit("/", 1)[-1]] = p
    return noto_2d, flags


def resolve_path(emoji: str, noto_2d: dict, flags: dict):
    cps_full = [f"{ord(c):04x}" for c in emoji]
    cps_nofe = [f"{ord(c):04x}" for c in emoji if ord(c) != 0xFE0F]
    for name in ("emoji_u" + "_".join(cps_nofe) + ".png", "emoji_u" + "_".join(cps_full) + ".png"):
        if name in noto_2d:
            return noto_2d[name]
    if len(emoji) == 2 and all(0x1F1E6 <= ord(c) <= 0x1F1FF for c in emoji):
        cc = "".join(chr(ord(c) - 0x1F1E6 + ord("A")) for c in emoji) + ".png"
        if cc in flags:
            return flags[cc]
    # Subdivision flags e.g. GB-ENG, GB-SCT, GB-WLS
    if emoji.startswith("\U0001F3F4") and emoji.endswith("\U000E007F"):
        tag = "".join(chr(ord(c) - 0xE0000) for c in emoji[1:-1] if 0xE0020 <= ord(c) <= 0xE007E).upper()
        if len(tag) >= 4:
            sub = tag[:2] + "-" + tag[2:] + ".png"
            if sub in flags:
                return flags[sub]
    return None


def main():
    target = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_TARGET
    target.mkdir(parents=True, exist_ok=True)

    noto_2d, flags = build_url_map()
    lines = CATALOG.read_text(encoding="utf-8").splitlines()

    tasks = []
    for idx, line in enumerate(lines):
        emoji = line.split("\t")[0]
        rel = resolve_path(emoji, noto_2d, flags)
        if rel:
            tasks.append((idx, rel))

    print(f"Resolved {len(tasks)} / {len(lines)} Noto Color Emoji images.")

    def fetch(item):
        idx, rel = item
        out = target / f"{idx}.png"
        if out.exists() and out.read_bytes().startswith(b"\x89PNG\r\n\x1a\n"):
            return 1
        url = f"https://raw.githubusercontent.com/{REPO}/{BRANCH}/{rel}"
        data = urllib.request.urlopen(url, timeout=60).read()
        if not data.startswith(b"\x89PNG\r\n\x1a\n"):
            text = data.decode("utf-8", errors="ignore").strip()
            if len(text) < 120 and text.endswith(".png") and "/" not in text:
                parent = rel.rsplit("/", 1)[0]
                data = urllib.request.urlopen(f"https://raw.githubusercontent.com/{REPO}/{BRANCH}/{parent}/{text}", timeout=60).read()
        if not data.startswith(b"\x89PNG\r\n\x1a\n"):
            raise ValueError(f"Invalid PNG for {idx}: {rel}")
        tmp = out.with_suffix(".tmp")
        tmp.write_bytes(data)
        tmp.replace(out)
        return 1

    with concurrent.futures.ThreadPoolExecutor(max_workers=16) as pool:
        done = sum(pool.map(fetch, tasks))

    lic_url = f"https://raw.githubusercontent.com/{REPO}/{BRANCH}/LICENSE"
    (target / "LICENSE.txt").write_bytes(urllib.request.urlopen(lic_url, timeout=30).read())
    print(f"Downloaded/verified {done} Noto Color Emoji PNGs into {target}")


if __name__ == "__main__":
    main()
