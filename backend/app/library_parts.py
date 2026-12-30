"""Standard hardware for the parts library: fasteners, motion parts, framing, motors,
electronics and power, as exact parametric CAD in realistic colours (mm, Z up).

Sizes follow the usual standards (ISO 4762 / 7380 / 10642 / 4017 / 4032 / 10511 / 7089,
608 bearings, LM8UU, GT2, 2020 T-slot, NEMA 17, HC-SR04 ...) at the default size; a
fastener's head and nut proportions follow its thread size from the standard's table,
scaled from the nearest listed size in between. Parameter names keep the runtime's mate
contract: ``thread_diameter`` / ``diameter`` = pin, ``bore_diameter`` / ``inner_diameter``
= bore, ``shaft_diameter`` + ``shaft_length`` = output shaft on top, ``height`` = the
vertical (axial) length. Masses come from assumed densities and are shown as assumptions.
"""

MIN = "align=(Align.CENTER, Align.CENTER, Align.MIN)"

# Helpers prepended to every library part's source (allowed names only: the model-code
# sandbox forbids getattr, type and private attributes).
HELPERS = f'''
def cyl(d, h, z=0):
    return Pos(0, 0, z) * Cylinder(d / 2, h, {MIN})
def tube(od, bore, h, z=0):
    return cyl(od, h, z) - cyl(bore, h, z)
def hexagon(af, h, z=0):
    return Pos(0, 0, z) * extrude(RegularPolygon(af / sqrt(3), 6), amount=h)
def paint(shape, rgb, label=''):
    shape.color = Color(*rgb)
    shape.label = label
    return shape
def iso(table, d):
    near = min(table, key=lambda size: abs(size - d))
    return [v * d / near for v in table[near]]
'''

BLACK_OXIDE = (.13, .13, .14)
ZINC = (.74, .75, .77)
STAINLESS = (.80, .81, .82)
STEEL = (.70, .71, .73)
BRASS = (.80, .62, .28)
ALUMINIUM = (.82, .83, .85)
NYLON_BLUE = (.15, .35, .85)
BLACK = (.08, .08, .09)
SILVER = (.78, .79, .80)
GOLD = (.85, .68, .25)
PCB_BLUE = (.10, .30, .65)
WHITE = (.93, .93, .91)

SHCS = "{1.6:(3,1.6,1.5),2:(3.8,2,1.5),2.5:(4.5,2.5,2),3:(5.5,3,2.5),4:(7,4,3),5:(8.5,5,4),6:(10,6,5),8:(13,8,6),10:(16,10,8),12:(18,12,10)}"
BHCS = "{2:(3.5,1.3,1.3),2.5:(4.7,1.5,1.5),3:(5.7,1.65,2),4:(7.6,2.2,2.5),5:(9.5,2.75,3),6:(10.5,3.3,4),8:(14,4.4,5),10:(17.5,5.5,6)}"
CSK = "{2:(4.4,1.2,1.3),2.5:(5.5,1.5,1.5),3:(6.72,1.86,2),4:(8.96,2.48,2.5),5:(11.2,3.1,3),6:(13.44,3.72,4),8:(17.92,4.96,5),10:(22.4,6.2,6)}"
HEX = "{2:(4,1.4,1.6),2.5:(5,1.7,2),3:(5.5,2,2.4),4:(7,2.8,3.2),5:(8,3.5,4.7),6:(10,4,5.2),8:(13,5.3,6.8),10:(16,6.4,8.4),12:(18,7.5,10.8)}"
NYLOC = "{3:(5.5,4,2.4),4:(7,5,2.9),5:(8,5,3.2),6:(10,6,4),8:(13,8,5.5),10:(16,10,6.5)}"


def m(size_name="thread_diameter", label="Thread size (M)", default=3, lo=1.6, hi=12):
    return (size_name, label, default, lo, hi, "mm")


# name, label, default, min, max, unit  (same layout as components.CATALOG)
CATALOG = {
    # ---------------------------------------------------------------- fasteners
    "socket_head_screw": dict(title="Socket head cap screw", category="Fasteners", color=BLACK_OXIDE, metallic=.3, density=7850,
        summary="ISO 4762 cap screw (M3 × 10 by default); head sized from the thread",
        params=[m(), ("height", "Length under head", 10, 2, 120, "mm")],
        build=f"""d=p['thread_diameter']; L=p['height']; dk,k,s=iso({SHCS},d)
head=cyl(dk,k,L)-hexagon(s,k,L+k*.4)
return cyl(d,L)+head"""),
    "button_head_screw": dict(title="Button head screw", category="Fasteners", color=STAINLESS, metallic=.35, density=7900,
        summary="ISO 7380 button head (M3 × 8 by default), stainless",
        params=[m(hi=10), ("height", "Length under head", 8, 2, 100, "mm")],
        build=f"""d=p['thread_diameter']; L=p['height']; dk,k,s=iso({BHCS},d)
head=cyl(dk,k,L)
head=fillet(head.edges().sort_by(Axis.Z)[-1:],k*.85)-hexagon(s,k,L+k*.45)
return cyl(d,L)+head"""),
    "countersunk_screw": dict(title="Countersunk screw", category="Fasteners", color=BLACK_OXIDE, metallic=.3, density=7850,
        summary="ISO 10642 flat head (M3 × 12 overall by default); needs a 90° countersink",
        params=[m(lo=2, hi=10), ("height", "Overall length", 12, 4, 120, "mm")],
        build=f"""d=p['thread_diameter']; L=p['height']; dk,k,s=iso({CSK},d)
shank=L-k
head=Pos(0,0,shank)*Cone(d/2,dk/2,k,{MIN})-hexagon(s,k,shank+k*.35)
return cyl(d,shank)+head"""),
    "hex_bolt": dict(title="Hex bolt", category="Fasteners", color=ZINC, metallic=.3, density=7850,
        summary="ISO 4017 hex head bolt (M5 × 20 by default), zinc plated",
        params=[m(default=5, lo=2), ("height", "Length under head", 20, 4, 200, "mm")],
        build=f"""d=p['thread_diameter']; L=p['height']; s,k,_m=iso({HEX},d)
return cyl(d,L)+hexagon(s,k,L)"""),
    "hex_nut": dict(title="Hex nut", category="Fasteners", color=ZINC, metallic=.3, density=7850,
        summary="ISO 4032 nut (M3 by default)",
        params=[("bore_diameter", "Thread size (M)", 3, 2, 12, "mm")],
        build=f"""d=p['bore_diameter']; s,_k,h=iso({HEX},d)
return hexagon(s,h)-cyl(d,h)"""),
    "nyloc_nut": dict(title="Nylon insert lock nut", category="Fasteners", color=ZINC, metallic=.3, density=7000, multi=True,
        summary="ISO 10511 lock nut with a blue nylon ring (M3 by default)",
        params=[("bore_diameter", "Thread size (M)", 3, 3, 10, "mm")],
        build=f"""d=p['bore_diameter']; s,h,mh=iso({NYLOC},d)
metal=paint(hexagon(s,mh)-cyl(d,mh),{ZINC},'nut')
ring=paint(tube(s*.9,d,h-mh,mh),{NYLON_BLUE},'nylon insert')
return Compound(children=[metal,ring])"""),
    "washer": dict(title="Flat washer", category="Fasteners", color=ZINC, metallic=.3, density=7850,
        summary="ISO 7089 washer (M3 by default)",
        params=[("inner_diameter", "Hole", 3.2, 1.7, 13, "mm"), ("outer_diameter", "Outer diameter", 7, 4, 30, "mm"), ("height", "Thickness", .5, .3, 3, "mm")],
        build="return tube(p['outer_diameter'],p['inner_diameter'],p['height'])"),
    "heat_set_insert": dict(title="Heat-set insert", category="Fasteners", color=BRASS, metallic=.4, density=8500,
        summary="Knurled brass insert for printed parts (M3 × 5.7 by default; hole about 0.6 mm under the outer diameter)",
        params=[("bore_diameter", "Thread size (M)", 3, 2, 8, "mm"), ("outer_diameter", "Outer diameter", 4.6, 3, 12, "mm"), ("height", "Length", 5.7, 2, 16, "mm")],
        build="""od=p['outer_diameter']; h=p['height']
body=tube(od,p['bore_diameter'],h)
for z in (h*.25,h*.6):
    body=body-tube(od+1,od-.4,h*.12,z)
return body"""),
    "hex_standoff": dict(title="Hex standoff (female-female)", category="Fasteners", color=BRASS, metallic=.4, density=8500,
        summary="Brass board spacer threaded through (M3 × 10 by default)",
        params=[("bore_diameter", "Thread size (M)", 3, 2, 6, "mm"), ("across_flats", "Across flats", 5, 3.2, 12, "mm"), ("height", "Length", 10, 3, 60, "mm")],
        build="return hexagon(p['across_flats'],p['height'])-cyl(p['bore_diameter'],p['height'])"),
    "mf_standoff": dict(title="Hex standoff (male-female)", category="Fasteners", color=BRASS, metallic=.4, density=8500,
        summary="Brass spacer with a threaded stud on top (M3 × 10 + 6 by default)",
        params=[m(lo=2, hi=6), ("across_flats", "Across flats", 5, 3.2, 12, "mm"), ("height", "Body length", 10, 3, 60, "mm"), ("stud_length", "Stud length", 6, 2, 20, "mm")],
        build="""d=p['thread_diameter']; L=p['height']
return hexagon(p['across_flats'],L)-cyl(d,min(6,L-1))+cyl(d,p['stud_length'],L)"""),
    # ---------------------------------------------------------------- motion
    "precision_rod": dict(title="Precision rod", category="Motion", color=STEEL, metallic=.35, density=7850,
        summary="Hardened linear shaft (8 mm × 100 mm by default)",
        sizes=[('3 mm × 100', {'diameter': 3, 'height': 100}), ('4 mm × 100', {'diameter': 4, 'height': 100}), ('5 mm × 100', {'diameter': 5, 'height': 100}), ('6 mm × 100', {'diameter': 6, 'height': 100}), ('8 mm × 100', {'diameter': 8, 'height': 100}), ('10 mm × 200', {'diameter': 10, 'height': 200}), ('12 mm × 200', {'diameter': 12, 'height': 200}), ('1/8 in × 6 in', {'diameter': 3.175, 'height': 152.4}), ('3/16 in × 6 in', {'diameter': 4.762, 'height': 152.4}), ('1/4 in × 6 in', {'diameter': 6.35, 'height': 152.4}), ('5/16 in × 6 in', {'diameter': 7.938, 'height': 152.4}), ('3/8 in × 6 in', {'diameter': 9.525, 'height': 152.4}), ('1/2 in × 6 in', {'diameter': 12.7, 'height': 152.4})],
        params=[("diameter", "Diameter", 8, 2, 40, "mm"), ("height", "Length", 100, 5, 1000, "mm")],
        build="return cyl(p['diameter'],p['height'])"),
    "ball_bearing": dict(title="Ball bearing", category="Motion", color=STEEL, metallic=.35, density=7850, multi=True,
        summary="Shielded deep-groove bearing (608: 8 × 22 × 7 by default)",
        sizes=[('623 · 3×10×4', {'inner_diameter': 3, 'diameter': 10, 'height': 4}), ('624 · 4×13×5', {'inner_diameter': 4, 'diameter': 13, 'height': 5}), ('625 · 5×16×5', {'inner_diameter': 5, 'diameter': 16, 'height': 5}), ('626 · 6×19×6', {'inner_diameter': 6, 'diameter': 19, 'height': 6}), ('608 · 8×22×7', {'inner_diameter': 8, 'diameter': 22, 'height': 7}), ('6000 · 10×26×8', {'inner_diameter': 10, 'diameter': 26, 'height': 8}), ('6001 · 12×28×8', {'inner_diameter': 12, 'diameter': 28, 'height': 8}), ('R144 · 1/8 in bore (3.175×6.35×2.778)', {'inner_diameter': 3.175, 'diameter': 6.35, 'height': 2.778}), ('R2 · 1/8 in bore (3.175×9.525×3.969)', {'inner_diameter': 3.175, 'diameter': 9.525, 'height': 3.969}), ('R166 · 3/16 in bore (4.762×9.525×3.175)', {'inner_diameter': 4.762, 'diameter': 9.525, 'height': 3.175}), ('R3 · 3/16 in bore (4.762×12.7×4.978)', {'inner_diameter': 4.762, 'diameter': 12.7, 'height': 4.978}), ('R188 · 1/4 in bore (6.35×12.7×4.762)', {'inner_diameter': 6.35, 'diameter': 12.7, 'height': 4.762}), ('R4 · 1/4 in bore (6.35×15.875×4.978)', {'inner_diameter': 6.35, 'diameter': 15.875, 'height': 4.978}), ('R1810 · 5/16 in bore (7.938×12.7×3.969)', {'inner_diameter': 7.938, 'diameter': 12.7, 'height': 3.969}), ('R6 · 3/8 in bore (9.525×22.225×7.142)', {'inner_diameter': 9.525, 'diameter': 22.225, 'height': 7.142}), ('R8 · 1/2 in bore (12.7×28.575×7.938)', {'inner_diameter': 12.7, 'diameter': 28.575, 'height': 7.938})],
        params=[("diameter", "Outer diameter", 22, 6, 120, "mm"), ("inner_diameter", "Bore", 8, 2, 80, "mm"), ("height", "Width", 7, 2, 40, "mm")],
        build=f"""D=p['diameter']; d=p['inner_diameter']; h=p['height']; w=(D-d)*.2
outer=paint(tube(D,D-2*w,h),{STEEL},'outer ring')
inner=paint(tube(d+2*w,d,h),{STEEL},'inner ring')
shield=paint(tube(D-2*w,d+2*w,h-.6,.3),{BLACK},'shields')
return Compound(children=[outer,inner,shield])"""),
    "linear_bearing": dict(title="Linear bearing", category="Motion", color=STEEL, metallic=.35, density=7000,
        summary="LM-UU ball bushing (LM8UU: 8 × 15 × 24 by default)",
        params=[("diameter", "Outer diameter", 15, 6, 60, "mm"), ("inner_diameter", "Bore", 8, 3, 50, "mm"), ("height", "Length", 24, 8, 120, "mm")],
        build="""D=p['diameter']; h=p['height']
body=tube(D,p['inner_diameter'],h)
for z in (h*.15,h*.8):
    body=body-tube(D+1,D-.9,min(1.1,h*.05),z)
return body"""),
    "shaft_collar": dict(title="Shaft collar", category="Motion", color=BLACK_OXIDE, metallic=.3, density=7850,
        summary="Set-screw collar (8 mm bore by default)",
        sizes=[('3 mm (typical Ø7 × 5)', {'inner_diameter': 3, 'diameter': 7, 'height': 5}), ('4 mm (typical Ø9 × 6)', {'inner_diameter': 4, 'diameter': 9, 'height': 6}), ('5 mm (typical Ø10 × 6)', {'inner_diameter': 5, 'diameter': 10, 'height': 6}), ('6 mm (typical Ø12 × 7)', {'inner_diameter': 6, 'diameter': 12, 'height': 7}), ('8 mm (typical Ø16 × 8)', {'inner_diameter': 8, 'diameter': 16, 'height': 8}), ('10 mm (typical Ø20 × 9)', {'inner_diameter': 10, 'diameter': 20, 'height': 9}), ('1/8 in (typical 5/16 in OD)', {'inner_diameter': 3.175, 'diameter': 7.938, 'height': 5.556}), ('3/16 in (typical 3/8 in OD)', {'inner_diameter': 4.762, 'diameter': 9.525, 'height': 6.35}), ('1/4 in (typical 1/2 in OD)', {'inner_diameter': 6.35, 'diameter': 12.7, 'height': 7.938}), ('3/8 in (typical 3/4 in OD)', {'inner_diameter': 9.525, 'diameter': 19.05, 'height': 9.525}), ('1/2 in (typical 1 in OD)', {'inner_diameter': 12.7, 'diameter': 25.4, 'height': 11.112})],
        params=[("diameter", "Outer diameter", 18, 6, 80, "mm"), ("inner_diameter", "Bore", 8, 2, 60, "mm"), ("height", "Width", 9, 3, 30, "mm")],
        build=f"""D=p['diameter']; h=p['height']
return tube(D,p['inner_diameter'],h)-Pos(0,0,h/2)*Rot(0,90,0)*Cylinder(min(1.5,h*.2),D,{MIN})"""),
    "shaft_coupler": dict(title="Shaft coupler", category="Motion", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Rigid coupler joining two shafts (5 mm to 8 mm by default)",
        sizes=[('5 to 5 mm (Ø14 × 20)', {'bore_diameter': 5, 'inner_diameter': 5, 'diameter': 14, 'height': 20}), ('5 to 8 mm (Ø20 × 25)', {'bore_diameter': 5, 'inner_diameter': 8, 'diameter': 20, 'height': 25}), ('8 to 8 mm (Ø20 × 25)', {'bore_diameter': 8, 'inner_diameter': 8, 'diameter': 20, 'height': 25}), ('1/8 to 1/8 in (typical Ø1/2 × 3/4 in)', {'bore_diameter': 3.175, 'inner_diameter': 3.175, 'diameter': 12.7, 'height': 19.05}), ('1/8 to 1/4 in (typical Ø1/2 × 3/4 in)', {'bore_diameter': 3.175, 'inner_diameter': 6.35, 'diameter': 12.7, 'height': 19.05}), ('1/4 to 1/4 in (typical Ø3/4 × 1 in)', {'bore_diameter': 6.35, 'inner_diameter': 6.35, 'diameter': 19.05, 'height': 25.4}), ('5 mm to 1/4 in (typical Ø3/4 × 1 in)', {'bore_diameter': 5, 'inner_diameter': 6.35, 'diameter': 19.05, 'height': 25.4})],
        params=[("diameter", "Outer diameter", 20, 6, 60, "mm"), ("bore_diameter", "Lower bore", 5, 1, 40, "mm"), ("inner_diameter", "Upper bore", 8, 1, 40, "mm"), ("height", "Length", 25, 6, 80, "mm")],
        build="""D=p['diameter']; h=p['height']
return cyl(D,h)-cyl(p['bore_diameter'],h/2)-cyl(p['inner_diameter'],h/2,h/2)"""),
    "gt2_pulley": dict(title="GT2 pulley", category="Motion", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Timing pulley for 6 mm GT2 belt (20 teeth, 5 mm bore by default)",
        params=[("teeth", "Teeth", 20, 10, 80, "count"), ("bore_diameter", "Bore", 5, 2, 20, "mm"), ("height", "Belt section", 7, 4, 20, "mm"),
                ("hub_diameter", "Hub diameter", 16, 6, 60, "mm"), ("hub_height", "Hub height", 7, 0, 20, "mm")],
        build=f"""n=int(round(p['teeth'])); od=n*2/pi-.508; h=p['height']; hub=p['hub_height']
body=cyl(od+3,1,hub)+cyl(od,h,hub+1)+cyl(od+3,1,hub+1+h)
if hub>0:
    body=body+cyl(p['hub_diameter'],hub)
for i in range(n):
    body=body-Rot(0,0,360*i/n)*Pos(od/2,0,hub+1)*Cylinder(.55,h,{MIN})
return body-cyl(p['bore_diameter'],hub+h+2)"""),
    # ---------------------------------------------------------------- structure
    "extrusion_2020": dict(title="T-slot extrusion", category="Structure", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Aluminium T-slot profile (2020 × 200 mm by default) with a centre bore for an end screw",
        params=[("width", "Profile size", 20, 15, 45, "mm"), ("height", "Length", 200, 10, 2000, "mm"), ("bore_diameter", "Centre bore", 4.2, 2.5, 10, "mm")],
        build="""s=p['width']; L=p['height']
profile=Rectangle(s,s)
for a in (0,90,180,270):
    profile=profile-Rot(0,0,a)*Pos(s/2-s*.045,0)*Rectangle(s*.1,s*.31)
    profile=profile-Rot(0,0,a)*Pos(s/2-s*.1825,0)*Rectangle(s*.185,s*.425)
profile=profile-Circle(p['bore_diameter']/2)
return extrude(profile,amount=L)"""),
    "corner_bracket": dict(title="Corner bracket", category="Structure", color=ALUMINIUM, metallic=.2, density=2700,
        summary="L bracket for 20 mm framing with a screw hole in each leg",
        params=[("width", "Width", 20, 8, 60, "mm"), ("length", "Leg length", 20, 8, 80, "mm"), ("thickness", "Thickness", 3, 1.5, 8, "mm"), ("hole_diameter", "Hole", 5.2, 2, 10, "mm")],
        build=f"""w=p['width']; L=p['length']; t=p['thickness']; r=p['hole_diameter']/2
g=L*.45
base=Pos(L/2-t/2,0,0)*Box(L,w,t,{MIN})
upright=Box(t,w,L,{MIN})
gusset=Pos(t/2,w*.06,t)*Rot(90,0,0)*extrude(make_face(Polyline((0,0),(g,0),(0,g),close=True)),amount=w*.12)
body=base+upright+gusset
body=body-Pos(L*.6,0,0)*Cylinder(r,t,{MIN})-Pos(0,0,L*.6)*Rot(0,90,0)*Pos(0,0,-t)*Cylinder(r,t*2,{MIN})
return body"""),
    # ---------------------------------------------------------------- motors
    "nema17_stepper": dict(title="NEMA 17 stepper motor", category="Motors", color=BLACK, metallic=.2, density=3900, multi=True,
        summary="42 mm stepper (40 mm body, 5 mm shaft, M3 holes on 31 mm) with the shaft on top",
        params=[("width", "Body size", 42.3, 35, 60, "mm"), ("height", "Body length", 40, 20, 80, "mm"), ("shaft_diameter", "Shaft diameter", 5, 3, 8, "mm"),
                ("shaft_length", "Shaft length", 24, 8, 40, "mm"), ("mount_spacing", "Mount hole spacing", 31, 20, 50, "mm"), ("mount_hole_diameter", "Mount hole", 3, 2, 5, "mm")],
        build=f"""w=p['width']; h=p['height']; cap=min(8,h*.2); q=p['mount_spacing']/2
def block(z,hh):
    return Pos(0,0,z)*chamfer(Box(w,w,hh,{MIN}).edges().filter_by(Axis.Z),w*.08)
top=block(h-cap,cap)
for x in (-q,q):
    for y in (-q,q):
        top=top-Pos(x,y,h-4.5)*Cylinder(p['mount_hole_diameter']/2,4.5,{MIN})
parts=[paint(block(0,cap),{SILVER},'end cap'),paint(block(cap,h-2*cap),{BLACK},'stator'),paint(top,{SILVER},'front cap'),
       paint(cyl(22,2,h),{SILVER},'pilot'),paint(cyl(p['shaft_diameter'],p['shaft_length'],h+2),{STEEL},'shaft')]
return Compound(children=parts)"""),
    "n20_gearmotor": dict(title="N20 micro gear motor", category="Motors", color=SILVER, metallic=.3, density=4500, multi=True,
        summary="12 mm metal gear motor with a 3 mm shaft on top (gearbox ratio set in the drive)",
        params=[("height", "Motor length", 15, 10, 25, "mm"), ("shaft_diameter", "Shaft diameter", 3, 2, 4, "mm"), ("shaft_length", "Shaft length", 10, 4, 20, "mm")],
        build=f"""h=p['height']
can=paint(cyl(12,h)&Box(12,10,h,{MIN}),{SILVER},'motor')
box=paint(Pos(0,0,h)*Box(12,10,9,{MIN}),{BRASS},'gearbox')
shaft=paint(cyl(p['shaft_diameter'],p['shaft_length'],h+9),{STEEL},'shaft')
return Compound(children=[can,box,shaft])"""),
    # ---------------------------------------------------------------- electronics
    "ultrasonic_sensor": dict(title="Ultrasonic distance sensor", category="Electronics", color=PCB_BLUE, metallic=0, density=1400, multi=True,
        summary="HC-SR04 style ranger: 45 × 20 mm board with two transducers facing up",
        params=[("width", "Board width", 45, 30, 60, "mm"), ("depth", "Board depth", 20, 15, 30, "mm"), ("height", "Board thickness", 1.6, .8, 3, "mm"),
                ("transducer_diameter", "Transducer diameter", 16, 10, 20, "mm"), ("transducer_height", "Transducer height", 12, 5, 20, "mm")],
        build=f"""w=p['width']; t=p['height']; td=p['transducer_diameter']
board=paint(Box(w,p['depth'],t,{MIN}),{PCB_BLUE},'board')
th=p['transducer_height']
can=cyl(td,th,t)-cyl(td*.8,1,t+th-1)
left=paint(Pos(-w/2+td/2+1.5,0,0)*can,{SILVER},'transducer')
right=paint(Pos(w/2-td/2-1.5,0,0)*can,{SILVER},'transducer')
crystal=paint(Pos(0,p['depth']/2-3,t)*Box(10,3.5,3.5,{MIN}),{SILVER},'crystal')
pins=paint(Pos(0,-p['depth']/2+1.3,t)*Box(10.2,2.5,2.5,{MIN}),{BLACK},'header')
return Compound(children=[board,left,right,crystal,pins])"""),
    "breadboard_half": dict(title="Half breadboard", category="Electronics", color=WHITE, metallic=0, density=900, multi=True,
        summary="400-point solderless breadboard (82.5 × 54.5 mm) with marked power rails",
        params=[("width", "Length", 82.5, 40, 170, "mm"), ("depth", "Width", 54.5, 30, 70, "mm"), ("height", "Height", 8.5, 5, 12, "mm")],
        build=f"""w=p['width']; d=p['depth']; h=p['height']
body=paint(Box(w,d,h,{MIN})-Pos(0,0,h-1)*Box(w,2.5,1,{MIN}),{WHITE},'body')
stripes=[paint(Pos(0,y,h)*Box(w*.9,.6,.05,{MIN}),c,'rail') for y,c in ((d/2-2,(.85,.1,.1)),(d/2-7.5,(.1,.2,.85)),(-d/2+7.5,(.85,.1,.1)),(-d/2+2,(.1,.2,.85)))]
return Compound(children=[body]+stripes)"""),
    "led_5mm": dict(title="5 mm LED", category="Electronics", color=(.95, .08, .06), metallic=0, density=1200, multi=True,
        summary="Through-hole LED with flange and legs (red)",
        params=[("diameter", "Body diameter", 5, 3, 10, "mm"), ("height", "Body height", 8.6, 4, 15, "mm"), ("lead_length", "Lead length", 25, 3, 30, "mm")],
        build=f"""d=p['diameter']; h=p['height']; L=p['lead_length']
dome=cyl(d,h-d/2,L+1)+(Pos(0,0,L+1+h-d/2)*Sphere(d/2)&cyl(d,d/2,L+1+h-d/2))
body=paint(cyl(d*1.16,1,L)+dome,(.95,.08,.06),'lens')
leads=[paint(Pos(x,0,0)*Box(.5,.5,L+.5,{MIN}),{SILVER},'lead') for x in (-1.27,1.27)]
return Compound(children=[body]+leads)"""),
    "tactile_button": dict(title="Tactile push button", category="Electronics", color=BLACK, metallic=0, density=1500, multi=True,
        summary="12 mm tactile switch with a round red cap",
        params=[("width", "Body size", 12, 6, 12, "mm"), ("height", "Body height", 3.6, 2, 6, "mm"), ("cap_diameter", "Cap diameter", 6.8, 3, 11, "mm"), ("cap_height", "Cap height", 3.7, 1, 8, "mm")],
        build=f"""w=p['width']; h=p['height']
body=paint(Box(w,w,h,{MIN}),{BLACK},'body')
cap=paint(cyl(p['cap_diameter'],p['cap_height'],h),(.9,.1,.1),'cap')
return Compound(children=[body,cap])"""),
    # ---------------------------------------------------------------- power
    "cell_18650": dict(title="18650 Li-ion cell", category="Power", color=(.15, .45, .85), metallic=0, density=2700, multi=True,
        summary="Cylindrical cell, 18.6 × 65.2 mm, about 47 g (3.6 V nominal)",
        params=[("diameter", "Diameter", 18.6, 10, 40, "mm"), ("height", "Length", 65.2, 30, 120, "mm")],
        build=f"""d=p['diameter']; h=p['height']
wrap=paint(cyl(d,h-.8),(.15,.45,.85),'wrap')
cap=paint(cyl(d*.55,.8,h-.8),{SILVER},'positive cap')
return Compound(children=[wrap,cap])"""),
    "aa_holder_4": dict(title="4 × AA battery holder", category="Power", color=BLACK, metallic=0, density=1150,
        summary="Flat holder for four AA cells (6 V), cells not included",
        params=[("width", "Length", 62, 55, 70, "mm"), ("depth", "Width", 58, 50, 66, "mm"), ("height", "Height", 15.5, 12, 20, "mm")],
        build=f"""w=p['width']; d=p['depth']; h=p['height']
body=Box(w,d,h,{MIN})
for i in range(4):
    body=body-Pos(0,-d/2+d*(i+.5)/4,h*.62)*Rot(0,90,0)*Cylinder(7.3,w-4,align=(Align.CENTER,Align.CENTER,Align.CENTER))
return body"""),
    # ---------------------------------------------------------------- vehicle
    "caster_ball": dict(title="Ball caster", category="Vehicle", color=BLACK, metallic=0, density=3000, multi=True,
        summary="Ball transfer caster for small robots (12.7 mm ball by default); mount it under the chassis",
        params=[("ball_diameter", "Ball diameter", 12.7, 6, 40, "mm"), ("height", "Overall height", 18, 8, 60, "mm")],
        build=f"""b=p['ball_diameter']; h=max(p['height'],b*.9)
ball=paint(Pos(0,0,b/2)*Sphere(b/2),{STEEL},'ball')
housing=paint(cyl(b*1.6,h-b*.55,b*.55)-Pos(0,0,b/2)*Sphere(b/2+.2),{BLACK},'housing')
flange=paint(Pos(0,0,h-2)*Box(b*3,b*1.3,2,{MIN}),{BLACK},'flange')
return Compound(children=[ball,housing,flange])"""),
}


def validate(kind, v):
    if kind in ("socket_head_screw", "button_head_screw", "hex_bolt") and v["height"] < v["thread_diameter"] * .5:
        raise ValueError("Screw length must be at least half its thread size")
    if kind == "countersunk_screw" and v["height"] < v["thread_diameter"] * 2.2 + 1:
        raise ValueError("Countersunk screw must be longer than its head")
    if kind == "washer" and v["outer_diameter"] < v["inner_diameter"] + 1:
        raise ValueError("Washer needs at least 0.5 mm of ring around the hole")
    if kind == "heat_set_insert" and v["outer_diameter"] < v["bore_diameter"] + 1.2:
        raise ValueError("Insert wall must be at least 0.6 mm")
    if kind in ("hex_standoff", "mf_standoff"):
        size = v.get("bore_diameter", v.get("thread_diameter"))
        if v["across_flats"] < size + 1.2:
            raise ValueError("Standoff wall must be at least 0.6 mm")
    if kind in ("ball_bearing", "linear_bearing", "shaft_collar") and v["inner_diameter"] > v["diameter"] - 3:
        raise ValueError("Bore must leave at least 1.5 mm of ring")
    if kind == "shaft_coupler" and max(v["bore_diameter"], v["inner_diameter"]) > v["diameter"] - 3:
        raise ValueError("Coupler bores must leave at least 1.5 mm of wall")
    if kind == "gt2_pulley" and (v["teeth"] != int(v["teeth"]) or v["bore_diameter"] > v["teeth"] * 2 / 3.14159 - 3
                                 or 0 < v["hub_height"] and v["hub_diameter"] < v["bore_diameter"] + 3):
        raise ValueError("Pulley needs a whole number of teeth and a bore that leaves wall under the teeth and in the hub")
    if kind == "extrusion_2020" and v["bore_diameter"] > v["width"] * .35:
        raise ValueError("Centre bore is too large for the profile")
    if kind == "corner_bracket" and (v["hole_diameter"] > v["width"] - 3 or v["length"] < v["thickness"] * 2 + v["hole_diameter"]):
        raise ValueError("Bracket holes must fit in the legs")
    if kind == "nema17_stepper" and (v["mount_spacing"] + v["mount_hole_diameter"] + 2 > v["width"] or v["height"] < 20):
        raise ValueError("Mount holes must fit on the face")
    if kind == "ultrasonic_sensor" and v["transducer_diameter"] * 2 + 4 > v["width"]:
        raise ValueError("Both transducers must fit on the board")
    if kind == "tactile_button" and v["cap_diameter"] > v["width"]:
        raise ValueError("Cap must fit on the switch body")
