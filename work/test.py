import sqlite3,subprocess,os,json,datetime
from pathlib import Path
root=Path('work/alerts/test-home').resolve()
(root/'sessions').mkdir(parents=True,exist_ok=True)
db=sqlite3.connect(root/'state_5.sqlite')
db.executescript('CREATE TABLE IF NOT EXISTS threads(id,rollout_path, updated_at, archived,originator,thread_source,creator_account_id,updated_at_ms,name,title); CREATE TABLE IF NOT EXISTS thread_read_receipts(thread_id,first_unread_turn);')
def probe(n,u,abort=False):
 db.execute('DELETE FROM threads');db.execute('DELETE FROM thread_read_receipts')
 now=datetime.datetime.now(datetime.timezone.utc)
 for i in range(10):
  path=root/'sessions'/('%d.jsonl'%i)
  with path.open('w') as f:
   for key in (['task_started'] if i<n or i==9 else ['task_started','turn_aborted' if abort else 'task_complete']):
    f.write(json.dumps(dict(timestamp=now.isoformat(),ordinal=2,type='event_msg',payload=dict(type=key)),separators=(',',':'))+'\n')
   if i==0:
    win1=dict(used_percent=21.0,window_minutes=300,resets_at=int(now.timestamp())+(600 if n else -5))
    win2=dict(used_percent=64.0,window_minutes=10080,resets_at=int(now.timestamp())+9600)
    limits=dict(limit_id='codex',primary=win1 if u else win2,secondary=win2 if u else None)
    f.write(json.dumps(dict(timestamp=now.isoformat(),type='event_msg',payload=dict(type='token_count',info=dict(count='0'*400),rate_limits=limits)),separators=(',',':'))+'\n')
  db.execute('INSERT INTO threads VALUES(?,?,?,?,?,?,?,?,?,?)',(i,str(path),int(now.timestamp()),0,'Codex Desktop','subagent' if i==9 else 'user','test',0,None,'Test'))
  db.execute('INSERT INTO thread_read_receipts VALUES(?,?)',(i,'id' if i<u or i==9 else None))
 db.commit()
 result=root/'check.txt'
 subprocess.run(['work/live/Kalton.exe','--probe',str(result)],env=dict(os.environ,CODEX_HOME=str(root)),check=True)
 values=result.read_text().split()
 assert list(map(int,values[:2]))==[n,u],values
 assert values[-2:]==[("79" if u and n else "-1"),"36"],values
 print(n,u,abort,values)
for pair in [(0,0),(1,2),(3,4),(6,3),(0,1,True)]:probe(*pair)
