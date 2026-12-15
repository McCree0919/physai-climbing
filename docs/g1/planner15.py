"""Enumerate candidate rim pairs and choose a successor from the measured stance."""
from layout13 import bounds, parse
from planner14 import LANES
from math import isfinite

EPS=1e-9
MAX_SHIFT=.10


def valid_main(b):
    return b['kind']=='largeCrate' and b['yaw'] in (0,180)


def rims(center):
    return [v for v in LANES if abs(v-center)<=.255+EPS]


def geometry_key(b):
    return (*b['center'],b['kind'],b['yaw'])


def paths(layout,dy):
    """Small acyclic support graph. A node needs a feasible successor to be useful."""
    data=parse(layout)
    boxes=sorted(data['boxes'],key=geometry_key)
    if not 1<=len(boxes)<=6 or dy not in (0.,.05,-.05):
        raise ValueError('Choose 1 to 6 crates and a supported starting position.')
    target=next(b for b in boxes if b['id']==data['target'])
    sx,sy,_=data['start']
    sy+=dy
    goal=target['center']
    top=bounds(target)[1][2]
    edges=[]
    for b in boxes:
        lo,hi=bounds(b)
        if lo[2]>EPS:
            continue
        d=round(lo[0]-sx,9)
        y=round(b['center'][1]-sy,9)
        if not (.22-EPS<=d<=.455+EPS and abs(y)<=(hi[1]-lo[1])*.5+.35):
            continue
        edges.append(dict(box=b['id'],height=hi[2],d=d,y=y,step=round(top-hi[2],9),to_goal=False))
    if not valid_main(target) or top not in (.75,1.5):
        return [],edges,'The target must be a forward-facing large crate with its top at 0.75 or 1.50 m.'
    options=[]
    for edge in edges:
        b=next(b for b in boxes if b['id']==edge['box'])
        if not valid_main(b) or not rims(edge['y']):
            edge['reject']='too_high_next' if edge['step']>.75 else 'no_first_pair'
            continue
        cfg=dict(d=edge['d'],lower=edge['y'])
        main={'crate':b['id']}
        if top==.75:
            if b!=target:
                edge['reject']='not_target'
                continue
        else:
            front=bounds(b)[0][0]
            ux=round(bounds(target)[0][0]-front,9)
            uy=round(goal[1]-sy,9)
            if not .48<=ux<=.635:
                edge['reject']='reach_x'
                continue
            supporters=[k for k in boxes if valid_main(k) and k!=b and
                        abs(k['center'][2]-.375)<EPS and
                        .75-EPS<=bounds(k)[0][0]-front<=ux+.375+EPS and
                        abs(k['center'][0]-goal[0])<=.375+EPS and
                        abs(k['center'][1]-goal[1])<=.5+EPS]
            if not supporters or not rims(uy):
                edge['reject']='no_supported_upper_pair'
                continue
            base=min(supporters,key=lambda k: (abs(k['center'][1]-goal[1]),geometry_key(k)))
            main.update(base2=base['id'],crate2=target['id'])
            cfg.update(base=round(base['center'][1]-sy,9),base_x=round(bounds(base)[0][0]-front,9),
                       upper=ux,shift=uy)
        extras=[k for k in boxes if k['id'] not in main.values()]
        main.update({'extra'+str(i):k['id'] for i,k in enumerate(extras)})
        pairs=transitions(cfg,dy)
        edge['to_goal']=bool(pairs)
        if pairs:
            options.append(dict(roles=main,cfg=cfg,pairs=pairs))
        else:
            edge['reject']='too_far_laterally'
    return options,edges,'' if options else 'No feasible route. Check the starting distance, rim width, lateral offset between levels and base support.'


def transitions(cfg,dy):
    """Coordinates in metres, relative to the start. Each hand is 245 mm off centre."""
    out=[]
    for lo in rims(cfg['lower']):
        for hi in (rims(cfg['shift']) if 'upper' in cfg else [None]):
            delta=round(abs(hi-lo),9) if hi is not None else 0.
            if delta>MAX_SHIFT+EPS:
                continue
            # On transfer the feet return to zero yaw before touchdown.
            # Half width of the sole touch site is 46 mm (collision spheres fit within 35).
            if hi is not None and abs(hi-cfg['lower'])+.1185+.046>.5+EPS:
                continue
            a=.255-abs(lo-cfg['lower'])
            b=.255-abs(hi-cfg['shift']) if hi is not None else a
            out.append(dict(lane=lo,upper_lane=hi,travel=delta,margin=round(min(a,b),9),
                            upper_margin=round(b,9),foot_margin=round(min(a,b)+.0465,9),
                            goal=round(abs(hi+dy) if hi is not None else abs(lo-cfg['lower']),9)))
    return out


def rank(p):
    if p['travel']==0.:
        return (1,p['margin'],-p['goal'],-abs(p['lane']),p['lane'])
    # Reserve a few millimetres on both rims when possible, then keep the step short.
    return (0,min(.005,p['margin']),-p['travel'],-p['goal'],p['margin'],p['lane'])


def preview(layout,start_y=0.):
    paths_found,edges,issue=paths(layout,start_y)
    if not paths_found:
        return dict(ok=False,reason=issue,roles={},lane=None,upper_lane=None,pairs=[],graph=edges)
    best=max(paths_found,key=lambda p:rank(max(p['pairs'],key=rank)))
    chosen=max(best['pairs'],key=rank)
    return dict(ok=True,reason='',**best,lane=chosen['lane'],upper_lane=chosen['upper_lane'],
                graph=edges,route_count=len(paths_found),
                must_turn=all(x['lane']*x['upper_lane']<0 for x in best['pairs']) if 'upper' in best['cfg'] else False)


def successor(plan,feedback,*,fixed=False,denied=()):
    """Rebuild admissible second placements from the actual two-foot stance."""
    loads=feedback['load_n']
    feet=feedback['stance']
    y=sum(v[1] for v in feet)/2
    if not (all(isfinite(v) and v>12 for v in loads) and feedback['unlocked'] and
            0<=feedback['speed']<.08 and all(abs(f[2]-.75)<.018 for f in feet)):
        return None,[],'unstable_stance'
    current=plan['lane']
    candidates=[]
    for p in transitions(plan['cfg'],plan.get('start_y',0.)):
        h=p['upper_lane']
        if p['lane']!=current or h in denied or (fixed and h!=current):
            continue
        displacement=abs(h-y)
        if displacement>MAX_SHIFT+.008 or any(abs(h+(1-2*i)*.1185-plan['cfg']['lower'])>.454+EPS
                                            for i in (0,1)):
            continue
        # Protect the supporting toe from leaving the lower platform. A low
        # measured load on the stance side raises the cost of moving farther.
        support=loads[1-int(current<0)]
        cost=round(displacement*(1.+max(0.,100.-support)/320.),8)
        candidates.append(dict(**p,from_feet=round(displacement,8),support_n=support,cost=cost))
    if not candidates:
        return None,[],'no_successor'
    def key(p):
        return (min(p['upper_margin'],.005),-p['cost'],-p['goal'],p['upper_margin'],p['upper_lane'])
    pick=max(candidates,key=key)
    return pick['upper_lane'],candidates,'selected'
