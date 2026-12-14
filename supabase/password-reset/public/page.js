import { CreateRecovery } from "./recovery.mjs";

const form = document.querySelector("#reset");
const message = document.querySelector("#message");
const password = document.querySelector("#password");
const confirm = document.querySelector("#confirm");
const button = form.querySelector("button");
const error = document.querySelector("#error");
const expired = "This link is missing, expired, or already used. Request a new reset email in HawkNet.";

async function Initialize() {
  const hash = new URLSearchParams(location.hash.slice(1)).get("token_hash");
  history.replaceState(null, "", location.pathname);
  if (!hash) {
    message.textContent = expired;
    return;
  }

  const response = await fetch("./config.json", { cache: "no-store" });
  if (!response.ok) {
    throw new Error("Configuration unavailable.");
  }
  const update = CreateRecovery(await response.json(), hash);
  message.textContent = "Choose a new password for your HawkNet account.";
  form.hidden = false;
  form.addEventListener("submit", async event => {
    event.preventDefault();
    if (button.disabled) {
      return;
    }
    error.textContent = "";
    if (password.value !== confirm.value) {
      error.textContent = "The passwords do not match.";
      confirm.focus();
      return;
    }
    button.disabled = true;
    try {
      const result = await update(password.value);
      if (result === "rejected") {
        error.textContent = "Choose a different password that meets your account’s password requirements.";
        password.focus();
        return;
      }
      form.reset();
      form.hidden = true;
      document.querySelector("#title").textContent = result === "updated" ? "Password updated" : "Link unavailable";
      message.textContent = result === "updated" ? "Return to HawkNet and sign in with your new password." : expired;
    } catch {
      error.textContent = "Could not complete the update. Try again or request a new link from HawkNet.";
    } finally {
      button.disabled = false;
    }
  });
}

Initialize().catch(() => {
  message.textContent = "The recovery portal is unavailable. Try again later.";
});
