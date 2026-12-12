"""Gaze line-of-sight check for every door edge (both directions) against walls, door headers, open door leaves
and approximate furniture boxes (copied from Runtime/HouseBuilder.cs by hand; update them when furniture moves).
Usage: python3 tools/sightline_check.py   (LAYOUT env var overrides the layout path)"""
import json, math, itertools
L=json.load(open(__import__('os').environ.get('LAYOUT', 'UnityProject/Assets/MM806/Resources/house_layout.json')))
N={n['id']:n for n in L['nodes']}; D={d['id']:d for d in L['doors']}
T=L['wall_thickness']; H=L['wall_height']; DH=2.05
def aabb(cx,cy,cz,sx,sy,sz,name): return (cx-sx/2,cx+sx/2,cy-sy/2,cy+sy/2,cz-sz/2,cz+sz/2,name)
walls=[]
for w in L['walls']:
    x1,z1,x2,z2=w['x1'],w['z1'],w['x2'],w['z2']
    if z1==z2: walls.append((min(x1,x2)-T/2,max(x1,x2)+T/2,0,H,z1-T/2,z1+T/2,'wall z=%g [%g,%g]'%(z1,x1,x2)))
    else: walls.append((x1-T/2,x1+T/2,0,H,min(z1,z2)-T/2,max(z1,z2)+T/2,'wall x=%g [%g,%g]'%(x1,z1,z2)))
for d in L['doors']:
    if d['tutorial']: continue
    if d['axis']=='x': walls.append((d['hinge_x']-T/2,d['hinge_x']+d['width']+T/2,DH,H,d['hinge_z']-T/2,d['hinge_z']+T/2,'header '+d['id']))
    else: walls.append((d['hinge_x']-T/2,d['hinge_x']+T/2,DH,H,d['hinge_z']-T/2,d['hinge_z']+d['width']+T/2,'header '+d['id']))
def leaf(d,opened):
    w=d['width']; hx,hz=d['hinge_x'],d['hinge_z']
    # local along axis, rotate by 90*swing about Y if open: (x,z)->(x cos+z sin, -x sin + z cos)
    a=(1,0) if d['axis']=='x' else (0,1)
    th=math.radians(90*d['swing']) if opened else 0
    ax=a[0]*math.cos(th)+a[1]*math.sin(th); az=-a[0]*math.sin(th)+a[1]*math.cos(th)
    ax,az=round(ax),round(az)
    cx=hx+ax*w/2; cz=hz+az*w/2
    sx = (w-0.04) if ax!=0 else 0.05; sz=(w-0.04) if az!=0 else 0.05
    return aabb(cx,DH/2,cz,sx,DH,sz,'leaf '+d['id']+(' open' if opened else ' closed'))
furn=[aabb(0.4,.43,6.55,.65,.86,1.3,'Counter'),aabb(4.62,1.05,5.62,.6,2.1,1.1,'Pantry'),aabb(4.62,.9,7.0,.65,1.8,.6,'Fridge'),
      aabb(2.2,.22,8.2,.45,.44,1.1,'Bench'),aabb(4.6,.45,8.55,.62,.9,.62,'Washer'),aabb(3.95,.45,8.55,.62,.9,.62,'Dryer')]
# visual-only approximations of CC0 models (no colliders)
vis=[aabb(.38,.43,5.55,.55,.86,.6,'stove~'),aabb(2.6,.36,1.9,2.0,.72,.9,'sofa~'),aabb(2.0,.22,3.1,.8,.45,.8,'coffee~'),
     aabb(3.7,.47,4.62,.8,.95,.4,'TV~'),aabb(.36,1.0,3.4,.4,2.0,1.0,'bookshelf~'),aabb(4.5,.42,4.5,.5,.84,.5,'plant~'),
     aabb(.25,.3,8.6,.2,.6,.2,'extinguisher~'),aabb(.78,1.3,7.22,.52,.86,.16,'coatR'),aabb(1.2,1.28,7.22,.52,.86,.16,'coatB'),
     aabb(.99,.2,7.12,.42,.4,.34,'rubber_boots~'),
     # v4 detail layer (HouseDetail.cs / HouseBuilder.cs): items taller than 0.5 m inside the house
     aabb(.25,1.8,5.6,.35,.7,.7,'upperCabinetS'),aabb(.25,1.8,7.0,.35,.7,.5,'upperCabinetN'),aabb(.29,1.405,5.55,.43,.09,.62,'hood'),
     aabb(4.74,.9,7.84,.38,1.8,.72,'laundryShelves~'),aabb(2.9,.275,8.72,.45,.55,.42,'trashbag~'),
     aabb(6.765,.47,8.15,.34,.94,.94,'shoeCabinet'),aabb(5.225,.45,8.1,.3,.9,.9,'console'),
     aabb(10.97,.3,6.25,1.9,.6,1.5,'bed'),aabb(11.89,.62,6.25,.06,1.02,1.54,'headboard'),aabb(11.62,.3,5.32,.45,.6,.42,'nightstand~'),
     aabb(1.12,.45,1.85,.5,.9,.5,'sideTable+lamp~'),aabb(.4,.47,2.62,.5,.95,.5,'plant04~'),
     aabb(9.4,.45,4.7,.84,.9,.48,'vanity'),aabb(8.0,.4,4.7,.4,.8,.5,'toilet')]
def ray_box(o,d,b):
    tmin,tmax=-1e9,1e9
    for i,(lo,hi) in enumerate([(b[0],b[1]),(b[2],b[3]),(b[4],b[5])]):
        if abs(d[i])<1e-12:
            if o[i]<lo or o[i]>hi: return None
        else:
            t1=(lo-o[i])/d[i]; t2=(hi-o[i])/d[i]
            tmin=max(tmin,min(t1,t2)); tmax=min(tmax,max(t1,t2))
    if tmax<max(tmin,0): return None
    return max(tmin,0)
def center(d):
    return (d['hinge_x']+d['width']/2,d['hinge_z']) if d['axis']=='x' else (d['hinge_x'],d['hinge_z']+d['width']/2)
def room(x,z):
    for r in L['rooms']:
        if r['x1']<=x<=r['x2'] and r['z1']<=z<=r['z2']: return r['name']
    return 'outside'
def marker_pos(cur,tgt,door):
    f=(N[cur]['x'],N[cur]['z']); h=(N[tgt]['x'],N[tgt]['z']); c=center(door)
    if math.dist(h,c)>0.8:
        dx,dz=c[0]-f[0],c[1]-f[1]; l=math.hypot(dx,dz)
        if l>0.1: return (c[0]+dx/l*.9,c[1]+dz/l*.9),True
    return h,False
print('Directed door edges:')
for e in L['edges']:
    if not e['door']: continue
    door=D[e['door']]
    for cur,tgt in [(e['a'],e['b']),(e['b'],e['a'])]:
        if e['blocked']:
            f=(N[cur]['x'],N[cur]['z']); c=center(door); dx,dz=f[0]-c[0],f[1]-c[1]; l=math.hypot(dx,dz)
            print(f'{cur}->{tgt} {door["id"]} BLOCKED: approach marker at ({c[0]+dx/l*.75:.2f},{c[1]+dz/l*.75:.2f}) room={room(c[0]+dx/l*.75,c[1]+dz/l*.75)}')
            continue
        (mx,mz),moved=marker_pos(cur,tgt,door)
        mb=aabb(mx,.35,mz,.9,.7,.9,'marker')
        obst=walls+furn+[leaf(door,True)]+[leaf(dd,False) for dd in L['doors'] if dd['id']!=door['id']]
        clip=[o[6] for o in walls+furn+vis if not(o[1]<mb[0] or o[0]>mb[1] or o[5]<mb[4] or o[4]>mb[5] or o[3]<0.0 or o[2]>0.06) and abs(mx-(o[0]+o[1])/2)<0.3+(o[1]-o[0])/2 and abs(mz-(o[4]+o[5])/2)<0.3+(o[5]-o[4])/2]
        out=[]
        for eh in (0.9,1.2,1.45,1.6):   # 0.9 = STAY LOW (v4)
            eye=(N[cur]['x'],eh,N[cur]['z'])
            ok=0;tot=0;okc=None;okvis=0;blockers={}
            pts=[(mx+a,y,mz+b) for a in [-.4,-.2,0,.2,.4] for b in [-.4,-.2,0,.2,.4] for y in [.05,.35,.65]]
            for p in pts:
                d=tuple(p[i]-eye[i] for i in range(3)); te=ray_box(eye,d,mb)
                if te is None: continue
                tot+=1
                hits=[(ray_box(eye,d,o),o[6]) for o in obst]; hits=[h for h in hits if h[0] is not None and h[0]<te]
                if not hits: ok+=1
                else:
                    nm=min(hits)[1]; blockers[nm]=blockers.get(nm,0)+1
            # disc visual: points on disc r<=.3 y=.03
            dv=0;dt=0
            for r in (0,.15,.29):
                for k in range(12 if r else 1):
                    a=2*math.pi*k/12; p=(mx+r*math.cos(a),.03,mz+r*math.sin(a)); d=tuple(p[i]-eye[i] for i in range(3))
                    hits=[ray_box(eye,d,o) for o in obst+vis]; dt+=1
                    if not any(h is not None and h<0.999 for h in hits): dv+=1
            out.append(f'eye{eh}: gaze {ok}/{tot} disc_vis {dv}/{dt} blk={blockers}')
        print(f'{cur}->{tgt} {door["id"]} moved={moved} marker=({mx:.2f},{mz:.2f}) room={room(mx,mz)} (target room {room(N[tgt]["x"],N[tgt]["z"])}) overlaps={clip}')
        for o in out: print('   ',o)
