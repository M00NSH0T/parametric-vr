"""Pydantic schemas shared across endpoints.

Field names deliberately match the Unity JsonUtility DTOs (snake_case,
flat structure) so the headset can parse responses without adapters.
"""
from pydantic import BaseModel, Field


class ParameterDef(BaseModel):
    name: str
    label: str = ""
    value: float
    unit: str = "mm"  # mm | cm | m | in | deg | count
    min: float = 0.0
    max: float = 1000.0
    step: float = 0.0


class GenerateRequest(BaseModel):
    prompt: str = Field(min_length=1, max_length=2000)


class RegenerateRequest(BaseModel):
    values: dict[str, float]


class ModelResponse(BaseModel):
    model_id: str
    name: str
    parameters: list[ParameterDef]
    glb_b64: str
    # Library components only: density that gives the real part's mass for physics,
    # and the assumptions behind it (e.g. estimated propeller thrust).
    # Defaults are 0 / "" rather than null: Unity's JsonUtility reads plain fields.
    density_kg_m3: float = 0
    notes: str = ""
    # Library family the part came from (components only), so the headset can recognise
    # gears, gearboxes and other parts with a mating interface.
    kind: str = ""


class TranscribeResponse(BaseModel):
    text: str
