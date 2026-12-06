"""Draw the parts-library menu icons into app/data/library_icons (skips icons already drawn).

    cd backend; $env:PYTHONPATH = "."; .venv\\Scripts\\python.exe tools\\render_icons.py [--force] [kind ...]

Set ICON_JOBS (default 2) for parallel builds; more than ~3 OCP builds at once can exhaust memory.
"""
import os
import sys
import time
from concurrent.futures import ThreadPoolExecutor

from app import icons
from app.components import CATALOG, HIDDEN


def draw(kind, force):
    started = time.time()
    if icons.cached(kind).exists() and not force:
        return kind, "cached", 0.0
    try:
        icons.icon_for(kind, refresh=True)
        return kind, "ok", time.time() - started
    except Exception as exc:  # report and carry on with the rest
        return kind, "FAIL " + str(exc).strip().splitlines()[-1][:200], time.time() - started


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    force = "--force" in sys.argv
    kinds = args or [k for k in CATALOG if k not in HIDDEN]
    with ThreadPoolExecutor(int(os.environ.get("ICON_JOBS", "2"))) as pool:
        results = list(pool.map(lambda k: draw(k, force), kinds))
    for kind, status, seconds in results:
        if status != "cached":
            print(f"{status[:4]:4s} {kind:34s} {seconds:5.1f}s {status[5:]}")
    failed = [r for r in results if r[1].startswith("FAIL")]
    print(f"{len(kinds)} icons, {sum(r[1] == 'ok' for r in results)} drawn, {len(failed)} failed")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
