---
name: issue-worktree
description: "Work a GitHub issue of this repo in its own git worktree: create the worktree and the issue's branch from fresh develop, give it its own ports and database so it runs next to other checkouts, then hand over to next-issue to take it to an open PR. Also cleans up a finished issue (`cleanup <issue>`): removes its worktree and database, then completes the GitHub issue by removing `ready-for-agent` and checking off the acceptance criteria its PR met. Use whenever the user gives a GitHub issue link or number and mentions a worktree, wants to work an issue in parallel or in isolation, or says to start an issue without touching the current checkout."
argument-hint: "<issue-link-or-number> | cleanup <issue-number>"
---

Give one issue a worktree of its own, then run `next-issue` in it. The worktree runs the whole stack next to any other checkout: its own ports and its own database, set in a gitignored `.env.local` (README, "Run a second checkout side by side"). Nothing this skill sets up is tracked by git, so none of it can reach a commit or a push.

With `cleanup <n>` as the argument, skip to [Clean up](#clean-up).

## 1. Read the issue

Take the number from the argument: `https://github.com/gitcseme/khaidai/issues/42`, `#42` and `42` all mean issue 42.

```sh
gh issue view <n> --json number,title,state
```

Stop and report if the issue is closed, or if `.claude/worktrees/<n>` already exists. For an existing worktree, tell the user to continue there or to run `cleanup <n>` first.

Build the branch name as `next-issue` does: `khaidai#<n>-<title>`, with the title lowercased and spaces turned into hyphens, other characters kept.

Done when you have stated `#<n> <title>` and the branch name.

## 2. Create the worktree

Run git from the main checkout, also when this session already sits in another worktree:

```sh
main="$(dirname "$(git rev-parse --path-format=absolute --git-common-dir)")"
git -C "$main" fetch origin develop
git -C "$main" cat-file -e origin/develop:web/local-checkout.mjs
git -C "$main" worktree add --no-track -b "khaidai#<n>-<title>" "$main/.claude/worktrees/<n>" origin/develop
```

- The `cat-file` check fails if `develop` doesn't read `.env.local` yet (PR #47). Then stop: without it the worktree would collide with the main checkout's ports and database.
- If the branch already exists, locally or on `origin`, stop and report it. Someone may be working on it.
- `--no-track` keeps `origin/develop` from becoming the branch's upstream; `next-issue` sets the real upstream when it pushes.

`.claude/worktrees/` is gitignored, and git keeps the worktree's bookkeeping inside `.git/worktrees/`, so the main checkout's `git status` stays clean.

## 3. Set it up to run locally

Everything in this step is local-only and gitignored.

1. **Ports and database.** Write the worktree's `.env.local`:

   ```sh
   node "$main/.claude/skills/issue-worktree/scripts/pick-ports.mjs" <n> > "$main/.claude/worktrees/<n>/.env.local"
   ```

   The script gives the worktree ports of its own, stable per issue, and moves any port that's in use or claimed by another worktree. The worktree always gets its own ports, even when the usual ones are free right now: the main checkout may start its apps later, and Playwright would then silently reuse the wrong servers. The database is `khaidai_<n>`, which the API creates and seeds on first start, so a migration on this branch can't break another checkout.

2. **Postgres.** `docker compose up -d postgres`. The compose file names its project, so this reuses the one shared container.

3. **Dependencies.** In the worktree: `cd web && npm ci`, then `dotnet tool restore` at its root. Use `npm ci`, not `npm install`: `npm install` can rewrite `web/package-lock.json`, and that noise would land in the issue's commit.

4. **Prove it's clean.** `git -C "$main/.claude/worktrees/<n>" status --short` prints nothing.

If running locally ever needs a change to a tracked file, don't make it. Find a gitignored way, such as a new `.env.local` key. If none exists, stop and tell the user what's needed. A hidden edit to a tracked file can hide the issue's real changes to that file.

## 4. Move into the worktree

Call `EnterWorktree` with `path` set to `$main/.claude/worktrees/<n>`. From now on, every command runs in the worktree.

## 5. Hand over to next-issue

Invoke the `next-issue` skill with this argument, filled in:

> `<n>`. This session is already in a worktree, on branch `khaidai#<n>-<title>`, freshly cut from `origin/develop`. Skip step 2 (Branch): don't check out `develop`, because the main checkout holds it. The gitignored `.env.local` moves this worktree's apps to ports `<api>`, `<guest>` and `<staff>` and to database `khaidai_<n>`. Leave it alone, and in e2e specs use the URLs from `web/e2e/tests/apps.ts`, never a `localhost` port.

`next-issue` takes the issue to an open PR, or stops and reports why.

## 6. Report

After `next-issue` ends, report its outcome and:

- the worktree's path and branch
- the apps' URLs: Guest `http://localhost:<guest>/t/demo-7`, Staff `http://localhost:<staff>/kitchen`, API `http://localhost:<api>`
- how to clean up once the PR is merged: `/issue-worktree cleanup <n>`

Keep the worktree and its database: the user may run the branch to review the PR.

## Clean up

`cleanup <n>` removes issue `<n>`'s worktree, its database and, once merged, its branch. Then it completes the GitHub issue.

### Remove the worktree

If `.claude/worktrees/<n>` is already gone, skip to [Complete the issue](#complete-the-issue): the user may run `cleanup <n>` again only to finish the issue.

1. If this session is in that worktree, call `ExitWorktree` with `action: "keep"`.
2. Read the branch: `git -C .claude/worktrees/<n> branch --show-current`.
3. Check what would be lost. Stop and ask the user before going on if any of these hold:
   - `git -C .claude/worktrees/<n> status --short` lists changes
   - `git -C .claude/worktrees/<n> log --oneline @{u}..` lists unpushed commits, or the branch has no upstream
   - `gh pr list --state all --head "<branch>" --json number,state` shows no merged PR
4. Remove the worktree from the main checkout: `git worktree remove .claude/worktrees/<n>`. On Windows this fails with `Permission denied` while any process still works inside the folder: an app started from it, or a shell whose current folder is in it. Git has then already unregistered the worktree and deleted most files. Ask the user to stop what still runs there, then delete the leftover folder with `rm -rf .claude/worktrees/<n>`.
5. Drop the database from the main checkout: `docker compose exec -T postgres psql -U khaidai -d postgres -c "DROP DATABASE IF EXISTS khaidai_<n> WITH (FORCE)"`.
6. If the PR is merged, delete the local branch: `git branch -D "<branch>"`. The remote branch is GitHub's to delete on merge.
7. `git worktree prune`.

### Complete the issue

Complete the issue only once its PR is merged. Without a merged PR, stop after removing the worktree and say why.

1. **Read the issue and its merged PR.**

   ```sh
   gh issue view <n> --json state,labels,body
   gh pr view <pr> --json title,body,files
   gh pr diff <pr>
   ```

2. **Judge each acceptance criterion.** The criteria are the `- [ ]` lines under `## Acceptance criteria` in the issue body. A criterion is met when the merged PR's code or tests show it, not when the PR description only claims it. For each one, note the file or test that shows it. When the diff alone doesn't settle a criterion, read the code on `origin/develop` with `git show origin/develop:<path>`.

3. **Check the met criteria.** Change `- [ ]` to `- [x]` for each met criterion, and leave every other line of the body as it is. Keep the body file in the session's scratchpad, never in the repo:

   ```sh
   gh issue view <n> --json body --jq .body > "<scratchpad>/issue-<n>.md"
   # edit the checkboxes in that file
   gh issue edit <n> --body-file "<scratchpad>/issue-<n>.md"
   ```

4. **Remove the label.** `gh issue edit <n> --remove-label ready-for-agent`. If the issue doesn't carry it, go on.

5. **Close the issue.** A PR that says `Closes #<n>` has closed it already. If it's still open and every criterion is met, run `gh issue close <n> --reason completed --comment "Done in #<pr>."`. If any criterion is unmet, leave the issue open and ask the user whether to close it or open a follow-up issue.

### Report the cleanup

Report what you removed and anything you left in place. For the issue, list each acceptance criterion as met, with the file or test that shows it, or as unmet, with what's missing. Then state whether the issue is closed and whether the label is gone.
