"""The workbench tools for the headset's Claude engine, served on /assistant-mcp.

Claude Code (run headless by assistant.run_claude) connects here with an X-Assistant-Job header naming the
request. Every call goes through assistant.tool_step, so the headset panel shows the step, the request's headset
is targeted without the model naming it, headset commands are waited on until Unity acknowledges them, and Stop
ends the request. The tool list is the assistant's (the product MCP tools without paid reconstruction or result
polling, plus calculate and component_catalog). Local-only, like /mcp.
"""
from __future__ import annotations


from mcp import types
from mcp.server.lowlevel import Server
from mcp.server.streamable_http_manager import StreamableHTTPSessionManager

from . import assistant
from .mcp_server import LocalMCPBoundary

server = Server("workbench")


@server.list_tools()
async def list_tools() -> list[types.Tool]:
    return [types.Tool(name=t["function"]["name"], description=t["function"].get("description", ""),
                       inputSchema=t["function"]["parameters"]) for t in await assistant.tool_specs()]


def _job() -> dict | None:
    try:
        request = server.request_context.request
    except LookupError:
        return None
    job_id = request.headers.get("x-assistant-job", "") if request is not None else ""
    return assistant.JOBS.get(job_id)


@server.call_tool(validate_input=False)
async def call_tool(name: str, arguments: dict) -> list[types.TextContent]:
    job = _job()
    if job is None or job.get("status") != "working":
        result = {"error": "This request is no longer running"}
    elif job.get("stop"):
        result = {"status": "stopped", "note": "The owner stopped the request"}
    else:
        result = await assistant.tool_step(job, name, arguments or {})
    return [types.TextContent(type="text", text=assistant.clip_result(result))]


manager = StreamableHTTPSessionManager(app=server, stateless=True, json_response=True)


async def _asgi(scope, receive, send):
    await manager.handle_request(scope, receive, send)


http_app = LocalMCPBoundary(_asgi)
__all__ = ["http_app", "manager", "server"]
