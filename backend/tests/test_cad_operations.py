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
