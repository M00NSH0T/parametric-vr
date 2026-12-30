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
from .components import Kind as ComponentKind  # one list of component kinds for REST and MCP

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
async def cad_component(kind:ComponentKind,values:dict[str,float]|None=None)->dict:
    """Create an editable library component (exact CAD, mm) whose bores/pins/shafts are recognised by mates, with a physics density for a typical real mass
    and notes (e.g. estimated propeller thrust). GET /components lists parameters. Import into Unity with workshop_import_model."""
    out=await backend('POST','/components',dict(kind=kind,values=values or {}))
    if isinstance(out,dict):out.pop('glb_b64',None)
    return out


@mcp.tool()
async def cad_modify(model_id:str,feature:OperationRequest)->dict:
    """Add mirror/linked symmetry, chamfer, fillet, taper, printable thread, or a face-placed hole / pocket (slot) / boss (pin) at feature.point_mm with outward feature.normal
    (CAD frame, mm, Z-up; depth_mm 0 = through; count>1 = bolt circle of pattern_radius_mm; repeat N = copies around the vertical axis
    through center_mm, e.g. 4 quad motor mounts; mirror_axes x/y/xy = mirror across x=cx / y=cy / both, e.g. four chassis corners).
    New model ID retains editable source history."""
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
    """Place/orient a part in design-space coordinates (Unity axes, Y-up metres at true size; the same as the room while the
    owner is full size and has not moved the design space). Shrinking the owner never changes these numbers. Preserves dimensions."""
    return runtime_control.enqueue('pose',dict(model_id=model_id,position_m=position_m,rotation_xyzw=rotation_xyzw),runtime_id)


@mcp.tool()
def workshop_cad_feature(model_id:str,feature:OperationRequest,world_point_m:Vector3|None=None,world_normal:Vector3|None=None,runtime_id:str='')->dict:
    """Apply a CAD feature through Unity's native tools, converting supported local templates to solids. Plane labels use Unity Y-up axes.
    hole/pocket/boss are face-placed: give world_point_m + world_normal (a surface point and outward normal, Unity world, as from a controller pick),
    or feature.point_mm + feature.normal in the part's CAD frame (mm, Z-up). depth_mm 0 = through all; count>1 makes a bolt circle of radius pattern_radius_mm around the point.
    repeat N copies the feature around the part's vertical centre axis (quad/hex motor mounts); mirror_axes x (left-right), y (front-back) or xy (four corners).
    With world_point_m the centre is the part's bounds centre; with point_mm give center_mm (CAD frame) or the CAD origin is used."""
    if feature.operation in ('hole','pocket','boss') and (world_point_m is None)!=(world_normal is None):
        raise ValueError('Give both world_point_m and world_normal, or neither')
    return runtime_control.enqueue('cad_feature',dict(model_id=model_id,feature=feature.model_dump(),world_point_m=world_point_m,world_normal=world_normal),runtime_id)


@mcp.tool()
def workshop_delete(model_id:str,runtime_id:str='')->dict:
    """Delete a part from the workspace (undoable with workshop_workspace undo); its mates and drives are removed."""
    return runtime_control.enqueue('delete',dict(model_id=model_id),runtime_id)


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
def workshop_drive(model_id:str,mode:Literal['motor','servo','thrust','linear','pneumatic','off'],target:float,effort:Annotated[float,Field(ge=0,le=10000)]=.05,runtime_id:str='')->dict:
    """Set a mated rotor/slider drive (can change while physics runs).
    Revolute: motor (target rpm, effort max torque Nm), servo (target degrees ±90, effort Nm),
    thrust (target throttle % -100..100, sign = spin direction; effort = max thrust N at 100%; lumped rotor, drag torque = 0.01 m x thrust).
    Slider: linear (target position m, effort max force N), pneumatic (target supply gauge pressure kPa; effort = bore diameter m, 0 = from the piston's diameter;
    double-acting cylinder with ideal valve timing, force = pressure x bore area falling to zero as the piston's 0.1 s mean speed reaches 2 m/s,
    so a crank air motor's no-load speed is 60 x 2 / (2 x stroke) rpm). A part with several joints (piston: wrist pin + slider) drives the one the mode fits.
    Brake/dynamometer: a motor drive with target 0 and effort T is a Coulomb brake of T N m."""
    return runtime_control.enqueue('drive',dict(model_id=model_id,mode=mode,target=target,effort=effort),runtime_id)


@mcp.tool()
def workshop_collision(model_id:str='',shape:Literal['auto','convex','voxel']|None=None,mechanism_contacts:bool|None=None,solid:bool|None=None,runtime_id:str='')->dict:
    """Physics contact settings. shape (per part): convex hull (wheels/rollers roll smoothly, high-grip material), voxel (concave parts), auto (convex for
    cylinder/tube/gear/wheel/prop parts). mechanism_contacts (workspace): false = parts joined through mates ignore each other (default), true = they collide (cams, latches). Pauses physics.
    solid (workspace, assembly editing): true (default) = parts cannot pass through each other while moved; turning it back on settles the
    assembly (pins near bores snap in, overlapping parts move apart by the smallest step); false = parts pass through each other."""
    return runtime_control.enqueue('collision',dict(model_id=model_id or None,shape=shape,mechanism_contacts=mechanism_contacts,solid=solid),runtime_id)


_LENGTH_MM = {"mm": 1, "cm": 10, "m": 1000, "in": 25.4}


def snapshot_parts(runtime_id: str = '') -> list[dict]:
    """The connected workspace's parts as the compatibility check reads them (kind or template, lengths in mm)."""
    state = runtime_control.inspect(runtime_id) if runtime_id else None
    if state is None:
        runtimes = (runtime_control.inspect() or {}).get('runtimes', [])
        online = [r for r in runtimes if r.get('online')]
        state = online[0] if len(online) == 1 else None
    if not state:
        raise ValueError('Connect one running Unity workbench, or give runtime_id')
    parts = []
    for m in (state.get('snapshot') or {}).get('models', []):
        values = {}
        for p in m.get('parameters') or []:
            try:
                values[p['name']] = float(p['value']) * _LENGTH_MM.get(p.get('unit', ''), 1)
            except (KeyError, TypeError, ValueError):
                continue
        parts.append(dict(id=m.get('id', ''), name=m.get('name', ''), kind=m.get('kind') or '', template=m.get('template') or '', values=values))
    return parts


@mcp.tool()
def component_fits(runtime_id: str = '') -> dict:
    """Library parts sized for what is already in the workspace: the shaft sizes it uses (rods, motor shafts, bores) with bearings,
    collars, couplers, pulleys, wheels and gears bored to each, and gears that mesh with each gear there (same module and pressure angle,
    1:1 / 2:1 / 1:2 / 3:1, racks, rings, bevel, worm pairs). Each item has kind and values ready for cad_component; group target_id is the
    shaft or gear it goes with. Same list as the headset's Fits project page."""
    from .compatibility import ProjectPart, compatible
    return compatible([ProjectPart(**p) for p in snapshot_parts(runtime_id)])


@mcp.tool()
def workshop_focus_area(action:Literal['place','move','resize','clear'],centre_m:list[float]|None=None,radius_m:Annotated[float,Field(gt=0,le=1)]|None=None,
                        area_id:str='',runtime_id:str='')->dict:
    """The owner's areas of interest: translucent orbs they place on a part to say "here" / "this area". The snapshot's focus_areas lists them
    (centre_m and radius_m in design-space metres, the parts each touches with the surface point nearest its centre, and current=true for the
    one "this area" means). place makes a new area at centre_m (radius_m, default 20 mm); move/resize change area_id (default: the current
    area); clear removes area_id, or every area when area_id is empty. Usually the owner places them; use this to point something out."""
    return runtime_control.enqueue('focus_area',dict(action=action,centre_m=centre_m,radius_m=radius_m,area_id=area_id or None),runtime_id)


@mcp.tool()
def workshop_vehicle(action:Literal['start','stop','input'],throttle:Annotated[float,Field(ge=-1,le=1)]=0,steer:Annotated[float,Field(ge=-1,le=1)]=0,
                     yaw:Annotated[float,Field(ge=-1,le=1)]=0,pitch:Annotated[float,Field(ge=-1,le=1)]=0,roll:Annotated[float,Field(ge=-1,le=1)]=0,
                     hold_s:Annotated[float,Field(ge=0,le=30)]=2,runtime_id:str='')->dict:
    """Test-drive a running mechanism like the controller sticks do. Vehicles: motor drives follow throttle (mirrored wheels auto-aligned), servos follow steer (±30°).
    Rotorcraft (thrust drives on a free frame): altitude/attitude-hold flight controller; throttle = climb rate, pitch/roll tilt up to 20°, yaw rate.
    input holds the values for hold_s seconds. Returns altitude/tilt/speed and per-drive targets. Run physics (with gravity) first."""
    return runtime_control.enqueue('vehicle',dict(action=action,throttle=throttle,steer=steer,yaw=yaw,pitch=pitch,roll=roll,hold_s=hold_s),runtime_id)


@mcp.tool()
def workshop_camera(action:Literal['start','stop','capture'],model_id:str='',direction:Vector3|None=None,runtime_id:str='')->dict:
    """First-person camera view from a part (robot camera, FPV while test driving). start: a library camera part (adafruit-5945) looks out of its
    lens located from the supplier mesh (62° horizontal field of view, assumed); any other part looks along direction (world, Unity axes; default:
    the way the user faces) from its surface. The view rides with the part and shows live on the robotics panel (320x240, 15 fps).
    capture: renders now and saves the frame as a PNG in the app's exports folder; returns its path and the camera pose. stop: ends the view."""
    payload=dict(action=action)
    if model_id:payload['model_id']=model_id
    if direction is not None:payload['direction']=list(direction)
    return runtime_control.enqueue('camera',payload,runtime_id)


@mcp.tool()
def workshop_physics(action:Literal['run','pause','reset','demo','record','gravity_on','gravity_off'],runtime_id:str='')->dict:
    """Run/pause/reset physics, create the robotics demo, toggle motion CSV recording, or switch gravity (pauses physics). Inspect measured scene state afterward."""
    return runtime_control.enqueue('physics',dict(action=action),runtime_id)


@mcp.tool()
def workshop_view(owner_size:float,focus_model_id:str='',runtime_id:str='')->dict:
    """Shrink the owner to look closely (view only): owner_size 1 = full size, 0.1 = a tenth (parts look 10x bigger),
    down to 0.01; above 1 gives an overview. Centres on focus_model_id (or the selected part) at the spot in front of the
    owner. Nothing is resized: dimensions, positions and mates stay exactly as they are; owner_size 1 puts the design space
    back where it was. Physics runs only at full size."""
    return runtime_control.enqueue('view',dict(owner_size=owner_size,focus_model_id=focus_model_id),runtime_id)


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
    """Submit the current part to FEA/CFD; returns a backend job ID for analysis_result. Settings match /analysis:
    resolution 0 = automatic grid (default); material one of PLA, PETG, ABS, Nylon PA12, Aluminium 6061-T6,
    Mild steel, Stainless 304 (sets E, Poisson and yield, so results include safety_factor); force_n [x,y,z] N
    in the part frame; support/load planes {point, normal}. FEA reports nodal-averaged max_stress_pa (clamped face
    excluded, reported as peak_stress_at_support_pa) and warnings; CFD reports drag_n, drag_coefficient and blockage.
    Benchmarked: cantilever deflection/stress within 3-7 %, hole Kt within ~20 %, sphere drag biased high by confinement."""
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


@mcp.tool()
async def store_read_page(url:str,kind:str|None=None)->dict:
    """Read a shop product page: name, price, currency, spec table, CAD / spec-sheet links, and the library family and values
    (stated / standard size / assumed) it would be modelled with. Build it with cad_component(kind, values); nothing is saved."""
    return await backend('POST','/shop/fetch',dict(url=url,kind=kind))


@mcp.tool()
async def store_send_to_headset(url:str,kind:Literal['product','spec']='product')->dict:
    """Queue a shop page or spec-sheet link for the headset (Library > From PC) so the owner can import it in VR."""
    return await backend('POST','/shop/inbox',dict(url=url,kind=kind))


@mcp.tool()
async def store_saved_parts(category:str='')->dict:
    """Saved store parts with current price, weekly price history and the cheapest in each category."""
    return await backend('GET','/shop/parts'+(f'?category={category}' if category else ''))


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
