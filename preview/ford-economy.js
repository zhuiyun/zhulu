// 双河谷 · 10 Hz。模拟数据全部在战局内，工时、收入余数及订单编号随存档保留。
const FordEconomy = (() => {
  'use strict';
  const TICKS = 10, MINUTE = 60 * TICKS, MAX_QUEUE = 3;
  const trade = Object.freeze({
    northFood: 40, southMetal: 12, trainingBonus: 25,
    guildFood: 20, guildMetal: 5, guildPeriod: 30 * TICKS, charterCooldown: 90 * TICKS
  });
  const factions = ['河冠', '赤岩', '雾港', '长原'];
  const groups = ['阵线', '机动', '支援', '工程'];
  const spec = (name, food, metal, seconds, level = 1, hp = 0) =>
    ({name, food, metal, seconds, level, hp});

  // 两个年代复用稳定编号。role 用于地表和外形，base 用于特色队继承母队规则。
  const common = [
    // kind, 王国, 工业, 物资, 金属, 秒, 等级, 王国 role, 工业 role, 工坊生产
    ['guard',   '盾卫',     '卫勤步兵',   80,  0, 15, 1, 'guard'],
    ['bow',     '弓手',     '步枪队',    100, 10, 20, 1, 'bow'],
    ['pike',    '长枪兵',   '重装护队',  120, 20, 25, 2, 'guard'],
    ['breaker', '投石车',   '牵引车组',  160, 45, 35, 3, 'cart', 'cart', true],
    ['scout',   '轻装斥候', '通信侦察队', 80,  0, 15, 1, 'scout'],
    ['guide',   '山径向导', '路网巡查队', 70,  5, 15, 1, 'scout'],
    ['courier', '游骑传令队','机动接驳队',110, 15, 20, 2, 'cavalry', 'cart'],
    ['cavalry', '骑卫',     '装甲车组',  180, 50, 35, 3, 'cavalry', 'cart', true],
    ['medic',   '行医队',   '救护队',    100, 10, 20, 2, 'builder'],
    ['drum',    '鼓乐队',   '轮值通信队',100, 15, 25, 2, 'builder'],
    ['banner',  '守誓旗手', '站务调度队',120, 25, 25, 2, 'guard'],
    ['porter',  '驮运队',   '回收队',    110, 20, 25, 2, 'cart', 'cart', true],
    ['builder', '营造队',   '工程队',    100, 20, 20, 2, 'builder'],
    ['road',    '筑路班',   '养路车组',  120, 25, 25, 2, 'builder', 'cart', true],
    ['watch',   '瞭望车',   '测绘车组',  140, 30, 30, 2, 'cart', 'cart', true],
    ['wagon',   '行营车队', '移动工务站',180, 55, 40, 3, 'cart', 'cart', true]
  ];
  const tradition = [
    ['palace',   '宫门卫',     '钟楼卫队',    'guard'],
    ['music',    '誓约乐师',   '议事传声队',  'drum'],
    ['mason',    '石契营造队', '炉城机修队',  'builder'],
    ['ranger',   '岩阶向导',   '矿路巡查队',  'guide'],
    ['tide',     '潮汐弓团',   '港务轮班队',  'bow'],
    ['merchant', '联运行商队', '船坞回收队',  'porter'],
    ['wind',     '逐风骑卫',   '驿路勘测队',  'cavalry', 'scout'],
    ['relay',    '换乘驿骑',   '巡回接驳队',  'courier']
  ];
  // Per active minute, in supplies, indexed by era (kingdom, industry).
  // A specialty's appearance or inherited behaviour does not set its price.
  const provisions = {
    guard:[2,2], bow:[3,4], pike:[4,5], breaker:[8,9],
    scout:[1,2], guide:[2,3], courier:[4,5], cavalry:[6,10],
    medic:[3,4], drum:[2,3], banner:[3,4], porter:[3,5],
    builder:[2,3], road:[3,5], watch:[4,6], wagon:[5,7],
    palace:[4,5], music:[3,4], mason:[3,4], ranger:[3,4],
    tide:[4,5], merchant:[4,6], wind:[7,3], relay:[5,6]
  };
  function makeCatalog(industrial,lords=false) {
    const cards = Object.create(null);
    common.forEach(([kind, a, b, food, metal, seconds, level, role, other, workshop], i) => {
      cards[kind] = Object.freeze({
        ...spec(industrial ? b : a, food, metal, seconds, level),
        kind, role: industrial && other || role, base: kind, faction: null,
        upkeep: provisions[kind][industrial ? 1 : 0],
        group: groups[i >> 2], building: workshop ? 'workshop' : 'camp'
      });
    });
    tradition.forEach(([kind, a, b, normal, other], i) => {
      const base = industrial && other || normal, c = cards[base];
      cards[kind] = Object.freeze({
        ...c, kind, base, faction: factions[i >> 1], name: industrial ? b : a,
        upkeep: provisions[kind][industrial ? 1 : 0],
        food: c.food + 20, seconds: c.seconds + 5, level: Math.max(2, c.level)
      });
    });
    if (lords) cards.builder = Object.freeze({
      ...cards.builder, ...spec('平民',50,0,10), building:'base', upkeep:0
    });
    // 每帧可查询，避免在手机渲染循环里反复筛表。
    const local = Object.create(null);
    for (const f of [...factions, '']) {
      const deck = Object.create(null);
      for (const k of Object.keys(cards)) if (!cards[k].faction || cards[k].faction === f) deck[k] = cards[k];
      local[f] = Object.freeze(deck);
    }
    return {all: Object.freeze(cards), local};
  }
  const kingdom = makeCatalog(false), industry = makeCatalog(true);
  const domain = {kingdom:makeCatalog(false,true),industry:makeCatalog(true,true)};
  function catalog(s, side) {
    const era = s.mode === 'lords' ? (s.era === 'industry' ? domain.industry : domain.kingdom)
      : s.era === 'industry' ? industry : kingdom;
    return side === undefined ? era.all : era.local[s.players[side].faction] || era.local[''];
  }
  const cost = Object.freeze({
    ...kingdom.all,
    base:     spec('主基地',   0,  0,  0, 1, 1800),
    camp:     spec('营地',   120, 10, 20, 1, 500),
    mine:     spec('采集站', 160, 20, 20, 1, 300),
    workshop: spec('工坊',   140, 30, 25, 2, 500),
    tower:    spec('哨所',   100, 20, 15, 1, 240),
    upgrade:  spec('二级',   160, 40, 35),
    upgrade3: spec('三级',   240, 80, 50, 2)
  });

  // 预留硬地格和出口。工坊、营地、哨所共用六格，采集站另占内外矿。
  const plots = [0, 1].map(side => {
    const plot = (x, y, id, outer = false) => ({
      id: side + '-' + id, x: side ? 84 - x : x, y, outer
    });
    return {
      land: [[11,20],[6,20],[16,20],[6,30],[11,30],[16,30]].map(([x,y], i) => plot(x,y,'land'+i)),
      mines: [plot(6,15,'home'), plot(12,7,'outer',true)],
      base: plot(6,25,'base')
    };
  });
  const buildable = ['camp', 'mine', 'workshop', 'tower'];
  const near = (a, b, radius) => (a.x-b.x)**2 + (a.y-b.y)**2 <= radius*radius;
  const own = (b, side) => b.side === side && b.hp > 0;
  const aliveBase = (s, side) => s.buildings.find(b => b.kind === 'base' && own(b,side));
  // Training is paid up front. Only deployed units consume supplies.
  // Civilians in the gathering economy provide their own subsistence.
  function ration(s,u) {
    const cards=catalog(s);
    return (cards[u.kind]||cards[u.base]||cards.guard).upkeep;
  }
  function upkeep(s,side,units=s.units) {
    let food=0;
    for(const u of units)if(own(u,side))food+=ration(s,u);
    return food;
  }
  // Planning only. Existing queues are paid, but they will consume supplies
  // once deployed. Ignore speculative deliveries when budgeting 30 seconds.
  function reserve(s,side) {
    let demand=upkeep(s,side);
    for(const b of s.buildings)if(own(b,side))
      for(const order of b.queue)demand+=ration(s,order);
    const balance=demand-income(s,side).food;
    return card=>Math.max(0,Math.ceil((balance+card.upkeep)/2));
  }
  function pop(s, side) {
    let used = 0;
    for (const u of s.units) if (own(u,side)) used++;
    for (const b of s.buildings) if (own(b,side)) used += b.queue.length;
    return used;
  }
  function addBuilding(s, side, kind, plot, ready) {
    const c = cost[kind];
    const b = {
      id: 'b' + s.nextBuilding++, side, kind, slot: plot.id, x: plot.x, y: plot.y,
      hp: c.hp, maxHp: c.hp, ready, progress: ready ? 1 : 0, left: ready ? 0 : c.seconds,
      work: ready ? 0 : c.seconds * 100, queue: [], rally: null, repairTicks: 0
    };
    s.buildings.push(b);
    return b;
  }
  function init(s) {
    s.players = [];
    s.buildings = [];
    s.nextBuilding = 1;
    s.nextOrder = 1;
    s.maxLevel = s.maxLevel === 2 ? 2 : 3;
    s.flagReady = [0,0];
    const lords = s.mode === 'lords';
    if (lords) s.resources = [];
    for (const side of [0,1]) {
      const faction = s.factions?.[side] || (side ? '长原' : '河冠');
      s.players.push({
        side, faction, food: lords ? 330 : 260, metal: lords ? 100 : 80, foodCarry: 0, metalCarry: 0,
        level: 1, upgrade: null, branch: null, wrecks: [], credit: null, recent: [],
        ...(s.mode === 'trade' ? {charter: null, charterReady: 0, guildNext: 0} : {})
      });
      addBuilding(s,side,'base',plots[side].base,true);
      if (lords) {
        // 资源节点都在各地图共用的干燥地带，避开建造格、主路和交付出口。
        for (const [kind,x,y,total] of [
          ['wood',3,21,1280], ['ore',3,29,640], ['wood',10,14,1800],
          ['ore',9,12,720], ['wood',17,9,2600], ['ore',15,5,1000]
        ]) s.resources.push({id:'r'+(s.resources.length+1),kind,x:side ? 84-x : x,y,total,left:total});
      } else addBuilding(s,side,'camp',plots[side].land[0],true);
    }
    return s;
  }

  function budget(p, c) {
    if (p.level < c.level) return '需要' + c.level + '级基地';
    if (p.food < c.food) return '还差' + (c.food - p.food) + '物资';
    if (p.metal < c.metal) return '还差' + (c.metal - p.metal) + '金属';
    return '';
  }
  function pay(p, c) {
    p.food -= c.food;
    p.metal -= c.metal;
  }
  function refund(p, c, active) {
    const div = active ? 2 : 1;
    p.food += Math.floor(c.food / div);
    p.metal += Math.floor(c.metal / div);
  }
  // 工业船坞回收队的折抵只用在同一建筑类型，退款也按实际支付额计算。
  function quote(s, side, kind) {
    const discount = s.players[side].credit, c = cost[kind];
    return discount && discount.kind === kind && s.tick < discount.until
      ? {...c, metal: Math.max(0, c.metal - discount.metal)} : c;
  }
  const laborer = u => u.kind === 'builder' || u.kind === 'mason';
  const distance = (a,b) => (a.x-b.x)**2 + (a.y-b.y)**2;
  const interrupted = (s,u) => u.engaged || (u.lastHit > 0 && s.tick-u.lastHit < TICKS);
  function nearest(list,origin,eligible) {
    let best = null;
    for (const obj of list) {
      if (!eligible(obj)) continue;
      const d = distance(obj,origin);
      if (!best || d < distance(best,origin) || (d === distance(best,origin) && obj.id < best.id)) best = obj;
    }
    return best;
  }
  function available(s,u,side) {
    return own(u,side) && laborer(u) && !u.buildSite && !interrupted(s,u);
  }
  function builderFor(s,side,plot,worker) {
    return nearest(s.units,plot,u=>available(s,u,side) && (worker === undefined || worker === u.id) &&
      (typeof FordMap === 'undefined' || FordMap.path(u,plot,'builder',s.tick)));
  }
  function stopTask(s,u) {
    if (typeof FordMap !== 'undefined') FordMap.stop(s,[u.id]);
    else Object.assign(u,{route:[],patrol:null,waypoints:null});
    u.working = u.station = u.escort = u.targetId = null;
    delete u.advance;
    delete u.contactHold;
  }
  // 新命令在寻路成功后解除旧工作，保留已装载的货物和新命令的路线。
  function release(s,ids) {
    if (s.mode !== 'lords') return;
    for (const u of s.units) if (ids.includes(u.id) && laborer(u)) {
      if (u.buildSite) {
        const b = s.buildings.find(b=>b.id === u.buildSite && b.worker === u.id);
        if (b) {
          b.worker = null;
          b.paused = true;
          b.reassigned = {id:u.id,x:u.x,y:u.y};
        }
        delete u.buildSite;
      }
      delete u.harvest;
      u.working = null;
    }
  }
  function approach(s,u,goal) {
    if (typeof FordMap !== 'undefined') return FordMap.order(s,[u.id],[goal]);
    u.route = [goal];
    return '';
  }
  function assign(s,b,u) {
    stopTask(s,u);
    b.worker = u.id;
    delete b.reassigned;
    u.buildSite = b.id;
    b.paused = !near(u,b,2);
    if (b.paused) approach(s,u,{x:b.x,y:b.y});
  }
  function finishSite(s,b) {
    const worker = s.units.find(u=>u.id === b.worker && u.buildSite === b.id);
    if (worker) {
      delete worker.buildSite;
      stopTask(s,worker);
      if (worker.harvest) worker.harvest.phase = worker.load ? 'return' : 'out';
    }
    b.worker = null;
    b.paused = false;
    delete b.reassigned;
  }
  function gather(s,side,ids,target) {
    if (s.mode !== 'lords') return '仅领主模式可以采集';
    if (![0,1].includes(side) || !aliveBase(s,side)) return '主基地已失守';
    const id = typeof target === 'string' ? target : target?.id;
    const node = s.resources.find(r=>r.id === id);
    if (!node || node.left <= 0) return '资源点不存在或已耗尽';
    if (!Array.isArray(ids) || !ids.length || ids.length > s.units.length || new Set(ids).size !== ids.length)
      return '请选择己方平民';
    const team = ids.map(id=>s.units.find(u=>u.id === id && own(u,side)));
    if (team.some(u=>!u)) return '只能指挥己方在场队伍';
    const workers = team.filter(laborer);
    if (!workers.length) return '请选择平民采集';
    for (const u of workers) {
      if (!u.buildSite && u.harvest?.target === id) continue;
      release(s,[u.id]);
      stopTask(s,u);
      startHarvest(s,u,node);
    }
    return '';
  }
  function startHarvest(s,u,node) {
    // 同一资源点的采集位依次分开。与工人、施工状态一起入档，不依赖渲染帧数。
    let slot = 0;
    while (s.units.some(v=>v.hp>0 && v.harvest?.target === node.id && v.harvest.slot === slot)) slot++;
    u.harvest = {target:node.id,phase:u.load?'return':'out',slot,ticks:0};
    commute(s,u);
  }
  function depot(s,u) {
    return nearest(s.buildings,u,b=>own(b,u.side) && b.ready && (b.kind === 'base' || b.kind === 'mine'));
  }
  function commute(s,u) {
    const h = u.harvest, target = u.load ? depot(s,u) : s.resources.find(r=>r.id === h.target);
    if (!target) return;
    const dir = u.side ? -1 : 1;
    if (u.load) {
      h.phase = 'return';
      h.depot = target.id;
      if (near(u,target,1.8)) return;
      const d = Math.sqrt(distance(u,target));
      approach(s,u,{x:target.x+(u.x-target.x)*1.45/d,y:target.y+(u.y-target.y)*1.45/d});
    } else {
      h.phase = 'out';
      delete h.depot;
      const angle = h.slot*Math.PI/4, radius = h.slot<8 ? 1.15 : 1.9;
      const seat = {x:target.x+dir*radius*Math.cos(angle),y:target.y+radius*Math.sin(angle)};
      if (!near(u,seat,.1)) approach(s,u,seat);
    }
  }
  function harvest(s,p,u,emit) {
    const h = u.harvest;
    if (u.load) {
      const dest = s.buildings.find(b=>b.id === h.depot && own(b,p.side) && b.ready);
      if (!dest) { commute(s,u); return; }
      if (!near(u,dest,1.8)) {
        if (!u.route?.length) commute(s,u);
        return;
      }
      stopTask(s,u);
      const bonus = dest.kind === 'mine' && p.branch === 'expand' ? 1.25 : 1;
      p[u.load.kind === 'wood' ? 'food' : 'metal'] += Math.floor(u.load.amount*bonus);
      delete u.load;
      commute(s,u);
      return;
    }
    const node = s.resources.find(r=>r.id === h.target);
    if (!node || node.left <= 0) {
      const next = node && nearest(s.resources,u,r=>r.left>0 && r.kind === node.kind && (r.x<42) === (node.x<42));
      stopTask(s,u);
      delete u.harvest;
      if (next) startHarvest(s,u,next);
      return;
    }
    if (u.route?.length) return;
    if (!near(u,node,2)) { commute(s,u); return; }
    if (interrupted(s,u)) return;
    h.phase = 'gather';
    u.working = node.id;
    if (++h.ticks < 4*TICKS) return;
    const amount = Math.min(node.left,node.kind === 'wood' ? 20 : 8);
    node.left -= amount;
    u.load = {kind:node.kind,amount};
    h.ticks = 0;
    u.working = null;
    if (!node.left) emit(s,u.side,'supply',(node.kind === 'wood'?'林地':'矿脉')+'已采尽',node.x,node.y);
    commute(s,u);
  }
  function visible(s,side,p) {
    if (p.side === side) return true;
    if (typeof FordRules !== 'undefined' && s.points) return FordRules.isVisible(s,side,p);
    const sees = a=>own(a,side) && near(a,p,a.kind==='tower'?10:a.kind==='scout'?9:6) &&
      (typeof FordMap === 'undefined' || FordMap.visible(a,p,s.tick));
    return s.units.some(sees) || s.buildings.some(b=>b.ready && sees(b));
  }
  function buildingLimit(s,side,kind) {
    if (!aliveBase(s,side)) return '主基地已失守';
    const ownSites = s.buildings.filter(b=>own(b,side));
    if (kind === 'tower' && ownSites.filter(b=>b.kind === kind).length >= 2) return '每方最多两座哨所';
    if (s.mode === 'lords') {
      if (ownSites.length >= 9) return '建筑已达上限（含主基地共9座）';
      if (kind === 'mine' && ownSites.filter(b=>b.kind === kind).length >= 2) return '每方最多两座采集站';
      if (!s.units.some(u=>available(s,u,side))) return '需要一名可派遣的平民';
    }
    return budget(s.players[side],quote(s,side,kind));
  }
  function crowded(s,side,plot) {
    return s.buildings.some(b=>b.hp>0 && distance(b,plot)<16 && visible(s,side,b));
  }
  // 预览与正式开工使用同一校验。只读取可见的敌方占位，避免用选址探查迷雾。
  function site(s,side,kind,point,worker) {
    const valid = point && Number.isFinite(point.x) && Number.isFinite(point.y) &&
      point.x>=0 && point.x<=84 && point.y>=0 && point.y<=50;
    const x = valid ? Math.round(point.x) : 0, y = valid ? Math.round(point.y) : 0;
    const plot = {id:side+'-free-'+x+'-'+y,x,y,free:true,reason:''};
    const reject = reason=>({...plot,reason});
    if (s.mode !== 'lords') return reject('仅领主模式可以自由选址');
    if (![0,1].includes(side) || !buildable.includes(kind)) return reject('请选择可建造的建筑');
    if (!valid || x<2 || x>82 || y<2 || y>48) return reject('请离地图边缘至少2格');
    const reason = buildingLimit(s,side,kind);
    if (reason) return reject(reason);
    if (!visible(s,side,plot)) return reject('先派己方队伍到这里开阔视野');
    if (typeof FordMap === 'undefined') return reject('地图尚未就绪');
    const ground = FordMap.terrain(x,y,s.tick);
    if (ground === 'road' || ground === 'bridge') return reject('道路和桥面不能建造');
    if (ground !== 'plain') return reject('请选择干燥的平地');
    for (let i=-1;i<=1;i++) for (let j=-1;j<=1;j++) {
      if (!FordMap.canWalk(x+i,y+j,'cart',s.tick)) return reject('请远离水边或断崖');
    }
    if (crowded(s,side,plot)) return reject('距其他建筑至少4格');
    if (s.camps?.some(c=>distance(c,plot)<16)) return reject('距野外营地至少4格');
    const nodes = s.resources.filter(r=>r.left>0);
    if (nodes.some(r=>distance(r,plot)<6.25)) return reject('距资源点至少2.5格');
    if (kind === 'mine' && !nodes.some(r=>near(r,plot,6))) return reject('采集站需在林地或矿脉6格内');
    if (s.units.some(u=>u.side!==side && u.hp>0 && near(u,plot,3) && visible(s,side,u)))
      return reject('附近有敌方队伍，暂不能动工');
    if (!builderFor(s,side,plot,worker)) return reject('没有可到达此处的平民');
    return plot;
  }
  function slots(s, side, kind) {
    if (!buildable.includes(kind)) return [];
    const source = kind === 'mine' ? plots[side].mines : plots[side].land;
    const error = buildingLimit(s,side,kind);
    return source.map(plot => {
      let reason = error;
      if (s.buildings.some(b => b.slot === plot.id && b.hp > 0)) reason = '此处已有建筑';
      else if (s.mode === 'lords' && crowded(s,side,plot)) reason = '距其他建筑至少4格';
      else if (!reason && kind === 'mine') {
        // 缺少己方视野时不暴露对手是否在场。
        if (plot.outer && !s.units.some(u => own(u,side) && near(u,plot,3))) reason = '派己方队伍到外矿';
        else if (s.units.some(u => own(u,1-side) && near(u,plot,3) &&
          (s.mode !== 'lords' || visible(s,side,u)))) reason = '矿位未稳，暂不能建造';
      }
      return {...plot, reason};
    });
  }
  function build(s, side, cmd) {
    if (cmd.point !== undefined && cmd.slot !== undefined) return '请选择一种建造方式';
    const plot = cmd.point !== undefined ? site(s,side,cmd.kind,cmd.point,cmd.worker)
      : slots(s,side,cmd.kind).find(slot => slot.id === cmd.slot);
    if (!plot) return '请选择己方合法建设格';
    if (plot.reason) return plot.reason;
    const worker = s.mode === 'lords' && builderFor(s,side,plot,cmd.worker);
    if (s.mode === 'lords' && !worker) return '指定平民当前不可用或无法到达';
    const p = s.players[side], c = quote(s,side,cmd.kind);
    pay(p,c);
    if (c !== cost[cmd.kind]) p.credit = null;
    const b = addBuilding(s,side,cmd.kind,plot,false);
    if (plot.free) b.free = true;
    b.paidMetal = c.metal;
    if (worker) assign(s,b,worker);
    return '';
  }
  function upgrade(s, p, branch) {
    if (p.upgrade) return '基地正在升级';
    if (p.level >= s.maxLevel) return '基地已达最高等级';
    if (p.level === 1 && !['expand','drill'].includes(branch)) return '先选择开拓或整备';
    const kind = p.level === 1 ? 'upgrade' : 'upgrade3';
    const c = cost[kind], error = budget(p,c);
    if (error) return error;
    pay(p,c);
    p.upgrade = {kind, branch: p.branch || branch, left: c.seconds, work: c.seconds*100, progress: 0};
    return '';
  }
  function town(s, side, index) {
    return s.mode === 'trade' && s.points?.[index]?.active === side;
  }
  function trainingRate(s,b) {
    // 整备只缩减订单初始工时。中镇易手时，仅改变之后各步实际完成的工时。
    return town(s,b.side,1) && (b.kind === 'camp' || b.kind === 'workshop')
      ? (100 + trade.trainingBonus) / TICKS : 100 / TICKS;
  }
  function timeLeft(work,rate) {
    return work / (rate * TICKS);
  }
  function train(s, p, b, kind) {
    const c = typeof kind === 'string' && catalog(s,p.side)[kind];
    if (!c) return '本势力无法招募此队';
    if (b.kind !== c.building) return '请在' + cost[c.building].name + '招募';
    if (b.queue.length >= MAX_QUEUE) return '此处已有三队排队';
    const error = budget(p,c);
    if (error) return error;
    // 订单按入队时的分支锁定，保存精确到百分之一秒的工时，完成落到下一个模拟步。
    const total = c.seconds * (p.branch === 'drill' && b.kind === 'camp' ? 85 : 100);
    pay(p,c);
    b.queue.push({id:'q'+s.nextOrder++, kind, total, work:total, left:timeLeft(total,trainingRate(s,b)), progress:0,
      food:c.food, metal:c.metal, site:null, backup:null, blocked:false});
    p.recent = [kind, ...p.recent.filter(k => k !== kind)].slice(0,3);
    return '';
  }
  function openStation(s, side, site) {
    const pt = s.points?.[site];
    return (site === 0 || site === 2) && pt && pt.owner === side && pt.active === side && !pt.contested;
  }
  function dispatch(s, p, b, q, site) {
    if (s.era !== 'industry' || b.kind !== 'camp') return '仅工业时代营地可调度';
    if (p.level < 2) return '需要二级基地';
    if (s.tick < 3600 || s.eventsEnabled === false) return '铁路尚未开通';
    if (!openStation(s,p.side,site)) return '需要已控制的通车站';
    if (s.tick < s.flagReady[p.side]) return '调度尚未冷却';
    if (s.buildings.some(a => own(a,p.side) && a.queue.some(o => o.site !== null))) return '已有调度单';
    q.site = site;
    if (s.units.some(u => own(u,p.side) && u.kind === 'banner') && openStation(s,p.side,2-site)) {
      q.backup = 2-site;
    }
    s.flagReady[p.side] = s.tick + 750;
    return '';
  }
  function walkable(s, point, role) {
    return point && Number.isFinite(point.x) && Number.isFinite(point.y) &&
      point.x >= 0 && point.x <= 84 && point.y >= 0 && point.y <= 50 &&
      (typeof FordMap === 'undefined' || FordMap.canWalk(point.x,point.y,role,s.tick));
  }
  const guildDue = (s,p) => p.charter === 'guild' && p.guildNext > 0 && s.tick >= p.guildNext;
  function charter(s,p,home,cmd) {
    if (s.mode !== 'trade') return '仅商路模式可签约';
    if (cmd.building !== undefined && cmd.building !== home.id) return '请选择己方主基地';
    if (cmd.branch !== 'guild' && cmd.branch !== 'relay') return '请选择商会或驿站';
    if (cmd.branch === p.charter) return '已签订此合约';
    if (s.tick < p.charterReady) return '还需'+Math.ceil((p.charterReady-s.tick)/TICKS)+'秒才能转约';
    // 指令先于结算。到期同一步转约仍保留最后一期，统一结算前不能抢先消费。
    if (guildDue(s,p)) p.guildPending = true;
    p.charter = cmd.branch;
    p.charterReady = s.tick + trade.charterCooldown;
    p.guildNext = p.charter === 'guild' ? s.tick + trade.guildPeriod : 0;
    return '';
  }
  function action(s, side, cmd) {
    if ((side !== 0 && side !== 1) || !cmd) return '无效指令';
    const home = aliveBase(s,side);
    if (!home) return '主基地已失守';
    const p = s.players[side];
    if (cmd.type === 'gather') return gather(s,side,cmd.ids,cmd.target);
    if (cmd.type === 'charter') return charter(s,p,home,cmd);
    if (cmd.type === 'build') return build(s,side,cmd);
    if (cmd.type === 'upgrade') return upgrade(s,p,cmd.branch);
    if (cmd.type === 'cancelUpgrade') {
      if (!p.upgrade) return '没有正在进行的升级';
      refund(p,cost[p.upgrade.kind],true);
      p.upgrade = null;
      return '';
    }
    const b = s.buildings.find(a => a.id === cmd.building && own(a,side));
    if (!b) return '请先选中己方建筑';
    if (cmd.type === 'cancelBuild') {
      if (b.ready) return '该建筑已经完工';
      refund(p,{food:cost[b.kind].food,metal:b.paidMetal},true);
      if (s.mode === 'lords') finishSite(s,b);
      s.buildings.splice(s.buildings.indexOf(b),1);
      for (const u of s.units) if (u.working === b.id) u.working = null;
      return '';
    }
    if (!b.ready) return '建筑尚未完工';
    if (cmd.type === 'train') return train(s,p,b,cmd.kind);
    if (cmd.type === 'rally') {
      if (b.kind !== 'camp' && b.kind !== 'workshop') return '请选择营地或工坊';
      if (cmd.point === null) b.rally = null;
      else if (walkable(s,cmd.point,b.kind === 'camp' ? 'guard' : 'cart'))
        b.rally = {x:cmd.point.x,y:cmd.point.y};
      else return '此处无法集结';
      return '';
    }
    const index = b.queue.findIndex(q => q.id === cmd.order);
    if (index < 0) return '订单已失效';
    if (cmd.type === 'cancelTrain') {
      refund(p,b.queue[index],index === 0);
      b.queue.splice(index,1);
      if (s.mode === 'trade' && !index && b.queue.length)
        b.queue[0].left = timeLeft(b.queue[0].work,trainingRate(s,b));
      return '';
    }
    if (cmd.type === 'dispatch') return dispatch(s,p,b,b.queue[index],cmd.site);
    return '未知经营指令';
  }

  function removeLost(s, emit) {
    for (let i=s.buildings.length-1; i>=0; --i) {
      const b = s.buildings[i];
      // 派工时视野边缘可能藏有更早的建筑。等它实际可见再退还新订单全款。
      if (s.mode === 'lords' && b.hp>0 && !b.ready && s.buildings.some((other,j)=>
        j<i && other.side!==b.side && other.hp>0 && distance(b,other)<16 && visible(s,b.side,other))) {
        refund(s.players[b.side],{food:cost[b.kind].food,metal:b.paidMetal},false);
        finishSite(s,b);
        s.buildings.splice(i,1);
        emit(s,b.side,'blocked','发现相邻建筑，已撤销施工并全额退还',b.x,b.y);
        continue;
      }
      if (b.hp > 0 || b.kind === 'base') continue;
      const p = s.players[b.side];
      b.queue.forEach((q,index) => refund(p,q,index === 0));
      if (s.mode === 'lords' && !b.ready) finishSite(s,b);
      if (b.ready && s.era === 'industry') {
        // 每格只留下最新废址，取消施工不会留下可回收材料。
        p.wrecks = p.wrecks.filter(w => w.slot !== b.slot);
        p.wrecks.push({slot:b.slot,kind:b.kind,x:b.x,y:b.y});
      }
      s.buildings.splice(i,1);
      emit(s,b.side,'lost',cost[b.kind].name+'失守',b.x,b.y);
    }
  }

  function income(s, side) {
    if (!aliveBase(s,side)) return {food:0,metal:0};
    if (s.mode === 'lords') return {food:12,metal:2};
    let mines = 0;
    for (const b of s.buildings) if (own(b,side) && b.kind === 'mine' && b.ready) mines++;
    return {
      food:60 + mines * (s.players[side].branch === 'expand' ? 50 : 40) + (town(s,side,0) ? trade.northFood : 0),
      metal:20 + mines * 10 + (town(s,side,2) ? trade.southMetal : 0)
    };
  }
  function collect(s,p,home,emit) {
    const rate = income(s,p.side);
    // 物资、金属均按 1/600 单位累计。合并采集站之前和之后不丢失零头。
    p.foodCarry += rate.food;
    p.metalCarry += rate.metal;
    p.food += Math.floor(p.foodCarry / MINUTE);
    p.metal += Math.floor(p.metalCarry / MINUTE);
    p.foodCarry %= MINUTE;
    p.metalCarry %= MINUTE;
    // Keep fractional rations across saves and army changes, using the same
    // fixed clock as income. Shortages never create debt or delete units.
    const due=(p.supplyCarry||0)+upkeep(s,p.side);
    p.supplyCarry=due%MINUTE;
    if(due>=MINUTE){
      // Reserve enough for a recovery worker if the entire work force was lost.
      const reserve=s.mode==='lords'&&!s.units.some(u=>own(u,p.side)&&laborer(u))?
        catalog(s,p.side).builder.food:0;
      p.food-=Math.min(Math.max(0,p.food-reserve),Math.floor(due/MINUTE));
    }
    if (s.mode === 'trade' && (p.guildPending || guildDue(s,p))) {
      p.food += trade.guildFood;
      p.metal += trade.guildMetal;
      if (p.guildPending) delete p.guildPending;
      if (p.charter === 'guild') p.guildNext = s.tick + trade.guildPeriod;
      emit(s,p.side,'guild','商会分红 · 物资 +'+trade.guildFood+' · 金属 +'+trade.guildMetal,home.x,home.y);
    }
    if (p.credit && p.credit.until <= s.tick) p.credit = null;
    const job = p.upgrade;
    if (job) {
      job.work -= 10;
      job.left = job.work / 100;
      job.progress = 1 - job.work / (cost[job.kind].seconds*100);
      if (!job.work) {
        p.level++;
        p.branch = job.branch;
        p.upgrade = null;
        emit(s,p.side,'upgraded','主基地升至'+p.level+'级',home.x,home.y);
      }
    }
  }

  function idle(s,u) {
    return u.hp > 0 && !u.working && !u.route?.length && !u.engaged &&
      !(s.mode === 'lords' && (u.buildSite || u.harvest)) &&
      !(u.lastHit > 0 && s.tick-u.lastHit < TICKS);
  }
  function helper(s,b) {
    let worker = null;
    for (const u of s.units) {
      if (u.side !== b.side || !(u.kind === 'builder' || u.kind === 'mason')) continue;
      if (!idle(s,u) || !near(u,b,3)) continue;
      if (!worker || u.id < worker.id) worker = u;
    }
    if (worker) worker.working = b.id;
    return worker;
  }
  function siteWorker(s,b) {
    let worker = s.units.find(u=>u.id === b.worker && own(u,b.side) && u.buildSite === b.id);
    b.paused = true;
    if (!worker) {
      b.worker = null;
      // 工人失去后找替补。刚被手动改派的人保留新命令，手动走回工地也能复工。
      worker = nearest(s.units,b,u=>{
        if (!available(s,u,b.side)) return false;
        const resting = !u.route?.length && !u.station && !u.targetId && !u.escort && !u.patrol;
        if (b.reassigned?.id !== u.id) return u.harvest || resting;
        // 原地停工不自动复工。改令返回工地时才重新接手。
        if (u.route?.length || !near(u,b.reassigned,.1)) b.reassigned.moved = true;
        return b.reassigned.moved && resting && !u.harvest && near(u,b,2);
      });
      if (!worker) return null;
      assign(s,b,worker);
    }
    if (!near(worker,b,2)) {
      if (!worker.route?.length) approach(s,worker,{x:b.x,y:b.y});
      return null;
    }
    if (worker.route?.length) stopTask(s,worker);
    if (interrupted(s,worker)) return null;
    b.paused = false;
    worker.working = b.id;
    return worker;
  }
  function construct(s,b,emit) {
    const lords = s.mode === 'lords';
    const worker = lords ? siteWorker(s,b) : helper(s,b), c = cost[b.kind];
    if (lords && !worker) return;
    // 固定一人协作上限。标准 +25%，石契营造队额外 +15 个百分点。
    const rate = lords || !worker ? 10 : worker.kind === 'mason' && s.era !== 'industry' ? 14 : 12.5;
    b.work = Math.max(0,b.work-rate);
    b.left = Math.ceil(b.work/rate)/TICKS;
    b.progress = 1 - b.work/(c.seconds*100);
    if (!b.work) {
      b.ready = true;
      if (lords) finishSite(s,b);
      emit(s,b.side,'built',c.name+'建成',b.x,b.y);
    }
  }
  function repair(s,b,p) {
    const worker = helper(s,b);
    if (!worker) {
      b.repairTicks = 0;
      return;
    }
    if (p.food < 1 || ++b.repairTicks < TICKS) return;
    b.repairTicks = 0;
    p.food--;
    b.hp = Math.min(b.maxHp,b.hp + (worker.kind === 'mason' && s.era === 'industry' ? 4 : 5));
  }
  function restoreMachines(s,p) {
    for (const worker of s.units) {
      if (worker.side !== p.side || !['builder','mason'].includes(worker.kind)) continue;
      const target = idle(s,worker) && s.units.find(u => own(u,p.side) && u.hp < u.maxHp &&
        u.role === 'cart' && !u.engaged && !u.technician && near(u,worker,3));
      if (!target) {
        worker.machineTicks = 0;
        continue;
      }
      target.technician = worker.id;
      worker.working = 'unit-' + target.id;
      worker.machineTicks = (worker.machineTicks || 0) + 1;
      if (worker.machineTicks >= TICKS && p.food >= 1) {
        p.food--;
        worker.machineTicks = 0;
        target.hp = Math.min(target.maxHp,target.hp + (worker.kind === 'mason' ? 6.25 : 5));
      }
    }
  }
  function deliver(s,u,p,home,emit) {
    const merchant = u.kind === 'merchant';
    if (s.era === 'industry') {
      const index = p.wrecks.findIndex(w => near(u,w,3));
      if (index < 0 || (merchant && p.credit)) return;
      const [w] = p.wrecks.splice(index,1);
      const metal = Math.floor(cost[w.kind].metal / 2);
      if (merchant) p.credit = {kind:w.kind,metal,until:s.tick+MINUTE};
      else p.metal += metal;
      emit(s,p.side,'cargo',merchant ? '下次重建'+cost[w.kind].name+'可抵'+metal+'金属' : '回收金属 +'+metal,u.x,u.y);
      return;
    }
    const atHome = near(home,u,3);
    const atPoint = merchant && s.points?.some(pt => pt.active === p.side && near(u,pt,3));
    if (!u.cargo) {
      // 卸货区优先，避免近城采集站让原地不动的车队反复装卸。
      if (atHome || atPoint) return;
      const mine = s.buildings.find(b => own(b,p.side) && b.ready && b.kind === 'mine' &&
        near(u,b,2.5) && (b.cargoReady ?? 0) <= s.tick);
      if (mine) {
        // 每站每 15 秒供应一份，所有车队共用。旧存档的站点可立即取货。
        mine.cargoReady = s.tick + 15 * TICKS;
        u.cargo = 20;
      }
      return;
    }
    const amount = atHome ? u.cargo : atPoint ? Math.floor(u.cargo*0.7) : 0;
    if (amount) {
      p.food += amount;
      u.cargo = 0;
      emit(s,p.side,'cargo','货包送达 · 物资 +'+amount,u.x,u.y);
    }
  }

  function exit(s,origin,side,role) {
    const dx = side === 0 ? 2.5 : -2.5;
    for (const [x,y] of [[dx,0],[dx,-1.5],[dx,1.5],[0,-2.5],[0,2.5]]) {
      const point = {x:origin.x+x,y:origin.y+y};
      if (walkable(s,point,role) &&
          !s.units.some(u => u.hp>0 && near(u,point,1.1)) &&
          !s.buildings.some(b => b.hp>0 && near(b,point,1.5))) return point;
    }
    return null;
  }
  function produce(s,b,spawn,emit) {
    const q = b.queue[0];
    const rate = trainingRate(s,b);
    q.work = Math.max(0,q.work-rate);
    q.progress = 1-q.work/q.total;
    q.left = timeLeft(q.work,rate);
    if (q.work) return;
    const c = catalog(s)[q.kind];
    // 交付时重验车站和出口。备用站也失败则只回原营地，订单仍然唯一。
    let point = null, note = '';
    if (q.site !== null) {
      for (const site of [q.site,q.backup]) {
        if (!openStation(s,b.side,site)) continue;
        point = exit(s,s.points[site],b.side,c.role);
        if (point) {
          note = ' · ' + s.points[site].name + '交付';
          break;
        }
      }
      if (!point) note = ' · 车站不可用，改回原营地';
    }
    if (!point) point = exit(s,b,b.side,c.role);
    if (!point) {
      if (!q.blocked) emit(s,b.side,'blocked','出口受阻，等待空位',b.x,b.y);
      q.blocked = true;
      return;
    }
    b.queue.shift();
    if (s.mode === 'trade' && b.queue.length) b.queue[0].left = timeLeft(b.queue[0].work,rate);
    const u = spawn(s,b.side,q.kind,point.x,point.y);
    if (b.rally && typeof FordMap !== 'undefined' && FordMap.order(s,[u.id],[b.rally])) {
      note += ' · 集结点不可达';
    }
    emit(s,b.side,'trained',c.name+'就绪'+note,point.x,point.y);
  }

  function step(s, spawn, emit = () => {}) {
    removeLost(s,emit);
    for (const u of s.units) {
      if (u.working) u.working = null;
      if (u.technician) u.technician = null;
    }
    for (const p of s.players) {
      const home = aliveBase(s,p.side);
      if (!home) continue;
      collect(s,p,home,emit);
      // 先分配施工，再分配修理。不会因调走一支营造队中断整个项目。
      for (const b of s.buildings) if (own(b,p.side) && !b.ready) construct(s,b,emit);
      if (s.mode === 'lords') {
        for (const u of s.units)
          if (own(u,p.side) && u.harvest && !u.buildSite) harvest(s,p,u,emit);
      }
      for (const b of s.buildings) {
        if (!own(b,p.side) || !b.ready) continue;
        if (b.hp < b.maxHp) repair(s,b,p);
        if (b.queue.length) produce(s,b,spawn,emit);
      }
      if (s.era === 'industry') restoreMachines(s,p);
      for (const u of s.units) if (own(u,p.side) && (u.kind === 'porter' || u.kind === 'merchant'))
        deliver(s,u,p,home,emit);
    }
  }
  return {init,action,step,slots,site,pop,upkeep,ration,reserve,cost,catalog,income,quote,trade,gather,release};
})();
