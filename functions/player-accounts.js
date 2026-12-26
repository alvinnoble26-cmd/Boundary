"use strict";

const {FieldValue} = require("firebase-admin/firestore");
const terms = "accounts-v1";
const profile = (db, uid) => db.collection("gameAccounts").doc(uid);
const handle = (db, name) => db.collection("gameNames").doc(name.toLowerCase());
const blocked = (db, uid, other) => profile(db, uid).collection("blocked").doc(other);

function allowed(name) {
  if (typeof name !== "string" || !/^[A-Za-z][A-Za-z0-9_]{2,15}$/.test(name)) return false;
  const canonical = name.toLowerCase().replace(/_/g, "").replace(/[013457]/g,
      c => ({"0":"o","1":"i","3":"e","4":"a","5":"s","7":"t"})[c]);
  return !/admin|moderator|official|support|entropyzero|firebase|appleid|fuck|shit|bitch|cunt|nigg|fagg|nazi|hitler|porn|rape|killyourself|^guest$|^cpu$/.test(canonical);
}

// Both collections are private to Admin SDK. Never reserve names with a client write.
async function claim(db, uid, name) {
  if (!allowed(name)) return {error:"invalidName"};
  return db.runTransaction(async tx => {
    const account = profile(db, uid);
    const reservation = handle(db, name);
    const [current, owner] = await tx.getAll(account, reservation);
    if (current.get("deleting")) return {error:"deleting"};
    if (current.get("name")) return {name:current.get("name")};
    if (owner.exists) return {error:"taken"};
    tx.create(reservation, {uid});
    tx.set(account, {name, terms, acceptedAt:FieldValue.serverTimestamp()}, {merge:true});
    return {name};
  });
}

async function roster(db, uid, body) {
  // Only disclose display names to participants. Never expose UIDs or other seats.
  if (/^[0-9]{4}$/.test(body.lobby || "")) {
    const room = (await db.collection("coliseumLobbies117").doc(body.lobby).get()).data();
    if (!room || !room.expiresAt || room.expiresAt.toMillis() <= Date.now()) return [];
    const members = [room.hostUid, room.joinerUid].filter(Boolean);
    return members.includes(uid) ? members : [];
  }
  if (!/^[a-f0-9]{48}$/.test(body.seat || "")) return [];
  const servers = db.collection("coliseumQueues").doc("coliseum-teams-1").collection("servers");
  const slots = await servers.where("players","array-contains",uid).get();
  for (const slot of slots.docs) {
    const data = slot.data();
    if (data.active && data.state === "ready" && data.deadline > Date.now() &&
        data.seats[data.players.indexOf(uid)] === body.seat) return data.players;
  }
  return [];
}

async function players(db, uid, body) {
  const ids = await roster(db, uid, body);
  const names = [];
  for (const [index, other] of ids.entries()) {
    if (!other || other === uid) continue;
    const [account, hidden, reverse] = await db.getAll(profile(db, other),
        blocked(db, uid, other), blocked(db, other, uid));
    const name = account.get("name");
    if (!name || hidden.exists || reverse.exists || account.get("deleting")) continue;
    if (body.action === "report" && body.index === index && body.name === name) {
      const batch = db.batch();
      batch.set(blocked(db, uid, other), {hidden:true});
      batch.set(profile(db,other).collection("blockedBy").doc(uid), {hidden:true});
      batch.set(db.collection("nameReports").doc(other).collection("reports").doc(uid),
          {name, reportedAt:FieldValue.serverTimestamp()});
      await batch.commit();
      return {reported:true};
    }
    names.push({index,name});
  }
  return body.action === "report" ? {error:"notFound"} : {names};
}

async function account(db, auth, req, res) {
  res.set("Cache-Control", "no-store");
  if (req.method !== "POST") return res.status(405).json({error:"post"});
  let user;
  try { user = await auth.verifyIdToken(/^Bearer (.+)$/.exec(req.get("authorization") || "")?.[1], true); }
  catch { return res.status(401).json({error:"auth"}); }
  const body = req.body || {};
  try {
    if (["players","report"].includes(body.action))
      return res.json(await players(db, user.uid, body));
    if (!["password","apple.com","google.com"].includes(user.firebase?.sign_in_provider) ||
        (user.firebase.sign_in_provider === "password" && !user.email_verified))
      return res.status(403).json({error:"verify"});
    if (body.action === "status") {
      const current = await profile(db,user.uid).get();
      return res.json(current.get("deleting") ? {error:"deleting"} : {name:current.get("name") || ""});
    }
    if (body.action !== "claim" || body.terms !== terms)
      return res.status(400).json({error:"terms"});
    return res.json(await claim(db,user.uid,body.name));
  } catch { return res.status(503).json({error:"retry"}); }
}

async function erase(db, uid) {
  const account = profile(db,uid);
  await db.runTransaction(async tx => {
    const current = await tx.get(account);
    const name = current.get("name");
    if (name) {
      const ref = handle(db,name);
      if ((await tx.get(ref)).get("uid") === uid) tx.delete(ref);
    }
    tx.set(account, {deleting:true});
  });
  const events = db.collection("matchStatEvents").where("uid","==",uid);
  for (;;) {
    const page = await events.limit(400).get();
    if (page.empty) break;
    const batch = db.batch();
    for (const doc of page.docs) batch.delete(doc.ref);
    await batch.commit();
  }
  for (const collection of ["lobbies","coliseumLobbies117"]) {
    for (const field of ["hostUid","joinerUid"]) {
      const matches = await db.collection(collection).where(field,"==",uid).get();
      for (const doc of matches.docs) await doc.ref.update({[field]:FieldValue.delete()},
          {lastUpdateTime:doc.updateTime});
    }
  }
  // Preserve the positions of other seats while dropping the deleted identity.
  const teams = db.doc("coliseumQueues/coliseum-teams-1");
  const legacy = db.doc("coliseumQueues/coliseum-dyson-1");
  for (const collection of ["tickets2","tickets4","riftTickets2","riftTickets4","hosts"])
    await teams.collection(collection).doc(uid).delete();
  await legacy.collection("players").doc(uid).delete();
  for (const ticket of (await legacy.collection("tickets").where("uid","==",uid).get()).docs)
    await ticket.ref.delete({lastUpdateTime:ticket.updateTime});
  for (const slot of (await legacy.collection("servers").where("uid","==",uid).get()).docs)
    await slot.ref.update({uid:FieldValue.delete()}, {lastUpdateTime:slot.updateTime});
  for (const collection of [teams.collection("servers"), legacy.collection("matches")]) {
    for (const slot of (await collection.where("players","array-contains",uid).get()).docs)
      await slot.ref.update({players:slot.get("players").map(id => id === uid ? null : id)},
          {lastUpdateTime:slot.updateTime});
  }
  for (const room of (await teams.collection("rooms").where("owner","==",uid).get()).docs)
    await room.ref.delete({lastUpdateTime:room.updateTime});
  const joined = await teams.collection("rooms").where("memberUids","array-contains",uid).get();
  for (const room of joined.docs) {
    const members = room.get("members").filter(m => m.uid !== uid);
    await room.ref.update({members, memberUids:members.map(m => m.uid)}, {lastUpdateTime:room.updateTime});
  }
  for (const block of (await account.collection("blocked").get()).docs) {
    await profile(db,block.id).collection("blockedBy").doc(uid).delete();
    await db.collection("nameReports").doc(block.id).collection("reports").doc(uid).delete();
    await block.ref.delete();
  }
  for (const block of (await account.collection("blockedBy").get()).docs) {
    await blocked(db,block.id,uid).delete();
    await block.ref.delete();
  }
  await db.recursiveDelete(db.collection("nameReports").doc(uid));
}
module.exports = {account, allowed, claim, erase, players};
