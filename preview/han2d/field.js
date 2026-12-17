(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const set = (id, str) => { if ($(id).textContent !== String(str)) $(id).textContent = str; };
  const clamp = (t, lo, hi) => Math.max(lo, Math.min(hi, t));
  const dist = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
  const fmt = seconds => [Math.floor(seconds / 60), Math.floor(seconds % 60)].map(v => String(v).padStart(2,'0')).join(':');
  const TAU = Math.PI * 2;
  const canvas = $('arena'), ctx = canvas.getContext('2d');
  const cam = {x:640, y:360, zoom:1};
  const images = new Map(), sheets = new Map(), info = new Map();
  const fingers = new Map();
  const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  let vw, vh, ratio, base, scale;
  let fight, selected, paused, noticeTime, badge, hover, drag, pinch, panKey = false;
  let character, pose, filter, lastArt, lastTime, accumulator;
  let dirty = true;
  let lastClick = {time:0, id:null};

  function readImage(id) {
    return new Promise((resolve, reject) => {
      const image = new Image();
      image.onload = () => { images.set(id, image); resolve(); };
      image.onerror = () => reject(new Error('未找到 art/' + id + '.png'));
      image.src = 'art/' + id + '.png';
    });
  }

  function artFrame(id, action, progress) {
    const frames = sheets.get(id);
    let index = 0;
    if (frames.length >= 9 && action) index = (action === 'walk' ? 1 : 5) + Math.min(3, Math.floor(4 * progress));
    else if (frames.length === 2 && action === 'attack' && progress >= 0.28 && progress < 0.8) index = 1;
    return frames[index];
  }

  function sprite(g, frame, x, y, maxW, maxH, left) {
    const s = Math.min(maxW / frame.w, maxH / frame.h);
    const w = frame.w * s, h = frame.h * s;
    g.save();
    g.translate(x, y);
    if (left !== undefined && Boolean(frame.left) !== left) g.scale(-1, 1);
    if (frame.parts?.length) {
      // Clip the full sprite in one pass. Adjacent bands share the same anchor
      // and sampling scale even when the character faces the opposite way.
      g.beginPath();
      for (const p of frame.parts) {
        g.rect((p.x-frame.x)*s - w/2, (p.y-frame.y)*s - h, p.w*s, p.h*s);
      }
      g.clip();
    }
    g.drawImage(images.get(frame.sheet), frame.x, frame.y, frame.w, frame.h, -w/2, -h, w, h);
    g.restore();
  }

  function portrait(node, frame, fill = 0.95) {
    const g = node.getContext('2d'), w = node.width, h = node.height;
    g.clearRect(0,0,w,h);
    g.imageSmoothingQuality = 'high';
    sprite(g, frame, w/2, h * (0.5 + fill / 2), w * fill, h * fill);
  }

  function resize() {
    vw = canvas.clientWidth;
    vh = canvas.clientHeight;
    ratio = Math.min(2.2, devicePixelRatio || 1);
    canvas.width = Math.round(vw * ratio);
    canvas.height = Math.round(vh * ratio);
    ctx.imageSmoothingQuality = 'high';
    base = Math.min(vw / 1240, vh / 720);
    limitCamera();
    lastArt = null;
  }

  function limitCamera() {
    dirty = true;
    scale = base * cam.zoom;
    const mx = Math.max(0, (vw/base - vw/scale)/2);
    const my = Math.max(0, (vh/base - vh/scale)/2);
    cam.x = clamp(cam.x, 640 - mx, 640 + mx);
    cam.y = clamp(cam.y, 360 - my, 360 + my);
    set('fit', +cam.zoom.toFixed(1) + '×');
    $('plus').disabled = cam.zoom >= 3;
    $('minus').disabled = cam.zoom <= 1;
  }
  function world(p) { return {x:cam.x + (p.x - vw/2)/scale, y:cam.y + (p.y - vh/2)/scale}; }
  function zoom(factor, point) {
    const before = point && world(point);
    cam.zoom = clamp(cam.zoom * factor, 1, 3);
    scale = base * cam.zoom;
    if (point) {
      const after = world(point);
      cam.x += before.x - after.x;
      cam.y += before.y - after.y;
    } else if (selected.length && factor > 1) {
      cam.x = selected.reduce((s, a) => s + a.x, 0) / selected.length;
      cam.y = selected.reduce((s, a) => s + a.y, 0) / selected.length - 45;
    }
    limitCamera();
  }
  function ellipse(x,y,w,h,fill,line,weight=1) {
    ctx.beginPath();
    ctx.ellipse(x,y,w,h,0,0,TAU);
    if (fill) { ctx.fillStyle = fill; ctx.fill(); }
    if (line) { ctx.strokeStyle = line; ctx.lineWidth = weight; ctx.stroke(); }
  }
  function line(x,y,bx,by,color,width) {
    ctx.strokeStyle = color;
    ctx.lineWidth = width;
    ctx.beginPath();
    ctx.moveTo(x,y); ctx.lineTo(bx,by);
    ctx.stroke();
  }
  function ground(a, chosen) {
    const r = a.size;
    ellipse(a.x+2,a.y-1,r*1.02,r*0.31,'#37271145');
    ellipse(a.x,a.y,r*0.73,r*0.21,'#35210955');
    if (chosen || a === hover) {
      const c = a.side ? '#98e4ff' : '#fff1ae';
      ellipse(a.x,a.y,r+8,r*0.42,'#fff2b33d','#46331d9c',5);
      ellipse(a.x,a.y,r+8,r*0.42,null,c,2.9);
      ellipse(a.x,a.y,r+2,r*0.42-3,null,c,1);
    }
  }
  function unit(a, chosen) {
    const f = a.strike;
    const action = f ? 'attack' : a.walking ? 'walk' : null;
    const phase = f ? f.phase : (a.stride / 58) % 1;
    const frame = artFrame(a.key, action, phase);
    const dir = a.left ? -1 : 1;
    const lunge = f && !a.ranged ? Math.max(0, 1 - Math.abs(0.5 - phase)*2) * 11 : 0;
    const bob = !reduce && a.walking ? Math.abs(Math.sin(phase * TAU)) * 3 : 0;
    const x = a.x + dir * (lunge - a.hurt * 28);
    ctx.save();
    if (a.hp <= 0) ctx.globalAlpha = 1 - a.fallen / 0.35;
    const cap = a.height * (a.horse ? 1.26 : 0.98);
    sprite(ctx, frame, x, a.y - bob, cap * (f ? 1.33 : 1), a.height, a.left);
    if (f && f.phase > 0.31 && f.phase < 0.7 && !a.ranged) {
      ctx.globalAlpha *= Math.sin((f.phase - 0.31) / 0.39 * Math.PI);
      ctx.translate(x, a.y - a.height * 0.48);
      ctx.scale(dir, 1);
      ctx.beginPath();
      ctx.arc(0,0,a.size+26,-0.9,0.95);
      ctx.arc(0,0,a.size+20,0.95,-0.9,true);
      ctx.fillStyle = '#fff7cb';
      ctx.fill();
    }
    ctx.restore();
    if (!a.hp) return;
    const w = chosen ? 51 : 42;
    const h = chosen ? 7 : 6;
    const x0 = a.x-w/2, y0 = a.y+5;
    ctx.fillStyle = '#14271e';
    ctx.fillRect(x0-1,y0-1,w+2,h+2);
    ctx.fillStyle = a.side ? '#4097e5' : '#ed492b';
    ctx.fillRect(x0,y0,w*a.hp/a.max,h);
    ctx.fillStyle = '#fff8d591';
    ctx.fillRect(x0,y0,w*a.hp/a.max,1.5);
    if (chosen) {
      ctx.strokeStyle = '#ffefaa'; ctx.lineWidth = 1.5;
      ctx.strokeRect(x0-1,y0-1,w+2,h+2);
    }
  }
  function arrow(p) {
    const t = p.age / p.duration;
    const dx = p.to.x - p.x, dy = p.to.y - p.to.height*0.43 - p.y;
    const arc = Math.min(340, p.duration * 426);
    ctx.save();
    ctx.translate(p.x + dx*t, p.y + dy*t - arc*t*(1-t));
    ctx.rotate(Math.atan2(dy - arc*(1 - 2*t), dx));
    line(-57,0,0,0,'#fff3afbe',1.7);
    line(-29,0,0,0,'#382615',3);
    line(-26,-3,-19,0,'#fff5ca',2.5);
    line(-26,3,-19,0,'#fff5ca',2.5);
    line(-6,-2,1,0,'#281d16',2.4);
    line(-6,2,1,0,'#281d16',2.4);
    ctx.restore();
  }
  function label(text,x,y,color,size=18) {
    ctx.font = 'bold '+size+'px "Microsoft Yahei", sans-serif';
    ctx.textAlign='center'; ctx.lineJoin='round';
    ctx.strokeStyle = '#1f2118de'; ctx.lineWidth = 4;
    ctx.strokeText(text,x,y); ctx.fillStyle = color; ctx.fillText(text,x,y);
  }
  function effect(e) {
    const t = e.age / e.duration;
    ctx.save();
    ctx.globalAlpha = 1 - t;
    if (e.kind === 'hit') {
      if (!reduce && t < 0.5) {
        for (let k=0;k<6;k++) {
          const dx = Math.cos(k * TAU/6 + 0.23), dy = Math.sin(k * TAU/6 + 0.23);
          line(e.x+dx*t*52,e.y+dy*t*52,e.x+dx*(21+t*44),e.y+dy*(21+t*44),'#fff6bd',3);
        }
      }
      label('−'+e.value,e.x,e.y - 29 - t*45,'#fff6ca',19);
    } else {
      const c = e.kind === 'aim' ? '#e63819' : '#fffada';
      ellipse(e.x,e.y,8+46*t,4+21*t,null,c,3);
      ellipse(e.x,e.y,4,3,c);
    }
    ctx.restore();
  }
  function box() {
    if (!drag || drag.pan || !drag.moved) return null;
    const p = world(drag.start), q = world(drag.last);
    return {x:Math.min(p.x,q.x),y:Math.min(p.y,q.y),w:Math.abs(p.x-q.x),h:Math.abs(p.y-q.y)};
  }
  function inside(a, b) {
    return !a.side && a.x >= b.x && a.x <= b.x+b.w && a.y >= b.y && a.y-a.height*0.7 <= b.y+b.h;
  }
  function drawField() {
    ctx.setTransform(scale*ratio,0,0,scale*ratio,(vw/2-cam.x*scale)*ratio,(vh/2-cam.y*scale)*ratio);
    const h = vh / base, w = Math.max(vw / base,h * 1.26);
    ctx.drawImage(images.get('field'),640-w/2,360-h/2,w,h);
    const boxRect = box();
    const chosen = a => boxRect ? inside(a, boxRect) : selected.includes(a);
    const drawOrder = fight.units.filter(a=>a.fallen < 0.35).sort((a,b)=>a.y-b.y);
    for (const a of selected) if (a.dest) {
      ctx.setLineDash([6,7]);
      line(a.x,a.y,a.dest.x,a.dest.y,'#fffee1b3',2);
      ctx.setLineDash([]);
      ellipse(a.dest.x,a.dest.y,12,6,null,'#fff4cb',2);
    }
    for (const a of drawOrder) if (a.hp) ground(a, chosen(a));
    for (const a of drawOrder) unit(a, chosen(a));
    for (const p of fight.arrows) arrow(p);
    for (const e of fight.effects) effect(e);
    if (hover && hover.hp && !drag) label(info.get(hover.key).name,hover.x,hover.y-hover.height-7,'#fff7cf');
    if (boxRect) {
      const {x,y,w:width,h:height} = boxRect;
      ctx.fillStyle = '#efffd52e';ctx.strokeStyle='#fffad0';ctx.lineWidth=1.8/scale;
      ctx.fillRect(x,y,width,height);
      ctx.strokeRect(x,y,width,height);
    }
  }

  function updateHud() {
    dirty = true;
    const living = fight.actors;
    const army = living.filter(a=>!a.side);
    set('clock', fmt(fight.elapsed));
    set('friends', army.length);
    set('foes', living.length - army.length);
    for (const side of [0, 1]) {
      const line = fight.units.filter(a=>a.side === side);
      const width = 100 * line.reduce((s,a)=>s+a.hp,0)/line.reduce((s,a)=>s+a.max,0);
      $(side ? 'foeHp' : 'myHp').style.width = width.toFixed(1)+'%';
    }
    selected = selected.filter(a=>a.hp);
    const lead = selected[0];
    $('current').hidden = !lead;
    $('hold').disabled = !lead;
    if (lead) {
      if (badge !== lead.key) {
        badge = lead.key;
        portrait($('medal'), sheets.get(lead.key)[0], 0.89);
      }
      if (selected.length === 1) {
        set('troop', info.get(lead.key).name);
        const activity = lead.strike ? '交战' : lead.walking ? '行军' :
          !fight.started ? '待命' : lead.order === 'guard' ? '驻守' : '迎敌';
        set('action', activity+' · '+lead.hp+'/'+lead.max);
      } else {
        set('troop', '已选 '+selected.length+' 人');
        set('action', selected.some(a=>a.dest) ? '列阵行军' : selected.every(a=>a.order==='guard') ? '原地驻守' : '进攻中');
      }
    }
    if (fight.result && $('outcome').hidden) {
      set('victory',fight.result);
      set('summary','历时 '+fmt(fight.elapsed)+'　我军余 '+army.length+' 人');
      $('outcome').hidden = false;
      cancelGesture();
    }
  }
  function notify(text) {
    $('notice').hidden = false;
    set('notice',text);
    noticeTime = performance.now()+1450;
  }
  function pause(value) {
    paused = value;
    $('resume').hidden = !paused;
    $('pause').classList.toggle('paused', paused);
    $('pause').setAttribute('aria-label', paused ? '继续' : '暂停');
    cancelGesture();
  }
  function reset(era) {
    fight = new HanBattle(era);
    selected = [fight.actors[0]];
    badge = null;
    pause(false);
    accumulator = 0;
    $('era').querySelector('span').textContent = era === 'K' ? '三国时代' : '机关火器';
    $('outcome').hidden = true;
    $('notice').hidden = true;
    $('hint').hidden = false;
    zoom(0);
    updateHud();
  }
  function chooseAll() {
    selected = fight.actors.filter(a=>!a.side);
    $('hint').hidden = true;
    updateHud();
  }
  function order(command,target) {
    if (!selected.length) { notify('请先点选红方将士');return; }
    $('hint').hidden = true;
    fight.command(command, selected, target);
    if (command === 'guard') notify('原地驻守');
    if (paused) pause(false);
    updateHud();
  }
  function charge() {
    chooseAll();
    order('advance');
    notify('全军出击');
  }
  function hitTest(p) {
    let target = null, best = Infinity;
    for (const a of fight.actors) {
      const dx = Math.abs(p.x-a.x), dy = p.y-a.y;
      const pad = Math.max(8,12/scale);
      if (dx > a.size*1.28+pad || dy > pad || dy < -a.height-pad) continue;
      const weight = Math.hypot(dx/a.size, (dy+a.height*0.45)/(a.height*0.5));
      if (weight<best) { best=weight; target=a; }
    }
    return target;
  }
  function tap(p,e) {
    const a = hitTest(p);
    if (a && !a.side && e.button !== 2) {
      const now = performance.now();
      if (e.shiftKey) {
        if (selected.includes(a)) selected = selected.filter(b=>b!==a);
        else selected.push(a);
      } else if (lastClick.id === a.id && now - lastClick.time<320) {
        selected = fight.actors.filter(b=>!b.side && b.horse===a.horse && b.ranged===a.ranged);
      } else selected = [a];
      lastClick = {id:a.id,time:now};
      updateHud();
    } else if (a && a.side) order('attack', a);
    else order('move', p);
  }
  function cancelGesture() {
    dirty = true;
    drag = null;
    pinch = null;
    hover = null;
    fingers.clear();
  }
  const center = (a,b) => ({x:(a.x+b.x)/2,y:(a.y+b.y)/2});
  function down(e) {
    if (fight.result || !$('gallery').hidden || fingers.size >= 2) return;
    const p = {x:e.clientX,y:e.clientY};
    canvas.setPointerCapture(e.pointerId);
    fingers.set(e.pointerId,p);
    if (fingers.size === 2) {
      const [a,b] = fingers.values();
      pinch = {p:center(a,b),d:Math.max(1,dist(a,b))};
      drag = null;
    } else {
      const pan = e.button === 1 || e.button === 2 || panKey;
      drag = {pan, start:p, last:p, moved:false};
    }
    hover = null;
    dirty = true;
  }
  function move(e) {
    const p = {x:e.clientX,y:e.clientY};
    if (!fingers.has(e.pointerId)) {
      if (e.pointerType==='mouse' && !drag) {
        const target = hitTest(world(p));
        if (hover !== target) { hover=target;dirty=true; }
      }
      return;
    }
    dirty = true;
    fingers.set(e.pointerId,p);
    if (pinch && fingers.size===2) {
      const [a,b] = fingers.values();
      const c = center(a,b), d = Math.max(1,dist(a,b));
      cam.x -= (c.x-pinch.p.x)/scale;
      cam.y -= (c.y-pinch.p.y)/scale;
      zoom(d/pinch.d,c);
      pinch = {p:c,d};
    } else if (drag) {
      if (dist(drag.start,p) > 7) drag.moved = true;
      if (drag.pan && drag.moved) {
        cam.x -= (p.x-drag.last.x)/scale;
        cam.y -= (p.y-drag.last.y)/scale;
        limitCamera();
      }
      drag.last = p;
    }
  }
  function up(e) {
    if (!fingers.has(e.pointerId)) return;
    fingers.delete(e.pointerId);
    if (pinch) {
      if (!fingers.size) cancelGesture();
      return;
    }
    if (!drag) return;
    const rect = box();
    if (rect) {
      const group = fight.actors.filter(a => inside(a,rect));
      selected = e.shiftKey ? [...new Set([...selected,...group])] : group;
      if (selected.length) $('hint').hidden = true;
      updateHud();
    } else if (!drag.moved && e.button!==1) tap(world(drag.last),e);
    drag = null;
  }

  function setFilter(value) {
    filter = value;
    for (const button of $('filters').children) button.setAttribute('aria-pressed',button.textContent===filter);
    const list = [...info.values()].filter(m=>filter==='全部' || m.group===filter);
    set('count',list.length+' 人');
    $('cards').replaceChildren();
    for (const person of list) {
      const button = document.createElement('button');
      const image = document.createElement('canvas');
      image.width=image.height=250;
      portrait(image, sheets.get(person.id)[0]);
      const label = document.createElement('span');
      label.textContent = person.name;
      button.dataset.id = person.id;
      button.title = person.era+' · '+person.name;
      button.append(image,label);
      button.onclick = () => inspect(person.id);
      $('cards').append(button);
    }
    const row = list.find(m=>m.id===character) || list[0];
    inspect(row.id);
    const card = $('cards').querySelector('[aria-pressed="true"]');
      card?.scrollIntoView({block:'center'});
  }
  function inspect(id) {
    character = id;
    const row = info.get(id);
    const length = sheets.get(id).length;
    for (const button of $('cards').children) button.setAttribute('aria-pressed',button.dataset.id===id);
    set('type',row.era+' · '+row.group);
    set('name',row.name);
    $('kit').replaceChildren();
    for (const [heading, description] of [['装备',row.gear],['坐骑',row.mount],['衣甲',row.costume],['招式设计',row.signature+'　'+row.motion]]) {
      if (!description) continue;
      const p = document.createElement('p'), title = document.createElement('b');
      title.textContent = heading;
      p.append(title,description);
      $('kit').append(p);
    }
    $('poses').replaceChildren();
    if (length>1) {
        const actionLabel = row.group==='农民' || row.group==='操作手' ? '作业' : '出招';
        const buttons = length>=9 ? [['立姿',''],['奔跑','walk'],['攻击','attack']] : [['立姿',''],[actionLabel,'attack']];
      for (const [title, action] of buttons) {
        const button = document.createElement('button');
        button.textContent = title;
        button.dataset.action = action;
        button.onclick = () => choosePose(action);
        $('poses').append(button);
      }
    }
    choosePose('');
    $('detail').parentNode.scrollTop = 0;
  }
  function choosePose(action) {
    pose = action;
    for (const button of $('poses').children) button.setAttribute('aria-pressed',button.dataset.action===action);
    set('label',info.get(character).name+' · 轻点收起');
    lastArt = null;
  }
  function drawBook(t) {
    const frame = artFrame(character,pose,sheets.get(character).length===2 ? 0.5 : t%720/720);
    if (lastArt === frame) return;
    lastArt = frame;
    const node = $($('enlarge').hidden ? 'portrait' : 'large');
    node.width = Math.max(1,Math.round(node.clientWidth * ratio));
    node.height = Math.max(1,Math.round(node.clientHeight * ratio));
    portrait(node,frame);
  }
  function openBook() {
    cancelGesture();
    $('gallery').hidden = false;
    $('field').inert = true;
    character = selected[0]?.key || fight.era+'_cavalry';
    setFilter('全部');
    $('close').focus();
  }
  function closeBook() {
    if (!$('enlarge').hidden) {
      $('enlarge').hidden = true;
      lastArt = null;
    } else {
      $('gallery').hidden = true;
      $('field').inert = false;
    }
  }

  function bind() {
    canvas.addEventListener('pointerdown',down);
    canvas.addEventListener('pointermove',move);
    canvas.addEventListener('pointerup',up);
    canvas.addEventListener('pointercancel',cancelGesture);
    canvas.addEventListener('pointerleave',()=>{hover=null;dirty=true;});
    canvas.addEventListener('contextmenu',e=>e.preventDefault());
    canvas.addEventListener('wheel',e=>{
      e.preventDefault();
      if (!fingers.size && !fight.result) zoom(Math.exp(-e.deltaY*0.0018),{x:e.clientX,y:e.clientY});
    },{passive:false});
    window.addEventListener('resize',resize);
    window.addEventListener('blur',()=>{panKey=false;cancelGesture();});
    window.addEventListener('keydown',e=>{
      if (e.ctrlKey || e.metaKey || e.repeat) return;
      if (e.code==='Escape') {
        if (!$('gallery').hidden) closeBook();
        else if (paused) pause(false);
        else { selected=[];updateHud(); }
        return;
      }
      if (!$('gallery').hidden) return;
      if (e.code==='KeyB') openBook();
      if (fight.result) return;
      if (e.code==='KeyA') chooseAll();
      if (e.code==='KeyS') order('guard');
      if (e.code==='AltLeft') panKey=true;
      if (e.code==='Space') { e.preventDefault();pause(!paused); }
      if (e.code==='Enter' && e.target.tagName!=='BUTTON') charge();
    });
    window.addEventListener('keyup',e=>{if(e.code==='AltLeft') panKey=false;});
    $('plus').onclick = () => zoom(1.36);
    $('minus').onclick = () => zoom(1/1.36);
    $('fit').onclick = () => zoom(0);
    $('all').onclick = chooseAll;
    $('hold').onclick = () => order('guard');
    $('charge').onclick = charge;
    $('era').onclick = () => reset(fight.era==='K' ? 'F' : 'K');
    $('pause').onclick = () => pause(!paused);
    $('resume').onclick = () => pause(false);
    $('reset').onclick = $('again').onclick = () => reset(fight.era);
    $('book').onclick = $('current').onclick = openBook;
    $('close').onclick = $('shrink').onclick = closeBook;
    $('detail').onclick = () => {
      lastArt = null;
      $('enlarge').hidden = false;
      $('shrink').focus();
    };
    for (const label of ['全部','骑兵','步军','操作手','农民']) {
      const button = document.createElement('button');
      button.textContent = label;
      button.onclick = () => setFilter(label);
      $('filters').append(button);
    }
  }

  function animate(now) {
    const dt = Math.min(0.12, Math.max(0,(now-lastTime)/1000));
    lastTime = now;
    if (!$('gallery').hidden) drawBook(now);
    else {
      if (!paused && !fight.result && fight.started) {
        accumulator += dt;
        while (accumulator >= 1/60) {
          fight.tick(1/60);
          accumulator -= 1/60;
        }
        updateHud();
      }
      if (!$('notice').hidden && now>noticeTime) $('notice').hidden = true;
      // Idle and paused formations stay in the canvas without resampling every sheet.
      if (dirty) { drawField();dirty=false; }
    }
    requestAnimationFrame(animate);
  }
  async function init() {
    if (!window.ROSTER || !window.ATLAS) throw new Error('未找到人物清单 data.js，请保留完整目录');
    const sources = new Set(['field']);
    for (const unit of window.ATLAS.units) {
      sheets.set(unit.id,unit.frames);
      for (const frame of unit.frames) sources.add(frame.sheet);
    }
    for (const unit of window.ROSTER) {
      info.set(unit.id,unit);
      if (!sheets.get(unit.id)?.length) throw new Error('缺少立绘　'+unit.name);
    }
    await Promise.all([...sources].map(readImage));
    for (const [key, frames] of sheets) {
      for (const frame of frames) {
        const image = images.get(frame.sheet);
        if (frame.w<=0 || frame.h<=0 || frame.x<0 || frame.y<0 || frame.x+frame.w>image.naturalWidth || frame.y+frame.h>image.naturalHeight) {
          throw new Error('人物图集尺寸不符　'+key);
        }
      }
    }
    resize();
    reset('K');
    bind();
    $('loading').hidden = true;
    lastTime = performance.now();
    animate(lastTime);
  }
  init().catch(error => {
    $('loading').textContent = error.message;
    console.error(error);
  });
})();
