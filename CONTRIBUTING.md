# Contributing

Thanks for your interest! Issues and pull requests are welcome, from people and from people working with an AI assistant.

**Using an AI assistant?** Paste the prompt in [AI_CONTRIBUTOR_PROMPT.md](AI_CONTRIBUTOR_PROMPT.md) into it and it will walk you through everything below.

## How work is divided

Work is split into **areas** (economy, combat, AI, maps, UI, art, audio and so on), described in [ROADMAP.md](ROADMAP.md). Every task is a GitHub issue with:

| Label | Meaning |
|---|---|
| `area: …` | Which workstream it belongs to |
| `type: bug` / `feature` / `polish` / `design` | What kind of work |
| `size: S` / `M` / `L` | Roughly an evening / a weekend / more than a weekend |
| `status: needs triage` | New; waiting for a maintainer to scope it |
| `status: ready` | Scoped and agreed; anyone can claim it |
| `status: claimed` | Someone is working on it (the assignee) |
| `status: needs design` | Needs a decision before code; discuss in the issue |
| `status: blocked` | Waiting on another issue |
| `good first issue` | Small and self-contained; ideal for a first pull request |

## Claiming a task

1. Find an issue labelled `status: ready` with no assignee.
2. Comment **`/claim`** on it. A bot assigns it to you and adds `status: claimed`, as long as nobody else has it and you have no other open claim.
3. **One claim at a time.** Finish or release your current task before you claim another (maintainers and area leads are exempt).
4. **Stale claims:** if a claimed issue has no commits, pull request or comment from you for 7 days, the bot posts a reminder. After 14 days it releases the claim so someone else can pick it up. A short "still on it" comment resets the clock.
5. Changed your mind? Comment **`/unclaim`**. No hard feelings.

Want to do something that has no issue? Open a **Task proposal** issue first. Small fixes (typos, an obvious one-line bug) can go straight to a pull request.

## Making the change

1. Fork the repository and clone your fork with Git LFS:
   ```
   git lfs install
   git clone https://github.com/<you>/Not-Starcraft-3.git
   ```
2. Branch from `main` and name it after the issue: `42-ai-worker-target`.
3. Keep the pull request to one issue, ideally under a few hundred lines of code. Large art files are fine.
4. Commit Unity `.meta` files together with their assets.

## Rules

- **Keep it original.** No names, art, sounds, units, factions, lore or maps from existing games, Blizzard's or anyone else's.
- **Asset licences:** only add assets you made or that are CC0 / CC-BY (credit CC-BY assets in the README). Say where every new asset came from in the pull request.
- **Unity version:** 6000.7, URP, and the Input System only (no legacy Input Manager).
- **Scene:** `Assets/Scenes/Prototype.unity` is generated. Don't hand-edit it. If your change affects the map or the tech tree, run **OpenSC3 > Build Prototype Scene** and commit the result.
- **Secrets:** never commit API keys. Tools read them from a local `.env`, which is ignored.
- **Paid services:** don't use project credits (for example Tripo) without asking the maintainer.

## Testing

Before you open a pull request:

1. Let Unity compile and check the Console has no new errors or warnings.
2. Open `Assets/Scenes/Prototype.unity`, press Play, start a match, and play through what you changed.
3. Describe how you tested it in the pull request, with a screenshot or short clip for anything visible.

## Review

Every pull request is reviewed by the maintainer or the area lead (see `.github/CODEOWNERS`). Expect questions; small, focused pull requests get merged fastest. If you used an AI assistant, say which one in the pull request. That's welcome, but you're responsible for the code you submit.

By contributing you agree that your contributions are licensed under the GPLv3, the same as the project.
