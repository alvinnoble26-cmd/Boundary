"use strict";

const {test} = require("node:test");
const assert = require("node:assert/strict");
const {randomBytes} = require("node:crypto");
const {setTimeout: wait} = require("node:timers/promises");
const {initializeApp} = require("firebase-admin/app");
const {getFirestore} = require("firebase-admin/firestore");
const {protocol, updateTicket, timeoutMs} = require("./dyson-queue");

const {route, privateServer, provision, cleanup} = require("./coliseum-routing");
const enabled = process.env.GCLOUD_PROJECT === "demo-boundary-dyson" &&
  process.env.FIRESTORE_EMULATOR_HOST === "127.0.0.1:18080" &&
  process.env.FIREBASE_AUTH_EMULATOR_HOST === "127.0.0.1:19099";
const db = enabled ? getFirestore(initializeApp({projectId: "demo-boundary-dyson"})) : null;
const key = () => randomBytes(16).toString("hex");

async function signIn() {
  const response = await fetch("http://127.0.0.1:19099/identitytoolkit.googleapis.com/v1/accounts:signUp?key=demo",
    {method: "POST", headers: {"Content-Type": "application/json"}, body: '{"returnSecureToken":true}'});
  assert.equal(response.status, 200);
  return (await response.json()).idToken;
}
async function send(token, attempt, action) {
  const result = await fetch("http://127.0.0.1:15001", {method: "POST", headers: {"Content-Type": "application/json",
    Authorization: "Bearer " + token}, body: JSON.stringify({...route, attempt, action})});
  assert.equal(result.status, 200);
  return result.json();
}

test("authenticated pairing, retries, cancels and atomic endpoint allocation", {skip: !enabled}, async () => {
  const queue = db.collection("coliseumQueues").doc(protocol);
  const server = queue.collection("servers").doc(key());
  await server.set({...route, deadline: Date.now()+600000, idleUntil: Date.now()+120000, ready: true, host: "127.0.0.1", port: 23191});
  const [one,two] = await Promise.all([signIn(),signIn()]);
  const a=key(), b=key();
  for (let i=0;i<4;i++) {
    const attempt=key();
    assert.equal((await send(one,attempt,"join")).status,"waiting");
    assert.equal((await send(one,attempt,"cancel")).status,"cancelled");
    assert.equal((await send(one,attempt,"join")).status,"cancelled");
  }
  await Promise.all([send(one,a,"join"),send(two,b,"join")]);
  let first=await send(one,a,"poll"), second=await send(two,b,"poll");
  if (first.status==="waiting") first=await send(one,a,"poll");
  assert.deepEqual(first,second);
  assert.equal(first.status,"paired");
  assert.deepEqual(await send(one,a,"timeout"),first);
  assert.equal((await server.get()).get("ready"),false);
  const denied=await fetch("http://127.0.0.1:15001",{method:"POST",headers:{"Content-Type":"application/json"},
    body:JSON.stringify({...route,attempt:key(),action:"join"})});
  assert.equal(denied.status,401);
});

test("exact deadline with simulated clock", {skip: !enabled}, async () => {
  const uid=key(), attempt=key(), start=Date.now();
  assert.equal((await updateTicket(db,uid,attempt,"join",()=>start)).status,"waiting");
  assert.equal((await updateTicket(db,uid,attempt,"poll",()=>start+timeoutMs-1)).status,"waiting");
  assert.equal((await updateTicket(db,uid,attempt,"poll",()=>start+timeoutMs)).status,"timeout");
  assert.equal((await db.collection("coliseumQueues").doc(protocol).collection("players").doc(uid).get()).exists,false);
});

test("120 seconds of real elapsed searching ends the lease", {skip: !enabled || !process.env.BOUNDARY_REAL_TIMEOUT}, async () => {
  const token=await signIn(), attempt=key();
  const start=Date.now();
  assert.equal((await send(token,attempt,"join")).status,"waiting");
  while (Date.now()-start < timeoutMs) {
    await wait(Math.min(5000,timeoutMs-(Date.now()-start)));
    if (Date.now()-start < timeoutMs-100) assert.equal((await send(token,attempt,"poll")).status,"waiting");
  }
  assert.equal((await send(token,attempt,"timeout")).status,"timeout");
});

test("1.16 and 1.17 room rules, authentication, allocation and cleanup", {skip: !enabled}, async () => {
  const host = await signIn(), guest = await signIn();
  const uid = token => JSON.parse(Buffer.from(token.split(".")[1], "base64url")).sub;
  const code = String(Math.floor(1000 + Math.random() * 9000));
  const raw = {code, hostUid: uid(host), joinerUid: "", players: 1, status: "waiting",
    serverStatus: "deploying", serverHost: "", serverPort: 0, deploymentRequestId: "",
    deploymentClaimed: false, matchEnded: false, loserRole: "", hostRematchReady: false,
    joinerRematchReady: false, rematchRound: 0, expiresAt: new Date(Date.now()+600000)};
  const legacyJoin = {joinerUid: uid(guest), players: 2, status: "full"};
  const join = {...legacyJoin, joinVersion: route.clientVersion, joinProtocol: protocol};
  async function patch(collection, token, data, update = false) {
    const fields = Object.fromEntries(Object.entries(data).map(([k,v]) => [k,
      v instanceof Date ? {timestampValue: v.toISOString()} :
        {[{string:"stringValue",number:"integerValue",boolean:"booleanValue"}[typeof v]]: v}]));
    const mask = update ? "?" + Object.keys(data).map(k=>"updateMask.fieldPaths="+k).join("&") : "";
    const response = await fetch("http://127.0.0.1:18080/v1/projects/demo-boundary-dyson/databases/(default)/documents/" +
      collection+"/"+code+mask, {method:"PATCH",headers:{"Content-Type":"application/json",
        Authorization:"Bearer "+token},body:JSON.stringify({fields})});
    return response.status;
  }
  const rooms = "coliseumLobbies117";
  assert.equal(await patch("lobbies",host,raw),200);
  assert.equal(await patch("lobbies",guest,join,true),403);
  assert.equal(await patch("lobbies",guest,legacyJoin,true),200);
  assert.equal(await patch(rooms,host,{...raw,...route,clientVersion:"1.16"}),403);
  assert.equal(await patch(rooms,host,{...raw,...route}),200);
  assert.equal(await patch(rooms,guest,legacyJoin,true),403);
  assert.equal(await patch(rooms,guest,{...join,joinVersion:"1.16"},true),403);
  assert.equal(await patch(rooms,guest,{...join,serverHost:"spoof"},true),403);
  assert.equal(await patch(rooms,guest,join,true),200);
  const request = {...route,lobbyCode:code};
  assert.equal(await privateServer(db,uid(guest),request),false);
  assert.equal(await privateServer(db,uid(host),{...request,serverVersion:"v21"}),false);
  await Promise.all([1,2].map(async()=>assert.equal(await privateServer(db,uid(host),request),true)));
  const room = db.collection(rooms).doc(code);
  const slot = db.collection("coliseumQueues").doc(protocol).collection("servers").doc((await room.get()).get("slot"));
  const calls = [];
  const api = async (path,opts) => {
    calls.push(path);
    if (opts?.method==="POST") {
      assert.equal(JSON.parse(opts.body).version,"v22");
      return {request_id:"test-server"};
    }
    return {status:"ready",fqdn:"test.invalid",ports:{gameport:{protocol:"UDP",internal:7777,external:32456}}};
  };
  await Promise.all([1,2].map(()=>provision(slot,api,async()=>{})));
  assert.equal((await room.get()).get("serverPort"),32456);
  await slot.update({deadline:0});
  await cleanup(db,api);
  assert.deepEqual(calls,["/v2/deployments","/v1/status/test-server","/v1/stop/test-server"]);
  assert.equal((await room.get()).get("serverStatus"),"terminated");
  assert.equal((await db.collection("lobbies").doc(code).get()).get("serverStatus"),"deploying");
});

test("Find Match rejects wrong versions before reserving and provisions on demand", {skip: !enabled}, async () => {
  const token=await signIn();
  for (const wrong of [{clientVersion:"1.16"},{protocol:"legacy"},{serverVersion:"v21"}]) {
    const res=await fetch("http://127.0.0.1:15001",{method:"POST",headers:{"Content-Type":"application/json",
      Authorization:"Bearer "+token},body:JSON.stringify({...route,...wrong,attempt:key(),action:"join"})});
    assert.equal(res.status,409);
  }
  const a=key(), b=key(), one=key(), two=key();
  await updateTicket(db,one,a,"join");
  await updateTicket(db,two,b,"join");
  const servers=db.collection("coliseumQueues").doc(protocol).collection("servers");
  const slots=await servers.where("active","==",true).get();
  assert.equal(slots.size,1);
  const slot=slots.docs[0].ref;
  await provision(slot,async(path,opts)=> {
    if (opts) { assert.equal(JSON.parse(opts.body).version,"v22"); return {request_id:"queue-test"}; }
    return {status:"ready",fqdn:"queue.invalid",ports:{gameport:{internal:7777,external:32000,protocol:"UDP"}}};
  },async()=>{});
  const match=await updateTicket(db,one,a,"poll");
  assert.equal(match.host,"queue.invalid");
  assert.deepEqual(await updateTicket(db,two,b,"poll"),match);
  await slot.update({deadline:0});
  await cleanup(db,async()=>{});
});

test("legacy deployment and scheduled expiry still use only v21 and unversioned lobbies", {skip: !enabled}, async () => {
  const fs = require("node:fs"), vm = require("node:vm");
  const code = String(Math.floor(1000 + Math.random()*9000));
  const room = db.collection("lobbies").doc(code);
  await room.create({hostUid:"legacy-host",serverStatus:"deploying",deploymentClaimed:false});
  const calls=[];
  const mocks={
    "firebase-admin/app": {initializeApp() {}},
    "firebase-admin/auth": {getAuth:()=>({verifyIdToken:async()=>({uid:"legacy-host"})})},
    "firebase-functions/params": {defineSecret:()=>({value:()=>"emulator"})},
    "firebase-functions/v2/https": {onRequest:(_,handler)=>handler},
    "firebase-functions/v2/scheduler": {onSchedule:(_,handler)=>handler},
    "firebase-functions/v2/firestore": {onDocumentCreated:(_,handler)=>handler},
    "firebase-functions": {logger:{info(){},warn(){},error(message,detail){ console.error(message,detail.error); }}},
  };
  const context={exports:{}, __dirname, Buffer, setTimeout, require:name=>mocks[name]||require(name),
    fetch:async(url,options)=>{
      calls.push(new URL(url).pathname);
      if (options.method==="POST") assert.equal(JSON.parse(options.body).version,"v21");
      return {ok:true,text:async()=>JSON.stringify({request_id:"legacy-test",status:"ready",
        fqdn:"legacy.invalid",ports:{gameport:{internal:7777,external:33000,protocol:"UDP"}}})};
    }};
  vm.compileFunction(fs.readFileSync(require.resolve("./index"),"utf8"),Object.keys(context))(...Object.values(context));
  let status;
  await context.exports.createEdgegapDeployment({method:"POST",get:name=>name==="authorization"?"Bearer emulator":"",body:{lobbyCode:code}},
    {status(n){status=n;return this;},set(){return this;},send(){}});
  assert.equal(status,200);
  assert.equal((await room.get()).get("serverHost"),"legacy.invalid");
  await room.update({expiresAt:new Date(Date.now()-10000)});
  await context.exports.cleanupEdgegapDeployments();
  assert.equal((await room.get()).get("serverStatus"),"terminated");
  assert.deepEqual(calls,["/v2/deployments","/v1/status/legacy-test","/v1/stop/legacy-test"]);
});

test("concurrent private requests are capped, failures and idle servers are reclaimed", {skip: !enabled}, async () => {
  const rooms = db.collection("coliseumLobbies117");
  const servers = db.collection("coliseumQueues").doc(protocol).collection("servers");
  const codes = Array.from({length:6},(_,i)=>String(2000+i));
  await Promise.all(codes.map(code=>rooms.doc(code).set({...route,hostUid:"test-"+code,
    serverStatus:"deploying",players:1,expiresAt:new Date(Date.now()+600000)})));
  const results=await Promise.all(codes.map(code=>privateServer(db,"test-"+code,{...route,lobbyCode:code})));
  assert.equal(results.filter(Boolean).length,4);
  const active=await servers.where("active","==",true).get();
  assert.equal(active.size,4);
  for (const [i,doc] of active.docs.entries()) {
    const run=provision(doc.ref,async(path,opts)=>opts ? {request_id:"fake-"+i} :
      {status:"ready",version:i===0?"v21":"v22",fqdn:"test.invalid",
        ports:{gameport:{internal:7777,external:32000,protocol:"UDP"}}},async()=>{});
    if (i===0) await assert.rejects(run,/Invalid dedicated endpoint/);
    else await run;
    await doc.ref.update({idleUntil:0});
  }
  let stops=0;
  await cleanup(db,async(path,opts)=>{assert.equal(opts.method,"DELETE");stops++;});
  assert.equal(stops,4);
  assert.equal((await servers.where("active","==",true).get()).size,0);
});
