from pathlib import Path
import pytest
from fastapi.testclient import TestClient
from build123d import import_step
from app.main import app
from app import store
from app.executor import run_model_code


def solid(model_id, tmp_path):
    _,code,params=store.load(model_id)
    path=tmp_path/(model_id+".step")
    run_model_code(code,{p['name']:p['value'] for p in params},export_step=path)
    shape=import_step(path)
    assert shape.is_valid
    return shape


def test_finishes_symmetry_and_taper_are_persisted_solids(tmp_path, monkeypatch):
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    base=client.post('/models/local',json={'template':'box','values':{'width':20,'depth':12,'height':15}}).json()
    original=solid(base['model_id'],tmp_path)
    for operation,settings in [('fillet',{'radius_mm':1}),('chamfer',{'edges':'top','radius_mm':1}),('taper',{'angle_deg':3})]:
        response=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':operation,**settings})
        assert response.status_code==201,response.text
        shape=solid(response.json()['model_id'],tmp_path)
        assert 0 < shape.volume < original.volume
        assert len(shape.solids())==1
    response=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'mirror','plane':'YZ','offset_mm':15,'linked':True})
    assert response.status_code==201,response.text
    mirrored=response.json();shape=solid(mirrored['model_id'],tmp_path)
    assert shape.volume==pytest.approx(original.volume*2)
    changed=client.post('/models/'+mirrored['model_id']+'/regenerate',json={'values':{'width':14}})
    assert changed.status_code==200,changed.text
    shape=solid(mirrored['model_id'],tmp_path);bounds=shape.bounding_box()
    assert bounds.min.X+bounds.max.X==pytest.approx(30)
    assert shape.volume==pytest.approx(14*12*15*2)
    assert solid(base['model_id'],tmp_path).volume==pytest.approx(original.volume)
    plate=client.post('/models/features',json={'name':'Asymmetric hole plate','unit':'mm','base':{'kind':'box','width':30,'length':20,'height':4},'features':[{'kind':'hole','diameter':3,'x':-8,'y':0}]}).json()
    symmetry=client.post('/cad/models/'+plate['model_id']+'/operations',json={'operation':'mirror','linked':True,'plane':'YZ','keep_side':'negative'})
    assert symmetry.status_code==201,symmetry.text
    symmetric_plate=solid(symmetry.json()['model_id'],tmp_path)
    from math import pi
    assert symmetric_plate.volume==pytest.approx(30*20*4-2*pi*1.5**2*4,rel=1e-7)
    disabled=client.post('/models/'+mirrored['model_id']+'/regenerate',json={'values':{'op1_enabled':0}})
    assert disabled.status_code==200
    assert solid(mirrored['model_id'],tmp_path).volume==pytest.approx(14*12*15)
    invalid=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'fillet','radius_mm':49})
    assert invalid.status_code==422
    assert solid(base['model_id'],tmp_path).volume==pytest.approx(original.volume)


def test_face_placed_holes_pockets_bosses_and_patterns(tmp_path, monkeypatch):
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    base=client.post('/models/local',json={'template':'box','values':{'width':20,'depth':12,'height':15}}).json()
    original=solid(base['model_id'],tmp_path);b=original.bounding_box();mid_z=(b.min.Z+b.max.Z)/2
    cx,cy=(b.min.X+b.max.X)/2,(b.min.Y+b.max.Y)/2
    cases=[
        # side through-hole across the 20 mm width
        ({'operation':'hole','point_mm':[b.max.X,cy,mid_z],'normal':[1,0,0],'diameter_mm':4,'depth_mm':0},-pi*2**2*20),
        # blind hole in the top
        ({'operation':'hole','point_mm':[cx,cy,b.max.Z],'normal':[0,0,1],'diameter_mm':4,'depth_mm':5},-pi*2**2*5),
        # rounded slot pocket
        ({'operation':'pocket','point_mm':[cx,cy,b.max.Z],'normal':[0,0,1],'length_mm':8,'width_mm':4,'depth_mm':3},-((8-4)*4+pi*2**2)*3),
        # boss pin on the -Y face
        ({'operation':'boss','point_mm':[cx,b.min.Y,mid_z],'normal':[0,-1,0],'diameter_mm':5,'height_mm':6},pi*2.5**2*6),
        # four-hole bolt circle through the height
        ({'operation':'hole','point_mm':[cx,cy,b.max.Z],'normal':[0,0,1],'diameter_mm':2,'depth_mm':0,'count':4,'pattern_radius_mm':4,'clock_deg':45},-4*pi*1*15),
    ]
    for request,delta in cases:
        response=client.post('/cad/models/'+base['model_id']+'/operations',json=request)
        assert response.status_code==201,response.text
        body=response.json();shape=solid(body['model_id'],tmp_path)
        assert len(shape.solids())==1
        assert shape.volume==pytest.approx(original.volume+delta,rel=1e-6),request
        names={p['name'] for p in body['parameters']}
        op=request['operation']
        assert {'op1_'+op+'_x','op1_'+op+'_nx','op1_'+op+'_count'}<=names
    # Placed features stay editable: move the boss and change its diameter.
    boss=client.post('/cad/models/'+base['model_id']+'/operations',json=cases[3][0]).json()
    edited=client.post('/models/'+boss['model_id']+'/regenerate',json={'values':{'op1_boss_diameter':3,'op1_boss_x':cx+4}})
    assert edited.status_code==200,edited.text
    assert solid(boss['model_id'],tmp_path).volume==pytest.approx(original.volume+pi*1.5**2*6,rel=1e-6)
    miss=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'hole','point_mm':[cx,cy,b.max.Z+40],'normal':[0,0,1],'diameter_mm':3,'depth_mm':4})
    assert miss.status_code==422
    floating=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'boss','point_mm':[cx,cy,b.max.Z+40],'normal':[0,0,1],'diameter_mm':3,'height_mm':4})
    assert floating.status_code==422


def test_features_repeat_around_centre_and_mirror_to_corners(tmp_path, monkeypatch):
    """Quad frame: one 4-hole motor mount (16 x 19 class bolt circle) repeated 4x around the centre
    gives all 16 holes in one feature. Car chassis: one boss mirrored to four corners."""
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    frame=client.post('/models/local',json={'template':'box','values':{'width':150,'depth':150,'height':4}}).json()
    plate=solid(frame['model_id'],tmp_path);b=plate.bounding_box()
    cx,cy=(b.min.X+b.max.X)/2,(b.min.Y+b.max.Y)/2
    mount={'operation':'hole','point_mm':[cx+60,cy,b.max.Z],'normal':[0,0,1],'diameter_mm':3.2,'depth_mm':0,
           'count':4,'pattern_radius_mm':8,'clock_deg':45,'repeat':4,'center_mm':[cx,cy]}
    response=client.post('/cad/models/'+frame['model_id']+'/operations',json=mount)
    assert response.status_code==201,response.text
    body=response.json();shape=solid(body['model_id'],tmp_path)
    assert shape.volume==pytest.approx(plate.volume-16*pi*1.6**2*4,rel=1e-6)
    assert {'op1_hole_repeat','op1_hole_mirror','op1_hole_cx','op1_hole_cy'}<=({p['name'] for p in body['parameters']})
    # Editable afterwards: a hexacopter is one number away.
    hexa=client.post('/models/'+body['model_id']+'/regenerate',json={'values':{'op1_hole_repeat':6}})
    assert hexa.status_code==200,hexa.text
    assert solid(body['model_id'],tmp_path).volume==pytest.approx(plate.volume-24*pi*1.6**2*4,rel=1e-6)
    chassis=client.post('/models/local',json={'template':'box','values':{'width':160,'depth':100,'height':5}}).json()
    base=solid(chassis['model_id'],tmp_path);b=base.bounding_box()
    cx,cy=(b.min.X+b.max.X)/2,(b.min.Y+b.max.Y)/2
    corner={'operation':'boss','point_mm':[cx+60,cy+35,b.max.Z],'normal':[0,0,1],'diameter_mm':6,'height_mm':8,
            'mirror_axes':'xy','center_mm':[cx,cy]}
    response=client.post('/cad/models/'+chassis['model_id']+'/operations',json=corner)
    assert response.status_code==201,response.text
    shape=solid(response.json()['model_id'],tmp_path)
    assert shape.volume==pytest.approx(base.volume+4*pi*3**2*8,rel=1e-6)
    tops=sorted((round(f.center().X-cx),round(f.center().Y-cy)) for f in shape.faces() if abs(f.center().Z-(b.max.Z+8))<1e-6)
    assert tops==[(-60,-35),(-60,35),(60,-35),(60,35)]


def test_sketch_plane_profiles_cut_and_extrude(tmp_path, monkeypatch):
    """HSET-04: a profile drawn on a plane lined up with the part is pushed in (cut) or pulled
    out (extrusion layered on the face); planes may be tilted; sizes stay editable."""
    from math import pi, sqrt
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    base=client.post('/models/local',json={'template':'box','values':{'width':40,'depth':30,'height':20}}).json()
    original=solid(base['model_id'],tmp_path);b=original.bounding_box()
    cx,cy=(b.min.X+b.max.X)/2,(b.min.Y+b.max.Y)/2
    top={'operation':'profile','point_mm':[cx,cy,b.max.Z],'normal':[0,0,1],'x_dir':[1,0,0]}
    cases=[
        ({**top,'profile':'circle','diameter_mm':10,'extrude_mm':-6},-pi*5**2*6),
        ({**top,'profile':'rectangle','width_mm':12,'length_mm':8,'extrude_mm':5},12*8*5),
        ({**top,'profile':'polygon','diameter_mm':10,'sides':6,'extrude_mm':4},3*sqrt(3)/2*5**2*4),
        ({**top,'profile':'freehand','points_mm':[[-5,-5],[6,-4],[0,7]],'extrude_mm':-3},-(abs((6+5)*(7+5)-(0+5)*(-4+5))/2)*3),
        # sketch on the +X side face; x direction along Y: a 6 x 4 window cut 5 deep
        ({'operation':'profile','point_mm':[b.max.X,cy,(b.min.Z+b.max.Z)/2],'normal':[1,0,0],'x_dir':[0,1,0],
          'profile':'rectangle','width_mm':6,'length_mm':4,'extrude_mm':-5},-6*4*5),
    ]
    for request,delta in cases:
        response=client.post('/cad/models/'+base['model_id']+'/operations',json=request)
        assert response.status_code==201,response.text
        body=response.json();shape=solid(body['model_id'],tmp_path)
        assert len(shape.solids())==1
        assert shape.volume==pytest.approx(original.volume+delta,rel=1e-6),request
    # layered: extrude a block on top, then extrude again on the new block's face
    first=client.post('/cad/models/'+base['model_id']+'/operations',json={**top,'profile':'rectangle','width_mm':20,'length_mm':10,'extrude_mm':8}).json()
    second=client.post('/cad/models/'+first['model_id']+'/operations',json={**top,'point_mm':[cx,cy,b.max.Z+8],'profile':'circle','diameter_mm':6,'extrude_mm':5})
    assert second.status_code==201,second.text
    layered=solid(second.json()['model_id'],tmp_path)
    assert layered.volume==pytest.approx(original.volume+20*10*8+pi*9*5,rel=1e-6)
    assert layered.bounding_box().max.Z==pytest.approx(b.max.Z+13)
    # editable: deepen the first cut
    cut=client.post('/cad/models/'+base['model_id']+'/operations',json=cases[0][0]).json()
    edited=client.post('/models/'+cut['model_id']+'/regenerate',json={'values':{'op1_profile_extrude':-10,'op1_profile_diameter':8}})
    assert edited.status_code==200,edited.text
    assert solid(cut['model_id'],tmp_path).volume==pytest.approx(original.volume-pi*16*10,rel=1e-6)
    # a sketch off the part neither cuts nor floats
    for extrude in (-4,4):
        miss=client.post('/cad/models/'+base['model_id']+'/operations',json={**top,'point_mm':[cx,cy,b.max.Z+30],'extrude_mm':extrude})
        assert miss.status_code==422
    crossing=client.post('/cad/models/'+base['model_id']+'/operations',json={**top,'profile':'freehand','points_mm':[[-5,-5],[5,5],[5,-5],[-5,5]],'extrude_mm':-2})
    assert crossing.status_code==422


def test_new_parts_from_sketches_and_hand_paths(tmp_path, monkeypatch):
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    block=client.post('/cad/profiles',json={'profile':'rectangle','width_mm':40,'length_mm':25,'height_mm':6,'corner_mm':0})
    assert block.status_code==201,block.text
    names={p['name'] for p in block.json()['parameters']}
    assert {'width','depth','height'}<=names
    shape=solid(block.json()['model_id'],tmp_path)
    assert shape.volume==pytest.approx(40*25*6) and shape.bounding_box().size.X==pytest.approx(40)
    freehand=client.post('/cad/profiles',json={'profile':'freehand','points_mm':[[0,0],[30,0],[30,20],[10,25]],'height_mm':5})
    assert freehand.status_code==201,freehand.text
    assert solid(freehand.json()['model_id'],tmp_path).volume>0
    # a hand-drawn path: a wavy arc in space
    path=[[x,8*((x/10)%2-1)**2,x*.4] for x in range(0,61,4)]
    rod=client.post('/cad/sweeps',json={'path_mm':path,'diameter_mm':4})
    assert rod.status_code==201,rod.text
    rod_shape=solid(rod.json()['model_id'],tmp_path)
    assert len(rod_shape.solids())==1 and rod_shape.volume>pi*4*60
    # a sweep joined to a part: a handle starting on the top face
    base=client.post('/models/local',json={'template':'box','values':{'width':40,'depth':30,'height':20}}).json()
    b=solid(base['model_id'],tmp_path).bounding_box()
    arc=[[-15,0,b.max.Z-1],[-12,0,b.max.Z+10],[0,0,b.max.Z+16],[12,0,b.max.Z+10],[15,0,b.max.Z-1]]
    handle=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'sweep','path_mm':arc,'diameter_mm':5})
    assert handle.status_code==201,handle.text
    joined=solid(handle.json()['model_id'],tmp_path)
    assert len(joined.solids())==1 and joined.bounding_box().max.Z>b.max.Z+15
    floating=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'sweep','path_mm':[[0,0,b.max.Z+20],[10,0,b.max.Z+30]],'diameter_mm':3})
    assert floating.status_code==422


def test_helices_spirals_threads_export_single_solids(tmp_path,monkeypatch):
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    for kind in ['helix','spiral','thread']:
        result=client.post('/cad/curves',json={'kind':kind,'pitch_mm':1.25 if kind=='thread' else 4,'wire_diameter_mm':1,'turns':2,'length_mm':6})
        assert result.status_code==201,result.text
        shape=solid(result.json()['model_id'],tmp_path)
        assert len(shape.solids())==1 and shape.volume>0
        if kind=='thread':
            bounds=shape.bounding_box()
            assert bounds.size.Z==pytest.approx(6,abs=1e-5)
            assert bounds.size.X==pytest.approx(8,abs=.02)
    bad=client.post('/cad/curves',json={'kind':'helix','pitch_mm':1,'wire_diameter_mm':2})
    assert bad.status_code==422


def test_shell_array_and_revolve(tmp_path, monkeypatch):
    """Common CAD features from the tool survey: shell, linear / circular arrays, revolve."""
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    box=client.post('/models/local',json={'template':'box','values':{'width':40,'depth':30,'height':20}}).json()
    full=solid(box['model_id'],tmp_path).volume
    cup=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'shell','thickness_mm':2,'open_face':'top'})
    assert cup.status_code==201,cup.text
    assert any(p['name'].endswith('_shell_thickness') for p in cup.json()['parameters'])
    walls=solid(cup.json()['model_id'],tmp_path)
    assert walls.volume==pytest.approx(full-36*26*18,rel=.01)
    assert client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'shell','thickness_mm':16}).status_code==422
    row=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'array','count':3,'axis':'x','spacing_mm':30})
    assert row.status_code==201,row.text
    rowed=solid(row.json()['model_id'],tmp_path)
    assert rowed.volume==pytest.approx(full*3-2*10*30*20,rel=.01) and rowed.bounding_box().size.X==pytest.approx(100)
    ring=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'array','array_mode':'circular','count':4,'center_mm':[40,0]})
    assert ring.status_code==201,ring.text
    assert len(solid(ring.json()['model_id'],tmp_path).solids())>=1
    knob=client.post('/cad/revolves',json={'points_mm':[[0,0],[15,0],[15,8],[8,12],[8,25],[0,25]]})
    assert knob.status_code==201,knob.text
    turned=solid(knob.json()['model_id'],tmp_path)
    assert turned.bounding_box().size.X==pytest.approx(30,abs=.05) and turned.volume>pi*8*8*25


def test_combine_parts_union_cut_intersect(tmp_path, monkeypatch):
    """Booleans between stored parts (Tinkercad hole shapes, Fusion Combine), including a library
    part whose own helper names must not clash with the base part's code."""
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    box=client.post('/models/local',json={'template':'box','values':{'width':40,'depth':30,'height':20}}).json()
    pin=client.post('/models/local',json={'template':'cylinder','values':{'diameter':10,'height':100}}).json()
    identity=[1,0,0,0, 0,1,0,0, 0,0,1,0]
    cut=client.post('/cad/models/'+box['model_id']+'/combine',json={'tool_id':pin['model_id'],'mode':'cut','matrix':identity})
    assert cut.status_code==201,cut.text
    assert solid(cut.json()['model_id'],tmp_path).volume==pytest.approx(40*30*20-pi*25*20,rel=.01)
    assert any(p['name'].endswith('_combine_mode') for p in cut.json()['parameters'])
    common=client.post('/cad/models/'+box['model_id']+'/combine',json={'tool_id':pin['model_id'],'mode':'intersect','matrix':identity})
    assert common.status_code==201,common.text
    assert solid(common.json()['model_id'],tmp_path).volume==pytest.approx(pi*25*20,rel=.01)
    gear=client.post('/components',json={'kind':'gear_spur','values':{'module':1,'teeth':20}})
    assert gear.status_code==201,gear.text
    joined=client.post('/cad/models/'+cut.json()['model_id']+'/combine',json={'tool_id':gear.json()['model_id'],'mode':'union','matrix':[1,0,0,60, 0,1,0,0, 0,0,1,0]})
    assert joined.status_code==201,joined.text
    assert len(solid(joined.json()['model_id'],tmp_path).solids())>=2
    assert client.post('/cad/models/'+box['model_id']+'/combine',json={'tool_id':'nope','mode':'cut','matrix':identity}).status_code==404


def test_lofts_between_sketch_planes(tmp_path, monkeypatch):
    """VR sketch loft: sections on their own planes in the first plane's frame. Two squares make a
    frustum (the top one drawn on a plane facing back, so its outline runs the other way round);
    a circle to a square gives one valid solid."""
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    square=lambda a:[[a/2,a/2],[-a/2,a/2],[-a/2,-a/2],[a/2,-a/2]]
    frustum=client.post('/cad/lofts',json={'sections':[
        {'points_mm':square(20),'origin_mm':[0,0,0],'normal':[0,0,1],'x_dir':[1,0,0]},
        {'points_mm':square(10),'origin_mm':[0,0,30],'normal':[0,0,-1],'x_dir':[1,0,0]}]})
    assert frustum.status_code==201,frustum.text
    assert any(p['name']=='ruled' for p in frustum.json()['parameters'])
    shape=solid(frustum.json()['model_id'],tmp_path)
    assert len(shape.solids())==1
    assert shape.volume==pytest.approx(30/3*(400+100+(400*100)**.5),rel=1e-3)
    assert shape.bounding_box().size.Z==pytest.approx(30,abs=1e-3)
    transition=client.post('/cad/lofts',json={'sections':[
        {'profile':'circle','diameter_mm':20,'origin_mm':[0,0,0],'normal':[0,0,1],'x_dir':[1,0,0]},
        {'points_mm':square(16),'origin_mm':[0,0,25],'normal':[0,0,1],'x_dir':[1,0,0]}]})
    assert transition.status_code==201,transition.text
    shape=solid(transition.json()['model_id'],tmp_path)
    assert shape.is_valid and len(shape.solids())==1
    assert 25*256<shape.volume<25*pi*100
    one=client.post('/cad/lofts',json={'sections':[{'points_mm':square(10)}]})
    assert one.status_code==422
    flat=client.post('/cad/lofts',json={'sections':[{'points_mm':square(10)},{'points_mm':[[0,0],[1,0]],'origin_mm':[0,0,5]}]})
    assert flat.status_code==422
