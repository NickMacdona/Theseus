# Theseus stand-in session

A console program that behaves, on disk and on the wire, like a Claude Code session, so the board's
launch, tracking, delivery and stop flows can be tested unattended, with no network and no tokens.
It builds to `claude.exe` in its own output folder, so the board's locator accepts it. It is never
copied anywhere else. `claude.exe --version` prints `0.0.0-standin (Theseus stand-in)`.

## Environment

| Variable | Meaning |
|---|---|
| `THESEUS_CLAUDE_HOME` | Required, a full path. The Claude home it writes under. It never writes anywhere else, so it cannot touch a real home by accident. |
| `THESEUS_STANDIN_SCENARIO` | Optional path to a scenario file. Without one, it runs one turn for the opening prompt with one trivial `Read` call, then goes idle. |
| `THESEUS_*` | Every variable with this prefix is recorded as received. All of the process's variables are passed on to hooks. |

## Command line

`--session-id <uuid>`, `--resume`/`-r <id>`, `--fork-session`, `-n`/`--name <name>`, one
positional prompt, `--add-dir <dirs...>`, `--allowedTools <tools...>`, `--mcp-config <configs...>`,
`--settings <file or JSON>`, `--permission-mode <mode>`, `--append-system-prompt <text>`,
`--model <name>`, `-p`/`--print`, `-v`/`--version`, `-h`/`--help`. A flag marked `...` takes
values until the next argument that starts with `-`. An unknown flag is an error on stderr and
exit 1. `--resume` of an id with no transcript in this folder's project exits 1 straight away.
`--session-id` with `--resume` requires `--fork-session`.

## Files

| Path under the home | What |
|---|---|
| `sessions/<pid>.json` | The live registry entry. Rewritten on each status change (`busy`, `idle`, `waiting`), removed on a clean exit. |
| `projects/<project>/<sessionId>.jsonl` | The transcript. `<project>` is the working directory with every character that is not an ASCII letter or digit replaced by `-`. For example, `C:\work\my.repo` becomes `C--work-my-repo`. |
| `projects/<project>/<sessionId>/subagents/agent-<17 hex>.jsonl` and `.meta.json` | A sub-agent's transcript and meta. |
| `standin/<sessionId>.received.jsonl` | What the session saw. One JSON object per line with `time` and `kind`. |
| `standin/<sessionId>.hooks.jsonl` | Every hook run: event, command, exit code, stdout, stderr, payload. |
| `standin/<sessionId>.input.jsonl` | The control file a test appends to. |

Received kinds: `launch` (parsed command line), `environment` (`name`, `value`), `prompt`
(`text`), `hook-context` (`event`, `text`), `stop-block` (`text`), `subagent-stop-block`,
`tool-denied` (`tool`, `toolUseId`, `reason`), `tool-server-result` (`server`, `tool`, `result`),
`tool-server-error`, `sub-agent`, `compact`, `interrupt`.

## Hooks

User-level hooks in `<home>/settings.json` and the hooks in `--settings` both run. Each command runs
through `cmd.exe /d /s /c` (through `/bin/sh -c` elsewhere), one at a time. The JSON payload goes
to standard input. Events: `SessionStart` (`startup`, `resume`, `compact`), `UserPromptSubmit`,
`PreToolUse`, `PostToolUse`, `Stop`, `SubagentStop`, `SessionEnd`.

- `hookSpecificOutput.additionalContext` on stdout is recorded and written to the transcript as an
  `attachment` line. Plain stdout from `SessionStart` or `UserPromptSubmit` counts as context too.
- `Stop` exiting 2, or replying `{"decision":"block","reason":...}`, keeps the turn going. The text
  is recorded, the turn runs on (see `afterStopBlock`), and the next `Stop` has
  `stop_hook_active: true`. This repeats at most `maxStopBlocks` times.
- `PreToolUse` exiting 2, or replying `permissionDecision: "deny"`, means the tool does not run.
  The reason is recorded and the tool result is an error.
- Anything else is recorded in the hooks log and otherwise ignored.

## Scenario

```json
{
  "pollMs": 20,
  "toolMs": 10,
  "hookTimeoutMs": 60000,
  "maxStopBlocks": 10,
  "steps": [
    { "type": "turn", "text": "Done.", "tools": [
        { "name": "Bash", "input": { "command": "make" }, "durationMs": 10,
          "result": "ok", "isError": false, "holdUntilRelease": false } ],
      "afterStopBlock": [ { "name": "Write", "input": { "file_path": "<path>" } } ] },
    { "type": "call-tool-server", "server": "theseus", "name": "whoami", "arguments": {} },
    { "type": "sub-agent", "agentType": "Explore", "description": "Find things",
      "tools": [ { "name": "Glob", "input": { "pattern": "**/*.cs" } } ], "writesFiles": true },
    { "type": "wait-idle" },
    { "type": "wait-user" },
    { "type": "compact", "trigger": "manual" },
    { "type": "exit", "code": 0, "leaveRegistry": false }
  ]
}
```

Unknown properties are an error.

- `turn`, `call-tool-server` and `sub-agent` each run one turn. A turn takes the oldest prompt
  waiting: the opening prompt, or one typed through the control file. With none waiting, the
  session goes idle until one arrives.
- A `turn` without `tools` makes one trivial `Read` call. `"tools": []` makes none.
- `call-tool-server` sends JSON-RPC `initialize`, then `notifications/initialized`, then
  `tools/call` to an HTTP server named by `--mcp-config`. Without `server`, it uses the first such
  server.
- `sub-agent` writes a `Task` call in the main transcript and the sub-agent's own transcript and
  meta, and sets `finished` when it is done. `writesFiles` adds a `Write` call. No file is written.
- `wait-idle` and `wait-user` wait for input, showing `idle` or `waiting`.
- `exit` ends the session. `leaveRegistry` leaves the registry file behind, as a crash would.
- When the steps run out, the session stays idle and answers each typed prompt with a default turn.
- `holdUntilRelease` keeps a tool call running until a `release` line arrives.

With `--print`, the session runs until it would wait for input, prints the last assistant text and
exits 0.

## Control file

Append one JSON object per line to `standin/<sessionId>.input.jsonl`. Lines written before the
session starts are read too.

| Line | Effect |
|---|---|
| `{"kind":"prompt","text":"..."}` | A typed prompt. `UserPromptSubmit` fires, then a turn runs. |
| `{"kind":"exit"}` | A clean exit, like `/exit`. |
| `{"kind":"interrupt"}` | Ends the current turn early. No `Stop` hook runs. |
| `{"kind":"release"}` | Lets a `holdUntilRelease` tool call finish. |
