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
- **The holdout scenarios.** A builder that could read the checks its work is judged by could write to pass them.

## The boundary

The boundary is your Windows account and this machine. The local server listens on `localhost` only, needs no secret,
and answers any program on the machine that does not come from a web page. Nothing needs a token to run or update
Theseus.

## What Theseus reaches out to

Theseus makes three kinds of call off the machine, and holds no token for any of them:

- **GitHub's releases**, to find an update, and **GitHub's pull requests and CI runs**, to show them on a card. Both are
  public reads with no token, so a private repository shows as unknown.
- **Claude's usage endpoint**, for the account's usage windows. It sends the account's own credentials, read from
  Claude Code's file each time it calls. Theseus stores none of them.

## Who could ask, and what stops them

| Who | What they could try | What stops it |
|---|---|---|
| A web page in your browser | Reach the local server by DNS rebinding or a cross-site request | Every request with an `Origin` header is refused: no client of this server is a browser |
| A lock caller | Read another requester's token from an answer, or ask again in another requester's name | Answers about anyone else's ticket carry a view with no token. A token is only ever returned to the request that created it: asking again with the same names keeps the place but returns no token, because the names are public. The lock script keeps its own token, so a wait run again still finds it |
| Whoever can change a release | Replace the installer | The installer must match the SHA-256 checksum published with the release, checked before it is handed to the installer service. Otherwise it is refused, and the bar says why |
| A diagram in a document | Run script, or reach the network, when it is drawn | Edge draws it headless with a new, empty profile, every address unresolvable and every connection sent to a closed port. The page allows only Theseus's own scripts and Mermaid runs in its strict mode, so a diagram's text cannot add script or links; only the picture comes back |
| A guard's own reason text | Quote "deny" inside an allow, or the other way round | The verdict is read from the hook's `permissionDecision` field. What a guard writes to its error output is logged |
| A builder session | Read, search or fetch a project's holdout scenarios, or edit the list of holdout folders | The holdout guard refuses it, and refuses every session the file tools on Theseus's own settings, board and holdout list, the installed guard, and Claude Code's `settings.json`. See [Verifying with holdouts](holdouts.md) |
| A copied guard | Run an older or changed guard in place of Theseus's own | Options shows each guard as up to date or not, and the board says once when one is missing, out of date or not run. Installing a guard checks it on one command it must refuse and one it must allow |

## What this does not protect against

- **Another program on the machine.** Any program that can reach `localhost`, whichever account runs it, can call
  Theseus's tools in any session's name and take, wait for or release locks it holds the token for.
- **A session acting as another.** A session is named by the id in its server address, and ids appear in tool output,
  so a session that uses another's id records against that card. A session started by hand gets the tools too.
- **A session with a shell.** Claude Code sessions run commands as you. Nothing here is a sandbox.
- **A release changed together with its checksum.** The checksum catches a damaged or swapped download, not whoever
  can change the release itself. Releases are not signed, so the installer's signature is not checked.
- **A determined builder.** The holdout guard reads the paths and commands a tool is given. A shell command that builds
  a path the guard cannot see can still reach the scenarios. It is a tripwire against accidents, not a wall.
