/** Creates a password updater for a recovery hash or an existing recovery session. */
export function CreateRecovery(config, tokenHash, send = fetch, accessToken = null) {
  const project = new URL(config.projectUrl);
  if (project.protocol !== "https:" || project.href !== project.origin + "/" ||
      !config.publishableKey?.startsWith("sb_publishable_")) {
    throw new Error("Invalid recovery portal configuration.");
  }


  async function Request(path, method, body) {
    const headers = { "Content-Type": "application/json", apikey: config.publishableKey };
    if (accessToken) {
      headers.Authorization = "Bearer " + accessToken;
    }
    return send(new URL("/auth/v1/" + path, project), {
      method, headers, body: JSON.stringify(body), redirect: "error",
      cache: "no-store", credentials: "omit", referrerPolicy: "no-referrer"
    });
  }

  return async function UpdatePassword(password) {
    if (!accessToken) {
      if (!tokenHash) {
        return "expired";
      }
      const verification = await Request("verify", "POST", { type: "recovery", token_hash: tokenHash });
      if ([400, 401, 403, 422].includes(verification.status)) {
        tokenHash = null;
        return "expired";
      }
      if (!verification.ok) {
        throw new Error("Verification unavailable.");
      }
      const session = await verification.json();
      if (typeof session.access_token !== "string" || !session.access_token) {
        throw new Error("Incomplete recovery session.");
      }
      accessToken = session.access_token;
      tokenHash = null;
    }

    const update = await Request("user", "PUT", { password });
    if ([401, 403].includes(update.status)) {
      accessToken = null;
      return "expired";
    }
    if ([400, 422].includes(update.status)) {
      return "rejected";
    }
    if (!update.ok) {
      throw new Error("Password update unavailable.");
    }
    accessToken = null;
    return "updated";
  };
}
