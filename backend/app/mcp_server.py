"""Product MCP interface, separate from Meta XR Operator's development tools."""
import hmac
import os
from typing import Annotated, Literal
import httpx
from pydantic import Field
from mcp.server.fastmcp import FastMCP
from starlette.responses import JSONResponse
from . import runtime_control
from .cad_operations import OperationRequest, CurveRequest
from .features import FeatureModelRequest

mcp=FastMCP('Parametric VR Workshop',instructions='Exact CAD and robotics workbench. Backend tools return persisted model IDs. Import those into a connected Unity runtime. Runtime commands are asynchronous: poll workshop_result and inspect state before claiming success. Meshy reconstruction can spend credits; use saved jobs when possible.',stateless_http=True,json_response=True,streamable_http_path='/')
Vector3=Annotated[list[float],Field(min_length=3,max_length=3)]
Quaternion=Annotated[list[float],Field(min_length=4,max_length=4)]


async def backend(method,path,body=None):
    from .main import app
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app),base_url='http://workshop',timeout=180) as client:
        response=await client.request(method,path,json=body)
    if response.is_error:raise ValueError(response.text[:600])
    data=response.json()
    if isinstance(data,dict) and 'glb_b64' in data:
        data.pop('glb_b64');data['preview_available']=True
    return data


@mcp.tool()
def workshop_inspect(runtime_id:str='')->dict:
    """Inspect connected runtime IDs, model IDs/parameters/poses, joints, physics and printer state. Offline snapshots are labeled."""
    return runtime_control.inspect(runtime_id) or {'error':'Unknown runtime'}


@mcp.tool()
def workshop_result(command_id:str)->dict:
    """Get queued/running/completed/failed status and Unity's actual acknowledgement for a command."""
    return runtime_control.result(command_id)


@mcp.tool()
async def cad_primitive(template:Literal['box','cylinder','tube','hex_prism','wine_glass','spur_gear'],values:dict[str,float]|None=None)->dict:
    """Create an exact editable solid, in millimeters, without AI provider charges."""
    return await backend('POST','/models/local',dict(template=template,values=values or {}))


@mcp.tool()
async def cad_features(specification:FeatureModelRequest)->dict:
    """Create a dimensioned base with ordered holes/bosses using the exact CAD kernel."""
    return await backend('POST','/models/features',specification.model_dump())


@mcp.tool()
async def cad_modify(model_id:str,feature:OperationRequest)->dict:
    """Add mirror/linked symmetry, chamfer, fillet, taper or printable thread. Planes are CAD Z-up; new model ID retains editable source history."""
    if not model_id.isalnum():raise ValueError('Invalid model ID')
    return await backend('POST',f'/cad/models/{model_id}/operations',feature.model_dump())


@mcp.tool()
async def cad_curve(specification:CurveRequest)->dict:
    """Create an editable helix, sampled-spline planar spiral or single-solid triangular thread (no certified thread fit class)."""
    return await backend('POST','/cad/curves',specification.model_dump())


@mcp.tool()
async def cad_regenerate(model_id:str,values:dict[str,float])->dict:
    """Regenerate persisted CAD source including linked symmetry. Import result into Unity to update its scene separately."""
    if not model_id.isalnum():raise ValueError('Invalid model ID')
    return await backend('POST',f'/models/{model_id}/regenerate',dict(values=values))


@mcp.tool()
async def hardware_catalog()->dict:
    """List sourced robotics hardware, reference fidelity, dimensions, license and supplier links. Does not purchase parts."""
    return await backend('GET','/hardware')


@mcp.tool()
async def cad_from_description(prompt:str)->dict:
    """Create exact CAD from a natural-language description. May use the configured AI provider/quota; prefer deterministic tools for known shapes."""
    return await backend('POST','/generate',dict(prompt=prompt))


@mcp.tool()
def workshop_create(template:Literal['box','cylinder','tube','hex_prism','wine_glass','spur_gear'],runtime_id:str='')->dict:
    """Create/select an on-device editable part in Unity with spatial dimension controls."""
    return runtime_control.enqueue('create_local',dict(template=template),runtime_id)


@mcp.tool()
def workshop_import_model(model_id:str,runtime_id:str='')->dict:
    """Import a persisted exact CAD model ID produced by backend CAD tools into Unity."""
    if not model_id.isalnum():raise ValueError('Invalid model ID')
    return runtime_control.enqueue('import_model',dict(model_id=model_id),runtime_id)


@mcp.tool()
def workshop_select(model_id:str,runtime_id:str='')->dict:
    """Select a stable Unity model ID from workshop_inspect."""
    return runtime_control.enqueue('select',dict(model_id=model_id),runtime_id)


@mcp.tool()
def workshop_dimension(model_id:str,parameter:str,value:float,unit:str='mm',runtime_id:str='')->dict:
    """Edit the same dimension used by the VR pull handle, numpad and voice; validates units/range and waits for regeneration."""
    return runtime_control.enqueue('dimension',dict(model_id=model_id,parameter=parameter,value=value,unit=unit),runtime_id)


@mcp.tool()
def workshop_calibrate(model_id:str,height:Annotated[float,Field(gt=0)],unit:Literal['mm','cm','m','in']='mm',runtime_id:str='')->dict:
    """Scale an acquired/imported reference using a known measured height. This changes physical size and is distinct from display-unit switching."""
    return runtime_control.enqueue('calibrate',dict(model_id=model_id,height=height,unit=unit),runtime_id)


@mcp.tool()
def workshop_units(system:Literal['metric','imperial','mm','cm','m','in'],runtime_id:str='')->dict:
    """Switch persistent display/input units. Does not rescale physical parts, solver inputs or manufacturing exports."""
    return runtime_control.enqueue('units',dict(system=system),runtime_id)


@mcp.tool()
def workshop_nudge(model_id:str,parameter:str,direction:Literal[-1,1],coarse:bool=False,runtime_id:str='')->dict:
    """Apply one of the same fine/coarse steps as the controller thumbsticks, in the active display system."""
    return runtime_control.enqueue('nudge',dict(model_id=model_id,parameter=parameter,direction=direction,coarse=coarse),runtime_id)


@mcp.tool()
def workshop_pose(model_id:str,position_m:Vector3,rotation_xyzw:Quaternion,runtime_id:str='')->dict:
    """Place/orient a part in Unity world coordinates (Y-up meters), preserving engineering dimensions."""
    return runtime_control.enqueue('pose',dict(model_id=model_id,position_m=position_m,rotation_xyzw=rotation_xyzw),runtime_id)


@mcp.tool()
def workshop_cad_feature(model_id:str,feature:OperationRequest,runtime_id:str='')->dict:
    """Apply a CAD feature through Unity's native tools, converting supported local templates to solids. Plane labels use Unity Y-up axes."""
    return runtime_control.enqueue('cad_feature',dict(model_id=model_id,feature=feature.model_dump()),runtime_id)


@mcp.tool()
def workshop_insert_hardware(part_id:str,runtime_id:str='')->dict:
    """Insert/select a catalog supplier reference in physical units."""
    return runtime_control.enqueue('hardware',dict(part_id=part_id),runtime_id)


@mcp.tool()
def workshop_mount(model_id:str,runtime_id:str='')->dict:
    """Create an editable universal strap mount around selected library hardware; does not invent OEM hole locations."""
    return runtime_control.enqueue('mount',dict(model_id=model_id),runtime_id)


@mcp.tool()
def workshop_anchor(model_id:str,locked:bool=True,density_kg_m3:Annotated[float,Field(ge=1,le=25000)]|None=None,runtime_id:str='')->dict:
    """Anchor/free a part and optionally set its preview material density. Pause physics first."""
    return runtime_control.enqueue('anchor',dict(model_id=model_id,locked=locked,density_kg_m3=density_kg_m3),runtime_id)


@mcp.tool()
def workshop_couple_shafts(first_id:str,second_id:str,ratio:Annotated[float,Field(ge=.05,le=20)],max_torque_nm:Annotated[float,Field(gt=0,le=10000)]=.1,runtime_id:str='')->dict:
    """Connect two revolute shafts with the finite-torque ideal gear transmission; ratio is B/A tooth count ratio."""
    return runtime_control.enqueue('couple',dict(first_id=first_id,second_id=second_id,ratio=ratio,max_torque_nm=max_torque_nm),runtime_id)


@mcp.tool()
def workshop_mate(moving_id:str,target_id:str,kind:Literal['auto','planar','revolute','slider','cylindrical'],moving_point_m:Vector3,target_point_m:Vector3,moving_normal:Vector3,target_normal:Vector3,runtime_id:str='')->dict:
    """Use the same picked-surface mating workflow as controllers. Points/normals are world-space; auto uses supported geometry."""
    return runtime_control.enqueue('mate',dict(moving_id=moving_id,target_id=target_id,kind=kind,moving_point_m=moving_point_m,target_point_m=target_point_m,moving_normal=moving_normal,target_normal=target_normal),runtime_id)


@mcp.tool()
def workshop_drive(model_id:str,mode:Literal['motor','servo','linear','off'],target:float,effort:Annotated[float,Field(gt=0,le=10000)]=.05,runtime_id:str='')->dict:
    """Set a mated rotor/slider drive. Targets: motor rpm, servo degrees, linear meters. Effort: Nm or N."""
    return runtime_control.enqueue('drive',dict(model_id=model_id,mode=mode,target=target,effort=effort),runtime_id)


@mcp.tool()
def workshop_physics(action:Literal['run','pause','reset','demo','record'],runtime_id:str='')->dict:
    """Run/pause/reset physics, create the robotics demo or toggle motion CSV recording. Inspect measured scene state afterward."""
    return runtime_control.enqueue('physics',dict(action=action),runtime_id)


@mcp.tool()
def workshop_workspace(action:Literal['save','load','undo','redo','view_1_to_1'],runtime_id:str='')->dict:
    """Use the normal workspace save/load/history/physical-scale workflow."""
    return runtime_control.enqueue('workspace',dict(action=action),runtime_id)


@mcp.tool()
def workshop_export(model_id:str,format:Literal['stl','step'],runtime_id:str='')->dict:
    """Export selected current geometry through the application's manufacturing export workflow."""
    return runtime_control.enqueue('export',dict(model_id=model_id,format=format),runtime_id)


@mcp.tool()
def workshop_analysis(model_id:str,kind:Literal['fea','cfd'],settings:dict|None=None,runtime_id:str='')->dict:
    """Submit the current part to real FEA/CFD. Settings match /analysis; returns backend job ID for analysis_result. Coarse preview solver limits apply."""
    return runtime_control.enqueue('analysis',dict(model_id=model_id,kind=kind,settings=settings or {}),runtime_id)


@mcp.tool()
async def analysis_result(job_id:str)->dict:
    """Read persisted FEA/CFD job progress/results. Numerical fields can be large."""
    if not job_id.isalnum():raise ValueError('Invalid job ID')
    return await backend('GET',f'/jobs/{job_id}')


@mcp.tool()
def workshop_acquisition(action:Literal['new','capture','search','resume','reconstruct','stop'],query:str='',session_id:str='',runtime_id:str='')->dict:
    """Operate actual camera/search/printer workflow. Reconstruct may spend Meshy credits for a new job; resume existing captures/jobs first. Camera permission/tracked views remain required."""
    return runtime_control.enqueue('acquisition',dict(action=action,query=query,session_id=session_id),runtime_id)


@mcp.tool()
def workshop_review_motor(component_index:int,role:Literal['housing','rotor','component'],axis:Vector3|None=None,pivot_m:Vector3|None=None,runtime_id:str='')->dict:
    """Review inferred motor component role and optionally correct its local axis/pivot. Exactly one housing and rotor are required before applying a split."""
    return runtime_control.enqueue('review_motor',dict(component_index=component_index,role=role,axis=axis,pivot_m=pivot_m),runtime_id)


@mcp.tool()
def workshop_robotics(action:Literal['infer','apply_reviewed','proxy','cut'],runtime_id:str='')->dict:
    """Infer imported motor components or apply reviewed roles, explicit shaft proxy or pivot-plane cut. Inspect decomposition state before applying."""
    return runtime_control.enqueue('robotics',dict(action=action),runtime_id)


class LocalMCPBoundary:
    """Keep the product MCP endpoint local by default; validate browser origins."""
    def __init__(self,app):self.app=app
    async def __call__(self,scope,receive,send):
        if scope['type']=='http':
            headers=dict(scope.get('headers',[]));origin=headers.get(b'origin',b'').decode()
            if origin and origin not in ('http://localhost','http://127.0.0.1'):
                return await JSONResponse({'error':'MCP browser origin rejected'},403)(scope,receive,send)
            peer=(scope.get('client') or ('',))[0]
            token=os.getenv('PARAMETRICVR_MCP_TOKEN','')
            if peer not in ('127.0.0.1','::1','testclient') and (not token or not hmac.compare_digest(headers.get(b'authorization',b'').decode(),'Bearer '+token)):
                return await JSONResponse({'error':'MCP is local-only unless an access token is configured'},403)(scope,receive,send)
        await self.app(scope,receive,send)


http_app=LocalMCPBoundary(mcp.streamable_http_app())
