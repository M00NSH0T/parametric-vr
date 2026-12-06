"""Regenerate ``app/library_standard_data.py`` from the ISO / ASME / DIN tables shipped in
bd_warehouse, so the API can list standard sizes without loading the CAD kernel.

    cd backend; $env:PYTHONPATH = "."; .venv\\Scripts\\python.exe tools\\gen_standard_tables.py
"""
import importlib.metadata
import pprint
from pathlib import Path

from bd_warehouse import bearing, fastener

COMMON_INCH = {"#2-56", "#4-40", "#6-32", "#8-32", "#10-24", "#10-32", "1/4-20", "1/4-28", "5/16-18", "3/8-16", "1/2-13",
               "#2", "#4", "#6", "#8", "#10", "1/4", "5/16", "3/8", "1/2"}


def nominal(size: str) -> float:
    """Nominal thread diameter in mm of a size string (M3-0.5, #4-40, 1/4-20, M3, #10)."""
    head = size.split("-")[0]
    if head.startswith("M"):
        return float(head[1:])
    if head.startswith("#"):
        return round((0.060 + 0.013 * int(head[1:])) * 25.4, 3)
    whole = 0
    if " " in head:  # mixed number, e.g. "1 1/4"
        first, head = head.split(" ", 1)
        whole = int(first)
    if "/" in head:
        a, b = head.split("/")
        return round((whole + int(a) / int(b)) * 25.4, 3)
    return round((whole + float(head)) * 25.4, 3)


def keep(size: str) -> bool:
    d = nominal(size)
    if size.startswith("M"):
        return 1.6 <= d <= 24
    return size in COMMON_INCH


def table(cls):
    out = {}
    for kind in sorted(cls.types()):
        sizes = sorted({s for s in cls.sizes(kind) if keep(s)}, key=lambda s: (nominal(s), s))
        # one entry per nominal diameter (the coarse pitch, listed first by bd_warehouse)
        seen, rows = set(), []
        for s in sizes:
            if nominal(s) not in seen:
                seen.add(nominal(s))
                rows.append((s, nominal(s)))
        if rows:
            out[kind] = rows
    return out


FASTENERS = ["SocketHeadCapScrew", "ButtonHeadScrew", "ButtonHeadWithCollarScrew", "CounterSunkScrew", "HexHeadScrew", "HexHeadWithFlangeScrew",
             "PanHeadScrew", "PanHeadWithCollarScrew", "CheeseHeadScrew", "LowProfileScrew", "RaisedCheeseHeadScrew", "RaisedCounterSunkOvalHeadScrew",
             "SetScrew", "HexNut", "HexNutWithFlange", "DomedCapNut", "SquareNut", "UnchamferedHexagonNut",
             "PlainWasher", "ChamferedWasher", "CheeseHeadWasher", "InternalToothLockWasher"]
BEARINGS = ["SingleRowDeepGrooveBallBearing", "SingleRowCappedDeepGrooveBallBearing", "SingleRowAngularContactBallBearing",
            "SingleRowCylindricalRollerBearing", "SingleRowTaperedRollerBearing"]


def main():
    data = {"FASTENERS": {name: table(getattr(fastener, name)) for name in FASTENERS}}
    inserts = {}
    for kind in sorted(fastener.HeatSetNut.types()):
        rows = []
        for s in sorted(fastener.HeatSetNut.sizes(kind), key=lambda s: (nominal(s), s)):
            box = fastener.HeatSetNut(s, kind, simple=True).bounding_box()
            rows.append((s, nominal(s), round(box.size.Z, 2), round(box.size.X, 2)))
        inserts[kind] = rows
    data["HEAT_SET"] = inserts
    bearings = {}
    for name in BEARINGS:
        cls = getattr(bearing, name)
        rows = []
        for kind in sorted(cls.types()):
            for s in cls.sizes(kind):
                bore, od, width = (float(v) for v in s[1:].split("-"))
                rows.append((kind, s, bore, od, width))
        bearings[name] = sorted(rows, key=lambda r: (r[2], r[3], r[4]))
    data["BEARINGS"] = bearings
    version = importlib.metadata.version("bd_warehouse")
    text = f'"""Standard size tables extracted from bd_warehouse {version} by tools/gen_standard_tables.py. Do not edit."""\n'
    for name, value in data.items():
        text += f"\n{name} = " + pprint.pformat(value, width=140, sort_dicts=True) + "\n"
    target = Path(__file__).resolve().parent.parent / "app" / "library_standard_data.py"
    target.write_text(text, encoding="utf-8")
    print("wrote", target, sum(len(r) for t in data["FASTENERS"].values() for r in t.values()), "fastener sizes,",
          sum(len(r) for r in data["HEAT_SET"].values()), "inserts,", sum(len(r) for r in data["BEARINGS"].values()), "bearings")


if __name__ == "__main__":
    main()
