"""Small bounded background queue; results persist under ignored output/."""
import json
import logging
import threading
import uuid
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from fastapi import HTTPException

ROOT = Path(__file__).resolve().parent.parent / "output" / "jobs"
POOL = ThreadPoolExecutor(max_workers=2, thread_name_prefix="engineering")
SLOTS = threading.BoundedSemaphore(6)
LOCK = threading.RLock()
log = logging.getLogger(__name__)


def path(job_id):
    if len(job_id) != 32 or any(c not in "0123456789abcdef" for c in job_id):
        raise HTTPException(404, "Unknown job")
    return ROOT / f"{job_id}.json"


def save(job):
    ROOT.mkdir(parents=True, exist_ok=True)
    with LOCK:
        target = path(job["job_id"])
        temporary = target.with_suffix(".tmp")
        temporary.write_text(json.dumps(job, allow_nan=False), encoding="utf-8")
        temporary.replace(target)


def get(job_id):
    with LOCK:
        target = path(job_id)
        if not target.exists():
            raise HTTPException(404, "Unknown job")
        job = json.loads(target.read_text(encoding="utf-8"))
    # A stopped process cannot resume a numeric job from the previous run.
    if job["status"] in ("queued", "running") and job_id not in ACTIVE:
        job.update(status="failed", error="Server restarted; resubmit this analysis")
    return job


ACTIVE = set()


def submit(kind, revision, function, input_data=None):
    if not SLOTS.acquire(blocking=False):
        raise HTTPException(429, "Analysis queue full; wait for a running job")
    job = dict(job_id=uuid.uuid4().hex, kind=kind, revision=revision, status="queued", error="", result=None)
    ACTIVE.add(job["job_id"])
    try:
        if input_data is not None:
            ROOT.mkdir(parents=True,exist_ok=True)
            (ROOT / f"{job['job_id']}-input.json").write_text(json.dumps(input_data,allow_nan=False),encoding="utf-8")
        save(job)
    except Exception:
        ACTIVE.discard(job["job_id"]); SLOTS.release()
        raise

    def run():
        try:
            job["status"] = "running"; save(job)
            job["result"] = function()
            job["status"] = "completed"
        except Exception as exc:
            log.exception("Job %s failed", job["job_id"])
            job.update(status="failed", error=str(exc)[:600])
        finally:
            try:
                save(job)
            finally:
                ACTIVE.discard(job["job_id"]); SLOTS.release()
    POOL.submit(run)
    return {k: job[k] for k in ("job_id", "kind", "revision", "status")}
