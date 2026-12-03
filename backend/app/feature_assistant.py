"""Turn a part description into a request to the dimensioned CAD tool."""
import os

import anthropic
import openai
from pydantic import ValidationError

from .features import FeatureModelRequest

TOOL_NAME = "create_cad_part"
TOOL_DESCRIPTION = "Create an editable solid from a base and ordered CAD features."
SYSTEM_PROMPT = """You are a CAD assistant. Use the create_cad_part tool to create a new
part when the description fits its schema. Use the unit requested by the user.
If units are mixed, convert all quantities to one unit using exactly 25.4 mm per
inch. Preserve specified dimensions. The XY origin is at the base center and
Z=0 is the bottom of the base. Holes cut all the way through the current solid
parallel to Z. A boss grows in +Z from its specified bottom Z. If a boss starts
at the top of the base, set its Z to the base height. Create a simple ASCII
part name. If a necessary dimension is missing, or the operation is unsupported,
reply with one short clarification instead of calling the tool. The tool
creates one part. It cannot edit a previously created part or create assemblies.
"""

PROVIDER_KEYS = {
    "openai": "OPENAI_API_KEY",
    "claude": "ANTHROPIC_API_KEY",
    "grok": "XAI_API_KEY",
}


class AssistantConfigurationError(Exception):
    pass


class AssistantResponseError(Exception):
    pass


def _select_provider() -> tuple[str, str]:
    provider = os.getenv("CAD_FEATURE_PROVIDER", "").strip().lower()
    if not provider:
        for name, env_key in PROVIDER_KEYS.items():
            if key := os.getenv(env_key):
                return name, key
        raise AssistantConfigurationError("Configure a CAD assistant API key in backend/.env.")
    if provider not in PROVIDER_KEYS:
        raise AssistantConfigurationError("CAD_FEATURE_PROVIDER must be openai, claude, or grok.")
    env_key = PROVIDER_KEYS[provider]
    if not (key := os.getenv(env_key)):
        raise AssistantConfigurationError(f"Set {env_key} in backend/.env.")
    return provider, key


def _claude_request(prompt: str, key: str, schema: dict) -> FeatureModelRequest:
    with anthropic.Anthropic(api_key=key, timeout=45.0, max_retries=0) as client:
        response = client.messages.create(
            model=os.getenv("ANTHROPIC_MODEL", "claude-sonnet-4-5"),
            max_tokens=1600,
            system=SYSTEM_PROMPT,
            messages=[{"role": "user", "content": prompt}],
            tools=[{
                "name": TOOL_NAME,
                "description": TOOL_DESCRIPTION,
                "input_schema": schema,
            }],
            tool_choice={"type": "auto", "disable_parallel_tool_use": True},
        )
    calls = [item for item in response.content if item.type == "tool_use"]
    if len(calls) == 1 and calls[0].name == TOOL_NAME:
        return FeatureModelRequest.model_validate(calls[0].input)
    message = " ".join(item.text for item in response.content if item.type == "text")
    raise AssistantResponseError(message[:300] or "Describe one supported CAD part.")


def _responses_request(
    provider: str, prompt: str, key: str, schema: dict
) -> FeatureModelRequest:
    options = {"api_key": key, "timeout": 45.0, "max_retries": 0}
    model = os.getenv("OPENAI_MODEL", "gpt-4o")
    if provider == "grok":
        options["base_url"] = "https://api.x.ai/v1"
        model = os.getenv("XAI_MODEL", "grok-4.7")
    with openai.OpenAI(**options) as client:
        response = client.responses.create(
            model=model,
            instructions=SYSTEM_PROMPT,
            input=prompt,
            tools=[{
                "type": "function",
                "name": TOOL_NAME,
                "description": TOOL_DESCRIPTION,
                "parameters": schema,
                "strict": False,
            }],
            parallel_tool_calls=False,
            store=False,
        )
    calls = [item for item in response.output if item.type == "function_call"]
    if len(calls) == 1 and calls[0].name == TOOL_NAME:
        return FeatureModelRequest.model_validate_json(calls[0].arguments)
    raise AssistantResponseError(
        response.output_text.strip()[:300] or "Describe one supported CAD part."
    )


def interpret_description(prompt: str) -> FeatureModelRequest:
    provider, key = _select_provider()
    schema = FeatureModelRequest.model_json_schema()
    try:
        if provider == "claude":
            return _claude_request(prompt, key, schema)
        return _responses_request(provider, prompt, key, schema)
    except (anthropic.APIError, openai.APIError) as exc:
        raise AssistantConfigurationError(
            f"The {provider} request failed. Check its API key, model, and connectivity."
        ) from exc
    except ValidationError as exc:
        raise AssistantResponseError("The assistant returned invalid CAD dimensions or features.") from exc
