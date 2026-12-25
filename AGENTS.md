# Goldfish Syndrome project instructions

This directory is both the Unity project root and the Git root.

## Start every Goldfish task here

1. Check the working tree and relevant staged and unstaged changes. Preserve other people's edits, unsaved scenes and running Play sessions.
2. Read the [project card](Docs/Development/Project.md) and the **entire [architecture migration plan](Docs/Development/ArchitectureMigration.md)** before doing any project work. Read both on every task, including follow-ups, reviews, planning and documentation, even if a previous session covered them.
3. Read the relevant local guides below and the code and documentation nearest the task. Check the current entry points, state owners, lifetimes and actual versions. Distinguish current implementation, design targets and verified behavior.
4. Follow the current user request and repository conventions ahead of general advice. Use the plan for context. Only work on the requested scope. When migration work changes a phase, update its status, evidence and next step in the plan. Leave unrelated phases alone.

## Language

- Converse with the user in Chinese, including progress updates, questions and reviews. Keep code and API names in their original form.
- Default to English for project files and technical writing, including documentation, code identifiers, comments, quoted examples, internal string literals, developer logs, tests and commit messages.
- Use Chinese for all user-facing Unity Editor labels and guidance, including Inspector labels, enum display names, buttons, menus, tooltips, validation messages and tool instructions. Keep underlying field names, serialized keys and internal diagnostics in English. Use display metadata to localize existing fields without renaming them.
- Preserve verbatim source quotations, existing identifiers, serialized values, paths and authored content where exact wording matters. Keep player-facing text in the existing localization or content pipeline. Preserve both Chinese and English versions, placeholders and script command spellings. Avoid bulk translation or renaming as a side effect of unrelated work.

## Project boundaries

- Before installing, importing or updating any official editor package, CLI, MCP or other development tool, describe its name, purpose, scope and likely changes and obtain the user's consent. Each approval covers only the listed items for that operation. Use installed tools normally within an authorized task.
- Enter through `Assets/Scenes/Main Menu.unity` and continue to `Game Scene`. Work through the existing `VisualNovelSO`, conversation queue, logical lines, command registry and uGUI routes. Preserve exact path case and bilingual pairings.
- Play can write into the repository. Protect saves and screenshots in `Assets/Appdata/` and preferences and gallery data in `Assets/gameData/`. Preserve support for both input systems, Play reload behavior, background policy and hand-authored content.
- Read the project copies of the relevant `SKILL.md` files directly. User-level guides with the same names may have different defaults. Discovery tools and other game directories are unnecessary.

| Task | Read first |
| --- | --- |
| Routine changes, troubleshooting and review | [Coding rules](Docs/Development/Skills/coding-rules/SKILL.md) |
| Project context, design and playtesting | [Project context](Docs/Development/Skills/game-project-context/SKILL.md) · [Development roles](Docs/Development/Skills/game-development/SKILL.md) · [Design](Docs/Development/Skills/game-design/SKILL.md) |
| Systems, editor and tool connections | [Architecture](Docs/Development/Skills/unity-game-architecture/SKILL.md) · [CLI recovery](Docs/Development/Skills/unity-editor-cli-recovery/SKILL.md) |
| Dialogue advancement, history, menus and desktop support | [Input checks](Docs/Development/Skills/unity-playmode-input-tests/SKILL.md) · [Desktop](Docs/Development/Skills/pc-games/SKILL.md) |
| Character art, backgrounds, composition and imports | [2D layers](Docs/Development/Skills/2d-games/SKILL.md) · [Art direction](Docs/Development/Skills/game-art/SKILL.md) · [Art delivery](Docs/Development/Skills/unity-art-workflow/SKILL.md) |
| Presentation, transitions and audio | [Tweens](Docs/Development/Skills/unity-scene-tweens/SKILL.md) · [Texture effects](Docs/Development/Skills/unity-vfx-from-texture-pack/SKILL.md) · [Audio](Docs/Development/Skills/game-audio/SKILL.md) |

## Scope and verification

- Make small changes directly. For larger systems, first describe player intent, ownership, data flow, Inspector controls, persistence, failure handling and acceptance. Ask only about consequential decisions that the project cannot resolve.
- Proceed directly with planning, design, documentation and read-only reviews. Once implementation yields something testable, check for a test choice for the current task or an applicable standing preference. If neither exists, ask once in Chinese whether the user wants Codex to test automatically or will test manually. Wait for an explicit choice before testing. Carry it through changes and retries for that task.
- **Automatic** — Use the smallest effective check through the existing workflow.
- **Manual** — Implement the requested change and provide a checklist with scenes, actions, expected behavior and edge cases. Do not create or run automated tests, scripted acceptance checks, isolated checks, lint or document validators. Do not install test dependencies.
- Both modes allow saves and imports required for actual changes. Compilation alone cannot establish runtime behavior. See [acceptance routes](Docs/Development/Checks.md).

## Implementation and authoring

- Separate definitions, mutable runtime data and persistent records where needed. Let presentation consume rule results. Use existing interfaces, events or data channels between systems. Avoid extra frameworks, global singletons or assemblies added solely to follow a template.
- Match neighboring C# style. Respect existing device and action ownership. Inspect menu, dialogue and gameplay routing together. Reuse the project's UI, rendering, resource, audio and save adapters. Check actual references before assuming a plugin is in use.
- Make tuning controls discoverable in the Inspector, prefabs and scenes. Preserve manual values, GUIDs, `.meta` files, field compatibility, persistent IDs and path references. Prefer Editor APIs for assets. Tools need Undo, correct dirty flags, preview restoration and explicit save scope. Generators write only their own outputs. See [authoring and data](Docs/Development/Authoring.md).
- Measure hot paths before optimizing. Avoid unnecessary lookups and allocations. Release subscriptions, materials, temporary objects, asynchronous requests and input resources. Account for static state and repeated Play sessions when domain reload is disabled.

## Tools and delivery

- Use the filesystem for code and documentation. For supported Editor tasks, prefer [Unity CLI and Pipeline](Docs/Development/UnityCLI.md). Target this Unity root and check available commands and parameters each time. Preserve running sessions and logs. Never discard work or reload a scene to resolve a connection issue.
- Use the [design record](Docs/Development/Design.md) to distinguish rule correctness, feel and content coverage. Report changed locations, actual steps, observations, remaining risks and pending checks. Report builds, standalone smoke checks and Editor results separately.
- Follow [version control](Docs/Development/VersionControl.md). Do not independently commit, push, migrate, upgrade unrelated dependencies, clear shared caches, upload logs or deploy. Restore only temporary state introduced by this task.
