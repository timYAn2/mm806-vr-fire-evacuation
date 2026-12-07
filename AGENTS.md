# MM806 Final Project — Shared Agent Instructions

This file is read by Codex (AGENTS.md) and by Claude Code (via CLAUDE.md, which imports it).
Keep project-wide rules here so both agents follow the same instructions.

## Project
An Affordable Unity-Based VR System for Residential Fire Evacuation Training (MM806, University of Alberta, Fall 2026).
Full brief: `../MM806_Final_Project_Prompt.md`.
Communicate with the team in Chinese; course-facing UI, README, report, slides and figures in English.

## Repository layout and worktrees
- One Git repository, several working directories (git worktree):
  - `mm806/FinalProject` — branch `main`, used by Codex
  - `mm806/FinalProject-claude` — branch `claude/work`, used by Claude Code
- Work only inside your own worktree. Do not edit files in the other agent's folder.
- Merge into `main` from the `FinalProject` folder (`git merge claude/work`) after reviewing the diff.
- `../Assignment 1` and `../Assignment 2` are finished coursework: read-only reference.

## Collaboration rules
- One Unity scene or prefab has exactly one editor at a time. Record ownership in `docs/ownership.md` before editing a scene/prefab.
- Commit small, focused changes with clear messages; commit before handing work to the other agent.
- Never commit Unity `Library/`, `Temp/`, `Logs/`, `UserSettings/`, builds, or zip files (see `.gitignore`).
- Always keep `.meta` files together with their assets.
- Participant/research data with personal information goes in `data/raw_participants/` (git-ignored).
