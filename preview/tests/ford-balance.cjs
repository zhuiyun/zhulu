// node preview/tests/ford-balance.cjs --pairs 50 --seed 2718
// Paired control: keep geography, both starting economies and update order fixed.
// Swap the actual faction and AI personality between the west and east seats.
'use strict';
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInThisContext}=require('node:vm');

function loadGame(){
  const source=['map','economy','rules','game']
    .map(k=>readFileSync(join(__dirname,'..','ford-'+k+'.js'),'utf8')).join('\n');
  return runInThisContext('(()=>{"use strict";'+source+'\nreturn FordGame})()');
}
module.exports={loadGame};

if(require.main===module){
  const game=loadGame();
  const args=process.argv.slice(2);
  if(args.includes('--help')){
    console.log('node preview/tests/ford-balance.cjs [--pairs 1] [--seed 2718] [--difficulty 1] [--maps valley,ridge] [--eras kingdom,industry] [--json]');
    console.log('每张地图每个年代默认 1 对，全量为 --pairs 50。每对两局固定种子，交换势力与电脑性格。');
    process.exit(0);
  }
  const opts={};
  for(let i=0;i<args.length;i++){
    const key=args[i];
    if(key==='--json'){opts.json=true;continue;}
    if(!['--pairs','--seed','--difficulty','--maps','--eras'].includes(key)||!args[i+1])
      throw Error('参数无效 '+key+'，用 --help 查看用法');
    opts[key.slice(2)]=args[++i];
  }
  const pairs=Number(opts.pairs??1),seed=Number(opts.seed??2718),difficulty=Number(opts.difficulty??1);
  if(!Number.isSafeInteger(pairs)||pairs<1||!Number.isInteger(seed)||seed<1||seed+pairs-1>4294967295||
    ![0,1,2].includes(difficulty))throw Error('请检查样本数、种子和难度');
  function selection(raw,choices){
    const list=raw?raw.split(','):Object.keys(choices);
    if(list.some(k=>!Object.hasOwn(choices,k)))throw Error('有效选项 '+Object.keys(choices).join(','));
    return [...new Set(list)];
  }
  const maps=selection(opts.maps,game.maps),eras=selection(opts.eras,game.eras);
  const round=x=>Math.round(100*x)/100;
  function summarize(matches){
    const total=matches.length,times=matches.map(v=>v.tick/600).sort((a,b)=>a-b);
    const west=matches.filter(m=>m.winner===0).length,east=matches.filter(m=>m.winner===1).length;
    const draw=total-west-east,timeouts=matches.filter(m=>m.reason.startsWith('时间到')).length;
    let mirroredPairs=0;
    for(let i=0;i<total;i+=2){
      const a=matches[i],b=matches[i+1];
      if(a.tick===b.tick&&a.winner===(b.winner===-1?-1:1-b.winner)&&a.reason===b.reason&&
        a.score[0]===b.score[1]&&a.score[1]===b.score[0])mirroredPairs++;
    }
    const median=round((times[total/2-1]+times[total/2])/2);
    const decisiveWest=west+east?round(100*west/(west+east)):null;
    return {total,west,east,draw,decisiveWest,median,timeouts,mirroredPairs,
      flags:[decisiveWest===null?'全平':decisiveWest<40||decisiveWest>60?'出生位偏差':'',
        median<12||median>18?'节奏':'',timeouts>=total*.2?'超时':''].filter(Boolean)};
  }
  const matches=[],rows=[],started=Date.now(),allSides=[0,1];
  for(const map of maps)for(const era of eras){
    const results=[];
    for(let i=0;i<pairs;i++){
      const f=game.factions,p=[f[i%4],f[(i+1+Math.floor(i/4)%3)%4]];
      for(const swap of [false,true]){
        const s=game.create({map,era,seed:seed+i,difficulty,factions:swap?[...p].reverse():p});
        if(swap)[s.ai[0].style,s.ai[1].style]=[s.ai[1].style,s.ai[0].style];
        while(!s.result&&s.tick<12000)game.step(s,allSides);
        if(!s.result||![-1,0,1].includes(s.result.winner))throw Error('无结算 '+[map,era,s.seed,swap]);
        results.push({map,era,seed:s.seed,swap,factions:s.factions,styles:s.ai.map(a=>a.style),
          winner:s.result.winner,tick:s.tick,score:s.score,reason:s.result.reason});
      }
    }
    matches.push(...results);
    const row={map,era,...summarize(results)};
    rows.push(row);
    if(!opts.json)console.log(game.maps[map],game.eras[era],'西/东/平',[row.west,row.east,row.draw].join('/'),
      '西侧胜率(排除平局)',row.decisiveWest??'—','% 中位分钟',row.median,'超时',row.timeouts,
      '镜像',row.mirroredPairs+'/'+pairs,row.flags.join(' '));
  }
  const report={pairs,seed,difficulty,total:summarize(matches),rows,elapsedMs:Date.now()-started,matches};
  if(opts.json)console.log(JSON.stringify(report));
  else console.log(JSON.stringify({...report,rows:undefined,matches:undefined}));
}
