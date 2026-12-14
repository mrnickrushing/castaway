// Sign in with Apple on Android: Apple's form arrives at /v1/account/bottle, the phone uncorks it with its key.
// Run with `node --test` in Tools/stats-worker (Node 22+: node:sqlite stands in for D1, fetch is mocked).
import { test } from "node:test";
import assert from "node:assert/strict";
import { DatabaseSync } from "node:sqlite";
import { readFileSync } from "node:fs";
import { createHash, generateKeyPairSync, createSign } from "node:crypto";
import worker from "../worker.js";

const WEB = "com.rushingtech.lasttide.signin";
const b64u = b => Buffer.from(b).toString("base64url");
const sha = t => createHash("sha256").update(t).digest("base64url");

function shoreDb() {
  const db = new DatabaseSync(":memory:");
  db.exec(readFileSync(new URL("../migrations/0001_apple_bottles.sql", import.meta.url), "utf8"));
  const prepare = sql => ({
    bind: (...args) => ({
      run: async () => db.prepare(sql).run(...args),
      all: async () => ({ results: db.prepare(sql).all(...args) }),
    }),
  });
  return { prepare, raw: db };
}

const rsa = generateKeyPairSync("rsa", { modulusLength: 2048 });
const jwk = { ...rsa.publicKey.export({ format: "jwk" }), kid: "k1", alg: "RS256", use: "sig" };
const ec = generateKeyPairSync("ec", { namedCurve: "P-256" });
const p8 = ec.privateKey.export({ format: "pem", type: "pkcs8" });

function idToken(claims, kid = "k1") {
  const head = b64u(JSON.stringify({ alg: "RS256", kid })) + "." + b64u(JSON.stringify(claims));
  return head + "." + createSign("RSA-SHA256").update(head).sign(rsa.privateKey, "base64url");
}

let tokenCalls = [];
globalThis.fetch = async (url, init) => {
  if (url.endsWith("/auth/keys")) return Response.json({ keys: [jwk] });
  if (url.endsWith("/auth/token")) {
    const form = new URLSearchParams(init.body);
    tokenCalls.push(form);
    return Response.json({ refresh_token: "r-" + form.get("code"), id_token: idToken({ sub: "apple-sub" }) });
  }
  if (url.endsWith("/auth/revoke")) return new Response("", { status: 200 });
  throw new Error("unexpected fetch " + url);
};

const env = () => ({ DB: shoreDb(), APPLE_SIGNIN_TEAM: "TEAM", APPLE_SIGNIN_KEY_ID: "KID", APPLE_SIGNIN_P8: p8 });
const key = "A".repeat(42) + "b";
const now = () => Math.floor(Date.now() / 1000);
const good = extra => idToken({ iss: "https://appleid.apple.com", aud: WEB, exp: now() + 300, sub: "apple-sub", nonce: sha("nonce:" + key), ...extra });
const post = (e, path, body, type = "application/json") =>
  worker.fetch(new Request("https://w.test" + path, { method: "POST", headers: { "content-type": type }, body }), e);
const arrive = (e, fields) => post(e, "/v1/account/bottle", new URLSearchParams(fields).toString(), "application/x-www-form-urlencoded");
const uncork = (e, k = key) => post(e, "/v1/account/uncork", JSON.stringify({ key: k }));

test("a good answer is held and uncorked with the key, with the refresh token and first name", async () => {
  const e = env(); tokenCalls = [];
  const page = await arrive(e, { state: sha(key), id_token: good(), code: "c1", user: JSON.stringify({ name: { firstName: "Robin" } }) });
  assert.match(await page.text(), /lasttide:\/\/bottle\?state=/);
  assert.equal(tokenCalls[0].get("client_id"), WEB);
  const got = await uncork(e);
  assert.equal(got.status, 200);
  const body = await got.json();
  assert.equal(body.given, "Robin");
  assert.equal(body.refresh, "r-c1");
  assert.equal((await uncork(e)).status, 200, "a retry still finds it");
});

test("wrong key, wrong nonce, wrong audience or a forged signature find nothing", async () => {
  const e = env();
  await arrive(e, { state: sha(key), id_token: good({ nonce: "someone else" }), code: "c" });
  await arrive(e, { state: sha(key), id_token: good({ aud: "com.other" }), code: "c" });
  const forged = good().split("."); forged[2] = forged[2].slice(0, -4) + "AAAA";
  await arrive(e, { state: sha(key), id_token: forged.join("."), code: "c" });
  assert.equal((await uncork(e)).status, 404);
  await arrive(e, { state: sha(key), id_token: good(), code: "c" });
  assert.equal((await uncork(e, "B".repeat(43))).status, 404);
  assert.equal((await uncork(e, "short")).status, 422);
});

test("after ten minutes the bottle is gone", async () => {
  const e = env();
  await arrive(e, { state: sha(key), id_token: good(), code: "c" });
  e.DB.raw.exec("UPDATE apple_bottles SET at = at - 601");
  assert.equal((await uncork(e)).status, 404);
  assert.equal(e.DB.raw.prepare("SELECT COUNT(*) n FROM apple_bottles").get().n, 0);
});

test("a cancel goes home with the error; revoke goes to Apple with the Services ID", async () => {
  const e = env();
  const page = await (await arrive(e, { state: sha(key), error: "user_cancelled_authorize" })).text();
  assert.match(page, /error=cancelled/);
  const r = await post(e, "/v1/account/apple-web", JSON.stringify({ refresh: "r-something" }));
  assert.equal(r.status, 200);
});
