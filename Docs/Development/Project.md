# Goldfish Syndrome

**Required reading for every task.** Read this project card together with the full [architecture migration plan](ArchitectureMigration.md) before working on Goldfish. This card describes the current demo. Check migration status and evidence in the plan before relying on a proposed system.

Goldfish Syndrome is a single-player 2D visual novel with a custom dialogue system. The Git and Unity roots coincide. Release platforms, total branches, playtime, minimum specifications and frame budget remain open.

[Project instructions](../../AGENTS.md) · [Production systems roadmap](ProductionSystemsRoadmap.md) · [Goldfish Director](GoldfishDirector.md) · [Authoring and data](Authoring.md) · [Design and playtesting](Design.md) · [Acceptance routes](Checks.md) · [Unity CLI](UnityCLI.md) · [Version control](VersionControl.md)

## Language conventions

Use English for code, comments, technical documents and internal logs. Use Chinese for conversations and Unity Editor labels, enum display names, menus, tooltips, validation messages and guidance. Preserve serialized identifiers and the bilingual player-facing content pipeline.

## From Main Menu to the demo ending

1. [Build settings](../../ProjectSettings/EditorBuildSettings.asset) enable [Main Menu](<../../Assets/Scenes/Main Menu.unity>) first, then [Game Scene](<../../Assets/Scenes/Game Scene.unity>). The menu offers Simplified Chinese and English. `MainMenu.ClickStartNewGame` creates a new save, fades out, saves preferences and changes scenes. `MainMenu.LoadGame` passes in an existing save.
2. [VNManager](<../../Assets/_Main/Scripts/Core/VN System/VNManager.cs>) owns the current `GameSession`, connects external variables in `Awake` and loads in `Start`. Main Menu starts a fresh session on New Game or Load. Game Scene teardown releases the active file, variables, dialogue listeners and pending command records. The audio service persists across menu returns. ConfigMenu stores the auto-read slider independently of the legacy quick-read speed callback. New games read `StartingFile` from [Visual Novel Configuration](<../../Assets/_Main/Configuration/Visual Novel Configuration.asset>) through `FileManager.ReadConversation`. New Game and authored Load keep the verified resource key, locale and imported version in memory. Existing saves use `VNGameSave.Activate`. The configuration's `FlowChartChoice` does not select this entry point.
3. The opening is [Yuri event DEMO](<../../Assets/_Main/Resources/Dialogue Files/Yuri event DEMO.txt>) or its [English variant](<../../Assets/_Main/Resources/Dialogue Files/Yuri event DEMO_eng.txt>). In both languages, `Load` leads through `Tsumugi Dream DEMO`, `Honda event DEMO` and `Natasha Dream DEMO`. The final `Mainsecene()` invokes `VNMenuManager.OnDemoFinish` and offers a return to the menu or exit. Preserve the command's exact spelling.
4. Players can advance manually, use Auto or Skip, and temporarily revisit history. Guard against missed lines, double advancement, repeated side effects and lost progress. Check choices, conditions and variable arithmetic separately with the [branch sample](<../../Assets/_Main/Resources/Dialogue Files/testing/Load2.txt>).

## Current state owners and entry points

| Area | Where to look |
| --- | --- |
| Keyboard and mouse | `PlayerInputManager` subscribes to `General` in [VisualNovel Input](<../../Assets/_Main/Input/VisualNovel Input.inputactions>). Space or Enter triggers `Next`. Left and right navigate history. Backquote toggles the log. Game Scene clicks also reach `DialogueSystem.OnUserPrompt_next`. Its scene-owned `InputRouter` checks menu, history log, choice and text entry ownership, confirm release and same-frame duplicates for manual input. When binding Next or waiting for release, the router checks each bound button for an existing hold. Keyboard action time and dialogue pointer-down time are checked against the current reveal or wait. Check the uGUI EventSystem, button focus and overlays. |
| Dialogue | [ConversationManager](../../Assets/_Main/Scripts/Core/Dialogue/Managers/ConversationManager.cs) owns the queue and input waits. Its pending and current segment sources expose verified document and branch coordinates. Legacy slots carry no origin. `DialogueParser` parses each line and `TextArchitect` reveals the text. Input during printing speeds up or completes the current text. A waiting conversation can then advance. `AutoReader` requests system advances. Auto, quick-read and Skip pause their timers under menus, confirmations, the history log and focus loss. Manual advancement stops Auto. ConfigMenu reapplies the text slider after loading. Inspect the live DialogueSystem for input ownership, text factors and the current scheduled delay. Normal Auto uses a character-based timer independent of the stored Auto preference. |
| Branching | [LL_Choice](../../Assets/_Main/Scripts/Core/LogicalLines/Types/LL_Choice.cs) waits on `ChoicePanel`, adjusts the parent position using `lastDecision.answerIndex` and queues the chosen child at the front. ChoicePanel and InputPanel accept one valid submission per request and wait for confirm release before dialogue resumes. `LL_Operator` writes to `VariableStore`. `LL_Condition` reads conditions. `VariableStore.databases` forwards to the current session. `VNDatabaseLinkSetup` binds `VN.mainCharName` to the file in that session. |
| Presentation | [Command extensions](../../Assets/_Main/Scripts/Core/Conmmands/Database/Extensions) register with `CommandManager`. Follow `GraphicPanelManager` and `GraphicObject` for backgrounds, video and masks, `CharacterManager` and `CharacterHighlighter` for actors, and `AudioManager`, `AudioChannel` and `Main.mixer` for sound. |
| History | `HistoryManager` captures dialogue, actors, audio and layers on `onClear` and keeps up to 100 entries. `HistoryNavigation` holds the live view and temporarily takes control of advancement. The open log blocks dialogue and history navigation. Returning from review or closing the log requires a fresh confirm. History and slot restoration cover different parts of the state. |
| Saving and loading | [VNGameSave](<../../Assets/_Main/Scripts/Core/VN System/VNGameSave.cs>) saves a snapshot, history, conversations and variables and creates a screenshot. `SaveLoadSlot` either changes scenes from Main Menu or activates directly in game. Populating the list uses `VNGameSave.Read` without assigning `activeFile`. Selecting a slot calls `Load(..., false)` to prepare all queued conversations before replacing the session. In-game load binds a fresh variable table. Rejected queues leave the current session intact. |

**Protect existing progress.** [FilePaths](../../Assets/_Main/Scripts/Core/IO/FilePaths.cs) directs Editor slots and thumbnails to `Assets/Appdata/Save Files/` and standalone slots to `Application.persistentDataPath/appdata/Save Files/`. Preferences and gallery data use `vnconfig.cfg` and `gallery.vng` under `Application.dataPath/gameData/`. Some Editor data is tracked by Git. Entering or leaving Play can write settings. Verify standalone write access separately.

### Optional published audio

The [Director publication gate](GoldfishDirector.md#publish-a-paired-audio-change) owns the paired [audio table](../../Assets/_Main/Resources/GoldfishPublishedAudio.json). It starts empty. An exact resource key, locale and imported version allow FileManager to attach a schedule to the existing Legacy conversation. The schedule sends registered events on entry to mapped speech and after confirmation. The scene owns playback handles through BankAudioPlayer. New scheduled inline queues retain their schedule and entered-row marker. AudioData retains the identity and settings of sustained bank tracks for history and slots. Old queues have no derived schedule. The default runner, read units, locale resolution and menu handoff are unchanged.

## Engineering baseline

| Area | Current configuration |
| --- | --- |
| Version and platform | [Unity 6000.3.8f1](../../ProjectSettings/ProjectVersion.txt), desktop target, default 1920 × 1080. Check keyboard, mouse, window scaling and focus recovery. |
| Presentation | The [package lock](../../Packages/packages-lock.json) lists URP 17.3.0, uGUI 2.0.0, Input System 1.18.0, Localization 1.5.8 and Addressables 2.8.1. Dialogue uses TMP. Transitions include DOTween. Audio uses Unity. Scripts and media depend on `Resources` paths. |
| Rendering | [GraphicsSettings](../../ProjectSettings/GraphicsSettings.asset) refers to URP assets and a 2D Renderer under `Assets/_Main/URP/`. The default Standalone Ultra tier in [QualitySettings](../../ProjectSettings/QualitySettings.asset) has an override. Verify asset resolution and the active renderer. |
| Input and lifecycle | Keep both input systems with `activeInputHandler = 2`. The project uses `runInBackground = 0` and `m_EnterPlayModeOptionsEnabled = 0`. Custom reload options are disabled. Before changing this, check static instances, subscriptions and localization across two Play sessions. |
| Tools | The [manifest](../../Packages/manifest.json) includes Unity Pipeline. Test Framework is an indirect dependency. Core scripts live in `Assets/_Main/Scripts/Core/` and Editor samples in `Assets/_Testing/Scripts/Editor/`. Follow neighboring names and serialization conventions and preserve source encodings. |

## Scope

- The [repository instructions](../../AGENTS.md) link six general and eight specialist guides. Choose those relevant to input and focus, art and UI, or tracks, fades and transition masks.
- The current scope excludes 3D gameplay, model icons, mobile, Web, XR, multiplayer, Steam Deck deployment, external asset pack extraction and a debug menu CLI. Confirm actual usage before relying on type names or installed platform modules.
- The project adopted shared development conventions on 2026-12-24. Preserve its input, rendering, resources, scenes and storage behavior during ordinary work. Obtain consent before adding editor packages, CLI tools or MCP integrations. Update this card when the technology stack, production entry point or state ownership changes.
