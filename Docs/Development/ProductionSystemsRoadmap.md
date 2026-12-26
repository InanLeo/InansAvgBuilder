# Goldfish Syndrome production systems roadmap

**Planning baseline** · Develop `b177ae2`. The [migration plan](ArchitectureMigration.md) owns phase status and release gates. This roadmap records the required design workflow and proposes how to deliver it. It does not authorize implementation, content conversion, production writes or a change of runner.

| Decision | Scope |
| --- | --- |
| **Required workflow** | Select a dialogue line in Director Workbench, choose **从这里试玩**, and take control at the verified point in Unity Game View. This requirement has been relayed to the Workbench team. |
| **Proposed architecture** | Prevent invalid commands, bindings and mixed content versions during authoring and publication. Derive diagnostics and resource impact from the same contracts. Validate each step before adoption. |
| **Deferred** | Reconsider bilingual review handoff and a verification evidence registry only if production experience justifies them. |

## Starting point

At the baseline, [production playback](Project.md) uses `ConversationManager`. P4 shares command definitions and source projections with tooling. P5a–P5c passed bounded, opt-in Editor trials. The [legacy comparisons](LegacyContracts.md) document unresolved inputs. Full-route playback on the new runner remains open.

The Workbench branch at `1a97a36` supports draft editing and local rehearsal. Apply changes the in-memory draft. Export writes a separate copy under `Library/GoldfishWorkbench/Exports`. The isolated P6a trial at `4059f26` covers actor and dialogue targets. Neither branch establishes arbitrary Game View entry or complete save restoration at this baseline.

## 1. Prevent invalid content at the point of creation

### One command contract

Keep the bilingual text files authoritative and support external editing. Use the P4 `CommandCatalog` registrations and `CommandProjection` for structured fields, generated text, review and build checks. Extend a definition beside its handler when a range, target type or wait rule is missing. Never infer those rules from the control a designer happens to use.

- Offer one value per named parameter and only compatible targets. Generate layer speed with `-spd` or `-speed`. Preserve the distinction between `wait` and `Wait`.
- Reparse each edit. Compare scope, receiver, effective arguments, wait behavior and neighboring calls. Keep compound calls on their original physical line because moving a call to another line can change dispatch timing.
- Allow incomplete drafts. Keep unchanged legacy exceptions visible and preserve their exact bytes. A new duplicate flag, unresolved static target or silently ignored required value blocks promotion. Never promote an unsupported operation to a new execution path simply because the legacy reader accepted it.

**First check.** Recreate the duplicate layer parameter at Natasha 292 in a disposable candidate. Structured entry should prevent it. Raw entry should identify both positions before promotion. A no-op round trip must preserve the original exception without guessing the intended layer.

### Encoding, import and publication

Use strict UTF-8 for newly authored scripts. Preserve the original encoding, BOM, terminators, token spelling and path case of existing files, including round-trippable CP936 sources. Keep the `_eng` pairing and allow translated lines to split or merge. Any conversion needs separate review.

1. **Stage** the candidate against a known source revision. Reject a stale base or lossy encoding without discarding the draft. Keep the current production files intact.
2. **Import in isolation** and compare the intended text, actual `TextAsset.text` and parsed speakers, segments, placeholders, commands and resource keys. `FileManager.ReadConversation` reads text and identifies the edition from imported bytes. A disk round trip alone cannot establish what a player sees. Use the English Natasha vibration keys at rows 30, 119 and 326 as controls.
3. **Validate the whole candidate.** Pin both locales, resource keys, imported versions, parser and command contracts, required asset identities and the reviewed segment manifest. Recheck at import and before build. `DialogueSegmentMap.TryCreate` rejects the entire map on failure. Preserve the read ledger. Reuse an identity only with verified meaning, branch and segment evidence. Leave ambiguous splits, changed text and unknown sources uncredited. Never transfer credit across languages by line number.
4. **Publish as one unit, once supported.** First make `StartingFile`, authored `Load`, resource resolution and map loading consume the same immutable edition for the lifetime of a session. Then validate a complete version off to the side and atomically select it for new sessions. Two separate file replacements can expose a mixed version. Until every reader participates, limit this work to isolated staging. Retain the previous complete version and the legacy load route.

**Release check.** Change only a stage cue in Yuri. Verify a previously read segment in another chapter still resolves after a cold restart with the reviewed candidate. Interrupt staging and activation separately. Each restart must select a complete old or new edition. A failed load must preserve the active session, original slots, previews and profile. Never repair an old save by guessing a shifted coordinate.

## 2. Bind characters and assets by identity

Extend the existing `CharacterConfigSO` entries with immutable definition IDs and direct prefab references. Keep the existing sprite and material dictionaries. Generate lookup and reverse-reference indexes from these sources. A separate editable character database would create a second place to maintain every binding.

| Concept | Proposed rule |
| --- | --- |
| Definition | One stable ID identifies a configuration and its prefab. Reordering entries cannot change the selected definition. |
| Actor instance | A declaration binds an instance to a definition in the active story context. Commands target that instance. Multiple instances may share a definition. |
| Display label | A speaker label may change with presentation or locale. Keep the instance address independent of the displayed name, as in `HondaL as Honda`. |
| Asset and layer | Select typed Unity references. Verify GUID and local file ID for sub-assets in the Editor, then resolve through validated runtime references. Check the actual prefab layers, including Little Tsumugi's layer 3. |

**Legacy transition.** Today configuration lookup can take the first name or alias match, while prefab loading separately uses the casting name. Capture the effective pair before migration. Route old spellings through a compatibility adapter, preserving existing behavior on the legacy path. Require explicit review for collisions, changed first matches or unresolved scope. Keep legacy IDs and references valid for old saves. Never bulk-rename the authored files.

**Impact and limits.** On a config, prefab or resource change, compare resolved bindings before and after, including unchanged scripts in both languages. Show affected locations, previous and proposed targets, and unresolved uses. Exercise an alias reorder where both sprites still load. Detect the change of actor. Keep `Honda Mon.Hide()` at Tsumugi 331 distinct from the earlier `Honda Mom` declaration. Do not autocorrect it.

Resolve genuinely dynamic targets at execution before applying effects. Stop an unsafe operation with a source location. Missing external assets require resolution before release. A valid but unintended expression, ambiguous translation or timing choice needs human review.

## 3. Play from a selected line in Director Workbench

The designer selects a line or segment and chooses **从这里试玩**. The Workbench owns the request, progress, cancellation and handoff. **预演本段** remains a local projection. Only the real game session in Unity Game View can report arrival.

### First delivery · replay the actual route

1. **Confirm the edition.** Show **已保存版本** or **当前草稿**, language, chapter, segment and any route decisions. For draft play, stage the selected revision in the isolated project and confirm its imported version on the live route. If that path is unavailable, disable draft play and offer the saved version explicitly. Never substitute it silently. A raw in-memory conversation can bypass import and lose verified origin.
2. **Protect the workspace.** Start with a visible, isolated Editor managed by the Workbench and a disposable profile. Keep slots, screenshots, settings, gallery and read credit separate. Preserve the author's draft, unsaved scenes and any existing Play session. Refuse to run if isolation cannot be verified. Same-Editor hosting requires demonstrated write isolation, draft recovery across reload and safe teardown.
3. **Replay** from Main Menu through Game Scene with the selected locale and one production executor. Use normal advancement at legal waits. Disable Auto and Skip for the handoff. Follow only explicit route choices and inputs. Derive variables through normal execution. Pause for missing decisions. Never fabricate a variable, set the cursor directly or replace the production starting file.
4. **Verify and hand over.** Match the live `DialogueOrigin` and `CurrentSegment` against the requested resource, version, locale, branch path, source line and part. Check required state, completed reveal and a valid input wait. Retire the driver, clear pending automated input, require fresh confirmation and focus Game View. Report the actual stop. Cancellation must retire only this request and its owned session.

| Selection | Required behavior |
| --- | --- |
| Yuri 71 | Arrive at the completed speech wait. The designer's next input starts the normal sequence containing the move at 76 and Asako's entrance at 81. |
| Natasha 35 | Allow selection of the confirmation within the appended message. Preserve the visible prefix and stop before consuming that confirmation. |
| Yuri 29 or Natasha 469 | For an automatic transition without a verified stop, offer **停在上一处可操作位置** and identify that location. Let the designer watch the transition at normal speed. Never label it an exact arrival. |
| Unknown branch, changed source or mismatched state | Stop with the reason. Request a route decision or offer a fresh replay. Never continue on a different edition. |

A second request may continue forward only from a verified compatible wait on the same edition and route. Otherwise restart. First compare three independent Yuri arrivals with uninterrupted play, including the first manual advance. Repeat in each locale. Check cancellation, a wrong edition and an unresolved choice separately. Record time to control and manual effort separately.

### Faster entry after P6 and P7

Cache only confirmed, resumable points. Validate the edition, upstream dependencies, locale, route, variables, return stack, visible and next positions, pending decisions and stage state. Include hidden actors, layers, memory mode and sustained audio. Restore the nearest compatible earlier point, then replay the remaining steps. Avoid repeating one-shot effects or variable writes. Invalidate incompatible snapshots and fall back to normal replay.

Require equivalence with uninterrupted play at the target and on the next action before enabling this shortcut. A useful failure case is restoring during Honda's dialogue and returning to a visible Yuri with memory mode off.

## Rollout and deferred decisions

| Dependency | Next decision |
| --- | --- |
| P4 | Share typed authoring and import checks. Establish original bindings and compare candidates without touching production data. |
| P5 | Pilot saved-edition replay on the current route. Use verified step and operation ownership as runner coverage grows. Keep one progress writer per session. |
| P6–P7 | Prove presentation and complete restore equivalence before caching entry points. Keep old saves recoverable and test interrupted publication. |
| P8 | Consider switching defaults only after both locales, all four chapters, legacy compatibility and rollback pass the [acceptance routes](Checks.md). Keep Editor, standalone and human observations separate. |

**4. Bilingual audit and handoff · deferred.** Revisit if repeated cross-day review becomes costly. Compare two rounds of edits with ordinary diffs. Require one-to-many pairing, reopening on context changes and no missed revisions. The review record must never become a second source of dialogue.

**5. Verification evidence registry · deferred.** Revisit if conflicting results across revisions recur. A trial must distinguish old trace replay, current Editor execution and standalone builds. Reject mismatched content, code or build evidence. Measure time saved before automating test selection.
