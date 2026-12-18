"""Choose continuous principal roads for the expanded 万里山河 model.

All coordinates are in the source atlas. Edge identifiers always refer to
the *filtered* road list. Neither the paths nor the simulation are modified.
"""
from collections import defaultdict
from heapq import heappop, heappush
from math import dist, inf, radians, sin, cos

# Province kinds in the campaign data. The port shares the ferry site kind.
CITY, PASS, FERRY = 0, 7, 8


def _foot(p, a, b):
    x,y=b[0]-a[0],b[1]-a[1]
    f=((p[0]-a[0])*x+(p[1]-a[1])*y)/max(x*x+y*y,1e-12)
    t=min(1.,max(0.,f))
    return a[0]+x*t,a[1]+y*t


def nearest_trunk(paths, selected, point):
    """Return path ID, starting segment vertex ID, and projected XY point."""
    def options():
        for i in selected:
            for j,(a,b) in enumerate(zip(paths[i],paths[i][1:])):
                q=_foot(point,a,b)
                yield dist(q,point),i,j,q
    return min(options())[1:]


def _sites(paths, records):
    # The original road packet has no endpoint IDs on the main ways.
    # Match town entrances to the actual surveyed landings at water sites.
    towns={tuple(r[:2]):r[3][0] for r in records if not r[4]}
    stops={tuple(p) for path in paths if not hasattr(path,'section')
           for p in (path[0],path[-1])}
    kinds={}
    for site,k in towns.items():
        if site in stops:
            kinds[site]=k
        elif k==FERRY:
            land=min(stops,key=lambda p:(dist(site,p),p))
            if dist(land,site)>7 or land in kinds:
                raise ValueError(('Missing ferry landing',site))
            kinds[land]=k
        else:
            raise ValueError(('Missing road entrance',site))
    if len(kinds)!=len(towns):
        raise ValueError('Town entrances were not unique')
    return kinds


def _crossings(paths, ends, props):
    # Rank the actual alignment across both bridgeheads, not just a road
    # passing close to a riverside pier. A nearby parallel road remains local.
    bins=defaultdict(set)
    for i in ends:
        for a,b in zip(paths[i],paths[i][1:]):
            for x in range(int(min(a[0],b[0])//20),int(max(a[0],b[0])//20)+1):
                for y in range(int(min(a[1],b[1])//20),int(max(a[1],b[1])//20)+1):
                    bins[x,y].add(i)
    counts=defaultdict(int)
    for chunk in props:
        for key,x,_,z,rot,sx,_,_ in chunk:
            if key not in ('Bridge','ArchBridge'):continue
            u,v=int(x//20),int(-z//20)
            nearby={i for j in range(u-1,u+2) for k in range(v-1,v+2) for i in bins.get((j,k),())}
            axis=(4.7*sx*cos(radians(rot)),4.7*sx*sin(radians(rot)))
            probes=[(x+t*axis[0],-z+t*axis[1]) for t in (-1,0,1)]
            def score(i):
                path=paths[i]
                d=[min(dist(p,_foot(p,a,b)) for a,b in zip(path,path[1:])) for p in probes]
                return d[1]+.4*(d[0]+d[2]),i
            if nearby:
                cost,i=min(map(score,nearby))
                if cost<4.25:counts[i]+=1
    return counts


def _walk(graph, root, keep=None, target=None):
    distances={root:0.}
    parent={}
    heap=[(0.,root)]
    while heap:
        cost,u=heappop(heap)
        if cost>distances[u]:continue
        if u==target:break
        for v,i,w in graph[u]:
            if keep is not None and i not in keep:continue
            d=cost+w
            if d<distances.get(v,inf):
                distances[v]=d
                parent[v]=(u,i)
                heappush(heap,(d,v))
    return distances,parent


def _path(parent,u,v):
    while v!=u:
        v,i=parent[v]
        yield i


def _network(paths,records,props):
    kinds=_sites(paths,records)
    ends={i:(tuple(p[0]),tuple(p[-1])) for i,p in enumerate(paths)
          if tuple(p[0]) in kinds and tuple(p[-1]) in kinds}
    bridges=_crossings(paths,ends,props)
    graph=defaultdict(list)
    for i,(a,b) in ends.items():
        path=paths[i]
        length=sum(dist(q,r) for q,r in zip(path,path[1:]))
        # Keep major roads direct. Prefer existing engineered river crossings.
        w=(length+.22*max(0,len(path)-2))*(.80 if i in bridges else 1.)
        graph[a].append((b,i,w))
        graph[b].append((a,i,w))
    terminals={p for p,v in kinds.items() if v in (CITY,PASS,FERRY)}
    cities={p for p in terminals if kinds[p]==CITY}
    home=nearest_trunk(paths,ends,(186,450))[0]
    terminals.update(ends[home])
    routes={u:_walk(graph,u) for u in sorted(terminals)}
    if any(len(d)!=len(kinds) for d,_ in routes.values()):
        raise ValueError('Incomplete arterial source graph')

    # Explicit long-haul postal roads spanning each third of the atlas.
    def city(x,y):
        return min(cities,key=lambda p:(dist((x,y),p),p))
    trunk=set()
    for u,v in ([(city(0,y),city(1200,y)) for y in (118,405,691)] +
                [(city(x,0),city(x,800)) for x in (225,600,945)]):
        trunk.update(_path(routes[u][1],u,v))
    selected=trunk | {home}

    # Join all seats, passes and landings over the shortest-path metric,
    # reusing intermediate stops that have already been incorporated.
    leader={q:q for q in graph}
    def find(u):
        while leader[u]!=u:
            leader[u]=leader[leader[u]]
            u=leader[u]
        return u
    def link(i):
        a,b=ends[i]
        leader[find(a)]=find(b)
        selected.add(i)
    for i in sorted(selected):link(i)
    pairs=sorted((routes[u][0][v],u,v) for u in terminals for v in terminals if u<v)
    for cost,u,v in pairs:
        if find(u)!=find(v):
            for i in _path(routes[u][1],u,v):link(i)

    # Bypass excessive detours between neighbouring district seats. Each
    # added route closes a loop with existing trunks, with a sparse-road cap.
    for cost,u,v in pairs:
        if cost>149 or len(selected)>=360:break
        if CITY not in (kinds[u],kinds[v]):continue
        if _walk(graph,u,selected,v)[0][v]>3.2*cost:
            selected.update(_path(routes[u][1],u,v))
    reached=_walk(graph,min(terminals),selected)[0]
    if not terminals.issubset(reached) or any(a not in reached or b not in reached
                                            for i,(a,b) in ends.items() if i in selected):
        raise ValueError('Disconnected arterial route')
    return selected,trunk


def trunk_routes(paths,records,props):
    """IDs of the connected highway network, excluding individual farm paths."""
    return _network(paths,records,props)[0]


def highway_tiers(paths,records,props):
    """Optional hierarchy. 2 for cross-country ways, 1 for regional highways."""
    selected,trunk=_network(paths,records,props)
    return {i:(2 if i in trunk else 1) for i in sorted(selected)}
