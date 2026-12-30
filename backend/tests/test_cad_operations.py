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


def test_round_and_bevel_edges_picked_by_pointing(tmp_path, monkeypatch):
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    base=client.post('/models/local',json={'template':'box','values':{'width':60,'depth':40,'height':30}}).json()
    original=solid(base['model_id'],tmp_path)
    top=original.bounding_box().max.Z;front=original.bounding_box().min.Y;right=original.bounding_box().max.X
    # Two top edges picked a little off the edge (as a VR ray hit lands), rounded 5 mm.
    picked=[[0,front+1,top-.5],[right-.8,0,top]]
    response=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'fillet','edges':'picked','edge_points_mm':picked,'radius_mm':5})
    assert response.status_code==201,response.text
    rounded=solid(response.json()['model_id'],tmp_path)
    assert original.volume-rounded.volume==pytest.approx((1-pi/4)*25*100,rel=.03)
    beveled=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'chamfer','edges':'picked','edge_points_mm':picked[:1],'radius_mm':4})
    assert beveled.status_code==201,beveled.text
    # A point in the middle of a face is not near any edge; a bevel bigger than the part does not fit.
    away=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'fillet','edges':'picked','edge_points_mm':[[0,0,top]],'radius_mm':2})
    assert away.status_code==422 and 'pick the edges again' in away.text
    huge=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'chamfer','edges':'picked','edge_points_mm':picked,'radius_mm':45})
    assert huge.status_code==422 and 'smaller size' in huge.text
    empty=client.post('/cad/models/'+base['model_id']+'/operations',json={'operation':'fillet','edges':'picked','radius_mm':2})
    assert empty.status_code==422


def test_full_round_end_and_ring_grooves(tmp_path, monkeypatch):
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    # A round of exactly half the bar's 12 mm width gives a full-round (stadium) end.
    bar=client.post('/models/local',json={'template':'box','values':{'width':112,'depth':12,'height':6}}).json()
    b=solid(bar['model_id'],tmp_path).bounding_box()
    mid=(b.min.Z+b.max.Z)/2;ends=[[b.max.X,b.min.Y,mid],[b.max.X,b.max.Y,mid]]
    full=client.post('/cad/models/'+bar['model_id']+'/operations',json={'operation':'fillet','edges':'picked','edge_points_mm':ends,'radius_mm':6})
    assert full.status_code==201,full.text
    rounded=solid(full.json()['model_id'],tmp_path)
    assert 112*12*6-rounded.volume==pytest.approx((1-pi/4)*36*2*6,rel=.01)
    # Outside groove round a piston's side: 1.5 wide, 1 deep, 5 mm below the crown.
    piston=client.post('/models/local',json={'template':'cylinder','values':{'diameter':20,'height':16}}).json()
    before=solid(piston['model_id'],tmp_path).volume
    groove={'operation':'groove','point_mm':[10,0,11],'normal':[1,0,0],'width_mm':1.5,'depth_mm':1}
    response=client.post('/cad/models/'+piston['model_id']+'/operations',json=groove)
    assert response.status_code==201,response.text
    names={p['name'] for p in response.json()['parameters']}
    assert {'op1_groove_width','op1_groove_depth','op1_groove_z'}<=names
    grooved=solid(response.json()['model_id'],tmp_path)
    assert before-grooved.volume==pytest.approx(pi*(10**2-9**2)*1.5,rel=.01)
    assert grooved.bounding_box().size.Z==pytest.approx(16)
    # Inside groove in a bore (normal toward the axis), and the errors a user can hit.
    tube=client.post('/models/local',json={'template':'tube','values':{'outer_diameter':30,'inner_diameter':20,'height':20}}).json()
    tube_before=solid(tube['model_id'],tmp_path).volume
    inside=client.post('/cad/models/'+tube['model_id']+'/operations',json={'operation':'groove','point_mm':[0,10,10],'normal':[0,-1,0],'width_mm':2,'depth_mm':1})
    assert inside.status_code==201,inside.text
    assert tube_before-solid(inside.json()['model_id'],tmp_path).volume==pytest.approx(pi*(11**2-10**2)*2,rel=.01)
    flat=client.post('/models/local',json={'template':'box','values':{'width':20,'depth':20,'height':10}}).json()
    no_round=client.post('/cad/models/'+flat['model_id']+'/operations',json={'operation':'groove','point_mm':[10,0,5],'normal':[1,0,0],'width_mm':2,'depth_mm':1})
    assert no_round.status_code==422 and 'round face' in no_round.text
    too_deep=client.post('/cad/models/'+piston['model_id']+'/operations',json={**groove,'depth_mm':12})
    assert too_deep.status_code==422 and 'radius' in too_deep.text


def test_face_edges_pull_face_and_hole_types(tmp_path, monkeypatch):
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    box=client.post('/models/local',json={'template':'box','values':{'width':20,'depth':20,'height':10}}).json()
    shape=solid(box['model_id'],tmp_path);b=shape.bounding_box();cx,cy=(b.min.X+b.max.X)/2,(b.min.Y+b.max.Y)/2
    top={'point_mm':[cx+3,cy-2,b.max.Z],'normal':[0,0,1]}
    # Round every edge of the top face in one pick: four edges, the size unchanged, less material.
    rounded=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'fillet','edges':'face','radius_mm':2,**top})
    assert rounded.status_code==201,rounded.text
    r=solid(rounded.json()['model_id'],tmp_path)
    assert r.bounding_box().size.Z==pytest.approx(10) and r.volume<shape.volume-4*(1-pi/4)*4*16*.9
    assert len([f for f in r.faces() if f.geom_type.name!='PLANE'])>=4
    # A cylinder's round side: its two rims are rounded, its seam is not touched.
    cyl=client.post('/models/local',json={'template':'cylinder','values':{'diameter':20,'height':16}}).json()
    side=client.post('/cad/models/'+cyl['model_id']+'/operations',json={'operation':'chamfer','edges':'face','radius_mm':1,'point_mm':[10,0,8],'normal':[1,0,0]})
    assert side.status_code==201,side.text
    assert solid(side.json()['model_id'],tmp_path).volume==pytest.approx(pi*100*16-2*.5*(2*pi*(10-1/3)),rel=.005)
    # Pull the top face up 5 mm and push it down 3 mm.
    up=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'pull','distance_mm':5,**top})
    assert up.status_code==201,up.text
    assert {'op1_pull_distance','op1_pull_x'}<={p['name'] for p in up.json()['parameters']}
    assert solid(up.json()['model_id'],tmp_path).volume==pytest.approx(20*20*15)
    down=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'pull','distance_mm':-3,**top})
    assert down.status_code==201 and solid(down.json()['model_id'],tmp_path).volume==pytest.approx(20*20*7)
    through=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'pull','distance_mm':-12,**top})
    assert through.status_code==422 and 'try less' in through.text
    side_pick=client.post('/cad/models/'+cyl['model_id']+'/operations',json={'operation':'pull','distance_mm':2,'point_mm':[10,0,8],'normal':[1,0,0]})
    assert side_pick.status_code==422 and 'pick it again' in side_pick.text
    # Counterbore and countersink holes through the 10 mm height.
    hole={'operation':'hole','point_mm':[cx,cy,b.max.Z],'normal':[0,0,1],'diameter_mm':4,'depth_mm':0}
    cbore=client.post('/cad/models/'+box['model_id']+'/operations',json={**hole,'hole_type':'counterbore','head_diameter_mm':8,'head_depth_mm':3})
    assert cbore.status_code==201,cbore.text
    assert {'op1_hole_type','op1_hole_head_diameter','op1_hole_head_depth'}<={p['name'] for p in cbore.json()['parameters']}
    assert shape.volume-solid(cbore.json()['model_id'],tmp_path).volume==pytest.approx(pi*4*10+pi*(16-4)*3,rel=.01)
    csk=client.post('/cad/models/'+box['model_id']+'/operations',json={**hole,'hole_type':'countersink'})
    assert csk.status_code==201,csk.text
    assert shape.volume-solid(csk.json()['model_id'],tmp_path).volume==pytest.approx(pi*4*10+pi*32/3,rel=.01)
    plain=client.post('/cad/models/'+box['model_id']+'/operations',json=hole)
    assert 'op1_hole_type' not in {p['name'] for p in plain.json()['parameters']}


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
    # through all: a 10 mm circle cut 1 mm deep with through set goes clean through the 20 mm box
    through=client.post('/cad/models/'+base['model_id']+'/operations',json={**top,'profile':'circle','diameter_mm':10,'extrude_mm':-1,'through':True})
    assert through.status_code==201,through.text
    through_id=through.json()['model_id']
    assert solid(through_id,tmp_path).volume==pytest.approx(original.volume-pi*25*20,rel=1e-6)
    # and stays through when the box is made taller (the sketch plane moves with the new top)
    taller=client.post('/models/'+through_id+'/regenerate',json={'values':{'height':50,'op1_profile_z':b.min.Z+50}})
    assert taller.status_code==200,taller.text
    assert solid(through_id,tmp_path).volume==pytest.approx(40*30*50-pi*25*50,rel=1e-6)
    # turned off again it is the 1 mm cut it was drawn as
    shallow=client.post('/models/'+through_id+'/regenerate',json={'values':{'op1_profile_through':0}})
    assert shallow.status_code==200,shallow.text
    assert solid(through_id,tmp_path).volume==pytest.approx(40*30*50-pi*25*1,rel=1e-6)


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
    # HSET-39 (owner): Join makes one part. A gear 60 mm away is refused rather than left as a second piece inside it;
    # one overlapping the box's end joins into a single solid.
    apart=client.post('/cad/models/'+cut.json()['model_id']+'/combine',json={'tool_id':gear.json()['model_id'],'mode':'union','matrix':[1,0,0,60, 0,1,0,0, 0,0,1,0]})
    assert apart.status_code==422 and "don't touch" in apart.text
    joined=client.post('/cad/models/'+cut.json()['model_id']+'/combine',json={'tool_id':gear.json()['model_id'],'mode':'union','matrix':[1,0,0,25, 0,1,0,0, 0,0,1,0]})
    assert joined.status_code==201,joined.text
    assert len(solid(joined.json()['model_id'],tmp_path).solids())==1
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


def test_hollow_open_faces_multi_face_and_cut_out(tmp_path, monkeypatch):
    from math import pi
    monkeypatch.setattr(store,"STORE_DIR",tmp_path/"models")
    client=TestClient(app)
    box=client.post('/models/local',json={'template':'box','values':{'width':20,'depth':20,'height':10}}).json()
    shape=solid(box['model_id'],tmp_path);b=shape.bounding_box();cx,cy=(b.min.X+b.max.X)/2,(b.min.Y+b.max.Y)/2
    top=([cx+3,cy-2,b.max.Z],[0,0,1]);bottom=([cx+3,cy-2,b.min.Z],[0,0,-1]);side=([b.max.X,cy+1,b.min.Z+5],[1,0,0])
    def hollow(model,faces,thickness=2):
        body={'operation':'shell','thickness_mm':thickness,'open_face':'picked' if faces else 'none',
              'face_points_mm':[p for p,_ in faces],'face_normals':[n for _,n in faces]}
        return client.post('/cad/models/'+model['model_id']+'/operations',json=body)
    # A cube can be a sealed box, a 5-sided box, a 4-sided tube, or open on any faces picked.
    for faces,volume in (([],4000-16*16*6),([top],4000-16*16*8),([top,bottom],4000-16*16*10),([top,side],4000-18*16*8)):
        r=hollow(box,faces);assert r.status_code==201,r.text
        h=solid(r.json()['model_id'],tmp_path)
        assert len(h.solids())==1 and h.volume==pytest.approx(volume,rel=.002),(len(faces),h.volume)
    assert {'op1_shell_thickness','op1_shell_open'}<={p['name'] for p in r.json()['parameters']}
    assert hollow(box,[],thickness=6).status_code==422
    # Complex shapes: a box with rounded corners, and a cylinder opened at the top into a cup.
    rounded=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'fillet','edges':'vertical','radius_mm':4}).json()
    cup_box=hollow(rounded,[top],thickness=1);assert cup_box.status_code==201,cup_box.text
    rb=solid(rounded['model_id'],tmp_path);hb=solid(cup_box.json()['model_id'],tmp_path)
    assert len(hb.solids())==1 and hb.volume<rb.volume*.5
    cyl=client.post('/models/local',json={'template':'cylinder','values':{'diameter':20,'height':16}}).json()
    cb=solid(cyl['model_id'],tmp_path).bounding_box()
    cup=hollow(cyl,[([0,1,cb.max.Z],[0,0,1])],thickness=1);assert cup.status_code==201,cup.text
    assert solid(cup.json()['model_id'],tmp_path).volume==pytest.approx(pi*(100*16-81*15),rel=.01)
    # Several faces at once: Round rounds the edges of both, Pull moves both.
    both={'face_points_mm':[top[0],side[0]],'face_normals':[top[1],side[1]]}
    one=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'fillet','edges':'face','radius_mm':1,'point_mm':top[0],'normal':top[1]})
    two=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'fillet','edges':'face','radius_mm':1,'point_mm':top[0],'normal':top[1],**both})
    assert one.status_code==201 and two.status_code==201,two.text
    rounds=lambda m:len([f for f in solid(m.json()['model_id'],tmp_path).faces() if f.geom_type.name!='PLANE'])
    assert rounds(two)>rounds(one)
    pulled=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'pull','distance_mm':2,'point_mm':top[0],'normal':top[1],**both})
    assert pulled.status_code==201,pulled.text
    assert solid(pulled.json()['model_id'],tmp_path).volume==pytest.approx(4000+20*20*2+20*10*2)
    # A sketch on the top pulled out but kept a cut removes the boss standing on that face, not the box.
    boss=client.post('/cad/models/'+box['model_id']+'/operations',json={'operation':'boss','point_mm':[cx,cy,b.max.Z],'normal':[0,0,1],'diameter_mm':6,'height_mm':8}).json()
    assert solid(boss['model_id'],tmp_path).volume==pytest.approx(4000+pi*9*8,rel=.01)
    sketch={'operation':'profile','profile':'rectangle','point_mm':[cx,cy,b.max.Z],'normal':[0,0,1],'x_dir':[1,0,0],'width_mm':12,'length_mm':12,'corner_mm':0,'extrude_mm':15}
    out=client.post('/cad/models/'+boss['model_id']+'/operations',json={**sketch,'cut':True})
    assert out.status_code==201,out.text
    assert solid(out.json()['model_id'],tmp_path).volume==pytest.approx(4000,rel=.002)
    added=client.post('/cad/models/'+boss['model_id']+'/operations',json=sketch)
    assert added.status_code==201 and solid(added.json()['model_id'],tmp_path).volume>4000+12*12*14
    nothing=client.post('/cad/models/'+box['model_id']+'/operations',json={**sketch,'cut':True})
    assert nothing.status_code==422 and 'reaches nothing' in nothing.text



def test_scale_feature_grows_the_part_in_proportion():
    """HSET-39: Scale is a history feature; the part keeps its shape and grows from its base."""
    from build123d import Box, Align
    from app.cad_ops_runtime import apply_operation
    box = Box(60, 40, 30, align=(Align.CENTER, Align.CENTER, Align.MIN))
    grown = apply_operation(box, "scale", {"enabled": 1, "percent": 200})
    size = grown.bounding_box().size
    assert (round(size.X, 6), round(size.Y, 6), round(size.Z, 6)) == (120, 80, 60)
    assert abs(grown.bounding_box().min.Z) < 1e-9 and abs(grown.volume - box.volume * 8) < 1e-6


def test_join_refuses_parts_that_do_not_touch():
    """HSET-39: a cone resting on a box joins into one solid; a 0.5 mm gap is refused instead of two pieces."""
    import pytest
    from build123d import Box, Cone, Align, Pos
    from app.cad_ops_runtime import combine_shapes
    box = Box(60, 40, 30, align=(Align.CENTER, Align.CENTER, Align.MIN))
    on_top = Pos(0, 0, 30) * Cone(15, 0, 40, align=(Align.CENTER, Align.CENTER, Align.MIN))
    joined = combine_shapes(box, on_top, 0)
    assert len(joined.solids()) == 1 and joined.is_valid
    with pytest.raises(ValueError, match="don't touch"):
        combine_shapes(box, Pos(0, 0, 30.5) * Cone(15, 0, 40, align=(Align.CENTER, Align.CENTER, Align.MIN)), 0)
