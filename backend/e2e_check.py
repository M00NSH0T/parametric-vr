"""Live end-to-end smoke test against a running server, simulating the exact
request sequence the headset app makes: health check, prompt generation,
parameter regeneration, STEP + STL export. Run: uv run python e2e_check.py"""
import base64
import json
import sys
import urllib.request

import os

# Pass the backend URL as the first argument or PVR_BACKEND_URL; the project
# backend on this PC normally runs on port 8001 (see run.ps1).
BASE = (sys.argv[1] if len(sys.argv) > 1 else
        os.environ.get("PVR_BACKEND_URL", "http://127.0.0.1:8001")).rstrip("/")


def call(method: str, path: str, body: dict | None = None) -> tuple[int, bytes]:
    req = urllib.request.Request(BASE + path, method=method)
    data = None
    if body is not None:
        data = json.dumps(body).encode()
        req.add_header("Content-Type", "application/json")
    with urllib.request.urlopen(req, data=data, timeout=120) as resp:
        return resp.status, resp.read()


def main() -> int:
    status, body = call("GET", "/health")
    assert status == 200, "health failed"
    print("health:", body.decode())

    # 1. the request VoiceInput/prompt box sends
    status, body = call("POST", "/generate", {"prompt": "make a 3/4 inch socket wrench"})
    assert status == 200, body[:500]
    model = json.loads(body)
    glb = base64.b64decode(model["glb_b64"])
    assert glb[:4] == b"glTF"
    drive = next(p for p in model["parameters"] if p["name"] == "drive_size")
    print(f"generate: {model['name']} ({len(glb):,} byte GLB), "
          f"drive_size={drive['value']}{drive['unit']}, "
          f"{len(model['parameters'])} parameters")
    assert drive["value"] == 0.75

    # 2. the request a parameter-slider drag sends
    status, body = call("POST", f"/models/{model['model_id']}/regenerate",
                        {"values": {"drive_size": 0.5}})
    assert status == 200, body[:500]
    model2 = json.loads(body)
    drive2 = next(p for p in model2["parameters"] if p["name"] == "drive_size")
    print(f"regenerate: drive_size now {drive2['value']}{drive2['unit']}, "
          f"geometry changed: {model2['glb_b64'] != model['glb_b64']}")
    assert drive2["value"] == 0.5 and model2["glb_b64"] != model["glb_b64"]

    # 3. the requests the export buttons send
    status, step = call("GET", f"/models/{model['model_id']}/export?format=step")
    assert status == 200 and b"ISO-10303-21" in step[:100]
    print(f"export step: {len(step):,} bytes, valid ISO-10303 header")

    status, stl = call("GET", f"/models/{model['model_id']}/export?format=stl")
    assert status == 200 and len(stl) > 500
    print(f"export stl: {len(stl):,} bytes")

    print("\nE2E OK — full generate/regenerate/export loop works")
    return 0


if __name__ == "__main__":
    sys.exit(main())
