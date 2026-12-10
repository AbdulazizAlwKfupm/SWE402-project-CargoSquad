"""Summarize actual Unity results and standalone CSV; never synthesize successful tests.

Run from any directory: python tools/phase3/collect_evidence.py
Raw machine-local logs/builds remain ignored; compact evidence is copied into docs.
"""
import csv
import json
import math
import shutil
import statistics
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RAW = ROOT / "CargoSquad/ValidationResults/Phase3"
OUT = ROOT / "docs/phase3/evidence"
OUT.mkdir(parents=True, exist_ok=True)

tests = {}
latest = {}
for path in sorted(RAW.glob("*.xml")):
    result = ET.parse(path).getroot()
    tests[path.stem] = {key: result.get(key) for key in ("total", "passed", "failed", "skipped", "duration", "result")}
    tests[path.stem]["failures"] = [
        {"test": test.get("fullname"), "message": test.findtext("failure/message")}
        for test in result.findall('.//test-case[@result="Failed"]')
    ]
(OUT / "test_summary.json").write_text(json.dumps(tests, indent=2), encoding="utf-8")
for name in ("production", "input-route-rerun", "release-fixes", "navy-final"):
    path = RAW / (name + ".xml")
    if path.exists():
        for case in ET.parse(path).findall(".//test-case"):
            latest[case.get("fullname")] = {"result": case.get("result"), "run": name}
(OUT / "production_latest_cases.json").write_text(json.dumps({
    "interpretation": "Latest result per unique production case across the named baseline and targeted reruns; not a single all-green full-suite run.",
    "unique": len(latest), "passed": sum(v["result"] == "Passed" for v in latest.values()),
    "failed": sum(v["result"] == "Failed" for v in latest.values()), "cases": latest
}, indent=2), encoding="utf-8")

all_stats = {}
for folder in sorted(RAW.glob("standalone*")):
    profile = folder / "frames-profile.csv"
    if not profile.exists():
        continue
    rows = list(csv.DictReader(profile.open(encoding="utf-8-sig")))
    stages = {}
    for stage in sorted({r["stage"] for r in rows}):
        data = [r for r in rows if r["stage"] == stage]
        times = sorted(float(r["frame_ms"]) for r in data)
        pct = lambda fraction: times[min(len(times) - 1, math.ceil(len(times) * fraction) - 1)]
        numeric = lambda key: [float(r[key]) for r in data if r[key] != "n/a" and float(r[key]) >= 0]
        stages[stage] = {
            "samples": len(times), "sample_seconds": sum(times) / 1000,
            "mean_ms": statistics.mean(times), "p50_ms": pct(.5), "p95_ms": pct(.95), "p99_ms": pct(.99),
            "fps_equivalent": 1000 / statistics.mean(times),
            "frames_over_16_67ms_percent": 100 * sum(t > 16.67 for t in times) / len(times),
            "main_thread_mean_ms": statistics.mean(numeric("main_thread_ms")) if numeric("main_thread_ms") else None,
            "render_thread_mean_ms": statistics.mean(numeric("render_thread_ms")) if numeric("render_thread_ms") else None,
            "gc_bytes_mean": statistics.mean(numeric("gc_bytes")) if numeric("gc_bytes") else None,
        }
    all_stats[folder.name] = stages
    for name in ("hardware.json", "scenario.json", "frames-profile.csv", "checks.txt", "errors.txt", "profile-scene.png"):
        source = folder / name
        if source.exists():
            shutil.copy2(source, OUT / (folder.name + "-" + name))

(OUT / "performance_summary.json").write_text(json.dumps(all_stats, indent=2), encoding="utf-8")
if all_stats:
    # Repository-native vector figure, directly derived from raw frame-time distributions.
    lines = ['<svg xmlns="http://www.w3.org/2000/svg" width="1100" height="600" viewBox="0 0 1100 600">',
             '<rect width="1100" height="600" fill="#0c1720"/>',
             '<g fill="#e8f2f5" font-family="Segoe UI,Arial,sans-serif">',
             '<text x="36" y="45" font-size="25">Cargo Squad — standalone frame-time evidence</text>',
             '<text x="36" y="74" font-size="15">Uncapped release build · lower is better · raw CSV and hardware alongside this figure</text>']
    y = 120
    entries = [(run, stage, values) for run, stages in all_stats.items() for stage, values in stages.items()]
    scale = 600 / max(25, max(v["p95_ms"] for _, _, v in entries))
    for run, stage, values in entries:
        lines.append(f'<text x="36" y="{y}" font-size="15">{run} / {stage} ({values["samples"]} frames)</text>')
        for offset, key, color in [(9, "mean_ms", "#40c5ae"), (30, "p95_ms", "#f3b64e")]:
            width = values[key] * scale
            lines.append(f'<rect x="36" y="{y+offset}" width="{width:.1f}" height="16" fill="{color}"/>')
            lines.append(f'<text x="{46+width:.1f}" y="{y+offset+13}" font-size="14">{key}: {values[key]:.2f} ms</text>')
        y += 100
    lines += [f'<text x="36" y="{min(y+25,565)}" font-size="15">60 FPS budget = 16.67 ms. A mean below budget does not certify stable 60 FPS.</text>', '</g></svg>']
    (OUT / "standalone-performance.svg").write_text("\n".join(lines), encoding="utf-8")

build = RAW / "build-summary.json"
if build.exists():
    shutil.copy2(build, OUT / build.name)
print(json.dumps({"tests": tests, "performance": all_stats}, indent=2))
