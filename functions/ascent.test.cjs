"use strict";
const {test,after} = require("node:test");
const assert = require("node:assert/strict");
const a = require("./ascent");
const catalog = require("./ascent.json");
const {randomBytes} = require("node:crypto");
const {initializeApp} = require("firebase-admin/app");
const {getFirestore} = require("firebase-admin/firestore");
const local = process.env.FIRESTORE_EMULATOR_HOST === "127.0.0.1:18183";
const db = local && getFirestore(initializeApp({projectId:"demo-ascent-"+process.pid}));
const integration = (name,fn) => test(name,{skip:!local},fn);
after(async () => { if (db) await db.terminate(); });
const id = () => randomBytes(10).toString("hex");
const read = uid => a.account(db,uid,{action:"read"});
const wallet = uid => db.collection("ascentPlayers").doc(uid);
async function duel(players,extra={},ended=Date.now()) {
  const teams = require("./team-match");
  const ref = teams.queue(db).collection("servers").doc();
  const key = randomBytes(32).toString("hex");
  await ref.create({...teams.route,players,match:ref.id,mode:"dyson",seats:players.map(()=>randomBytes(24).toString("hex")),
    ascentKey:key,ascentFindMatch:true,active:true,state:"ready",requestId:id(),created:ended-10000,deadline:ended+100000,...extra});
  const body = {slot:ref.id,ended,inputs:3,interrupted:false,side:1};
  return (patch={},secret=key)=>a.settle(db,{...body,...patch},secret,ended+500);
}

test("one schedule, unique references and exact road budgets",()=>{
  assert.deepEqual(catalog,require("../Assets/Game/Resources/Ascent.json"));
  const {road,shop,choices,mastery,skins} = catalog;
  assert.equal(new Set([...road,...shop,...choices,...mastery,...skins].map(x=>x.id)).size,185);
  assert.ok(road.every((x,i)=>x.at>(road[i-1]?.at||0) && x.id==="road-"+x.at));
  assert.equal(shop.reduce((n,x)=>n+x.amount,0),52950);
  const stock=[...shop,...skins].filter(x=>x.amount>0);
  const prior={icon:100,emote:200,banner:300,tint:500,trail:1000,pose:1500,rare:2500,epic:5000,
    turtle:1500,sun_ducker:5000,stripes:5000,burponaut:10000,flipshred:15000,solmolt:15000};
  assert.equal(stock.length,47);
  for(const item of stock) {
    const discounted=item.id==="nova" || item.id==="ember";
    assert.equal(item.amount,discounted?1000:prior[item.id.split("-")[0]]*1.5,item.id);
  }
  assert.ok(choices.every(x=>x.amount===0) && skins.find(x=>x.id==="beard").amount===0);
  const p=a.fresh();
  let shards=0;
  for(let i=1;i<=5000;i++){
    const receipt=a.award(p,true,21,()=>12);
    shards+=receipt.milestones;
    if(i===100) assert.deepEqual([shards,p.boxes,p.owned.length],[0,12,10]);
    assert.equal(p.owned.includes("turtle"),i>=2000);
    assert.equal(p.owned.includes("solmolt"),i>=5000);
  }
  assert.deepEqual([shards,p.boxes,p.owned.length],[0,113,37]);
  assert.deepEqual(a.award(p,false,1).grants,[]);
  assert.equal(p.trophies,50000);
  assert.equal(a.award(p,true,2).trophies,0);
});

test("first session, round 20/21, and a 30 day economy",()=>{
  const p=a.fresh();
  for(let i=1;i<=3;i++) a.award(p,false,i);
  assert.equal(p.trophies,9);
  assert.ok(p.earned>=105 && p.earned<=645);
  const floor=a.fresh();
  for(let i=1;i<=10;i++) a.award(floor,false,i,()=>12);
  assert.equal(floor.earned,150);
  assert.equal(floor.earned,catalog.shop.find(x=>x.id==="icon-1").amount);
  assert.equal(a.award(p,true,20).match,9);
  assert.equal(a.award(p,true,21).match,0);
  const q=a.fresh();
  for(let d=0;d<30;d++) for(let r=1;r<=10;r++) a.award(q,r%2===0,r);
  assert.deepEqual([q.trophies,q.boxes,q.choices],[1950,45,4]);
  assert.ok(q.earned>=3695 && q.earned<=13500);
});

test("third eligible duel caps only its own capsule at 100 across all tickets",()=>{
  const counts=new Map();
  let total=0;
  for(let ticket=0;ticket<100;ticket++) {
    const p={...a.fresh(),roadClaims:[],boxes:9};
    const stream=[ticket,0,0,0,0];
    const r=a.award(p,false,3,()=>stream.shift());
    const [drop]=r.capsules;
    assert.equal(r.capsules.length,1);
    assert.deepEqual(r.drops,[drop.shards]);
    assert.equal(r.shards,5+drop.shards);
    assert.equal(p.earned,r.shards);
    assert.equal(drop.skin,"sun_ducker");
    assert.equal(drop.crest,"mastery-1");
    assert.equal(r.choiceCredits,1);
    assert.equal(drop.shards,Math.min(100,catalog.capsuleLevels[drop.tier].shards));
    counts.set(drop.shards,(counts.get(drop.shards)||0)+1);
    total+=drop.shards;
  }
  assert.deepEqual([...counts],[[10,55],[20,27],[50,12],[100,6]]);
  assert.equal(total,2290);
  const p={...a.fresh(),roadClaims:[],trophies:50000};
  for(let round=1;round<=21;round++) {
    const r=a.award(p,true,round,()=>99);
    assert.deepEqual(r.drops,round===3?[100]:[]);
  }
  assert.equal(p.earned,310);
});

test("third duel preserves a simultaneous Road jackpot and audits legacy payouts",()=>{
  const audit=require("./ascent-audit.cjs"), p=a.fresh(), ledger=[];
  for(let round=1;round<=3;round++) {
    const slot="match"+round;
    const result=a.award(p,true,round,()=>99,{slot});
    ledger.push({source:"duel",version:1,eventId:slot,slot,ended:round,...result});
  }
  const third=ledger[2];
  assert.deepEqual(third.drops,[100,500]);
  assert.equal(third.shards,609);
  audit({snapshot:p,ledger});
  function adjust(receipt,i,amount) {
    const delta=amount-receipt.drops[i];
    receipt.capsules[i].shards=receipt.drops[i]=amount;
    receipt.shards+=delta;
    p.earned+=delta;
  }
  adjust(third,0,500); // Pre-cap third duel.
  audit({snapshot:p,ledger});
  adjust(third,1,100);
  assert.throws(()=>audit({snapshot:p,ledger}));
  adjust(third,1,500);
  adjust(ledger[0],0,100);
  assert.throws(()=>audit({snapshot:p,ledger}));
});

test("every free draw ticket, independent skin odds and duplicate protection",()=>{
  const counts=[0,0,0,0,0], skins=new Set();
  for (let tierTicket=0;tierTicket<100;tierTicket++) {
    let hits=0;
    for (let skinTicket=0;skinTicket<100;skinTicket++) {
      const stream=[tierTicket,skinTicket,0];
      const c=a.draw(a.fresh(),()=>stream.shift());
      assert.equal(c.shards,[10,20,50,125,500][c.tier]);
      if(skinTicket===0) counts[c.tier]++;
      if(c.skin) {hits++; skins.add(c.skin);}
    }
    assert.equal(hits,1);
  }
  assert.deepEqual(counts,[55,27,12,5,1]);
  assert.deepEqual([...skins],["sun_ducker"]);
  const p=a.fresh();
  const apple=new Set(["sun_ducker"]);
  assert.equal(a.draw(p,()=>0,apple).skin,"");
  assert.equal(a.draw(p,()=>0).skin,"sun_ducker");
  assert.equal(a.draw(a.fresh(),()=>0,apple).skin,"");
  for(let i=0;i<8;i++) a.draw(p,()=>1);
  assert.equal(p.choices,1);
});

integration("server forfeits preserve participation checks, exclude a CPU loss and settle once",async()=>{
  const players=[id(),id()];
  const finish=await duel(players);
  await assert.rejects(finish({forfeit:-1},"0".repeat(64)));
  for (const forfeit of [1,2,true,"-1"]) await assert.rejects(finish({forfeit}));
  await assert.rejects(finish({forfeit:-1,interrupted:true}));
  await Promise.all([finish({forfeit:-1}),finish({forfeit:-1})]);
  const [winner,quitter]=await Promise.all(players.map(read));
  assert.equal(winner.trophies,10);
  assert.equal(quitter.trophies,0);
  assert.equal(quitter.last.reason,"Forfeit");
  await (await duel(players))({inputs:1,forfeit:-1});
  assert.equal((await read(players[0])).trophies,10);
  const cpu=await duel([players[0]],{rankedCpu:true,cpuTrophies:50000,cpuName:17,
    seats:[randomBytes(24).toString("hex"),"cpu"]});
  await assert.rejects(cpu({inputs:1,forfeit:-1}));
  await cpu({inputs:1,side:-1,forfeit:1});
  assert.equal((await read(players[0])).last.reason,"Forfeit");
});

integration("two seats, concurrent retries, invalid authority and pair reset",async()=>{
  const players=[id(),id()];
  const now=Date.UTC(2026,11,25,23,59,58);
  const send=await duel(players,{},now);
  await assert.rejects(send({},"a".repeat(64)));
  await Promise.all([send(),send(),send()]);
  const [p,q]=await Promise.all(players.map(read));
  assert.deepEqual([p.trophies,p.boxes,q.trophies,q.earned],[10,1,3,25]);
  for(let i=1;i<=10;i++) await (await duel([...players].reverse(),{},now))({side:-1});
  const cap=await read(players[0]);
  assert.equal(cap.trophies,100);
  assert.equal(cap.last.reason,"Pair limit reached");
  await (await duel(players,{mode:"rift"},now+3000))();
  assert.equal((await read(players[0])).last.daily,20);
  await (await duel(players))({interrupted:true});
  await (await duel(players))({inputs:1});
  assert.equal((await read(players[0])).trophies,110);
  await assert.rejects((await duel([...players,id(),id()]))());
  await assert.rejects((await duel([players[0],players[0]]))());
});

integration("atomic store, choice, verified purchase, spent refund and replay",async()=>{
  const uid=id(),p=a.fresh();
  p.earned=150;p.choices=1;
  await wallet(uid).create(p);
  const buy={action:"buy",version:1,id:"icon-1",price:150};
  await assert.rejects(a.account(db,uid,{...buy,price:0}));
  await Promise.all([a.account(db,uid,buy),a.account(db,uid,buy)]);
  await assert.rejects(a.account(db,uid,{...buy,id:"icon-2"}));
  await a.account(db,uid,{action:"choose",version:1,id:"frame-1",price:0});
  assert.equal((await read(uid)).choices,0);
  const product="com.alvin.entropy.shards.500";
  await assert.rejects(a.account(db,uid,{action:"intent",id:product},false,true));
  await a.account(db,uid,{action:"intent",id:product},true,true);
  const second=await a.account(db,uid,{action:"intent",id:"com.alvin.entropy.shards.2600"},true,true);
  assert.equal(second.intents,undefined);
  const t={productId:product,appAccountToken:p.token,quantity:1,type:"Consumable",bundleId:"com.alvin.entropy",
    environment:"Sandbox",purchaseDate:Date.now(),transactionId:String(Date.now())};
  await assert.rejects(a.apple(db,uid,t,"Production"));
  await a.apple(db,uid,t,"Sandbox");
  await a.apple(db,uid,t,"Sandbox");
  await assert.rejects(a.apple(db,id(),t,"Sandbox"));
  assert.equal((await read(uid)).paid,500);
  await a.account(db,uid,{...buy,id:"icon-2"});
  t.revocationDate=Date.now();
  await a.apple(db,uid,t,"Sandbox");
  await a.apple(db,uid,t,"Sandbox");
  const end=await read(uid);
  assert.deepEqual([end.earned,end.paid,end.review],[0,0,true]);
});

for (const mode of ["dyson","rift"]) integration(mode+" code rooms pay no trophies to either seat, then Find Match scores once",async t=>{
  const name="room-"+mode;
  const db=getFirestore(initializeApp({projectId:"demo-ascent-"+name+"-"+process.pid},name));
  t.after(()=>db.terminate());
  const teams=require("./team-match"), routing=require("./coliseum-routing");
  const u=id(),v=id(),host=id()+id().slice(0,12),guest=id()+id().slice(0,12);
  const prior=process.env.ASCENT_REWARDS;
  process.env.ASCENT_REWARDS="1";
  try {
    const send=(uid,action,code)=>teams.update(db,uid,{...teams.route,mode,size:2,
      action,attempt:uid===u?host:guest,code,ascentFindMatch:!!code,rankedCpu:true});
    const profile=uid=>a.account(db,uid,{action:"read"});
    const {code}=await send(u,"host");
    assert.equal((await send(v,"enter",code)).pairLeft,10);
    assert.equal((await send(u,"start",code)).status,"starting");
    const root=teams.queue(db);
    const slot=(await root.collection("rooms").doc(code).get()).get("slot");
    const ref=root.collection("servers").doc(slot);
    let key;
    await routing.provision(ref,async (path,options)=>{
      if (options) {
        const env=JSON.parse(options.body).environment_variables;
        assert.ok(env.every(x=>x.is_hidden));
        key=env.find(x=>x.key==="ASCENT_KEY").value;
        assert.equal(env.find(x=>x.key==="ASCENT_SLOT").value,slot);
        return {request_id:id()};
      }
      return {status:"ready",fqdn:"127.0.0.1",ports:{gameport:{internal:7777,external:19870,protocol:"UDP"}}};
    },async()=>{},teams);
    const r1=await send(u,"room",code),r2=await send(v,"room",code);
    assert.notEqual(r1.seat,r2.seat);
    assert.equal(r1.ascentSlot,slot);
    assert.ok(!JSON.stringify([r1,r2]).includes(key));
    assert.equal((await ref.get()).get("ascentFindMatch"),false);
    const side=mode==="rift"?1:-1;
    const result={slot,ended:Date.now(),side,inputs:3,interrupted:false,ascentFindMatch:true,trophies:50000};
    await a.settle(db,result,key);
    await a.settle(db,result,key);
    for(const [uid,seat] of [[u,1],[v,-1]]) {
      const p=await profile(uid);
      assert.deepEqual([p.trophies,p.last.trophies,p.earned,p.boxes,p.daily],[0,0,side===seat?29:25,0,1]);
      assert.deepEqual(p.last.grants,[]);
      const row=await db.collection("ascentPlayers").doc(uid).collection("ledger").doc(slot).get();
      const receipt={eventId:slot,...row.data()};
      assert.equal(receipt.ascentFindMatch,false);
      require("./ascent-audit.cjs")({snapshot:p,ledger:[receipt]});
    }
    await ref.update({active:false});

    // A subsequent public duel between the same accounts uses its own source, even after a retry.
    assert.equal((await send(u,"join")).status,"waiting");
    assert.equal((await send(v,"join")).status,"starting");
    const tickets=root.collection(mode==="rift"?"riftTickets2":"tickets2");
    const next=(await tickets.doc(u).get()).get("slot");
    const ranked=root.collection("servers").doc(next);
    const allocation=(await ranked.get()).data();
    assert.equal(allocation.ascentFindMatch,true);
    await ranked.update({state:"ready",requestId:id()});
    const finish=()=>a.settle(db,{...result,slot:next,ended:Date.now(),ascentFindMatch:false},allocation.ascentKey);
    await finish();
    await finish();
    for (const [index,uid] of allocation.players.entries()) {
      const p=await profile(uid);
      assert.equal(p.trophies,side===(index?-1:1)?10:3);
      assert.equal(p.daily,2);
    }
    await ranked.update({active:false});
  } finally {
    if (prior===undefined) delete process.env.ASCENT_REWARDS;
    else process.env.ASCENT_REWARDS=prior;
  }
});

test("private duels never cross a Road milestone, including the third-duel capsule",()=>{
  const p=a.fresh(), ledger=[], audit=require("./ascent-audit.cjs");
  for(let round=1;round<=10;round++) {
    const slot="private"+round;
    const result=a.award(p,false,round,()=>12,{slot,findMatch:false});
    assert.equal(result.trophies,0);
    assert.deepEqual(result.grants,[]);
    ledger.push({source:"duel",version:1,eventId:slot,slot,ended:round,ascentFindMatch:false,...result});
  }
  assert.deepEqual([p.trophies,p.earned,p.boxes],[0,90,1]);
  audit({snapshot:p,ledger});
  ledger[0].trophies=3;
  assert.throws(()=>audit({snapshot:{...p,trophies:3},ledger}));
});

integration("unmarked allocations preserve existing trophies and cannot unlock the next Road reward",async()=>{
  const players=[id(),id()];
  for (const uid of players) await wallet(uid).create({...a.fresh(),trophies:49999,roadClaims:[]});
  const finish=await duel(players,{ascentFindMatch:null});
  await finish({ascentFindMatch:true});
  for (const uid of players) {
    assert.equal((await read(uid)).trophies,49999);
    await assert.rejects(a.account(db,uid,{action:"collect",manualRoad:true,id:"road-50000"}));
  }
});

integration("server-filled Find Match CPU duels still award trophies",async t=>{
  // The general settlement fixtures leave active slots. Exercise the real four-server cap in a clean pool.
  const db=getFirestore(initializeApp({projectId:"demo-ascent-cpu-"+process.pid},"cpu"));
  t.after(()=>db.terminate());
  const teams=require("./team-match");
  const prior=process.env.ASCENT_REWARDS;
  process.env.ASCENT_REWARDS="1";
  t.after(()=>{ if(prior===undefined) delete process.env.ASCENT_REWARDS; else process.env.ASCENT_REWARDS=prior; });
  const uid=id(), attempt=randomBytes(16).toString("hex"), start=Date.now()-90000;
  const search=elapsed=>teams.update(db,uid,{...teams.route,mode:"rift",size:2,attempt,
    action:elapsed?"poll":"join",rankedCpu:true},()=>start+elapsed);
  for(let t=0;t<90000;t+=10000) assert.equal((await search(t)).status,"waiting");
  assert.equal((await search(90000)).rankedCpu,true);
  const root=teams.queue(db);
  const slot=(await root.collection("riftTickets2").doc(uid).get()).get("slot");
  const ref=root.collection("servers").doc(slot);
  const reservation=(await ref.get()).data();
  assert.equal(reservation.ascentFindMatch,true);
  await ref.update({state:"ready",requestId:id()});
  await a.settle(db,{slot,ended:Date.now(),side:1,inputs:1,interrupted:false},reservation.ascentKey);
  assert.equal((await a.account(db,uid,{action:"read"})).trophies,10);
  await ref.update({active:false});
});

integration("linked buyers keep all four packs with excess Shards or a complete collection",async()=>{
  const uid=id(),ref=wallet(uid),p=a.fresh();
  const products=[500,2600,5300,25000].map(n=>"com.alvin.entropy.shards."+n);
  const read=(linked=true,sales=true)=>a.account(db,uid,{action:"read",manualRoad:true},linked,sales);
  const reserve=(id,linked=true,sales=true)=>a.account(db,uid,{action:"intent",id,manualRoad:true},linked,sales);
  await ref.create({...p,trophies:50000,earned:28163,roadClaims:[]});
  assert.deepEqual((await read()).offers,products);
  await ref.update({earned:200000,owned:[...catalog.shop,...catalog.skins].map(x=>x.id)});
  for(const product of products) {
    assert.deepEqual((await read()).offers,products);
    const view=await reserve(product);
    assert.deepEqual(view.offers,products);
    assert.equal(view.paid,0);
    assert.equal(view.earned,200000);
  }
  for(const [linked,sales] of [[true,false],[false,true]]) {
    assert.deepEqual((await read(linked,sales)).offers,[]);
    await assert.rejects(reserve(products[0],linked,sales));
  }
  await ref.update({review:true});
  assert.deepEqual((await read()).offers,[]);
  await assert.rejects(reserve(products[3]));
});

integration("refresh keeps eligible Shard packs after a 500 intent and each verified top-up",async()=>{
  const uid=id(),account=a.fresh(),amounts=[500,2800,6000,32000];
  const products=[500,2600,5300,25000].map(n=>"com.alvin.entropy.shards."+n);
  await wallet(uid).create(account);
  const refresh=()=>a.account(db,uid,{action:"read"},true,true);
  let balance=0;
  for (const [index,productId] of products.entries()) {
    await a.account(db,uid,{action:"intent",id:productId},true,true);
    const pending=await refresh();
    assert.deepEqual(pending.packAmounts,amounts);
    assert.deepEqual(pending.offers,products);
    assert.equal(pending.paid,balance);
    const order={productId,appAccountToken:account.token,quantity:1,type:"Consumable",bundleId:"com.alvin.entropy",
      environment:"Sandbox",purchaseDate:Date.now(),transactionId:String(Date.now())+index};
    await a.apple(db,uid,order,"Sandbox");
    await a.apple(db,uid,order,"Sandbox");
    balance+=amounts[index];
    const settled=await refresh();
    assert.equal(settled.paid,balance);
    assert.deepEqual(settled.offers,products);
  }
});

integration("original reservations deliver the new total and old refunds use the original credit",async()=>{
  const uid=id(),ref=wallet(uid),productId="com.alvin.entropy.shards.25000";
  const transactionId=String(Date.now())+"777",now=Date.now(),p=a.fresh();
  await ref.create({...p,paid:25000,lots:[{id:transactionId,left:25000}],
    intents:{25000:{created:now,count:1,held:1,holdUntil:now+120000}}});
  await db.collection("ascentOrders").doc(transactionId).create({uid,product:productId,paid:25000,environment:"Sandbox"});
  const t={productId,appAccountToken:p.token,quantity:1,type:"Consumable",bundleId:"com.alvin.entropy",
    environment:"Sandbox",purchaseDate:now,transactionId};
  await a.apple(db,uid,t,"Sandbox");
  assert.equal((await read(uid)).paid,25000);
  await a.apple(db,uid,{...t,revocationDate:now},"Sandbox");
  const refunded=await read(uid);
  assert.deepEqual([refunded.paid,refunded.review],[0,false]);
  await a.apple(db,uid,{...t,transactionId:transactionId+"1"},"Sandbox");
  assert.equal((await read(uid)).paid,32000);
});

integration("32,000-Shard Vault requires a current offer and settles exactly once, including refunds",async()=>{
  const uid=id(),ref=wallet(uid),productId="com.alvin.entropy.shards.25000";
  const query=(action="read",id=productId)=>a.account(db,uid,{action,id,manualRoad:true,version:1},true,true,true);
  const account={...a.fresh(),sandboxTester:true,roadClaims:[]};
  await ref.set(account);
  const view=await query();
  assert.deepEqual(view.offers,[500,2600,5300,25000].map(n=>"com.alvin.entropy.shards."+n));
  const t={productId,appAccountToken:view.token,quantity:1,type:"Consumable",bundleId:"com.alvin.entropy",
    environment:"Sandbox",purchaseDate:Date.now(),transactionId:String(Date.now())+"25000"};
  await assert.rejects(a.apple(db,uid,t,"Sandbox")); // No intent yet.
  await assert.rejects(query("intent","com.alvin.entropy.shards.25001"));
  await query("intent");
  await assert.rejects(a.apple(db,uid,{...t,quantity:2},"Sandbox"));
  await assert.rejects(a.apple(db,uid,t,"Production"));
  await assert.rejects(a.apple(db,uid,{...t,appAccountToken:a.fresh().token},"Sandbox"));
  await Promise.all([a.apple(db,uid,t,"Sandbox"),a.apple(db,uid,t,"Sandbox")]);
  const paid=await query();
  assert.deepEqual([paid.paid,paid.earned,paid.trophies,paid.boxes],[32000,0,0,0]);
  assert.equal((await ref.collection("ledger").get()).size,1);
  for (const id of ["solmolt","turtle"]) {
    const price=catalog.skins.find(x=>x.id===id).amount;
    await a.account(db,uid,{action:"buy",id,price,version:1,manualRoad:true});
  }
  assert.equal((await query()).paid,7250);
  const reversed={...t,revocationDate:Date.now()};
  await a.apple(db,uid,reversed,"Sandbox");
  await a.apple(db,uid,reversed,"Sandbox");
  const end=await query();
  assert.deepEqual([end.paid,end.earned,end.review,end.offers],[0,0,true,[]]);
  const ledger=(await ref.collection("ledger").get()).docs.map(row=>({...row.data(),eventId:row.id}));
  require("./ascent-audit.cjs")({snapshot:end,ledger});
});

integration("the Vault stays available after the old excess limit and pending orders",async()=>{
  const uid=id(),ref=wallet(uid),productId="com.alvin.entropy.shards.25000";
  const stock=[...catalog.shop.filter(x=>!x.name.endsWith(" skin")),...catalog.skins].reduce((sum,x)=>sum+x.amount,0);
  const request=action=>a.account(db,uid,{action,id:productId,manualRoad:true},true,true,true);
  await ref.set({...a.fresh(),sandboxTester:true,earned:stock-2267});
  for(const action of ["read","intent","read"]) {
    const p=await request(action);
    assert.ok(p.offers.includes(productId));
    assert.equal(p.paid,0);
  }
  assert.equal((await ref.get()).get("intents.25000.count"),1);
});

integration("signed-in clients cannot read or mutate private records",async()=>{
  const project="demo-ascent-rules-"+process.pid;
  const base="http://127.0.0.1:18183";
  const rules=require("node:fs").readFileSync(require.resolve("../firestore.rules"),"utf8");
  const response=await fetch(base+"/emulator/v1/projects/"+project+":securityRules",{
    method:"PUT",headers:{"Content-Type":"application/json"},
    body:JSON.stringify({rules:{files:[{name:"firestore.rules",content:rules}]}})
  });
  assert.equal(response.status,200,await response.text());
  const encode=x=>Buffer.from(JSON.stringify(x)).toString("base64url");
  const uid=id(), now=Math.floor(Date.now()/1000);
  const token=encode({alg:"none",typ:"JWT"})+"."+encode({aud:project,sub:uid,user_id:uid,
    exp:now+3600,iat:now,auth_time:now,iss:"https://securetoken.google.com/"+project,
    firebase:{sign_in_provider:"anonymous",identities:{}}})+".";
  const headers={Authorization:"Bearer "+token,"Content-Type":"application/json"};
  const root=base+"/v1/projects/"+project+"/databases/(default)/documents/";
  assert.equal((await fetch(root+"players/"+uid,{headers})).status,404);
  for (const path of ["ascentPlayers/"+uid,"ascentPlayers/"+uid+"/ledger/event",
    "ascentPlayers/"+uid+"/days/today","ascentPlayers/"+uid+"/capsules/receipt",
    "ascentPlayers/"+uid+"/unlocks/mastery-1","ascentOrders/test","ascentPairs/test",
    "coliseumQueues/coliseum-teams-1/servers/test"]) {
    assert.equal((await fetch(root+path,{headers})).status,403,path);
    assert.equal((await fetch(root+path,{headers,method:"PATCH",body:'{"fields":{"paid":{"integerValue":"500"}}}'})).status,403,path);
  }
});

integration("audit reconstructs both buckets and catches drift and repeated receipts",async()=>{
  const uid=id(),opponent=id();
  for(let n=0;n<10;n++) await (await duel([uid,opponent]))({side:-1});
  const snapshot=await a.account(db,uid,{action:"buy",id:"icon-1",price:150,version:1});
  const ledger=(await wallet(uid).collection("ledger").get()).docs.map(d=>({...d.data(),eventId:d.id}));
  const audit=require("./ascent-audit.cjs");
  assert.ok(audit({snapshot,ledger}).icon<=10);
  const active=[...catalog.shop.filter(x=>!x.name.endsWith(" skin")),...catalog.skins.filter(x=>x.amount)];
  const complete=audit({snapshot:{...snapshot,owned:active.map(x=>x.id)},ledger});
  assert.equal(complete.shopOwned,41);
  assert.equal(complete.covered,true);
  const old=ledger.map(e=>e.source==="buy" ? {...e,earned:-100} : e);
  audit({snapshot:{...snapshot,earned:snapshot.earned+50},ledger:old});
  assert.throws(()=>audit({snapshot:{...snapshot,earned:snapshot.earned+49},
    ledger:old.map(e=>e.source==="buy"?{...e,earned:-101}:e)}));
  assert.throws(()=>audit({snapshot:{...snapshot,paid:1},ledger}),/wallet mismatch/);
  assert.throws(()=>audit({snapshot,ledger:[...ledger,ledger[0]]}),/duplicate/);
});

test("yearly budgets at the common drop floor and trophy cap",()=>{
  const stock=[...catalog.shop.filter(x=>!x.name.endsWith(" skin")),...catalog.skins].reduce((s,item)=>s+item.amount,0);
  assert.equal(stock,102200);
  for(const [rounds,wins,boxes,total] of [[10,5,451,42565],[20,12,478,73000],[20,20,478,84680]]) {
    const p=a.fresh();
    for(let day=0;day<365;day++)
      for(let n=1;n<=rounds;n++) a.award(p,n<=wins,n,()=>12);
    assert.deepEqual([p.boxes,p.choices,p.earned],[boxes,catalog.choices.length,total]);
  }
});

integration("revocation before pending delivery and out-of-order pack approval",async()=>{
  const uid=id(),productId="com.alvin.entropy.shards.500";
  const p=await a.account(db,uid,{action:"intent",id:productId},true,true);
  const t={appAccountToken:p.token,quantity:1,type:"Consumable",bundleId:"com.alvin.entropy",
    environment:"Sandbox",productId,purchaseDate:Date.now(),transactionId:String(Date.now())+"13"};
  await a.apple(db,uid,{...t,revocationDate:Date.now()},"Sandbox");
  await a.apple(db,uid,t,"Sandbox");
  assert.equal((await read(uid)).paid,0);
  await a.account(db,uid,{action:"intent",id:productId},true,true);
  await a.account(db,uid,{action:"intent",id:productId},true,true);
  await Promise.all(["11","12"].map(suffix=>a.apple(db,uid,{...t,transactionId:t.transactionId+suffix},"Sandbox")));
  assert.equal((await read(uid)).paid,1000);
});

integration("new account mastery is server-only, mode and seat scoped, capped and atomic",async()=>{
  const [uid,other]=[id(),id()];
  const bad=await duel([uid,other]);
  await assert.rejects(bad({recoveries:4}));
  await bad({interrupted:true,recoveries:3});
  await assert.rejects(a.account(db,uid,{action:"equip",id:"mastery-1"}));
  await assert.rejects(a.account(db,uid,{action:"buy",id:"mastery-1",price:3,version:1}));
  for (let i=0;i<5;i++) {
    const send=await duel([uid,other]);
    await Promise.all([send({recoveries:1}),send({recoveries:1})]);
  }
  for (let i=0;i<3;i++) await (await duel([other,uid],{mode:"rift"}))({side:-1,recoveries:3});
  const p=await read(uid),q=await read(other);
  assert.deepEqual(p.mastery,{dyson:3,rift:3,recovery:5});
  assert.deepEqual(q.mastery,{dyson:0,rift:0,recovery:0});
  assert.equal((await wallet(uid).collection("unlocks").get()).size,3);
  for (const x of catalog.mastery) {
    assert.equal(p.owned.filter(id=>id===x.id).length,1);
    assert.equal((await a.account(db,uid,{action:"equip",id:x.id})).equipped,x.id);
  }
  assert.equal((await a.account(db,other,{action:"read",mastery:{dyson:99}})).mastery.dyson,0);
});

integration("deferred opening survives more duels and duplicate acknowledgment never pays twice",async()=>{
  const [uid,other]=[id(),id()];
  for(let i=0;i<4;i++) await (await duel([uid,other]))();
  const p=await read(uid);
  assert.equal(p.pending.length,3); // 5 and 30 trophies, plus the third duel
  const c=p.pending.find(x=>x.id.endsWith("-1"));
  const slot=c.id.split("-")[0];
  const receipt=(await a.account(db,uid,{action:"read",slot})).last;
  assert.equal(receipt.capsules[1].id,c.id);
  const acknowledge={action:"opened",id:c.id,price:0,skin:"solmolt"};
  await a.account(db,other,acknowledge);
  assert.equal((await read(uid)).pending.length,3);
  await Promise.all([a.account(db,uid,acknowledge),a.account(db,uid,acknowledge)]);
  const q=await read(uid);
  assert.deepEqual(q.pending,p.pending.filter(x=>x.id!==c.id));
  assert.deepEqual(q.owned,p.owned);
  assert.equal(q.earned,p.earned);
  assert.deepEqual((await a.account(db,uid,{action:"read",slot})).last,receipt);
  await assert.rejects(a.account(db,uid,{action:"opened",id:"../other"}));
});

integration("legacy balances, Apple unlocks and earned road milestone survive migration",async()=>{
  const uid=id();
  const p=a.fresh();
  delete p.mastery;
  delete p.capsuleVersion;
  Object.assign(p,{trophies:52010,earned:454,paid:80,choices:3,boxes:37,
    reveal:{slot:id(),drops:[40]},owned:["road-20"]});
  await wallet(uid).create(p);
  const skin=db.collection("players").doc(uid).collection("skins").doc("turtle");
  await skin.set({owned:true,transactionId:"existing",acquisitionType:"apple_iap"});
  await Promise.all([read(uid),read(uid)]);
  const q=await read(uid);
  assert.deepEqual([q.trophies,q.trophyOverflow,q.earned,q.paid,q.choices,q.boxes],[50000,2010,454,80,3,37]);
  assert.deepEqual(q.owned.sort(),["road-20","road-25000","road-30000","road-35000",
    "road-40000","road-45000","road-50000","solmolt","turtle"]);
  assert.equal(q.pending.length,1);
  assert.equal(q.pending[0].shards,40);
  assert.equal((await skin.get()).get("transactionId"),"existing");
  assert.equal((await skin.get()).get("ascentOwned"),true);
  await a.account(db,uid,{action:"opened",id:q.pending[0].id});
  assert.equal((await read(uid)).pending.length,0);
});

integration("character purchases require exact Shard quotes and never consume a free choice",async()=>{
  const uid=id(),p=a.fresh();
  p.earned=85000; p.paid=50000; p.choices=10;
  await wallet(uid).create(p);
  for (const [id,price] of [["stripes",7500],["burponaut",15000],["flipshred",22500],["nova",1000],["ember",1000]]) {
    for (const stale of [0,price/2,price*2/3])
      await assert.rejects(a.account(db,uid,{action:"buy",id,price:stale,version:1}));
    await assert.rejects(a.account(db,uid,{action:"choose",id,price,version:1}));
    for (let i=0;i<2;i++) await a.account(db,uid,{action:"buy",id,price,version:1});
  }
  const snapshot=await a.account(db,uid,{action:"read"},true,true);
  assert.deepEqual(snapshot.offers,[500,2600,5300,25000].map(n=>"com.alvin.entropy.shards."+n));
  assert.deepEqual([snapshot.earned,snapshot.paid,snapshot.choices],[38000,50000,10]);
  assert.deepEqual(snapshot.owned,["stripes","burponaut","flipshred","nova","ember"]);
  assert.equal((await wallet(uid).collection("ledger").get()).size,5);
  const legacy=id();
  await wallet(legacy).create({...a.fresh(),owned:["stripes","burponaut","flipshred"]});
  assert.deepEqual((await read(legacy)).owned,["stripes","burponaut","flipshred"]);
});

integration("Nova and Ember charge 1,000 once for current and legacy quotes",async()=>{
  for(const skin of ["nova","ember"]) for(const price of [1000,15000]) {
    const uid=id(),ref=wallet(uid);
    const buy=quote=>a.account(db,uid,{action:"buy",id:skin,price:quote,version:1});
    await ref.create({...a.fresh(),earned:999});
    await assert.rejects(buy(price));
    await ref.update({earned:1000});
    for(const stale of [0,500,999,1001,10000,14999]) await assert.rejects(buy(stale));
    await Promise.all([buy(price),buy(1000)]);
    const q=await read(uid);
    assert.deepEqual([q.earned,q.paid,q.owned],[0,0,[skin]]);
    const receipts=await ref.collection("ledger").get();
    assert.equal(receipts.size,1);
    assert.equal(receipts.docs[0].get("earned"),-1000);
  }
});

test("historical Nova and Ember receipts still reconcile without changing prices",()=>{
  const audit=require("./ascent-audit.cjs");
  for(const skin of ["nova","ember"]) {
    const reconcile=cost=>audit({snapshot:{...a.fresh(),owned:[skin],paid:25000-cost},ledger:[
      {eventId:"apple-lot",version:1,paid:25000,time:1},
      {eventId:"item-"+skin,source:"buy",version:1,id:skin,earned:0,paid:-cost,time:2}
    ]});
    for(const price of [1000,10000,15000]) assert.equal(reconcile(price).balance,25000-price);
    assert.throws(()=>reconcile(999));
    assert.throws(()=>reconcile(15001));
  }
});

integration("early unlocks charge once and leave both milestone badges free",async()=>{
  const uid=id(),rival=id(),p=a.fresh();
  p.earned=24750;
  await wallet(uid).create(p);
  const skins=db.collection("players").doc(uid).collection("skins");
  const buy=(id,price)=>a.account(db,uid,{action:"buy",id,price,version:1});
  await assert.rejects(buy("sun_ducker",2500));
  await assert.rejects(buy("turtle",1499));
  for (const [id,amount] of [["turtle",2250],["solmolt",22500]]) {
    await Promise.all([buy(id,amount),buy(id,amount)]);
    assert.equal((await skins.doc(id).get()).get("ascentSource"),"shards");
  }
  assert.equal((await read(uid)).earned,0);
  assert.equal((await wallet(uid).collection("ledger").get()).size,2);
  for (const [id,at] of [["turtle",20000],["solmolt",50000]]) {
    await wallet(uid).update({trophies:at-1});
    await (await duel([uid,rival]))();
    const q=await read(uid);
    assert.equal(q.owned.filter(x=>x===id).length,1);
    assert.ok(q.owned.includes("road-"+at));
    assert.ok(!q.last.grants.includes(id));
    assert.equal((await skins.doc(id).get()).get("ascentSource"),"shards");
    assert.equal((await buy(id,at===20000?2250:22500)).earned,q.earned);
  }
});

integration("no debit after a free Road grant or restored Apple ownership",async()=>{
  const uid=id(),p=a.fresh();
  p.earned=25000;
  p.trophies=19999;
  await wallet(uid).create(p);
  await (await duel([uid,id()]))();
  const earned=(await read(uid)).earned;
  const skin=db.collection("players").doc(uid).collection("skins").doc("solmolt");
  await skin.create({owned:true,acquisitionType:"apple_iap",transactionId:"prior"});
  for(const [id,price] of [["turtle",2250],["solmolt",22500]]) {
    const q=await a.account(db,uid,{action:"buy",version:1,id,price});
    assert.equal(q.earned,earned);
    assert.ok(q.owned.includes(id));
  }
  assert.equal((await skin.get()).get("transactionId"),"prior");
});

integration("Shard prices, existing Apple inventory and automatic Road ownership",async()=>{
  const uid=id(), rival=id(), p=a.fresh();
  p.earned=20000;
  p.trophies=19999;
  await wallet(uid).create(p);
  const skins=db.collection("players").doc(uid).collection("skins");
  await skins.doc("stripes").create({owned:true,acquisitionType:"apple_iap"});
  const buy={action:"buy",version:1,id:"sun_ducker",price:7500};
  assert.ok((await read(uid)).owned.includes("stripes"));
  await assert.rejects(a.account(db,uid,{...buy,id:"solmolt",price:0}));
  await assert.rejects(a.account(db,uid,{...buy,id:"turtle",price:0}));
  await assert.rejects(a.account(db,uid,{...buy,id:"burponaut"}));
  await Promise.all([1,2].map(()=>a.account(db,uid,{...buy,id:"sun_ducker"})));
  const q=await read(uid);
  assert.equal(q.earned,12500);
  assert.equal((await skins.doc("sun_ducker").get()).get("ascentSource"),"shards");
  assert.ok(q.owned.includes("sun_ducker") && q.owned.includes("stripes"));
  await (await duel([uid,rival]))();
  assert.equal((await skins.doc("turtle").get()).get("ascentSource"),"road");
  await wallet(uid).update({trophies:49999});
  const final=await duel([uid,rival]);
  await Promise.all([final(),final()]);
  const r=await read(uid);
  assert.equal(r.trophies,50000);
  assert.equal(r.last.trophies,1);
  assert.equal((await skins.doc("solmolt").get()).get("ascentSource"),"road");
  assert.deepEqual(r.last.grants.filter(x=>x==="solmolt"),["solmolt"]);
});

test("choice credit never exceeds remaining designs and old balances are preserved",()=>{
  const p=a.fresh();
  p.owned=catalog.choices.slice(1).map(x=>x.id);
  for(let i=0;i<30;i++) a.draw(p,()=>12);
  assert.equal(p.choices,1);
  p.choices--;
  p.owned.push(catalog.choices[0].id);
  for(let i=0;i<10;i++) a.draw(p,()=>12);
  assert.equal(p.choices,0);
  p.choices=17;
  for(let i=0;i<10;i++) a.draw(p,()=>12);
  assert.equal(p.choices,17);
});

integration("concurrent intents keep all offers and only verified orders increase paid Shards",async()=>{
  const uid=id(),p=a.fresh();
  p.earned=102199;
  await wallet(uid).create(p);
  const productId="com.alvin.entropy.shards.500";
  const reserve=()=>a.account(db,uid,{action:"intent",id:productId},true,true);
  const requests=await Promise.all([reserve(),reserve()]);
  assert.ok(requests.every(x=>x.offers.length===4 && x.paid===0));
  const state=(await wallet(uid).get()).data();
  assert.equal(state.intents[500].count,2);
  await a.apple(db,uid,{productId,appAccountToken:p.token,quantity:1,type:"Consumable",
    bundleId:"com.alvin.entropy",environment:"Sandbox",purchaseDate:Date.now(),
    transactionId:String(Date.now())+"501"},"Sandbox");
  const q=await a.account(db,uid,{action:"read"},true,true);
  assert.equal(q.paid,500);
  assert.equal(q.offers.length,4);
  assert.equal((await wallet(uid).get()).get("intents.500.count"),1);
  const owner=id(), other=a.fresh();
  other.earned=catalog.shop.filter(x=>!x.name.endsWith(" skin")).reduce((sum,x)=>sum+x.amount,0)-1;
  await wallet(owner).create(other);
  const skins=db.collection("players").doc(owner).collection("skins");
  for (const x of catalog.skins.filter(x=>x.amount)) await skins.doc(x.id).create({owned:true});
  const ownerOffers=await a.account(db,owner,{action:"read"},true,true);
  assert.deepEqual(ownerOffers.offers,q.offers);
});

integration("current receipt can be opened despite a long pending queue, with no lost older rewards",async()=>{
  const uid=id(),p=a.fresh();
  const w=wallet(uid);
  p.trophies=990;
  await w.create(p);
  const ended=Date.UTC(2026,11,24,9);
  await w.collection("days").doc("2026-12-24").create({count:2});
  const batch=db.batch();
  for (let i=0;i<30;i++) {
    const key=id()+"-0";
    batch.create(w.collection("capsules").doc(key),{id:key,shards:10,tier:0,skin:"",ended:i+1});
  }
  await batch.commit();
  await (await duel([uid,id()],{},ended))();
  const view=await read(uid);
  assert.equal(view.pending.length,24);
  assert.equal(view.last.capsules.length,2);
  const [current,second]=view.last.capsules.map(c=>c.id);
  assert.ok(view.pending.some(x=>x.id===current));
  assert.ok(view.pending.some(x=>x.id===second));
  await a.account(db,uid,{action:"opened",id:current});
  assert.equal((await w.collection("capsules").get()).size,31);
  assert.ok((await read(uid)).pending.some(x=>x.id===second));
  await a.account(db,uid,{action:"opened",id:second});
  assert.equal((await w.collection("capsules").get()).size,30);
  assert.ok(!(await read(uid)).pending.some(x=>x.id===current));
});

integration("v23 provisioning verifies original skins by seat, keeps Ascent looks and excludes CPU credentials",async()=>{
  const routing=require("./coliseum-routing"),teams=require("./team-match");
  const players=[id(),id()];
  const inventory=uid=>db.collection("players").doc(uid).collection("skins");
  await inventory(players[0]).doc("stripes").create({owned:true,acquisitionType:"apple_iap"});
  await inventory(players[0]).doc("solmolt").create({owned:false});
  await inventory(players[0]).doc("bad|turtle").create({owned:true});
  await inventory(players[1]).doc("turtle").create({owned:true,ascentOwned:true});
  await inventory(players[1]).doc("solmolt").create({owned:true,ascentOwned:true});
  await wallet(players[0]).create({...a.fresh(),owned:["pose-1","road-100","emote-2","road-200"],equipped:"pose-1",trail:"road-100",emote:"emote-2",banner:"road-200"});
  await wallet(players[1]).create({...a.fresh(),equipped:"pose-3"});
  const other=[id(),id()];
  await wallet(other[0]).create({...a.fresh(),owned:["emote-2"],equipped:"emote-2"});
  await wallet(other[1]).create({...a.fresh(),owned:["epic-1"],equipped:"epic-1"});
  for (const [size,humans,scored] of [[2,2,true],[2,2,false],[4,2,false],[4,4,false]]) {
    const ref=teams.queue(db).collection("servers").doc();
    const members=[...players,...other].slice(0,humans);
    const seats=members.map(()=>randomBytes(24).toString("hex"));
    while(seats.length<size) seats.push("cpu");
    await ref.create({...teams.route,players:members,seats,match:ref.id,active:true,state:"reserved",
      deadline:Date.now()+60000,...(scored?{ascentKey:randomBytes(32).toString("hex")}:{})});
    await routing.provision(ref,async(path,options)=>{
      if (!options) return {status:"ready",fqdn:"127.0.0.1",
        ports:{gameport:{internal:7777,external:19870,protocol:"UDP"}}};
      const env=JSON.parse(options.body).environment_variables;
      const info=env.find(x=>x.key==="BOUNDARY_SKINS");
      assert.equal(info.is_hidden,true);
      const expected=["beard|stripes","beard|turtle|solmolt"];
      while(expected.length<size) expected.push("beard");
      assert.deepEqual(info.value.split(","),expected);
      const extra=env.find(x=>x.key==="ASCENT_LOADOUTS");
      assert.equal(extra.is_hidden,true);
      assert.deepEqual(extra.value.split(","),["pose-1|road-100|emote-2|road-200","",humans===4?"emote-2":"",""+(humans===4?"epic-1":"")].slice(0,size));
      const looks=env.find(x=>x.key==="ASCENT_LOOKS");
      assert.equal(looks.is_hidden,true);
      assert.equal(looks.value,size===2?"pose-1,":humans===4?"pose-1,,emote-2,epic-1":"pose-1,,,");
      for (const key of ["ASCENT_SLOT","ASCENT_KEY"])
        assert.equal(env.some(x=>x.key===key),scored);
      return {request_id:id()};
    },async()=>{},teams);
    await ref.update({active:false});
  }
});

test("only catalog-approved equipped looks can be sent to a match",()=>{
  for (const item of ["road-20","pose-1","mastery-1","epic-2","emote-3"])
    assert.equal(a.equippedLook({owned:[item],equipped:item}),item);
  for (const item of ["road-5","road-10","pose-1,emote-3","stripes","unknown"])
    assert.equal(a.equippedLook({owned:[item],equipped:item}),"");
  assert.equal(a.equippedLook({owned:[],equipped:"emote-1"}),"");
  assert.equal(a.equippedLook(undefined),"");
});

test("all 113 Road capsules respect their dot floor on every ticket and keep the Road budget",()=>{
  const nodes=catalog.road.filter(x=>x.capsule);
  const at=t=>nodes.find(x=>x.at===t);
  assert.equal(nodes.length,113);
  assert.equal(nodes.filter(x=>x.at<=15000).length,68);
  assert.equal(nodes.filter(x=>x.at<=1000).length,12);
  assert.ok(!catalog.road.some(x=>x.name==="Shards"));
  for(let i=1000;i<=15000;i+=250) assert.ok(at(i));
  for(let i=2000;i<=50000;i+=i<20000?1000:5000)
    assert.equal(at(i).name,"Sector "+i/1000+" badge");
  for(let i=5000;i<50000;i+=5000) assert.equal(at(i).dots,4);
  assert.equal(at(50000).dots,5);
  assert.deepEqual([...new Set(nodes.filter(x=>x.at>20000).map(x=>x.dots))],[2,3,4,5]);
  const late=nodes.filter(x=>x.at>20000);
  for(let i=2;i<late.length;i++)
    assert.ok(late[i].dots!==late[i-1].dots || late[i].dots!==late[i-2].dots);
  let total=0,minimum=0;
  for (const node of nodes) {
    const level=catalog.capsuleLevels[node.dots-1];
    const counts=[0,0,0,0,0];
    minimum+=level.shards;
    for(let ticket=0;ticket<100;ticket++) {
      const p={...a.fresh(),trophies:node.at-3};
      const result=a.award(p,false,12,()=>ticket);
      assert.equal(result.capsules.length,1);
      const drop=result.capsules[0];
      assert.ok(drop.tier>=node.dots-1 && drop.shards>=level.shards);
      assert.equal(drop.shards,[10,20,50,125,500][drop.tier]);
      counts[drop.tier]++;
      total+=drop.shards;
      if(node.name!=="Capsule") assert.ok(p.owned.includes(node.id));
      if(node.skin) assert.ok(p.owned.includes(node.skin));
      assert.equal(a.award(p,true,13).capsules.length,0);
    }
    assert.deepEqual(counts,level.odds);
  }
  assert.equal(minimum,4380);
  assert.equal(total,611670);
  const p={...a.fresh(),trophies:9990};
  assert.deepEqual(a.award(p,true,3,()=>1).drops,[10,125]);
});

integration("legacy selection becomes one slot and equipping or clearing another keeps it",async()=>{
  const uid=id(),owned=["road-100","road-150","road-200","trail-1","pose-2"];
  await wallet(uid).create({...a.fresh(),owned,equipped:"road-200"});
  assert.equal((await read(uid)).banner,"road-200");
  const equip=id=>a.account(db,uid,{action:"equip",id});
  for(const item of ["road-100","road-150","pose-2"]) await equip(item);
  await assert.rejects(equip("trail-4"));
  await assert.rejects(equip("road-100|trail-1"));
  const changed=await equip("trail-1");
  assert.deepEqual(a.loadout(changed),{feature:"pose-2",trail:"trail-1",emote:"road-150",banner:"road-200"});
  await a.account(db,uid,{action:"unequip",id:"road-100"});
  assert.equal((await read(uid)).trail,"trail-1");
  const cleared=await a.account(db,uid,{action:"unequip",id:"road-150"});
  assert.deepEqual(a.loadout(cleared),{feature:"pose-2",trail:"trail-1",emote:"",banner:"road-200"});
  assert.equal((await equip("")).trail,"");
});

integration("manual Road grants exactly one selected node, persists openings and respects ownership",async()=>{
  const uid=id(), ref=wallet(uid);
  const req=(action="read",key="")=>a.account(db,uid,{manualRoad:true,action,id:key});
  await req();
  await assert.rejects(req("collect","road-5"));
  await assert.rejects(req("collect","road-0"));
  const settle=await duel([uid,id()]);
  await settle();
  let p=await req();
  assert.equal(p.earned,29);
  assert.deepEqual(p.roadClaims,[]);
  await ref.update({trophies:50000});
  await Promise.all([req("collect","road-5"),req("collect","road-5")]);
  p=await read(uid);
  const starter=p.roadReveals[0];
  assert.equal(starter.id,"road-5");
  assert.ok(starter.shards>=50);
  assert.equal(p.earned,29+starter.shards);
  assert.deepEqual(p.roadClaims,["road-5"]);
  assert.ok(!p.owned.includes("road-5"));
  await assert.rejects(a.account(db,uid,{action:"buy",id:"turtle",version:1,price:2250}));
  p=await req("collect","road-20");
  assert.ok(p.owned.includes("road-20"));
  p=await req("collect","road-50000");
  assert(p.owned.includes("solmolt") && !p.owned.includes("turtle"));
  const first=p.roadReveals[1];
  assert(first.tier===4 && first.id==="road-50000");
  assert.deepEqual((await req("collect",first.id)).roadReveals,[starter,first]);
  for(const item of catalog.road) p=await req("collect",item.id);
  assert.equal(p.roadClaims.length,catalog.road.length);
  assert.equal(p.roadReveals.length,113);
  assert.equal(p.earned,29+p.roadReveals.reduce((s,c)=>s+c.shards,0));
  assert.equal(p.choices,11);
  assert.equal(p.boxes,113);
  for(const c of p.roadReveals) assert.ok(c.tier>=catalog.road.find(x=>x.id===c.id).dots-1);
  assert(p.owned.includes("turtle"));
  await req("opened",first.id);
  await req("opened",first.id);
  const again=await req("collect",first.id);
  assert.equal(again.roadReveals.length,112);
  assert.equal(again.earned,p.earned);
  assert.equal(again.trophies,50000);
});

integration("legacy migration cannot re-claim credited nodes and sandbox offers are private",async()=>{
  const uid=id(),ref=wallet(uid);
  await ref.set({...a.fresh(),trophies:30,earned:150,owned:["road-20"]});
  const request={action:"read",manualRoad:true};
  const readSandbox=()=>a.account(db,uid,request,true,true,true);
  const p=await readSandbox();
  assert.deepEqual(p.roadClaims,["road-5","road-20","road-30"]);
  assert.deepEqual(p.offers,[]);
  const intent={...request,action:"intent",id:"com.alvin.entropy.shards.500"};
  await assert.rejects(a.account(db,uid,intent,true,true,true));
  await ref.update({sandboxTester:true});
  assert.equal((await readSandbox()).offers.length,4);
  assert.equal((await a.account(db,uid,{action:"read"},true,true,true)).offers.length,0);
  await a.account(db,uid,intent,true,true,true);
  assert.equal((await a.account(db,uid,{...request,action:"collect",id:"road-5"})).earned,150);
});

integration("the phone Road grants every inserted capsule and keeps Sector 5 and 6 above their listed floors",async()=>{
  const uid=id(), ref=wallet(uid);
  await ref.create({...a.fresh(),trophies:6000,roadClaims:[]});
  const request=(action,id)=>a.account(db,uid,{manualRoad:true,version:1,action,id});
  let balance=0;
  for(const [at,dots] of [[175,1],[350,1],[900,2],[2500,2],[3500,2],[5000,4],[6000,3]]) {
    const key="road-"+at;
    const node=catalog.road.find(x=>x.id===key);
    assert.equal(node.dots,dots);
    const claim=await request("collect",key);
    assert.equal(claim.roadReveals.length,1);
    const [drop]=claim.roadReveals;
    assert.equal(drop.id,key);
    assert.ok(drop.tier>=dots-1);
    assert.equal(drop.shards,catalog.capsuleLevels[drop.tier].shards);
    if(at===5000 || at===6000) assert.ok(claim.owned.includes(key));
    balance+=drop.shards;
    const repeated=await request("collect",key);
    assert.equal(repeated.earned,balance);
    assert.deepEqual(repeated.roadReveals,[drop]);
    assert.deepEqual((await request("opened",key)).roadReveals,[]);
  }
});

integration("old paid nodes and pending low rolls remain settled while inserted nodes unlock",async()=>{
  const uid=id(), ref=wallet(uid), audit=require("./ascent-audit.cjs");
  const roll={id:"road-1000",tier:0,shards:10,skin:""};
  const p={...a.fresh(),trophies:1000,earned:60,boxes:1,roadClaims:["road-5","road-1000"],roadReveals:[roll]};
  await ref.set(p);
  const claim=key=>a.account(db,uid,{manualRoad:true,version:1,action:"collect",id:key,dots:5,shards:500});
  assert.equal((await claim("road-5")).earned,60);
  assert.deepEqual((await claim("road-1000")).roadReveals,[roll]);
  const now=await claim("road-75");
  assert.equal(now.roadReveals.length,2);
  assert.equal(now.earned,60+now.roadReveals[1].shards);
  assert.equal((await claim("road-75")).earned,now.earned);
  await assert.rejects(claim("road-1500"));
  const prior={eventId:"road-5",id:"road-5",version:1,time:2,source:"road",earned:50,choiceCredits:0,drop:null};
  const ledger=Array.from({length:100},(_,i)=>({eventId:"m"+i,slot:"m"+i,version:1,ended:1,
    source:"duel",trophies:10,match:0,daily:0,milestones:0,drops:[],shards:0}));
  ledger.push(prior,{...prior,eventId:roll.id,id:roll.id,earned:10,drop:roll});
  audit({snapshot:p,ledger});
  prior.eventId="pre-reset-road-5";
  assert.throws(()=>audit({snapshot:p,ledger}),"Regular accounts cannot have owner reset receipts");
  prior.eventId=prior.id;
  prior.earned=51;
  assert.throws(()=>audit({snapshot:{...p,earned:61},ledger}));
});

test("QA Shards reconcile only once without purchase or progress credits",()=>{
  const audit=require("./ascent-audit.cjs");
  const initial={eventId:"owner-road-v1",version:1,source:"ownerGrant",time:1,paid:0,trophies:50000,
    drops:Array(353).fill(10),milestones:3850,earned:20000,topUp:12620,choiceCredits:12};
  const grant={eventId:"owner-shards-20261229",version:1,source:"ownerGrant",time:2,
    paid:0,trophies:0,drops:[],grants:[],milestones:0,earned:50000,topUp:50000,choiceCredits:0};
  const snapshot={...a.fresh(),trophies:50000,earned:70000,boxes:353,choices:12};
  assert.equal(audit({snapshot,ledger:[initial,grant]}).balance,70000);
  assert.throws(()=>audit({snapshot,ledger:[initial,grant,grant]}),/duplicate/);
  assert.throws(()=>audit({snapshot,ledger:[grant]}));
  for(const change of [{earned:50001},{paid:1},{trophies:1},{grants:["turtle"]}])
    assert.throws(()=>audit({snapshot,ledger:[initial,{...grant,...change}]}));
});

integration("QA reset preserves previous purchases, full trophies and wallet accounting through all 122 claims",async()=>{
  const uid=id(), ref=wallet(uid), audit=require("./ascent-audit.cjs");
  const now=Date.now()-10000;
  const past=[
    {eventId:"owner-road-v1",version:1,source:"ownerGrant",time:now,paid:0,trophies:50000,
      drops:Array(353).fill(10),milestones:3850,earned:20000,topUp:12620,choiceCredits:12},
    {eventId:"item-stripes",version:1,source:"buy",time:now+1,id:"stripes",paid:0,earned:-5000},
    {eventId:"owner-road-reset-v2",version:1,source:"ownerRoadReset",time:now+2,boxes:-353,choiceCredits:-12}
  ];
  await ref.set({...a.fresh(),trophies:50000,earned:15000,owned:["stripes"],roadClaims:[],roadReveals:[]});
  const inventory=db.collection("players").doc(uid).collection("skins");
  for(const id of ["turtle","sun_ducker"])
    await inventory.doc(id).set({transactionId:"existing-"+id,owned:true,acquisitionType:"apple_iap"});
  const read=()=>a.account(db,uid,{action:"read",manualRoad:true});
  const p=await read();
  assert.equal(p.roadClaims.length,0);
  assert.equal(p.earned,15000);
  audit({snapshot:p,ledger:past});
  for(const node of [...catalog.road].reverse())
    await a.account(db,uid,{action:"collect",id:node.id,manualRoad:true});
  const after=await read();
  const receipts=await ref.collection("ledger").get();
  assert.equal(receipts.size,122);
  assert.equal(after.trophies,50000);
  assert.equal(after.roadReveals.length,113);
  assert.equal(after.choices,11);
  assert(after.owned.includes("stripes") && after.owned.includes("solmolt"));
  assert.equal((await inventory.doc("turtle").get()).get("transactionId"),"existing-turtle");
  assert(after.roadReveals.every(x=>!x.skin));
  audit({snapshot:after,ledger:past.concat(receipts.docs.map(x=>({eventId:x.id,...x.data()})))});
  const archived={eventId:"pre-reset-road-5",id:"road-5",version:1,time:now+3,
    source:"road",earned:50,choiceCredits:0,drop:null};
  const combined=[...past,archived,...receipts.docs.map(x=>({eventId:x.id,...x.data()}))];
  const withCredit={...after,earned:after.earned+50};
  audit({snapshot:withCredit,ledger:combined});
  assert.throws(()=>audit({snapshot:after,ledger:combined}));
  archived.eventId="pre-reset-road-30";
  assert.throws(()=>audit({snapshot:withCredit,ledger:combined}));
});

test("two Road crests and a duplicate-protected 10% bonus pool independent of Shards",()=>{
  assert.deepEqual(catalog.road.filter(x=>x.crest).map(x=>x.crest),["mastery-1","mastery-2"]);
  const p={...a.fresh(),roadClaims:[]};
  assert.equal(a.draw(p,()=>10).crest,undefined);
  for (const crest of catalog.mastery) {
    const seq=[10,50,9,0];
    const drop=a.draw(p,()=>seq.shift());
    assert.equal(drop.crest,crest.id);
    assert.equal(drop.shards,10);
  }
  assert.equal(a.draw(p,()=>5).crest,undefined);
  assert.equal(p.owned.length,3);
});

integration("goals track independently from crest ownership and award one recoverable capsule each",async()=>{
  const uid=id(),ref=wallet(uid);
  const req=(action="read",id="")=>a.account(db,uid,{manualRoad:true,action,id});
  await ref.set({...a.fresh(),trophies:1000,roadClaims:[]});
  const initial=await req("collect","road-250");
  assert(initial.owned.includes("mastery-1"));
  await assert.rejects(req("collect","mastery-1"));
  const p={...a.fresh(),roadClaims:[]};
  for(let i=0;i<8;i++) a.award(p,true,i+1,()=>50,{mode:i<5?"dyson":"rift",recovery:true});
  assert.deepEqual(p.mastery,{dyson:3,rift:3,recovery:5});
  assert(!p.owned.some(x=>x.startsWith("mastery-")));
  await ref.update({mastery:p.mastery});
  for(const goal of catalog.mastery) {
    await Promise.all([req("collect",goal.id),req("collect",goal.id)]);
    const v=await req();
    assert.deepEqual(v.roadReveals.map(d=>d.id),[goal.id]);
    await req("opened",goal.id);
    assert.deepEqual((await req("collect",goal.id)).roadReveals,[]);
  }
  const end=await req();
  assert.equal(end.boxes,3);
  assert.deepEqual(end.roadClaims,["road-250"]);
  assert.deepEqual(end.goalClaims,catalog.mastery.map(x=>x.id));
});

integration("sets reprice against Apple rights, preserve lots and commit once on concurrent taps",async()=>{
  const uid=id(),ref=wallet(uid),set=catalog.bundles.find(x=>x.id==="solar");
  const buy=price=>a.account(db,uid,{action:"bundle",version:1,id:set.id,price});
  await ref.set({...a.fresh(),earned:1800,paid:1100,lots:[{id:"a",left:800},{id:"b",left:300}]});
  await db.collection("players").doc(uid).collection("skins").doc("sun_ducker").set({owned:true});
  await assert.rejects(buy(12000));
  await assert.rejects(buy(4500));
  await assert.rejects(buy(3000));
  await assert.rejects(a.account(db,uid,{action:"bundle",version:1,id:"made-up",price:0}));
  assert.equal((await ref.collection("ledger").get()).size,0);
  await ref.update({earned:3500});
  await assert.rejects(buy(3000));
  await Promise.all([buy(4500),buy(4500)]);
  const state=(await ref.get()).data();
  assert.deepEqual([state.earned,state.paid,state.lots],[0,100,[{id:"b",left:100}]]);
  assert.deepEqual(state.recent,set.items.slice(1));
  assert.deepEqual(state.owned,state.recent);
  const receipts=await ref.collection("ledger").get();
  assert.equal(receipts.size,4);
  assert.equal(receipts.docs.reduce((n,d)=>n-d.get("paid")-d.get("earned"),0),4500);
  assert.equal((await read(id())).recent,undefined);
  assert.equal((await read(uid)).bundleVersion,1);
});

integration("all collections cost exactly their missing items, bounded history, no free rewards sold",async()=>{
  const uid=id(),ref=wallet(uid),items=new Set();
  let balance=90000;
  await ref.set({...a.fresh(),earned:balance});
  for(const b of catalog.bundles){
    assert.equal(new Set(b.items).size,b.items.length);
    const price=b.items.filter(x=>!items.has(x)).reduce((sum,k)=>{
      const item=[...catalog.shop,...catalog.skins].find(x=>x.id===k);
      assert(item && item.amount>0 && !item.at);
      items.add(k);
      return sum+item.amount;
    },0);
    const result=await a.account(db,uid,{action:"bundle",id:b.id,version:1,price});
    balance-=price;
    assert.equal(result.earned,balance);
    assert.equal(result.choices,0);
    assert.equal(result.boxes,0);
    assert.equal(result.recent.length,Math.min(items.size,18));
    assert.equal(new Set(result.recent).size,result.recent.length);
  }
});

integration("daily shop capsule credits earned Shards once and resumes without affecting picks or paid lots",async()=>{
  const uid=id(),ref=wallet(uid);
  const req=(action="read",key="",params={})=>a.account(db,uid,{action,version:1,manualRoad:true,id:key,...params});
  const state=await req();
  const key=state.dailyGift.id;
  assert.match(key,/^DailyCapsule[0-9]{8}-0$/);
  assert.equal(state.dailyGift.amount,0);
  assert.ok(state.dailyGift.secondsLeft>0 && state.dailyGift.secondsLeft<=86400);
  await assert.rejects(req("collect",key,{manualRoad:false}));
  await assert.rejects(req("collect",key,{version:0}));
  await assert.rejects(req("collect","DailyCapsule20990419-0"));
  const [one,two]=await Promise.all([req("collect",key,{amount:10000,tier:4,shards:9999}),req("collect",key)]);
  const n=one.dailyGift.amount;
  assert.ok(Number.isInteger(n) && n>=10 && n<=40);
  for(const p of [one,two,await req()]){
    assert.equal(p.pending.length,1);
    assert.deepEqual([p.pending[0].id,p.pending[0].shards,p.pending[0].tier],[key,n,0]);
    assert.deepEqual([p.earned,p.paid,p.trophies,p.choices,p.boxes,p.daily,p.owned.length],[n,0,0,0,0,0,0]);
  }
  const other=await a.account(db,id(),{action:"read",manualRoad:true});
  assert.equal(other.dailyGift.amount,0);
  assert.deepEqual(other.pending,[]);
  const done=await req("opened",key);
  assert.equal(done.dailyGift.amount,n);
  assert.equal(done.pending.length,0);
  await req("opened",key);
  const duplicate=await req("collect",key);
  assert.equal(duplicate.earned,n);
  assert.equal(duplicate.pending.length,0);
  const ledger=(await ref.collection("ledger").get()).docs.map(d=>({...d.data(),eventId:d.id}));
  assert.equal(ledger.length,1);
  const audit=require("./ascent-audit.cjs");
  assert.equal(audit({snapshot:duplicate,ledger}).balance,n);
  assert.throws(()=>audit({snapshot:duplicate,ledger:[{...ledger[0],earned:41}]}));
  assert.equal((await read(uid)).dailyGift,undefined);
});

integration("daily shop rollover is server timed, preserves prior receipts and works with a full inbox",async()=>{
  const uid=id(),ref=wallet(uid);
  await ref.set({...a.fresh(),earned:300,paid:500,lots:[{id:"paid",left:500}],boxes:9});
  const batch=db.batch();
  for(let i=0;i<26;i++){
    const key=id()+"-0";
    batch.create(ref.collection("capsules").doc(key),{id:key,tier:0,shards:10,ended:i});
  }
  await batch.commit();
  // The request pins its server timestamp before starting the asynchronous transaction.
  function at(utc,action,key) {
    const original=Date.now;
    Date.now=()=>Date.parse(utc);
    try { return a.account(db,uid,{action,id:key,version:1,manualRoad:true}); }
    finally { Date.now=original; }
  }
  const first="2026-12-31T23:59:59.000Z",second="2027-01-01T00:00:00.000Z";
  const yesterday="DailyCapsule20261231-0",today="DailyCapsule20270101-0";
  const p=await at(first,"collect",yesterday);
  assert.equal(p.dailyGift.secondsLeft,1);
  assert.equal(p.pending.length,24);
  assert.ok(p.pending.some(c=>c.id===yesterday));
  assert.ok((await at(first,"read")).pending.some(c=>c.id===yesterday));
  await assert.rejects(at(second,"collect",yesterday));
  const next=await at(second,"read");
  assert.deepEqual(next.dailyGift,{id:today,amount:0,secondsLeft:86400});
  const q=await at(second,"collect",today);
  assert.ok(q.pending.some(c=>c.id===today));
  assert.equal(q.earned,300+p.dailyGift.amount+q.dailyGift.amount);
  assert.deepEqual([q.paid,q.boxes,q.choices,q.daily],[500,9,0,0]);
  assert.deepEqual((await ref.get()).data().lots,[{id:"paid",left:500}]);
  assert.equal((await ref.collection("capsules").get()).size,28);
  assert.equal((await ref.collection("ledger").get()).size,2);
  assert.ok(!(await at(second,"opened",today)).pending.some(c=>c.id===today));
  assert.ok((await ref.collection("capsules").doc(yesterday).get()).exists);
});

integration("production pack receipts, isolated review purchases, retries and refunds",async()=>{
  for (const [key,amount] of [[500,500],[2600,2800],[5300,6000],[25000,32000]]) {
    const uid=id(), ref=wallet(uid), productId="com.alvin.entropy.shards."+key;
    const request={action:"intent",id:productId,manualRoad:true,version:1};
    await assert.rejects(a.account(db,uid,request,false,true,false));
    const view=await a.account(db,uid,request,true,true,false);
    const t={productId,appAccountToken:view.token,quantity:1,type:"Consumable",bundleId:"com.alvin.entropy",
      environment:"Production",purchaseDate:Date.now(),transactionId:String(Date.now())+amount};
    const deliver=transaction=>a.apple(db,uid,transaction,"Production",true);
    await assert.rejects(deliver({...t,environment:"Sandbox"}));
    await assert.rejects(deliver({...t,environment:"Xcode"}));
    await Promise.all([deliver(t),deliver(t)]);
    assert.equal((await ref.get()).get("paid"),amount);
    await deliver({...t,revocationDate:Date.now()});
    await deliver({...t,revocationDate:Date.now()});
    assert.equal((await ref.get()).get("paid"),0);
    await ref.update({sandboxTester:true});
    await assert.rejects(deliver({...t,environment:"Sandbox"}));
    await a.account(db,uid,request,true,true,false);
    const review={...t,environment:"Sandbox",transactionId:t.transactionId+"1",purchaseDate:Date.now()};
    await deliver(review);
    assert.equal((await ref.get()).get("paid"),amount);
    await deliver({...review,revocationDate:Date.now()});
    assert.equal((await ref.get()).get("paid"),0);
  }
});
