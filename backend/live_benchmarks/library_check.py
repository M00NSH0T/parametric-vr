"""Build every family in a parts-library module (default size plus its first and last
standard size presets) through the real sandbox and report failures and build times.

    backend\\.venv\\Scripts\\python.exe live_benchmarks\\library_check.py library_gears [kind ...]

Run from ``backend`` with PYTHONPATH set to ``backend``. Exit code 1 if any build fails.
"""
import importlib
import os
import sys
import time
from concurrent.futures import ThreadPoolExecutor

from app import components
from app.executor import run_model_code, ExecutionError


def check(kind, values, label):
    started = time.time()
    try:
        code, _ = components.source(kind, values)
        result = run_model_code(code, None)
        return kind, label, True, time.time() - started, f"{len(result.glb) // 1024} KB"
    except (ValueError, ExecutionError) as exc:
        return kind, label, False, time.time() - started, str(exc).strip().splitlines()[-1][:300]


def main():
    module = importlib.import_module("app." + sys.argv[1])
    kinds = sys.argv[2:] or list(module.CATALOG)
    jobs = []
    for kind in kinds:
        spec = components.CATALOG[kind]
        jobs.append((kind, {}, "default"))
        sizes = spec.get("sizes", [])
        for label, values in sizes[:1] + sizes[-1:] if len(sizes) > 1 else sizes:
            jobs.append((kind, values, label))
    with ThreadPoolExecutor(int(os.environ.get("LIBRARY_CHECK_JOBS", "3"))) as pool:
        results = list(pool.map(lambda job: check(*job), jobs))
    failed = [r for r in results if not r[2]]
    for kind, label, ok, seconds, detail in results:
        print(f"{'ok  ' if ok else 'FAIL'} {kind:32s} {label[:28]:28s} {seconds:5.1f}s  {detail}")
    slow = [r for r in results if r[3] > 15]
    print(f"\n{len(module.CATALOG)} families, {len(results)} builds, {len(failed)} failed, {len(slow)} over 15 s")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
