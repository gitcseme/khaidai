---
name: next-issue
description: "Take one GitHub issue of this repo from plan to an open PR into develop: branch, plan, implement test-first, commit, push, open the PR. Use when asked to work the next issue, or a given issue number, end to end."
argument-hint: "[issue-number]"
---

Take **one** issue from branch to an open PR, without stopping for approval. The PR is the user's review point. Then stop: the user merges.

## 1. Pick the issue

With an argument, that number is the issue. Without one, take the lowest-numbered issue that is open, unblocked and unclaimed:

- open: `gh issue list --state open --label ready-for-agent --limit 200 --json number,title`
- unblocked: `gh api repos/gitcseme/khaidai/issues/<n> --jq .issue_dependencies_summary.blocked_by` is `0`. This counts open blockers only.
- unclaimed: no open PR from a branch starting `khaidai#<n>-` (`gh pr list --state open --json headRefName`)

If the issue you were given is closed, blocked or claimed, report why and stop. With no argument and no unblocked issue left, report that and stop.

Done when you have stated `#<n> <title>`.

## 2. Branch

The working tree must be clean. Otherwise report it and stop.

```sh
git checkout develop && git pull --ff-only
git checkout -b "khaidai#<n>-<title>"
```

Build `<title>` from the issue title: lowercase it and turn spaces into hyphens. Keep all other characters, e.g. `khaidai#6-option-groups,-line-notes-and-frozen-round-lines`.

## 3. Plan

Read:
- the issue with its comments: `gh issue view <n> --json number,title,body,comments`
- the sections of `.scratch/mvp/spec.md` it names
- `GLOSSARY.md`
- the ADRs in `docs/adr/` that touch the area
- the code the work will change, read in full

Before any Guest app work, also read `web/guest/AGENTS.md`.

Write the plan in the conversation. Done when it has:

- **every acceptance criterion** mapped to the changes that meet it: modules, endpoints, migration (with row-level security for any new Restaurant-owned table), `api-client` types, UI
- **the seams under test**, each with a one-line note on what it catches:
  - backend tests in `backend/tests/Khaidai.Api.Tests`, through the harness actors
  - one Playwright spec in `web/e2e/tests` that walks the feature through the apps

These seams are the pre-agreed seams. Go straight on to step 4.

## 4. Implement

1. **Build test-first.** Invoke the `mattpocock-skills:tdd` skill and build in vertical slices, red → green, at the seams from step 3.
2. **Check as you go.** Run single test files (`dotnet test backend --filter "FullyQualifiedName~<Class>"`) and `cd web && npm run typecheck` regularly.
3. **Run the full suites.** At the end run `dotnet test backend` and `cd web && npm run e2e`. The e2e run needs `docker compose up -d postgres`.
4. **Review.** Invoke the `mattpocock-skills:code-review` skill against `develop` and fix every finding it confirms. Rerun the suites that the fixes touch.

Done when every acceptance criterion is met and the typecheck, the backend suite and the e2e suite are all green.

If a suite stays red and you can't fix it, leave the work uncommitted. Report what fails, with its output, and stop.

## 5. Commit and push

- **Subject:** `<Issue title> (#<n>)`
- **Body:** a few prose paragraphs on what users can now do and what changed underneath, including any migration. Follow the earlier commits on `develop`.
- End the message with the commit attribution line for this session.

```sh
git push -u origin HEAD
```

## 6. Open the PR

Invoke the `mattpocock-skills:pr` skill to write the body. It must:
- start with `Closes #<n>`
- name the seams under test
- end with the PR attribution line for this session

```sh
gh pr create --base develop --title "<Issue title> (#<n>)" --body-file <file>
```

Done when the PR is open. Report its URL and stop.
