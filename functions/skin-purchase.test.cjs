"use strict";
// Offline handler tests: Apple signatures/authentication and Firestore are mocked.
// No production service or real purchase is contacted.
const {test} = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const product = "com.alvin.entropy.skin.stripes";

function fixture({uid = "buyer", signed = {}, receipt, failWrite = false, rejectSignature = false} = {}) {
  const records = new Map();
  const commits = [];
  const ref = (key) => ({path: key, collection: (name) => ({doc: (id) => ref(`${key}/${name}/${id}`)})});
  const db = {
    collection: (name) => ({doc: (id) => ref(`${name}/${id}`)}),
    runTransaction: async (callback) => {
      const staged = [];
      const result = await callback({
        get: async (reference) => ({exists: records.has(reference.path), data: () => records.get(reference.path)}),
        set: (reference, data, options) => staged.push([reference.path,
          options?.merge ? {...records.get(reference.path),...data} : data]),
        delete: (reference) => staged.push([reference.path, null]),
      });
      if (failWrite) throw new Error("simulated save interruption");
      for (const [key, value] of staged) value ? records.set(key, value) : records.delete(key);
      commits.push(staged);
      return result;
    },
  };
  const transaction = {bundleId: "com.alvin.entropy", productId: product,
    transactionId: "tx-1", originalTransactionId: "original-1", environment: "Sandbox", ...signed};
  const modules = {
    "./dyson-queue": {}, "./coliseum-routing": {}, "./team-match": {}, "./ascent": {},
    "firebase-functions/v2/firestore": {onDocumentCreated: (_, handler) => handler},
    "firebase-functions/v2/https": {onRequest: (_, handler) => handler},
    "firebase-functions/v2/scheduler": {onSchedule: (_, handler) => handler},
    "firebase-functions/params": {defineSecret: () => ({value: () => "mock"})},
    "firebase-admin/app": {initializeApp() {}},
    "firebase-admin/auth": {getAuth: () => ({verifyIdToken: async (token) => {
      if (token !== "valid") throw new Error("unauthorized");
      return {uid};
    }})},
    "firebase-admin/firestore": {getFirestore: () => db, Timestamp: {}, FieldValue: {
      arrayUnion: (...values) => values, serverTimestamp: () => "timestamp",
    }},
    "firebase-functions": {logger: {warn() {}, info() {}, error() {}}},
    "@apple/app-store-server-library": {
      Environment: {PRODUCTION: "Production", SANDBOX: "Sandbox"},
      SignedDataVerifier: class { async verifyAndDecodeTransaction() {
        if (rejectSignature) throw new Error("bad signature");
        return transaction;
      } },
    },
    fs, path,
  };
  const context = {exports: {}, require: (name) => {
    assert.ok(Object.hasOwn(modules, name), `unexpected dependency: ${name}`);
    return modules[name];
  }, __dirname, Buffer, process: {env: {APPLE_APP_ID: "1"}},
  fetch: async () => ({ok: true, json: async () => receipt}),
  setTimeout, clearTimeout};
  vm.runInNewContext(fs.readFileSync(path.join(__dirname, "index.js"), "utf8"), context);
  const jws = `mock.${Buffer.from(JSON.stringify(transaction)).toString("base64url")}.mock`;
  async function request(body = {productId: product, jws}, token = "valid") {
    let status, payload;
    const response = {status(value) {status = value; return this;}, set() {return this;},
      send(value) {payload = JSON.parse(value); assert.ok(status !== 200 || commits.length > 0,
        "Never grant ownership before the save commits");}};
    await context.exports.verifyAppleSkinPurchase({method: "POST", body,
      get: () => `Bearer ${token}`}, response);
    return {status, payload};
  }
  return {records, commits, request, jws};
}

test("Stripes ownership commits before success and duplicate delivery is idempotent", async () => {
  const f = fixture();
  assert.equal((await f.request()).status, 200);
  assert.equal((await f.request()).status, 200);
  assert.equal(f.records.size, 2);
  assert.equal(f.records.get("players/buyer/skins/stripes").owned, true);
  assert.equal(f.records.get("players/buyer/skins/stripes").productId, product);
});

test("Restore grants ownership to a new anonymous profile using the original Apple transaction", async () => {
  const f = fixture({uid: "replacement-profile"});
  assert.equal((await f.request()).status, 200);
  assert.equal(f.records.get("players/replacement-profile/skins/stripes").owned, true);
  assert.ok(f.records.has("purchaseEntitlements/original-1"));
});

for (const [name, options] of [
  ["wrong product", {signed: {productId: "other"}}],
  ["wrong app", {signed: {bundleId: "other"}}],
  ["consumable transaction for a skin", {signed: {type:"Consumable"}}],
  ["revoked purchase", {signed: {revocationDate: 123}}],
  ["invalid signature", {rejectSignature: true}],
  ["interrupted database save", {failWrite: true}],
]) test(`Reject ${name} without granting ownership`, async () => {
  const f = fixture(options);
  assert.equal((await f.request()).status, 400);
  assert.equal(f.records.size, 0);
});

test("Reject unauthenticated purchase", async () => {
  const f = fixture();
  assert.equal((await f.request(undefined, "invalid")).status, 401);
  assert.equal(f.records.size, 0);
});

test("Locker ownership and client-supplied purchase fields never prove an Apple purchase", async () => {
  for (const source of ["capsule","road","shards","bundle","choice","ascent"]) {
    const f = fixture({receipt: {status:0, environment:"Sandbox", receipt:{
      bundle_id:"com.alvin.entropy", in_app:[{product_id:"com.alvin.entropy.shards.25000",transaction_id:"pack"}],
    }}});
    const key = "players/buyer/skins/stripes";
    const earned = {owned:true,ascentOwned:true,ascentSource:source,ascentEarnedAt:42};
    f.records.set(key,{...earned});
    const claim = {productId:product,owned:true,acquisitionType:"apple_iap",transactionId:"fake"};
    assert.equal((await f.request(claim)).status,400);
    assert.equal((await f.request({...claim,receipt:JSON.stringify({Store:"AppleAppStore",Payload:"pack-only"})})).status,400);
    assert.deepEqual(f.records.get(key),earned);
    assert.equal(f.records.size,1);
    assert.equal(f.commits.length,0);
  }
});

test("The skin verifier cannot turn a Shard pack, starter or cosmetic into a restore", async () => {
  for (const suffix of ["shards.500","shards.2600","shards.5300","shards.25000","skin.beard","emote.1","capsule.ion"]) {
    const id = "com.alvin.entropy." + suffix;
    const f = fixture({signed:{productId:id}});
    assert.equal((await f.request({productId:id,jws:f.jws})).status,400);
    assert.equal(f.records.size,0);
  }
});

test("A direct purchase can coexist with a game unlock without changing its source or balance", async () => {
  for (const source of ["road","capsule","shards"]) {
    const f = fixture();
    const key = "players/buyer/skins/stripes";
    f.records.set(key,{owned:true,ascentOwned:true,ascentSource:source,ascentEarnedAt:42});
    f.records.set("ascentPlayers/buyer",{paid:100,earned:200,owned:["stripes"]});
    for (let i=0;i<2;i++) assert.equal((await f.request()).status,200);
    const item = f.records.get(key);
    assert.equal(item.acquisitionType,"apple_iap");
    assert.equal(item.productId,product);
    assert.equal(item.ascentSource,source);
    assert.equal(item.ascentEarnedAt,42);
    assert.deepEqual(f.records.get("ascentPlayers/buyer"),{paid:100,earned:200,owned:["stripes"]});
    assert.equal(f.records.get("purchaseEntitlements/original-1").store,"apple");
  }
});

test("Legacy Apple receipt restores Stripes", async () => {
  const f = fixture({receipt: {status: 0, environment: "Sandbox", receipt: {
    bundle_id: "com.alvin.entropy", in_app: [{product_id: product,
      transaction_id: "legacy-1", original_transaction_id: "original-legacy"}],
  }}});
  assert.equal((await f.request({productId: product, receipt: JSON.stringify({
    Store: "AppleAppStore", Payload: "mock-receipt",
  })})).status, 200);
  assert.equal(f.records.get("players/buyer/skins/stripes").owned, true);
});

test("A cancelled original cannot restore through another receipt line, but a repurchase can", async () => {
  const inApp = [
    {product_id:product,transaction_id:"old",original_transaction_id:"first"},
    {product_id:product,transaction_id:"copy",original_transaction_id:"first",cancellation_date_ms:"1234"},
  ];
  const f = fixture({receipt:{status:0,environment:"Sandbox",
    receipt:{bundle_id:"com.alvin.entropy",in_app:inApp}}});
  const request = {productId:product,receipt:JSON.stringify({Store:"AppleAppStore",Payload:"legacy"})};
  assert.equal((await f.request(request)).status,400);
  assert.equal(f.records.size,0);
  inApp.push({product_id:product,transaction_id:"new",original_transaction_id:"second"});
  assert.equal((await f.request(request)).status,200);
  assert.equal(f.records.get("players/buyer/skins/stripes").transactionId,"second");
  assert.equal(f.records.has("purchaseEntitlements/first"),false);
});

test("Existing paid products retain their mapping", async () => {
  for (const [id, skin] of [["com.alvin.entropy.skin.turtle", "turtle"],
    ["com.alvin.entropy.skin.sunducker", "sun_ducker"]]) {
    const f = fixture({signed: {productId: id}});
    assert.equal((await f.request({productId: id, jws: f.jws})).status, 200);
    assert.equal(f.records.get(`players/buyer/skins/${skin}`).owned, true);
  }
});

for (const environment of ["Production", "Sandbox"]) for (const skin of ["burponaut", "flipshred", "solmolt", "nova", "ember"]) {
  const id = "com.alvin.entropy.skin." + skin;
  test(environment + " " + skin + " verifies and restores only the purchased skin", async () => {
    const f = fixture({signed: {productId: id, environment}});
    assert.equal((await f.request({productId: product, jws: f.jws})).status, 400);
    assert.equal(f.records.size, 0);
    for (let attempt = 0; attempt < 2; attempt++) {
      const result = await f.request({productId: id, jws: f.jws});
      assert.equal(result.status, 200);
      assert.equal(result.payload.skinId, skin);
    }
    assert.equal(f.records.size, 2);
    assert.equal(f.records.get("players/buyer/skins/" + skin).owned, true);
    const restored = fixture({uid: "replacement", receipt: {status: 0, environment,
      receipt: {bundle_id: "com.alvin.entropy", in_app: [{product_id: id,
        transaction_id: "legacy", original_transaction_id: "legacy-original"}]}}});
    assert.equal((await restored.request({productId: id, receipt: JSON.stringify({
      Store: "AppleAppStore", Payload: "mock-receipt",
    })})).status, 200);
    assert.equal(restored.records.get("players/replacement/skins/" + skin).productId, id);
  });
}

test("restoring Apple over a Shard unlock and refunding leaves earned ownership intact",async()=>{
  const f=fixture({receipt:{status:0,receipt:{bundle_id:"com.alvin.entropy",
    in_app:[{product_id:product,transaction_id:"tx-1",cancellation_date:"refunded"}]}}});
  const key="players/buyer/skins/stripes";
  f.records.set(key,{owned:true,ascentOwned:true,ascentSource:"shards",ascentEarnedAt:121});
  f.records.set("players/buyer",{selectedSkin:"stripes"});
  assert.equal((await f.request()).status,200);
  assert.equal(f.records.get(key).ascentOwned,true);
  const r=await f.request({productId:product,receipt:JSON.stringify({Store:"AppleAppStore",Payload:"receipt"})});
  assert.equal(r.status,200);
  assert.equal(r.payload.owned,true);
  assert.equal(f.records.get(key).transactionId,undefined);
  assert.equal(f.records.get(key).ascentSource,"shards");
  assert.equal(f.records.get("players/buyer").selectedSkin,"stripes");
});

test("signed revocation clears only the corresponding Apple skin and keeps other selections",async()=>{
  const f=fixture({signed:{revocationDate:456}});
  const key="players/buyer/skins/stripes";
  f.records.set(key,{owned:true,transactionId:"tx-1",acquisitionType:"apple_iap"});
  f.records.set("players/buyer",{selectedSkin:"solmolt"});
  const result=await f.request();
  assert.equal(result.status,200);
  assert.equal(result.payload.owned,false);
  assert.equal(f.records.has(key),false);
  assert.equal(f.records.get("players/buyer").selectedSkin,"solmolt");
  f.records.set(key,{owned:true,transactionId:"newer-order"});
  assert.equal((await f.request()).status,400);
  assert.equal(f.records.get(key).owned,true);
});
