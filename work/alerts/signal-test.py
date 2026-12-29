"""End-to-end check with an isolated home, local fake task, and the real relay."""
import tempfile,datetime as dt,json,sqlite3,subprocess,os,uuid
from pathlib import Path
exe=Path(__file__).resolve().parent.parent/'live'
with tempfile.TemporaryDirectory(prefix="kalton_",dir=Path(__file__).resolve().parent) as root:
    home=Path(root)
    events=home/'sessions'/'sample.jsonl';events.parent.mkdir()
    thread=str(uuid.uuid4());turn=str(uuid.uuid4())
    opts=dict(os.environ,LOCALAPPDATA=str(home),CODEX_HOME=str(home))
    db=sqlite3.connect(home/'state_5.sqlite')
    db.executescript("create table threads(id,rollout_path,updated_at,archived,originator,thread_source,creator_account_id,updated_at_ms,name,title);create table thread_read_receipts(thread_id,first_unread_turn);")
    now=lambda:dt.datetime.now(dt.timezone.utc)
    db.execute("insert into threads values(?,?,?,0,'Codex Desktop','user','TEST',0,NULL,'Test')",(thread,str(events),int(now().timestamp())))
    db.commit();db.close()
    def emit(**msg):
        with events.open('a',encoding='utf8') as f:f.write(json.dumps(dict(timestamp=now().isoformat(),type='event_msg',payload=msg),separators=(',',':'))+'\n')
    def check(n):
        fn=home/'probe.txt'
        subprocess.run([exe/'Kalton.exe','--probe',fn],env=opts,check=True,timeout=6)
        assert int(fn.read_text().split()[0])==n,fn.read_text()
    emit(type="task_started",turn_id=turn)
    check(1)
    event=dict(session_id=thread,turn_id=turn,tool_name='Bash',hook_event_name='PermissionRequest',tool_input=dict(command="PRIVATE TEST"))
    r=subprocess.run([exe/'KaltonNotice.exe'],input=json.dumps(event).encode(),capture_output=True,timeout=3,env=opts,check=True)
    assert not r.stdout and not r.stderr
    text=(home/'Kalton'/'Notices'/(thread+'.wait')).read_text()
    assert text.split('|')[0]==turn and 'PRIVATE' not in text
    check(0)
    emit(type='item_completed',item={'type':'CommandExecution','status':'completed'})
    check(1)
    emit(type='task_complete',turn_id=turn,error={'message':'simulated'})
    check(0)
    print('OK: running -> approval wait -> resumed -> failed, zero hook output')
