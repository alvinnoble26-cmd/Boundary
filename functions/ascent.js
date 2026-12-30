"use strict";

const {randomInt, randomUUID, createHash} = require("node:crypto");
const {road, shop, choices, skins, mastery, bundles, capsuleLevels} = require("./ascent.json");
const teams = require("./team-match");
// Apple IDs and existing reservation keys survive changes to the Shard payouts.
const packs = new Map([[500,500],[2600,2800],[5300,6000],[25000,32000]].map(
  ([key,amount]) => ["com.alvin.entropy.shards." + key,{key,amount}]));
const packAmounts = [...packs.values()].map(pack=>pack.amount);
const wallet = (db,uid) => db.collection("ascentPlayers").doc(uid);
const dayOf = ms => new Date(ms).toISOString().slice(0,10);
const pair = (db,players,day) => db.collection("ascentPairs").doc(day + "-" +
  createHash("sha256").update(JSON.stringify([...players].sort())).digest("hex"));
const inventory = [...road.filter(x => !["Shards","Capsule"].includes(x.name)), ...shop, ...choices, ...mastery];
function equippedLook(p) {
  const item = p?.equipped;
  return item && Array.isArray(p.owned) && p.owned.includes(item) &&
    inventory.some(x => x.id === item) ? item : "";
}
function slotFor(id) {
  if (id === "road-100" || id.startsWith("trail-")) return "trail";
  if (id === "road-150" || id.startsWith("emote-")) return "emote";
  if (id === "road-200" || id.startsWith("banner-")) return "banner";
  return "feature";
}
function loadout(p) {
  const slots = {feature:"",trail:"",emote:"",banner:""};
  for (const key of Object.keys(slots)) {
    const id = p?.[key];
    if (typeof id === "string" && id && slotFor(id) === key && Array.isArray(p.owned) &&
        p.owned.includes(id) && inventory.some(x=>x.id===id)) slots[key]=id;
  }
  const legacy = equippedLook(p);
  if (legacy) slots[slotFor(legacy)]=legacy;
  return slots;
}
const originals = skins.filter(x => x.amount > 0);
// A Shard price alone never makes a character eligible for a free capsule.
const capsuleSkins = originals.filter(x => x.id === "sun_ducker");
// Honor quotes from older clients, but never offer a top-up for retired suits.
const priced = [...shop,...originals];
const visibleStock = priced.filter(x=>!x.name.endsWith(" skin"));
const maxTrophies = road.at(-1).at;
const defaults = () => ({earned:0,paid:0,trophies:0,boxes:0,choices:0,owned:[],equipped:"",
  remaining:[5,3,1,1],lots:[],review:false,mastery:{dyson:0,rift:0,recovery:0}});
const fresh = () => ({...defaults(),token:randomUUID(),capsuleVersion:2});

// A partial server profile can predate the wallet. Fill absent fields once,
// preserving its verified balances, existing token, receipts and migration state.
function readWallet(doc) {
  if (!doc.exists) return {state:fresh(),changed:true};
  const state = doc.data();
  Object.assign(state,loadout(state));
  let changed = false;
  for (const [field,value] of Object.entries(defaults())) {
    if (state[field] != null) continue;
    state[field] = value;
    changed = true;
  }
  if (!state.token) {
    state.token = randomUUID();
    changed = true;
  }
  for (const {key} of mastery) if (state.mastery[key] == null) {
    state.mastery[key] = 0;
    changed = true;
  }
  return {state,changed};
}
function check(ok) { if (!ok) throw new Error("Invalid Ascent operation"); }

// A free capsule rolls once at settlement. Animation, acknowledgements and retries
// cannot alter the outcome. The skin roll is independent of the Shard tier.
function draw(p,random=randomInt,alreadyOwned=new Set(),id="",dots=1) {
  // The catalog row sets the minimum. A ticket can only upgrade the prize.
  const odds = capsuleLevels[dots-1].odds;
  let roll = random(100), tier = dots-1;
  while (roll >= odds[tier]) roll -= odds[tier++];
  const shards = capsuleLevels[tier].shards;
  let skin = "";
  if (random(100) === 0) {
    const pool = capsuleSkins.filter(x => !alreadyOwned.has(x.id) && !p.owned.includes(x.id));
    if (pool.length) {
      skin = pool[random(pool.length)].id;
      p.owned.push(skin);
    }
  }
  // Existing balances survive upgrades. Never promise more choices than remain.
  if (++p.boxes % 10 === 0 && p.choices < choices.filter(x => !p.owned.includes(x.id)).length)
    p.choices++;
  if (p.roadClaims && random(100)<10) {
    const pool = mastery.filter(x=>!p.owned.includes(x.id));
    if (pool.length) {
      const crest = pool[random(pool.length)].id;
      p.owned.push(crest);
      return {id,tier,shards,skin,crest};
    }
  }
  return {id,tier,shards,skin};
}

function remember(p,ids) {
  const cosmetics = ids.filter(id=>p.owned.includes(id));
  if (cosmetics.length) p.recent = [...new Set([...cosmetics,...(p.recent || [])])].slice(0,18);
}

function crossed(from,to) {
  let low=0,high=road.length;
  while(low<high) {
    const mid=(low+high)>>1;
    if(road[mid].at<=from) low=mid+1;
    else high=mid;
  }
  const rewards=[];
  while(low<road.length && road[low].at<=to) rewards.push(road[low++]);
  return rewards;
}

function award(p,won,round,random=randomInt,{mode,recovery,slot="",alreadyOwned,findMatch=true}={}) {
  const trophies = findMatch ? Math.max(0,Math.min(won ? 10 : 3,maxTrophies-p.trophies)) : 0;
  // Older builds still settle milestones until the account opts into manual claims.
  const nodes = p.roadClaims ? [] : crossed(p.trophies,p.trophies+trophies);
  const grants = nodes.map(x => x.id);
  const match = round <= 20 ? (won ? 9 : 5) : 0;
  const daily = round === 1 ? 20 : round === 2 ? 10 : 0;
  const milestones = 0; // Kept in match receipts for existing clients.
  const capsules = [];
  const priorChoices = p.choices;
  function capsule(dots=1,shardCap=Infinity) {
    const result = draw(p,random,alreadyOwned,slot+"-"+capsules.length,dots);
    result.shards = Math.min(result.shards,shardCap);
    capsules.push(result);
    if (result.skin) grants.push(result.skin);
    if (result.crest) grants.push(result.crest);
  }
  // Limit only the daily duel bonus. A Road drop in this same receipt pays in full.
  if (round === 3) capsule(1,100);
  for (const item of nodes) {
    if (item.name !== "Capsule" && !p.owned.includes(item.id)) p.owned.push(item.id);
    if (item.capsule) capsule(item.dots);
    if (item.skin && !p.owned.includes(item.skin)) {
      p.owned.push(item.skin);
      grants.push(item.skin);
    }
  }
  const contributions = [];
  if (mode && won) contributions.push(mode);
  if (mode === "dyson" && recovery) contributions.push("recovery");
  for (const key of contributions) {
    const reward = mastery.find(x => x.key === key);
    p.mastery[key] = Math.min(reward.amount,p.mastery[key]+1);
    if (!p.roadClaims && p.mastery[key] === reward.amount && !p.owned.includes(reward.id)) {
      p.owned.push(reward.id);
      grants.push(reward.id);
    }
  }
  remember(p,grants);
  const drops = capsules.map(x => x.shards);
  const shards = match + daily + milestones + drops.reduce((a,b) => a+b,0);
  p.trophies += trophies;
  p.earned += shards;
  return {trophies,won,match,daily,milestones,shards,drops,capsules,grants,
    choiceCredits:p.choices-priorChoices,masteryVersion:1,contributions};
}

const skinCollection = (db,uid) => db.collection("players").doc(uid).collection("skins");
async function readSkins(tx,db,uid) {
  const records = await tx.get(skinCollection(db,uid));
  return new Set(records.docs.filter(doc => doc.get("owned") === true &&
    skins.some(x => x.id === doc.id)).map(doc => doc.id));
}

function persistSkin(tx,db,uid,id,source,now) {
  // Merge to retain original StoreKit receipt data, even on a milestone unlock.
  tx.set(skinCollection(db,uid).doc(id),{owned:true,ascentOwned:true,ascentSource:source,
    ascentEarnedAt:now},{merge:true});
}

function enqueue(tx,ref,capsules,ended) {
  for (const c of capsules)
    tx.create(ref.collection("capsules").doc(c.id),{...c,ended});
}

// Version one had a single saved reveal. Preserve its credit and synthesize only
// the visual receipt. Previously crossed new random nodes are never rerolled.
function migrate(tx,db,ref,p,now) {
  if (p.capsuleVersion === 2) return [];
  if (p.trophies > maxTrophies) {
    p.trophyOverflow = p.trophies-maxTrophies;
    p.trophies = maxTrophies;
  }
  // The earlier road ended at 20k even though historical trophies kept growing.
  for (const node of crossed(20000,p.trophies))
    if (node.name !== "Capsule" && node.name !== "Shards" && !p.owned.includes(node.id))
      p.owned.push(node.id);
  for (const x of skins) if (x.at && x.at<=p.trophies && !p.owned.includes(x.id)) {
    p.owned.push(x.id);
    persistSkin(tx,db,ref.id,x.id,"road",now);
  }
  const prior = (p.reveal?.drops || []).map((shards,i) => ({
    id:p.reveal.slot+"-"+i,shards,tier:shards <= 10 ? 0 : shards <= 20 ? 1 : 2,skin:""
  }));
  enqueue(tx,ref,prior,0);
  p.capsuleVersion = 2;
  return prior;
}

// v23 runs one scored duel per allocation, including Play Again. Never read client result documents.
async function settle(db,body,key,now=Date.now()) {
  const {slot,side,ended,inputs,interrupted,recoveries=0} = body;
  check(Number.isInteger(recoveries) && recoveries >= 0 && recoveries <= 3);
  check(typeof slot === "string" && /^[A-Za-z0-9]{20}$/.test(slot) &&
    [1,-1].includes(side) && Number.isSafeInteger(ended) && typeof interrupted === "boolean" &&
    Number.isInteger(inputs) && inputs >= 0 && inputs <= 3 && typeof key === "string" && key.length === 64);
  const ref = teams.queue(db).collection("servers").doc(slot);
  return db.runTransaction(async tx => {
    const s = (await tx.get(ref)).data();
    check(teams.compatible(s) && s.match === slot && s.ascentKey === key && s.requestId &&
      Array.isArray(s.seats) && s.seats.length === 2 && Array.isArray(s.players) &&
      s.players.every(uid => typeof uid === "string" && uid && !uid.includes("/")) &&
      /^[a-f0-9]{48}$/.test(s.seats[0]) && ["dyson","rift"].includes(s.mode));
    // Trust only the allocator's signed-seat reservation. Neither a local
    // practice game nor a caller-supplied CPU identity can enter this path.
    // Only a server-created public search can advance the Road. A missing marker
    // is not proof of matchmaking, even when both seats and the result are valid.
    const findMatch = s.ascentFindMatch === true && !s.lobby && !s.room && !s.code;
    const rankedCpu = s.rankedCpu === true;
    if (rankedCpu) {
      check(s.players.length === 1 && s.players[0] !== "cpu" && s.seats[1] === "cpu" &&
        !s.lobby && !s.room && !s.code && Number.isInteger(s.cpuTrophies) &&
        s.cpuTrophies >= 0 && s.cpuTrophies <= maxTrophies && Number.isInteger(s.cpuName) &&
        s.cpuName >= 0 && s.cpuName < 5000 && recoveries <= 1);
    } else {
      check(s.players.length === 2 && s.players[0] !== s.players[1] &&
        s.seats[0] !== s.seats[1] && /^[a-f0-9]{48}$/.test(s.seats[1]));
    }
    if (s.ascentSettled) return {ok:true};
    check(s.active && s.state === "ready" && ended >= s.created && ended <= s.deadline &&
      ended <= now + 5000 && now-ended < 120000);
    const day = dayOf(ended);
    const counter = rankedCpu ? null : pair(db,s.players,day);
    const refs = s.players.map(uid => wallet(db,uid));
    const days = refs.map(r => r.collection("days").doc(day));
    const docs = await tx.getAll(...refs,...days,...(counter ? [counter] : []));
    const used = counter ? docs.at(-1).get("count") || 0 : 0;
    const reason = interrupted ? "Interrupted duel" :
      rankedCpu ? (inputs === 1 ? "" : "Player must participate") :
      inputs !== 3 ? "Both players must participate" : used >= 10 ? "Pair limit reached" : "";
    const players = refs.map((_,i) => readWallet(docs[i]).state);
    // Human and ranked CPU duels share the same per-player daily allowance.
    const rounds = refs.map((_,i) => (docs[refs.length+i].get("count") || 0)+1);
    // Only a free draw needs to look up the user's separately restored Apple inventory.
    const known = await Promise.all(players.map((p,i) =>
      !reason && (rounds[i]===3 ||
        (findMatch && crossed(p.trophies,p.trophies+10).some(x => x.name==="Capsule")))
        ? readSkins(tx,db,s.players[i]) : null));
    if (counter && !reason) tx.set(counter,{count:used+1});
    for (const [i,r] of refs.entries()) {
      const p = players[i];
      migrate(tx,db,r,p,now);
      const round = rounds[i];
      const delta = reason ? {trophies:0,shards:0,drops:[],grants:[]} :
        award(p,side === (i ? -1 : 1),round,randomInt,{mode:s.mode,slot,findMatch,
          recovery:!!(recoveries & (1 << i)),alreadyOwned:known[i] || new Set()});
      if (!reason) tx.set(days[i],{count:round});
      p.last = {slot,ended,reason,...delta,left:rankedCpu ? -1 : 10-used-(reason ? 0 : 1)};
      if (delta.drops.length) {
        p.reveal = {slot,drops:delta.drops,capsules:delta.capsules};
        enqueue(tx,r,delta.capsules,ended);
      }
      for (const grant of delta.grants) {
        const skin = skins.find(x => x.id === grant);
        if (skin) persistSkin(tx,db,r.id,grant,skin.at ? "road" : "capsule",ended);
        if (mastery.some(x => x.id === grant))
          tx.create(r.collection("unlocks").doc(grant),{version:1,slot,ended});
      }
      tx.set(r,p);
      tx.create(r.collection("ledger").doc(slot),{...p.last,version:1,day,mode:s.mode,source:"duel",ascentFindMatch:findMatch});
    }
    tx.update(ref,{ascentSettled:true});
    return {ok:true};
  });
}

function allowed(p,amount,known=new Set(),now=Date.now()) {
  // Count simultaneous purchase requests from other devices against available
  // inventory. A cancelled store sheet must not block the player indefinitely.
  let reserved = 0;
  for (const pack of packs.values()) {
    const intent = p.intents?.[pack.key];
    if (intent?.holdUntil > now) reserved += pack.amount * intent.held;
  }
  const need = visibleStock.reduce((n,x) => n+(p.owned.includes(x.id) || known.has(x.id) || (x.at && p.trophies>=x.at) ? 0 : x.amount),0)
    -p.earned-p.paid-reserved;
  return !p.review && need > 0 && amount-need <= 499;
}
// One transaction owns the milestone, its optional capsule and all associated grants.
// The server derives every amount and tier from the catalog. The receipt survives retries.
function claimRoad(tx,db,ref,p,id,known) {
  const goal = mastery.find(x=>x.id===id);
  const node = goal || road.find(x=>x.id===id);
  check(node && p.roadClaims && (goal ? p.mastery[goal.key]>=goal.amount : p.trophies>=node.at));
  const claims = goal ? (p.goalClaims ??= []) : p.roadClaims;
  if (claims.includes(id)) return;
  const before = p.choices;
  const time = Date.now();
  const grants = [];
  function give(key,source) {
    if (!key || p.owned.includes(key)) return;
    p.owned.push(key);
    grants.push(key);
    if (source) persistSkin(tx,db,ref.id,key,source,time);
  }
  if (!goal && node.name !== "Capsule") give(id);
  give(node.skin,"road");
  give(node.crest);
  const drop = goal || node.capsule ? draw(p,randomInt,known,id,node.dots) : null;
  if (drop) {
    (p.roadReveals ??= []).push(drop);
    if (drop.crest) grants.push(drop.crest);
    if (drop.skin) {
      persistSkin(tx,db,ref.id,drop.skin,"capsule",time);
      grants.push(drop.skin);
    }
  }
  const earned = drop?.shards || 0;
  p.earned += earned;
  claims.push(id);
  remember(p,grants);
  tx.create(ref.collection("ledger").doc(id),{version:1,source:goal ? "goal" : "road",id,time,earned,
    grants,drop,choiceCredits:p.choices-before});
}

async function account(db,uid,b,linked=false,sales=false,sandbox=false) {
  const ref = wallet(db,uid);
  // Pin the request to a server day, including transaction retries at midnight.
  const now = Date.now();
  const day = dayOf(now);
  const giftId = "DailyCapsule"+day.replaceAll("-","")+"-0";
  const giftRef = ref.collection("ledger").doc(giftId);
  return db.runTransaction(async tx => {
    const [doc,daily,gift] = await tx.getAll(ref,ref.collection("days").doc(day),
      ...(b.manualRoad===true ? [giftRef] : []));
    const {state:p,changed} = readWallet(doc);
    if (sandbox) sales = sales && p.sandboxTester===true && b.manualRoad===true;
    let receipt = p.last;
    if (b.slot && /^[A-Za-z0-9]{20}$/.test(b.slot))
      receipt = (await tx.get(ref.collection("ledger").doc(b.slot))).data();
    const inbox = ref.collection("capsules");
    const [known,unopened] = await Promise.all([readSkins(tx,db,uid),
      tx.get(inbox.orderBy("ended").limit(25))]);
    // Even a player with a large backlog can open the current match's capsule
    // directly from the result card. Never resurrect an acknowledged receipt.
    const recent = unopened.size>24 && receipt?.capsules?.length ?
      (await tx.getAll(...receipt.capsules.map(c=>inbox.doc(c.id)))).filter(d=>d.exists) : [];
    // A full 24-card inbox must still provide direct access to today's opening.
    const savedGift = gift?.exists && unopened.size>24 ? (await tx.get(inbox.doc(giftId))).data() : null;
    const upgrading = p.capsuleVersion !== 2;
    // Only earned ownership is persisted in the wallet. Apple-only rights come
    // from the separate inventory and must never be converted into free grants.
    for (const skin of originals)
      if (p.owned.includes(skin.id) && !known.has(skin.id))
        persistSkin(tx,db,uid,skin.id,"ascent",Date.now());
    const pending = [...migrate(tx,db,ref,p,Date.now()),...unopened.docs.map(d => d.data())];
    if (recent.length) {
      const ids = new Set(recent.map(d=>d.id));
      const normal = pending.filter(c => !ids.has(c.id));
      // Reserve space for both a road and a daily capsule from the same match.
      normal.splice(24-recent.length,0,...recent.map(d=>d.data()));
      pending.splice(0,pending.length,...normal);
    }
    // No old client can mint a second copy by switching the flag off again.
    const adopt = b.manualRoad===true && !p.roadClaims;
    if (adopt) p.roadClaims = crossed(0,p.trophies).map(x=>x.id);
    let dailyAmount = gift?.get("earned") || 0;
    let currentGift = savedGift || pending.find(c=>c.id===giftId);
    if (b.action === "collect" && b.id===giftId) {
      check(b.manualRoad===true && b.version===1);
      if (!gift.exists) {
        dailyAmount = 10+randomInt(31);
        currentGift = {id:giftId,tier:0,shards:dailyAmount,skin:""};
        p.earned += dailyAmount;
        tx.create(giftRef,{version:1,source:"daily",id:giftId,time:now,earned:dailyAmount});
        enqueue(tx,ref,[currentGift],now);
      }
    } else if (b.action === "collect") {
      check(b.manualRoad===true);
      claimRoad(tx,db,ref,p,b.id,known);
    } else if (b.action === "opened" && (road.some(x=>x.capsule && x.id===b.id) || mastery.some(x=>x.id===b.id))) {
      check(p.roadClaims?.includes(b.id) || p.goalClaims?.includes(b.id));
      p.roadReveals = (p.roadReveals || []).filter(c=>c.id!==b.id);
      tx.set(ref,p);
    } else if (b.action === "opened") {
      check(typeof b.id === "string" && /^[A-Za-z0-9]{20}-[0-9]+$/.test(b.id));
      tx.delete(inbox.doc(b.id));
    } else if (b.action === "buy" || b.action === "choose" || b.action === "bundle") {
      const free = b.action === "choose";
      const group = b.action === "bundle";
      const keys = group ? bundles.find(x=>x.id===b.id)?.items : [b.id];
      check(keys && b.version===1);
      const items = keys.map(key=>(free ? choices : priced).find(x=>x.id===key));
      check(items.every(Boolean));
      const cart = items.filter(x=>!p.owned.includes(x.id) && !known.has(x.id));
      const cost = cart.reduce((sum,x)=>sum+x.amount,0);
      // Earlier clients still quote 15,000. Only the server catalog determines the debit.
      const oldSkinQuote = b.action==="buy" && (b.id==="nova" || b.id==="ember") &&
        b.price===15000 && items[0].amount===1000;
      check(group ? !cart.length || cost===b.price : items[0].amount===b.price || oldSkinQuote);
      check(!cart.length || (free ? p.choices>0 : p.earned+p.paid>=cost));
      for (const item of cart) {
        check(!item.at || p.trophies<item.at);
        if (free) p.choices--;
        const earned = Math.min(p.earned,item.amount);
        const paid = item.amount-earned;
        p.earned -= earned;
        p.paid -= paid;
        let rest = paid;
        const lots = [];
        for (const lot of p.lots) {
          const used = Math.min(rest,lot.left);
          if (used) lots.push({id:lot.id,used});
          lot.left -= used;
          rest -= used;
        }
        check(!rest);
        p.lots = p.lots.filter(x => x.left);
        p.owned.push(item.id);
        if (originals.includes(item)) persistSkin(tx,db,uid,item.id,"shards",Date.now());
        tx.create(ref.collection("ledger").doc("item-"+item.id),
          {version:1,source:group?"buy":b.action,id:item.id,earned:-earned,paid:-paid,lots,time:Date.now()});
      }
      remember(p,cart.map(x=>x.id));
    } else if (b.action === "equip" || b.action === "unequip") {
      const clear = b.action === "unequip" || b.id === "";
      const id = b.action === "equip" && b.id === "" ? p.equipped : b.id;
      check(typeof id === "string" && (!id || (p.owned.includes(id) && inventory.some(x=>x.id===id))));
      if (id) {
        const slot = slotFor(id);
        if (!clear) p.equipped = p[slot] = id;
        else if (p[slot] === id) {
          p[slot] = "";
          if (p.equipped === id) p.equipped = p.feature || p.banner || p.emote || p.trail || "";
        }
      }
    } else if (b.action === "intent") {
      const pack = packs.get(b.id);
      check(sales && linked && pack && allowed(p,pack.amount,known));
      // A pending Ask to Buy can finish after another pack has already been requested.
      p.intents ??= {};
      const request = p.intents[pack.key] ??= {created:Date.now(),count:0};
      request.count++;
      const now = Date.now();
      request.held = (request.holdUntil > now ? request.held : 0)+1;
      request.holdUntil = now+120000;
    } else check(b.action === "read");
    if (adopt || changed || upgrading || (b.action !== "read" && b.action !== "opened")) tx.set(ref,p);
    const {lots,intents,last,sandboxTester,...view} = p;
    view.owned = [...new Set([...p.owned,...known])];
    if (gift) {
      view.dailyGift = {id:giftId,amount:dailyAmount,secondsLeft:86400-Math.floor(now/1000)%86400};
      if (currentGift && !pending.slice(0,24).some(c=>c.id===giftId))
        pending.splice(23,0,currentGift);
    }
    view.pending = pending.filter(c => b.action !== "opened" || c.id !== b.id).slice(0,24);
    return {...view,bundleVersion:1,manualRoad:!!p.roadClaims,sandboxStore:sandbox && sales,last:receipt || null,daily:daily.get("count") || 0,
      packAmounts,offers:sales && linked ? [...packs].filter(([,pack]) => allowed(p,pack.amount,known)).map(([id]) => id) : []};
  });
}

// Caller supplies only a verified Apple transaction. Refunds refer to the original lot.
async function apple(db,uid,t,environment,allowReview=false) {
  const pack = packs.get(t.productId);
  // During App Review, only a server-designated test profile may settle a
  // sandbox transaction on the production service. Clients cannot set this flag.
  const review = allowReview && environment === "Production" && t.environment === "Sandbox";
  check(pack && t.bundleId === "com.alvin.entropy" && (t.environment === environment || review) &&
    t.type === "Consumable" && t.quantity === 1 && /^\d+$/.test(t.transactionId) && t.appAccountToken);
  const order = db.collection("ascentOrders").doc(t.transactionId);
  return db.runTransaction(async tx => {
    const old = (await tx.get(order)).data();
    if (old) check(old.uid === uid && old.product === t.productId &&
      (old.environment || "Sandbox") === t.environment);
    const r = wallet(db,uid);
    const p = (await tx.get(r)).data();
    check(p && p.token === t.appAccountToken.toLowerCase());
    if (review) check(p.sandboxTester === true || (old && t.revocationDate));
    if (old?.reversed || (old && !t.revocationDate)) return {ok:true};
    const entry = {uid,product:t.productId,environment:t.environment,version:1,time:Date.now(),reversed:!!t.revocationDate};
    if (t.revocationDate) {
      const left = p.lots.find(x => x.id === t.transactionId)?.left || 0;
      p.lots = p.lots.filter(x => x.id !== t.transactionId);
      p.paid -= left;
      if (old && left < old.paid) p.review = true;
      entry.paid = -left;
    } else {
      const {key,amount} = pack;
      const request = p.intents?.[key];
      check(request?.count > 0 && t.purchaseDate >= request.created-60000);
      if (request.held > 0) request.held--;
      if (--request.count === 0) delete p.intents[key];
      p.paid += amount;
      p.lots.push({id:t.transactionId,left:amount});
      entry.paid = amount;
    }
    tx.set(order,entry);
    tx.create(r.collection("ledger").doc((entry.reversed?"refund-":"apple-")+order.id),entry);
    tx.set(r,p);
    return {ok:true};
  });
}
module.exports = {settle,account,apple,award,draw,fresh,pair,allowed,equippedLook,loadout};
