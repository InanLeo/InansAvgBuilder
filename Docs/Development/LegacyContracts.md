# P4 legacy command and bilingual trace

Snapshot at `320a5fd` on 2026-12-25 UTC. Only the isolated Editor ran. No production command registration, parser, script, scene or playback change. **Keep the new execution path disabled.** A passing scan means the observations are reproducible. It does not clear the findings below.

## Reproduce

Copy [LegacyContracts.cs](../../Tests/Editor/LegacyContracts.cs) into `Assets/Editor` in the P0 disposable copy. Use the same Unity version and isolated identity as the other Editor probes. Run `-batchmode -nographics -noaudio -projectPath <copy> -executeMethod LegacyContracts.Begin -logFile <new-log>`. The probe exits itself. It starts through Main Menu and snapshots the registered delegates at the first prompt. It reads each explicitly named imported TextAsset with the runtime line-reading convention, without changing locale. It invokes the existing parser and parameter reader, never dispatching the scanned commands. The playthrough remains at cursor 2. Treat these as static traces, not execution counts.

- `p4-contract-signals.log` and `p4-contract-repeat.log` passed 49/49 checks each. All 4,735 lines beginning with `P4 ` were identical in order. Source bytes were checked before and after. Filter for `registry`, `event`, `layer`, `speech`, `segment`, `block`, `delta`, `missing`, `unknown` and `duplicate`. Line, segment and column positions below are one-based navigation aids.
- [Authoring](Authoring.md) permits translation splits. Compare raw speaker aliases, ordered segment signals, delay and speed factors, command arguments, effect order, variables, branches and exits. The ordered command matches below are a longest common subsequence of case-preserving command names, parsed argument tokens and wait markers. Repeated events can align ambiguously. This is neither an ID map nor proof of equivalent meaning.
- [Checks](Checks.md) VN-02 explicitly requires a separate zh-Hans run of `testing/Load2.txt`. It has no paired English file. The scan records conditional and variable rows as source only. [PanelOwnership.cs](../../Tests/Editor/PanelOwnership.cs) passed 29/29 in `p4-contract-flower.log`. Starting at 32/27, Raelin yielded 42/27 and Stella 32/37. Each returned once to parent cursor 27. No StartingFile change.

## Production comparison

Each pair lists Chinese then English. Speech counts are lines parsed with dialogue, not printed frames. Signals include segment start mode, delay and speech speed. A segment match alone says nothing about translated text length or perceived rhythm.

| Chapter | Speech | Segments | Commands | Ordered matches | Speaker and signal order | Last command and source lines |
| --- | --- | --- | --- | --- | --- | --- |
| Yuri | 172 / 172 | 279 / 279 | 199 / 200 | 195 | Both match | Load Tsumugi, 459 / 461 |
| Tsumugi | 96 / 96 | 119 / 119 | 152 / 151 | 143 | Both match | Load Honda, 337 / 337 |
| Honda | 131 / 131 | 161 / 161 | 141 / 141 | 139 | Both match | Load Natasha, 366 / 366 |
| Natasha | 156 / 157 | 231 / 233 | 220 / 219 | 209 | Both differ | Mainsecene, 490 / 486 |

### Block migration of affected content

| Location | Observed behavior | Boundary |
| --- | --- | --- |
| Tsumugi 333 in both languages | `Honda Yuuichiro()` parses as an unknown global command between actor hides. | Do not infer a missing actor method. |
| Natasha 63 | Chinese `stop()` is unregistered. English `stopsong()` uses channel 1 by default. | Confirm the intended sound cue. |
| Natasha 292 Chinese | Shot74 repeats `-l` at columns 32 and 55. Constructing CommandParameters throws ArgumentException before parameter lookup. English 289 uses layer 0. | Preserve both occurrences. Neither the intended second flag nor the layer can be inferred. |
| Natasha English 27–28 | A quoted narration spans two physical rows with one ASCII quote each. The parser emits two speakerless rows where Chinese 27 has one narrator row. | Treat grouping as a review hypothesis only. Replacing those two speaker entries with one narrator aligns the speaker sequence. A separate extra `WA/0.8` at English 64 segment 7 remains. Excluding both extra segments aligns the signal sequence. |
| Natasha English 30, 119, 326 | The imported vibration SFX key contains replacement characters and misses the Resources path index. The corresponding raw CP936 interpretation matches the existing file stem at all three sites. | Verify import and playback before proposing conversion. Do not rewrite the files. |

The first strict UTF-8 probe stopped at Yuri English. All four English files fail strict UTF-8 and can be decoded as CP936. This does not establish the author's encoding choice. Unity's imported English text contains 8, 4, 6 and 22 replacement characters respectively. The Chinese files and branch sample contain none. Yuri English 257 also has an extra trailing quote. Check content in both languages before approving any repair. Resource checks here index extensionless Resources paths for PlaySFX and successfully decoded layer media only. They do not prove type, availability in a build or playback.

### Review changes to effects and ordering

- **Yuri.** Explicit song channel 1 versus the same default at 70 and 364/366 is compatible. Actor Hide at 201/199 defaults to immediate in both forms. English adds a stop at 342 and calls chapter at 451 before cleanup. Chinese calls chapter at 458 after cleanup.
- **Tsumugi.** Omitted immediate flags at 2, 4, 9 and 58 retain false. Review Chinese-only HondaM scale at 72, song order at 221/222, sprite layer 2 versus 1 at 235 and 240, and Shot12 versus Shot14 at 249.
- **Honda.** Immediate false at 21 matches omission. The stop at 364/353 occurs on opposite sides of the chapter transition at 357/358.
- **Natasha.** Review memory and shot order around 66–74, Shot57 layer 0 versus 13 at 74, the Chinese stop at 118, song order at 161/162 and highlight versus unhighlight at 248/246. Preserve the additional English wait pending pacing review.

## Registration and parameter boundaries

[CommandManager](../../Assets/_Main/Scripts/Core/Conmmands/CommandManager.cs) discovers extensions and invokes Extend. CommandDatabase lowercases keys. Actor dispatch checks the character, prepends the actor name and tries the base scope before its type-specific scope. The probe checks method membership, not whether an actor is alive at that point.

| Runtime scope | Count | Representative contract |
| --- | ---: | --- |
| Global | 47 | Includes example registrations. Both show and hide bind ShowAll. StopVoice binds StopSFX. Preserve these observations for review. |
| characters | 12 | Actor Hide binds Hide. There are 28 qualified Hide calls per language and no bare global hide. |
| character_sprite | 1 | SetSprite. Its `-s` means sprite. Audio PlaySong uses `-s` for song. |

Preserve `Mainsecene` (demo finish), `Load` (resource name, optional enqueue), `next` (one scripted quick-read), `chapter` (white fade) and `togglememory` (toggle memory). ConversationManager waits for the parsed `[wait]` marker or the exact command name `wait`. The wait handler parses a float in scaled seconds. CommandDatabase's case folding does not apply to the explicit wait-name comparison.

[CommandParameters](../../Assets/_Main/Scripts/Core/Conmmands/CommandParameters.cs) checks case-sensitive aliases in handler order, then consumes the first convertible positional token. Missing or malformed floats fall back when no positional token converts. A value beginning with a dash cannot attach directly to a flag. For example, `-spd -2` leaves an empty flag and a positional number available to an earlier integer lookup. With both `-speed 2` and `-spd 3`, the layer lookup picks 3. Repeating the exact key throws. Quoted spaces survive argument splitting, but a quoted comma is split before quote handling and the fixture throws ArgumentOutOfRangeException.

For [layer media](../../Assets/_Main/Scripts/Core/Conmmands/Database/Extensions/CDM_DatabaseExtension_GraphicPanels.cs), preserve lookup order. Panel string comes first, then integer layer (set 0, clear -1), media string for set only, immediate bool false, transition speed float 1, blend name and optional video audio bool false. Aliases in order are `-p/-panel`, `-l/-layer`, `-m/-media`, `-i/-immediate`, `-spd/-speed`, `-b/-blend`, `-aud/-audio`. The probe mirrors through speed. Per language 39 numeric `-s 0.3` uses (21 Yuri, 4 Tsumugi, 14 Honda) and six bare `-s` uses in Tsumugi all resolve to speed 1. Do not add a global alias.

## Next read-only slice

Capture per-handler argument consumption, type, default, unit, allowed range, wait and termination rules at the registration boundary. Keep raw tokens and spans before injection. Compare typed projections to the recorded legacy outcomes, including failure paths, before enabling any consumer. Scope-aware actor availability, remaining asset families, full nested branch traversal, placeholder checks, author-approved stable IDs and translated split mappings remain open. Keep P3 timing decisions separate. No P5 work here.
