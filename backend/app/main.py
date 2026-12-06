"""Parametric VR backend: AI text-to-CAD, parametric regeneration, voice
transcription and STEP/STL export around the build123d (OpenCascade) kernel."""
from __future__ import annotations

import base64
import io
import logging
import os
import re
import tempfile
from contextlib import asynccontextmanager
from pathlib import Path

from dotenv import load_dotenv
from fastapi import FastAPI, HTTPException, Request
from fastapi.responses import Response
from starlette.concurrency import run_in_threadpool

from . import feature_assistant, llm, store, templates
from .executor import ExecutionError, run_model_code
from .features import FeatureModelRequest, model_source
from .schemas import (GenerateRequest, ModelResponse, ParameterDef,
                      RegenerateRequest, TranscribeResponse)
from .step_import import MAX_STEP_BYTES, step_to_glb
from .analysis import AnalysisRequest, solve_fea, solve_cfd
from . import jobs, acquisition, robotics, hardware, cad_operations, runtime_control, components, gearing
from .mcp_server import mcp, http_app as mcp_http_app
from .local_cad import LocalCadRequest, source as local_cad_source

load_dotenv(Path(__file__).resolve().parent.parent / ".env")

log = logging.getLogger("parametric-vr")
logging.basicConfig(level=logging.INFO)

@asynccontextmanager
async def lifespan(app):
    async with mcp.session_manager.run():
        yield

app = FastAPI(title="Parametric VR Backend", version="0.1.0",lifespan=lifespan)
app.include_router(acquisition.router)
app.include_router(robotics.router)
app.include_router(hardware.router)
app.include_router(cad_operations.router)
app.include_router(runtime_control.router)
app.include_router(components.router)
app.include_router(gearing.router)
from . import drawings; app.include_router(drawings.router)
app.mount('/mcp',mcp_http_app)
CAD_PART_PREFIX = re.compile(r"^cad part\b[\s,:.!—–-]*", re.IGNORECASE)


@app.get("/capabilities")
def capabilities():
    return dict(analysis=["linear_static_voxel_fea", "laminar_external_voxel_cfd"],
                image_identification=bool(os.getenv("OPENAI_API_KEY")),
                catalog="Sketchfab", catalog_download=bool(os.getenv("SKETCHFAB_TOKEN")),
                reconstruction=bool(os.getenv("MESHY_API_KEY")))


@app.post("/analysis", status_code=202)
def analyze(req: AnalysisRequest):
    return jobs.submit(req.kind, req.revision, lambda: solve_fea(req) if req.kind == "fea" else solve_cfd(req),req.model_dump())


@app.get("/jobs/{job_id}")
def analysis_job(job_id: str):
    return jobs.get(job_id)


@app.get("/jobs/{job_id}/input")
def analysis_input(job_id: str):
    import json
    target=jobs.path(job_id).with_name(job_id+"-input.json")
    if not target.exists():
        raise HTTPException(404,"No saved analysis input for this job")
    return json.loads(target.read_text(encoding="utf-8"))


@app.post("/models/{model_id}/clone")
def clone_model(model_id: str, req: RegenerateRequest):
    loaded = store.load(model_id)
    if loaded is None:
        raise HTTPException(404, "Unknown model id")
    name, code, params = loaded
    values = {p["name"]: p["value"] for p in params} | req.values
    try:
        result = run_model_code(code, values)
    except ExecutionError as exc:
        raise HTTPException(422, "Could not duplicate this CAD model") from exc
    new_id = store.save(name, code, result.params)
    return ModelResponse(model_id=new_id, name=name, parameters=[ParameterDef(**p) for p in result.params],
                         glb_b64=base64.b64encode(result.glb).decode())


@app.post("/models/local", status_code=201)
def materialize_local(req: LocalCadRequest):
    try:
        code=local_cad_source(req)
        result=run_model_code(code, req.values)
    except (ValueError, ExecutionError) as exc:
        raise HTTPException(422, "Could not build this local template as a CAD solid: "+str(exc)[-300:]) from exc
    name=req.template.replace("_", " ")
    model_id=store.save(name,code,result.params)
    return ModelResponse(model_id=model_id,name=name,parameters=[ParameterDef(**p) for p in result.params],
                         glb_b64=base64.b64encode(result.glb).decode())


@app.get("/health")
def health() -> dict:
    return {
        "status": "ok",
        "llm": llm.llm_available(),
        "templates": [name for _, name, _ in templates._TEMPLATES],
    }


@app.post("/generate", response_model=ModelResponse)
def generate(req: GenerateRequest) -> ModelResponse:
    prompt = req.prompt.strip()
    log.info("generate: %r", prompt)

    if match := CAD_PART_PREFIX.match(prompt):
        description = prompt[match.end():]
        if not description:
            raise HTTPException(422, "Describe the CAD part after saying ‘CAD part’.")
        try:
            feature_request = feature_assistant.interpret_description(description)
        except feature_assistant.AssistantConfigurationError as exc:
            raise HTTPException(503, str(exc)) from exc
        except feature_assistant.AssistantResponseError as exc:
            raise HTTPException(422, str(exc)) from exc
        return create_feature_model(feature_request)

    canned = templates.match_template(prompt)
    code = None
    name = prompt[:40]

    if canned is not None:
        name, code = canned
        values = {}
        # honor "3/4 inch ..." style prompts for the primary inch parameter
        inches = templates.extract_inches(prompt)
        if inches is not None and name == "socket wrench":
            values["drive_size"] = inches
        try:
            result = run_model_code(code, values=values)
        except ExecutionError as exc:
            raise HTTPException(500, f"Template execution failed: {exc}") from exc
    else:
        if not llm.llm_available():
            raise HTTPException(
                422,
                "No canned template matches and no LLM API key is configured. "
                "Set ANTHROPIC_API_KEY or OPENAI_API_KEY in backend/.env, or try: "
                + ", ".join(name for _, name, _ in templates._TEMPLATES),
            )
        try:
            code, result = llm.generate_model_code(prompt)
        except ExecutionError as exc:
            raise HTTPException(500, f"AI generation failed: {exc}") from exc

    model_id = store.save(name, code, result.params)
    return ModelResponse(
        model_id=model_id,
        name=name,
        parameters=[ParameterDef(**p) for p in result.params],
        glb_b64=base64.b64encode(result.glb).decode("ascii"),
    )


@app.post("/models/features", response_model=ModelResponse, status_code=201)
def create_feature_model(req: FeatureModelRequest) -> ModelResponse:
    code = model_source(req)
    try:
        result = run_model_code(code, values=None)
    except ExecutionError as exc:
        log.warning("Feature model failed: %s", exc)
        last_line = str(exc).strip().splitlines()[-1]
        detail = "The CAD kernel could not build the requested features."
        if last_line.startswith("ValueError: "):
            detail = last_line.removeprefix("ValueError: ")
        raise HTTPException(422, detail) from exc

    model_id = store.save(req.name, code, result.params)
    return ModelResponse(
        model_id=model_id,
        name=req.name,
        parameters=[ParameterDef(**p) for p in result.params],
        glb_b64=base64.b64encode(result.glb).decode("ascii"),
    )


@app.post("/models/{model_id}/regenerate", response_model=ModelResponse)
def regenerate(model_id: str, req: RegenerateRequest) -> ModelResponse:
    loaded = store.load(model_id)
    if loaded is None:
        raise HTTPException(404, "Unknown model id")
    name, code, params = loaded
    values = {p["name"]: p["value"] for p in params}
    values.update(req.values)

    try:
        result = run_model_code(code, values=values)
    except ExecutionError as exc:
        raise HTTPException(500, f"Regeneration failed: {exc}") from exc

    store.update_params(model_id, result.params)
    return ModelResponse(
        model_id=model_id,
        name=name,
        parameters=[ParameterDef(**p) for p in result.params],
        glb_b64=base64.b64encode(result.glb).decode("ascii"),
    )


@app.get("/models/{model_id}/export")
def export(model_id: str, format: str = "step") -> Response:
    if format not in ("step", "stl"):
        raise HTTPException(400, "format must be 'step' or 'stl'")
    loaded = store.load(model_id)
    if loaded is None:
        raise HTTPException(404, "Unknown model id")
    name, code, params = loaded
    values = {p["name"]: p["value"] for p in params}

    with tempfile.TemporaryDirectory(prefix="pvr_export_") as tmp:
        out = Path(tmp) / f"model.{format}"
        try:
            run_model_code(code, values=values,
                           export_step=out if format == "step" else None,
                           export_stl=out if format == "stl" else None)
        except ExecutionError as exc:
            raise HTTPException(500, f"Export failed: {exc}") from exc
        data = out.read_bytes()

    media = "application/step" if format == "step" else "model/stl"
    return Response(content=data, media_type=media, headers={
        "Content-Disposition": content_disposition(name, format),
    })


def content_disposition(name: str, extension: str) -> str:
    """Attachment header safe for any model name (names are often voice prompts).

    HTTP headers must be Latin-1; quotes and control characters would break the
    quoted filename. Send an ASCII fallback plus the RFC 5987 UTF-8 form.
    """
    from urllib.parse import quote
    clean = re.sub(r"[\x00-\x1f\x7f]+", " ", name).strip() or "model"
    ascii_name = re.sub(r'[^A-Za-z0-9 ._()-]+', "_", clean).strip(" ._") or "model"
    utf8_name = quote(f"{clean}.{extension}", safe="")
    return f'attachment; filename="{ascii_name[:80]}.{extension}"; filename*=UTF-8\'\'{utf8_name}'


@app.post("/imports/step", response_class=Response)
async def import_step_preview(request: Request) -> Response:
    source = bytearray()
    async for chunk in request.stream():
        if len(source) + len(chunk) > MAX_STEP_BYTES:
            raise HTTPException(413, "STEP preview files are limited to 20 MiB.")
        source.extend(chunk)
    try:
        glb = await run_in_threadpool(step_to_glb, bytes(source))
    except (ValueError, RuntimeError, OSError) as exc:
        log.warning("STEP import failed: %s", exc)
        raise HTTPException(422, "Could not read displayable geometry from the STEP file.") from exc
    return Response(content=glb, media_type="model/gltf-binary")


MAX_AUDIO_BYTES = 25 * 1024 * 1024  # Whisper upload limit


@app.post("/transcribe", response_model=TranscribeResponse)
async def transcribe(request: Request) -> TranscribeResponse:
    if not os.environ.get("OPENAI_API_KEY"):
        raise HTTPException(
            501, "Voice transcription needs OPENAI_API_KEY (Whisper) in backend/.env")
    wav = bytearray()
    async for chunk in request.stream():
        if len(wav) + len(chunk) > MAX_AUDIO_BYTES:
            raise HTTPException(413, "Voice clips are limited to 25 MiB")
        wav.extend(chunk)
    if len(wav) < 100:
        raise HTTPException(400, "Empty audio")

    def call_whisper() -> str:
        from openai import OpenAI
        client = OpenAI(timeout=60, max_retries=1)
        result = client.audio.transcriptions.create(
            model="whisper-1",
            file=("speech.wav", io.BytesIO(bytes(wav)), "audio/wav"),
        )
        return result.text.strip()

    try:
        # The OpenAI client is synchronous; keep it off the event loop so MCP,
        # runtime-control polling and other requests stay responsive.
        text = await run_in_threadpool(call_whisper)
    except Exception as exc:  # noqa: BLE001 - network/auth/format errors from the provider
        log.warning("Transcription failed: %s", type(exc).__name__)
        raise HTTPException(502, "Speech transcription service failed; try again") from exc
    return TranscribeResponse(text=text)
