"use strict";
// Generate a disposable client transcript using real Firestore transactions.
// Redirect stdout to a temporary file and set ASCENT_UNITY_TRACE for PlayMode.
const assert = require("node:assert/strict");
const {randomBytes} = require("node:crypto");
const {initializeApp} = require("firebase-admin/app");
const {getFirestore} = require("firebase-admin/firestore");
const {account,settle,fresh} = require("./ascent");
const {road,shop,choices,mastery,skins} = require("./ascent.json");
const teams = require("./team-match");
const audit = require("./ascent-audit.cjs");
assert.equal(process.env.FIRESTORE_EMULATOR_HOST,"127.0.0.1:18183");
const db = getFirestore(initializeApp({projectId:"demo-ascent-unity-"+process.pid}));
const uid="local-winner", rival="local-rival";
const servers=teams.queue(db).collection("servers");
const trace=[];
async function record(action="read",item={id:"",amount:0},who=uid) {
  const request={action,id:item.id,price:item.amount,version:1};
  const result=await account(db,who,request);
  const {token,...response}=result;
  trace.push({action,id:item.id,price:item.amount,response:JSON.stringify({...response,token:"fixture"})});
  return result;
}

async function main() {
  await record();
  const today=Date.now();
  // Ten wins per day over 500 days funds the entire launch shop without IAP.
  const grants=[];
  for(let i=0;i<5000;i++) {
    const ended=today-(499-Math.floor(i/10))*86400000-(9-i%10)*10000;
    const ref=servers.doc();
    const key=randomBytes(32).toString("hex");
    await ref.create({...teams.route,active:true,state:"ready",created:ended-5000,deadline:ended+5000,
      requestId:"fixture-"+i,players:[uid,rival],seats:[uid,rival].map(()=>randomBytes(24).toString("hex")),
      match:ref.id,mode:i%2?"rift":"dyson",ascentKey:key,ascentFindMatch:true});
    const body={slot:ref.id,side:1,inputs:3,recoveries:i%2?0:1,interrupted:false,ended};
    await settle(db,body,key,ended+100);
    if(i%100===0) await settle(db,body,key,ended+200);
    if(i<10 || i===2000 || i===4999 || road.some(x=>x.at>i*10 && x.at<=i*10+10)) {
      const p=await record();
      grants.push(...p.last.grants.filter(id=>id.startsWith("road-")));
    }
    if(i===2) {
      const loser=await record("read",undefined,rival);
      assert.equal(loser.trophies,9);
      assert.ok(loser.earned>=105);
      trace[trace.length-1].action="losses";
    }
  }
  assert.deepEqual(grants,road.map(x=>x.id));
  const visible = shop.filter(x=>!x.name.endsWith(" skin"));
  for(const item of visible) await record("buy",item);
  for(const item of choices) await record("choose",item);
  for(const item of [...road.filter(x=>!["Shards","Capsule"].includes(x.name)),...visible,...choices,...mastery])
    await record("equip",item);
  await record("unequip",{id:mastery.at(-1).id,amount:0});
  const snapshot=await record();
  const receipts=await db.collection("ascentPlayers").doc(uid).collection("ledger").get();
  const ledger=receipts.docs.map(row=>({...row.data(),eventId:row.id}));
  const summary=audit({snapshot,ledger});
  assert.equal(summary.rounds,5000);
  assert.equal(snapshot.trophies,50000);
  assert.equal(snapshot.boxes,613);
  assert.equal(snapshot.choices,0);
  assert.ok(snapshot.owned.includes("solmolt") && snapshot.owned.includes("turtle"));
  assert.equal(snapshot.owned.filter(id=>!skins.some(x=>x.id===id)).length,83);
  console.error(summary);
  // Manual clients must animate every capsule, even when older reveals are still saved.
  const manual=[], tester="manual-road";
  await db.collection("ascentPlayers").doc(tester).create({...fresh(),trophies:50000,roadClaims:[]});
  for(const id of ["",...road.filter(node=>node.capsule).map(node=>node.id)]) {
    const action=id?"collect":"read";
    const result=await account(db,tester,{action,id,manualRoad:true,version:1});
    if(id) assert.equal(result.roadReveals.at(-1).id,id);
    manual.push({action,id,response:JSON.stringify({...result,token:"fixture"})});
  }
  console.log(JSON.stringify({trace,manual}));
}
main().finally(()=>db.terminate());
