"""Subprocess entry point: executes one model-build job.

Reads a job JSON (code path, parameter values, output paths), imports the
generated module, builds the part and exports GLB (always) plus optional
STEP / STL. Runs isolated from the API server so bad code can only kill
this process.
"""
import importlib.util
import json
import sys


def main() -> int:
    job = json.loads(open(sys.argv[1], encoding="utf-8").read())

    spec = importlib.util.spec_from_file_location("generated_model", job["code_path"])
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)

    params = getattr(module, "PARAMS", [])
    if not isinstance(params, list):
        raise TypeError("PARAMS must be a list of dicts")

    values = {p["name"]: float(p["value"]) for p in params}
    values.update({k: float(v) for k, v in job.get("values", {}).items()})

    # keep schema in sync with the values actually used
    for p in params:
        if p["name"] in values:
            p["value"] = values[p["name"]]

    part = module.build(values)
    if part is None:
        raise ValueError("build(params) returned None")

    from build123d import Unit, export_gltf, export_step, export_stl

    if hasattr(part, "part"):  # tolerate builder-mode objects
        part = part.part

    export_gltf(part, job["glb_path"], unit=Unit.MM, binary=True,
                linear_deflection=0.05, angular_deflection=0.2)
    if job.get("step_path"):
        export_step(part, job["step_path"])
    if job.get("stl_path"):
        export_stl(part, job["stl_path"])

    with open(job["result_path"], "w", encoding="utf-8") as fh:
        json.dump({"params": params}, fh)
    return 0


if __name__ == "__main__":
    sys.exit(main())
