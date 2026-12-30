"use strict";

const {randomBytes, randomInt} = require("node:crypto");
const {Timestamp} = require("firebase-admin/firestore");
const {isIP, BlockList} = require("node:net");
const route = {protocol: "coliseum-teams-1", clientVersion: "1.17", serverVersion: "v23"};
const compatible = data => data && Object.keys(route).every(k => data[k] === route[k]);
const lease = 15000, searchTime = 120000, teamFillTime = 90000, roomTime = 600000;
const queue = db => db.collection("coliseumQueues").doc(route.protocol);
const expiry = now => Timestamp.fromMillis(now + 3600000);

// Only a placement hint. Never use it for authorization or accept an address
// from the JSON payload. The direct Functions endpoint appends the peer to XFF.
// Discard client-supplied prefixes, internal proxies and non-routable addresses.
const excluded = new BlockList();
for (const [address,bits] of [["0.0.0.0",8],["10.0.0.0",8],["100.64.0.0",10],["127.0.0.0",8],
  ["169.254.0.0",16],["172.16.0.0",12],["192.0.0.0",24],["192.0.2.0",24],["192.168.0.0",16],
  ["198.18.0.0",15],["198.51.100.0",24],["203.0.113.0",24],["224.0.0.0",3]])
  excluded.addSubnet(address,bits);
excluded.addSubnet("2001:db8::",32,"ipv6");

function placementIp(req) {
  const peer = req.get("x-forwarded-for")?.split(",").at(-1) || req.ip;
  const ip = String(peer || "").trim().replace(/^::ffff:/i,"");
  if (isIP(ip) === 4 && !excluded.check(ip)) return ip;
  if (/^[23]/.test(ip) && !ip.includes("%") && isIP(ip) === 6 && !excluded.check(ip,"ipv6")) return ip;
  return null;
}

// These short-lived documents stay outside player profiles, results, tickets and
// server snapshots. Consume them transactionally with the provisioning claim.
async function takePlacement(tx, root, players) {
  const refs = players.map(uid => root.collection("placement").doc(uid));
  const hints = await tx.getAll(...refs);
  const addresses = [];
  for (const hint of hints) {
    if (!hint.exists) continue;
    if (hint.get("expiresAt").toMillis() > Date.now()) addresses.push(hint.get("ip"));
    tx.delete(hint.ref);
  }
  return addresses;
}

async function cleanupPlacement(db) {
  const expired = await queue(db).collection("placement").where("expiresAt","<=",Timestamp.now()).limit(400).get();
  if (expired.empty) return;
  const batch = db.batch();
  // A new join must not lose its address to an older cleanup pass.
  for (const hint of expired.docs) batch.delete(hint.ref,{lastUpdateTime:hint.updateTime});
  try { await batch.commit(); } catch (e) { if (e.code !== 9) throw e; }
}

// Reserve the complete roster in the same transaction as the last join/start.
// Only the creation trigger can spend a server slot. Never return the roster or
// another player's admission credential to a caller.
async function allocate(tx, root, players, now, size, mode, {findMatch = false, cpuTrophies = null} = {}) {
  await tx.get(root);
  const servers = root.collection("servers");
  const active = await tx.get(servers.where("active", "==", true));
  // Keep duplicate reservations out while the server boots and clients connect.
  // The provider's longer cleanup deadline must not block another match.
  if (active.size >= 4 || active.docs.some(d => d.get("deadline") > now &&
      (d.get("state") !== "ready" || d.get("admitUntil") > now) &&
      d.get("players").some(uid => players.includes(uid)))) return null;
  const ref = servers.doc();
  tx.set(root, {lastSlot: ref.id}, {merge: true});
  const seats = players.map(() => randomBytes(24).toString("hex"));
  while (seats.length < size) seats.push("cpu");
  tx.create(ref, {...route, players, seats, mode,
    ...(cpuTrophies !== null ? {rankedCpu:true, cpuTrophies, cpuName:randomInt(5000)} : {}),
    // Bind the source to this allocation, independent of later tickets or room expiry.
    ...(size === 2 && process.env.ASCENT_REWARDS === "1" ?
      {ascentKey: randomBytes(32).toString("hex"), ascentFindMatch: findMatch} : {}),
    match: ref.id, active: true, ready: false, state: "reserved", created: now, deadline: now + 180000});
  return ref.id;
}

async function assignment(tx, root, slot, uid, now) {
  const server = (await tx.get(root.collection("servers").doc(slot))).data();
  const seat = server?.players.indexOf(uid) ?? -1;
  if (seat < 0 || !compatible(server) || !server.active || server.deadline <= now ||
      ["failed","stopping","terminated"].includes(server.state)) return {status: "expired"};
  const info = {mode: server.mode ?? "dyson", size: server.seats.length, count: server.seats.length};
  if (server.rankedCpu === true) Object.assign(info,{rankedCpu:true,cpuName:server.cpuName});
  if (server.state !== "ready") return {...info, status: "starting"};
  return {...info, status: "paired", ...(server.ascentKey ? {ascentSlot:slot} : {}), host: server.host, port: server.port, seat: server.seats[seat]};
}

// A new player always gets a close search first, even when the other player
// has waited longer. Apply each participant's range to every pair in a team.
function trophyBand(waitMs) {
  return [100, 300, 800, 1600, 3000, 5000][Math.max(0, Math.min(5, Math.floor(waitMs / 15000)))];
}

function chooseRoster(own, candidates, size, now) {
  const distance = p => Math.abs(p.trophies - own.trophies);
  const range = p => trophyBand(now - (p.deadline - searchTime));
  const roster = [own];
  candidates.sort((a,b) => distance(a) - distance(b) || a.deadline - b.deadline || a.id.localeCompare(b.id));
  for (const next of candidates) {
    if (roster.every(p => Math.abs(p.trophies - next.trophies) <= Math.min(range(next), range(p))))
      roster.push(next);
    if (roster.length === size) break;
  }
  // Signed seats alternate Cyan/Orange. Put the two extremes against the
  // middle pair, giving the smallest possible team-total gap for four humans.
  if (size === 4 && roster.length === 4) {
    roster.sort((a,b) => a.trophies - b.trophies);
    [roster[2], roster[3]] = [roster[3], roster[2]];
  }
  if (size === 2) roster.reverse();
  return roster;
}

async function search(tx, root, uid, body, now) {
  const {size, attempt, action, mode} = body;
  const prefix = mode === "rift" ? "riftTickets" : "tickets";
  const tickets = root.collection(prefix + size);
  const ref = tickets.doc(uid);
  const ticket = (await tx.get(ref)).data();
  const same = ticket?.attempt === attempt;
  if (same && ticket.slot) return assignment(tx, root, ticket.slot, uid, now);
  if (!same && ticket?.slot && action === "join") {
    const slot = (await tx.get(root.collection("servers").doc(ticket.slot))).data();
    if (slot?.active && slot.deadline > now && (slot.state !== "ready" || slot.admitUntil > now))
      return {status: "busy"};
  }
  if (!same && action !== "join") return {status: "expired"};
  if (same && ticket.status !== "waiting") return {status: ticket.status};
  const deadline = same ? ticket.deadline : now + searchTime;
  const base = {mode, attempt, deadline, expiresAt: expiry(now)};
  if (action === "cancel" || action === "timeout" || now >= deadline) {
    const status = action === "cancel" ? "cancelled" : "timeout";
    tx.set(ref, {...base, status});
    return {status};
  }
  if (!same) {
    if (ticket?.leaseUntil > now) return {status: "busy"};
    const others = ["tickets2","tickets4","riftTickets2","riftTickets4"]
      .filter(name => name !== tickets.id).map(name => root.collection(name).doc(uid));
    if ((await tx.getAll(...others)).some(d => d.get("leaseUntil") > now)) return {status: "busy"};
  }
  // Snapshot once per live attempt. Neither client rank nor client time is trusted.
  const source = same && Number.isSafeInteger(ticket.trophies) ? ticket.trophies :
    (await tx.get(root.firestore.collection("ascentPlayers").doc(uid))).get("trophies");
  const trophies = Number.isSafeInteger(source) ? Math.max(0, Math.min(source, 50000)) : 0;
  const candidates = await tx.get(tickets.where("leaseUntil", ">", now).limit(48));
  const available = candidates.docs.filter(d => d.id !== uid && d.get("deadline") > now &&
    d.get("status") === "waiting" && Number.isSafeInteger(d.get("trophies")))
    .map(d => ({id:d.id, deadline:d.get("deadline"), trophies:d.get("trophies"), doc:d}));
  const roster = chooseRoster({id:uid, deadline, trophies}, available, size, now);
  const peers = roster.filter(p => p.doc).map(p => p.doc);
  const oldest = Math.min(...roster.map(p => p.deadline)) - searchTime;
  // Always prefer a compatible human. Only a live, server-timed public ticket
  // can fill a duel with a ranked CPU. Older clients keep the local timeout.
  const rankedCpu = size === 2 && roster.length === 1 && same && ticket.leaseUntil > now &&
    body.rankedCpu === true && process.env.ASCENT_REWARDS === "1" && now - oldest >= teamFillTime;
  if (roster.length === size || (size === 4 && now - oldest >= teamFillTime) || rankedCpu) {
    const slot = await allocate(tx, root, roster.map(p => p.id), now, size, mode,
      {findMatch: true, cpuTrophies: rankedCpu ? trophies : null});
    if (slot) {
      for (const peer of peers) tx.set(peer.ref, {mode, attempt: peer.get("attempt"), status: "starting", slot, expiresAt: expiry(now)});
      tx.set(ref, {...base, status: "starting", slot});
      return {status: "starting", mode, size, count: size, ...(rankedCpu ? {rankedCpu:true} : {})};
    }
  }
  tx.set(ref, {...base, trophies, status: "waiting", leaseUntil: Math.min(now + lease, deadline)});
  return {status: "waiting", mode, size, count: peers.length + 1};
}

async function privateRoom(tx, root, uid, body, now) {
  const {action, attempt} = body;
  const creating = action === "host";
  const rooms = root.collection("rooms");
  const receipt = root.collection("hosts").doc(uid);
  const previous = creating && (await tx.get(receipt)).data();
  const retry = previous && previous.attempt === attempt;
  const code = creating ? (retry ? previous.code : String(randomInt(10000)).padStart(4, "0")) : body.code;
  const ref = rooms.doc(code);
  let room = (await tx.get(ref)).data();
  if (creating && !retry) {
    if (room && room.deadline > now) return {status: "collision"};
    room = {owner: uid, mode: body.mode, size: body.size, members: [], deadline: now + roomTime, expiresAt: expiry(now)};
    tx.set(receipt, {attempt, code, expiresAt: expiry(now)});
  } else if (!room || room.deadline <= now) return {status: "expired"};
  if (retry && room.owner !== uid) return {status: "expired"};
  if (room.slot) return assignment(tx, root, room.slot, uid, now);
  const host = room.owner === uid;
  room.members = room.members.filter(m => m.until > now);
  if (!creating && !room.members.some(m => m.uid === room.owner)) return {status: "expired"};
  let member = room.members.find(m => m.uid === uid);
  if (action === "leave") {
    if (member?.attempt === attempt) {
      if (host) tx.delete(ref);
      else {
        const members = room.members.filter(m => m.uid !== uid);
        tx.update(ref, {members, memberUids: members.map(m => m.uid)});
      }
    }
    return {status: "left"};
  }
  if (!member) {
    if (!creating && action !== "enter") return {status: "expired"};
    if (room.members.length >= room.size) return {status: "full"};
    member = {uid, attempt};
    room.members.push(member);
  }
  if (member.attempt !== attempt) return {status: "busy"};
  member.until = now + lease;
  const info = {code, mode: room.mode ?? "dyson", size: room.size, count: room.members.length};
  if (room.size === 2 && info.count === 2 && process.env.ASCENT_REWARDS === "1") {
    const day = new Date(now).toISOString().slice(0,10);
    const ref = require("./ascent").pair(root.firestore,room.members.map(m => m.uid),day);
    info.pairLeft = 10-((await tx.get(ref)).get("count") || 0);
  }
  if (action === "start") {
    if (!host) return {status: "forbidden"};
    if (info.count === room.size) {
      const slot = await allocate(tx, root, room.members.map(m => m.uid), now, room.size, info.mode);
      if (!slot) return {...info, status: "busy"};
      room.slot = slot;
      room.deadline = now + roomTime;
    }
  }
  room.memberUids = room.members.map(m => m.uid);
  tx.set(ref, room);
  return {...info, status: room.slot ? "starting" : "waiting"};
}

async function update(db, uid, body, clock = Date.now, ip = null) {
  if (!compatible(body)) return {status: "incompatible"};
  body = {mode: "dyson", ...body};
  if (!["dyson", "rift"].includes(body.mode)) return {status: "invalid"};
  const {attempt, action, size, code} = body;
  if (typeof attempt !== "string" || !/^[a-f0-9]{32}$/.test(attempt) || ![2,4].includes(size)) return {status: "invalid"};
  const publicSearch = ["join", "poll", "cancel", "timeout"].includes(action);
  if (!publicSearch && (action !== "host" &&
      (!["enter","room","start","leave"].includes(action) || typeof code !== "string" || !/^\d{4}$/.test(code))))
    return {status: "invalid"};
  const root = queue(db);
  return db.runTransaction(async tx => {
    const now = clock();
    const result = await (publicSearch ? search : privateRoom)(tx, root, uid, body, now);
    const hint = root.collection("placement").doc(uid);
    if (["join","host","enter"].includes(action) && ["waiting","starting"].includes(result.status)) {
      // Write once on entry, never on every heartbeat.
      if (ip) tx.set(hint,{ip,expiresAt:Timestamp.fromMillis(now + (publicSearch ? searchTime : roomTime) + 30000)});
      else tx.delete(hint);
    } else if (["timeout","cancelled","left"].includes(result.status)) tx.delete(hint);
    return result;
  });
}

module.exports = {route, compatible, update, queue, trophyBand, chooseRoster, placementIp, takePlacement, cleanupPlacement};
