"use strict";
// Offline only. One sanitized {snapshot,ledger} object per line, from a consistent export.
// Include document IDs as eventId. Omit UID, account token and allocation secrets.
const {shop,skins,road,mastery,capsuleLevels}=require("./ascent.json");
const priced=[...shop,...skins.filter(x=>x.amount>0)];
// Earlier builds could sell or award these four characters. Only the offline
// auditor accepts the former prices. Current checkout always uses ascent.json.
const formerPrices={sun_ducker:[2500,5000],stripes:[2500,5000],burponaut:[5000,10000],flipshred:[7500,15000]};
const [iconPrice,rarePrice,epicPrice]=["icon-1","rare-1","epic-1"].map(id=>shop.find(x=>x.id===id).amount);
const assert=require("node:assert/strict");
const day=ms=>Math.floor(ms/86400000);
// Pre-level receipts used these 44 fixed grants and 50 thousand-trophy draws.
function priorGrant(at) {
  if (at<1000) return ({5:50,30:100,125:150,300:200,450:200,700:300})[at];
  if (at<20000) return ({250:50,750:100})[at%1000];
}
function audit({snapshot,ledger}) {
  const ids=new Set(),days=new Set(),items=new Set();
  const dailyDuels=new Map();
  let earned=0,paid=0,trophies=0,boxes=0,credits=0,choices=0,wins=0,rounds=0,limit=0;
  let privateInFirstTen=false;
  let income=0,icon=null,rare=null,epic=null,firstBuy=null,thousand=null,ownerGrant=false;
  for(const e of [...ledger].sort((a,b)=>(a.ended??a.time)-(b.ended??b.time))) {
    assert.ok(e.eventId && !ids.has(e.eventId) && e.version===1,"duplicate or invalid receipt");
    ids.add(e.eventId);
    if(e.source==="duel") {
      assert.equal(e.slot,e.eventId);
      if(e.reason) {
        assert.equal(e.shards,0);
        assert.equal(e.trophies,0);
        if(e.reason==="Pair limit reached") limit++;
        continue;
      }
      const date=day(e.ended);
      const round=(dailyDuels.get(date)||0)+1;
      dailyDuels.set(date,round);
      if (typeof e.won==="boolean") {
        // Historical receipts predate the eligibility marker and retain their original award.
        const gain=e.ascentFindMatch===false ? 0 : e.won?10:3;
        assert.equal(e.trophies,Math.max(0,Math.min(gain,road.at(-1).at-trophies)));
        assert.deepEqual(e.capsules.map(c=>c.shards),e.drops);
        for(const [i,c] of e.capsules.entries()) {
          assert.equal(c.id,e.slot+"-"+i);
          // The first draw on duel three can be capped. Historical receipts
          // and any additional Road drop still use the original tier values.
          const full=capsuleLevels[c.tier].shards;
          const capped=round===3 && i===0 && c.shards===100;
          assert.equal(c.shards,capped?Math.min(full,100):full);
          if(c.skin) assert.ok(Object.hasOwn(formerPrices,c.skin) && e.grants.includes(c.skin));
        }
      } else assert.ok([3,10].includes(e.trophies));
      assert.equal(e.shards,e.match+e.daily+e.milestones+e.drops.reduce((s,x)=>s+x,0));
      rounds++;
      if(rounds<=10 && e.ascentFindMatch===false) privateInFirstTen=true;
      if(e.won ?? e.trophies===10) wins++;
      days.add(date);
      earned+=e.shards;
      income+=e.shards;
      trophies+=e.trophies;
      const crossed = Math.floor((boxes+e.drops.length)/10)-Math.floor(boxes/10);
      const granted = e.choiceCredits ?? crossed;
      assert.ok(Number.isInteger(granted) && granted>=0 && granted<=crossed);
      credits+=granted;
      boxes+=e.drops.length;
      if(income>=iconPrice) icon??=rounds;
      if(income>=rarePrice) rare??=days.size;
      if(income>=epicPrice) epic??=days.size;
      if(trophies>=1000) thousand??=days.size;
    } else if(e.source==="daily") {
      const date=new Date(e.time).toISOString().slice(0,10).replaceAll("-","");
      assert.equal(e.eventId,"DailyCapsule"+date+"-0");
      assert.equal(e.id,e.eventId);
      assert.ok(Number.isInteger(e.earned) && e.earned>=10 && e.earned<=40);
      earned+=e.earned;
      income+=e.earned;
    } else if(e.source==="road" || e.source==="goal") {
      const goal=e.source==="goal";
      // The owner QA reset archives prior payouts under pre-reset-<node>.
      // Keep them in the balance audit while the original key is claimable again.
      const archived=ownerGrant && !goal && e.eventId==="pre-reset-"+e.id;
      const node=(goal?mastery:road).find(x=>x.id===e.id);
      assert.ok(node && (e.id===e.eventId || archived) && (goal?snapshot.mastery[node.key]>=node.amount:trophies>=node.at));
      const prior = !goal && !e.drop ? priorGrant(node.at) : 0;
      assert.equal(goal || (!!node.capsule && !prior),!!e.drop);
      if(e.drop?.crest) assert.ok(mastery.some(x=>x.id===e.drop.crest) && e.grants.includes(e.drop.crest));
      if(e.drop) {
        assert.equal(e.drop.id,e.id);
        assert.equal(e.drop.shards,[10,20,50,125,500][e.drop.tier]);
        // At multiples of 1,000 a genuine pre-level receipt can be below the new floor.
        const oldDraw = !goal && node.at%1000===0 && (node.at%10000!==0 || e.drop.tier>=3);
        assert.ok(oldDraw || capsuleLevels[(node.dots || 1)-1].odds[e.drop.tier]>0);
        boxes++;
      }
      assert.equal(e.earned,(prior||0)+(e.drop?.shards||0));
      earned+=e.earned;
      income+=e.earned;
      credits+=e.choiceCredits;
    } else if(e.source==="ownerLockerReset") {
      assert.ok(ownerGrant && e.eventId==="owner-locker-reset-v3");
      assert.deepEqual([e.boxes,e.choiceCredits,e.earned],[-353,-10,15000]);
      assert.deepEqual([boxes,credits-choices,earned,paid],[353,10,15000,0]);
      boxes+=e.boxes;
      credits+=e.choiceCredits;
      earned+=e.earned;
      items.clear();
    } else if(e.source==="ownerRoadReset") {
      assert.ok(ownerGrant && e.eventId==="owner-road-reset-v2");
      assert.equal(e.boxes,-353);
      assert.equal(e.choiceCredits,-12);
      boxes+=e.boxes;
      credits+=e.choiceCredits;
    } else if(e.source==="ownerGrant" && e.eventId==="owner-shards-20261229") {
      // One test balance credit on the original QA wallet, with no Apple lot or rewards.
      assert.ok(ownerGrant);
      assert.deepEqual([e.earned,e.topUp,e.paid,e.trophies,e.milestones,e.choiceCredits,e.drops,e.grants],
        [50000,50000,0,0,0,0,[],[]]);
      earned+=e.earned;
    } else if(e.source==="ownerGrant") {
      assert.equal(e.eventId,"owner-road-v1");
      ownerGrant=true;
      assert.equal(e.paid,0);
      assert.equal(e.trophies,road.at(-1).at);
      // This one-off grant was settled under the original 353-capsule schedule.
      assert.equal(e.drops.length,353);
      assert.equal(e.milestones,3850);
      assert.ok(Number.isSafeInteger(e.topUp) && e.topUp>=0);
      assert.equal(e.earned,e.milestones+e.drops.reduce((sum,x)=>sum+x,0)+e.topUp);
      earned+=e.earned;
      trophies+=e.trophies;
      boxes+=e.drops.length;
      credits+=e.choiceCredits;
    } else if(e.source==="buy" || e.source==="choose") {
      assert.ok(!items.has(e.id));
      items.add(e.id);
      if(e.source==="choose") choices++;
      else {
        const cost=-e.earned-e.paid;
        const item=priced.find(x=>x.id===e.id);
        // Nova and Ember used to cost 15,000. Keep earlier two-thirds quotes
        // readable without making these skins eligible for legacy capsule grants.
        const oldSkin=(e.id==="nova" || e.id==="ember") && (cost===15000 || cost===10000);
        assert.ok(item && (item.amount===cost || oldSkin || item.amount*2===cost*3) ||
          (Object.hasOwn(formerPrices,e.id) && formerPrices[e.id].includes(cost)));
        if(e.paid===0) firstBuy??=days.size;
      }
      earned+=e.earned;
      paid+=e.paid;
    } else {
      assert.ok(e.eventId.startsWith(e.reversed?"refund-":"apple-"));
      assert.ok(Number.isSafeInteger(e.paid));
      paid+=e.paid;
    }
  }
  assert.deepEqual([earned,paid,trophies,boxes,credits-choices],
    [snapshot.earned,snapshot.paid,snapshot.trophies+(snapshot.trophyOverflow||0),snapshot.boxes,snapshot.choices],"wallet mismatch");
  // The 150-Shard floor includes Road grants. Private rooms cannot guarantee those.
  assert.ok(earned>=0 && paid>=0 && (ownerGrant || snapshot.manualRoad || snapshot.roadClaims || rounds<10 || privateInFirstTen || (icon && icon<=10)));
  // Reconcile old suit receipts above, then measure coverage against the active shop.
  const visible=priced.filter(x=>!x.name.endsWith(" skin"));
  const left=visible.filter(x=>!snapshot.owned.includes(x.id));
  const first=days.values().next().value;
  return {rounds,wins,activeDays:days.size,icon,rare,epic,firstBuy,thousand,limit,
    firstDay:first,returnedD1:days.has(first+1),returnedD7:days.has(first+7),
    balance:earned+paid,shopOwned:visible.length-left.length,
    covered:earned+paid>=left.reduce((s,x)=>s+x.amount,0)};
}
module.exports=audit;
if(require.main===module) {
  const lines=require("node:readline").createInterface({input:process.stdin});
  lines.on("line",line=>{if(line.trim()) console.log(JSON.stringify(audit(JSON.parse(line))));});
}
