// Offline release check. Drive the production reward rules with reproducible draws.
const {award,fresh}=require("./ascent");
const assert=require("node:assert/strict");
const {shop,skins}=require("./ascent.json");
const rare=shop.find(x=>x.id==="rare-1").amount, epic=shop.find(x=>x.id==="epic-1").amount;
let seed=71428;
function random(n) {
  seed=(Math.imul(seed,1664525)+1013904223)>>>0;
  return Math.floor(n*seed/4294967296);
}
for(const rate of [30,50,70]) {
  const metrics={thousand:[],rare:[],epic:[],day30:[]};
  for(let i=0;i<10000;i++) {
    const player=fresh();
    for(let day=1;day<=100;day++) {
      for(let round=1;round<=10;round++) award(player,random(100)<rate,round,random);
      if(day===30) metrics.day30.push(player.earned);
      if(player.trophies>=1000 && metrics.thousand.length===i) metrics.thousand.push(day);
      if(player.earned>=rare && metrics.rare.length===i) metrics.rare.push(day);
      if(player.earned>=epic && metrics.epic.length===i) metrics.epic.push(day);
      if(day>=30 && metrics.epic.length>i && metrics.thousand.length>i) break;
    }
  }
  for(const [metric,series] of Object.entries(metrics)) {
    assert.equal(series.length,10000);
    series.sort((a,b)=>a-b);
    console.log(rate+"% wins",metric,"p05/median/p95",series[499],series[4999],series[9499]);
  }
  // 113 ranked Road capsules plus the third-duel draw, excluding the optional shop daily.
  const expected={30:[20,27,57,4146],50:[16,26,53,4422],70:[13,24,50,4717]};
  assert.deepEqual(Object.values(metrics).map(series=>series[4999]),expected[rate]);
}

// Save from zero. Only Sun Ducker can also unlock via the separate free drop.
const costs=[...new Set(skins.filter(x=>x.amount).map(x=>x.amount))].sort((a,b)=>a-b);
const both=skins.filter(x=>x.at).reduce((n,x)=>n+x.amount,0);
for (const rate of [30,50,70]) {
  const targets=[...costs,both];
  const series=targets.map(()=>[]);
  for (let i=0;i<10000;i++) {
    const p=fresh();
    let k=0;
    for(let day=1;day<=365 && k<targets.length;day++) {
      for(let r=1;r<=10;r++) award(p,random(100)<rate,r,random);
      while(k<targets.length && p.earned>=targets[k]) series[k++].push(day);
    }
  }
  for(const [i,results] of series.entries()) {
    assert.equal(results.length,10000);
    results.sort((a,b)=>a-b);
    console.log(rate+"% wins",targets[i],"Shards, days p05/median/p95",results[499],results[4999],results[9499]);
  }
}
