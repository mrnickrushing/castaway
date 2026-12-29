// Last Tide play statistics: the game POSTs a JSON array of events to /v1/events (Game/App/Telemetry.cs); they're
// checked and stored in D1 (schema.sql). Nothing can be read back over HTTP: queries run with
// `wrangler d1 execute lasttide-stats --remote` (see README.md). No IPs or other request details are stored. A daily
// cron removes events older than a year.

// Delete account (Hud.Help): two more routes, both POST with a small JSON body.
//   /v1/account/erase  {"clientUser": "<hashed install id>"}  every event from that install is deleted now
//   /v1/account/apple  {"code": "<Sign in with Apple authorization code>"}  Apple is told to drop the game from the
//                      player's Apple ID. Needs the secrets APPLE_SIGNIN_TEAM, APPLE_SIGNIN_KEY_ID, APPLE_SIGNIN_P8
//                      (a Sign in with Apple key covering com.rushingtech.lasttide); answers "unavailable" without.
//   /v1/account/apple-web {"refresh": "<refresh token>"}  the same for a sign-in made on Android (below).
//
// Sign in with Apple on Android goes through Apple's web page for the Services ID com.rushingtech.lasttide.signin:
//   /v1/account/bottle   Apple form_posts its answer here. The token is checked (signature, issuer, audience, expiry),
//                        the code traded for a refresh token, and both held ten minutes under the state, then the
//                        browser is sent back to lasttide://bottle?state=...
//   /v1/account/uncork   {"key": "<43 characters>"}  the phone that asked: state = SHA-256(key), nonce =
//                        SHA-256("nonce:" + key). Answers {token, given, refresh} or 404 while nothing has washed up.
const MAX_BODY = 64 * 1024, MAX_EVENTS = 50, MAX_KEYS = 40, MAX_STR = 160;
const NAME = /^[A-Za-z][A-Za-z0-9._-]{0,63}$/;
const HEX64 = /^[0-9a-f]{64}$/;
const APPLE = "https://appleid.apple.com", APP = "com.rushingtech.lasttide", WEB = "com.rushingtech.lasttide.signin";
const SHORE = "https://lasttide-stats.mrnickrushing.workers.dev/v1/account/bottle";
const KEY43 = /^[A-Za-z0-9_-]{43}$/, ADRIFT = 600;

// All the games' servers share one Cloudflare account and its free daily allowance of database writes, so each game
// files at most a day's share (many times what its players send). Rows are numbered in the order they arrive: there is
// room while the last DAY_SHARE numbers reach back before today. Each insert checks it, so posts that overlap can't slip
// past. What doesn't fit is dropped with a 200: the game resends a refused batch at once, for as long as it is refused.
const DAY_SHARE = 3000;
const ROOM = `WHERE COALESCE((SELECT MAX(id) FROM events), 0) < ${DAY_SHARE} ` +
  `OR (SELECT received FROM events WHERE id > (SELECT MAX(id) FROM events) - ${DAY_SHARE} ORDER BY id LIMIT 1) < ?`;

// Posts from one address: 30 a minute (GATE in wrangler.toml). The address is only counted inside Cloudflare's limiter
// for that minute; it is not stored.
const busy = async (req, env) => req.method === "POST" && env.GATE
  && !(await env.GATE.limit({ key: req.headers.get("cf-connecting-ip") || "" })).success;

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    if (url.pathname === "/v1/health") return new Response("ok");
    if (await busy(req, env)) return url.pathname === "/v1/events" ? new Response("0") : new Response("slow down", { status: 429 });
    if (url.pathname === "/v1/account/bottle") return bottle(req, env);
    if (url.pathname.startsWith("/v1/account/")) return account(url.pathname.slice(12), req, env);
    if (url.pathname !== "/v1/events") return new Response("not found", { status: 404 });
    if (req.method !== "POST") return new Response("POST only", { status: 405 });

    const text = await req.text();
    if (text.length > MAX_BODY) return new Response("too large", { status: 413 });
    let events;
    try { events = JSON.parse(text); } catch { return new Response("bad json", { status: 400 }); }
    if (!Array.isArray(events) || events.length === 0 || events.length > MAX_EVENTS) return new Response("expected 1-50 events", { status: 422 });

    const now = new Date().toISOString();
    const rows = [];
    for (const e of events) {
      const r = check(e);
      if (typeof r === "string") return new Response(r, { status: 422 });   // all or nothing, like the game expects
      rows.push(r);
    }
    const stmt = env.DB.prepare(
      "INSERT INTO events (received, sent, user, session, type, test, value, step, step_index, level, location, day, minutes, version, platform, model, payload) " +
      "SELECT ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ? " + ROOM);
    await env.DB.batch(rows.map(r => stmt.bind(now, r.sent, r.user, r.session, r.type, r.test, r.value,
      r.p["Game.step"] ?? null, int(r.p["Game.stepIndex"]), int(r.p["Game.level"]), r.p["Game.location"] ?? null,
      int(r.p["Game.day"]), int(r.p["Game.minutesPlayed"]), r.p["App.version"] ?? null,
      r.p["Device.platform"] ?? null, r.p["Device.model"] ?? null, JSON.stringify(r.p), now.slice(0, 10))));
    return new Response(String(rows.length));
  },

  async scheduled(_event, env) {
    await env.DB.prepare("DELETE FROM events WHERE received < ?").bind(new Date(Date.now() - 365 * 86400e3).toISOString()).run();
    await sweep(env);
  },
};

function check(e) {
  if (!e || typeof e !== "object" || Array.isArray(e)) return "event is not an object";
  if (typeof e.type !== "string" || !NAME.test(e.type)) return "bad type";
  if (typeof e.clientUser !== "string" || !HEX64.test(e.clientUser)) return "bad clientUser";
  const p = e.payload ?? {};
  if (typeof p !== "object" || Array.isArray(p)) return "bad payload";
  const keys = Object.keys(p);
  if (keys.length > MAX_KEYS) return "too many payload keys";
  const clean = {};
  for (const k of keys) {
    const v = p[k];
    if (!NAME.test(k)) return "bad payload key";
    if (typeof v !== "string" && typeof v !== "number" && typeof v !== "boolean") return "payload values are strings, numbers or booleans";
    clean[k] = typeof v === "string" ? v.slice(0, MAX_STR) : v;
  }
  return {
    type: e.type, user: e.clientUser, p: clean,
    session: typeof e.sessionID === "string" ? e.sessionID.slice(0, 64) : null,
    sent: typeof e.receivedAt === "string" ? e.receivedAt.slice(0, 32) : null,
    test: e.isTestMode === true || e.isTestMode === "true" ? 1 : 0,
    value: typeof e.floatValue === "number" && isFinite(e.floatValue) ? e.floatValue : null,
  };
}

function int(v) { const n = parseInt(v, 10); return Number.isFinite(n) ? n : null; }

// ---- Delete account ----

async function account(what, req, env) {
  if (req.method !== "POST") return new Response("POST only", { status: 405 });
  const raw = await req.text();
  let body = null;
  if (raw.length <= 3000) { try { body = JSON.parse(raw); } catch { /* handled below */ } }
  if (body === null || typeof body !== "object") return new Response("bad json", { status: 400 });

  if (what === "erase") {
    // The hashed id never leaves the install except in its own events, so holding it is the proof of ownership.
    if (typeof body.clientUser !== "string" || !HEX64.test(body.clientUser)) return new Response("bad clientUser", { status: 422 });
    await env.DB.prepare("DELETE FROM events WHERE user = ?").bind(body.clientUser).run();
    return new Response("erased");
  }
  if (what === "apple") {
    if (typeof body.code !== "string" || body.code.length < 8 || body.code.length > 1024) return new Response("bad code", { status: 422 });
    const { APPLE_SIGNIN_TEAM: team, APPLE_SIGNIN_KEY_ID: kid, APPLE_SIGNIN_P8: p8 } = env;
    if (!team || !kid || !p8) return new Response("unavailable", { status: 503 });
    const ok = await dropFromAppleId(body.code, team, kid, p8).catch(() => false);
    return new Response(ok ? "removed" : "apple said no", { status: ok ? 200 : 502 });
  }
  if (what === "apple-web") {
    if (typeof body.refresh !== "string" || body.refresh.length < 8 || body.refresh.length > 1024) return new Response("bad refresh", { status: 422 });
    const { APPLE_SIGNIN_TEAM: team, APPLE_SIGNIN_KEY_ID: kid, APPLE_SIGNIN_P8: p8 } = env;
    if (!team || !kid || !p8) return new Response("unavailable", { status: 503 });
    const secret = await appleSecret(WEB, team, kid, p8);
    const answer = await appleForm("/auth/revoke", WEB, secret, { token: body.refresh, token_type_hint: "refresh_token" }).catch(() => null);
    return new Response(answer && answer.ok ? "removed" : "apple said no", { status: answer && answer.ok ? 200 : 502 });
  }
  if (what === "uncork") {
    if (typeof body.key !== "string" || !KEY43.test(body.key)) return new Response("bad key", { status: 422 });
    const state = await sha(body.key), nonce = await sha("nonce:" + body.key), now = Math.floor(Date.now() / 1000);
    const rows = (await env.DB.prepare("SELECT token, given, refresh FROM apple_bottles WHERE state = ? AND nonce = ? AND at >= ? ORDER BY at DESC, rowid DESC")
      .bind(state, nonce, now - ADRIFT).all()).results || [];
    // Only a token still in date (the row could be older than Apple's expiry in theory; never in practice).
    const fresh = rows.find(r => { const c = claims(r.token); return c && c.exp > now; });
    await sweep(env);
    if (!fresh) return Response.json({ error: "nothing washed up" }, { status: 404 });
    return Response.json({ token: fresh.token, given: fresh.given || "", refresh: fresh.refresh || "" });
  }
  return new Response("not found", { status: 404 });
}

// ---- Sign in with Apple on Android ----

async function bottle(req, env) {
  if (req.method !== "POST") return new Response("POST only", { status: 405 });
  const raw = await req.text();
  const form = new URLSearchParams(raw.length <= 16384 ? raw : "");
  const state = form.get("state") || "";
  const home = extra => shore(KEY43.test(state) ? state : "", extra);
  if (form.get("error")) return home(form.get("error") === "user_cancelled_authorize" ? "cancelled" : "failed");
  const token = form.get("id_token") || "";
  const c = KEY43.test(state) ? await fromApple(token).catch(() => null) : null;
  if (!c || typeof c.nonce !== "string" || !c.nonce) return home("failed");
  let given = "";
  try { const who = JSON.parse(form.get("user") || "{}"); given = String((who.name && who.name.firstName) || "").slice(0, 40); } catch { /* none */ }
  // The code buys a refresh token, the only way to revoke later; a failure here still lets the player in.
  const refresh = await refreshFor(form.get("code") || "", c.sub, env).catch(() => "");
  await env.DB.prepare("INSERT INTO apple_bottles (state, token, nonce, given, refresh, at) VALUES (?, ?, ?, ?, ?, ?) " +
    "ON CONFLICT (state, token) DO UPDATE SET given = excluded.given, refresh = COALESCE(NULLIF(excluded.refresh, ''), apple_bottles.refresh), at = excluded.at")
    .bind(state, token, c.nonce, given, refresh || "", Math.floor(Date.now() / 1000)).run();
  await sweep(env);
  return home("");
}

// The page Apple's form lands on: back to the game.
function shore(state, error) {
  const link = "lasttide://bottle?state=" + encodeURIComponent(state) + (error ? "&error=" + error : "");
  const safe = link.replace(/&/g, "&amp;").replace(/"/g, "&quot;");
  const words = error === "cancelled" ? "Sign in cancelled." : error ? "Sign in didn't go through." : "Signed in. Back to the island…";
  return new Response(`<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">` +
    `<meta http-equiv="refresh" content="0;url=${safe}"><title>Last Tide</title>` +
    `<body style="font-family:sans-serif;background:#0d2b33;color:#f3ead6;text-align:center;padding:3em 1em">` +
    `<p>${words}</p><p><a href="${safe}" style="display:inline-block;padding:.8em 1.6em;border-radius:.6em;background:#e8a33d;color:#0d2b33;text-decoration:none;font-weight:bold">Return to Last Tide</a></p></body>`,
    { headers: { "content-type": "text/html; charset=utf-8", "cache-control": "no-store", "referrer-policy": "no-referrer" } });
}

async function sweep(env) {
  await env.DB.prepare("DELETE FROM apple_bottles WHERE at < ?").bind(Math.floor(Date.now() / 1000) - ADRIFT).run();
}

const b64uBytes = s => Uint8Array.from(atob(s.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - s.length % 4) % 4)), ch => ch.charCodeAt(0));
const bytesB64u = bytes => btoa(Array.from(new Uint8Array(bytes), b => String.fromCharCode(b)).join("")).replace(/[+/=]/g, ch => ({ "+": "-", "/": "_", "=": "" }[ch]));
async function sha(text) { return bytesB64u(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text))); }
function claims(token) {
  try { return JSON.parse(new TextDecoder().decode(b64uBytes(String(token).split(".")[1]))); } catch { return null; }
}

// An identity token Apple signed for the Services ID, in date: its claims, else null.
async function fromApple(token) {
  const parts = String(token).split(".");
  if (parts.length !== 3) return null;
  const head = JSON.parse(new TextDecoder().decode(b64uBytes(parts[0])));
  if (head.alg !== "RS256" || typeof head.kid !== "string") return null;
  const keys = await (await fetch(APPLE + "/auth/keys")).json();
  const jwk = (keys.keys || []).find(k => k.kid === head.kid);
  if (!jwk) return null;
  const key = await crypto.subtle.importKey("jwk", jwk, { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" }, false, ["verify"]);
  const ok = await crypto.subtle.verify("RSASSA-PKCS1-v1_5", key, b64uBytes(parts[2]), new TextEncoder().encode(parts[0] + "." + parts[1]));
  const c = ok ? claims(token) : null;
  const now = Math.floor(Date.now() / 1000);
  if (!c || c.iss !== APPLE || c.aud !== WEB || !(c.exp > now) || typeof c.sub !== "string" || !c.sub) return null;
  return c;
}

async function refreshFor(code, sub, env) {
  const { APPLE_SIGNIN_TEAM: team, APPLE_SIGNIN_KEY_ID: kid, APPLE_SIGNIN_P8: p8 } = env;
  if (!code || !team || !kid || !p8) return "";
  const answer = await appleForm("/auth/token", WEB, await appleSecret(WEB, team, kid, p8), { grant_type: "authorization_code", code, redirect_uri: SHORE });
  if (!answer.ok) return "";
  const got = await answer.json();
  const c = claims(got.id_token);
  return c && c.sub === sub && typeof got.refresh_token === "string" ? got.refresh_token : "";
}

async function appleSecret(client, team, kid, p8) {
  const utf8 = text => new TextEncoder().encode(text);
  const body = p8.split("\n").filter(line => !line.includes("-----")).join("").replace(/\s/g, "");
  const signer = await crypto.subtle.importKey("pkcs8", Uint8Array.from(atob(body), ch => ch.charCodeAt(0)), { name: "ECDSA", namedCurve: "P-256" }, false, ["sign"]);
  const issued = Math.floor(Date.now() / 1000);
  const head = bytesB64u(utf8(JSON.stringify({ alg: "ES256", kid }))) + "." + bytesB64u(utf8(JSON.stringify({ iss: team, iat: issued, exp: issued + 240, aud: APPLE, sub: client })));
  return head + "." + bytesB64u(await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, signer, utf8(head)));
}

function appleForm(path, client, secret, extra) {
  return fetch(APPLE + path, { method: "POST", headers: { "content-type": "application/x-www-form-urlencoded" }, body: new URLSearchParams({ client_id: client, client_secret: secret, ...extra }) });
}

// Exchanges the code for a refresh token, then revokes it: that is what removes the game under
// iPhone Settings > Sign in with Apple. True when Apple accepted both steps.
async function dropFromAppleId(code, team, kid, p8) {
  const app = "com.rushingtech.lasttide", apple = "https://appleid.apple.com";
  const b64u = bytes => btoa(Array.from(new Uint8Array(bytes), b => String.fromCharCode(b)).join("")).replace(/[+/=]/g, c => ({ "+": "-", "/": "_", "=": "" }[c]));
  const utf8 = text => new TextEncoder().encode(text);
  const body = p8.split("\n").filter(line => !line.includes("-----")).join("").replace(/\s/g, "");
  const signer = await crypto.subtle.importKey("pkcs8", Uint8Array.from(atob(body), c => c.charCodeAt(0)), { name: "ECDSA", namedCurve: "P-256" }, false, ["sign"]);
  const issued = Math.floor(Date.now() / 1000);
  const claims = b64u(utf8(JSON.stringify({ alg: "ES256", kid }))) + "." + b64u(utf8(JSON.stringify({ iss: team, iat: issued, exp: issued + 240, aud: apple, sub: app })));
  const secret = claims + "." + b64u(await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, signer, utf8(claims)));
  const ask = async (path, extra) => fetch(apple + path, { method: "POST", headers: { "content-type": "application/x-www-form-urlencoded" }, body: new URLSearchParams({ client_id: app, client_secret: secret, ...extra }) });
  const first = await ask("/auth/token", { grant_type: "authorization_code", code });
  if (!first.ok) return false;
  const { refresh_token: refresh } = await first.json();
  if (typeof refresh !== "string" || !refresh) return false;
  return (await ask("/auth/revoke", { token: refresh, token_type_hint: "refresh_token" })).ok;
}
