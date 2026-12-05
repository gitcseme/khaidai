# CLAUDE.md

## Agent skills

### Issue tracker

Issues are tracked in GitHub Issues (gitcseme/khaidai) via the `gh` CLI; older decision records stay under `.scratch/`. See `docs/agents/issue-tracker.md`.

### Triage labels

Default vocabulary: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.

## Git flow

- **Branches:** create every branch from an up-to-date `develop`, never from `master`.
- **Branch name:** `khaidai#<ticket-number>-<title>`, where the ticket number is the GitHub issue number and the title is the issue title in lowercase with hyphens instead of spaces (git doesn't allow spaces), e.g. `khaidai#1-walking-skeleton-one-round-reaches-the-kitchen`.
- **Pull requests:** target `develop`.
