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
