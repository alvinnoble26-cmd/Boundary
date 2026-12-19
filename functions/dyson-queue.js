"use strict";

const {Timestamp} = require("firebase-admin/firestore");
const {createHash} = require("node:crypto");

const {route, compatible, reserve} = require("./coliseum-routing");
const {protocol} = route;
const timeoutMs = 120000;
const leaseMs = 15000;

// Only the v22 provisioner may register a ready endpoint.
// Pairing consumes a server atomically. An occupied address is never reassigned by a timer.
async function updateTicket(db, uid, attempt, action, clock = Date.now) {
  const queue = db.collection("coliseumQueues").doc(protocol);
  const tickets = queue.collection("tickets");
  const key = createHash("sha256").update(uid + "/" + attempt).digest("hex");
  const ticket = tickets.doc(key);
  const owner = queue.collection("players").doc(uid);
  return db.runTransaction(async tx => {
    const now = clock();
    const [own, current] = await Promise.all([tx.get(ticket), tx.get(owner)]);
    const prev = own.data();
    const active = current.data();
    const expiresAt = Timestamp.fromMillis(now + 3600000);
    const waiting = {status: "waiting"};
    const end = status => {
      tx.set(ticket, {uid, status, expiresAt});
      if (active?.key === key) tx.delete(owner);
      return {status};
    };
    if (prev && prev.status !== "waiting") {
      if (prev.status === "paired" && (!compatible(prev) || prev.deadline <= now)) return {status: "expired"};
      if (prev.status === "paired") return {status: "paired", host: prev.host, port: prev.port, match: prev.match};
      return {status: prev.status};
    }
    if (action === "cancel") return end("cancelled");
    if (action === "timeout" || (prev && now >= prev.deadline)) return end("timeout");
    if (!prev && action !== "join") return {status: "expired"};
    if (active && active.key !== key && active.until > now) return {status: "busy"};
    const deadline = prev?.deadline ?? now + timeoutMs;
    const ready = await tx.get(queue.collection("servers").where("ready", "==", true).limit(1));
    const candidates = await tx.get(tickets.where("leaseUntil", ">", now).limit(8));
    const peer = candidates?.docs.find(doc => doc.id !== key && doc.get("uid") !== uid &&
      doc.get("status") === "waiting" && doc.get("deadline") > now);
    if (peer && ready.empty) await reserve(db, tx, uid);
    if (!peer || ready.empty) {
      tx.set(ticket, {uid, status: "waiting", deadline, leaseUntil: Math.min(now + leaseMs, deadline), expiresAt});
      tx.set(owner, {key, until: Math.min(now + leaseMs, deadline), expiresAt});
      return waiting;
    }
    const server = ready.docs[0];
    if (!compatible(server.data()) || server.get("deadline") <= now || server.get("idleUntil") <= now)
      return waiting;
    const match = queue.collection("matches").doc();
    const assignment = {status: "paired", host: server.get("host"), port: server.get("port"), match: match.id};
    if (!assignment.host || !Number.isInteger(assignment.port) || assignment.port < 1 || assignment.port > 65535)
      throw new Error("Invalid dedicated server registration");
    tx.update(server.ref, {ready: false, match: match.id});
    tx.set(ticket, {...route, ...assignment, deadline: server.get("deadline"), uid, expiresAt});
    tx.set(peer.ref, {...route, ...assignment, deadline: server.get("deadline"), uid: peer.get("uid"), expiresAt});
    tx.set(match, {players: [uid, peer.get("uid")], server: server.id, expiresAt});
    tx.set(owner, {key, until: now + leaseMs, expiresAt});
    tx.set(queue.collection("players").doc(peer.get("uid")), {key: peer.id, until: now + leaseMs, expiresAt});
    return assignment;
  });
}

module.exports = {protocol, timeoutMs, updateTicket};
