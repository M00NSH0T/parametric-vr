"""Bounded command/acknowledgement bridge to connected Unity workbenches."""
import copy
import json
import threading
import time
import uuid
from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, ConfigDict, Field

router=APIRouter(prefix='/runtime',tags=['AI workbench bridge'])
LOCK=threading.RLock()
RUNTIMES={}
COMMANDS={}
MAX_COMMANDS=256


class Heartbeat(BaseModel):
    model_config=ConfigDict(extra='forbid',allow_inf_nan=False)
    snapshot: dict=Field(default_factory=dict)
    results: list[dict]=Field(default_factory=list,max_length=16)


@router.post('/{runtime_id}/poll')
def poll(runtime_id:str,req:Heartbeat):
    if not runtime_id.isalnum() or len(runtime_id)>64:raise HTTPException(422,'Invalid runtime identity')
    try:
        if len(json.dumps(req.model_dump(),allow_nan=False))>1024*1024:raise ValueError()
    except ValueError as exc:raise HTTPException(422,'Runtime snapshot must contain finite values and fit within 1 MiB') from exc
    with LOCK:
        now=time.time()
        RUNTIMES[runtime_id]={'runtime_id':runtime_id,'seen_at':now,'snapshot':req.snapshot}
        for result in req.results:
            command=COMMANDS.get(result.get('command_id'))
            if command and command['runtime_id']==runtime_id and command['status']=='running':
                command.update(status='failed' if result.get('error') else 'completed',result=result.get('result'),error=result.get('error'),finished_at=now)
        # One command at a time keeps selection-dependent UI operations ordered.
        running=[c for c in COMMANDS.values() if c['runtime_id']==runtime_id and c['status']=='running']
        for c in running:
            if now-c['started_at']>240:c.update(status='failed',error='Unity action exceeded its execution deadline; inspect workspace before retrying')
        if any(c['status']=='running' for c in running):return {'commands':[]}
        pending=next((c for c in COMMANDS.values() if c['runtime_id']==runtime_id and c['status']=='queued'),None)
        if pending:
            pending.update(status='running',started_at=now)
            return {'commands':[dict(command_id=pending['command_id'],action=pending['action'],payload=pending['payload'])]}
        return {'commands':[]}


def inspect(runtime_id=''):
    with LOCK:
        now=time.time()
        active=[dict(copy.deepcopy(r),online=now-r['seen_at']<12) for r in RUNTIMES.values()]
        return next((r for r in active if r['runtime_id']==runtime_id),None) if runtime_id else {'runtimes':active}


def enqueue(action,payload,runtime_id=''):
    if len(json.dumps(payload,allow_nan=False))>65536:raise ValueError('Command exceeds 64 KiB')
    with LOCK:
        active=[r for r in RUNTIMES.values() if time.time()-r['seen_at']<12 and (not runtime_id or r['runtime_id']==runtime_id)]
        if len(active)!=1:raise ValueError('Connect one running Unity workbench, or specify runtime_id when multiple are connected')
        if len([c for c in COMMANDS.values() if c['status'] in ('queued','running')])>=32:raise ValueError('Runtime command queue is full')
        while len(COMMANDS)>=MAX_COMMANDS:
            old=next((key for key,c in COMMANDS.items() if c['status'] not in ('queued','running')),None)
            if old is None:break
            del COMMANDS[old]
        command_id=uuid.uuid4().hex
        COMMANDS[command_id]=dict(command_id=command_id,runtime_id=active[0]['runtime_id'],action=action,payload=copy.deepcopy(payload),status='queued',created_at=time.time())
        return {'command_id':command_id,'status':'queued','note':'Use workshop_result; success requires acknowledgement from Unity.'}


def result(command_id):
    with LOCK:
        c=COMMANDS.get(command_id)
        if not c:raise ValueError('Unknown or expired command ID')
        return copy.deepcopy(c)
