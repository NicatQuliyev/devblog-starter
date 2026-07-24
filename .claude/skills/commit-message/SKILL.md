---
name: commit-message
description: Craft an explanatory, detailed git commit message that captures the cause-effect reasoning behind a change (why it was needed, what it changes, and what it affects) — use whenever the user wants to write or improve a commit message for their staged/unstaged changes.
---

# Commit Message Skill

Produce commit messages that explain **why** a change exists, not just what it touches. A reader six months from now should understand the motivation and the consequence without needing to open the diff.

## Process

1. **Gather context in parallel:**
   - `git status` — see staged/unstaged/untracked files.
   - `git diff --staged` and `git diff` — see actual content changes.
   - `git log -10 --oneline` — match this repo's existing commit message style/tone/language (check if commits are in Turkish or English, and mirror that).
   - If the change relates to an issue, ticket, or prior conversation context already established in this session, use it — don't ask the user to repeat it.

2. **Determine scope:**
   - If nothing is staged, tell the user and ask whether to stage specific files (never `git add -A`/`git add .` blindly — list what would be added and stage named files).
   - If staged and unstaged changes are unrelated, flag the mix and ask whether to split into separate commits rather than bundling.

3. **Analyze the diff for cause-and-effect, not just mechanics:**
   - What problem, bug, or requirement motivated this change? (Infer from code context, TODO comments removed, error handling added, tests changed, etc. — do not invent a motivation that isn't supported by the diff or conversation.)
   - What is the direct effect of the change (behavior before vs. after)?
   - What are the second-order effects — other files/callers/tests that had to change as a consequence, or risks introduced?
   - If the true motivation genuinely isn't recoverable from the diff or context, ask the user in one short question rather than fabricating a reason.

4. **Draft the message using this structure:**

   ```
   <type>: <concise imperative summary, ≤70 chars>

   <Why this change was needed — the problem/constraint/motivation>

   <What changed and how it addresses the why — the mechanism>

   <Consequences: what this affects, unblocks, or what follow-up
   remains, if any>
   ```

   - `<type>` follows the existing repo convention observed in step 1 (this repo uses free-form prefixes like `feat:`, `fix:`, `refactor:`, `docs:` — match whatever's actually there, in whatever language the repo uses).
   - Body wraps at ~72 chars, blank line between paragraphs.
   - Write in the same language the repo's recent commit messages use (this repo mixes Turkish and English — mirror the nearest precedent, or ask if genuinely ambiguous).
   - Do not pad with a rewritten checklist of every changed file — that's what the diff is for. Prose should focus on reasoning a diff can't convey on its own.
   - Never fabricate ticket numbers, author names, or motivations not evidenced by the diff/conversation.

5. **Show the drafted message to the user before committing.** Only run `git commit` after the user confirms — do not commit silently as a side effect of drafting. Use a heredoc for the `-m` body so formatting survives:

   ```bash
   git commit -m "$(cat <<'EOF'
   <drafted message>

   Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>
   EOF
   )"
   ```

6. If the user only asked for the message text (not a commit), just output the drafted message — do not stage or commit anything.

## Guardrails

- Never use `--amend`, `--no-verify`, or force operations as part of this skill.
- Never `git add -A` / `git add .`; stage named files only, and call out anything that looks like a secret or credential before staging it.
- If a pre-commit hook fails, fix the underlying issue and create a new commit — do not bypass the hook.
