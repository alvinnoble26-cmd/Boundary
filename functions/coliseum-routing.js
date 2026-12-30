"use strict";

const {Timestamp} = require("firebase-admin/firestore");
const route = {protocol: "coliseum-dyson-1", clientVersion: "1.17", serverVersion: "v22"};
const compatible = data => data && Object.keys(route).every(k => data[k] === route[k]);
const maxServers = 4;
const lifetime = 600000;
const pool = db => db.collection("coliseumQueues").doc(route.protocol).collection("servers");

// Snapshot verified inventory per authenticated seat. Never copy the player's
// requested selection or arbitrary Firestore IDs into the deployment payload.
async function skinRoster(db,data) {
  const catalog = require("./ascent.json").skins;
  const rows = await Promise.all(data.players.map(async uid => {
    const collection = db.collection("players").doc(uid).collection("skins");
    const owned = await collection.where("owned","==",true).get();
    const ids = new Set(owned.docs.map(doc => doc.id));
    return catalog.filter(x => x.id==="beard" || ids.has(x.id)).map(x => x.id).join("|");
  }));
  while (rows.length < data.seats.length) rows.push("beard");
  return rows.join(",");
}

// A transaction serializes reservations before any billable provider request.
// Only the create trigger provisions. A retry cannot launch a second instance.
async function reserve(db, tx, uid, lobby = null) {
  // Lock the shared queue document even when the active query is empty.
  const gate = pool(db).parent;
  await tx.get(gate);
  const active = await tx.get(pool(db).where("active", "==", true));
  if (active.size >= maxServers || active.docs.some(d => d.get("uid") === uid ||
      (!lobby && !d.get("lobby") && !d.get("match")))) return false;
  const slot = pool(db).doc();
  tx.set(gate, {lastSlot: slot.id}, {merge: true});
  tx.create(slot, {...route, uid, lobby, active: true, ready: false, state: "reserved",
    created: Date.now(), deadline: Date.now() + 180000});
  return slot.id;
}

async function privateServer(db, uid, body) {
  if (!compatible(body) || !/^\d{4}$/.test(body.lobbyCode)) return false;
  const lobby = db.collection("coliseumLobbies117").doc(body.lobbyCode);
  return db.runTransaction(async tx => {
    const data = (await tx.get(lobby)).data();
    if (!compatible(data) || data.hostUid !== uid || data.expiresAt.toMillis() <= Date.now()) return false;
    if (data.deploymentClaimed) return ["ready", "deploying"].includes(data.serverStatus);
    if (data.serverStatus !== "deploying") return false;
    const slot = await reserve(db, tx, uid, lobby.id);
    tx.update(lobby, slot ? {deploymentClaimed: true, slot} :
      {serverStatus: "error", serverError: "Servers busy. Try again shortly."});
    return !!slot;
  });
}

async function provision(ref, api, sleep, routing = {route, compatible}) {
  const db = ref.firestore;
  const data = await db.runTransaction(async tx => {
    const slot = (await tx.get(ref)).data();
    if (!routing.compatible(slot) || !slot.active || slot.state !== "reserved" || slot.deadline <= Date.now()) return;
    // Account deletion clears the UID without shifting the remaining seats.
    // Do not look up a deleted player or launch an unjoinable allocation.
    if (routing.takePlacement && slot.players.some(uid => !uid)) {
      tx.update(ref, {state: "failed", ready: false, deadline: Date.now()});
      return;
    }
    const addresses = routing.takePlacement ? await routing.takePlacement(tx, ref.parent.parent, slot.players) : [];
    tx.update(ref, {state: "starting"});
    return {...slot, addresses};
  });
  if (!data) return;
  const lobby = data.lobby && db.collection("coliseumLobbies117").doc(data.lobby);
  try {
    const verifiedSkins = data.seats && data.protocol === "coliseum-teams-1" ?
      await skinRoster(db,data) : "";
    // A cosmetic roster is safe in unranked and mixed games. Never attach
    // settlement credentials just to display a verified equipped appearance.
    const looks = [], loadouts = [];
    if (verifiedSkins) {
      const {equippedLook,loadout} = require("./ascent");
      const profiles = await db.getAll(...data.players.map(uid => db.collection("ascentPlayers").doc(uid)));
      for (const profile of profiles) {
        looks.push(equippedLook(profile.data()));
        loadouts.push(Object.values(loadout(profile.data())).filter(Boolean).join("|"));
      }
      while (looks.length < data.seats.length) { looks.push(""); loadouts.push(""); }
    }
    const response = await api("/v2/deployments", {method: "POST", body: JSON.stringify({
      application: "entropy", version: routing.route.serverVersion, require_cached_locations: false,
      users: data.addresses.length ? data.addresses.map(ip => ({
        user_type: "ip_address", user_data: {ip_address: ip},
      })) : [{user_type: "geo_coordinates", user_data: {latitude: 42.3314, longitude: -83.0458}}],
      // Edgegap v2 accepts a deployment without these values, but the server
      // cannot authenticate any seats unless the field is environment_variables.
      ...(data.seats ? {environment_variables: [{key: "BOUNDARY_SEATS", value: data.seats.join(","), is_hidden: true},
        ...(verifiedSkins ? [{key:"BOUNDARY_SKINS",value:verifiedSkins,is_hidden:true},
          {key:"ASCENT_LOOKS",value:looks.join(","),is_hidden:true},
          {key:"ASCENT_LOADOUTS",value:loadouts.join(","),is_hidden:true}] : []),
        ...(data.ascentKey ? [{key:"ASCENT_SLOT",value:ref.id,is_hidden:true},
          {key:"ASCENT_KEY",value:data.ascentKey,is_hidden:true}] : []),
        ...(data.rankedCpu === true ? [
          {key:"BOUNDARY_CPU_TROPHIES",value:String(data.cpuTrophies),is_hidden:true},
          {key:"BOUNDARY_CPU_NAME",value:String(data.cpuName),is_hidden:true}] : []),
        ...(data.mode === "rift" ? [{key:"BOUNDARY_MODE", value:"rift", is_hidden:true}] : [])]} : {}),
      tags: ["coliseum-" + ref.id],
    })});
    const id = (response.data || response).request_id;
    if (!id) throw new Error("Missing deployment ID");
    await ref.update({requestId: id});
    for (let i = 0; i < 48 && Date.now() < data.deadline; i++) {
      await sleep(3000);
      const result = await api("/v1/status/" + encodeURIComponent(id));
      const status = result.data || result;
      const state = String(status.current_status || status.status).split(".").pop().toLowerCase();
      if (["error", "failed", "terminated"].includes(state)) break;
      if (state !== "ready") continue;
      const port = (status.ports || status.ports_mapping)?.gameport;
      if (!status.fqdn || Number(port?.internal) !== 7777 || String(port.protocol).toUpperCase() !== "UDP" ||
          !Number.isInteger(Number(port.external)) || Number(port.external) < 1 || Number(port.external) > 65535 ||
          (status.version && status.version !== routing.route.serverVersion)) throw new Error("Invalid dedicated endpoint");
      await db.runTransaction(async tx => {
        const current = (await tx.get(ref)).data();
        if (current.state !== "starting" || !current.active || current.deadline <= Date.now())
          throw new Error("Expired allocation");
        const deadline = Date.now() + lifetime;
        if (lobby) {
          const room = (await tx.get(lobby)).data();
          if (!compatible(room) || room.slot !== ref.id) throw new Error("Invalid room");
          tx.update(lobby, {serverStatus: "ready", serverHost: status.fqdn, serverPort: Number(port.external),
            deploymentRequestId: id, expiresAt: Timestamp.fromMillis(deadline)});
        }
        tx.update(ref, {state: "ready", ready: !lobby && !data.match, host: status.fqdn, port: Number(port.external),
          ...(data.seats ? {admitUntil: Date.now() + 30000} : {}),
          deadline, idleUntil: Date.now() + 120000});
      });
      return;
    }
    throw new Error("Deployment failed to start");
  } catch (error) {
    await ref.update({state: "failed", ready: false, deadline: Date.now()});
    if (lobby) await lobby.update({serverStatus: "error", serverError: "Server unavailable. Please retry."});
    // An Edgegap validation response can echo deployment parameters.
    if (data.addresses.length) throw new Error("Match deployment failed");
    throw error;
  }
}

async function cleanup(db, api, routing = {route, compatible}) {
  const active = await db.collection("coliseumQueues").doc(routing.route.protocol).collection("servers").where("active", "==", true).get();
  for (const {ref} of active.docs) {
    const slot = await db.runTransaction(async tx => {
      const data = (await tx.get(ref)).data();
      if (!routing.compatible(data) || !data.active) return;
      const lobby = data.lobby && db.collection("coliseumLobbies117").doc(data.lobby);
      const room = lobby && (await tx.get(lobby)).data();
      if (data.state !== "stopping" && Date.now() < data.deadline &&
          !(data.idleUntil <= Date.now() && !data.match && (!room || room.players === 1))) return;
      if (room?.slot === ref.id) tx.update(lobby, {serverStatus: "terminated", serverHost: "", serverPort: 0});
      tx.update(ref, {ready: false, state: "stopping"});
      return data;
    });
    if (!slot) continue;
    if (slot.requestId) {
      try { await api("/v1/stop/" + encodeURIComponent(slot.requestId), {method: "DELETE"}); }
      catch (error) { if (![404, 410].includes(error.status)) continue; }
    }
    await ref.update({active: false, state: "terminated", expiresAt: Timestamp.fromMillis(Date.now() + lifetime)});
  }
  if (routing.cleanupPlacement) await routing.cleanupPlacement(db);
}

module.exports = {route, compatible, privateServer, reserve, provision, cleanup};
