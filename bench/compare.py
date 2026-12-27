"""Run with Python 3 after BuildProbes.ps1. Emits no device names, paths or app names."""
import csv, io, json, os, statistics, subprocess, time, threading
from pathlib import Path

folder=Path(__file__).resolve().parent/'out'
versions=['baseline','candidate']
runs=[]
def run(ver,tool,*args):
    binary=folder/ver/(tool+'.exe')
    start=time.perf_counter()
    with subprocess.Popen([str(binary),*map(str,args)],text=True,stdout=subprocess.PIPE,
                          creationflags=subprocess.CREATE_NO_WINDOW) as p:
        watchdog=threading.Timer(95,p.kill)
        watchdog.start()
        try:
            first=p.stdout.readline()
            elapsed=(time.perf_counter()-start)*1000
            tail=p.communicate()[0]
        finally:
            watchdog.cancel()
            watchdog.join()
        if p.returncode: raise RuntimeError((tool,p.returncode,first,tail))
    return first+tail,elapsed

def life(ver,seconds):
    s,elapsed=run(ver,'Lifecycle',seconds)
    v={'process_to_ready_ms':elapsed}
    for line in s.splitlines():
        v.update({k:float(val) for k,val in (p.split('=') for p in line.split()[1:])})
    assert v['hwnd_released']==1
    return v

def collect(ver,i):
    row={'build':ver,'pair':i}
    for tool,args in [('RenderBench',[24]),('Collectors',[])]:
        data,_=run(ver,tool,*args)
        for line in csv.DictReader(io.StringIO(data)):
            name=line.pop('metric')
            row[name]={k:float(v) for k,v in line.items()}
    for mode in ['sparse','idle','dense']:
        data,_=run(ver,'GpuReplay',64,512,mode)
        row['gpu_'+mode]=json.loads(data)
    return row

def checkpoint(name,data):
    path=folder/name
    temp=path.with_suffix('.tmp')
    temp.write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
    os.replace(temp,path)

if __name__=='__main__':
    # Warm both binaries before OS fluctuation can bias the first trial.
    for ver in versions:life(ver,0)
    records=[]
    for i in range(6):
        for ver in versions[::1 if i%2==0 else -1]:
            case=collect(ver,i+1)
            case['startup']=life(ver,0)
            runs.append(case)
            checkpoint('pairs.json',runs)
            print('Finished',i+1,ver,flush=True)
    for mode in ['sparse','idle','dense']:
        assert len({r['gpu_'+mode]['digest'] for r in runs})==1
    for ver in versions+versions[::-1]:
        records.append({'build':ver,**life(ver,12)})
        checkpoint('idle.json',records)
    for metric in ['startup','first_wpf_layout','home_layout','settings_home_roundtrip',
                   'changed_sample_layout','unchanged_sample_layout','changed_sample_raster',
                   'meters_home_cycle','full_metrics','totals_only','system_accent_100','audio_read',
                   'gpu_sparse','gpu_dense','gpu_idle']:
        if not all(metric in row for row in runs):continue
        for stat in ['process_to_ready_ms','managed_ms','p50_ms','p95_ms','alloc_bytes_per_op','p50_us','p95_us','bytes_per_replay']:
            if stat not in runs[0][metric]:continue
            a,b=[statistics.median(row[metric][stat] for row in runs if row['build']==v) for v in versions]
            print(metric,stat,round(a,6),round(b,6),round(100*(b/a-1),1) if a else '-')
