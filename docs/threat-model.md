# Threat model

[Help home](index.md)

Theseus runs on your machine and talks to the Claude Code sessions it launches over a small local server.
This page says what that server trusts, what it refuses, and what it cannot protect against.

## What is worth protecting

- **The board.** Sessions record time, file reports, propose and link workstreams, and take locks through
  Theseus's tools. A call made in another session's name would put work, time or a report against the wrong card.
- **The locks.** A lock's token is what lets its holder take it up, finish it or release it. Anyone with a token can
  end someone else's test run.
- **The update.** The installer runs with administrator rights. A substituted installer would own the machine.
- **The guards.** A guard that refuses a command is only as good as the reading of its answer.

## The boundary

The boundary is your Windows account. Theseus keeps two secrets in its data folder (**Tools > Open data folder**),
which only your account can read:

- a key from which each session's own secret is made, kept across restarts and updates so a running session goes on
  working;
- a lock secret, written new each time Theseus starts.

Neither secret unlocks anything outside this machine, and nothing needs a token to run or update Theseus.

## Who could ask, and what stops them

| Who | What they could try | What stops it |
|---|---|---|
| A web page in your browser | Reach the local server by DNS rebinding or a cross-site request | Every request with an `Origin` header is refused: no client of this server is a browser. A page cannot read the secrets, and cannot send the header that carries them without a preflight the server never answers |
| Another Windows user, or a service, on the machine | Call the server on `localhost`, which every account can reach | Every tool call needs the session's secret, and every lock call the lock secret. Both are in your profile |
| A session acting as another | Use another session's id, which appears in tool output | A session's tools answer only with that session's own secret, which Theseus gives it in its MCP settings and never prints. An id Theseus never launched is refused, whatever it carries |
| A lock caller | Read another requester's token from an answer, or ask again in another requester's name | Answers about anyone else's ticket carry a view with no token. A token is only ever returned to the request that created it: asking again with the same names keeps the place but returns no token, because the names are public. The lock script keeps its own token, so a wait run again still finds it |
| Whoever can change a release | Replace the installer and its checksum together | The installer must carry a valid Authenticode signature whose signer is the publisher Theseus expects, checked before it is handed to the installer service. Otherwise it is refused, and the bar says why |
| A guard's own reason text | Quote "deny" inside an allow, or the other way round | The verdict is read from the hook's `permissionDecision` field. What a guard writes to its error output is logged |

## What this does not protect against

- **A program running as you.** It can read the data folder and the settings of every session, so it can do anything
  you can. The secrets stop other accounts, web pages and mistaken calls. They do not stop malware in your account.
- **A session with a shell.** Claude Code sessions run commands as you, so the same holds for them. A session's secret
  keeps its tools to its own card when it follows the tool output it is given. It is not a sandbox.
- **A stolen signing certificate.** A release signed with the publisher's own certificate is trusted. Its protection
  is where the certificate is kept.
- **Another certificate in the same name.** The publisher is checked by the name on a certificate that Windows trusts,
  not by one particular certificate, so a certificate issued by a trusted authority to someone else of the same name
  would pass.
- **An update with no network.** Windows checks that the signing certificate has not been revoked. When it cannot
  reach the authority to ask, the installer is refused rather than trusted.

## After the update that brought these checks

- **Running sessions need a restart.** Their MCP settings were written before the secret existed, so Theseus refuses
  their tool calls and asks for a restart from the board. Restarting a card gives its session the new settings.
- **The tests-lock guard needs updating.** The lock script and the guard from earlier versions do not send the lock
  secret. **Options** shows the guard as out of date: update it there, and lock calls work again.
