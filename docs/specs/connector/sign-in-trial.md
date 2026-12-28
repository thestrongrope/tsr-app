# Connector: sign-in trial (28 Dec 2026, issue 535)

Question: can an outside AI app sign in as a TSR member, when members sign in with Firebase and our server is compiled natively?

**Answer: yes, with a small sign-in of our own in front of Firebase.** The member signs in with Firebase on our page as today; our server then gives the AI app its own key, which works for the connector only. No outside service and no cost.

What was tried: a small server with one invented person and one tool, on this Mac, with the real Claude Code 2.1.330 as the client.

| Checked | Result |
|---|---|
| `ModelContextProtocol.AspNetCore` 2.5.0, native build on .NET 11 | builds without a warning, answers `tools/list` and `tools/call` (tools given by handlers, not by attributes) |
| Claude Code finds the sign-in, signs in and connects | yes |
| How it names itself | `client_id` = `https://claude.ai/oauth/claude-code-client-metadata`, public client, PKCE S256, sends `resource`; returns to `http://localhost:<any port>/callback` |
| After the server ends the connection | the next request is refused, renewal is refused, Claude Code shows "Needs authentication" |
| An app not on the list; a listed app with another return address; a made-up key; a wrong verifier; a code used twice; an old renewal key | all refused |

An app names itself by a web address that it publishes. We compare it with our own list and never open it, so the server fetches nothing on a stranger's word.

**Not tried**
- Claude on the web, desktop and phone: it needs a public https address. Its return address is documented (`https://claude.ai/api/mcp/auth_callback`), its `client_id` is not; a refused app's `client_id` is logged, so the first try on production shows it.
- ChatGPT: documented `client_id` `https://chatgpt.com/oauth/client.json`, return address `https://chatgpt.com/connector_platform_oauth_redirect`. Its document prefers a signed key and also lists none; whether it accepts none is not proven.
