"use strict";

const {test, after} = require("node:test");
const assert = require("node:assert/strict");
const {randomBytes} = require("node:crypto");
const {getFirestore} = require("firebase-admin/firestore");
const teams = require("./team-match");
const routing = require("./coliseum-routing");
const enabled = process.env.GCLOUD_PROJECT === "demo-boundary-dyson" &&
  process.env.FIRESTORE_EMULATOR_HOST === "127.0.0.1:18080" &&
  process.env.FIREBASE_AUTH_EMULATOR_HOST === "127.0.0.1:19099";
const endpoint = enabled && require("./index").teamMatch;
const db = enabled && getFirestore();
const attempt = () => randomBytes(16).toString("hex");
const testLocal = (title, body) => test(title, {skip: !enabled}, body);
after(async () => { if (db) await db.terminate(); });

async function guest(size, mode = "dyson", ip = "") {
  const response = await fetch("http://127.0.0.1:19099/identitytoolkit.googleapis.com/v1/accounts:signUp?key=demo",
    {method: "POST", headers: {"Content-Type": "application/json"}, body: '{"returnSecureToken":true}'});
  const {idToken, localId} = await response.json();
  assert.ok(localId);
  const id = attempt();
  return {uid: localId, id, size, mode, async send(action, code, extra = {}) {
    const result = {status(n) {this.http = n; return this;}, send(data) {this.data = JSON.parse(data);}, set() {return this;}};
    await endpoint({method: "POST", get: name => name === "Authorization" ? "Bearer " + idToken : ip,
      body: {...teams.route, size, mode, attempt: id, action, code, ...extra}}, result);
    assert.equal(result.http, 200);
    return result.data;
  }};
}

async function provision(roster, code, keepActive = false, expectedIps = []) {
  const servers = teams.queue(db).collection("servers");
  const all = await servers.where("active","==",true).get();
  const slots = all.docs.filter(d => d.get("players").includes(roster[0].uid));
  assert.equal(slots.length, 1);
  const slot = slots[0];
  assert.deepEqual(new Set(slot.get("players")), new Set(roster.map(g => g.uid)));
  assert.equal(slot.get("seats").length, roster[0].size);
  assert.deepEqual(slot.get("seats").slice(roster.length), Array(roster[0].size - roster.length).fill("cpu"));
  let calls = 0;
  const api = async (path, options) => {
    if (path === "/v2/deployments") {
      const body = JSON.parse(options.body);
      assert.equal(body.version, teams.route.serverVersion);
      if (expectedIps.length) assert.deepEqual(body.users,expectedIps.map(ip =>
        ({user_type:"ip_address",user_data:{ip_address:ip}})));
      else assert.deepEqual(body.users,[{user_type:"geo_coordinates",user_data:{latitude:42.3314,longitude:-83.0458}}]);
      assert.equal(body.environment_variables[0].is_hidden, true);
      assert.equal(body.environment_variables[0].key,"BOUNDARY_SEATS");
      assert.deepEqual(body.environment_variables[0].value.split(","), slot.get("seats"));
      const mode = body.environment_variables.find(e => e.key === "BOUNDARY_MODE");
      assert.equal(mode?.value ?? "dyson", roster[0].mode);
      calls++;
      return {request_id: slot.id};
    }
    return {status:"ready", fqdn:"127.0.0.1", ports:{gameport:{internal:7777,external:19870,protocol:"UDP"}}};
  };
  const launch = () => routing.provision(slot.ref,api,async () => {},teams);
  await Promise.all([launch(), launch()]);
  assert.equal(calls, 1);
  const assigned = await Promise.all(roster.map(g => g.send(code ? "room" : "poll",code)));
  assert.equal(new Set(assigned.map(r => r.seat)).size, roster.length);
  for (let i=0; i<roster.length; i++) {
    const result = assigned[i];
    assert.equal(result.status, "paired");
    assert.equal(result.size, roster[0].size);
    assert.equal(result.mode, roster[0].mode);
    assert.equal(result.count, result.size);
    assert.match(result.seat,/^[a-f0-9]{48}$/);
    assert.equal(result.seat, slot.get("seats")[slot.get("players").indexOf(roster[i].uid)]);
    assert.equal(result.host,"127.0.0.1");
    assert.equal(result.port,19870);
    assert.equal(result.seats,undefined);
    assert.equal(result.players,undefined);
    for (const ip of expectedIps) assert.equal(JSON.stringify(result).includes(ip),false);
  }
  if (!keepActive) await slot.ref.update({active:false});
  return slot.ref;
}

for (const humans of [1,2,3]) testLocal("2v2 keeps "+humans+" live humans and fills only vacancies at 90s", async () => {
  const roster = await Promise.all(Array.from({length:humans},()=>guest(4)));
  const stale = await guest(4);
  const start = Date.now() - 90000;
  const request = (g, action, elapsed) => teams.update(db, g.uid,
    {...teams.route, action, size:4, attempt:g.id, elapsed:120000}, () => start + elapsed);
  await request(stale,"join",0);
  const first = roster[0];
  assert.equal((await request(first,"join",0)).status,"waiting");
  for (let t = 10000; t <= 80000; t += 10000)
    assert.equal((await request(first,"poll",t)).status,"waiting");
  for (const peer of roster.slice(1)) await request(peer,"join",85000);
  const before = await request(first,"poll",89999);
  assert.equal(before.status,"waiting");
  assert.equal(before.count, humans);
  const last = roster[humans-1];
  const ready = await Promise.all([request(last,"poll",90000),request(first,"poll",90000)]);
  assert.ok(ready.every(r => r.status === "starting" && r.count === 4));
  await provision(roster);
  // The next test rewinds its clock. Retire this deliberately stale ticket.
  await request(stale,"cancel",90000);
});

testLocal("Cancellation at the fill deadline, 1v1 and unfilled private rooms never reserve CPUs", async () => {
  const team = await guest(4), duel = await guest(2), host = await guest(4);
  const start = Date.now();
  const request = (g, action, t, code) => teams.update(db, g.uid,
    {...teams.route, action, size:g.size, attempt:g.id, code}, () => start + t);
  const {code} = await request(host,"host",0);
  for (let t = 0; t < 90000; t += 10000) {
    for (const g of [team,duel]) await request(g,t ? "poll":"join",t);
    await request(host,"room",t,code);
  }
  assert.equal((await request(team,"cancel",90000)).status,"cancelled");
  assert.equal((await request(team,"poll",91000)).status,"cancelled");
  assert.equal((await request(duel,"poll",90000)).status,"waiting");
  assert.equal((await request(duel,"poll",120000)).status,"timeout");
  assert.equal((await request(host,"start",90000,code)).status,"waiting");
  assert.equal((await teams.queue(db).collection("servers").where("active","==",true).get()).size,0);
});

testLocal("Both queues remain separate, concurrent requests reserve once and return unique seats", async () => {
  const [duel, team] = await Promise.all([2,4].map(n => Promise.all(Array.from({length:n},()=>guest(n)))));
  assert.equal((await duel[0].send("join")).status,"waiting");
  assert.equal((await team[0].send("join")).status,"waiting");
  assert.equal((await team[0].send("join",undefined,{size:2})).status,"busy");
  assert.equal((await team[1].send("join")).count,2);
  assert.equal((await team[2].send("join")).count,3);
  assert.equal((await duel[0].send("poll")).count,1);
  await Promise.all([duel[1].send("join"),team[3].send("join"),team[3].send("join")]);
  await provision(team);
  await provision(duel);
});

for (const size of [2,4]) testLocal("Private "+size+" seats require owner, full live roster and explicit start",async () => {
  const roster = await Promise.all(Array.from({length:size},()=>guest(size)));
  const host = roster[0], guest1 = roster[1];
  const {code,count} = await host.send("host");
  assert.match(code,/^\d{4}$/);
  assert.equal(count,1);
  assert.equal((await host.send("host")).code,code);
  assert.equal((await host.send("start",code)).status,"waiting");
  for (let i=1;i<size;i++) {
    assert.equal((await roster[i].send("enter",code,{size:2})).count,i+1);
    assert.equal((await roster[i].send("enter",code)).count,i+1);
  }
  const extra = await guest(size);
  assert.equal((await extra.send("enter",code)).status,"full");
  assert.equal((await guest1.send("start",code)).status,"forbidden");
  assert.equal((await host.send("room",code)).status,"waiting");
  await guest1.send("leave",code);
  assert.equal((await host.send("start",code)).count,size-1);
  await guest1.send("enter",code);
  const starts = await Promise.all([host.send("start",code),host.send("start",code)]);
  assert.ok(starts.every(r => r.status === "starting"));
  await provision(roster, code);
  assert.equal((await extra.send("room",code)).status,"expired");
});

testLocal("Timeout, cancellation, stale members, incompatible versions and invalid sizes",async () => {
  const host=await guest(4), other=await guest(4);
  const now=Date.now();
  const request=(who, action, delta, args={})=>teams.update(db,who.uid,
    {...teams.route,action,size:4,attempt:who.id,...args},()=>now+delta);
  assert.equal((await request(host,"join",0,{size:3})).status,"invalid");
  assert.equal((await request(host,"host",0,{attempt:[host.id]})).status,"invalid");
  assert.equal((await request(host,"join",0,{protocol:"coliseum-dyson-1"})).status,"incompatible");
  assert.equal((await request(host,"join",0)).status,"waiting");
  assert.equal((await request(host,"poll",120000)).status,"timeout");
  await request(other,"join",0);
  await request(other,"cancel",30);
  assert.equal((await request(other,"join",40)).status,"cancelled");
  const {code}=await request(host,"host",0);
  await request(other,"enter",5,{code});
  await request(host,"room",11000,{code});
  assert.equal((await request(host,"start",16000,{code})).count,1);
  assert.equal((await request(other,"enter",35000,{code})).status,"expired");
});


testLocal("A committed pairing wins cancellation and players can requeue before provider cleanup", async () => {
  const pair = await Promise.all([guest(2), guest(2)]);
  const [first, second] = pair;
  await first.send("join");
  assert.equal((await second.send("join")).status, "starting");
  assert.equal((await first.send("cancel")).status, "starting");
  const previous = await provision(pair, null, true);
  const again = who => ({...teams.route, action:"join", size:2, attempt:who.id});
  const next = pair.map(() => ({id:attempt()}));
  assert.equal((await teams.update(db,first.uid,again(next[0]))).status,"busy");
  const clock = () => Date.now() + 31000;
  try {
    assert.equal((await teams.update(db,first.uid,again(next[0]),clock)).status,"waiting");
    assert.equal((await teams.update(db,second.uid,again(next[1]),clock)).status,"starting");
    const slots = await teams.queue(db).collection("servers").where("active","==",true).get();
    const both = slots.docs.filter(d => d.get("players").includes(first.uid));
    assert.equal(both.length,2);
    assert.notDeepEqual(both[0].get("seats"),both[1].get("seats"));
    for (const slot of both) await slot.ref.update({active:false});
  } finally {
    await previous.update({active:false});
  }
});

for (const size of [2,4]) testLocal("Rift Rings isolates public queues and preserves host mode for "+size+" seats", async () => {
  const dyson = await guest(size);
  const rings = await Promise.all(Array.from({length:size}, () => guest(size,"rift")));
  assert.equal((await dyson.send("join")).count,1);
  assert.equal((await rings[0].send("join")).count,1);
  assert.equal((await rings[0].send("join",null,{mode:"dyson"})).status,"busy");
  assert.equal((await rings[0].send("join",null,{mode:"invalid"})).status,"invalid");
  for (const g of rings.slice(1)) await g.send("join");
  await provision(rings);
  assert.equal((await dyson.send("poll")).count,1);
  await dyson.send("cancel");
  const host = await guest(size,"rift");
  const {code} = await host.send("host");
  const guests = await Promise.all(Array.from({length:size-1}, () => guest(size)));
  for (const g of guests) assert.equal((await g.send("enter",code)).mode,"rift");
  assert.equal((await host.send("start",code,{mode:"dyson"})).mode,"rift");
  await provision([host,...guests],code);
});
testLocal("Rift 2v2 keeps its mode on server CPU fill", async () => {
  const who = await guest(4,"rift");
  const start = Date.now()-90000;
  for (let t=0; t<=90000; t+=10000) {
    const result=await teams.update(db,who.uid,{...teams.route,mode:"rift",size:4,attempt:who.id,action:t?"poll":"join"},()=>start+t);
    assert.equal(result.status,t===90000?"starting":"waiting");
  }
  await provision([who]);
});

testLocal("Account deletion removes a private guest without erasing the host", async () => {
  const host = await guest(2), player = await guest(2);
  const {code} = await host.send("host");
  const room = teams.queue(db).collection("rooms").doc(code);
  await player.send("enter",code);
  await player.send("leave",code);
  assert.deepEqual((await room.get()).get("memberUids"),[host.uid]);
  await player.send("enter",code);
  await require("./player-accounts").erase(db,player.uid);
  const data = (await room.get()).data();
  assert.deepEqual(data.memberUids,[host.uid]);
  assert.deepEqual(data.members.map(m=>m.uid),[host.uid]);
  assert.equal((await host.send("room",code)).count,1);
  await host.send("leave",code);
});

test("Trophy windows expand on server time and cannot pull a new player into a wide search", () => {
  assert.deepEqual([-1,0,14999,15000,30000,45000,60000,75000,119999].map(teams.trophyBand),
    [100,100,100,300,800,1600,3000,5000,5000]);
  const p = (id,trophies,wait=0) => ({id,trophies,deadline:120000-wait});
  const own = p("A",1200,90000);
  assert.deepEqual(teams.chooseRoster(own,[p("B",2000)],2,0),[own]);
  const close = p("C",1210), far = p("D",1290,8000);
  assert.deepEqual(teams.chooseRoster(own,[far,close],2,0),[close,own]);
  assert.equal(teams.chooseRoster(own,[p("B",2000,30000)],2,0).length,2);
  assert.equal(teams.chooseRoster(own,[p("B",50000,90000)],2,0).length,1);
});

test("Team spread respects every pair and balances alternating signed seats", () => {
  const players = [100,115,160,180].map((trophies,i)=>({id:String(i),trophies,deadline:120000}));
  const result = teams.chooseRoster(players[1],[players[0],players[2],players[3]],4,0);
  assert.deepEqual(result.map(p=>p.trophies),[100,115,180,160]);
  assert.equal(teams.chooseRoster(players[1],[players[0],{id:"new",trophies:211,deadline:120000}],4,0).length,2);
});

for (const mode of ["dyson","rift"]) testLocal(mode+" public matchmaking trusts the account, widens and keeps private rooms open",async()=>{
  const [a,b] = await Promise.all([guest(2,mode),guest(2,mode)]);
  await Promise.all([a,b].map((g,i)=>db.collection("ascentPlayers").doc(g.uid).set({trophies:1000+250*i})));
  const now = Date.now();
  const call = (g,action,wait)=>teams.update(db,g.uid,{...teams.route,mode,action,attempt:g.id,
    size:2,trophies:50000,elapsed:120000},()=>now+wait);
  for (const g of [a,b]) assert.equal((await call(g,"join",0)).count,1);
  for (const g of [a,b]) assert.equal((await call(g,"poll",14000)).status,"waiting");
  assert.equal((await call(a,"poll",15000)).status,"starting");
  await provision([a,b]);
  const {code} = await a.send("host");
  assert.equal((await b.send("enter",code)).count,2);
  await a.send("leave",code);
});

test("Placement rejects private addresses and untrusted forwarding prefixes", () => {
  const hint = value => teams.placementIp({get:()=>value});
  for (const address of ["", "localhost", "10.9.8.7", "127.0.0.2", "::1", "192.168.1.1", "fd12::42",
    "::ffff:172.22.1.1", "100.65.1.1", "224.0.0.1", "8.8.8.8, 10.1.1.1", "1.1.1.1:123"]) assert.equal(hint(address),null);
  assert.equal(hint("8.8.8.8, ::ffff:1.1.1.1"),"1.1.1.1");
  assert.equal(hint("2606:4700:4700::1111"),"2606:4700:4700::1111");
});

testLocal("Public and private duels consume only authenticated request placement hints",async()=>{
  const ips = ["1.1.1.1","8.8.8.8"];
  const hints = teams.queue(db).collection("placement");
  for (const room of [false,true]) {
    const [a,b] = await Promise.all(ips.map(ip=>guest(2,"dyson",ip)));
    const first = await a.send(room?"host":"join",undefined,{ip:"9.9.9.9"});
    assert.equal(first.status,"waiting");
    assert.equal((await hints.doc(a.uid).get()).get("ip"),ips[0]);
    await b.send(room?"enter":"join",first.code);
    if (room) await a.send("start",first.code);
    const slot = await provision([a,b],first.code,false,ips);
    assert.equal((await hints.doc(a.uid).get()).exists,false);
    assert.equal((await hints.doc(b.uid).get()).exists,false);
    assert.equal(JSON.stringify((await slot.get()).data()).includes(ips[0]),false);
  }
});

testLocal("Cancelled, abandoned and deleted player placement hints are removed",async()=>{
  const hints = teams.queue(db).collection("placement");
  const a = await guest(2,"dyson","1.1.1.1");
  await a.send("join");
  assert.ok((await hints.doc(a.uid).get()).exists);
  await a.send("cancel");
  assert.equal((await hints.doc(a.uid).get()).exists,false);
  await hints.doc(a.uid).set({ip:"1.1.1.1",expiresAt:require("firebase-admin/firestore").Timestamp.fromMillis(0)});
  await teams.cleanupPlacement(db);
  assert.equal((await hints.doc(a.uid).get()).exists,false);
  await hints.doc(a.uid).set({ip:"1.1.1.1"});
  await require("./player-accounts").erase(db,a.uid);
  assert.equal((await hints.doc(a.uid).get()).exists,false);
});

testLocal("A deleted seat cannot trigger placement or a billed server",async()=>{
  const slot = teams.queue(db).collection("servers").doc();
  await slot.set({...teams.route, players:[attempt(),null], state:"reserved", active:true, deadline:Date.now()+30000});
  let calls = 0;
  await routing.provision(slot,async()=>{calls++;},async()=>{},teams);
  assert.equal(calls,0);
  assert.equal((await slot.get()).get("state"),"failed");
  await slot.update({active:false});
});
