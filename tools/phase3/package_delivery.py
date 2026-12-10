"""Package an existing successful build and encode its real scripted capture.

Encoding requires imageio-ffmpeg (pip install imageio-ffmpeg). No synthetic game footage.
Run after Phase3Audit --phase3-audit demo has written complete.txt.
"""
import csv
import argparse
import hashlib
import json
import shutil
import subprocess
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / "CargoSquad/Builds/Phase3"
RAW = ROOT / "CargoSquad/ValidationResults/Phase3"
parser = argparse.ArgumentParser()
parser.add_argument("--capture-folder", type=Path, default=RAW / "demo")
args = parser.parse_args()
CAPTURE = args.capture_folder.resolve()
BASE.mkdir(parents=True, exist_ok=True)

summary = json.loads((RAW / "build-summary.json").read_text(encoding="utf-8-sig"))
assert summary["result"] == "Succeeded", "No successful build to package"
assert (BASE / "Windows/CargoSquad.exe").is_file()

if (CAPTURE / "frames.csv").exists():
    assert (CAPTURE / "complete.txt").exists(), "Capture incomplete"
    assert not (CAPTURE / "errors.txt").read_text(encoding="utf-8-sig").strip(), "Runtime errors in capture"
    assert "FAIL " not in (CAPTURE / "checks.txt").read_text(encoding="utf-8-sig"), "Capture QA check failed"
    rows = list(csv.reader((CAPTURE / "frames.csv").open(encoding="utf-8-sig")))
    concat = []
    for i, (time, name, stage) in enumerate(rows):
        concat += [f"file 'frames/{name}'", f"duration {max(.02,float(rows[i+1][0])-float(time)) if i+1<len(rows) else .1:.4f}"]
    concat.append(f"file 'frames/{rows[-1][1]}'")
    (CAPTURE / "frames-concat.txt").write_text("\n".join(concat), encoding="utf-8")
    def stamp(t):
        ms = round(t * 1000)
        return f"{ms//3600000:02}:{ms//60000%60:02}:{ms//1000%60:02},{ms%1000:03}"
    cues = []
    origin = float(rows[0][0])
    for i, row in enumerate(rows):
        if i and row[2] == rows[i-1][2]:
            continue
        end = next((float(r[0]) for r in rows[i+1:] if r[2] != row[2]), float(rows[-1][0]) + .1)
        cues.append(f"{len(cues)+1}\n{stamp(float(row[0])-origin)} --> {stamp(end-origin)}\nCARGO SQUAD | Release-candidate capture\n{row[2]}\nScripted QA; repositioned between sequences\n")
    (CAPTURE / "demo.srt").write_text("\n".join(cues), encoding="utf-8")
    import imageio_ffmpeg
    command = [imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-hide_banner", "-loglevel", "warning",
               "-f", "concat", "-safe", "0", "-i", "frames-concat.txt"]
    audio = CAPTURE / "demo-audio.wav"
    if audio.exists():
        command += ["-i", audio.name]
    hardware = json.loads((CAPTURE / "hardware.json").read_text(encoding="utf-8-sig"))
    orientation = "vflip," if hardware.get("captureNeedsVFlip", hardware.get("graphicsAPI") in ("Direct3D11", "Direct3D12")) else ""
    caption = "drawtext=fontfile='C\\:/Windows/Fonts/arial.ttf':text='CARGO SQUAD | Scripted RC capture - repositioned between sequences':fontsize=16:fontcolor=white:x=(w-text_w)/2:y=8"
    command += ["-vf", orientation + "pad=iw:ih+32:0:32:color=0x08131c," + caption,
                "-r", "24", "-c:v", "libx264", "-preset", "medium", "-crf", "21", "-pix_fmt", "yuv420p"]
    if audio.exists():
        command += ["-c:a", "aac", "-b:a", "160k", "-af", "apad"]
    command += ["-t", str(float(rows[-1][0]) - origin + .1)]
    command += ["-movflags", "+faststart", str(BASE / "CargoSquad-Phase3-Fallback.mp4")]
    subprocess.run(command, cwd=CAPTURE, check=True)

readme = BASE / "Windows/READ-ME-FIRST.txt"
readme.write_text("Cargo Squad - Phase 3 Windows RC\n\nExtract all files together, then launch CargoSquad.exe.\n"
    "WASD move; mouse aim; LMB fire; Shift sprint; E interact/cargo; Q ability; R reload.\n"
    "4/5/6 healing/armor/ammo; Esc settings. Controller: L1 ability, Triangle reload.\n"
    "Walk into a holographic head in the bunker to deploy. Follow P to cargo and H to extraction.\n"
    "Keep CargoSquad_Data and DLLs beside the executable. Saves are local per user.\n"
    "Team: Abdulaziz Alwarthan 202160310 / Ali Aloryd 202322750 / Omar Alshehri 202177130.\n",
    encoding="utf-8")

# Retain redistribution notices with the executable, not only in the source checkout.
licenses = BASE / "Windows/ThirdPartyNotices"
for path in (ROOT / "CargoSquad/Assets/_CargoSquad/Audio/Licenses").glob("*.txt"):
    licenses.mkdir(parents=True, exist_ok=True)
    shutil.copy2(path, licenses / path.name)
for folder in (ROOT / "ArtSource/Enemies").glob("*CC0*"):
    for path in folder.glob("*"):
        if path.name.startswith(("LICENSE", "PROVENANCE")):
            target = licenses / folder.name / path.name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, target)

archive = BASE / "CargoSquad-Phase3-Windows-RC.zip"
with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as delivery:
    for path in sorted((BASE / "Windows").rglob("*")):
        if path.is_file() and not any("ButDontShip" in part or "DoNotShip" in part for part in path.parts):
            delivery.write(path, path.relative_to(BASE / "Windows"))

artifacts = [archive, BASE / "CargoSquad-Phase3-Fallback.mp4"]
checksums = []
for path in artifacts:
    if path.exists():
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        checksums.append(f"{digest}  {path.name}")
(BASE / "SHA256SUMS.txt").write_text("\n".join(checksums) + "\n", encoding="utf-8")
print("\n".join(checksums))
