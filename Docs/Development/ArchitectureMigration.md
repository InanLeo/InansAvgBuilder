# Goldfish Syndrome architecture migration

**Status** — Milestone A checklist complete with known baseline defects. Windows x64 build passed. Interactive P1 player checks and human review remain pending. P2 objective exit passed in isolated Editor Play Mode. P3 menu ownership, manual reveal and advance, Auto pause, manual takeover, history, choice, text entry and held confirmation across scenes are verified in isolated Editor Play Mode. Text speed, Skip Unread, preference restoration and Inspector diagnostics passed automated checks. P3 remains open. P4 now has a shared read-only command catalog, source projections and verified identity and profile persistence checks. Content decisions and execution gates remain open. P5a has a bilingual, Editor-only opening trial. Production remains on the legacy path. P5a–P5c sample gates passed in isolated Editor sessions. The supported windows are bounded. P6 actor, dialogue, visual and sustained audio targets are now confirmed together in isolated runner samples. General chapter coverage and P7–P8 remain open.

**Next proposed work** — Complete the desktop acceptance checks in the [Skip handoff](#skip-unread-and-preference-restoration-at-b92cea0-2026-12-26-utc) when authorized. Use the [P4 command contract](#shared-command-contract-at-06df63e-2026-12-26-utc) for read-only authoring diagnostics and separate unresolved calls from any runner trial. Keep the [P5a opening](#p5a-isolated-opening-at-b748b4f-2026-12-26-utc) and [P5b branch sample](#p5b-flower-choice-at-0b21365-2026-12-26-utc) isolated. Keep the [P5b mixed sample](#p5b-mixed-branches-and-authored-input-at-608d004-2026-12-26-utc) and [P5c command harness](#p5c-operation-ownership-and-chapters-at-5199ffe-2026-12-26-utc) as controls. Build a detached P7 memory candidate using the [combined runner trial](#combined-runner-and-stage-trial-from-6048f53-2026-12-26-utc) and the existing P5 branch controls. Run the retained Milestone A player check when the desktop is available. The first recommended stopping point for content development is the end of P3.

Read this plan and the [project card](Project.md) at the start of every Goldfish task. The card describes the existing game. This document describes the target architecture, the migration order and the evidence needed to change the default path. Check the current code and working tree before relying on either. The user's request determines the task. Reading this plan does not start a migration, authorize an installation, select a test mode or authorize a commit.

When migration work changes a phase, update its status, evidence and next step here. Keep implemented behavior, verified behavior and open design decisions separate.

**Language.** Write code, comments, internal diagnostics and technical documents in English. Use Chinese for conversation and user-facing Unity Editor text, including Inspector labels, enum display names, buttons, menus, tooltips, validation messages and tool instructions. Preserve serialized keys and authored dialogue in their original languages. Route player-facing text through the existing bilingual content pipeline.

[Project instructions](../../AGENTS.md) · [Authoring](Authoring.md) · [Acceptance routes](Checks.md) · [Design review](Design.md) · [Version control](VersionControl.md)

## Delivery map

Keep the demo playable between changes. Protect player progress first, then make it possible to write and test story content without rebuilding the presentation stack.

| Milestone | Phases | Deliverable | Main risk |
| --- | --- | --- | --- |
| A — Safe maintenance | P0–P1 | A reproducible baseline and safe slot operations on isolated data | Damaging existing saves |
| B — Stable demo | P2–P3 | Clean session boundaries and predictable input across menus, history and reading modes | Late callbacks affecting a new session |
| C — Story execution | P4–P5 | Author diagnostics and an independently testable story runner | Changing the meaning of old scripts |
| D — State restoration | P6–P7 | A stage snapshot that resumes the correct story position | Losing hidden state or replaying effects |
| E — Default switch | P8 | Both languages and all four chapters on the verified path, with a legacy import route | Removing a dependency used indirectly |

P0 precedes P1, P2 and P3 in order. Read-only P4 diagnostics can begin after P0. P5 requires both P3 and P4. P6 needs the execution results from P5. P7 needs the stage model from P6. P8 decides when the new path can become the default.

## Target architecture

Use the DOMUS approach to explicit dependencies and state ownership. Keep the existing Unity entry points and introduce each responsibility where it is needed.

```mermaid
flowchart TD
    Boot["GameBootstrap"] --> Session["GameSession"]
    Boot --> Services["Settings and profile"]
    Boot --> Bindings["Scene bindings"]
    Input["InputRouter"] -->|Intent| Runner["StoryRunner"]
    Script["Validated instructions"] --> Runner
    Session -->|Owns| Runner
    Runner -->|Commits targets| Stage["StageState"]
    Stage --> Views["Unity presenters"]
    Bindings --> Views
    Views -->|Completion| Runner
    Session -->|Snapshot| Save["SaveService"]
    Save -->|Validated candidate| Session
```

- **One owner per state.** A session has one execution path. An old entry point may forward a request once. A second parser may compare instructions in memory. Two runners must never advance the same story, apply effects, change variables or write files together.
- **Separate lifetimes.** Definition assets provide defaults. The current session holds mutable story data. Slots record resumable state. Settings and profile data survive session replacement. Scene objects own their temporary resources.
- **Preserve content.** Keep the engine, script language, resource paths, audio backend, uGUI, both input systems and hand-authored scene wiring. Preserve GUIDs, serialized field names, persistent IDs, asset references and callbacks. Extract responsibilities from the current classes. Avoid a second global framework or an assembly per feature.
- **Keep a working fallback.** Choose one execution path when opening a session. Trial P5–P7 with isolated data while the last verified path remains available. Switch paths by starting another session. Never replay an unsupported instruction with another runner mid-session.

### What stays and what changes

| Existing area | Treatment | Retain | Target responsibility |
| --- | --- | --- | --- |
| Main Menu, Game Scene, prefabs, uGUI, TMP, Animator, mixer and art | Keep | Scene order, authored values, assets and `UnityEvent` entries | Scene bindings connect existing components |
| `VisualNovelSO`, `CharacterConfigSO`, `DialogueSystemConfigurationSO` | Keep as definitions | Starting file, character mappings, fonts and presentation defaults | Treat definitions as read-only during play |
| Bilingual text, logical lines and commands | Keep the language | Exact spellings, aliases, placeholders, parameters and chapter exits | Share typed command definitions between parsing and validation |
| `DialogueParser`, `DL_*`, `TagManager`, `CommandDatabase` | Refactor | Segments, speakers, tags, registration and compatible syntax | Parse independently of the active save. Resolve dynamic values during execution |
| `MainMenu`, `VNManager`, `VNDatabaseLinkSetup`, `VariableStore` | Refactor | Existing entry points, Inspector references and external variable names | Create, replace and dispose of a session with its own variables |
| `PlayerInputManager`, `AutoReader`, `ChoicePanel`, `InputPanel`, menus | Rewrite input arbitration | General actions, keyboard, mouse, buttons and animations | Route an intent to one owner. Let the runner determine whether it is legal |
| `DialogueSystem`, `DialogueContainer`, `NameContainer` | Narrow the interface | Click handlers, name presentation, styles and continue prompt | Coordinate dialogue display and report completion |
| `ConversationManager`, `Conversation`, `ConversationQueue`, `LL_*` | Rewrite progression | `Say`, reusable parsing and expression rules, branch semantics | `StoryRunner` owns the cursor, waits, branch stack and return positions |
| `CommandManager`, `CommandProcess`, `CoroutineWrapper` | Rewrite scheduling | Compatible handlers and parameter names | Give each operation completion, fast-forward, cancellation and cleanup rules |
| `TextArchitect`, `CharacterManager`, `GraphicPanelManager`, `AudioManager`, `MemoryController` | Refactor by medium | Text animation, sprites, layers, transitions, mixing, filters and loading | Present confirmed `StageState` targets and release temporary resources |
| `HistoryState`, `HistoryNavigation`, `HistoryLogManager` | Rewrite capture and display restoration | History UI, log and 100-entry limit | Display past snapshots while live progress stays unchanged |
| `VNGameSave`, `SaveLoadSlot`, `FileManager`, `ScreenShotMaster` | Rewrite save and restore flow | Legacy decoding, slot UI, thumbnail display and reusable file operations | `SaveService` prepares candidates and writes slots. The session accepts a valid replacement |
| `VN_Configuration`, `GalleryConfig`, localization | Refactor | Language keys, font fallback, preferences, unlocks and existing menus | Keep settings and profile data independent of slot restoration |

## P0 — Establish a protected baseline

The plan was prepared against Unity `6000.3.8f1` on `Develop`. The original script review used `bdacc3a`. The repository was at `9942efe` when this plan was added. Record the actual revision, local changes, package versions, configuration, authored content and known issues again when implementation starts.

1. Record the last verified working path and how to return to it while preserving unrelated edits. Label unobserved behavior as pending. Starting or exiting Play can write preferences.
2. Identify and isolate every write location before exercising the game. Use disposable data and read-only copies where legacy samples are needed. Protect original data and unpaired previews.
3. Start the production route in Main Menu. Record expected behavior, observed behavior and differences for each sample below. Keep the branch fixture separate and preserve the production `StartingFile`.

| Scope | Current write location |
| --- | --- |
| Editor saves and previews | `Assets/Appdata/Save Files/` |
| Standalone saves and previews | `Application.persistentDataPath/appdata/Save Files/` |
| Settings and gallery | `Application.dataPath/gameData/` including `vnconfig.cfg` and `gallery.vng` |

The original filename inventory found 15 `.vns` files and 19 `.jpg` files, including four previews without a matching save. This count says nothing about the contents or integrity of individual slots.

| Sample | Exercise | Compare |
| --- | --- | --- |
| [Yuri opening](<../../Assets/_Main/Resources/Dialogue Files/Yuri event DEMO.txt>) | Shot19 to Shot20, single presses during and after printing, keyboard and click | Input consumption, wait and display order |
| Yuri memory sequence | Original Chinese lines 201–363, Yuri hides, memory starts, Honda appears, Yuri returns, memory ends | Hidden actor identity and full stage restoration |
| [Flower choice](<../../Assets/_Main/Resources/Dialogue Files/testing/Load2.txt>) | Each branch from identical initial values, repeated input and return to the parent | Exactly one variable change and one return |
| Honda and Natasha | Remove layers, interrupt a transition, replace a video | Stale layers, resource release and repeated effects |
| Both production languages | Yuri → Tsumugi → Honda → Natasha → `Mainsecene()` | Language pairing, chapter exits, return to menu and another new game |

**Exit.** Keep a repeatable record for [VN-01 through VN-05](Checks.md). Separate static inspection, Editor observations, standalone results and human review. Identify existing defects separately from expected behavior. Preserve original data.

**Fallback.** If any write path is uncertain, leave the live session and original files untouched and resolve isolation before exercising that path.

### P0 preflight at `a503e17` (2026-12-25 UTC)

Started on clean `Develop` including the three planning files. No staged or untracked changes or Git index lock. The existing Editor was idle with a clean scene and Play stopped. No game files changed. To reproduce, use the game files from this revision in a new disposable directory, leaving the current checkout and any later edits in place. No full playthrough has been verified in this session.

- Unity 6000.3.8f1, CLI 1.4.0 and Pipeline 1.1.0. Package lock: URP 17.3.0, uGUI 2.0.0, Input System 1.18.0, Localization 1.5.8, Addressables 2.8.1 and Test Framework 1.6.0. Desktop default 1920 x 1080, both input systems, background disabled, custom Play options disabled.
- Original Editor: `unity recompile` returned `up_to_date` (generation 2, failed and compilationFailed false). Console had zero errors and one warning before and after. No project test assembly identified. No Play in this checkout.
- Inventory by filename only: 15 saves, 19 previews, four unpaired images and an existing `vnconfig.cfg`. No slot contents inspected. Exclude both data directories and their sidecars from the copy. Use empty directories, no links and unique company and product names. Check the resolved paths before Play. `ConfigMenu.OnApplicationQuit` and `MainMenu.StartingGame` can save settings. Never copy test output back.
- Static findings before migration: `SaveLoadSlot.PopulatedDetails` calls `VNGameSave.Load(filePath,false)`, which assigns `activeFile` before checking activation. Overwrite uses the delete prompt key. Browsing reproduced below. Overwrite prompt not exercised.

| Route | Static evidence and repeatable comparison with [Checks.md](Checks.md) | Isolated Editor |
| --- | --- | --- |
| VN-01 | Main Menu button to Game Scene, then `VNManager` reads the Yuri asset (GUID `bc3b08ba5a6858b428d5c2253b193fe6`). Shot19 and Shot20 are on lines 2 and 5. Compare one press after printing with one during printing. | Chinese opening reached twice. One simulated advance under modified focus and device conditions. See the subsequent focused checks below. |
| Yuri memory | Chinese line 200 starts memory, 201 hides Yuri, 205 creates HondaL, 361 shows Yuri and 363 ends memory. Compare identity, visibility and restored layers. | See normal-speed return comparison below |
| VN-02 | In a separate Chinese session load `testing/Load2` without changing StartingFile. From 32/27, select each option independently with rapid repeated clicks. Expect 42/27 or 32/37 and one parent return. | Both branches observed below |
| VN-03 | After two entries, go back and forward, toggle the log and restore focus. Compare text, speaker, background, audio and the first subsequent advance. | Speaker mismatch reproduced. See focus and audio checks below |
| VN-04 | Use newly generated disposable slots. Browse and cancel, then compare an in-game load with a cold menu load including history, thumbnail and next line. | Editor paths compared below. Cold stage mismatch |
| VN-05 | All eight scripts present. Both chains link Yuri to Tsumugi to Honda to Natasha to `Mainsecene()`. Interrupt Honda layer clears and Natasha video replacement, check stale effects, return to menu and start again. | Both routes traversed. Media exceptions and cleanup observations below |

Isolated Windows Editor batch runs (audio disabled, no focus): checked both Editor paths and a distinct persistent directory under P0Isolation/GoldfishP00601 before Play. Dispatched a uGUI pointer click to the interactable Main Menu New Game button. Both runs reached Game Scene and the first Chinese line at cursor 2. The copy created its own vnconfig.cfg.

1. Default background policy: simulated Space at frames 19152–19206 produced no prompt or cursor change. This does not establish a foreground defect.
2. Control run only: enabled background processing, ignored focus, routed input to Game View and paired a virtual keyboard with PlayerInput. General/Next was enabled. Space down/up at frames 19484/19621 produced one prompt. Cursor 6 showed Asako's greeting at frame 29114 and remained there at readback. Repeat with normal settings and focus before accepting VN-01.

The first import reported an Editor SearchDatabase index exception. A TestDialogueFile class warning also appeared. Neither prevented scene entry. About nine minutes elapsed through preflight and the two runs, including import and input retry. No human review this batch.

Standalone build, actual persistent storage routing, cold launch and human pacing review remain pending. Keep P0 open and leave production data untouched until the outstanding checks are recorded.

### P0 focused Editor checks at `3385500` (2026-12-25 UTC)

Reused the isolated Windows copy with empty slots and its own generated preferences. Checked game scripts, scenes, input actions, VN configuration and dialogue samples against the checkout. Each case started in Main Menu with Game View focused, background play off, audio disabled and 1920 x 1080 output. Virtual mouse down and release crossed frames through the Input System UI module. The raycast hit New Game. A virtual keyboard paired to PlayerInput drove General actions. Cursor indices below are zero-based. These checks cover software input only.

- **VN-01, Chinese.** Space, Enter and a click on `ScreenClick` in separate runs at 1 of 19 characters each left the full first line waiting at cursor 2. After completion, Enter, Space and a second click respectively each advanced to cursor 6 with Asako's greeting. A separate Space after natural completion also advanced once. Pointer runs showed Shot19 before and Shot20 after. In the first pointer run, frames 1230 and 1531 preceded prompt events at 1232 and 1533. Readback at frame 2340 showed all five characters including punctuation.
- **Yuri memory.** After the opening, advanced with Space at prompts using 5x time scale. Yuri root ID -5712 was visible at 198, hidden at 216 with HondaL visible and memory overlay alpha 1, then visible again with HondaL hidden at the completed 364 line. The overlay began fading out at 362. Full layer restoration, final overlay alpha and normal-speed timing remain unverified.
- **VN-02.** In separate zh-Hans sessions after the opening, queued `testing/Load2` via `DialogueSystem.Say` without editing StartingFile. At cursor 9 with 32/27, clicked each option twice about 120 ms apart. Raelin yielded 42/27 at child start 19 and Stella 32/37 at start 23. Each matching narration remained stable for three seconds. One Space returned to parent cursor 27, queue depth one, with unchanged values. In a Raelin repeat the second click hit ScreenClick after the choice closed (frame 3977, 3 of 48 characters). A dialogue prompt fired at 3979. No duplicate reward or skipped narration observed. Record this input crossing into dialogue for P3.
- **VN-03, existing defect.** At Shot20 cursor 7 with three history entries, press Left then Right. The last history entry is the first segment of the current line. Returning restored the full question and Shot20 but changed the speaker from the bilingual unknown label to `0` in three of three runs. Confirmed in Game View screenshots. `DialogueData.Apply` assigns the saved speaker then calls `NameContainer.Show()`, whose default argument overwrites it. Backquote opened and closed the log. One Space reached cursor 8 with Asako. Focus loss and audio remain pending.

Six launches took about ten minutes including setup and review. Local evidence in the isolated copy includes `fg1.log` through `fg6.log`, the probes under `P0Evidence/` and `p0-live.png` versus `p0-restored.png`. No runtime source changes. The Editor SearchDatabase exception recurred. Next, check normal-speed stage restoration, focus and audio, then VN-04 on disposable slots and VN-05 in both languages. Standalone and human review remain open.

### P0 slot and cold restart comparison at `3385500` (2026-12-25 UTC)

**VN-04, Windows Editor.** Used the focused input setup above in the isolated copy. Began with an empty slot directory. Clicked through the actual menu, save, return and load buttons. Used Space at waits. Traversal used up to 6x time scale outside the sampled windows, with normal speed at save, load and the return from memory. Audio was disabled. No production slots were opened.

1. In Chinese, save slot 2 at the completed Honda line (cursor 216, Background09, memory alpha 1, 100 history entries). Advance to Asako at 218 and save slot 1. Both produced a save and a 480 x 270 preview. Each current snapshot listed Asako and HondaL only. Yuri was hidden but still present in the running session.
2. Advance to 221. Opening Load changed `VNGameSave.activeFile` from the slot 1 object to a different object for slot 2. Return left slot 2 active. Cursor 221, Honda's text, layers and history count did not change. The player name and linked variable stayed empty, so preservation of nonempty names is untested. Opening Save at 218 had already replaced the slot 2 object with a different instance for the same slot.
3. Reopen Load and select slot 2. Compare with closing the isolated Editor, launching a new process and selecting Load from Main Menu. In the fresh process, opening the list changed the active reference from null to slot 2 before selection. Both paths resumed at 216 with Honda, Background09 and 100 history entries. One Space reached Asako at 218, matching uninterrupted playback. Both save and preview pairs retained identical hashes across the restart.

| Observation | Uninterrupted | In-game load | Fresh Editor load |
| --- | --- | --- | --- |
| Cursor 216, completed line | Yuri hidden, HondaL visible, memory alpha 1 | Same, existing Yuri root retained | Yuri absent, HondaL visible, alpha 0. Screenshot lacks the memory vignette |
| Cursor 364, after the return | Asako, Background07, Yuri visible, HondaL hidden, alpha 0 | Not followed beyond 218 | Same text and background, Yuri absent, HondaL hidden, alpha 1 |

**Existing defects.** Browsing changes the active save even on cancellation. `CharacterData.Capture` skips hidden actors and `HistoryState` does not capture the memory flag. After cold loading, the log reported missing Yuri command targets for position, scale, two sprite calls and Show. The subsequent memory toggle turned the effect on. Matching the first line and next input did not establish stage equivalence.

Local evidence in the isolated copy: `slot1.log` (save and in-game load), `slot2.log` (cold), `slot3.log` (uninterrupted), `slot-source.png`, `P0CaseSave-loaded.png`, `P0CaseCold-loaded.png` and `P0CaseControl-return.png`. Probe sources are in `P0Evidence/`. No standalone build was launched.

**VN-05, English traversal.** Selected English with the Main Menu language button. Used normal speed for the opening, then 10x time scale and virtual Space for traversal. During the first run (`slot4.log`, probe `full.cs.txt`), Space during text reveal after `next()` left Yuri cursor 29 with completed text, Auto off and the prompt hidden at frames 9138 and 13376. The probe waited for the prompt and stopped there. Further manual input was not tested. This is a prompt visibility risk, not proof of a hard lock. Inspect `AutoReader.Disable` and the end of `QuickAutoRead` when testing manual takeover.

In the second run (`slot5.log`, `natural.cs.txt`), withheld Space during automatic reading. Quick reading completed and the prompt was enabled again at 31. Observed four English conversations in order: Yuri (461 lines), Tsumugi (337), Honda (366), Natasha (486). The ending dialog appeared at frame 22624. Clicking its affirmative button returned to Main Menu in zh-Hans at 22807. New Game then opened Chinese Shot19 at cursor 2 with zero history. Record the language reset for review. The log included 1,424 font atlas warnings for SourceHanSerifCN-Medium-6 SDF, missing Honda Mon and Honda Yuuichiro command targets and three missing sound clip messages. This run establishes chapter traversal only. Check glyphs, media and timing separately.

**Checkpoint.** About twelve minutes including Editor launches and the English retry. The following batch covers the Chinese route, targeted interruptions, focus and audio. Track standalone storage and cold launch separately before standalone acceptance. Human pacing and presentation review remain pending. Keep these baseline defects distinct from migration regressions.

### P0 Chinese route and media checks at `95a9610` (2026-12-25 UTC)

**VN-05.** Two fresh, isolated Windows Editor sessions entered through Main Menu with virtual mouse and keyboard input. Both traversed Yuri (459 lines), Tsumugi (337), Honda (366) and Natasha (490), reached the Chinese ending dialog, returned to Main Menu and started again at Shot19, cursor 2 with empty history. Used 10x time scale between samples and 1x for targeted transitions. Cursor values are zero-based. The engine audio system ran with the copy's AudioListener volume at zero. No listening assessment was made.

- **Honda.** Cinematic went from 19 live layers at cursor 100 to zero live and zero old graphics at 105. In the second run, press Space during Shot47's fade at 262 (alpha 0.116, 0.204, then 0.279 at the wait). At 269 a fading coroutine accessed a destroyed RawImage (`GraphicObject.cs:204`, frame 10063). By 273 no Shot47 renderer or old graphic remained. Waiting through the later Shot47 fade before advancing did not produce a second exception in this chapter. No production changes made.
- **Natasha.** At 290, `ShotVedio01` prepared and played on layer 0. The repeated `-l` on authored line 292 threw in `CommandParameters.cs:34` in both runs. Traversal continued. Layer 1 cleared and the video kept running. At 306, Shot77 replaced it. The VideoPlayer and associated AudioSource disappeared, but the same RenderTexture was still allocated at the ending in both runs. Neither texture was found after returning to Main Menu. This shows delayed cleanup. Growth across repeated replacements was not measured.
- **Interruption comparison.** In run one, advancing Shot78 at alpha 0.624 with one old graphic preceded another destroyed RawImage exception near Shot71. In run two the probe waited an extra 0.75 seconds at prompts in this section. Shot78 reached alpha 1 with no old graphic before advancement. Shot71 settled without that exception. Run one returned to 10x at 311, run two stayed at 1x through 324. Timing and time scale both varied.
- **Focus and reading modes.** Switch from Game View to the Project window and back. While waiting or printing at cursor 2, the first line stayed current and a subsequent Space advanced once to 6. Printing completed while unfocused. With Auto enabled at 6, two prompts fired without focus during four seconds and the cursor reached 8. After refocus Space stopped Auto at 9, stable for five seconds. Clicking Skip then pressing Space at 12 stopped Skip on that line. Game View focus does not establish OS focus behavior in a standalone player.
- **Audio state.** The second run sampled one enabled listener. The menu loop stopped after scene entry. Channel 1 transitioned between tracks, including two simultaneous sources at volumes 0.90 and 0.10 during a crossfade. At the ending and on return, the same single loop was playing. Four seconds into the restarted opening, no loop or one-shot was playing. Both Chinese runs logged unregistered `stop` (Natasha line 63) and missing Honda Mon and Honda Yuuichiro targets. These observations do not validate all cues or identify the author's intended replacement.
- **VN-03 after cold load.** Load disposable slot 2 via Main Menu. The menu source faded out and the expected channel 1 loop remained. At 218, press Left, Right, Backquote twice, then Space. The same loop source ID persisted at each readback through 221. The speaker again changed to `0` on history return. No new save was requested.

About eleven minutes including four launches. Local logs `cn1.log` through `cn4.log` correspond to `cn.cs.txt`, `cncontrol.cs.txt`, `cnfocus.cs.txt` and `cnaudio.cs.txt` under the isolated copy's `P0Evidence/`. The Editor SearchDatabase exception recurred. The earlier slot files and previews retained their hashes.

### P0 Windows build baseline at `95a9610` (2026-12-25 UTC)

**Result: failed before launch.** One isolated StandaloneWindows64 build using Unity 6000.3.8f1 and the existing Mono toolchain. Unity exited 1 and CLI 1.4.0 returned 6. The output contained only `GoldfishP0.provenance.json`. No executable or player data directory was produced. No installation, compiler workaround or graphics change was attempted.

**Reproduction and isolation.** From the clean game inputs at this revision, copy Assets, Packages and ProjectSettings into a new directory without links. Exclude Appdata, gameData, their sidecars and any test probes. Use fresh identity values and an empty output directory for every independent attempt. The installed target was win64 non-development Mono, no active build profile, Main Menu then Game Scene. Nine bundled Addressables schemas used local build and load paths. All 198 C# files matched the checkout before and after the attempt.

- Local evidence directory: `Goldfish-P0-Win-95a9610-0643` next to the checkout. From that directory the command was equivalent to `unity build Source --target StandaloneWindows64 --output Player/GoldfishP0.exe --log-file build.log --no-tail --timeout 720 --format json`.
- Only the copy used company `P0Win95a96100643`, product `GoldfishP0Win0643` and Standalone identifier `com.p0win95a96100643.goldfishp0win0643`. Before the build the corresponding LocalLow directory and company-specific player and Editor registry branches were absent. The Editor created an empty LocalLow product directory and its own Editor preference key. The player key under `HKCU/Software/<company>/<product>` remained absent.
- Expected player destinations from `FilePaths`: `LocalLow/<company>/<product>/appdata/Save Files/` for slots and JPG previews, and `Player/GoldfishP0_Data/gameData/` for settings and gallery. Neither destination was created. Actual player path resolution and write access remain untested.

**Two build blockers.**

1. `build.log` lines 11475–11551: `Assets/_Main/Scripts/Core/CanvasGroupController.cs(5,19): error CS0234: The type or namespace name 'Rendering' does not exist in the namespace 'UnityEditor' (are you missing an assembly reference?)`. The unconditional import was present in the checkout. Addressables invoked the player script compiler during its content build and then reported `SBP ErrorError`. This does not independently establish a broken content group.
2. Lines 11570–11603: URP raised `BuildFailedException` because Compatibility Mode is enabled without `URP_COMPATIBILITY_MODE` in the Standalone defines. Graphics Settings references `Assets/UniversalRenderPipelineGlobalSettings.asset`, where `m_EnableRenderCompatibilityMode` is 1. The copy and checkout files matched. Review the intended rendering path before changing this setting or its symbols.

**Checkpoint.** About seven minutes including project import and build. The repeatable VN-01 through VN-05 Editor record and failed Windows build are available. P0 requires evidence and protection of original data. Its first delivery checklist still calls for verifying all isolation boundaries. Keep player startup, actual storage isolation, localization, save and cold load, and OS focus recovery marked blocked until a working isolated build exists. Do not treat Editor observations as standalone acceptance. No P1 work started.

**After a successful build.** Verify the built identity, resolved storage paths and write access in an unused location before exercising a new slot. Compare current and next lines, speaker, history, hidden actors, overlay, audio and thumbnail across a new player process. Test OS focus loss during Auto. Preserve the original data. Human review of normal-speed readability, transitions, perceived mix and cue intent in both languages remains separate.

### P0 Windows player script fix (2026-12-25 UTC)

Removed the unused `UnityEditor.Rendering` import from `CanvasGroupController.cs`. Editor recompile completed with zero errors. The isolated win64 Mono build used the same procedure as above, with company `P0Winba481ad0653` and product `GoldfishP0Win0653`. All 198 C# files matched the corrected checkout. No package or rendering configuration changed in the checkout.

- `Goldfish-P0-Win-ba481ad-0653/build.log` line 9320 started player script compilation. Unity produced `Library/PlayerScriptAssemblies/Assembly-CSharp.dll` (203776 bytes). Line 11113 confirmed Addressables success in 13.034 seconds. Neither CS0234 nor the SBP error recurred.
- Lines 11144–11181 show the remaining URP build validation failure. Unity exited 1, CLI exited 6. Only `GoldfishP0.provenance.json` was produced in the output directory. No player was launched. The player preference key, slot directory and gameData directory remained absent. Standalone checks and P0 remain open.

**Rendering decision pending.** The live StandaloneWindows64 Editor reported `enableRenderCompatibilityMode == false` and no `URP_COMPATIBILITY_MODE` symbol. URP 17.3.0 checks the serialized value (1) in `URPBuildDataValidator.cs` lines 55–69. Without the symbol, `RenderGraphSettings.cs` lines 72–101 return false at runtime and `UniversalRenderPipeline.cs` lines 884–904 execute Render Graph. Adding the symbol would honor the stored 1 and switch to the legacy renderer. The validator's **Use Render Graph** option clears the stored flag and preserves the observed Editor path. **Keep Compatibility Mode** adds the symbol. Neither option was applied.

### P0 Render Graph and Windows player verification (2026-12-25 UTC)

At `2df30ae` the active Editor used Render Graph. URP 17.3.0 maps **Use Render Graph** to `SetCompatibilityModeFromUpgrade(false)`, which assigns just `m_EnableRenderCompatibilityMode`. Tested that one-line change from 1 to 0 in isolation before applying it to the checkout. No symbol, package, shader or renderer changes. The original Editor remained out of Play. After refresh the stored flag and effective compatibility getter both returned false, the recompile command reported up to date and the console had zero errors.

**Visual comparison.** In `Goldfish-P0-a503e17-0601`, run `P0Render.Begin` with the `P0CaseBefore` and `P0CaseAfter` arguments separately. Each prefix identifies a log and three 1920×1080 PNGs. Both focused runs used the same URP asset with compatibility off, hit New Game through the Input System and stopped at the same Chinese opening line and prompt (cursor 2). RGB channels matched exactly in the menu and mid-fade (panel alpha 0.4971 and 0.4965). The dialogue differences were confined to the animated prompt at x=981–1009, y=933–961, maximum channel difference 10/255. See `render-check.png`. Both logs contain a pre-existing Editor SearchDatabase index exception also observed in `cn1.log`.

**Build evidence.** Follow the Windows baseline procedure above. The first trial in `Goldfish-P0-Win-2df30ae-0700` succeeded (build.log lines 20017–20018). Unity populated the copy's `m_RuntimeSettings` during player serialization, consistent with `RenderPipelineGraphicsSettingsContainer.OnBeforeSerialize`. Those generated entries were excluded from the checkout. A second fresh copy in `Goldfish-P0-Win-2df30ae-0706` used the corrected checkout directly. All 198 scripts and the global settings asset matched before build. Both Windows x64 Mono builds exited 0. The second build log confirms Addressables success at line 11113 and player success at lines 20015–20016. The raw log also reports missing or invalid scripts in Game Scene and NewChapter.asset (11359, 14234) and D3D11 division by zero warnings in CRT.shadergraph (11749, 11754). No fixes to these assets were attempted.

**Cold start with a localization error.** The second build's app.info matched company `P0Win2df30ae0706` and product `GoldfishP0Win0706`. Confirmed an unused player key, no existing settings or slots, no linked output paths and an empty or absent product directory. Ran `Player/GoldfishP0.exe -noaudio -screen-fullscreen 0 -screen-width 1280 -screen-height 720` from the Player directory. The D3D11 window responded after 15 seconds and closed normally (exit 0). Verified the new HKCU/Software company/product key, LocalLow company/product Player.log and 341-byte GoldfishP0_Data/gameData/vnconfig.cfg. No slot directory was created.

Player.log reported `OperationException : Failed to initialize localization, could not preload asset tables.` Nine bundles were present under StreamingAssets. Cause and visible impact remain unverified. A byte-matched copy is in `Goldfish-P0-Win-2df30ae-0706/first-start.log`. Keep P0 open for standalone localization, actual slot and preview writes, save/load across processes, OS focus recovery and separate human review. No P1 work started.

### P0 standalone locale selection comparison at `b19954e` (2026-12-25 UTC)

Reused the isolated 0706 player above with its own preferences and configuration. Kept the same audio and screen flags and used a separate log per launch. Only the initial locale argument varied in the follow-up runs. All logs contain the input system shutdown marker. No slot directory was created.

| Initial argument | Evidence in Goldfish-P0-Win-2df30ae-0706 | Asset table preload error |
| --- | --- | --- |
| None | first-start.log, default1.log | 2 of 2 |
| `-language=en` | en1.log, English selector match | 1 of 1 |
| `-language=zh-Hans` | zh1.log, zh2.log, Simplified Chinese selector matches | 0 of 2 |

**Working hypothesis.** Both locale groups have preloaded RawImage tables. The player contains nine local bundles including asset tables, localized assets and string tables for both locales. Localization 1.5.8 tries command line, system and specific English selectors in that order. Main Menu assigns the Chinese locale to `LocalSelector.defaultLocale`. Its Start method replaces a different selection immediately. A locale change releases tables and resets the preload handle in LocalizedDatabase, while InitializationOperation requires a succeeded handle. The result is consistent with a switch during initialization. The windowed logs alone do not establish timing or individual table status. The English argument confirms initial selection only.

**Pending.** Window access timed out before input or screenshots. Verify both menus and first lines through the language buttons, then test save and preview creation, restart, load and OS focus recovery. The headless comparison below isolates timing. Interactive checks remain pending. Preserve the authored language content and keep human review separate.

### P0 headless locale timing at `b19954e` (2026-12-25 UTC)

Separate diagnostic build in `Goldfish-P0-Win-2df30ae-0700/Trace`. The copy retains the diagnostic executable and LocalSelector.trace.txt alongside the original script backup. The isolated source script was restored byte for byte after testing. The probe recorded the original and replacement initialization handles and optionally yielded the first handle before running the original Start body. Six `-batchmode -nographics -noaudio` runs exited 0. No window interaction, screenshots or slot writes. Frame numbers describe headless operation only.

- **Immediate switch.** Default and both English runs selected en, then assigned zh-Hans in frame 1. The original operation failed with the asset table preload message in 3/3. Its replacement succeeded in 3/3. See traceDefault, traceEn and traceEnRepeat logs.
- **Wait first.** With `-traceWait`, default and English starts completed the initial load before switching. Both handles succeeded in 2/2 (traceWaitDefault frames 43 and 56, traceWaitEn frames 29 and 43). Starting directly in zh-Hans retained one successful handle (traceZh).
- **Availability.** At four seconds all six runs had zh-Hans selected, both preload operations successful and all three Chinese tables cached before explicit queries. English tables were also cached in the three immediate-switch runs only. All 36 explicit table queries succeeded. RawImage had 5 entries per language, UIStringTable 32 each and DialogueLocalTable 529 Chinese and 527 English. This does not establish translation parity, nested asset availability or visible output.
- **Separate shutdown symptom.** Four logs contain an ArgumentNullException after the probe finished, from MainMenu.OnDestroy through AudioChannel.TryStartVolumeLeveling. This was observed under headless teardown. Its relevance to interactive play remains unknown.

The error tracks replacing an in-flight initialization. A consumer waiting on that first handle can still observe failure. Delaying the entire Start body also postpones language button binding and leaves English selected temporarily. Verify initial paint, immediate language clicks and first dialogue in both languages before adopting any timing change. No production localization fix applied.

### P0 interactive Windows opening and slot write at `23f4d1f` (2026-12-25 UTC)

Used the unmodified 0706 player with its existing disposable identity and audio disabled. The slot directory was absent before the run. The settled menu selected Simplified Chinese. New Game displayed the Chinese opening with the Unknown speaker and night exterior. Save on the first empty slot produced a timestamp and a scene thumbnail. After returning, the first line was still visible at the Space check. A dialogue click showed the greeting and lit window. Use these two states for the cold-load comparison. These observations do not establish the language of the first rendered frame.

- `window-cn.log` records the write under `LocalLow/P0Win2df30ae0706/GoldfishP0Win0706/appdata/Save Files`. Slot 1 produced `1.vns` (27386 bytes) and a readable `1.jpg` (92009 bytes, 320×180) showing the first line. SHA-256 prefixes 71BDB2E53F86 and 1B5983148CBA respectively remained unchanged across three process restarts.
- `window-cn.log`, `window-cold.log`, `window-reload.log` and `window-min.log` each report the preload error. It did not prevent the observed Chinese opening or save. On restart, the menu rendered but the input tool reported `foreground window did not report a process id`. File persistence is verified. Slot selection and reconstruction, English selection and dialogue, early language clicks and OS focus during Auto remain pending. No game-side input failure has been established.

### P0 standalone comparison at `23f4d1f` (2026-12-25 UTC)

After focus was restored, a separate 0706 process (`window-live.log`, audio disabled) used the existing slot without overwriting it.

- **Cold and in-game load.** Main Menu → Load Game → slot 1 showed the night thumbnail dated 26-12-25 09:55:18. Loading retyped the Chinese opening with Unknown, an unlit window and the advance prompt. One dialogue click showed the greeting and lit window. From a fresh Chinese game at that greeting, Load → slot 1 restored the same opening and the same next click result. Both file hashes still matched the write run. The comparison covers visible progression. The standalone player did not expose its numeric cursor or active file reference.
- **OS focus.** Alt+Tab removed window focus and a targeted Shift restored it. After about five seconds away in manual mode the completed Chinese opening still waited for input. After about sixteen seconds away with A.Play enabled, the first observed frame on return still showed the English opening and AUTO. Playback then advanced. One Space attempt did not visibly stop Auto. Clicking A.Play cleared the badge and held the line. Background frames and Space delivery were not observed.
- **Language.** The menu kept bilingual labels when the selection moved to English. New Game displayed “Yuri, you little brat, how dare you come back so late...” with English controls and an English return prompt. Returning selected Simplified Chinese again. The preload exception persisted without blocking these checks. The log also reported a missing DOTween target in a CanvasGroup fade. No production timing change was made. Check first paint and immediate clicks before changing locale initialization.

**P0 checkpoint.** Review accepted the objective VN-01 through VN-05 record for P1. First-frame language selection and immediate clicks remain unverified. Original Editor file counts and latest modification times were unchanged. Human review of normal-speed readability, atmosphere, transitions and audio balance remains open. The Windows checks do not establish mix quality or full-route parity outside the Editor.

## P1 — Make slot operations safe

Keep the existing on-disk format throughout P1.

1. **Preview.** Return slot ID, timestamp, thumbnail and health. Even if reading a legacy slot requires full deserialization, browsing must leave `VNGameSave.activeFile`, player name, current line and history intact. Contain failures within the affected slot.
2. **Confirm.** Bind each dialog to one action, slot ID and request ID. Invalidate that request on cancel, reopen, page change and scene change. Preserve unrelated Inspector listeners. Check the eight unassigned dialog references in Main Menu separately from the shared dialog in Game Scene.
3. **Recover.** Use the correct localized overwrite and delete prompts. Show a placeholder for a missing thumbnail. An unpaired image cannot create a loadable slot. Leave existing files in place.

**Exit.** Browse, paginate and cancel with no state change. Cancel deletion of A and confirm B on disposable slots. Only B changes. Verify each scene entry. A damaged slot or missing image cannot block other slots.

**Fallback.** Revert only the affected preview or dialog path. Keep browsing read-only if the target of a destructive action is uncertain. Retain the P1 protections through later migrations.

### P1a read-only previews at `f01ac15` (2026-12-25 UTC)

`VNGameSave.Read` uses the existing decoder without assigning the active file. Slot population uses Read. Selecting a slot still uses Load and the existing scene or in-game activation path. No slot fields, file formats or scene bindings changed.

**Reproduction.** In the isolated P0 Editor copy with the two VN-04 disposable pairs, run the local `Assets/Editor/PreviewRegression.cs` entry `-batchmode -nographics -noaudio -job-worker-count 2 -executeMethod PreviewRegression.Begin`. Start at Main Menu with no active file. Open Load, check both previews, visit page 2, return to page 1 and close. Load slot 2, set the live player name to `LiveName`, repeat the page cycle for Load and Save, then select slot 1. Repeat in a separate process with `-freshGame` to start a new game after the menu check. This exercises menu methods and serialized Load button callbacks in Play Mode without desktop input.

- **Before** (`p1a-before.log`). Fourteen assertions failed. The menu activated slot 2 while browsing. In game the active reference changed and the linked name became empty. The visible text, cursor and history stayed in place.
- **After** (`p1a-after.log`, `p1a-new.log`). All 23 assertions passed in each run. Both runs kept the menu reference null. In game the same active object, slot, name, linked variable, text, cursor and history list with the same entries survived both page cycles and cancellation. Slot 2 resumed at 216 with 100 history entries. New Game opened at 2. Explicit in-game selection of slot 1 resumed at 218 in both runs. Both save and thumbnail pairs retained their SHA-256 hashes.
- **Limits.** The existing Editor SearchDatabase exception recurred. No physical input, standalone rebuild, destructive confirmation or damaged slot tests in this batch. P1b and P1c remain open.

About seven minutes including three sequential Editor launches. The checkout recompiled with zero errors or warnings. Only the isolated copy entered Play. Original slot and settings counts and latest modification times matched P0.

### P1b confirmation lifetime at `5cf0351` (2026-12-25 UTC)

The dialog removes only its own listeners and retires each request before running the selected action. Slot confirmations check the original number and path. Refreshing or closing the page cancels only its outstanding request. Main Menu's eight unassigned slot references use the existing scene manager dialog. Game Scene retains its assigned dialog. The prefab's persistent No callback (`HideConUI`) resolves the negative option once. Use `Hide` for dismissal without an action. No scene, prefab or save format changes.

**Isolated Editor Play Mode.** Use the P1a batch flags with `-executeMethod ConfirmationRegression.Begin -fixturePageN` in the local copy. Replace N with an unused page from 2 to 10. The probe creates two sets of three temporary records with previews, one for Main Menu and one for Game Scene after New Game. Invoke the serialized Delete and No buttons on A, then Delete and Yes on B. Compare A and C byte for byte, check B's file and Load button, and compare the active file reference. No desktop input or standalone build.

- **Before** (`p1b-before.log`, page 2). Six checks passed and two failed. Main Menu threw at `SaveLoadSlot.Delete` line 69. Game Scene removed both 12 and 13 after cancelling 12 and confirming 13.
- **After** (`p1b-after.log`, page 3). 38/38 passed. Only 18 and 21 lost their save files. The separate thumbnails remain under the existing deletion policy. Both scenes rejected late and repeated confirmations, preserved unrelated listeners and kept replacement prompts open.
- **Extended** (`p1b-reuse.log`, page 4). 56/56 passed including the earlier cases. Only 26 and 29 lost their save files. Checked slot and path rebinding, stale delegates, disable, scene change and nested negative callbacks. The in-game overwrite prompt was cancelled without writing. The local probe now includes these extra checks.
- **Regression** (`p1a-post-confirm.log`). Archived only the generated fixtures in the isolated copy under `P0Evidence/P1b-Fixtures`. Cold load and browsing passed 23/23. Both original disposable pairs retained their hashes. The checkout stayed out of Play and original data counts and latest modification times matched P0.

About eleven minutes including four sequential launches. The checkout recompiled with no errors and one obsolete API warning in `StyleHierarchy.cs`. The isolated Editor SearchDatabase exception recurred. Foreground interaction and actual overwrite writes were not tested. P1c still needs the correct overwrite prompt and recovery for missing images and damaged files.

### P1c slot recovery at `d546087` (2026-12-25 UTC)

The legacy reader rejects decode failures, incomplete top-level session data and conflicting numeric slot IDs before assigning the active file. The menu reads the thumbnail beside the selected file, releases its own preview textures and falls back to the existing placeholder. Image-only slots cannot load. Saving over either file requires confirmation. No repair, renaming, automatic deletion or format change.

**Isolated Play Mode.** Use the local `RecoveryRegression.Begin` probe with `-batchmode -noaudio -job-worker-count 2 -fixturePageN` and an unused page from 5 to 10. Keep graphics enabled for screenshot writes. Add `-testEnglish` for English. The eight positions are a valid pair, missing image, malformed record, orphan image, invalid image, conflicting slot ID, empty slot and valid control. Enter Main Menu then New Game and use the serialized buttons. Compare slot bytes, active reference and number, name, current text, cursor and history across browsing and cancellation.

- **Before** (`p1c-before.log`, page 5). 15 passed and 13 failed. A missing image stopped page population in both scenes. Individual retries exposed a JSON exception, an invalid preview and a mismatched slot. Overwrite displayed the delete prompt.
- **After** (`p1c-after.log`, Chinese page 6, 33/33 and `p1c-english.log`, English page 7, 35/35). Delete and overwrite prompts differed in each language. Cancelled overwrite of the control, malformed record and image-only slot left all files intact. Confirmed overwrite changed the first record and preview only. Invalidating a record after preview left live progress intact on selection. Loading without a thumbnail reached 218. The extended English run also reloaded the new save at 2 with `LiveName`.
- **Regression.** `p1b-post-recovery.log` passed 58/58 using complete disposable saves. `p1a-post-recovery.log` passed 23/23. The two P0 test pairs retained their hashes. Generated fixtures are archived separately under `P0Evidence/P1c-Fixtures`. Original Editor counts and latest modification times matched P0. No Play in the checkout.

About ten minutes including five sequential launches. The checkout compiled with one existing obsolete API warning in `StyleHierarchy.cs`. The isolated SearchDatabase exception recurred. No desktop input or standalone build. A decodable same-name image has no reliable legacy identifier linking it to a particular revision. Deep validation of nested story data and interrupted writes remain outside P1. Review Milestone A before proceeding.

### Milestone A review at `c3a8d5c` (2026-12-25 UTC)

**P1 exit.** Reviewed the four post-fix Editor runs above against all 198 matching checkout scripts. Browsing and cancellation preserved live progress (23/23). Both scene entries isolated destructive confirmations (58/58). Chinese and English recovery runs kept the control slot usable and verified overwrite and thumbnail writes (33/33 and 35/35). These are 149 passing assertions across overlapping scenarios. No additional Play run was needed.

**Original data.** All 35 tracked data files matched `a503e17` and the checkout matched HEAD. No extra or ignored files in the two data directories. The 15 saves, 19 previews including four unpaired images, and one preferences file retained the P0 counts and latest modification times. The original Editor stayed out of Play.

**Windows build.** One background Windows x64 Mono build in `Goldfish-A-c3a8d5c-1810` beside the checkout. Follow the P0 clean-copy exclusions and build command with `Player/GoldfishA.exe` and `--args="-job-worker-count 2"`. Only the copy's company, product and Standalone identifier were changed for isolation. CLI and Unity exited 0. See `build.log` lines 11104 and 20009–20010, plus `Player/GoldfishA.provenance.json`. Verified both scene files in the output, the game assembly and nine bundles. The P0 missing script warnings for Game Scene and NewChapter and CRT division warnings recurred. About nine minutes including preparation and review.

**Pending interactive check.** No player launch or desktop input this batch. Before launch, recheck `app.info` for `GoldfishTestAc3a8d5c/GoldfishA1810`, the empty matching LocalLow directory, absent player preference key and absent `Player/GoldfishA_Data/gameData`. Use fresh disposable slots only. Save two distinct lines, browse and cancel, verify the overwrite prompt, restart and load, then cancel deletion of A and confirm B. Check the next line and the surviving preview. Keep the P0 language timing and human presentation reviews separate.

**Next boundary.** P1 can read a candidate without activation, meeting the P2 prerequisite. See the P2 acceptance matrix below.

### P1 follow-up on the Legacy slot path (2026-12-29 UTC)

**F03.1–3 and D8.** The slot writer stages a fresh revision and checksum around the existing payload, flushes and reads it back, validates recovery and the confirmed target, then moves or replaces in the same directory. A replacement retains the prior readable record in a backup. A preview requires matching record and image digests and no pending marker. Camera failure preserves the new record and leaves a placeholder. Unproven thumbnails are hidden and retained on deletion. Existing unversioned records keep their separate reader. Earlier binaries cannot decode new slot envelopes.

**Evidence.** Unity 6000.3.8f1 ran [SlotConfirmationSmoke](../../Tests/Editor/SlotConfirmationSmoke.cs) steps 0–22 and [SaveReadingSmoke](../../Tests/Editor/SaveReadingSmoke.cs) 55/55 through Main Menu and Game Scene in separate WorkbenchLocalPreview profiles. Temporary Editor copies kept the D8 assertions, allowed interactive Editor entry and replaced process exit with a SessionState result. Earlier runs exposed the shared row hiding slots 97–99, the delayed default Quit translation replacing the confirmation title and a fixed-frame test inspecting an in-flight save. Final runs passed bilingual prompt checks, cancellation and stale targets, last-page interaction, locked replacement, same-slot revision and backup, missing camera, preview retry, corruption and paired deletion. [SlotStorageContracts](../../Tests/SlotStorageContracts.cs) passed 315 offline Mono checks across storage, scalar types and branch projections. Protected paths, sizes and modification times matched for 113 files including scenes and drafts. No player build or physical mouse or resolution matrix was run. Retest those separately.

## P2 — Give each playthrough a lifecycle

**Prerequisite.** P1 can read a candidate without activating it.

| Lifetime | Owner and responsibilities |
| --- | --- |
| Application | Use the existing Main Menu startup layer as the `GameBootstrap` entry. Explicitly connect session creation, preferences, save services and scene changes. Reuse the existing cross-scene audio lifetime. Returning to the menu must leave one set of services. |
| Session | Create a `GameSession` for each new game. Give it the player name, typed variables and progress. Forward legacy `VariableStore` access and `VN.mainCharName` to that session. Reset local variables on a new game and retain settings and gallery data. |
| Scene | Let `VNManager` bind the dialogue UI, actors, background layers and camera. Release scene-owned subscriptions, work and objects when unloading. Keep `ConversationManager` as the sole progress writer until the P5 handoff. |

Both menu and in-game loading should follow the same sequence. Read a candidate, validate it, prepare its dependencies and scene bindings, then accept or reject it. P2 covers session identity and variables. Report uncertain legacy data. P6 and P7 add full stage restoration and versioned slots.

**Exit.** Set a variable in A, return to the menu and start B. No values or callbacks from A reach B. Repeat the cycle and verify a single set of bindings. A failed load leaves the old session usable or the main menu open.

**Fallback.** Retain the original `MainMenu` and `VNManager` entry points. Restore the previous startup path as a unit. Never synchronize two mutable variable stores.

### P2 first session boundary at `eb26b80` (2026-12-25 UTC)

New Game and menu load start a fresh `GameSession`. `VNGameSave.activeFile` and `VariableStore.databases` address its file and single variable table. The scene binds `VN.mainCharName` to that session. Destroying the owning VNManager returns these accessors to an empty scope. The existing conversation manager still advances the story. No changes to serialized save fields, dialogue, settings or gallery data.

**Reproduction.** In a disposable copy following P0 isolation, set company `P0Isolation` and use a unique product. Copy [SessionIsolation.cs](../../Tests/Editor/SessionIsolation.cs) into the copy's `Assets/Editor`. Run Unity with `-batchmode -nographics -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod SessionIsolation.Begin -logFile <log>`. The test exits the isolated Editor itself. It uses the Main Menu and Home entry points without keyboard or mouse input.

- **Before** (`p2-session-before.log`). 16 of 39 checks failed over three new games. The menu kept the active file and bindings. Local values and a registered setter survived. A retained name setter wrote to the next game. The opening cursor, empty history and single history listener already matched expectations.
- **Isolation** (`p2-session-after.log`). 39/39 passed. Extending the test with a fourth entry through Main Menu exposed three missing legacy variables (`p2-legacy-before.log`). The old setter updated only existing entries. Create missing entries after applying the original Boolean, integer, float and string inference order. Untagged strings that resemble numbers remain ambiguous.
- **Final** (`p2-legacy-after.log`). 51/51 passed with the checked-in test. Each new game opened at cursor 2 with one fresh name binding. The in-memory legacy candidate restored the player, a default Boolean, named integer and string. Retained bindings could not reach the current file.
- **P1 regression** (local `p1a-post-session.log`, `p1b-post-session.log`, `p1c-post-session.log`). 23/23, 58/58 and 35/35 passed. Cold menu load reached 216 and in-game load reached 218. A confirmed overwrite reloaded at 2 with the expected name. A record damaged after preview did not replace active progress. The original 35 tracked data files matched P0. The Milestone A executable stayed unchanged.

### P2 session replacement at `b63251d` (2026-12-25 UTC)

Slot selection prepares the complete conversation queue before replacing the session. Menu and in-game loads use the same check. The new session owns the pending queue until activation and receives a fresh variable table and player-name binding. Browsing still reads only the outer record. A rejected selection uses the existing localized unreadable label and keeps the load page available.

**Reproduction.** Follow the isolated setup above with [SessionReplacement.cs](../../Tests/Editor/SessionReplacement.cs), `-executeMethod SessionReplacement.Begin -fixturePage7` and a fresh log. Choose an unused page from 3 through 10. The test writes two encrypted disposable slots and invokes the load buttons in both scenes. It refuses occupied paths.

- **Before** (`p2-load-before.log`). 10 of 17 checks failed. A value absent from B survived, a setter from A intercepted B's number, and A's name binding could change B. A malformed second conversation replaced live history and the first conversation. Main Menu also entered the game.
- **After** (`p2-load-after.log`, 17/17, then `p2-load-queue.log`, 22/22). B restored 37 without calling A. An inline opening with a completed compressed parent retained both entries. Rejection preserved the same file, history, name binding, visible dialogue and queue. The next advance moved from 2 to 6. Both files kept their bytes. Main Menu rejected the damaged slot and then loaded the valid slot at 2.
- **Regression** (`p2-session-post-load.log`, `p1a-post-load.log`, `p1b-post-load.log`, `p1c-post-load.log`). Session isolation 51/51, preview 23/23, confirmation 58/58 and recovery 35/35. The existing Editor SearchDatabase exception still appears before play.

### P2 scene teardown at `e30fbea` (2026-12-25 UTC)

**Reproduction.** Use the P2 disposable setup with [SceneLifetime.cs](../../Tests/Editor/SceneLifetime.cs) and `-executeMethod SceneLifetime.Begin`. Start three games through Main Menu. Use Home twice while navigating history and once with Auto enabled. Leave a 60-second wait outstanding each time. Retain the old managed publishers to simulate late notifications after Unity destroys their native objects.

- **Before** (`p2-life-split.log`). 33 of 60 checks failed. Destroyed scene objects remained in static fields. Old prompt and clear listeners stayed attached. A test notification reached the retired listener in both subsequent games. Conversation, Auto and command handles reported unfinished work. The audio service already survived all seven scene checkpoints as one instance. Separately, `p2-life-before.log` showed Main Menu starting an audio fade after the service was destroyed at shutdown.
- **After** (`p2-life-after.log`). 60/60 passed. The dialogue publisher clears both event lists on destruction. Unity stops scene coroutines. Owners clear the queue, command list, handles and tested static references without running command skip actions. Main Menu still stops its track when the audio service exists. No destroyed-audio exception appeared on exit.
- **Regression** (`p2-load-post-life.log`, `p2-session-post-life.log`, `p1a-post-life.log`, `p1b-post-life.log`, `p1c-post-life.log`). Replacement 22/22, session isolation 51/51, preview 23/23, confirmation 58/58 and recovery 35/35. The pre-play Editor SearchDatabase exception remains.

### P2 acceptance at `a324fef` (2026-12-25 UTC)

**Objective exit passed in isolated Editor Play Mode.** The existing Main Menu is the startup entry. Its New Game and Load actions create or accept sessions, ConfigMenu reads preferences, and the slot menu uses the save reader. The game scene binds the session and owns story presentation. The existing audio service survives the round trip.

| Check | Result | Evidence |
| --- | --- | --- |
| Read a candidate without activating it | Pass | Preview 23/23, confirmation 58/58 and recovery 35/35 in `p1a-post-profile.log`, `p1b-post-profile.log` and `p1c-post-profile.log` |
| New Game A, Home, B and repeat | Pass | `p2-session-post-profile.log` 51/51. Fresh variables and name binding, no writes from retired setters |
| Replace a session and reject a damaged queue in both scenes | Pass | `p2-load-post-profile.log` 22/22. The previous game advances and Main Menu can retry a valid slot |
| Release listeners and pending work | Pass | `p2-life-post-profile.log` 60/60. Three Home cycles from history or Auto with a pending wait and one persistent audio service |
| Preserve preferences, gallery data and scene ownership | Pass | `p2-profile-after.log` 93/93. New Game, in-game Load, Home, menu Load, Home, New Game, Home. One set of menu services, live actor and panel managers, prior stage and camera destroyed on return |
| Cold profile startup | Pass | `p2-profile-cold.log` 9/9. A new Editor process loaded both unique unlock keys and restored the sliders and saved settings |

**Preference defect.** Both scenes route `SetAutoSpeed` from the skip slider. Moving the auto-read slider alone lost its selection on the next scene load. The final valid-range baseline failed 21/93 (`p2-profile-before.log`). ConfigMenu now records the auto-read slider value after loading preferences and removes its listener on destruction. The test changed text speed from 0.53 to 0.61 and Auto from 0.67 to 0.62. It also checked SFX volume 0.43, the skip-unread flag, and the unchanged quick-read multiplier. Earlier exploratory probes used an out-of-range text speed or assumed that Auto should retime quick-read. They do not define acceptance.

**Reproduction.** Follow the P2 isolation instructions with [ProfileLifetime.cs](../../Tests/Editor/ProfileLifetime.cs). Use a disposable configuration, no existing gallery and an empty page. Run `-executeMethod ProfileLifetime.Begin -fixturePage7`, then repeat in a new process with `-verifyProfile` and a separate log. The test writes a disposable slot and calls `GalleryConfig.UnlockImage` twice for each of two synthetic keys. No production unlock caller was found. This checks persistence, not authored unlock triggers or gallery artwork.

**Scope and follow-up.** No objective P2 blocker remains. The isolated Milestone A player interaction and human review of reading rhythm, transitions and mix remain separate. No standalone run here. P3 should review the existing skip slider callback and the quick-read timer's division by speed, including zero. Timing, every possible tween or video callback, legacy scalar ambiguity and full presentation rollback were outside this batch. The existing Editor SearchDatabase exception still appears before play.

About thirteen minutes including seven sequential Editor launches. The checkout stayed out of Play and compiled with the existing `StyleHierarchy.cs` warning. The isolated SearchDatabase exception recurred. The original and final probes intermittently reported a destroyed AudioManager during Editor shutdown after the result line. Track this separately from live menu transitions.

### P2 Gallery profile follow-up (2026-12-29 UTC)

**F02/A.** The Legacy still-image command now observes successful display for explicit entries in [GoldfishGallery](../../Assets/_Main/Resources/GoldfishGallery.asset). One stable ID binds the two localized resource paths, chapter, panel and depth. The collection stores unlocks and unviewed IDs separately from slots. The earlier P2 observation about no production caller describes the original test run. The catalog currently has no approved entries. Register only author-approved illustrations with a thumbnail and full image. Keep released IDs stable.

**Evidence.** [GallerySmoke](../../Tests/Editor/GallerySmoke.cs) passed 72 checks in Unity 6000.3.8f1, then 8 after a separate Play entry with domain reload. A runtime-only catalog mapped the two opening stills to fixtures and used the existing 001 thumbnail and full image. The real Main Menu and Game Scene exercised mouse and keyboard input, 0/1/16/17 entries, locks, paging, preview, focus return, both languages, slot rollback and deletion. History, inline draft, cancellation, a stale callback and a missing full image left the profile unchanged. An initial run timed out on unrelated slot readiness after forced cancellation. The final test awaits the display observer itself. The run preserved 201 protected file hashes.

**Reproduction and next check.** In an exclusive clean Editor session with domain reload enabled, temporarily apply [GalleryProfile.patch](../../Tests/Editor/GalleryProfile.patch) and copy GallerySmoke.cs to the Assets root. Compile, run `GallerySmoke.Launch()` and await a passed result in Edit mode. Then run `GallerySmoke.Launch(true)` and await its result. Remove only the test copy, its generated meta and its reported disposable Library/GalleryQA directories. Reverse the test patch and verify the original FilePaths hash and compilation before releasing the Editor. Verify an approved catalog in a fresh standalone player with a writable profile and physical input before shipping.

### P2 accepted load retirement (2026-12-29 UTC)

**F04.** The Legacy path prepares the candidate queue before retiring old command, dialogue, Auto, panel, history and input owners. The P1 follow-up run rejected damaged data while preserving the old file, visible text and Auto, then accepted the intact file and stayed in Manual at the saved segment. A later explicit prompt advanced exactly one part. Repeat with held physical input, outstanding timed commands, Skip, text entry and cross-process loads. Complete rollback after an unexpected scene binding failure remains open.

## P3 — Route input and separate reading modes from story waits

| Decision | Owner | Behavior |
| --- | --- | --- |
| Who receives this action? | `InputRouter` | Route to the top visible modal, menu, history, choice, text field or dialogue surface |
| Is it valid now? | Active story executor | Accelerate or complete printing, advance while waiting, accept a valid answer while choosing |
| When should another request be made? | Reading policy | Manual, Auto and Skip. Pause timing in menus, history and loss of focus. Preserve manual takeover of Auto |
| What does the player see? | UI and `TextArchitect` | Text progress, continue prompt and Auto or Skip indicator |

Keep the current `PlayerInputManager` subscriptions and uGUI click entries. Forward the same intent through either path. Bind requests to a session and prompt. Reject duplicates and late completions. Wait for held controls to return to neutral after closing a menu, changing scenes or regaining focus. Keep advancing, finishing text, resuming and changing modes distinct.

Read effective speed and timing settings from the same source as the settings UI. Expose the input owner, reason for waiting, text speed multiplier, Auto interval and their sources in the Inspector. Leave skipping unread text off by default when read tracking is incomplete. Review changes to skip behavior separately.

**Exit.** Space in Main Menu cannot trigger dialogue. A click during printing cannot consume the next line. Holding Enter while closing a menu leaves the current line intact. Auto pauses under a menu. History returns to the live line. A repeated choice input resolves once.

**Fallback.** Restore the previous routing path and remove only the new subscriptions and timers. One active input policy governs each run.

**Recommended pause.** At milestone B, the demo should support continued writing, sprite work and presentation tuning. P4 diagnostics can follow independently if content authoring takes priority over replacing the runner.

### P3 menu input at `9de5b8b` (2026-12-25 UTC)

**Scope.** Both scenes subscribe to General actions. Only Game Scene has a dialogue target. Keep the authored Next binding and ScreenClick event. The dialogue scene owns an `InputRouter` that rejects manual confirmation under a menu or confirmation panel, on the dismissal frame and while Next remains held after dismissal. Both entry points share one accepted confirmation per frame. Menu ownership also gates the three history shortcuts. System prompts, reading timers and speed bindings are unchanged.

**Reproduction.** In a P2 disposable copy, place [MenuInput.cs](../../Tests/Editor/MenuInput.cs) in `Assets/Editor`. Run with `-batchmode -nographics -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod MenuInput.Begin -logFile <log>`. The probe pairs a virtual keyboard with each scene's PlayerInput, counts performed actions and dispatches pointer events to the bound ScreenClick button. It opens and closes test menus programmatically. This tests the event receiver without a desktop, physical pointer raycast or player build.

- **Before** (`p3-menu-paired.log`). 13/17 failed. Main Menu Space threw in OnNext. Enter under Settings advanced cursor 2 to 3. The Load page admitted both dialogue and log input. Two same-frame button events emitted two requests. An earlier unpaired probe lacked a verified keyboard action and was excluded.
- **After** (`p3-menu-action.log`, then `p3-menu-submit.log`). 17/17 in each run. Polling the global keyboard initially missed a held confirm. Checking the bound Next action instead kept cursor 2 and zero prompts through dismissal, another button event and release. Load and confirmation panels blocked dialogue. Fresh Enter, including a same-frame button event in the extended run, reached 6 once. Two subsequent button events emitted one prompt and reached 7.
- **Regression** (isolated `*-post-menu.log` runs). Profile 93/93, cold start 9/9, teardown 60/60, replacement 22/22, isolation 51/51, browsing 23/23, confirmation 58/58 and recovery 35/35. The existing pre-play Editor SearchDatabase exception remains.

### P3 reveal and advance at `7013fbb` (2026-12-25 UTC)

**Behavior.** During printing the first confirm still accelerates and a second can complete the text. A fresh confirm at the wait advances. A reveal request expires when printing ends. Replacing a conversation clears pending requests even at the same cursor. The conversation manager records when each conversation, reveal and wait begins. Keyboard input uses the action timestamp. The existing dialogue button keeps its authored listener and records pointer-down time per pointer for the release event. No cooldown, binding, text speed or Auto timer changed.

**Reproduction.** Follow the MenuInput isolation instructions with [PromptInput.cs](../../Tests/Editor/PromptInput.cs) and `-executeMethod PromptInput.Begin`. The probe starts a new game and replays the original opening at cursor 2 through `Say`. One case forces text completion after click dispatch but before the coroutine can consume the request. Another queues a virtual Space with its original reveal timestamp after the wait begins. The pointer test dispatches uGUI down, up and click events to ScreenClick on either side of natural completion. These are simulated inputs without physical raycasts or desktop interaction.

- **Before** (`p3-reveal-pointer-before.log`). 5/18 failed. The completion race, delayed Space and cross-prompt pointer release each left cursor 2 without a fresh confirm. A pending click accelerated the replacement at the same cursor in both observations.
- **After** (`p3-reveal-after.log` and `p3-reveal-repeat.log`). 18/18 twice. All three stale inputs left the completed opening waiting at 2. Delayed Space reached the action but emitted no new prompt. A replacement started at normal speed. Fresh Space, a new pointer press and a combined Enter/button submit each advanced once to 6 in their respective runs.
- **Regression** (isolated `*-post-reveal.log`). Menu input 17/17, P2 profile and cold startup 102/102, teardown 60/60, replacement 22/22, isolation 51/51 and P1 browsing, confirmation and recovery 116/116. The existing Editor SearchDatabase exception still appears before play.

### P3 Auto ownership at `0bd1b7a` (2026-12-25 UTC)

**Behavior.** Auto retains its immediate first advance when enabled on completed text. Normal and quick reading count scaled time only while the game has focus and neither a menu nor a confirmation owns input. Keep the remaining delay in the active coroutine so a manual cancellation cannot leave a separate resume task. A blocked toggle cannot start a new run. Cancelling quick-read restores permission to show the continue prompt. Focus recovery uses the existing release guard.

**Reproduction.** Follow the isolated MenuInput setup with [AutoOwnership.cs](../../Tests/Editor/AutoOwnership.cs) and `-executeMethod AutoOwnership.Begin`. Replay the actual opening at cursor 2. Dispatch the bound Auto button, pair a virtual keyboard and use the screen button for takeover. Inject Unity focus callbacks on the dialogue object. No OS focus change, physical raycast, build or standalone run.

- **Before** (`p3-auto-focus-before.log`). 13/32 failed. The completed opening waited 1.501 seconds in the control. Settings, a covering confirmation and simulated focus loss did not hold the line. An Auto button event under Settings restarted a cancelled run. Quick-read advanced under the menu, and clicking while quick-read was printing left the continue prompt suppressed. Fresh Enter already stopped normal Auto.
- **After** (`p3-auto-after.log`, `p3-auto-repeat.log`). 32/32 twice. The first run measured 1.500 seconds of active delay for the control, Settings followed by confirmation, and focus loss. Pauses began about 0.55 seconds into the delay. The probe compares active time with the control within 0.16 seconds. Fresh Enter after closing Load advanced once to 6 and remained there for 2.6 seconds. A held Enter across focus recovery required release. Quick-read resumed once after dismissal and manual cancellation restored the prompt at 2.
- **Regression** (isolated `*-post-auto.log`). Menu 17/17, reveal 18/18, P2 235/235, P1 116/116. The existing Editor SearchDatabase exception still appears before play.

### P3 history input at `02cca13` (2026-12-25 UTC)

**Baseline.** In the isolated Editor, `p3-history-before.log` recorded 10 failed checks out of 21, including cascading failures. Right still moved the review beneath the open log. Right plus a screen click on the same frame returned to live text and advanced from cursor 6 to 7. Auto moved from 2 to 5 while the log was open.

**Ownership.** The log blocks manual confirmation, history arrows and reading timers. Backquote can still close it unless a higher menu owns input. Closing the log and applying a history step consume the frame and wait for held confirmation to release. Entering review still stops Auto. Returning to the live line enables manual input and the Auto toggle again.

**Verification.** Run `Tests/Editor/HistoryOwnership.cs` as `HistoryOwnership.Begin` in the same disposable batch setup as AutoOwnership. The first corrected run passed 20/21 checks. Its final check sampled a fixed cursor after replacing a conversation during printing. The revised probe waits for the current line to finish before replay and measures the next Auto prompt directly. `p3-history-timed.log` and `p3-history-repeat.log` each passed 21/21. Space and Right both restored the live text, prompt, cursor and history count. A new Space after release advanced once to 7. The log held cursor 2 through the original Auto deadline and the remaining delay resumed after close. Virtual keyboard events and direct scene button dispatch cover logical input only. The P0 VN-03 speaker label defect remains open for display restoration work. These checks do not verify presentation, pointer raycasts or OS focus.

**Regression.** In the same copy, `*-post-history.log` covers menu input (17), prompt input (18), Auto (32), scene lifetime (60), session isolation (51) and save previews (23). All 201 checks passed.

### P3 choice and text entry at `bcc9db1` (2026-12-25 UTC)

**Baseline.** `p3-panel-baseline.log` recorded 17 failed checks out of 29, including cascading failures. Enter reached the dialogue event during a choice. Both Space and Enter reached it during text entry. Forced duplicate callbacks could replace the first answer or accepted text. This stress case bypasses button interactivity and does not establish that ordinary double-clicks always reach the listener.

**Behavior.** A pending choice or text request owns input ahead of dialogue and history shortcuts. Reading timers pause while the panel waits. Higher menus and the open log retain priority. The first valid submission settles the pending request. The closing frame and held confirm cannot advance the next line. Existing branch scripts, the nonempty text rule, submit buttons and speed settings are unchanged.

**Verification.** Run `Tests/Editor/PanelOwnership.cs` as `PanelOwnership.Begin` using the disposable batch setup. `p3-panel-after.log` and `p3-panel-repeat.log` each passed 29/29. After Main Menu and the opening, the probe queues `testing/Load2` from index 6 through the production dialogue and choice handlers. Both runs start each branch at 32/27, submit a scene button and deliver duplicate and conflicting callbacks. Raelin yields 42/27 at child start 19 and Stella 32/37 at 23. A fresh Space returns each to parent cursor 27 with one conversation. A short in-memory input script uses the scene TMP field and submit button. Empty input is rejected, accepted text survives a late submit, and the interpolated line waits for fresh confirmation. Virtual keys, direct field assignment and dispatched UI events do not cover OS typing, IME, pointer raycasts or visual focus.

**Regression.** `*-post-panel.log` passed 439 checks in the same isolated copy across P1 (116), P2 (235) and prior P3 (88).

### P3 held confirmation at `6a539d2` (2026-12-25 UTC)

**Baseline.** `p3-scene-baseline.log` failed 7/30 checks including downstream cursor checks. With Enter held from Main Menu, the newly enabled Next button action reported idle despite its bound key being down. An overlapping Space and a screen click reached dialogue before neutral after New Game and Main Menu load. In-game load retained its existing action and passed. Device state was sampled after dynamic input updates because the Editor update callback can read a different state.

**Change.** At binding and while waiting for release, the router checks the button controls resolved by Next as well as the action. The existing action asset, bindings, menu handlers and dialogue timing remain unchanged.

**Verification.** Use `Tests/Editor/SceneConfirm.cs` as `SceneConfirm.Begin` in the disposable batch copy with the read-only P0 Yuri slot 1 fixture at cursor 218. The probe checks its SHA-256 before entering Play Mode. The initial fix run passed 29/30 with one fixed-time sample still at opening transition cursor 5. The final probe waits for the next completed prompt. `p3-scene-ready.log` and `p3-scene-repeat.log` each passed 30/30. Enter remained down through New Game, in-game slot selection and Home followed by Main Menu slot selection. Overlapping Space, a screen click and release left the prompt intact. A new Space advanced once from 2 to 6 or from 218 to 221. The probe pairs a virtual keyboard before scene Start, simulates focus, calls menu handlers and dispatches button events. OS delivery, physical UI navigation and pointer raycasts remain unverified.

**Regression.** `*-post-scene.log` passed 468 prior checks across P1 (116), P2 (235) and P3 (117).

### P3 reading sources at `6e6de7a` (2026-12-25 UTC)

**Text speed.** `p3-speed-before.log` failed 1/14 checks. Setting 0.3 in Main Menu restored the profile and Game Scene slider to 0.3 but left the architect at its 0.5 default. The slider already starts at 0.3, so restoring it emits no change event. ConfigMenu now applies the restored slider through SetTextSpeed after loading. Live changes at 0.3, 0.5 and 0.7 match the profile and architect. Effective text speed is character base speed times this multiplier times the script segment modifier.

**Timing decision pending.** On the same opening, normal Auto at preference 0 and 1 waited 1.501 and 1.500 seconds respectively before the fix. AutoReader uses 18 characters per second, clamps estimated duration and the delay after subtracting reveal time to 1–99 seconds each, then adds 0.5 seconds. The Auto slider stores a preference. Both scenes bind SetAutoSpeed to the skip slider, which copies that preference to quick-read speed (observed 0.62). Quick-read divides its computed delay by that speed before subtracting 0.5 seconds. Zero can produce an infinite wait. The active Skip path uses a separate 0.05 second wait. No slider remapping, speed formula or Skip changes here.

**Inspector and verification.** Select the active DialogueSystem in Game Scene during Play Mode. Its read-only section shows the session identity, input owner, wait reason, text factors, stored Auto preference, quick-read multiplier and the scheduled reading delay when present. This is the initial delay for the current timer, not a countdown. Run `Tests/Editor/ReadingSources.cs` as `ReadingSources.Begin` in the disposable batch copy. `p3-speed-after.log` and `p3-speed-repeat.log` each passed 21/21, including custom Editor creation, manual and menu ownership, scheduled delay, timer cleanup and both Auto endpoints. `*-post-speed.log` passed 498 prior checks across P1 (116), P2 (235) and P3 (147). No visual Inspector or standalone check.

### P3 timing audit and Skip pause at `5d65751` (2026-12-25 UTC)

Both production Settings pages expose the same three left-to-right sliders. The isolated probe checked interactability after opening the page and waiting one second. English labels come from the UI string table. The first two defaults are stored preferences. The third is a scene value.

| Label | Range | Default | Current effect |
| --- | --- | --- | --- |
| Text Speed | 0.3–0.7 | 0.5 | Reveal multiplier |
| Auto Read Speed | 0–1 | 0.5 | Saved preference. Normal Auto still measured 1.500–1.501 s at 0, 0.5 and 1 on the opening |
| Skip Speed | 0–1 | 0 | Moving it copies the Auto preference to quick-read speed. Its own value does not control Skip cadence |

**Scripted quick-read.** Both Yuri opening scripts use `next()` at line 29. In `p3-audit-three.log` (probe archived in `P0Evidence/P3-TimingAudit`) the probe entered at cursor 27, advanced through the command and observed cursor 29. At initial speed 1, quick-read waited 0.500 s. Setting Auto to 0.5, 0.25 or 0 and then changing the Skip slider yielded 1.501 s, 3.501 s and positive infinity respectively. At zero the cursor stayed put for 2.3 s before manual Space cancelled quick-read and advanced to 30. Skip still fired after 0.050 s at that setting. This audit records existing behavior. It does not endorse an infinite timer. A preliminary probe starting directly on the command timed out and was excluded.

**Skip ownership.** The P3 reading policy requires pausing under menus and loss of focus. `p3-skip-before.log` failed 5/11 checks. Six prompts fired during Settings and another five in the separate focus-loss case. Two destroyed RawImage exceptions came from `GraphicObject.Fading` at line 204 during those runs. Keep this as a presentation risk. Skip now counts its existing 0.05 s only while reading is allowed in both Skip paths. `Tests/Editor/SkipOwnership.cs` uses the Game Scene button event and simulated focus. Both `p3-skip-after.log` and `p3-skip-repeat.log` passed 11/11, including remaining time, cancellation and manual takeover. The first run measured 0.030 s remaining after 0.020 s of active time. The other seven P3 suites passed 168 checks. No physical input or standalone verification.

### P3 approved Auto timing at `07e10f7` (2026-12-25 UTC)

**Decision.** Keep the existing normalized `dialogueAutoReadSpeed` key and 0.5 default. Once reveal and authored waits finish, ordinary Auto samples that preference for the new timer. Linearly interpolate 3 to 1.5 seconds over 0 to 0.5, then 1.5 to 0.5 seconds over 0.5 to 1. Clamp out-of-range values at the endpoints and use the midpoint for absent settings or NaN. A paused timer retains its remaining time. Changing the preference affects the next timer.

**Separate clocks.** Scripted `next()` retains its 1× calculation (98 characters per second, subtract active reveal time with the existing clamps, then subtract 0.5 seconds). No slider divides that delay. The scenes still reference the legacy Skip Speed callback, which now leaves all clocks alone. Skip retains its 0.05 second interval. The Inspector distinguishes stored preference, next Auto delay, fixed quick multiplier and the currently scheduled delay.

**Reproduction.** In the isolated copy seed only `dialogueAutoReadSpeed` to 0.25 in the disposable `Assets/gameData/vnconfig.cfg` before starting the Editor. Run `-batchmode -nographics -noaudio -executeMethod ReadingSources.Begin -legacyAuto` with a fresh log. Restore the disposable profile after exit. The old reader loaded 0.25 but waited 1.500 seconds. Moving Skip Speed with Auto at zero scheduled infinity at Chinese Yuri cursor 29. The baseline harness timed out after this stalled route (`p3-map-before.log`). The revised probe disables the previous reader between routes and checks the exact scheduled delay.

| Stored preference | Expected post-reveal seconds | First measured seconds |
| ---: | ---: | ---: |
| 0 | 3 | 3.001 |
| 0.25 loaded at startup | 2.25 | 2.250 |
| 0.5 default | 1.5 | 1.500 |
| 0.75 | 1 | 1.000 |
| 1 | 0.5 | 0.500 |

**Evidence.** The initial timing runs passed 56/56 twice (`p3-map-after.log`, `p3-map-ReadingSources.log`). The expanded probe passed 66/66 with the startup fixture (`p3-map-reveal.log`) and 65/65 using the normal entry with the default 0.5 profile (`p3-map-default.log`). Prior isolated checks passed 99/99 (Auto 32, Skip 11, prompts 18, menus 17, history 21). The menu and Game Scene restored 0.25 before any Auto slider edit. In both locales the probe read the production Yuri text through FileManager and entered at cursor 27. Line 29 ran `next()` with the Skip slider moved. Auto preference 0 yielded a 0.500 second quick delay and one advance. With preference 0.25 virtual Space during the scheduled delay took over in 0.001 seconds. Both paths held cursor 30 with the prompt visible after reveal and no duplicate advance. The expanded probe also checked actual TMP text and takeover during reveal. In both languages the latter stayed at cursor 29 with a visible prompt until a distinct Space moved to 30. The P0 visibility risk did not recur in these simulations. Skip measured 0.050 seconds and resumed with 0.030 after 0.020 active seconds. The existing Editor SearchDatabase index exception preceded the probe. Skip logged a DOTween safe-mode warning for a destroyed CanvasGroup during a fade. No visual or hardware verification here.

### P3 handoff for the next thread (2026-12-25 UTC)

**Tested HEAD** `8d68d53b05944e84c62dfe1f5a344354c50b6fb5` on `Develop`. Start with [Project.md](Project.md), this [plan](ArchitectureMigration.md) and [LegacyContracts.md](LegacyContracts.md#p4-evidence-and-decisions). Recheck HEAD and the working tree. Use English for code, comments, documentation, logs and tests. Use Chinese for Editor labels, prompts, tooltips and menus. Preserve both player locales.

**Objective evidence.** The isolated Unity 6000.3.8f1 Editor compiled and ran the matching Core and test sources. The table combines ten gap runs (`*-handoff-8d68d53.log`) with verified `p3-map-*.log` results from the same sources. Counts are assertions.

| Phase | Evidence | Result |
| --- | --- | ---: |
| P1 | Preview, confirmation, damaged slots and overwrite | 116/116 |
| P2 | Session isolation and replacement, scene teardown, profile and cold reload | 235/235 |
| P3 | Menu, reveal, Auto, history and Skip (99), panel and scene changes (59), ReadingSources with saved 0.25 (66) | 224/224 |

The separate default-profile run passed 65/65. See the approved timing section above for the 3 / 1.5 / 0.5 second curve, scripted 1× and Skip at 0.05 seconds. All six explicit input exit scenarios have automated evidence. Keep Milestone B open until the approved policy below is implemented and verified. Inspector presentation, pacing, physical input and the retained Milestone A player check await desktop access and human review.

**Approved policy.** See the [implementation and evidence](LegacyContracts.md#skip-unread-at-b92cea0-2026-12-26-utc). With Skip Unread off, skip only previously read segments and stop at the first unread one. With it on, unread segments may also be skipped. Neither mode may select an option or submit text.

**Prior state.** Both `skipUnreadText` and `continueSkippingAfterChoice` initialize to false. The tracked Editor `Assets/gameData/vnconfig.cfg` stores true for both. The isolated profile stores false for both. In Main Menu and Game Scene both serialized toggles start on with empty persistent listener lists. `VN_Configuration.Load` does not explicitly restore them. The two ConfigMenu methods invert stored flags. These source observations do not establish what a live click does. AutoReader has no read check. After a manual answer, `LL_Choice` queues the branch and disables active Skip if the configuration exists and `continueSkippingAfterChoice` is false. True leaves active Skip alone. It does not choose an answer or start Skip.

- Preserve saved choices. Test missing config and all four saved flag combinations in both scenes and after restart. Check displayed state, stored preference and effective behavior separately. Verify the polarity of `StopSkipBeforeChoice`. With each unread setting, replay read → unread → read in both languages, including reload. Verify the first unread segment remains available with the option off. Require deliberate choice and text submission in both modes. Test both resume settings separately after manual selection, including an unread branch entry. No automatic selection or duplicate input.
- Decide what counts as read, whether it crosses saves, sessions or languages, and how unknown or changed content behaves. Slot history evicts entries beyond 100. Positional conversation ranges can silently decode different content after translation. Neither is a durable read ledger. No read IDs, persistence change or unread behavior were introduced here.

**Next P4 slice for the fresh thread.** Prototype a read-only mapping fixture for stable chapter, branch, node and segment identity. Use the Natasha 358–359 / English 354–355 offset, split speech at 27 and the separate Chinese Load2 arms in [the diagnostics](LegacyContracts.md#translation-and-stable-identity). Test insertion, repeated text, nested returns and ambiguous pairs. Require explicit author mapping where uncertain. Establish durable read persistence and reload tests before switching Skip. No cursor or history fallback. Keep unresolved content off new playback paths. P5 requires both P3 and P4.

### P3 reading and review follow-up (2026-12-29 UTC)

**F07, F08, C and H1–4.** Reading status and temporary dialogue hiding use the existing dialogue UI. Review displays text within a contiguous session range. Choice and text input end the range. Loaded log rows do not grant review authority. In the P1 follow-up Editor run, the first prompt restored hidden dialogue without progressing, held pointer events stopped at the oldest row and live frontier without replacing log entries, a choice blocked traversal, unknown text stopped read-only Skip and chapter fade blocked prompt and menu input before releasing raycasts. The test awaited actual fade completion within a deadline after discovering the scene's one-second fade-out. Verify physical keyboard and pointer holds, reversal, focus changes, actual read credit, visible layout and timing on desktop. True rewind remains outside this feature.

## P4 — Define script contracts and compare them read-only

1. Extend the existing registration point with names, aliases, argument types, defaults, units, valid ranges, wait behavior and skip rules. Share definitions between parsing, validation and future tools. Convert raw arguments to typed instructions.
2. Keep the text files authoritative. Preserve encoding, the `_eng` suffix, path case, command spelling, speaker aliases, variables and placeholders. Retain file, line, segment and source span for diagnostics. Cover quotations, commas, negative values, duplicate flags and nested blocks.
3. Assign stable IDs to chapters, resumable nodes and segments where needed. Keep a maintainable mapping that survives inserted lines. Match translations by meaning across split and merged lines. Use line numbers for navigation only. Refer ambiguous mappings to the author.
4. Compare all eight production files and the separate branch sample without changing playback. Classify differences as legacy-compatible, requiring an author decision, or blocking execution.

### Initial read-only comparison at `320a5fd` (2026-12-25 UTC)

[Legacy command and bilingual trace](LegacyContracts.md) records all eight production files, the unpaired zh-Hans flower sample and the live registration scopes. Two isolated scans passed 49 checks each and emitted identical traces. The separate branch test passed 29/29. Validation found unresolved calls, a duplicate layer flag, speaker and timing differences, and three missing imported SFX keys. Keep affected content off the new execution path. This does not close P3 or P4.

### Typed handler diagnostics at `2cb0370` (2026-12-25 UTC)

[Handler comparison and fixtures](LegacyContracts.md#typed-handler-comparison-at-2cb0370-2026-12-25-utc) passed 23/23 twice with 3,716 identical rows. Of 1,423 production commands, 1,419 have source-linked projections. Three globals remain unregistered and one duplicate fails construction. All 4,837 typed lookups matched the legacy reader. All 486 sprite references resolved. Investigate the undeclared Honda Mon receiver, truncated Background15 immediate flags, 22 missing blend inputs and three SFX misses before enabling any new consumer. Legacy diagnostics passed 49/49 and the separate flower branch passed 29/29. P4 remains read-only.

### Live boundary diagnostics at `7dde943` (2026-12-25 UTC)

[Live presentation and source mapping](LegacyContracts.md#live-presentation-and-source-mapping-at-7dde943-2026-12-25-utc) passed 69/69 twice with identical traces. All 486 sprite lookups matched instantiated layers. Tsumugi 331 rejected the undeclared receiver. Interrupting Honda Shot47 reproduced a destroyed-image exception in each language. The natural controls cleared without that exception. Synthetic controls reproduced stale fade cleanup, two clear failures and a skipped nested else arm. Load2 variable substitution and both result spans matched. Prior typed, legacy and branch probes passed 23/23, 49/49 and 29/29. Keep P4 read-only pending further coverage and review. No runtime fixes in this batch.

### Nested branch diagnostics at `aed7fee` (2026-12-25 UTC)

[Nested returns and substitution](LegacyContracts.md#nested-returns-and-substitution-at-aed7fee-2026-12-25-utc) passed 78/78 twice with 83 identical rows. Real Load2 choices restored their coordinates. A synthetic nested condition skipped returns with file offsets, while inline restoration reset those offsets. A suspended parent overrun failed load validation. A shifted Natasha action pair still decoded in range as blanks. Legacy type inference changed interpolation on fresh keys. Video audio defaults diverge in source, with runtime verification pending. Prior presentation, parameter, script and branch checks passed 69/69, 23/23, 49/49 and 29/29. P4 remains read-only.

### Silent video diagnostics at `b496dee` (2026-12-25 UTC)

[Video lifecycle and recovery](LegacyContracts.md#silent-video-lifecycle-at-b496dee-2026-12-25-utc) passed 98/98 twice with 133 identical rows. Each run confirmed playback and frame advancement at 13 checkpoints. Chinese Natasha 292 rejected the duplicate flag and left the video running until 306. English 289 replaced it with Shot74. Recreating a saved muted video or settling a muted fade lost the mute flag. Two interruption cases each reproduced a destroyed-image exception. One created target survived menu entry with an active video and disappeared by the next opening. Clearing before menu entry avoided that retention. These are legacy observations, with no audiovisual sign-off or runtime change. P4 remains read-only.

[Command coverage](LegacyContracts.md#command-coverage-at-31ffb48-2026-12-25-utc) passed 37/37 twice with 98 identical rows. Of 60 scoped registrations, 30 appear in production. Bare Wait dispatched concurrently while lowercase wait blocked. A prompt stopped a newer process before the waiter. Only the last attached termination action survived, and unload skipped it. Script, handler, presentation and nested regressions passed 49/49, 23/23, 69/69 and 78/78. The matrix separates observed behavior from unused source paths and open decisions. Shared contracts, stable IDs and author mappings remain open. No playback change or P5 entry.

### Stable segment identity fixture at `14e74ec` (2026-12-25 UTC)

[Offline fixture and implementation order](LegacyContracts.md#segment-identity-fixture-at-14e74ec-2026-12-25-utc) passed 37/37 twice with 38 identical output rows in fresh processes. About six minutes including review, probe and documentation. The parser and data classes ran in memory. No Unity or player launch. Explicit source bindings distinguished offset Natasha speech, separate Load2 arms and identical nested text. A reviewed move preserved credit. Unverified splits, stale sources and revised content supplied none. JSON round-trips do not establish disk persistence or correct live restoration.

New Game and Load currently lose source identity when constructing conversations. Next, capture resolved origin and validate a test-only mapping in isolation through both entry points and child branches. Then verify a separate versioned profile ledger and fail-safe behavior before enabling Skip. Read completion and translation sharing remain proposals. No runtime, script, save, preference or phase switch. P3 and P4 remain open.

### Live source and branch tracing at `b211033` (2026-12-25 UTC)

[Isolated Editor evidence](LegacyContracts.md#live-conversation-provenance-at-b211033-2026-12-25-utc). New Game and Load retain the verified resource key, locale and imported byte version in memory. Choice and condition extraction carry the actual parent rows. ConversationManager exposes pending and current segment origins. This is observation only. Legacy queues retain their format and supply no verified origin. No read IDs, ledger, changed Skip behavior or new runner.

The Chinese and English probes passed 79/79 and 29/29 with the same 17 and 6 ordered route rows as before. Both timed appends measured 0.500 seconds before and after. The earlier nested execution defect remains visible. Two direct-start controls missed the expected Tsumugi entry before the change. The paired runs used the same short wait before Load. Regression checks passed for nested contracts (78), choices and text input (29), session replacement (22), reading sources (65) and the offline fixture (37). About 14 minutes including fresh import and serial Editor runs. No standalone launch, physical input, full traversal or human acceptance.

**Next.** Validate a small, explicit mapping against the actual imported version and parser contract in isolation. Check branch and return evidence and reject unknown or stale entries before assigning any semantic key. Then prove durable, independent read storage. P3 and P4 remain open.
### Versioned segment mapping at `484088b` (2026-12-25 UTC)

[Resolver, partial manifest and verification](LegacyContracts.md#versioned-segment-map-at-484088b-2026-12-25-utc). Twelve explicit speech spans cover selected Yuri and Natasha passages in both languages and the two Chinese Load2 outcomes. Lookup requires verified source, locale, imported version, parser contract, segment and complete branch evidence. Unlisted or ambiguous observations stay unknown. No cross-language credit or change to advancement.

Isolated Play Mode passed 123/123 Chinese and 54/54 English, including the Editor validation entry. Prior route digests and the 0.500 second append matched. Branch and slot regressions passed 78/78 and 22/22. Offline checks passed 37/37 and 30/30. About nine minutes including import. No foreground or standalone run. P3 and P4 remain open.

### Independent profile ledger at `878660a` (2026-12-26 UTC)

[Storage contract, isolated reproduction and evidence](LegacyContracts.md#profile-read-ledger-at-878660a-2026-12-26-utc). The opt-in v1 ledger persists verified locale-specific units separately from slots, history and settings. No live recording, old save inference, translation credit or Skip change. Only twelve speech spans are mapped. Full story coverage and Skip-unread acceptance remain open.

Isolated Unity Editor Play Mode passed 45/45 write and rollback checks and 11/11 in a new process, including primary hash and profile controls. ProfileLifetime cold passed 9/9, SessionReplacement 22/22 and SessionIsolation 51/51. Offline identity and map checks passed 37/37 and 30/30. The baseline SearchDatabase exception recurred before Play. No foreground or standalone run.

### Recording verified speech at `47f57fb` (2026-12-26 UTC)

[Recording contract, route evidence and coverage handoff](LegacyContracts.md#recording-completed-speech-at-47f57fb-2026-12-26-utc). The ledger now records only fully presented mapped typewriter speech on a consumed manual or ordinary Auto advance. Skip, scripted quick-read, history visits, stale Auto signals, interrupted waits and unknown sources grant no credit. Authored automatic-only transitions remain uncredited. No change to the advancement policy.

Isolated control and live routes passed 47/47 each with identical text, segment and cursor traces. Cold Editor reload passed 8/8. OriginContracts passed 123/123 Chinese and 54/54 English. All 21 Chinese route rows matched the control. ReadingSources passed 65/65, PanelOwnership 29/29, SkipOwnership 11/11 and HistoryOwnership 21/21. Offline identity and map checks passed 37/37 and 30/30. The baseline SearchDatabase exception and TestDialogueFile warning recurred. No foreground or standalone run.

### Yuri mapping at `15d01dc` (2026-12-26 UTC)

[Inventory, assignment safeguards, exclusions and evidence](LegacyContracts.md#yuri-coverage-at-15d01dc-2026-12-26-utc). The manifest retains all twelve original bindings and adds 323 locale-specific Yuri units. It covers 168 of 267 nonempty Chinese parts and 161 of 223 English parts, including every supported independent confirmation in the pinned editions. Automatic transitions, empty parts, the scripted quick target and one malformed English quotation remain unbound.

Isolated Unity Editor checks passed 156/156 Chinese, 87/87 English, 51/51 completion and 8/8 cold load. Offline checks passed 37/37 and 30/30. No production script or runtime changes.

### Tsumugi and Honda at `a24c5e4` (2026-12-26 UTC)

[Coverage, exclusions, repeatability and Editor evidence](LegacyContracts.md#tsumugi-and-honda-coverage-at-a24c5e4-2026-12-26-utc). The shared inventory adds 439 local units without changing the first 335. Of 441 nonempty confirmation points, two English lines with internal quotes remain unbound. All 42 automatic transitions and 77 empty parts in these four resources are unbound. No change to dialogue execution or Skip.

Isolated Unity 6000.3.8f1 batch Play Mode passed 156/156 Chinese control checks, 189/189 expanded Chinese checks and 122/122 expanded English checks. All 29 original Chinese route checkpoints matched, including the cursor and depth. All processes exited 0. The same Unity SearchDatabase ArgumentOutOfRangeException appeared before Play in the control and both expanded runs. Offline identity and map checks passed 37/37 and 30/30. No standalone or foreground test ran.

### Natasha and Load2 at `589eb25` (2026-12-26 UTC)

[Coverage, scope and replay evidence](LegacyContracts.md#natasha-and-load2-coverage-at-589eb25-2026-12-26-utc). All eight current demo resources have a pinned inventory. Of 1,094 independent nonempty waits, 1,089 resolve and five English quotation cases remain unknown. Scripted quick targets, automatic transitions and empty parts remain unbound. The separate Load2 sample resolves 28 of 35 candidates with verified branch paths. All 774 previous keys survive. No cross-language credit, advancement or settings change.

Isolated Unity 6000.3.8f1 batch Play Mode passed 177/177 Chinese control, 468/468 Chinese, 164/164 English and 468/468 Chinese cold replay. Offline identity and map checks passed 37/37 and 30/30. All 34 original Chinese route rows matched. The baseline SearchDatabase exception recurred before Play. No foreground, standalone or full playthrough check ran.

**Follow-up.** The segment check and settings restoration are covered below.
### Skip Unread and preference restoration at `b92cea0` (2026-12-26 UTC)

[Policy, replay, configuration matrix and isolated Editor evidence](LegacyContracts.md#skip-unread-at-b92cea0-2026-12-26-utc). Skip Unread off requires a verified read presentation. Unread or unverified speech returns to manual reading. On permits fast passage without read credit. Neither setting answers choices or supplies text. Both scenes now restore the two toggles without notifying listeners. The stop checkbox is the inverse of the stored continue preference. Existing values and defaults are preserved.

The five-process policy chain passed 725/725 checks in isolated Editor Play Mode. The 12 regression runs passed 381/381. Offline checks passed 67/67. Both live and cold Natasha replays stopped at part two with the prefix intact. The mixed-read choice and input probes stopped before the panel with the setting off. With it on they reached the panel without answering it or granting credit. The original SceneConfirm fixture was unavailable. See the separate opening-slot check in the evidence.

**Remaining acceptance.** Check the visible controls and prompt, held input, focus return, branch pacing and mixed-read stops on the desktop with the user. No foreground or standalone acceptance was performed. The five English quotation cases remain unknown. P3 and P4 stay open. No P5 work.

### Shared command contract at `06df63e` (2026-12-26 UTC)

[Read-only API and evidence](LegacyContracts.md#shared-command-contract-at-06df63e-2026-12-26-utc). The live manager and detached tools share the extension registration path. All 60 registrations expose their own spelling, scope, handler, shared delegates and argument metadata or explicit unknowns. Source-linked values use the legacy parameter reader. Existing dispatch, waits and Skip continue to use the live runner.

Unity verified the detached catalog before Play and passed 38/38 handler and 37/37 dispatch checks. Across eight production scripts the projection matched all 4,837 lookups. Of 1,423 occurrences, 1,419 yielded typed projections. Three globals are unknown and one command rejects a duplicate flag. Load2 contains no command occurrences. Parser and mapping regressions passed 67/67.

**Remaining gates.** Keep malformed, unregistered, duplicate and unverified inputs out of any new execution path. Resolve candidate receiver and asset dependencies against the appropriate story context. Confirm the intended ambiguous inputs with authors before changing source. Keep P3 desktop checks open. Require a supported subset and an isolated trace comparison before a P5a runner trial. Command retirement and operation ownership belong to P5c. No P5 runtime switch was made.

### Compatibility cases from the initial review

| Case | Required handling |
| --- | --- |
| 39 layer commands per language use `-s 0.3` | The layer handlers read `-spd` or `-speed`. Preserve existing timing during comparison. Review representative shots with audio before changing speed. Keep unrelated audio and character uses of `-s` intact. |
| Natasha, original Chinese line 292, repeated `-l` | Locate both flags and report the duplicate. Leave the intended second argument unresolved until confirmed. |
| Natasha, original line 63, `stop()` and `stopsong()` | Check the intended sound cue for each language. Preserve both originals until reviewed. |
| `Mainsecene()`, `Load`, `next`, `chapter`, `togglememory` | Retain the exact spellings and document the ending, chapter load, quick reading, transition and memory behavior respectively. |
| Global `hide` and actor `Hide` | Check registration, scope and real usage separately. |

**Exit.** Each production file has a diagnostic result. Trace chapter references, speakers, assets, branches and known errors to their source. Keep content with unresolved blocking issues off the new execution path. Validation leaves the text unchanged.

**Fallback.** Disable consumption of the new parse results. Keep confirmed ID mappings and diagnostics for the next attempt.

## P5 — Extract StoryRunner from ConversationManager

Move progress, wait handling, branch returns and command completion together. Select the new path only at session creation, initially on isolated data.

| Step | Change | Acceptance example |
| --- | --- | --- |
| P5a — Linear dialogue | Preserve the `Say` entry. Give the runner the current instruction, segment offset, wait reason and next unexecuted instruction. `TextArchitect` displays text and reports completion. | Reach Shot20 from Shot19 in both languages. Distinguish pauses, appended text, completion and advancement. |
| P5b — Branches | `LL_Choice`, `LL_Condition`, `LL_Input` and `LL_Operator` return requests or results. Only the runner commits changes and manages the parent, branch and return point. | Begin with Raelin 32 and Stella 27. Choosing Raelin gives 42 and 27. Choosing Stella gives 32 and 37. The parent narration resumes once. |
| P5c — Commands and chapters | Keep the registry. Replace scheduling per operation. Define waits, parallel actions on a line, replacement versus queuing for `Load`, natural completion, fast-forward, cancellation and failure. Match callbacks to operation IDs. | An old completion cannot advance a new chapter. Report failed waits with a source location. Each chapter exit fires once. |

Use simulated input and completion messages to verify the next instruction, variables and stage changes independently of Canvas, Animator and audio playback. Check the real presentation separately. Existing presentation methods may still run after they give up progress writes. Report unsupported instructions at their source without silently starting the legacy loop.

**Exit.** All three samples give repeatable results, including duplicate input, interrupted operations and branch return. The new runner is the only writer for its test session. The verified production path remains available.

**Fallback.** Start a fresh session on the previous path. Keep P1–P4 safety and diagnostic work. Keep P5–P7 experiments in isolated storage and leave original saves with the verified reader.

### P5a isolated opening at `b748b4f` (2026-12-26 UTC)

**Boundary.** The [runner](../../Assets/_Main/Scripts/Core/Dialogue/Managers/StoryRunner.cs) and [bridge](../../Assets/_Main/Scripts/Core/Dialogue/Managers/ConversationManager.OpeningTrial.cs) are Editor-only. A batch test explicitly creates the trial session at Main Menu with `VNManager.BeginOpeningTrial`, then uses `MainMenu.ContinueGame`. Game Scene enters the existing `VNManager.LoadGame` → `FileManager.ReadConversation` → `DialogueSystem.Say` path. Normal New Game, slot loading and players retain the legacy path. The trial grants no read credit. No Inspector control, save schema, authored text or registration changed.

- Only the pinned Chinese and English Yuri root editions at index zero are eligible. The bridge checks the first eight rows against the shared command projection, legacy parser, Cinematic panel and image dependencies. The existing handlers receive the original calls. The unused `-s` stays unused on these two shots. Other resources, altered bodies and replacements cannot start a second path. The trial ends before row 9. Return Home and use New Game for a fresh legacy session.
- The session runner alone owns zero-based instruction and segment positions, the reason for waiting, and the next unexecuted position. During the row 8 delay the visible position is (7, 0) and the next position is (7, 1). A command row has segment offset -1. The legacy queue stays empty and its progress reads -1. The bridge reuses speaker handling, `TextArchitect.Build` and `Append`, prompt and history display. It reports completion against the captured step. A new wait invalidates old signals even at the same coordinates. Only manual confirmation through the existing input router is enabled.
- The trial leaves opening fades running through the authored wait. An early trial with the legacy global stop reached the expected text but logged a destroyed RawImage at `GraphicObject.Fading` line 204. In `trial-zh3.log` the trial without that stop completed cleanly, then a separate accelerated legacy control reproduced the exception and failed the error check. Add `-fastLegacy` only to investigate that defect. The production scheduler and global stop remain unchanged.

**Reproduce.** Make a disposable P0 Editor copy under company `P0Isolation` with a unique product and no Git metadata or user data. Copy [OpeningTrial.cs](../../Tests/Editor/OpeningTrial.cs) to **`Assets/OpeningTrial.cs`** so the probe can access internal runtime members. Run Unity 6000.3.8f1 with `-batchmode -nographics -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod OpeningTrial.Begin -logFile <new-log>`. Repeat with `-trialEnglish`. Each process exits itself. The normal legacy leg and Home can write disposable profile data and settings.

**Evidence.** The hidden batch copy `Goldfish-P5a-b748b4f-0201` ran `trial-zh4.log`, `trial-en4.log` and one `trial-<locale>-repeat.log` per language. Each process passed 112/112 checks and exited 0. The same sources also passed PromptInput 18/18 and SessionIsolation 51/51 (`legacy-prompt.log`, `legacy-session.log`). PromptInput before the change passed 18/18. The first 56 checks in each run drive parsed lines directly, including manual append and clear, timed clear and speed transitions in a synthetic line. The Play checks reject an actual unsupported Tsumugi `Say` at row 1, interrupt a reveal by returning Home and reject its callbacks at the next Shot19. They exercise duplicate ScreenClick events, completion without advancement, a delayed virtual Space, stale system and Auto signals, Enter, a pause click and a fresh legacy restart through New Game.

All sampled traces matched within each locale at 3.1 (Shot19), 7.1 and 8.2 (Shot20), including TMP text, display name, font, size, speed, active texture name and history text. History counts were 0, 1 and 3. Chinese retained its prefix and English retained an empty first part. The scaled delay was 0.500–0.501 s. The six ordered `P5a trial` and `P5a legacy` rows per run matched across fresh processes (SHA-256 prefixes `39197232DDB7F6F6` and `6AF29DE4BD2EF67D` for Chinese and English respectively, UTF-8 joined with LF and no final separator). The first probe read only the RawImage texture during a fade. The corrected probe also reads the transition material's main texture.

About 18 minutes through verification, including about 11 minutes of serial Editor runs and initial import. No human review time.

**Limits and next step.** The pre-Play SearchDatabase exception recurred. DOTween safe mode reported destroyed UI targets after Home on both routes. The first accepted runs logged 310 such warnings in Chinese and 257 in English. The repeats logged 435 and 680 respectively. The separate legacy SessionIsolation run also logged missing targets. Investigate UI fade cleanup separately from the command interruption above. No foreground, player, physical input, frame comparison or human pacing, mix or visual review. P3 desktop and P4 content decisions remain open. Keep the trial isolated. The next runner slice is P5b's separate Load2 branch and parent-return sample. P5c operation ownership, read policy integration and production activation remain deferred.

### P5b flower choice at `0b21365` (2026-12-26 UTC)

**Scope.** Only a fresh batch Editor session at Main Menu can opt in through `VNManager.BeginFlowerTrial()`. Continue enters the real `LoadGame` and `DialogueSystem.Say` path with the verified zh-Hans `Dialogue Files/testing/Load2` resource. The trial runs rows 7–28. Normal starts and saves still use legacy playback. No author text, scene, serialized settings, save format or player controls changed.

**Ownership.** The existing choice parser, condition extractor and addition helper are now internal. The runner reuses their results, typed expression evaluation, the variable store and child source identities. The presenter owns only the pending panel request and text presentation. The runner owns the cursor and commits one reward. Row 10 has no known next instruction until an answer arrives (`-1`). It retires the request before calling the setter. The choice returns to row 17, the condition on row 18 returns to row 26 and blank rows lead to the parent heading on row 28. The trial finishes with row 29 unexecuted. A changed source or invalid operand stops with a resource and row diagnostic. Restart from Home with a fresh session.

| Answer | Raelin | Stella | Reward row | Result row | Parent recorded |
| --- | ---: | ---: | ---: | ---: | ---: |
| Raelin | 32 → 42 | 27 | 13 | 20 | 28 once |
| Stella | 32 | 27 → 37 | 15 | 24 | 28 once |

**Reproduction.** In a disposable P0Isolation copy, copy `Tests/Editor/FlowerTrial.cs` to `Assets/FlowerTrial.cs` for runtime assembly access. Run Unity 6000.3.8f1 with `-batchmode -nographics -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod FlowerTrial.Begin -logFile <new-log>`. Let the probe exit. Expect `P5b exit=0 checks=83 errors=0 stage=complete` and two route records with `history=2`.

**Evidence.** Both final runs passed 83/83 each, including 39 initial checks for the manifest and simulations. Tests cover edited source, wrong operand type, reentrant assignment, cancelled, duplicate, conflicting and previous-session answers, late completion and repeated confirmation. Play Mode used the real choice buttons, screen clicks via uGUI events, text presenter, history and Home cleanup. There was no legacy conversation running or queued. Detached one-line views resolved both result IDs through the read map. The unquoted parent heading has no ID. No read credit was awarded. The Chinese P5a opening control passed 112/112 and the legacy panel control passed 29/29.

**Limits.** The pre-Play SearchDatabase exception recurred. DOTween safe mode reported 384 and 644 missing target or field errors on the two runs after Home. These are separate from the zero runtime errors observed by the probe. No physical input, player, visual review, other locale, full Load2 traversal, general branch stack or text entry was tested by this trial. Next isolate `LL_Input` submission and cancellation, then nested returns. P5c and production activation remain deferred.

### P5b nested input at `8d46b40` (2026-12-26 UTC)

**Scope.** A disposable batch Editor can pass the 11-row synthetic `Tests/NestedInput` fixture to `VNManager.BeginInputTrial` at Main Menu. Continue reaches `LoadGame` and `DialogueSystem.Say`. The fixture uses the name prompt from testing/testFile, two true conditions and the single assignment `$VN.mainCharName = "<input>"`. It does not run the authored file or its SetPlayerName command. Ordinary play keeps the existing route.

**Ownership.** `LL_Input` supplies the prompt. Each panel request records only an explicit nonempty acceptance. Hiding the panel without accepting or stopping the trial cancels the request. Only the runner can retire that step and write the captured string to the session's existing player-name link. The input is treated as literal data. Extraction preserves the nested braces. Each child maps local indices through its immediate parent and returns to that parent's physical row. The runner never advances the source conversation.

**Evidence.** In a disposable P0Isolation copy, copy `Tests/Editor/NestedInputTrial.cs` to `Assets/NestedInputTrial.cs` and use the flower trial's batch arguments with `-executeMethod NestedInputTrial.Begin` and a fresh log. Unity 6000.3.8f1 passed 40/40 once, including 20 simulation checks. Missing binding and edited source stopped with diagnostics. Empty, stale, cancelled, duplicate and reentrant submissions caused no extra write. Three real Game Scene sessions exercised panel hide, StopConversation and uGUI acceptance. Typing left the file unchanged. Acceptance captured Ada Lin before the runner wrote it. The presenter and history recorded inner, outer and root narration on rows 7, 9 and 11 once each. The legacy queue stayed idle and Home cleared session state. The probe logged zero runtime errors. The pre-Play SearchDatabase exception and 325 DOTween missing target or field errors at shutdown recurred.

**Limits.** This covers one synthetic two-level path and an explicit typed assignment. Arbitrary branch depth, mixed choice and input, general operator evaluation, edited return recovery, other locales, physical keyboard and player checks remain open. Next test a choice inside a condition with two different return targets before widening the runner. P5c and production activation remain deferred.

### P5b mixed branches and authored input at `608d004` (2026-12-26 UTC)

**Scope.** The isolated input trial now compiles checked child views with physical continuations. Choices and both sides of a condition retain their own parent origin. Reaching the end of a nested choice can exhaust two bodies before the next parent instruction. The runner owns these jumps, segment offsets and the single commit. The legacy conversation cursor stays at zero. A changed source is rejected using the original resource key.

**Actual script.** The pinned zh-Hans `Dialogue Files/testing/testFile` window runs rows 15–57 from Main Menu through the actual Say presenter, input and choice panels. Row 18 binds the literal accepted string to the existing registry's SetPlayerName action once. No raw input is split into commands. The name comparison treats the linked value as a string. The two synthetic conditions still use the existing expression evaluator. This trial does not generalize other tag, operator or command semantics.

| Submitted name | Condition rows | Choice results | Parent history |
| --- | --- | --- | --- |
| Spiderman | 22–24 | 37–38 and 42–44 | 56 and 57 once each |
| Ada Lin | 28–30 | 37–38 and 46–48 | 56 and 57 once each |
| A, B == C | 28–30 | 51–53 | 56 and 57 once each |

**Evidence.** Use the [nested input procedure](#p5b-nested-input-at-8d46b40-2026-12-26-utc) with `-p5Mixed` and a new log. Each of two final runs passed 98/98, including 32 simulations of a choice inside a condition, input in either arm, differing return paths, repeated signals and changed source. In actual Play the command observer forwarded the literal value to the original registered action. The UI confirmed both parts of rows 24 and 29 and all three parent histories. The earlier nested control passed 40/40 and the Load2 control passed 83/83. The initial mixed run exposed a test assumption about spaces after the choice marker. The next exposed lost source attribution after an edit. The test now preserves the original titles and the runner retains the initial origin.

**Boundary.** These P5b samples are Editor-only. No general script activation, arbitrary expression support, physical keyboard, standalone or subjective checks. The startup SearchDatabase exception and DOTween missing targets after Home (1,760 and 2,091 in the two runs) remain known issues.

### P5c operation ownership and chapters at `5199ffe` (2026-12-26 UTC)

**Entry and fallback.** Use a disposable P0Isolation project with a unique product beginning with `GoldfishP5QA`, no Git directory or file, original assets and empty data directories. The isolated batch Editor needs the explicit `-goldfishChapterTrial` argument at New Game. Omit that argument and start a fresh Editor process for the legacy path. The switch is absent from player builds. Never reuse a running session for fallback.

**Scope.** The trial accepts the versioned Chinese and English Yuri opening through row 3 and Tsumugi opening through row 5, a restricted inline Say window and disposable QA resources. Only the reviewed Cinematic calls retain their legacy unused speed flag. Other unresolved calls stop before dispatch. The QA scopes exercise the same registry as wait, SetLayerMedia, autohighlight and Load. The story cursor, source, wait barrier, return queue and chapter exit belong to StoryRunner. The legacy reader stays idle. The presenter exposes the active conversation and segment to observers.

**Command contract.** Each operation has its own ID. Each completion, failure or cancellation must match both its step and ID. A nonblocking call starts before the next call on its line. A waited call blocks later launches until its own successful completion or targeted fast-forward. A prompt can fast-forward the matching wait without consuming the following speech. Natural completion and fast-forward retire the handle before invoking its effect. Cancellation suppresses that effect. A command registering its effect after yielding still has its original owner. Interruption stops the owned panel fade. An exception or failed waited Load reports the original resource and row and leaves later instructions unexecuted. A queued Load preserves the incoming object at progress zero until exhaustion. Replacement clears the outgoing queue and cancels remaining operations before entering the target. Duplicate completions, stale errors, failed waits and redelivered exits cannot advance the new chapter.

**Reproduction.** Use Unity 6000.3.8f1 with the [P5b batch options](#p5b-flower-choice-at-0b21365-2026-12-26-utc), a fresh log for each invocation, no `-quit` and the explicit argument above. Run one Editor at a time. Copy `Tests/Editor/ChapterCommandLifetime.cs` and `Tests/Editor/ChapterCommandSequence.cs` into `Assets/Editor` in the copy. These are the unmodified QA probes from `0c42ad2`. Copy `Tests/Editor/ChapterOperationChecks.cs` to `Assets/ChapterOperationChecks.cs` for runtime assembly access.

| Probe | Options | Expected result |
| --- | --- | --- |
| `ChapterCommandLifetime.Begin` | Default or `-p5Natural`, each with and without `-p5English` | One outgoing effect in the control. No outgoing watch pending or firing in Tsumugi. One advance from row 3 to row 5. |
| `ChapterCommandLifetime.Begin` | `-p5Sequence` with and without `-p5English` | Eight strict rows. Tail entered once. A and B each exit once. No late callback. C resumes once. Failure stops at row 2. |
| `ChapterOperationChecks.Begin` | No extra flags | Simulation and live handler checks cover overlap, registration after yield, targeted interruption, duplicate and stale signals, handler exceptions and terminal state. |
| `ChapterCommandLifetime.Begin` | Omit the trial argument and use `-p5Sequence -p5ExpectLegacy` | Reproduce the old callback exposure and continuation as a negative control. |

Run `pwsh -NoProfile -File Tests/CommandRetirement.ps1` for the offline strict checks, with `-ExpectLegacy` for the baseline, or with `-ChapterTrace <log>` for a sequence replay. The offline host adds P4 compiler dependencies and selects ownership only for the strict run. It does not model timing, actor access or presentation.

**Evidence.** The strict offline gate passed 6/6 and the legacy route matched 6/6 known outcomes. The independent `RunnerStepReview.cs` probe from QA `0ce3fbb` passed 82/82 against these sources with Unity's compiler and Mono. The earlier direct Reject misuse could change a different or cancelled session. It was a synthetic misuse, with no observed production misdelivery. Source checks now reject foreign or retired setup failures. Asynchronous panel failures and cancellation require the captured step. Operation notifications require the original step and ID even at identical coordinates. The new operation probe passed 27/27, including 20 simulations and a scenario where a newer, unrelated command remains pending after a targeted skip.

All six strict configurations passed on the final candidate. Both the advance and natural controls reached Tsumugi row 3 without a pending or stale outgoing watch. One advance reached row 5. Both locales passed the chapter sequence repeatedly. The eight measured rows per locale replayed through the independent verifier. `Owner,Tail` became `Tail`. Replacement took `A,Drop` through B to C. Each exit ran once, stale deliveries produced no effects, and only C's release resumed the line once. The failed waited Load retained row 2 of `Dialogue Files/P5QA_Failure` or `Dialogue Files/P5QA_Failure_eng` and reported the missing target without running the next mark. The initial strict run caught a one-frame mismatch between the new cursor and the previous active prompt. Confirmation now closes that prompt synchronously.

The zh-Hans negative control ran the same sequence without the trial switch. It reproduced the measured legacy outcomes of six late effects, two calls on C and a target-only warning followed by continuation. It showed no extra story advance. Compare this with zero late effects, one effect on C, a source location and zero continuation in both trial locales. The original QA Editor probes match `0c42ad2` line for line.

**Integration checks.** All 123 game, button and localization sources compiled against the isolated Unity references with the Editor defines and Editor assembly references removed. This source check did not launch or build a standalone player. The final nested input regression passed 40/40. The known pre-Play SearchDatabase exception recurred. Some chapter runs reported one DOTween missing target at shutdown. The nested input control reported 811 after repeated Home transitions.

**Next boundary.** These results cover the isolated P5 samples. The opening still has its separate P5a control. Full-script dispatch, unresolved syntax, automatic reading and read credit on the new path, persistent saves, stage restoration, standalone input, pacing, audio mix and visual acceptance remain open. P6 presentation handles must confirm only on the same current runner step. No independent stage state or second progress writer was added here.

## P6 — Move stage state one medium at a time

`StoryRunner` commits logical results. `StageState` records confirmed targets. Presenters own interpolation, temporary materials and playback handles. After a medium moves over, use its confirmed state for history and restoration. Screenshots are previews only.

| Step | Snapshot contents | Existing implementation and acceptance |
| --- | --- | --- |
| P6a — Actors and dialogue | Instance and definition IDs, visibility, speaker, display name, facing, order, position, scale, expression, highlight and text segment | Reuse `CharacterManager`, `Character_Sprite`, `TextArchitect`, sprites and fonts. Use definition or prefab defaults. Preserve hidden actors. Resolve `HondaL` to the correct actor even when the display name is Honda. |
| P6b — Backgrounds and video | Panels, depth, empty layers, media IDs, video audio flags, filters and memory mode | Reuse `GraphicPanelManager`, `GraphicObject`, shaders and videos. Clear surplus layers, discard late callbacks and release owned materials and `RenderTexture` instances. |
| P6c — Audio and timing | Persistent tracks per channel, loops, target volume and required parameters. Keep one-shot cues separate. | Reuse `AudioManager`, `AudioChannel`, `Main.mixer` and audio assets. Avoid duplicate tracks on menu, chapter, history and load transitions. Never replay one-shot cues on restore. |

Every presenter must define four behaviors.

- **Normal.** Animate at the authored pace. Report completion for operations that require a wait.
- **Fast-forward.** Reach permitted targets immediately and commit required story effects. Stop at mandatory choices.
- **Restore.** Apply confirmed values directly. If memory mode is active, set it active instead of replaying `togglememory`.
- **Cancel.** Stop only owned coroutines, tweens, video preparation and audio work. Reject stale callbacks. Retire broad `KillAll` usage incrementally while preserving script entry points.

**Exit.** Capture an in-memory snapshot during Honda's dialogue after Yuri leaves. Recreate the presenters and restore. Yuri still exists, remains hidden and can reappear. Layers, actors, filters and sustained audio agree with uninterrupted play. The initial target is logical and visual state agreement. Frame-accurate video, animation and sample-accurate music continuation are separate decisions.

**Fallback.** Revert a single medium at the next session boundary. Keep a single writer for every property.

### Combined runner and stage trial from `6048f53` (2026-12-26 UTC)

**Integration.** Local merge `b1c3444` includes the exact `cdc4cb4` sustained audio checkpoint, its `f542620` graphics parent and the P5/P6a runner. Both sets of test hooks are retained. [The runner](../../Assets/_Main/Scripts/Core/Dialogue/Managers/StoryRunner.Media.cs) remains the sole writer of story progress and confirmed state. The trial still requires explicit selection at the Main Menu of a disposable Editor batch session. The ordinary New Game and Load paths do not select it.

**Protocol.** Allow the Main Menu to release the persistent music channels before binding. Resolve the [reviewed source rows](../../Assets/_Main/Scripts/Core/Dialogue/Managers/StoryRunner.MediaPlan.cs) against the typed catalog. A non-waiting command starts a provisional group that can join only its designated speech. An explicit wait holds the command until its media are ready. Neither releases the player prompt. Preserve the intervening `wait(1)` and the parallel opening highlight call. Confirming a reveal checks its exact session, step and operation, text completion, owned layers, prepared decoder, settled memory, fades and channel gains. Consume all required results on the main thread before publishing the new immutable state and completing the step. Cancellation and failure retire pending work. Decoder failure or a lost binding stops the sample with a source diagnostic. Fast-forward cannot satisfy a missing decoder. The media readiness timeout is 20 real seconds in this test.

**Reproduction.** Use the isolated P6c setup below with one background worker. Copy [RunnerMediaTrial.cs](../../Tests/Editor/RunnerMediaTrial.cs) next to the three P6 companions under the copy's Assets. Run `ActorStageTrial.Begin` with `-batchmode -force-d3d11 -noaudio -job-worker-count 1 -stageVisuals -stageAudio -runnerMedia` and repeat with `-trialEnglish`. Use [OpeningTrial.cs](../../Tests/Editor/OpeningTrial.cs) separately with `OpeningTrial.Begin -runnerStage -runnerMedia` and `-nographics` in place of the D3D11 option. Keep the scripts out of live Assets.

| Trial | zh-Hans | English | Verified observations |
| --- | --- | --- | --- |
| Opening | `mopenzh4` 119 | `mopenen4` 119 | Shot19 and Shot20, real input, pause, append, history, silence and a new legacy session |
| Combined | `mactorzh2` 407 | `mactoren2` 404 | Focused legacy control, cancellation, continuous runner and a fresh scene from a retained Honda wait, followed by video checks |

**Scope.** The actor excerpt uses the same selected command groups and skips as P6a. It starts with an empty Cinematic layer. Compare the three prompts against the legacy control, including the same hidden Yuri returning, the HondaL alias, Asako's highlight, explicit memory and CRT values, image and empty depths, music identity, loop, mixer and target gains. Restore twice without changing the prompt, adding history, restarting the sustained source or issuing a cue. The Natasha probe uses only the real muted video and following narration at 290–291 or 287–288. The separate waiting variant prefixes `[wait]` on its in-memory command projection only. Stop before the next authored row, including the duplicate flag in Chinese. These are bounded samples. No broad chapter handoff, real slot import, playback position, visual review, listening test or default switch is covered.

**Binding regression.** QA `6f7ea29` demonstrated a false confirmation after substituting a different still texture while keeping its declared path. This was injected, with no evidence of spontaneous drift during normal play. A surface now retains the resolved resource and original component identities. A compatible restore repairs the owned RawImage and material main texture. A mismatched pending texture cannot confirm. For video, require the original clip, player, routed audio, render target, material and displayed texture plus a running decoder. The integrated probe corrupts still and video bindings deliberately, checks their repair on redraw and rejects a changed binding while the decoder is pending.

**Independent checks.** Run QA `StageRestore.ps1 -Trace <Chinese integrated log>` in strict mode. For QA `6f7ea29` copy its `StageReplayReview.cs` and the recorded Chinese control as instructed in `Tests/StageReplayReview.md`. In this existing isolated project only, prepend `#define QA_STAGE_AUDIO` and narrow its product guard to exact `GoldfishP6aCore0444`. Use the same D3D11 batch settings with `StageReplayReview.Begin`, then `StageReplayAudit.ps1 -Log <new log> -Audio` without an expected-defect switch. No comparison or test stimulus was changed.

**Evidence.** The strict Chinese comparison matched seven frames with no discrepancies or missing evidence. Both locales showed fresh audio sources in the recreated scene, the same Yuri within each run and zero one-shot starts during restore. Both video timing probes decoded 3840×2160 frames and stayed muted. The independent `mreplayQA` run passed 152 checks and both deliberate substitutions were repaired. The strict audit passed. The known pre-Play SearchDatabase exception and DOTween missing targets after scene transitions recurred. The first opening check referenced the graphic instead of its containing layer. The first combined preflight rejected the two bare graphics flags at Yuri 212. Both were corrected before acceptance. The catalog still reports unused flags. These exact pinned backgrounds use the measured defaults for both immediate and speed.

QA `6f7ea29` also passed the callback guard (82 checks) and command lifetime (2,208 checks over 32 paths) against the integrated code. All 133 game sources compiled without Editor symbols. The tests left the disposable slot directory empty.

**Next.** P7 can use the combined confirmed targets at a stable prompt. The fresh-scene trial admits only the first confirmed Honda wait in its exact edition. It carries no save envelope, variables, history or branch stack. Validate those in a detached, versioned candidate before changing any live session. Keep profile and preference scope separate, prove the five recovery routes and rejection matrix in memory, and retain legacy fallback before testing isolated disk writes.

### P5 runner with P6a actor and dialogue operations (2026-12-26 UTC)

**Scope.** Merge `4f9d4e9` combines `b177ae2` and the exact `4059f26` foundation below. [StoryRunner.Stage](../../Assets/_Main/Scripts/Core/Dialogue/Managers/StoryRunner.Stage.cs) is enabled only through an explicit Editor batch request from an idle Main Menu in `P0Isolation`. Normal New Game, Load and the separate P5c chapter sample do not select it. Start a fresh legacy session to leave the trial.

**Ownership.** A reveal holds the exact step and presenter operation. Only the active runner can accept the result, publish immutable actor and text targets and complete that step. A bare reveal completion cannot bypass this check. A text revision distinguishes identical replacement builds even after completion. A failure retires the handle and records the resource and line. Stop leaves foreign text alone. Restore at the same confirmed prompt reapplies its state without advancing or adding history. This is a local redraw only.

**Selected source.** [StoryRunner.Actors](../../Assets/_Main/Scripts/Core/Dialogue/Managers/StoryRunner.Actors.cs) preflights the two pinned editions and folds selected creation, visibility, facing, scale, position and sprite commands into three targets. The speaker determines the highlight. The legacy reader treats a flag followed by a negative number as empty. In these rows only, require that the immediately following token actually supplied the same typed negative axis. No shared parser exception was added. The next position is the first command of the next selected group, or the untouched media row after the third wait. The omitted story and intermediate transitions are outside this test.

**Reproduction.** Use the disposable P6a setup below with one background worker. Place the three test scripts from `Tests/Editor` directly under the copy's `Assets`. Add `-runnerStage` and select each method below in a separate process. Use `-trialEnglish` only for the English runs. No script in this table belongs in live Assets.

| Method | Passing logs in GoldfishP6aCore0444 | Observations |
| --- | --- | --- |
| `OpeningTrial.Begin` | `open6zh` 115, `open6en` 115 | Shot19, Shot20, real input actions, 0.500 s WA, append, history and fresh legacy control |
| `FlowerTrial.Begin` | `flowers6fix` 87 | Both authored answers, typed reward once, child 20 or 24 and one parent at 28. The simulation still uses P5 without a renderer. |
| `ActorStageTrial.Begin` | `actors6zh` 215, `actors6en` 212 | All six live view digests match the controls below before and after repeated restore. Hidden Yuri reappears on the same instance. HondaL keeps the Honda label. Cancellation, same-text replacement, failure, duplicate delivery and previous-session callbacks are covered. |

All five processes exited 0 with zero errors during observation. The first flower simulation attempted to complete a staged reveal without a presenter and correctly failed. The live runs use the real presentation. Independent `RunnerStepReview` from `0ce3fbb` passed 82 checks. All 127 runtime sources compiled without Editor symbols. No slot or preview was created. The known pre-Play SearchDatabase exception and DOTween missing targets after scene changes recurred. These headless checks do not establish subjective visuals, timing or player compatibility.

**Next.** Integrate P6b and P6c through their own handles. Publish combined targets only after all participating results belong to the same step. Keep command side effects, legacy history and the read ledger separate. Full-stage parity, hidden-actor recovery in production, new-save restoration and ordinary player activation remain open.

### P6a isolated actor and dialogue trial from `608d004` (2026-12-26 UTC)

**Status.** Editor-only, opt-in foundation on `codex/goldfish-p6-stage-state`. The production entry, P5 runner, commands, history, slots and authored sources are unchanged. P6 remains open. The probe supplies explicit logical results for three selected waits and compares against production presenters in a separate scene. At this foundation checkpoint, P5 did not yet publish these results.

**Runner contract.** [StageState](../../Assets/_Main/Scripts/Core/Stage/StageState.cs) freezes a back-to-front cast including hidden actors, their definition keys, display names, priority, pose, facing, per-layer sprite keys and absolute highlight. Unspecified pose and layer inputs use prefab defaults. [StagePresenter](../../Assets/_Main/Scripts/Core/Stage/StagePresenter.cs) binds one idle scene and session and refuses active legacy playback. Give it a fresh empty cast, a ready dialogue canvas and the existing typewriter. Keep it exclusive to this medium for that session.

1. At an admitted operation boundary, resolve aliases and expressions once. Supply the speaker ID separately from the expanded label, the immutable edition and visible line and part, the expanded prefix and segment, and the segment speed. The proposal contains no scene handles. `Present(target, fadeActors)` uses the existing typewriter and optional 0.3 second visibility fades. The other pose inputs must already represent settled targets. The runner owns delays, command grouping, automatic highlight decisions and eligibility for fast-forward.
2. Retain the operation alongside the P5 step. `FastForward(op)` settles only that operation. `TryConfirm(op, out state)` consumes a completed presentation once. The runner checks that its own step is still current before publishing the returned immutable value and completing its wait. Keep the next instruction, branch stack, read credit and prompt ownership in the runner.
3. `Cancel(op)` invalidates pending work and stops only its reveal and fades. Discard provisional views at scene retirement or apply a compatible confirmed state. `Restore(state)` resolves every required definition, prefab, layer and sprite before applying absolute values. It sets label and type directly, without triggering randomized speaking animation, command dispatch, history capture or audio. A smaller roster or changed definition needs a fresh scene in this slice.

**Reproduction.** Make a disposable P0 copy with company `P0Isolation`, a unique product starting with `GoldfishP6a`, empty data directories and no Git metadata. Place [ActorStageTrial.cs](../../Tests/Editor/ActorStageTrial.cs) at `Assets/ActorStageTrial.cs` in the copy for access to internal members. Run Unity 6000.3.8f1 with `-batchmode -nographics -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod ActorStageTrial.Begin -logFile <fresh-log>`. Repeat in a fresh process with `-trialEnglish`. Let the probe exit. Menu transitions can write disposable settings.

**Evidence.** In `Goldfish-P6a-608d004`, `zh-settled.log` passed 263/263 checks and `en-settled.log` passed 260/260. Each process exited 0 with no runtime errors during the probe. Each used Main Menu and New Game three times. The first leg dispatched selected unmodified actor commands and sought to real speech through `Say`. The second presented independent result fixtures continuously, retaining the first confirmed state in memory. The third used a recreated Game Scene, applied that retained state twice and presented the remaining two results. The fixture retires the opening and empty queue before each stage leg. It grants no read credit. No slot or preview was produced.

| Checkpoint | zh-Hans row.part and view digest prefix | English row.part and view digest prefix |
| --- | --- | --- |
| HondaL shown as Honda, Yuri hidden | 217.1 `81442C63EB9D39FA` | 215.1 `84FAA3753145A04A` |
| Asako speaking, HondaL dimmed | 219.2 `A3CC6720BA83891F` | 217.2 `73ED42A2F0C0F351` |
| Same Yuri reappears, HondaL hidden | 365.2 `BC2FC36B8BC6C192` | 367.2 `5824C54EBD73EF29` |

The measured view trace matched across all three legs in each language. It includes text hash, name, font, speed, order, anchors, scale and sprite names. Separate checks cover identity, per-layer facing and tint, highlight, label visibility, typing completion, hidden reuse and scene disposal. Chinese text hashes also matched the independent QA recording from `c76ed53b` at cursors 216, 218 and 364. An observer on the persistent SFX root detected a test child and zero additions during both restores through settling. Cancellation, late and duplicate completion, fast-forward, rejected sprite input, separate instance and definition, narration and prefab defaults were exercised.

The first abbreviated control omitted the narrator's WA speed reset. Retaining that preceding row corrected the comparison. The first English run matched the views but logged two localization preload errors after Home. Waiting for initialization before and after each test locale selection removed those errors. Production locale handling is unchanged. The known pre-Play SearchDatabase exception recurred. DOTween safe mode reported 428 and 416 missing targets respectively, predominantly RawImage. Their individual origins were not traced. About 23 minutes including shared Editor waits and the initial import. No human review.

**Boundaries and next work.** This checks selected actor and dialogue states in memory. It skips intervening story content. No player build, foreground input, visual or timing sign-off, cold save, branch resume or full-stage result. The production hidden-actor and history defects remain. P5 integration must supply confirmed command results and select one writer at session creation. P6b should add panel identities and per-depth empty, image or video targets with explicit video audio, memory and filter values. Use absolute filter state and retire owned transitions and video targets on replacement. Keep sustained channels and one-shot event verification separate for P6c. Compare the complete route with the QA stage comparator only after all media supply observations. Roll back by opening a fresh session on the unchanged legacy path.

### P6b isolated graphics, video and filter trial from `4059f26` (2026-12-26 UTC)

**Status.** Editor batch opt-in on `codex/goldfish-p6-stage-state`. No change to legacy playback, script parsing, authored assets, history, slots, scene entry or P5 scheduling. This slice tests selected operation boundaries. Full-stage P6 and P7 remain open.

**Runner contract.** [StageVisuals](../../Assets/_Main/Scripts/Core/Stage/StageVisuals.cs) lists every named panel and its ordered, unique depths. Keep a cleared slot as `new StageLayer(depth)`. Omit a depth only to remove it. Store a full Resources key, video kind and positive audio flag. Memory and CRT are absolute values. No Unity object or transition handle belongs in the snapshot. A null `StageState.Visuals` means this medium was never confirmed.

1. Bind [StageVisualPresenter](../../Assets/_Main/Scripts/Core/Stage/StageVisualPresenter.cs) once to an idle session with empty panels. Keep the legacy media handlers out of that session. The probe alone retires the settled opening shot. No automatic takeover is installed.
2. Give `Present(target, speed, mask)` the resolved result of an admitted operation. It interpolates the existing transition shader at three times speed and the memory canvas at one unit per scaled second. CRT and requested video mute state settle on confirmation. `Restore(target)` skips fades, sets memory directly and starts a new decoder muted when necessary. `FastForward(op)` skips interpolation but still requires a prepared, playing video with an allocated target and a frame. An unchanged clip keeps its player and can change mute.
3. Hold the operation alongside the runner step. Poll `TryConfirm(op, out visuals)` while that step remains current. Publish `confirmedActors.WithVisuals(visuals)` only after every required medium confirms. Keep unaffected confirmed media when composing later steps. Do not advance a story cursor inside a presenter. Monitor `op.Error` and enforce a host timeout. On failure, lost binding or a superseded step, call `Cancel(op)` and restore the last confirmed state or discard the session.
4. The adapter uses the existing `GraphicPanelManager`, `GraphicLayer` and `GraphicObject` constructors. Legacy fade completion can destroy every predecessor on its layer. The adapter drives each owned material directly, so cancellation and replacement retire only the corresponding objects. It detaches error callbacks, stops the video and audio source, releases and destroys the render target and destroys the material and renderer. Scene retirement also restores the prior CRT switch. No changes to legacy fades or video overloads were needed. Roll back at a fresh session boundary.

**Reproduction.** Use the P6a disposable copy procedure. Also copy [VisualStageTrial.cs](../../Tests/Editor/VisualStageTrial.cs) to `Assets/VisualStageTrial.cs`. Run Unity 6000.3.8f1 with `-batchmode -force-d3d11 -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod ActorStageTrial.Begin -stageVisuals -logFile <fresh-log>`. Repeat with `-trialEnglish`. The shared harness writes `P6b` observations and a combined `P6a exit` footer.

**Evidence.** In `Goldfish-P6a-608d004`, `visual-zh-final.log` passed 473 checks and `visual-en.log` passed 470. Both exited 0 with zero observed runtime errors. Each matched all 11 ordered actor observations from QA `0ce3fbb`. All nine visual observations per locale matched the panel, layer, audio flags, memory, overlay and CRT expectations from the three live samples in QA's `Tests/Fixtures/StageRestore.zh-Hans.txt`. The probe also requires zero old graphics. It uses a focused live control with selected legacy commands, a continuous opt-in run and a fresh scene restored at the first checkpoint, then proceeds through the remaining two.

| Yuri cursor and part, Chinese / English | Confirmed result |
| --- | --- |
| 216.1 / 214.1 | Hidden Yuri, HondaL labelled Honda, Background09, empty Cinematic depth 0, memory on at alpha 1 |
| 218.2 / 216.2 | Same layers and memory, Asako speaking, Yuri still hidden |
| 364.2 / 366.2 | Yuri visible again, Background07, empty Cinematic depth 0, memory off at alpha 0 |

All three retain ForeGround with zero depths and CRT off. Separate mixed targets use Shot74, ShotVedio01, synthetic empty depth 7 and CRT on. Both scenes per locale decoded advancing 3840×2160 video with one routed audio track. The probe changes audio in place, restores mute, cancels an active `diagonal` shader transition, fast-forwards replacement, checks destroyed material, player, source and render target references after a frame and verifies cleanup across Home. It injects a late callback after cancelling preparation and a current decoder failure. Invalid inputs and a foreign layer block confirmation. The test checks state and resource lifetime only. No pixel, sound, exact frame, timing or player-build acceptance. Windows Media Foundation reported unknown color primaries and possible color shift on fallback. The Editor still logged a TestDialogueFile type warning, the pre-probe SearchDatabase exception and DOTween missing-target diagnostics around menu transitions (294 Chinese, 293 English). The 292 / 291 RawImage warnings fell between the last live control and first continuous sample. Each run also had two CanvasGroup warnings. Individual origins remain unresolved.

**Source boundaries.** [LegacyContracts](LegacyContracts.md#L183) records the two Natasha paths. Chinese / English rows 284 / 281 set Shot74 at depth 1. Rows 290 / 287 request the muted video at depth 0. Chinese 292 repeats `-l` and remains rejected. English 289 validly replaces depth 0. Do not infer a common correction. The mixed target trial uses the valid setup and synthetic interruptions without dispatching the malformed command. [Unresolved blend inputs](LegacyContracts.md#L95), including Yuri 264 / 262 `Shot23-i`, require review. Missing masks fail preflight here. No new speed aliases or guessed asset substitutions.

**Next.** P6c should add confirmed per-channel sustained targets with key, loop, gain and pitch. Retain one audio owner per session. Test changes to gain, loop and pitch on a reused clip because `AudioChannel.PlayTrack` currently returns the same named track without updating those parameters. Keep video audio local to its surface and one-shot events outside restored targets. Verify duplicate prevention across Home and recreation before comparing full-stage samples with the strict QA comparator. No P5 integration or save migration yet.

### P6c isolated sustained audio and combined stage comparison from `f542620` (2026-12-26 UTC)

**Status.** Opt-in Editor batch on `codex/goldfish-p6-stage-state`. The focused P6 stage trial now covers all three media. The test fixture supplies proposals and waits. The production path, P5, authored dialogue, mixer settings, history, slots and story progress remain unchanged. Runner integration was pending at this checkpoint. P7 remains open.

**Audio contract.** [StageAudio](../../Assets/_Main/Scripts/Core/Stage/StageAudio.cs) stores an ordered set of unique nonnegative channel IDs, full music or ambience Resources keys, loop values, target gain in [0, 1] and positive pitch up to 3. No playback offsets, handles, mixer preferences or cue events. An empty set means stop all sustained tracks. A null `StageState.Audio` means this medium has no confirmed state yet. Video audio stays with its visual surface.

1. Wait for Main Menu to release channel 1 and all former sources and volume routines to drain. Bind [StageAudioPresenter](../../Assets/_Main/Scripts/Core/Stage/StageAudioPresenter.cs) to the idle session. It lives on the scene dialogue object and leases the persistent AudioManager. The legacy PlayTrack and StopTrack entry points on AudioChannel reject competing writes only while the opt-in lease is held. A new session can choose the legacy path after scene retirement.
2. Give `Present(audio, startGain)` a complete target. Starting gain affects new sources only. Group separate starting gains as separate operations. Resolve authored flags and timing in the runner. The legacy command reads immediate but does not pass it to playback. No alias or command semantics were changed. New sources use AudioTrack under actual AudioChannel containers with the existing music mixer group, including ambience. The presenter applies the existing 0.5 gain units per scaled second. It keeps the previous track registered through the transition. A retained key updates gain, pitch and loop on the same source without reissuing Play. A nonlooping track has no inferred end event in this slice. Omit the channel to retire it before an intentional replay.
3. Retain the operation handle with its runner step. `FastForward(op)` settles gains. `Restore(audio)` reconciles absolute targets immediately. `TryConfirm(op, out confirmed)` consumes a settled handle once and updates channel registration. Compose `state.WithAudio(confirmed)` while carrying the confirmed visuals. `WithVisuals` also preserves audio. Only the runner should publish the aggregate after every required confirmation for the current step. Cancel pending handles on interruption and reconcile any already completed medium with the last published state.
4. `Cancel(op)` restores retained gain and stops and destroys provisional sources. Home also retires confirmed tracks, removes presenter-created containers and releases the service before menu playback. Unity defers destruction until the end of the frame. Stale operations cannot confirm, cancel or fast-forward their replacements. Keep one-shot SFX and voice dispatch on the live event path. The sustained contract rejects those keys and never calls either cue method.

**Reproduction.** Follow P6b isolation with [AudioStageTrial.cs](../../Tests/Editor/AudioStageTrial.cs) beside both companions in the disposable copy's Assets. Add `-stageAudio` alongside `-stageVisuals`, retaining `-batchmode -force-d3d11 -noaudio` and the same entry method. Launch a second process with `-trialEnglish`. The harness still writes its combined check count under `P6a exit`. The normal leg uses real playsong handlers on Yuri 216 / 214 and 364 / 366 (Chinese / English physical lines). It exercises selected commands, skips intervening story and observes settled prompts. The second leg presents proposed results and retains the confirmed first wait in memory. The third leg restores that wait twice in a fresh scene, then presents both later waits. No save serializer, slot or preview is involved.

**Evidence.** In `Goldfish-P6a-608d004`, `audio-zh-final.log` passed 574 checks and `audio-en-final.log` passed 571. Both exited 0 with zero observed runtime errors. Each matched 11 ordered actor observations from QA `0ce3fbb` and nine visual observations against the three live expectations. The transition tests exercised these additional cases.

- Channel 1 retained one Honda and Asako source across the first two prompts and replaced it with one Asako and Yuri source at the last prompt. A same-key edit changed loop to false, gain to 0.25 and pitch to 1.25. Channel 0 simultaneously held RainyMood at zero gain and pitch 0.8. Cancellation rolled back gain and retired a replacement started at 0.125. Fast-forward restored the prior music settings. The final empty target left zero sources.
- Home interrupted a crossfade. Both old source objects disappeared. The same AudioManager played exactly one menu source, then the reconstructed scene created fresh playback. The cue start observer recorded one real DemoHonda_switch Play call in the positive control and zero during restoration through the settled first wait. The separate SFX child observer also saw zero additions.
- The trial buffers independently measured live frames, reads the logical snapshot before restore and samples the recreated views. Restored coordinates come from the applied speech result. The label, text, actor, panel, overlay, filter and audio observations come from presenters. The runner cursor is deliberately idle. Run QA `0ce3fbb:Tests/StageRestore.ps1 -Trace <Chinese-log> -SelfTest` with its sibling comparator. Its strict mode passed all 32 comparator checks and found zero discrepancies across seven frames, including fresh ownership and cue evidence. It pins Chinese content. A separate English field comparison matched the first snapshot and all three recreated frames with their live counterparts at 214.1, 216.2 and 366.2.

**Limits and next work.** These checks establish target state, source registration, routing and Play calls. No audible mix, playback position, sample precision, rendered pixel or full narrative acceptance. The Editor retained SearchDatabase and TestDialogueFile diagnostics, DOTween missing-target warnings (2 Chinese, 2 English) and possible video color shift on Windows Media Foundation fallback. Integrate the three confirmations into one P5 session owner before P7. P7 still needs real runner positions, branch and return state, pending interaction, typed variables, history and profile separation, repeated input, and cold recovery tests. A stage-only comparison cannot establish any of those.

## P7 — Prove restoration in memory before writing new saves

### P7a — Define a resumable point

Record both the line and segment currently on screen and the next unexecuted instruction after valid input. Include branch return positions, typed variables, pending choices, stage targets, a content version and a save format version. Persist data and stable IDs. Leave scene references, delegates and coroutines with their runtime owners.

**Proposed initial behavior.** Capture at a completed segment waiting for input or an unanswered choice. During printing or transitions, show a localized pending message such as "Waiting for this segment to finish" and allow cancellation. Confirm success only after the write succeeds. Saving at arbitrary instants would require separate rules for partial text and concurrent presentation.

#### P7a detached candidate trial at `df4e591` (2026-12-26 UTC)

**Status.** Editor-only in-memory foundation on `codex/goldfish-p6-stage-state` after combining `cdc4cb4` and `6048f53`. This checkpoint stops at detached preparation. No slot format, storage, profile write, live session replacement or change to StoryRunner. The runner integration and P7 memory acceptance remain open.

**Boundary contract.** [ResumeCandidate](../../Assets/_Main/Scripts/Core/Stage/ResumeCandidate.cs) schema 1 uses one-based physical rows and parts. Part zero is a non-speech instruction. Retain the displayed location separately from the next unexecuted instruction. An unanswered choice has a null destination. A pending text request carries the prompt and the next assignment, without a submitted answer. Branch frames run outermost first and include the physical header, arm, optional choice index and exact return row. The next executable row can follow blank return rows. The queue represents the remaining ordered tail, excluding the active wait.

- Construct [ResumeRule and ResumeCatalog](../../Assets/_Main/Scripts/Core/Stage/ResumeCatalog.cs) from independent reviewed source views, exact editions, variable types, layouts and instruction bindings. Require a single speech unit from the validated DialogueSegmentMap on the full path. Keep the locale prefix. The speech map supplies no identities for commands or interaction prompts. The trial supplies explicit reviewed IDs for those and the queue. Broader execution requires a reviewed instruction index. No nearest text, row, language or version fallback.
- Call `catalog.Capture(runner, step, stage, variables, tail)` on the current owner after all required media settle. A pending reveal, transition, stale owner or invalid queue cannot publish. The caller owns the completion barrier for independently confirmed visuals and audio at this P5 revision. In a staged runner the actor and speech references must come from its confirmed result. Use null stage only at an explicitly reviewed interaction with no prior presentation. Project each variable once into the detached input dictionary. Limit values to strings, booleans, Int32 and finite Single or Double. The candidate sorts ordinal keys and retains immutable values and StageState. Omit one-shot events, mixer preferences, read markers, callbacks, timers, scene references and operation IDs.
- `ResumeMemory.Encode(candidate)` produces a private canonical string for the trial. [ResumeMemory.TryPrepare](../../Assets/_Main/Scripts/Core/Stage/ResumeMemory.cs) requires the independently selected locale and catalog. It validates the length, checksum, supported schema, exact resource and edition, unique unit, complete boundary, every queue entry, value types and stage inventory before returning a detached candidate. Unknown or noncanonical fields fail. The checksum detects accidental damage only. No type-driven deserialization. The trial bounds payloads at 1,048,576 UTF-16 code units and nesting at 24. These are probe limits. Stage validation pins the speech, roster and definitions, per-layer sprites, panel and media keys and channel inventory to reviewed layouts. Pose, visibility, filters and valid mix parameters remain candidate data. The catalog is trusted input. It cannot establish asset availability in another build.

**Presentation gate.** [ResumeReadback.Matches](../../Assets/_Main/Scripts/Core/Stage/ResumeReadback.cs) compares the staged actor, speaker, full visible text, panel inventory, settled overlay and CRT, actual image or video binding and audio source inventory. Both the RawImage texture and shader main texture must be the expected object. The video path also requires a prepared, playing decoder with an allocated target and matching clip. A track must bind the expected clip and mixer. Staged captures require this check. A successful TryPrepare proves data validity only. The future builder must call the check again on settled, reconstructed presenters before it can publish. This initial gate requires explicit sprite poses and keys. Unresolved defaults fail closed. It targets the single active binding set in the trial. An inactive session builder will need explicit bindings.

**Reproduction.** Use the empty disposable P6a project procedure, with sources from this checkpoint. Copy [ResumeCandidateTrial.cs](../../Tests/Editor/ResumeCandidateTrial.cs) and [ActorStageTrial.cs](../../Tests/Editor/ActorStageTrial.cs) into the disposable Assets root. The second supplies independent P6 actor expectations. Start Unity 6000.3.8f1 with `-batchmode -nographics -noaudio -job-worker-count 1 -projectPath <copy> -executeMethod ResumeCandidateTrial.Begin -logFile <fresh-log>`. Let the probe exit. Repeat with `-trialEnglish`. No scene display or listening test is implied.

**Offline codec.** After importing the trusted disposable project, run [Tests/ResumeMemoryContracts.ps1](../../Tests/ResumeMemoryContracts.ps1) with `-Project <copy> -UnityData <Editor/Data>`. It compiles [ResumeMemoryContracts.cs](../../Tests/ResumeMemoryContracts.cs) beside the isolated sources in a new scratch directory using the existing Assembly-CSharp response file and bundled Mono runtime. The independent test passed 2,061 checks across three cultures, exact scalar types and extremes, every truncated prefix and single-character bit change, invalid structures, trailing input and an oversized payload. An initial assertion treated a replacement string as invalid even though it retained its type. The corrected positive control verifies the new value.

**Observed scope.** `candidate-zh-final.log` passed 117 checks and `candidate-en-final.log` passed 59 in `Goldfish-P6a-608d004`. Both Editor processes exited 0 with no errors during the monitored run and empty slot directories. The pre-Play SearchDatabase exception and existing TestDialogueFile diagnostic remain. The Chinese and English checkpoints were 217.1 → 218 and 215.1 → 216 respectively. Only the Chinese run exercised the scoped branch and input probes.

- The Chinese trip through Load2 captured each unanswered choice, then each conditional wait after one live reward. Initial Int32 values 32 and 27 stayed detached as the selected live value changed to Double 42 or 37. The child frames retained If or Else at 18, return 26 and next heading 28. This branch-only runner used a supplied narration layout. The nested synthetic input window retained both returns and the pending assignment. A changed source failed without consuming the request.
- The Yuri probe used the current stage runner at HondaL labelled Honda. The test combined the runner's confirmed actors and speech with separate real visual and audio presenter confirmations, using the reviewed Background09, empty Cinematic depth 0, memory on and channel 1 mix. Reordered variable inputs encoded identically. Changing the source dictionary and advancing the original runner left the retained candidate unchanged.
- Semantic mutations were rechecksummed before preparation. The refusal matrix includes truncation, equal-length corruption, unsupported schema, unknown edition, opposite locale, ambiguous ID, invalid return, wrong type, unknown sprite, missing hidden Yuri and a synthetic invalid queue tail. The probe also rejects unknown fields including one-shot data. Following QA `6f7ea295`, the test swaps only a live texture, then only a live audio clip. Both injections leave the declared resource key intact. The separate binding check refuses each and passes again after the test restores the original references. No P6 behavior was patched. It compares session identity, current wait, confirmed actor result, visible text, history count, active track, memory and slot inventory around rejection.

**Next gate.** Feed only a successfully prepared candidate into a separate inactive session builder. Resolve actual assets, variables, history, branch continuations and presenter bindings there. Recheck the old session's ownership and cancellation immediately before one atomic swap. Retire old handles, issue new manual input ownership and announce readiness only after successful reconstruction. Failures must leave the previous session and profile untouched. Collect independent controls and restored actions for all five cases in QA `bafb326:Tests/ResumeEvidence.md`. Its 114 comparator cases test the comparator itself. No P7 memory, storage, legacy import or cold restart pass is claimed.

**Stable capture follow-up from `b0a5c20`.** Character.MovetoPosition records the destination before its coroutine settles. A playable prompt can therefore have a valid owner and a correct destination while its current pose is unsuitable for reuse. ResumeReadback now derives both expected anchors from the character prefab span and normalized target. It refuses an in-flight movement, transform or opacity tween, reveal, hide, flip, tint or highlight. A failed cache check skips that capture. It does not delay input or change the authored wait. In the isolated HondaL prompt the fixture shifted both Asako anchors without changing the target, then shifted only the upper anchor. It also drove a real movement and returned both anchors to their destination before the coroutine released ownership. The readback gate rejected each unstable state. The original prompt advanced immediately and rejected the stale wait. `anchors-zh.log` passed 127 checks and `anchors-en.log` passed 69. Both exited 0 with zero monitored runtime errors and the known pre-Play SearchDatabase exception. This is a focused overlap regression. The complete Yuri 76–91 trajectory and playback timing are outside this check.

#### P7a isolated session activation after `794e916` (2026-12-26 UTC)

**Entry and ownership.** [ResumeCapture and VNManager](../../Assets/_Main/Scripts/Core/VN%20System/VNManager.Resume.cs) and [StoryRunner.Rebuild](../../Assets/_Main/Scripts/Core/Dialogue/Managers/StoryRunner.Resume.cs) are Editor-only. Only an explicit batch request from an empty P0Isolation menu may enter. No slot or default New Game / Load code selects it. Capture takes the live runner's exact wait, confirmed stage, typed databases and a bounded copy of the scene history. The external name link must still be at its default. A private companion keeps the existing log entries with that in-memory capture, outside schema 1. Rebuild the visible log without applying legacy state to the scene.

1. Check the envelope, catalog, selected locale and actual reimported source. Recompile the actor window or both flower branches without executing assignments. Require the matching continuation and typed reward for the selected child. The trial rejects other programs, pending input fields and nonempty queues.
2. Reserve one detached session. Load the actual Game Scene from the menu. The presenters bind to this new scene while the menu still owns the published session. The input router refuses interaction. Restore through the owning runner operation or rebuild a fresh unanswered choice. Confirm only after presenter completion. Recheck the same rule, runner, variables, history, panel, actual bindings, anchors and idle operations after deferred work. A moving character can reach its destination before releasing the movement operation. Skip capture during this interval without delaying the prompt. The anchor check includes the tween ownership checks from `378fa16`. Trial speaker background fades are linked to their own object to retire on scene exit.
3. Publish once and bind a fresh manual prompt with a release barrier. A failed staging attempt tears down only the candidate and returns to the original menu session. The existing menu applies its configured locale on entry. Mismatched candidates remain blocked until their language is selected again.

**Reproduce.** Add [ResumeActivationTrial.cs](../../Tests/Editor/ResumeActivationTrial.cs) alongside the P7a scripts in the disposable project and use `ResumeCandidateTrial.Begin -activateResume` with or without `-trialEnglish`. Run the detached-only entry without that flag. The tests do not belong in shipped Assets.

**Results.** In GoldfishP6aCore0444, `handoffZh3.log` passed 226 checks and `handoffEn3.log` passed 61. Both processes exited 0 with no monitored errors, no destroyed RawImage tween warnings and empty slot directories. The pre-Play SearchDatabase exception remains. The non-Editor symbol compile covered 139 sources.

- The uninterrupted Yuri control starts with row 3 and Shot19 to log one real historical scene. The held Honda wait is 217.1 → 218 in Chinese and 215.1 → 216 in English. Recaptured digests start with `36E5716C3B71FA44` and `64FCDDAC9F637450`. Both locales reject a hidden Yuri with the correct target and wrong actual lower anchor, retain the original menu session and then recover successfully from the same snapshot. After returning to the menu the English test waits for localization initialization and checks refusal under the default Chinese selection before explicitly choosing English again.
- A stale operation, prior session input, old press timestamp and same-frame duplicate do not advance. First confirmation changes Honda's face. The Asako reply reaches part 2 with the authored prefix, a leading quote in Chinese and empty in English. The same restored Yuri becomes visible at 365 or 367 with memory off. Both control and recovery have identical subsequent text and four log entries.
- Both actual unanswered choices and both child waits use the scene presenters. Duplicate and opposite button presses resolve only the requested option. Child rows 20 and 24 return via 26 to heading 28 once, leaving 29 unexecuted. The child digests begin `7B67BAC96A4935AA` and `3F2764ABFC95DEDC`. The selected score is Double 42 or 37, the other remains Int32 27 or 32. No child restoration repeats the reward. String "007" and Boolean false retain their types.

**Remaining scope.** These are selected excerpts with the same documented gaps between authored rows as the P6 controls. Choice restoration uses the reviewed Chinese Load2 only. The probe covers a fresh menu session. Replacing an active game, durable history, navigation, generalized source mapping, the complete instrumented QA comparator, pending save UX, old-slot import and player cold entry remain separate gates. No production path, player settings, content, scenes or real saves changed.

#### P7a measured activation and eligibility on `ad3dc1e`

**Instrumentation.** [ResumeEvidenceTrial.cs](../../Tests/Editor/ResumeEvidenceTrial.cs) runs alongside the activation trial. Copy both into the disposable Assets root with the other P7a scripts. Use a fresh, non-Git P0Isolation / GoldfishP6a project with a disposable profile and empty game slots. The test changes the scratch gallery and preferences between captures. It creates a separate read ledger under each observation directory. It must never run against a player's installation.

1. With the disposable Editor closed, run `pwsh -NoProfile -File Tests/ResumeProbes.ps1 -Project <scratch-project>` from the matching source checkout. The script compares complete bytes before installing 14 observations in the disposable copy. Use identical line endings. Each site observes a real statement without substituting its result.
2. Run the existing hidden P7a batch command with `-executeMethod ResumeCandidateTrial.Begin -activateResume -resumeEvidence <fresh-guid-N>`. The Chinese edition covers all five cases. Logs include the exact evidence directory. The test samples the catalog, decoded candidate, live story wait, confirmed presenter state, actual layer bindings, submitted buttons, score setters, accepted confirmation, repeated input, subsequent renderer changes, pause command, memory changes and heading visits. Rejections recompute checksums after semantic mutations. Compare direct ownership, file inventory, profile, settings, live state and history around each refusal.
3. From QA commit `bafb326f0b0960a82e3531a84621c81c69398d60` run `pwsh -NoProfile -File Tests/ResumeEvidence.ps1 -Memory -Directory <evidence> -Schema 1`. Use only the observed report. The checker expects no recorded pre-validation writes, swapped callbacks or replayed effects. It does not establish absence of unrelated effects outside the observed methods. When the disposable Editor exits, remove the observations with `-Remove` before syncing any source changes.

**Capture and credit.** [ResumeSaveRequest](../../Assets/_Main/Scripts/Core/Stage/ResumeSaveRequest.cs) lets the owner poll a pending reveal, cancel before publication and reject a changed session or segment. A writer must return a verified success. This API has no production UI. Only an explicitly bound disposable trial receives read credit. A restored history log and an idle prompt leave the current mapped unit unread. A fresh accepted manual confirmation of fully displayed speech records its exact source, separately from snapshot stability. Expired and same-frame input cannot credit a second unit.

**Actual renderer check.** QA `9e5b3da` reproduced a disabled Asako body despite a correct sprite and actor flag. The shared readback now checks the visible leaf's component, ancestry, effective group opacity and sprite override. The tests separately disable the body, hide the parent and clear the leaf group alpha. They retain authored hidden Yuri and an empty layer. A second probe disables the actual body after staging but before publication.

**Observed results.** In GoldfishP6aCore0444, `observe2.log` passed 293 checks with zero monitored errors. The independent comparator passed five real control and memory pairs and eleven refusals. `P7Evidence-94bcb02c8e1343d38aca6993b71f9002/evidence.json` has SHA-256 `ABBE40C27C44302D769A291DBDF864FD4C55A72989BA26C6801C30405CDDA365`. QA `9e5b3da:Tests/ResumeBoundary.ps1` passed the strict comparison against its archived pre-fix control. The writer and reader logs `disabledwrite2.log` and `disabledread2.log` passed 2,769 and 2,901 checks. Both recorded `damagedPublish=False bodyEnabled=False error=unsettled-actor`. These two processes use the QA script's original memory activation after its separate candidate file test. Only the disposable project identity guard was narrowed to the exact test product, with the documented file-local defines. No foreground, production slot or legacy conversion was involved. The known pre-Play SearchDatabase exception remained.

### P7b — Keep history, slots and profile data separate

| Scope | Data | Restore behavior |
| --- | --- | --- |
| Save slot | Visible and next positions, branch stack, variables, stage and recent history | Replace the session only after validating the whole candidate |
| Reading history | Confirmed text, display name and historical stage, up to 100 entries | Temporarily display a past state. Return to live progress without resolving choices or unlocking gallery items again |
| Player profile | Gallery and any future verified read markers | Retain across slot changes. A preference toggle alone cannot establish what has been read |
| Settings | Supported language, display, volume and reading preferences | Apply through preferences. Loading an older slot preserves current device settings |
| Transient activity | Held controls, dialog callbacks, timers, tweens and temporary focus | Clear stale requests. Resume in Manual mode by default under the proposed policy |

History is read-only. Rewinding live choices and variables is a separate rollback feature.

#### P7b isolated candidate files on `378fa16` (2026-12-26 UTC)

**Scope.** This Editor-only experiment keeps a single P7a candidate separate from history, preferences and profile state. It exercises P7c write mechanics in disposable storage only. There is no game slot entry point, legacy decoder, automatic recovery, thumbnail, activation or replacement of a running session. P7 memory acceptance, history and production persistence remain open.

**Contract.** [ResumeScratchStore](../../Assets/_Main/Scripts/Core/Stage/ResumeScratchStore.cs) requires an existing absolute private directory named `P7Scratch-<guid N>`, an empty `owner-<guid N>.lock` marker, the same nonempty GUID, an independently reviewed catalog and a resolver returning an uppercase SHA-256 digest of current approved dependencies. Reject missing or stale evidence. Trusted callers own the directory and resolver. The marker coordinates cooperating processes. This does not protect against hostile filesystem changes, forged data or a dishonest resolver.

- `TryWrite(slot, candidate, expectedRevision, out revision, out issue)` accepts integer slots 0–999. Null expected revision creates a new file only. Otherwise require the digest of the current bytes. A scratch v1 header binds slot and dependency digest to the exact P7a schema 1 memory envelope. Strict UTF-8, a 4 MiB file bound and the inner 1,048,576-character bound apply. Verify both checksums, source, locale, wait, branch, types and stage through the P7a catalog before accepting data.
- Create a unique sibling, flush the file to disk, reopen it and compare its bytes. Revalidate the staged, current and previous candidates before a same-directory move or `File.Replace` retaining the old current revision. Reject damaged incumbents. Never truncate a published file or fall back to a copy-overwrite. Failed writes clean up only their own temporary file when safe. An abrupt exit can leave an ignored orphan. This checks Windows local file behavior and makes no guarantee about power loss, directory durability or other filesystems.
- `TryPrepare(slot, previous, out candidate, out revision, out issue)` reads either the current or explicitly requested previous revision. Failure returns null outputs except for the diagnostic. Success yields detached data only. Core still needs to stage isolated presenters, verify actual settled bindings and current input ownership, then commit or discard the whole session. A digest alone cannot certify rendering or playable continuation. Skip unstable capture points without delaying authored waits.

**Reproduction and evidence.** Use the P7a isolated project with this checkpoint's Stage sources. Add [ResumeFileStageTrial.cs](../../Tests/Editor/ResumeFileStageTrial.cs) beside the P7a and P6a trial scripts in its disposable Assets root. Use the P7a hidden batch arguments with `-quit -executeMethod ResumeFileStageTrial.Begin -scratchToken <fresh-guid-N>` in place of the P7a entry. Repeat in a second process with the same token, a fresh log and `-coldRead`. Both Edit Mode runs passed 14 and 12 checks respectively. The independently constructed zh-Hans row 217 fixture matched the prior Play Mode capture digest prefix `36E5716C3B71FA44` and the two file revisions matched. Next row 218, hidden Yuri, Honda alias, memory, empty Cinematic and sustained channel 1 survived. The resolver recomputed imported dependency hashes for the dialogue, segment map, three prefabs, texture and clip. Substituting Background05 for Background09 in the resolver blocked both prepare and write without changing the file. This fixture does not enumerate every possible asset or exercise a player cold load.

Run [ResumeMemoryContracts.ps1](../../Tests/ResumeMemoryContracts.ps1) as in P7a, adding `-ScratchFiles` to compile [ResumeFileContracts.cs](../../Tests/ResumeFileContracts.cs) as a standalone worker. The four processes passed 136 checks (write 7, interrupt 3, recover 116, reopen 10). The second process deliberately exited with code 73 after verifying the temporary file. The third observed the original bytes and ignored the orphan. Coverage includes lock contention on the marker, current and backup files, injected write failures, changed dependencies for all three revisions, partial and corrupted data, unsupported versions, wrong source and locale, type substitution, unsafe paths, stale revisions and explicit backup selection. The default in-memory suite still passed 2,061 checks.

**Core integration after `ca0ae51`.** The combined trial retains both motion probes from the two branches. `handoffStabilityZh.log` and `handoffStabilityEn.log` passed 132 and 74 checks with no monitored errors. The unchanged memory suite passed 2,061 checks, then `-ScratchFiles` passed 7 / 3 / 116 / 10 checks in four separate Mono processes. The second exited with the expected status 73 immediately after verification. The recovery worker confirmed the previous bytes, then the fourth process reopened the published replacement. A non-Editor compile covered 140 sources. The scratch adapter still handles detached candidates only. It does not persist the private history companion, authorize a game slot write or activate a player session.

#### P7b read-only review trial on `908ad15` (2026-12-26 UTC)

**Boundary.** [ReviewHistory](../../Assets/_Main/Scripts/Core/Stage/ReviewHistory.cs) is a session-local Editor experiment. The owner supplies a unique positive session generation, a monotonic ordinal for each speech wait and its reviewed P7a catalog. Pass only confirmed, settled speech captured by core. A valid memory candidate alone cannot prove a displayed frame. No slot schema change or installation in the legacy history path.

- Call `TryAppend` once when retiring a confirmed display. The rule checks the exact catalog boundary, cast, speech, media inventory and variable types before insertion. Retain at most 100 immutable entries containing the displayed address, visit ordinal and stage. Repeated visits to the same line are distinct. Never use the list index or displayed row to infer continuation.
- `TryOpen` takes the current confirmed speech and returns the newest historical view. `TryMove` consumes the last issued view on success and checks generation, wait ordinal, displayed address and original stage identity. Back and Forward operate only within the view. Forward beyond the newest entry or Return yields the original live presentation. An old view cannot close a later visit to the same entry. Reject nested review, capture during review, interactive prompts, incomplete media, foreign catalog boundaries and stale requests. Discard the whole object on owner replacement.
- Core must still gate input and saves, render a temporary view without dispatching commands, replaying cues or recording credit, verify the live presentation on return and wait for release before forwarding input. Keep input blocked if presentation fails. The adapter performs no scene operations and never writes story progress, history files or profile data. QA `c0ac0f0` observed a normal confirmation earning a read unit after a rehearsal handoff. A review action must never enter that confirmation path.

**Evidence.** Copy [ReviewHistoryTrial.cs](../../Tests/Editor/ReviewHistoryTrial.cs) beside the three P6 trial scripts in the disposable Assets root. Run hidden Edit Mode with `-batchmode -nographics -noaudio -job-worker-count 1 -projectPath <copy> -executeMethod ActorStageTrial.Review -quit -logFile <fresh-log>`. Repeat with `-trialEnglish`. The reviewed P6 logical targets use real mapped speech. Later continuation IDs are fixture-only. No playback or session swap occurs. Chinese passed 391 checks and English passed 390. History visited HondaL displayed as Honda at Chinese row 217 and English row 215. Returning restored the same logical live target at rows 365 and 367 respectively with Yuri visible, HondaL hidden and memory off. Invalid history left the live candidate encoding unchanged. A separately seeded [ReadLedger](../../Assets/_Main/Scripts/Core/IO/ReadLedger.cs) in a fresh disposable root remained byte-identical. Only the middle segment was read throughout, including after 101 visits and eviction of the oldest entry. This measures eligibility through `HasRead`, without simulating the Skip UI. The P7a memory and P7b scratch regressions passed 2,061 and 136 checks.

#### P7b cold activation and retained presentation after `6a19eef`

**Scope.** Only the guarded batch trial can open the new private scratch container. `Goldfish-P7-history/1` binds the history companion, source-specific memory envelope, dependency digest and scratch slot number under one checksum. The candidate-only reader cannot strip history. Neither writer can replace the other format. The supported Chinese actor excerpt has one earlier Shot19 display. Load2 has none. [ResumeCapture.History](../../Assets/_Main/Scripts/Core/VN%20System/ResumeCapture.History.cs) checks canonical encoding, source text and label, available font paths, scene inventory and graphic identity before the existing menu activation. No historical command executes. A separate disposable ledger checks eligibility through fresh manual confirmation. File integrity is for trusted disposable storage. It cannot establish authenticity.

**Reproduction.** Add [ResumeFileSessionTrial.cs](../../Tests/Editor/ResumeFileSessionTrial.cs) to the P7a isolated trial set. Run `ResumeCandidateTrial.Begin -resumeFiles <new guid N>` in hidden batch mode. Wait for exit 0 before starting another Editor with the same arguments and `-coldRead`. Use [CompareResumeSessions.ps1](../../Tests/CompareResumeSessions.ps1) with `-Writer <first log> -Reader <second log>`. The comparison requires distinct process IDs, the same token, exactly five matching records, successful exits in the trials and no monitored gameplay errors. Keep each scratch directory outside Assets. This route does not require source probes.

**Observations.** `sessionsW1.log` and `sessionsR1.log` passed 167 and 212 checks in processes 71348 and 65004. All five file revisions, continuations, subsequent text and history digests matched continuous play. Actual menu recovery covered Honda at 217.1, next 218, then Asako 219.2 and hidden Yuri returning at 365. Both unanswered choices and both child returns produced 42/27 or 32/37, one heading at 28 and next 29. Checked string `007`, Boolean false, typed rewards, current stage readback, no cue replay, stale dependencies, invalid history, cancelled reveal, reentrant publication and stale create. The writer also replaced a live confirmed Honda wait with the same presentation and different variable values. A disabled body failed before ownership changed. The repaired retry kept the same audio handle and log object, retired the old runner and accepted one fresh confirmation. The file and player scopes remain separate. The pre-play Unity SearchDatabase exception recurred outside gameplay monitoring.

**Other evidence.** Strict QA `996148d` on `270b6f1` passed 2,668 checks and its unchanged visibility comparator with no accepted faults. Only the disposable product guard was narrowed. The merged contracts passed 2,061 codec checks, 136 checks across four file processes, 82 runner checks and a 144-source non-Editor compilation. The legacy preflight does not convert player saves. The full QA disk gate, arbitrary historical scenes, a general live scene change, production save UI and player activation remain open.

#### P7b in-game replacement at matching waits after `e0e26f7`

The same five Chinese files now exercise the uninterrupted route, a new in-game session with a different string value and a separate cold menu process. The incoming story must still match the entire observed presentation, history, current wait and continuation. A different branch, actor display, prompt type or pending transition refuses replacement. This does not authorize a switch to another visible scene. Matching unanswered choices require the displayed question, actual button titles, active controls and original unconsumed panel decision. Renewal prepares a new decision and event objects before detaching the previous coroutine. An old UnityEvent cannot answer on behalf of its successor, even when invoked after the release fence. Only the isolated media trial installs these listeners.

Use the same two processes as above. Also supply `-MemoryEvidence <evidence.json>` to the comparison script after validating that file with the pinned `bafb326` memory comparator. For each route the script now compares decoded and observed point objects, history digests and counts against the measured memory recovery. It separately compares subsequent text and history between control, replacement and restart. This does not pass off these comparisons as the full QA disk suite, which additionally expects successful legacy conversions and preview data.

**Evidence.** `sessionsW2.log` and `sessionsR2.log` passed 331 and 220 checks (PIDs 69040 and 68784). All 15 observed waits matched the QA-approved `observe2` recovery fields. An altered visible option refused capture and replacement. The retained event, a duplicate, an opposing answer and the old runner all failed to change rewards twice. Both branch returns retained a single parent visit. The non-Editor pass compiled 144 sources. The baseline Editor search indexing exception still precedes gameplay.

#### P7b review on the active stage after `861958a`

[StoryRunner.Review](../../Assets/_Main/Scripts/Core/Dialogue/Managers/StoryRunner.Review.cs) binds only on explicit request in the isolated actor trial. The runner records a checked speech wait when manual confirmation actually retires it. The legacy text log still includes the fragment before `{wa 0.3}`. That automatic fragment is not another manual wait. An immutable review entry owns no progression, variables, cue or read operation. It is scoped to the original runner generation and a single-use view.

[ResumeReviewTrial](../../Tests/Editor/ResumeReviewTrial.cs) uses the existing `HistoryManager.GoBack`, `GoForward` and dialogue confirmation paths. A held or earlier confirmation cannot advance the underlying wait. Reviewing invalidates pending capture requests and blocks new captures and live replacement. The presenter may redraw only an unchanged actor roster and matching sustained media. An unverified presentation leaves input blocked. The same live step and confirmed stage have to survive actual readback before releasing input. Other stages, review navigation from older slots and a general review UI remain outside this proof.

**Reproduction.** Copy the additional trial alongside the P7a scripts and run `ResumeCandidateTrial.Begin -reviewSpeech` in the guarded hidden batch project. Repeat with `-trialEnglish`. `reviewReal1.log` and `reviewRealEn1.log` passed 31 checks each. HondaL appeared as Honda during both visits from the appended Asako reply. Both the history Forward entry and a fresh confirmation returned to Asako. Stale view requests, direct confirmation, pending saves and attempts to swap while reviewing could not change progress. The track reference, history bytes, string value and disposable ledger stayed unchanged during review. A subsequent manual confirmation earned the Asako read unit and returned Yuri once. The non-Editor compile covered 145 sources. The pre-play Editor indexing exception recurred outside the trial.

**Cross-check.** `observe3.log` passed 293 checks on the combined code. The unchanged `bafb326` memory comparator accepted five routes and eleven rejection cases. SHA-256 of `evidence.json` was `E10A11B97E6CB81F899C60A533C8FAD512DF2E24A9FD6173236C52DEC4982F07`. Rechecking the earlier `sessionsW2` and `sessionsR2` observations against that report passed. Separate log mutations to a row, variable type, process ID and continuation digest all failed comparison as expected. These are comparator tests, separate from the runtime rejection probes.

**Edition boundary.** All nine source files in the actual disposable Editor project and Develop matched the imported hashes in the map. The map itself was `BBED03461D303B480A5B6A48C504ABD5332A369A9484AFA77B09F8C7E1041D6E` in both. The Git integration worktree's CRLF map was `A0E0E9D59AA89264189188EEF4415672AD5B12744643810759B16E8F1AC95970`. Do not transfer version-sensitive evidence to that alternate export. P8 must preflight the actual export and map before launching Unity. No text normalization or identity change was made.

### Interrupted cold handoff (2026-12-26 UTC)

QA `37e5662` showed that opening Load during the last staging frame allowed a background publication at `c94b5ac`. The batch candidate now checks the input router, focus, log, menu, text entry and expected choice ownership again at the publication boundary. A closed modal or lost focus invalidates the prior input epoch. A competing owner cancels the detached runner and leaves the scene fenced, with the old session and modal intact. Releasing input cannot revive the cancelled request. The test explicitly retires the scene before requesting a fresh restore. This is an isolated main-menu entry, with no automatic scene replacement over the modal and no interactive recovery UI.

The activation trial with temporary observation probes in a disposable Editor copy passed 311 checks (`interrupt2.log`). It opens the actual Load page at validation and separately sends focus loss. Each retains the menu sentinel and old owner, refuses staged callbacks, and requires explicit release and exit. The fresh retry reached Honda 217.1, Asako 219.2 and 365 with the uninterrupted digest `36E5716C3B71FA44`. QA `bafb326` accepted all five memory cases and eleven refusals. Wrong anchors and disabled Asako body still reject publication. The normal player and old save reader are outside this gate.

### P7c — Import legacy saves and write versioned slots

1. Keep the legacy decoder read-only. Support inline conversation text with progress and file references with ranges and progress. Check the language and available content version before mapping chapter, node, segment and return positions. If cross-language alignment is uncertain, prefer the original story language and explain the limitation.
2. Recover only uniquely supported values. Legacy data may omit hidden actors, variable types or exact segment offsets. Keep the original and explain any available legacy route. Offer earlier positions only with an explicit player choice.
3. Prepare a candidate without mutating the live session. Decode, restore typed variables, validate references, prepare the stage and establish the correct wait. On success, replace the session once and invalidate old callbacks. On failure, retain the current game or main menu.
4. Write the first import to a separate slot. Include content and schema identifiers. Write and verify a temporary file before replacement and keep the last valid revision. Track screenshot success separately. Show a placeholder for a missing preview and prevent stale pairings. Preserve the old settings and gallery readers. Review a storage migration separately if the standalone data directory proves unwritable.
5. Classify each available legacy copy as **exact resume**, **player choice required**, **insufficient data** or **read failure**. Verify the first subsequent action before recording exact resume.

**Exit.** Compare uninterrupted play, an in-game load and a cold launch followed by a menu load at the same point. Match the current and next lines, branch values, actors, layers and sustained tracks. Repeated choice input never adds twice. Memory mode never toggles twice. Cover missing thumbnails, truncated files, interrupted writes and unsupported future versions. Preserve original files.

**Fallback.** Stop new-format writes. Keep old files, new files and the last valid revision. Tell players that the old build reads legacy slots only before switching formats.

#### P7c legacy compatibility preflight on `d300f2a` (2026-12-26 UTC)

**Decision.** Keep the legacy loader intact. No tested unversioned record proves exact resume. [VNGameSave](../../Assets/_Main/Scripts/Core/VN%20System/VNGameSave.cs) writes compact Unity JSON with nested conversation JSON strings. Inline entries contain lines and zero-based progress. References store a base key, inclusive zero-based bounds and `Compressedprogress` relative to the slice. The saved variables contain names and string values only. [CharacterData.Capture](../../Assets/_Main/Scripts/Core/History/Data%20Containers/CharacterData.cs) omits invisible actors and records the movement target. The historical stage cannot prove settled anchors, complete filter state, an active segment, wait ownership or branch returns.

**Read-only boundary.** [LegacyResumePreflight.Inspect](../../Assets/_Main/Scripts/Core/Stage/LegacyResumePreflight.cs) takes already decoded JSON, an expected positive slot, requested locale and caller-reviewed editions. The Editor-only probe does not accept paths, inspect player files, call `Load`, activate a session or create a P7 candidate. Review each base key, locale and exact imported SHA-256 before constructing its edition. Only the reviewed catalog loads resources. A legacy key never triggers a lookup outside that catalog.

- **Read failure** rejects version markers, duplicate fields, malformed or mixed entries, wrong slots and invalid progress anywhere in the queue. Return no partial locations. Accept only compact records this build can reserialize identically. Other layouts, including reformatted JSON, remain unverified. Trial limits are 4 MiB decoded UTF-8, depth 32, 128 queue entries, 256 inline matches per entry and 100 history entries.
- **Player choice required** flags competing locations or a different possible language. Preserve every reviewed alternative. The requested language cannot disambiguate the original file. This result permits explaining alternatives only. Selecting one would still leave runtime evidence missing.
- **Insufficient data** covers unresolved sources, incompatible queue languages and even uniquely matching inline text without provenance. Compare every line of a contiguous slice, including blanks. Report one-based physical rows and a null cursor for a completed parent. Reference coordinates remain hypothetical even with a single matching edition. Never invent a stable ID, shift to the nearest line, infer the type of `007` or mark a legacy stage as confirmed. Scalar diagnostics are illustrative. Every nonempty variable set remains untyped, including locale-specific values. Nested character animation and sprite payloads remain opaque.

**Evidence.** QA `30a70e0` observed permissive unknown-version handling, numeric inference and a language-dependent cursor. The independent [LegacyPreflightTrial](../../Tests/Editor/LegacyPreflightTrial.cs) generated compact synthetic records in Edit Mode. Copy it into the disposable P7a Assets root with the current Stage sources. Use the P7a hidden batch arguments with `-executeMethod LegacyPreflightTrial.Begin -quit` and a fresh log. The run passed 171 checks on 51 samples with zero conversions. Input digests, reviewed asset hashes, scene, session, file, queue and variable database references remained unchanged. Full Chinese text and unique slices in both languages matched exactly. The same Yuri reference (215 through 216, progress 1) locates HondaL in Chinese and Asako in English at physical row 217. The English HondaL slice independently locates row 215. An exhausted tail was admissible while an exhausted head failed. P7a codec and P7b disposable file regressions passed 2,061 and 136 checks. No storage decode, player migration, first post-load action or P8 switch was exercised.

**History contract for core review.** [HistoryManager](../../Assets/_Main/Scripts/Core/History/HistoryManager.cs) records on clear and caps the log at 100. [HistoryNavigation](../../Assets/_Main/Scripts/Core/History/HistoryNavigation.cs) keeps a temporary review index and cached live state, applies past scenes and returns to that cache. Neither the review index nor a log entry proves a continuation or a read marker. [ReadLedger](../../Assets/_Main/Scripts/Core/IO/ReadLedger.cs) uses mapped units and separate profile storage. Keep the existing completion checks in ConversationManager.

1. Append an immutable entry only after confirmed display, retaining its verified segment identity, displayed speaker, text and confirmed stage. Keep up to 100 per session. Legacy log strings could be displayed separately as unverified text after validation.
2. For review, retain the live session generation, wait identity and confirmed stage. Give navigation an ephemeral index and exclusive input ownership. Reject stale review callbacks, block progression and save capture during review, and never replay one-shots or mutate variables, gallery or read markers.
3. On exit, revalidate generation and wait, restore and verify the live presentation, then return input after release. Discard a stale review if the live owner changed. Never serialize the review index or derive profile progress from a restored slot. The P7b active-stage trial above covers the two adjacent speech waits only. Wider presenter and input integration remain open.

### P7 bounded Legacy speech recovery (2026-12-29 UTC)

**F01.1, partial F01.2 and F10.** New version 1 records capture settled speech waits on the existing queue. Deferred requests expire after 12 real seconds and lose authority on paging, cancellation, session or presentation change. In the P1 follow-up Editor run, opening the memory overlay deferred a save and paging canceled it. Closing the overlay allowed the next request to publish. In-game loading restored the second of three Natasha segments, typed variables, a hidden HondaL pose and the memory state. The next confirmation reached the third part. A Load2 excerpt selected Raelin, rejected the stale second callback and returned from the saved conditional child to the same parent continuation with affection still 42 and 27. Offline projections covered both options and nested offsets.

**Open gates.** This evidence covers selected in-game Legacy waits. Verify fresh-process loading, bilingual source identity including child paths, sustained audio and one-shot counts, complete hidden presentation state, nested execution and rejection across scene boundaries. Keep the runner trial isolated and retain the current production entry. B and D remain gated on recovery evidence. No conversion of existing saves, automatic Continue or chapter or decision revisit was performed.

### P7 Windows process restart and bounded Continue (2026-12-29 UTC)

**F01.2 and F10 evidence.** [ReadingColdPlayer](../../Tests/ReadingColdPlayer.cs) exercised the existing Legacy player in a disposable Windows x64 Mono build. Unity 6000.3.8f1 built Main Menu and Game Scene with zero build errors. Fresh Chinese and English sessions each passed 21 checks. New processes loaded the same records from the menu and passed 15 and 16 checks respectively. Natasha line 35 in Chinese and 36 in English resumed at the second wait with the exact text. One prompt reached part three. The checks covered typed values, a hidden HondaL pose, active memory state, sustained RainyMood bank playback and a muted ShotVedio01 video with advancing frames. A second slot contained an inline nested conditional. The two languages exercised opposite arms with a single score increment and one return to each parent. Media playback position, exact pixels, one-shot counts, comprehensive effect restoration and authored branch identity remain unverified.

**B1.** Opening Load from Main Menu selects the page of the most recently written eligible slot. The preview shows a localized Continue label, chapter, physical line and segment alongside the existing timestamp and preview policy. Loading still requires the slot action and revalidation. Recommendations require a version 1 single-root wait in the selected language, a supported chapter key, matching imported content and successful preparation. Old, unknown and nested entries remain available through ordinary slot browsing when readable. File modification time orders candidates, so copied records can reorder them. There is no automatic load or new chapter unlock policy.

**Reproduction.** In an exclusive clean Editor session use a fresh P0Isolation product beginning with GoldfishReadQA and a new output directory. Temporarily copy the test into Assets, build Read.exe with GOLDFISH_READ_QA and check app.info, the managed probe and Addressables before launching. Seed only the isolated player's gameData/vnconfig.cfg for each locale with volume zero and a 960 by 540 window. Pass -readQA on every launch and -english for English. Use -restart on subsequent processes. For the Continue revisions the same isolated build used a recompiled game assembly from its Windows compiler response file. Final restart runs each passed 20 checks, including wrong-language refusal, recommendation over a newer inline record, page controls and single-line label fit. All eight launches exited zero. The original build predates the Continue revision. The final Editor compile passed after test removal. The two intentional menu source changes were the only differences among 485 tracked verification hashes.

**Limits and next step.** The player reported a missing component on `//Testing/GameObject`. The disabled scene record 2098155153 references the Editor-only [TestDialogueFile](../../Assets/_Testing/Scripts/Editor/TestDialogueFile.cs). This run left the scene unchanged. Windows Media Foundation also warned of a possible color shift. Verify more authored sources, visual fidelity, true branch identities and cold rejection before expanding recovery. D1 still needs durable chapter unlock and safe re-entry evidence. B2 and D2 are deferred.

## P8 — Switch the default path using production evidence

| Chapter | Main concern | Exit criteria |
| --- | --- | --- |
| Yuri | Opening, hidden actors, memory mode and chapter load | Start at Main Menu. Manual, Auto, Skip, history and cold restoration lead to the intended next story step. |
| Tsumugi | Multiple actors, names containing spaces, combined expressions and transitions | Default scale, visibility, command scope and exit remain correct. |
| Honda | Layered backgrounds, clearing and track changes | Restoration and fast changes leave no surplus layers or tracks. |
| Natasha | Video, appended dialogue, bilingual command differences and ending | Both languages reach `Mainsecene()`. Returning to the menu and starting again carries no old callback. |

1. Traverse the full route in Simplified Chinese and English. Record the isolated branch sample separately. Distinguish existing content issues, migration regressions and approved design changes.
2. Record rule checks, real Editor input across two consecutive Play sessions, build results, Windows standalone cold-load behavior and human review of pacing and presentation separately. Follow the selected verification mode in [the project instructions](../../AGENTS.md). Mark unrun checks pending.
3. Switch the default only after the production routes and legacy compatibility outcomes are understood. Inspect scene buttons, prefabs, animation events, reflected registrations and dynamic script references before retiring adapters. Keep bridges required by content or legacy saves. Avoid bulk asset resaves.

**Exit.** Each session has one lifecycle and one writer for story progress. One input causes at most one valid result. The stage can be restored. A failed load preserves live progress. Branches are independently testable and both languages complete the four chapters in the real game.

**Fallback.** Keep the last verified production path and the P1 safeguards if any critical route fails. Preserve both save generations and the supported route to read each.

### Opt-in chapter traversal (2026-12-26 UTC)

**Entry.** [Bilingual Yuri traversal](../../Tests/YuriJourney.md) covers New Game through the first two Tsumugi prompts. Use an explicitly requested isolated batch session only. One runner advances the chapter and segment cursor. The same presenters, controls and command delegates remain responsible for rendering, input and effects. The trial checks exact resources and raw arguments before activation. A new session retires the old operations and restores the ordinary scheduler. No new player slot, save conversion, scene binding or production default is enabled.

**Coverage.** The final editable source checks compiled 146 runtime sources with and without the opt-in symbol. QA `6f7ea29` passed 82/82. In four isolated Editor runs the ordered text, commands, prompts, six steady samples and private ledger agreed across 665 Chinese and 666 English observations per pair. Each old run reported six destroyed RawImage errors. Each opted-in traversal reported zero runtime errors. Missing glyphs and a destroyed CanvasGroup warning remain separate. The stricter trial retains the identities of images being cleared and rejects superseded speaker requests. See [the detailed evidence](../../Tests/YuriJourney.md#evidence-boundaries) for first actionable timing, the earlier rapid differences and the separate rapid check.

**Adjacent gates.** The integrated startup selector and seven fixture, preflight and evidence files match the corresponding blobs from `8a5c95b` and `9ca1787`. In the existing disposable Editor copy the test identity guard alone was narrowed to its exact private company and product. Normal and first-frame menu checks passed 35/35 and 41/41 with zero preload errors. A fresh export fixture at `c94b5ac` passed all nine editions. LF export, single Natasha drift, changed map and missing source were refused. The historical Windows build report below describes its own source count and compile flags. A new export needs a new manifest.

**Independent recovery.** QA `d33300a` tested `5482f44` in two processes (162 and 253 checks). Load, confirmation, focus loss and a same-frame modal open/close all refused the staged swap. Explicit release, exit and retry reached the expected live prompt without crediting review. This is the separate P7 path.

**Pending.** The default remains the legacy route. The trial is not a full chapter save adapter. Keep later chapters, their unresolved dispatches, actual standalone opt-in execution and human review open.

### Retiring a pending reveal on return to Home (2026-12-26 UTC)

Applied the exact [owned TMP handle fix and probes](../../Tests/TextStop/README.md) at `791e9f0` and `17ccdf6`. The combined session path retires the step before reaching any presenter. Media and text cancellation use their own handles. A lost dialogue object does not prevent revocation of an owned text handle. Final cleanup releases the pending fades, and only the departing manager may reset its own session. A detached resume cancels its preparation and retains the previous live session. Exceptions remain visible.

Repeated the documented procedure on the integrated sources with the private product guard changed only to `GoldfishP6aCore0444`. In four D3D11 Editor processes, 24 early Home requests during actual video preparation and four after normal confirmation all reached a new empty menu session with cancelled progress, no pending media or presentation, and no owned or building text. The additional English-first run caught the original dead-TMP, live-dialogue order at en2. The same-host replacement and unrelated coroutine checks, 87 FlowerTrial checks and 82 independent runner ownership checks passed. All six Play runs reported zero errors. The existing Editor SearchDatabase exception occurs outside the observed Play window. This covers the isolated video sample and programmatic Home. It does not establish manual timing in the player.

### Real chapter checkpoint in a private Editor session (2026-12-26 UTC)

The [Route opening checkpoint](../../Tests/P8OpeningResume.md) uses a real chapter queue at the bilingual Yuri greeting. It preserves the single Shot19 history record, the actual Shot20, the next unexecuted timed prefix and independent ledger credit. Six isolated Editor processes compared uninterrupted play, live exchange and cold scratch reopening. A latched Skip is rejected. Eligibility is never recovered from history. The legacy writer and slot callbacks refuse to modify legacy slots under Route ownership. Production still selects the old scheduler and loader. A second Editor checkpoint at Honda (zh 217.1, en 215.1) passed 90 checks across six processes with the full 100-record history. The live exchange and cold reconstruction preserved the ordered log, reviewed speaker and media. Only the next fresh confirmation earned read credit. Other waits, arbitrary histories and standalone restoration remain unverified.

### Windows full route comparison (2026-12-26 UTC)

[Windows after the slot guard](../../Tests/P8WindowsAfterGuard.md) compares the bilingual player on `f264a5c`. [Private slot and configuration checks](../../Tests/P8PrivateSlots.md) cover the later preference write fix and explicitly gated thumbnail proof. The legacy thumbnail policy remains the default. The existing disabled Editor component still prevents a clean strict slot process exit.

[Four private Windows journeys](../../Tests/P8FullDemo.md) on the earlier runtime at `0f5045a` matched 2,093 Chinese and 2,092 English ordered observations from Main Menu through Home. The same hidden D3D11 player exercised both schedulers, 4K playback, sparse review, old surface release, separate ledger roots and one fresh confirmation after restart. The first build failed content compilation despite an exit code of zero. The rebuilt package passed the content gate. This is an instrumented batch comparison with no audio output. It does not activate the new route by default or establish player restore, interactive pacing or final audiovisual approval.

### Opt-in full demo and live history through Home (2026-12-26 UTC)

The [full journey](../../Tests/YuriJourney.md#four-chapter-ending-and-sparse-history) requires an isolated batch profile and both route switches for StoryRunner. Both paths resolve a layer image before trying a video, with explicit missing-resource refusal during runner preflight. All three chapter transitions and ending actions use the original commands and scene bindings. The pilot has three chapter exits and one localized ending dialog. Version-bound compatibility handles the exact nine failed calls across both languages without dispatching invented actions. New unknown commands are still refused.

The prior `5f3e170` QA reproducer `4c44668` found that an allocated empty depth reached a dictionary lookup with a null key, trapping the user in history. GraphicData now clears just that recorded depth when both name and path are empty and neither video nor audio is specified. Incomplete named metadata still reports a warning. Omitted depths have no new clearing policy. The same data path may read old records, but no conversion or old-save compatibility claim follows from live review.

| Hidden Editor journey | Legacy errors | Runner errors | Ordered matches | Calls | Segments | Prompt waits |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Chinese | 4 | 0 | 2,093 | 712 | 790 | 560 |
| English | 5 | 0 | 2,092 | 711 | 792 | 561 |

The two original control logs `demoLegacyZh2.log` and `demoLegacyEn2.log` predate the target release and sparse review changes. `demoRunZh3.log` and `demoRunEn3.log` passed 1,805 and 1,808 checks, including H163 and N13 review respectively, retained 99 ordered history objects after one fresh advance, decoded muted 3840×2160 video and released both targets at the successor. Each run returned via the actual Home button. Both 146-file non-Editor source configurations compiled and the 82 runner checks passed. The independent pre-Play SearchDatabase exception, existing duplicate actor warning and English font warnings remain. A standalone player journey, post-ending restart, old-save handoff across locales, human presentation and input acceptance are distinct gates. The production default stays legacy.

### Retire legacy layer video surfaces (2026-12-26 UTC)

In the two control journeys from Main Menu (`demoLegacyZh2.log`, `demoLegacyEn2.log`), the correct Shot77 was visible while the 3840×2160 render target of ShotVedio01 remained allocated at Chinese N307 and English N304. The existing stage presenter manages its own render targets. GraphicLayer now separately tracks the exact target and material allocated for each of its own videos. Replacement, direct clear and panel scene unload release that pair. No content, duration, loop or audio policy changed.

The isolated [VideoContracts](../../Tests/Editor/VideoContracts.cs) test accepts `-p8OwnedVideo` to require release and no stale renderer exceptions. Omit it only when reproducing the historical expectations. In a hidden D3D11 Editor with `-noaudio` and a fresh redirected profile, `videoLayerFull1.log` (SHA-256 prefix 8D0F65011EDF) passed 101 checks, 13 playback confirmations, zero decoder errors, zero stale exceptions and zero unexpected errors. The legacy Chinese duplicate layer argument remained the one expected exception. Natural fade, early interruption and interruption after playback left only the current target. Across 13 distinct tracked targets, one remained while the last video was active. Three menu transitions left none, including the direct active-video and explicit-clear controls, before and after explicit asset unload. These measurements cover the tracked targets, not total process memory. Historical mute differences on reissue or history recreation remain separate. The disposable probe's path guard checked a fresh per-run private profile.

### Two complete chapters from Main Menu (2026-12-26 UTC)

[Through Tsumugi](../../Tests/YuriJourney.md#opt-in-through-tsumugi) adds an explicit second switch inside the isolated route. A single StoryRunner carries Yuri and Tsumugi through both authored Load calls to Honda 5. At Tsumugi 5 it points at index 7 (row 8) after the two blank lines. The old short trial still stops at its previous endpoint. Two separate source-bound rejected calls at Tsumugi 331 and 333 now consume one step each, without launching an effect. Any unexplained completion count mismatch rejects the step.

In four cold Editor processes based on `e035087`, `throughLegacyZh1`, `throughRunZh1`, `throughLegacyEn1` and `throughRunEn1`, both comparisons passed 1,037 ordered observations each. Each legacy run passed 1,007 checks with exactly the two expected command errors. Each trial passed 884 with two source warnings and zero gameplay errors. English retained 160 existing glyph/atlas warnings on both sides. Each language's disposable ledgers and backups matched byte for byte (Chinese SHA-256 prefixes 7487DB7C / CED21D3B, English AD283F0E / 89F41A97). No slots written. The recurring pre-Play Editor SearchDatabase exception is independent. Both non-Editor source configurations compiled (146 files), with the isolated Editor runner passing 82 step checks. No player or default switch. Honda after 5, Natasha and the ending are separate gates.

### Keep scene fades with their owning GameObjects (2026-12-26 UTC)

[Four menu round trips](../../Tests/TweenOwnership.md) previously reproduced three destroyed MainMenu.mainPanel setters and 800 RawImageController.Character setters. The two runtime files match `945e4d9` and the diagnostic and notes match `77459ff`. All three UI fades now link to their actual GameObject. This leaves the duration and per-frame scheduling unchanged.

On top of `6617d99`, the unassisted four-trip trial passed 44/44 at normal speed with two departing panel and 318 image tweens still active at unload (`tween6617.log`). No missing targets. Only the private identity and fresh profile guards changed in the disposable test copy. No test-only links. The separate five-case real media replay passed 91/91 on the combined runtime (`fadeTween6617.log`, SHA-256 prefix 5C09A66D5FB2). All six replacement samples retained Shot48 and neither run logged a missing tween target. Both Editor launches still logged an unrelated SearchDatabase indexing exception before Play. No player UI or audio judgement.

### Retire replaced graphics on the active scheduler (2026-12-26 UTC)

**Defect.** Legacy QA `b326841` and `29e26cf` found two separate failures. A panel coroutine could continue writing the previous material after the associated RawImage was gone. A delayed command finalizer could also apply a previous texture to a replacement layer. In the stress case an injected H366 Load at Natasha 38 created a new conversation. The visible Shot48 at N12 became a fully opaque Shot00 at N13 and N15 despite exactly one history addition. This injected ordering is a lifetime test, outside the natural story sequence.

**Change.** Each graphic stops its own fades before deferred object destruction. Old graphics unlink themselves from a snapshot of the previous list. Reversing a fade stops its actual handle. Only the current graphic may remove remaining outgoing images or finish the command for that image. This protects the default legacy path as well as the opt-in presentation. It changes no chapter order, wait duration, user data, save encoding or localization. No extra frame delay, forced prompt hold or global tween cancellation is involved.

**Five-case replay.** On the isolated integration based on `59a6f32`, QA `29e26cf` passed 91 checks with zero gameplay errors and zero drift (`fadeFive59a1.log`, SHA-256 prefix EBCF8162FF1B). Continuous, rapid, natural reveal before injected Load, rapid reveal before injected Load and Home/restart all entered a real overlapping transition. No retired material changed in 2,539 / 3,400 / 2,792 / 3,073 / 8,572 samples. Both replacement sessions retained the actual Shot48 at N12, N13 and N15 with one history addition for N12 to N13. The same test on the previous revision had three exceptions and seven mismatches. Scene teardown still emitted 4,099 RawImage and three CanvasGroup tween warnings. They are tracked separately.

**Bilingual audio boundary.** Using the same runtime, `CompareNatashaBoundary.ps1` from `b326841` accepted both the original-speed and 4× processes with 229 checks each, zero gameplay errors and zero drift. Both use the legacy menu and an abbreviated Honda setup, followed by actual H351 through the exit and Natasha through 73.2. N62 started an independent one-shot. Chinese N63 `stop()` stayed unregistered, leaving channel 1 at full gain at N64.6. English `stopsong()` released the active track and the source finished fading by N64.7. Both reached the next sustained track at full gain by N73.2. Preserve this difference pending an author decision. No audible playback judgment was made.

**Reproduction.** Use QA `29e26cfc5b724ff39ebb30fb795f1b48de45379d` Tests/Shot00Lifetime.md and Tests/NatashaBoundary.md. Run the separate file-local modes in fresh hidden D3D11 Editor processes. The core disposable project used the same QA checks, narrowed the identity guard to its own product and redirected both data roots to a fresh GUID directory per process. No probe replaced an effect or story command. The independent DOTween warnings from scene teardown remain outside the fade iterator checks. The existing pre-Play Editor SearchDatabase exception is also separate.

### Windows locale preload at `b5caf58` (2026-12-26 UTC)

[Main Menu startup evidence](../../Tests/LocaleStartup.md) records a separate selector patch and two diagnostic builds. The selector binds in Start, keeps the latest requested button, waits for successful localization initialization before assignment and retires queued work on disable. The prior default and English launches each logged a preload failure despite successful settled checks. The fixed player passed six launches, including a repeat on the same output. Default and English first-frame samples were English before the Chinese menu default settled. Two isolated Editor runs passed 35 and 41 checks with no preload errors. Existing Editor SearchDatabase errors remain. Confirm first paint, focus, immediate New Game and return to menu manually. This leaves P8 route acceptance open.

### P8 archive identity check (2026-12-26 UTC)

[Windows preflight](../../Tests/P8WindowsEvidence.md#exact-windows-input-gate) now pins Git conversion per export, checks the exact map version and all nine edition hashes before launching Unity, and requires the same ten entries in the post-build report. Six pinned source exports passed and 24 negative controls were refused. The full ad3dc1e export reproduced the old tar and all 233 previously recorded rows, with seven new rows in the 240-input inventory. The existing player report predates this stricter gate. Repeat the gate and verify imported versions at the next isolated Windows build. Runtime identity, read history and production defaults are unchanged.

### P8 Windows compilation and cold locale checks at `ad3dc1e` (2026-12-26 UTC)

**Build passed. Localization and interactive acceptance remain open.** [Windows evidence and reproduction](../../Tests/P8WindowsEvidence.md) covers a fresh export of Develop at `ad3dc1e5040bff602958cde76fc30d36612f1783` and a separate diagnostic export with automatic shutdown. Both Windows x64 Mono builds exited 0. Two scenes and nine Addressables bundles shipped. All 13 files in StreamingAssets/aa matched the `c3a8d5c` baseline. Its two missing scripts, two CRT warnings and the hierarchy add-on warning recurred. Empty-directory sidecars in the Git export caused additional import notices.

The production game assembly contains the legacy route, DialogueSegmentMap and ReadLedger. The trial runner, P6 stage and P7 candidate code remain Editor-only. No Editor assembly references appeared among the 153 managed DLLs. An offline no-debug player compiler comparison of `ad3dc1e` and `270b6f1` produced byte-identical game assemblies. This gate does not clear the P7 presentation or session acceptance criteria.

Three headless diagnostic processes reached Main Menu and exited 0. Default and English argument starts still logged the asset table preload error. Direct zh-Hans startup avoided it. All settled in Chinese and all 18 explicit table queries succeeded. Verify the original startup operation and real UI language changes before closing this issue. No foreground, slot or player interaction tests were run.

## Tooling and scope

The [production systems roadmap](ProductionSystemsRoadmap.md) records the required Director Workbench play-from-line workflow and proposed safeguards for typed authoring, asset identity and content publication. Deliver these capabilities alongside P4–P8 as their dependencies become available. The migration phases below retain their existing acceptance gates.

The [presentation integration contract](GoldfishPresentationContract.md) describes proposed opt-in effects and their review requirements. It does not enable effects or change story timing.

| Earliest phase | Useful tool | Deferred scope |
| --- | --- | --- |
| P2–P3 | Read-only Inspector fields for session identity, current input owner, wait reason, effective parameters and sources | A unified debug console |
| P4 | Story Validator with Chinese messages and labels, chapter, language and severity filters, source navigation and shared command reference | A replacement text editor or mandatory batch conversion |
| P5 | Single-step story debugger with current and next instructions, return points and variable changes | Full node graph editor |
| After P6–P7 | Temporary Stage Preview from a validated snapshot, using real progression rules and explicit branch choices | Editable flowchart, cross-chapter rollback and a frame-level timeline |

Keep previews isolated from live saves and restore the prior display on exit. Reuse authored files, character definitions and prefabs. For future asset editing, support Undo, correct dirty flags and explicit save scope. Writing new content, a full visual story editor and platform expansion are separate projects.

## First delivery checklist

- [x] **P0** — Verify all isolation boundaries. Record the Yuri opening, memory sequence and flower-choice baseline.
- [x] **P1a** — Browse and paginate without changing the active slot, visible line or player name.
- [x] **P1b** — Cancel A, then confirm B. Verify only B changes through each menu entry.
- [x] **P1c** — Cover empty, missing-preview, image-only and damaged slots without blocking other slots.
- [x] **Milestone A** — Record observed and pending results, confirm the original saves and preferences are intact and identify the next requested task.

## Effort and review

Treat P0–P1 as a calibration exercise. The initial planning allowance of three to five sessions of two to three hours each was provisional. The earlier 80–140 hour estimate has no measured Codex runtime behind it. Keep the completion date open. Re-estimate from actual work, particularly after the first runner, stage and legacy import samples.

| Record per work session | Purpose |
| --- | --- |
| Scope, revision, outcome and remaining work | Resume from the last concrete result |
| Elapsed Codex task time, including time spent waiting for Unity | Track actual duration and identify compile, build and verification delays without double-counting |
| Rework, failed attempts and user interventions | Separate technical delays from unresolved design decisions |
| User review time and any blocking decisions | Budget the user's participation separately from the agent's work |
| Evidence, skipped checks, known differences and fallback | Keep acceptance and recovery reproducible |

Codex handles implementation, wiring, debugging, documentation and verification within the chosen test mode. The user reviews design choices, reading feel, presentation and the final playthrough. The initial review allowance is two to four hours plus one full playthrough if automatic verification is chosen. No testing mode has been selected by this plan.
