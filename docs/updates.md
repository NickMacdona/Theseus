# Updates

[Help home](index.md)

Every change to Theseus's `main` branch that passes its build on GitHub is published as a release, with an installer and
its checksum. A change to the project's primary branch that passes is published as a **pre-release**, so its work can
be tried before it is merged into `main`.

## How Theseus finds an update

Theseus checks GitHub for a newer release a minute after it starts, then every six hours. It needs no token. When there
is one, a yellow bar appears under the toolbar:

- **Update and restart** downloads the installer, checks it against the release's SHA-256 checksum, keeps a copy
  of your data ("Preparing the update…"), closes Theseus, runs the installer (Windows asks for permission) and opens
  Theseus again. Your running sessions are not touched. An installer that does not match its checksum is refused
  before anything runs it, and the bar says why. See the [threat model](threat-model.md).
- **Cancel** stops a download under way. Nothing is installed, and the offer stays.
- **Skip this version** puts that version aside until a newer one is published.

Nothing is downloaded or installed until you press **Update and restart**. A local Debug build is never offered an
update.

The installer keeps a full log in the logs folder, named `install-Theseus-<version>.log`. If an update does not install,
for example because the permission prompt was cancelled, Theseus says so on the board when it opens again, in plain
words, with that log's path, and stays the version it was.

An installer you download by hand must be at least as new as the one installed: Windows refuses an older one with
"A newer version of Theseus is already installed".

To check straight away, choose **Help > Check for updates**. It also offers a version you skipped, and the status bar
says what it found: up to date, an update, or that the check failed. **Refresh** (F5) checks as well.

**Help > What's new in this version** opens the running version's release page.

## Pre-releases

Theseus offers only releases from `main` unless you choose otherwise. To be offered pre-releases too, switch on
**Pre-releases** under **Updates** in **Tools > Options > General**. Drafts are never offered.

## If an update goes wrong

Theseus keeps a copy of its data folder from each start and each update, the newest fourteen. **Tools > Options >
Advanced**, **Restore from snapshot**, puts the board, links, locks and everything else back as they were at the one you
choose, and restarts Theseus.

## Installing by hand

Download the latest installer from
https://github.com/nigelbasel/Theseus/releases/latest/download/Theseus.msi

Windows may warn that the file is from an unknown publisher, because the installer is not signed.

## Where Theseus keeps things

**Help > About** shows where Theseus is installed and where it keeps its board, settings, runs and
logs. **Tools > Open data folder** and **Open logs folder** open them. The installer neither writes nor
removes your data.

Theseus's hook, which Claude Code runs on a session's events, never tells a session when it fails. It writes the failure to
`hook-failures.log` in the logs folder instead, at most one line every ten minutes, so a broken install can be told
apart from one with nothing to say.
