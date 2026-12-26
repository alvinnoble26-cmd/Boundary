"use strict";
const {test} = require("node:test");
const assert = require("node:assert/strict");
const {allowed, claim, players, erase, account} = require("./player-accounts");
const {initializeApp} = require("firebase-admin/app");
const {getFirestore} = require("firebase-admin/firestore");

test("names exclude impersonation, rich text, contact details and invalid lengths", () => {
  for (const name of ["a","0name","A".repeat(17),"a@b.com","<b>abc","Ad_m1n","sUpPoRt","bad\n","CPU",null])
    assert.equal(allowed(name), false);
  assert.equal(allowed("Lunar_Fox7"),true);
});
test("anonymous and unverified users cannot reserve names",async()=>{
  for (const provider of ["anonymous","password"]) {
    const res = {set(){},status(code){this.code=code;return this;},json(body){this.body=body;}};
    await account({}, {verifyIdToken:async()=>({firebase:{sign_in_provider:provider}})},
        {method:"POST",get:()=>"Bearer test",body:{action:"claim",name:"Nova",terms:"accounts-v1"}}, res);
    assert.equal(res.code,403);
  }
});
test("concurrent claims, block/report isolation, deletion and reuse", {
  skip:!["127.0.0.1:8276","127.0.0.1:18080"].includes(process.env.FIRESTORE_EMULATOR_HOST)
},async()=>{
  const db = getFirestore(initializeApp({projectId:"demo-entropy-"+Date.now()},"names"));
  try {
    const race = await Promise.all([claim(db,"a","Lunar"),claim(db,"b","LUNAR")]);
    assert.equal(race.filter(x=>x.error==="taken").length,1);
    const win = race[0].name ? "a":"b", name = race.find(r=>r.name).name;
    assert.deepEqual(await claim(db,win,"Another"),{name});
    const seat = "b".repeat(48);
    await db.doc("coliseumQueues/coliseum-teams-1/servers/slot").set({
      active:true,state:"ready",deadline:Date.now()+60000,players:["viewer",win],seats:[seat,"a".repeat(48)]});
    assert.deepEqual(await players(db,"outsider",{seat}),{names:[]});
    assert.deepEqual(await players(db,"viewer",{seat}),{names:[{index:1,name}]});
    assert.deepEqual(await players(db,"viewer",{seat,action:"report",index:1,name}),{reported:true});
    assert.deepEqual(await players(db,"viewer",{seat}),{names:[]});
    await db.doc("matchStatEvents/old").set({uid:win});
    await erase(db,win);
    await erase(db,win);
    assert.equal((await db.doc("gameAccounts/viewer/blocked/"+win).get()).exists,false);
    assert.deepEqual((await db.doc("coliseumQueues/coliseum-teams-1/servers/slot").get()).get("players"),["viewer",null]);
    assert.equal((await db.doc("matchStatEvents/old").get()).exists,false);
    assert.equal((await claim(db,win,"Shadow")).error,"deleting");
    assert.deepEqual(await claim(db,"new","lunar"),{name:"lunar"});
  } finally { await db.terminate(); }
});

test("guest upgrade keeps UID, verified login restores name, deletion revokes access", {
  skip:process.env.GCLOUD_PROJECT !== "demo-boundary-dyson" ||
    process.env.FIREBASE_AUTH_EMULATOR_HOST !== "127.0.0.1:19099" ||
    process.env.FIRESTORE_EMULATOR_HOST !== "127.0.0.1:18080"
}, async () => {
  const api = require("./index");
  const db = getFirestore();
  const id = Date.now().toString(36);
  const credentials = {email:id+"@example.test",password:"Test-"+id+"-only"};
  const call = async (action, body, expected = 200) => {
    const r = await fetch("http://127.0.0.1:19099/identitytoolkit.googleapis.com/v1/accounts:"+action+"?key=demo",
        {method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify({...body,returnSecureToken:true})});
    assert.equal(r.status,expected);
    return r.json();
  };
  const send = async (endpoint, token, action) => {
    const res = {code:200,on(){},set(){return this;},status(n){this.code=n;return this;},
      send(value){this.body=JSON.parse(value);},json(value){this.body=value;}};
    await api[endpoint]({method:"POST",headers:{},get:()=>"Bearer "+token,body:{action,name:"Fox"+id,terms:"accounts-v1"}},res);
    return res;
  };
  try {
    const guest = await call("signUp",{});
    const profile = db.doc("players/"+guest.localId);
    await profile.set({wins:7});
    const linked = await call("update",{idToken:guest.idToken,...credentials});
    assert.equal(linked.localId,guest.localId);
    const unverified = await call("signInWithPassword",credentials);
    assert.equal((await send("playerAccount",unverified.idToken,"claim")).code,403);
    const emailCode = async (requestType, body) => {
      await call("sendOobCode",{requestType,...body});
      const inbox = await fetch("http://127.0.0.1:19099/emulator/v1/projects/demo-boundary-dyson/oobCodes");
      const mail = (await inbox.json()).oobCodes.find(m=>m.email===credentials.email && m.requestType===requestType);
      assert.ok(mail?.oobCode);
      return mail.oobCode;
    };
    await call("update",{oobCode:await emailCode("VERIFY_EMAIL",{idToken:unverified.idToken})});
    const login = await call("signInWithPassword",credentials);
    assert.equal(login.localId,guest.localId);
    assert.equal((await profile.get()).get("wins"),7);
    const name = "Fox"+id;
    assert.equal((await send("playerAccount",login.idToken,"claim")).body.name,name);
    const newPassword = credentials.password+"-changed";
    await call("resetPassword",{oobCode:await emailCode("PASSWORD_RESET",{email:credentials.email}),newPassword});
    await call("signInWithPassword",credentials,400);
    const returning = await call("signInWithPassword",{email:credentials.email,password:newPassword});
    assert.equal(returning.localId,guest.localId);
    assert.equal((await send("playerAccount",returning.idToken,"status")).body.name,name);
    const forbidden = await fetch("http://127.0.0.1:18080/v1/projects/demo-boundary-dyson/databases/(default)/documents/gameNames/"+name.toLowerCase(),
        {headers:{authorization:"Bearer "+returning.idToken}});
    assert.equal(forbidden.status,403);
    const legacy = db.doc("purchaseEntitlements/legacy"+id);
    const shared = db.doc("purchaseEntitlements/shared"+id);
    await legacy.set({uid:guest.localId,productId:"legacy"});
    await shared.set({uid:"other",uids:["other",guest.localId]});
    assert.equal((await send("deletePlayerAccount",returning.idToken,"delete")).body.deleted,true);
    assert.deepEqual((await legacy.get()).data(),{productId:"legacy"});
    assert.deepEqual((await shared.get()).data(),{uid:"other",uids:["other"]});
    assert.equal((await profile.get()).exists,false);
    assert.equal((await send("playerAccount",returning.idToken,"status")).code,401);
  } finally { await db.terminate(); }
});
