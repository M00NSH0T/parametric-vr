import json
from fastapi.testclient import TestClient
from starlette.responses import JSONResponse
from app.main import app
from app import runtime_control
from app.mcp_server import LocalMCPBoundary


def test_actual_mcp_transport_and_runtime_acknowledgement(monkeypatch):
    monkeypatch.setattr(runtime_control,'RUNTIMES',{})
    monkeypatch.setattr(runtime_control,'COMMANDS',{})
    with TestClient(app,base_url='http://127.0.0.1:8001') as client:
        headers={'Accept':'application/json, text/event-stream'}
        sequence=0
        def rpc(method,params=None):
            nonlocal sequence
            sequence+=1
            response=client.post('/mcp/',headers=headers,json={'jsonrpc':'2.0','id':sequence,'method':method,'params':params or {}})
            assert response.status_code==200,response.text
            return response.json()['result']
        initialized=rpc('initialize',{'protocolVersion':'2025-11-25','capabilities':{},'clientInfo':{'name':'pytest-workshop','version':'1'}})
        assert initialized['serverInfo']['name']=='Parametric VR Workshop'
        tools=rpc('tools/list')['tools']
        names={tool['name'] for tool in tools}
        assert {'cad_modify','workshop_dimension','workshop_mate','workshop_analysis','workshop_acquisition','hardware_catalog'}<=names
        def data(result):return result.get('structuredContent') or json.loads(result['content'][0]['text'])
        catalog=rpc('tools/call',{'name':'hardware_catalog','arguments':{}})
        assert len(data(catalog)['parts'])>=12
        offline=rpc('tools/call',{'name':'workshop_create','arguments':{'template':'box'}})
        assert offline['isError']
        client.post('/runtime/testunity/poll',json={'snapshot':{'selected_id':None},'results':[]})
        submitted=data(rpc('tools/call',{'name':'workshop_create','arguments':{'template':'box'}}))
        assert submitted['status']=='queued'
        command_id=submitted['command_id']
        dispatched=client.post('/runtime/testunity/poll',json={'snapshot':{},'results':[]}).json()['commands']
        assert dispatched[0]['command_id']==command_id
        assert client.post('/runtime/testunity/poll',json={'snapshot':{},'results':[]}).json()['commands']==[]
        assert data(rpc('tools/call',{'name':'workshop_result','arguments':{'command_id':command_id}}))['status']=='running'
        client.post('/runtime/anotherunity/poll',json={'snapshot':{},'results':[{'command_id':command_id,'result':{'selected_id':'forged'}}]})
        assert runtime_control.result(command_id)['status']=='running'
        client.post('/runtime/testunity/poll',json={'snapshot':{'selected_id':'created'},'results':[{'command_id':command_id,'result':{'selected_id':'created'}}]})
        completed=data(rpc('tools/call',{'name':'workshop_result','arguments':{'command_id':command_id}}))
        assert completed['status']=='completed' and completed['result']['selected_id']=='created'
        assert client.post('/mcp/',headers={**headers,'Origin':'https://untrusted.example'},json={}).status_code==403


def test_mcp_remote_boundary_and_finite_commands(monkeypatch):
    async def endpoint(scope,receive,send):await JSONResponse({'ok':True})(scope,receive,send)
    boundary=LocalMCPBoundary(endpoint)
    monkeypatch.delenv('PARAMETRICVR_MCP_TOKEN',raising=False)
    remote=TestClient(boundary,client=('192.168.1.42',12345))
    assert remote.post('/').status_code==403
    monkeypatch.setenv('PARAMETRICVR_MCP_TOKEN','test-only-token')
    assert remote.post('/',headers={'Authorization':'Bearer test-only-token'}).status_code==200
    import pytest
    with pytest.raises(ValueError):runtime_control.enqueue('dimension',{'value':float('nan')})
