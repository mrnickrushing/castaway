#!/usr/bin/env python3
"""Realistic companions for Last Tide: a Higgsfield concept, a Tripo 3D model, then the model skinned onto the pet's
existing Quaternius skeleton (Resources/Models/People/<id>.fbx), so it keeps every clip the game plays (Idle, Idle_2,
Walk, Gallop, Attack, Death...) instead of sliding about on a new rig with no animation.

  python3 Tools/art/pets.py concept <id>...   # GPT Image side view (paid, ~7 credits; skips ids that have one)
  python3 Tools/art/pets.py model <id>...     # Tripo image-to-3D GLB (paid, ~12 credits; skips existing)
  python3 Tools/art/pets.py bind <id>...      # Blender: fit the GLB to the skeleton -> Resources/Models/People/<id>.fbx
                                              #   + <id>_albedo.png (the original goes to art-src/pets/<id>_quaternius.fbx)

Work files in art-src/pets/ (gitignored). Every design is original. Credits are the user's money: never re-run a paid
step for an id that already has its output.
"""
import os
import subprocess
import sys
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "art-src", "pets")
PEOPLE = os.path.join(ROOT, "Assets", "Resources", "Models", "People")

SIDE = ("Photorealistic reference photo of {what}, seen exactly from its left side in profile with the head pointing to "
        "the LEFT, standing square and calm with all four legs straight, clearly separated and visible, mouth closed, "
        "tail held out behind it, isolated on a plain flat white background, the whole animal visible and nothing "
        "cropped, no ground, no shadow, soft even studio light. No text, no collar, no harness.")

PETS = {
    "shiba": SIDE.format(what="a single sturdy adult Shiba Inu dog with a fox-red coat, cream chest, cheeks and legs, "
                         "pricked triangular ears and a thick plush tail"),
    "husky": SIDE.format(what="a single adult Siberian husky sled dog with a thick grey and white coat, a white face mask, "
                         "pale blue eyes, pricked ears and a bushy tail"),
    "fox": SIDE.format(what="a single adult red fox with a bright russet coat, a white chest and throat, black lower legs, "
                       "large pointed black-backed ears and a long bushy tail with a white tip"),
    "wolf": SIDE.format(what="a single large adult grey wolf with a thick grizzled grey, tan and cream coat, a pale muzzle, "
                        "amber eyes, pricked ears and a long bushy tail"),
}


def hf(*args):
    print("+ higgsfield", " ".join(a if len(a) < 60 else a[:57] + "..." for a in args), flush=True)
    r = subprocess.run(["higgsfield", *args], capture_output=True, text=True)
    out = (r.stdout + r.stderr).strip().splitlines()
    url = next((l for l in reversed(out) if l.startswith("http")), None)
    if not url:
        raise RuntimeError("\n".join(out[-8:]))
    return url


def fetch(url, path):
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    with urllib.request.urlopen(req, timeout=300) as r, open(path + ".part", "wb") as f:
        f.write(r.read())
    os.replace(path + ".part", path)


def concept(i):
    p = os.path.join(SRC, i + ".png")
    if os.path.exists(p):
        return print("have", p)
    url = hf("generate", "create", "gpt_image_2_5", "--aspect_ratio", "16:9", "--quality", "high", "--resolution", "2k",
             "--background", "opaque", "--prompt", PETS[i], "--wait")
    fetch(url, p)
    print("concept", i, p)


def model(i):
    p, g = os.path.join(SRC, i + ".png"), os.path.join(SRC, i + ".glb")
    if os.path.exists(g):
        return print("have", g)
    if not os.path.exists(p):
        raise SystemExit("no concept for " + i)
    url = hf("generate", "create", "tripo_h3_1_image_to_3d", "--image", p, "--texture_quality", "detailed",
             "--geometry_quality", "standard", "--pbr", "false", "--wait", "--wait-timeout", "25m")
    fetch(url, g)
    print("model", i, g)


def bind(i):
    orig = os.path.join(SRC, i + "_quaternius.fbx")
    if not os.path.exists(orig):   # keep the original rig and clips: every rebind starts from it
        import shutil
        shutil.copy(os.path.join(PEOPLE, i + ".fbx"), orig)
    r = subprocess.run(["blender", "-b", "--factory-startup", "-P", os.path.join(ROOT, "Tools", "blender", "pet_rebind.py"), "--",
                        orig, os.path.join(SRC, i + ".glb"), os.path.join(PEOPLE, i + ".fbx"), os.path.join(PEOPLE, i + "_albedo.png"),
                        os.path.join(SRC, i + "_check.png")], capture_output=True, text=True)
    print("\n".join(l for l in (r.stdout + r.stderr).splitlines() if l.startswith("[pet]") or "Error" in l or "Traceback" in l)[-4000:])


if __name__ == "__main__":
    os.makedirs(SRC, exist_ok=True)
    cmd, ids = sys.argv[1], sys.argv[2:] or list(PETS)
    for i in ids:
        {"concept": concept, "model": model, "bind": bind}[cmd](i)
