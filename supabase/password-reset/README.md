# HawkNet password reset portal

Deploy the contents of `public/` on a static HTTPS host under your control. Serve `.mjs` as JavaScript. Set the deployed `config.json` to the same Supabase project URL and **publishable** key used by the Desktop backend. Never include a service-role or secret key. Allow the portal to be opened by players without signing in to the hosting platform.

In the Supabase dashboard, edit the **Reset password** email template to link directly to the portal. Replace the example origin and path with the deployed URL:

```html
<a href="https://accounts.example.com/reset/#token_hash={{ .TokenHash }}">Reset your HawkNet password</a>
```

Use the recovery email template only. Leave registration confirmation configured separately. Disable email click tracking for the recovery link. Configure production SMTP before sending to players. The fixed template URL is the destination; the Desktop request does not supply a redirect.

The browser removes the token hash from the address bar, then waits for the player to submit matching passwords before exchanging it with Supabase. Opening the page alone does not consume the token. Only the configured project receives the credential. A recovery session is kept in page memory during the update. Reloading the page requires reopening the email or requesting a fresh link.

Run the portal contract tests with `node --test supabase/password-reset/recovery.test.mjs`. For a deployment check, use a test account to request recovery, open the email on a different device, update the password, and sign in to HawkNet. Reopening the consumed link should lead to the fresh-link instructions when submitted.

[Supabase email templates](https://supabase.com/docs/guides/auth/auth-email-templates) · [Production email delivery](https://supabase.com/docs/guides/auth/auth-smtp)
