import test from "node:test";
import assert from "node:assert/strict";
import { CreateRecovery } from "./public/recovery.mjs";

const config = { projectUrl: "https://fixture.example", publishableKey: "sb_publishable_fixture" };

test("opens without consuming the link; retries a rejected password in the verified session", async () => {
  const calls = [];
  const replies = [Response.json({ access_token: "fixture-session" }), new Response(null, { status: 422 }), Response.json({})];
  const update = CreateRecovery(config, "fixture-hash", async (url, options) => {
    calls.push({ url: url.href, ...options });
    return replies.shift();
  });
  assert.equal(calls.length, 0);
  assert.equal(await update("old"), "rejected");
  assert.equal(await update("new"), "updated");
  assert.equal(await update("another"), "expired");
  assert.deepEqual(calls.map(c => [c.method, c.url]), [
    ["POST", "https://fixture.example/auth/v1/verify"],
    ["PUT", "https://fixture.example/auth/v1/user"],
    ["PUT", "https://fixture.example/auth/v1/user"]
  ]);
  assert.deepEqual(JSON.parse(calls[0].body), { type: "recovery", token_hash: "fixture-hash" });
  assert.equal(calls[0].headers.Authorization, undefined);
  assert.equal(calls[2].headers.Authorization, "Bearer fixture-session");
  assert.deepEqual(JSON.parse(calls[2].body), { password: "new" });
});

test("an expired link never updates the account", async () => {
  let calls = 0;
  const update = CreateRecovery(config, "expired", async () => {
    calls++;
    return new Response(null, { status: 403 });
  });
  assert.equal(await update("new"), "expired");
  assert.equal(await update("new"), "expired");
  assert.equal(calls, 1);
});
