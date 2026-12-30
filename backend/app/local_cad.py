"""Exact-solid counterparts of the on-device templates; no LLM needed."""
from typing import Literal
from pydantic import BaseModel, ConfigDict, Field

class LocalCadRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    template: Literal["box", "cylinder", "tube", "hex_prism", "wine_glass", "spur_gear", "sphere", "cone", "pyramid", "wedge", "torus"]
    values: dict[str, float] = Field(default_factory=dict)


DEFINITIONS = {
    "spur_gear": [("teeth",20,12,80),("module",1,.25,5),("height",8,1,50),("bore_diameter",6,.5,100),("pressure_angle",20,14.5,30)],
    "box": [("width",60,1,500),("depth",40,1,500),("height",30,1,500)],
    "cylinder": [("diameter",40,1,500),("height",60,1,500)],
    "tube": [("outer_diameter",40,2,500),("inner_diameter",30,1,495),("height",50,1,500)],
    "hex_prism": [("across_flats",19.05,2,200),("height",12,1,300)],
    # HSET-37 (owner, 2026-12-13): more starting shapes than box and cylinder.
    "sphere": [("diameter",80,2,500)],
    "cone": [("bottom_diameter",50,1,500),("top_diameter",0,0,500),("height",60,1,500)],
    "pyramid": [("base_width",50,1,500),("base_depth",50,1,500),("height",50,1,500)],
    "wedge": [("width",60,1,500),("depth",40,1,500),("height",30,1,500)],
    "torus": [("ring_diameter",60,2,500),("tube_diameter",16,1,250)],
    "wine_glass": [("total_height",200,80,400),("base_diameter",75,30,150),("stem_diameter",8,3,30),
                   ("stem_height",90,20,250),("bowl_diameter",85,30,160),("rim_diameter",60,20,160),("wall_thickness",1.5,.5,6)],
}
BUILDERS = {
    "spur_gear": """teeth=int(p['teeth']); module=p['module']; pitch=module*teeth/2; root=module*(teeth-2.5)/2
phi=p['pressure_angle']*pi/180; base=pitch*cos(phi); start=max(root,base); outer=pitch+module
def half(r):
    angle=acos(min(1,base/r))
    return pi/(2*teeth)+tan(phi)-phi-tan(angle)+angle
points=[]
def point(r,a):
    v=(r*cos(a),r*sin(a))
    if not points or sum((v[k]-points[-1][k])**2 for k in (0,1))>1e-12: points.append(v)
for t in range(teeth):
    c=t*2*pi/teeth
    point(root,c-pi/teeth)
    for s in range(7):
        r=start+(outer-start)*s/6; point(r,c-half(r))
    point(outer,c)
    for s in range(6,-1,-1):
        r=start+(outer-start)*s/6; point(r,c+half(r))
return extrude(make_face(Polyline(*points,close=True)),p['height'])-Cylinder(p['bore_diameter']/2,p['height'],align=(Align.CENTER,Align.CENTER,Align.MIN))""",
    "box": "return Box(p['width'], p['depth'], p['height'], align=(Align.CENTER, Align.CENTER, Align.MIN))",
    "cylinder": "return Cylinder(p['diameter']/2, p['height'], align=(Align.CENTER, Align.CENTER, Align.MIN))",
    "tube": "return Cylinder(p['outer_diameter']/2,p['height'],align=(Align.CENTER,Align.CENTER,Align.MIN))-Cylinder(min(p['inner_diameter']/2,p['outer_diameter']/2-.5),p['height'],align=(Align.CENTER,Align.CENTER,Align.MIN))",
    "hex_prism": "return extrude(RegularPolygon(p['across_flats']/(2*cos(pi/6)),6,rotation=30),p['height'])",
    # Every shape stands on z = 0 and is centred on the z axis, like the on-device meshes in LocalTemplates.cs.
    "sphere": "return Pos(0,0,p['diameter']/2)*Sphere(p['diameter']/2)",
    "cone": "return Cone(p['bottom_diameter']/2,p['top_diameter']/2,p['height'],align=(Align.CENTER,Align.CENTER,Align.MIN))",
    "pyramid": """w=p['base_width']/2; d=p['base_depth']/2
base=[Vector(-w,-d,0),Vector(w,-d,0),Vector(w,d,0),Vector(-w,d,0)]; apex=Vector(0,0,p['height'])
faces=[Face(Wire.make_polygon(list(reversed(base)),close=True))]+[Face(Wire.make_polygon([base[i],base[(i+1)%4],apex],close=True)) for i in range(4)]
return Solid(Shell(faces))""",
    # A ramp: the upright face at x = -width/2 (the device's +x, since Unity x = -CAD x), sloping down to x = +width/2.
    "wedge": "w=p['width']/2\nreturn extrude(Plane.XZ*Polygon((-w,0),(w,0),(-w,p['height']),align=None),amount=p['depth']/2,both=True)",
    "torus": "return Pos(0,0,p['tube_diameter']/2)*Torus(p['ring_diameter']/2,p['tube_diameter']/2)",
    "wine_glass": """h=p['total_height']; base=p['base_diameter']/2; stem=p['stem_diameter']/2
bh=max(3,h*.02); sh=min(p['stem_height'],h-bh-20); bowl=h-sh-bh; start=bh+sh
r=p['bowl_diameter']/2; rim=p['rim_diameter']/2; wall=p['wall_thickness']; belly=start+bowl*.35
profile=[(0,0),(base,0),(base*.96,bh),(stem*1.6,bh+sh*.12),(stem,bh+sh*.35),(stem,start-sh*.05),
         (stem*2.2,start+bowl*.06),(r*.85,start+bowl*.18),(r,belly),(r*.45+rim*.55,start+bowl*.7),
         (rim,bh+sh+bowl),(rim-wall,bh+sh+bowl),(max(.5,r-wall),belly),(0,start+bowl*.12)]
return revolve(make_face(Plane.XZ*Polyline(*profile,close=True)),Axis.Z)""",
}


def wine_glass_constraints(v):
    """Keep the stated total height exact and the revolve profile non-self-intersecting."""
    foot = max(3, v['total_height'] * .02)
    if v['stem_height'] > v['total_height'] - foot - 20:
        raise ValueError(f"Stem height must leave at least 20 mm of bowl: at most "
                         f"{v['total_height'] - foot - 20:g} mm for this total height")
    if v['stem_diameter'] * 1.6 >= v['base_diameter'] * .96:
        raise ValueError("Stem is too thick for this base diameter")
    if v['stem_diameter'] * 2.2 >= v['bowl_diameter'] * .85:
        raise ValueError("Stem is too thick for this bowl diameter")
    if v['wall_thickness'] >= min(v['rim_diameter'], v['bowl_diameter']) / 2 - 1:
        raise ValueError("Wall thickness must be smaller than the rim and bowl radius")


def source(req):
    definitions=DEFINITIONS[req.template]
    if set(req.values)-{item[0] for item in definitions}:
        raise ValueError("Unknown local-template dimension")
    params=[]
    for name,value,minimum,maximum in definitions:
        value=req.values.get(name,value)
        if not minimum <= value <= maximum:
            raise ValueError(f"Dimension outside template bounds: {name}")
        params.append(dict(name=name,label=name.replace("_"," ").title(),value=value,unit="mm",min=minimum,max=maximum))
    values={p['name']:p['value'] for p in params}
    if req.template=="spur_gear":
        if values['teeth']!=int(values['teeth']): raise ValueError("Gear tooth count must be an integer")
        if values['bore_diameter']>=values['module']*(values['teeth']-2.5): raise ValueError("Gear bore must fit inside the root diameter")
        for p in params:
            if p['name']=='teeth': p.update(unit='count',step=1)
            if p['name']=='pressure_angle': p['unit']='deg'
    if req.template=="tube" and values['inner_diameter']>values['outer_diameter']-1:
        raise ValueError("Tube inner diameter must be at least 1 mm smaller than outer diameter")
    if req.template=="wine_glass":
        wine_glass_constraints(values)
    if req.template=="torus" and values['tube_diameter']>values['ring_diameter']-1:
        raise ValueError("Torus tube must be at least 1 mm thinner than the ring diameter")
    body="\n".join("    "+line for line in BUILDERS[req.template].splitlines())
    return "from build123d import *\nfrom math import cos, sin, tan, acos, pi\nPARAMS = "+repr(params)+"\ndef build(p):\n"+body+"\n"
