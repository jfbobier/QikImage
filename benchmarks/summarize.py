"""Check QikImage benchmark logs and print the tables used in docs/benchmarks.md."""

import argparse
import csv
import math
from pathlib import Path
from statistics import median

RESULTS = Path(__file__).resolve().parent / "results"
VIEWERS = ("IrfanView 4.76", "QikImage 0.4 CPU", "QikImage 0.4 hybrid")


def check(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def values(rows, field):
    return [float(r[field]) for r in rows]


def browsing(root, width, height):
    print("| Format | Pause (ms) | Viewer | Median (ms) | P90 (ms) | Working set (MiB) |")
    print("| --- | ---: | --- | ---: | ---: | ---: |")
    for kind in ("JPEG", "HEIC"):
        records = read(root / f"space4-{kind}.csv")
        check(len(records) == 192, f"Incomplete {kind} series")
        for pause in ("0", "350"):
            for viewer in VIEWERS:
                group = [r for r in records if r["viewer"] == viewer and r["pause_ms"] == pause]
                check(len(group) == 32, f"Unexpected count for {kind} {pause} {viewer}")
                for run in ("1", "2"):
                    rows = [r for r in group if r["pass"] == run]
                    check(len(rows) == 16, f"Missing transitions in pass {run}")
                    for i, r in enumerate(rows, 1):
                        label = f"{kind} {viewer}, gap {pause}, pass {run}, press {i}"
                        check(r["format"] == kind and int(r["frame"]) == i, label)
                        check((int(r["width"]), int(r["height"])) == (width, height), label)
                        check(int(r["marker"]) == 1 + i % 6, label)
                        check(int(r["included"]) == int(i > 2), label)
                        check(0 < float(r["latency_ms"]) < 15000, label)
                        before, after = int(r["gpu_before"]), int(r["gpu_after"])
                        if viewer == VIEWERS[2]:
                            check(after > before > 0, f"Missing hardware paint at {label}")
                        else:
                            check(before == after == 0, f"Unexpected GPU counter at {label}")
                measured = [r for r in group if r["included"] == "1"]
                times = sorted(values(measured, "latency_ms"))
                check(len(times) == 28, "Unexpected number of measured transitions")
                p90 = times[math.ceil(len(times) * 0.9) - 1]
                memory = median(values(measured, "working_mib"))
                print(f"| {kind} | {pause} | {viewer} | {median(times):.1f} | {p90:.1f} | {memory:.1f} |")


def launches(path, cases, viewers, rounds):
    records = read(path)
    check(len(records) == len(cases) * len(viewers) * rounds, f"Unexpected row count in {path}")
    print(f"\n{path.name} — median time to image (ms), {rounds} launches per cell")
    print("| File | " + " | ".join(viewers) + " |")
    print("| --- |" + " ---: |" * len(viewers))
    for case in cases:
        times = []
        for viewer in viewers:
            group = [r for r in records if r["case"] == case and r["viewer"] == viewer]
            label = f"{path.name} {case} {viewer}"
            check(sorted(int(r["round"]) for r in group) == list(range(1, rounds + 1)), label)
            for r in group:
                check(r["confirmed"] == "1", label)
                check(0 < float(r["created_ms"]) <= float(r["visible_ms"]) <= float(r["frame_ms"]), label)
                check(int(r["red"]) > 165 and max(int(r["green"]), int(r["blue"])) < 90, label)
                if viewer.startswith("QikImage"):
                    check((r["width"], r["height"]) == ("1010", "609"), label)
            times.append(f'{median(values(group, "frame_ms")):.1f}')
        print(f"| {case} | " + " | ".join(times) + " |")


def history():
    root = RESULTS / "history"
    launches(root / "final-repeat.csv", ("small-jpeg", "large-jpeg", "small-heic", "large-heic"),
             (VIEWERS[0], "QikImage 0.2.0", "QikImage 0.3.0"), 12)
    png = ("small", "flat", "photo", "alpha")
    launches(root / "png-repeat.csv", png,
             (VIEWERS[0], "QikImage 4.8", "QikImage 11", "QikImage 11 R2R"), 12)
    launches(root / "box-repeat.csv", png + ("jpeg",),
             ("QikImage 4.8", "QikImage 11", "WIC + PictureBox", "Bitmap + PictureBox"), 12)
    trials = read(root / "interop-repeat.csv")
    paints = read(root / "repaint.csv")
    print("\n.NET 11 prototype — median times and working set")
    for renderer, mode in (("GDI", "cpu"), ("GPU", "gpu")):
        group = [r for r in trials if r["viewer"] == renderer]
        check(len(group) == 6 and all(r["confirmed"] == "1" for r in group), renderer)
        redraws = []
        for trial in group:
            draws = [r for r in paints if r["pid"] == trial["pid"]]
            check(len(draws) == 11 and len({r["height"] for r in draws}) == 11, trial["pid"])
            check(all(r["path"] == mode and r["passed"] == "1" for r in draws), trial["pid"])
            redraws.extend(values(draws[1:], "paint_ms"))
        print(f'{renderer}   launch {median(values(group, "frame_ms")):.2f} ms'
              f'   redraw {median(redraws):.2f} ms   {median(values(group, "working_mib")):.1f} MiB')


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", nargs="?", type=Path, default=RESULTS / "0.4.0",
                        help="folder containing both browsing CSVs and the startup subfolder")
    parser.add_argument("--width", type=int, default=1920)
    parser.add_argument("--height", type=int, default=1200)
    parser.add_argument("--history", action="store_true", help="also summarize the archived experiments")
    args = parser.parse_args()
    browsing(args.folder, args.width, args.height)
    launches(args.folder / "startup/v4-repeat.csv", ("small-jpeg", "large-jpeg", "large-heic"),
             ("QikImage 0.3.0", "QikImage 0.4.0"), 6)
    if args.history:
        history()
