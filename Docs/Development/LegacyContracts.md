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

## Typed handler comparison at `2cb0370` (2026-12-25 UTC)

Run [HandlerContracts.cs](../../Tests/Editor/HandlerContracts.cs) as above with `-executeMethod HandlerContracts.Begin`. Compare the ordered `P4b ` lines in `p4-handler-fixtures.log` and `p4-handler-repeat.log`. Both passed 23/23 and all 3,716 rows matched. The Editor logged a pre-existing UnityEditor.Search.SearchDatabase indexing exception outside the probe. The opening cursor remained at 2.

The probe resolves live delegate names and mirrors the lookup order in [the extensions](../../Assets/_Main/Scripts/Core/Conmmands/Database/Extensions). A separate token reader predicts which value supplies each lookup. All 4,837 predicted success flags and typed values matched calls to the actual `CommandParameters` reader. The lookup sequence itself comes from source review. Direct arguments, early returns and wait policy are projections. No scanned handler ran. Of 1,423 command occurrences across both languages, 1,419 have projections, three are unregistered and one throws during parameter construction. A projected receiver still needs to exist at dispatch.

- `source` records imported file, line, inclusive command columns, parsed arguments and wait. Argument `@start+length` spans include source quotes. Positions use one-based UTF-16 units in the imported line, without byte offsets or stable IDs. Every token sequence must equal the runtime parse. This scanner covers the production subset only.
- `typed` records scope, method, return type and values from named, positional or default sources. Join by file, line and columns. `issue` includes unused options and fallback speakers, so its 818 rows are not an error count. Compare the same speaker, action, effect and chapter exit across translations. Preserve the split and branch checks above.
- Only 60 commands request a wait, all lowercase `wait` with scaled seconds. Per language the chapter totals are 11, 5, 4 and 10 in story order. Returning an enumerator alone does not make the conversation wait.

### Production lookup order

| Handler (occurrences across both languages) | Current inputs and defaults |
| --- | --- |
| createcharacter (30), highlist / unhighlist (22 / 24) | First string names the actor. Creation reads enabled and immediate, both false by default. The lists use the name directly. |
| Actor SetSprite (486) | Skip receiver. Sprite string, layer integer 0, speed float 0.1. With a parsed speed, immediate stays false and the handler skips its lookup. Otherwise immediate defaults true. A transition registers the final sprite on termination. |
| Actor setposition (68), move (16), setscale (63) | Position skips receiver and reads x and y floats defaulting to 0. Move also reads speed 1, smooth false and immediate false. Scale reads a float defaulting to 0 and immediate true. Move and scale include the inserted receiver in the parameter list. |
| Actor Hide / Show (56 / 46), highlight / unhighlight (39 / 33) | Immediate bool defaults true for Hide and false for the other three. No speed lookup. Global highlight / unhighlight (2 / 6) have no targets here and exit before argument binding. |
| Actor setpriority (2), setleft / setright (6 / 14) | Priority parses the next integer with fallback 0. Facing commands take the receiver. |
| SetLayerMedia / ClearLayerMedia (246 / 62) | See layer order above. This probe continues through blend and video audio. The rejected duplicate is included in the set count. |
| playsong (24), playsfx (28) | Song key, channel 1, volume 1, start volume 0, pitch 1, loop true, immediate false. SFX key, volume 1, pitch 1, loop false. Preserve case-sensitive `-SFX`. |
| stopsong (19), stopsfx (10), Load (6) | Empty song input selects channel 1. SFX takes the first key. Load reads a file string and enqueue false. Check the base and paired resource names separately. |
| autohighlight (14), chapter (6), killdotween (8), Mainsecene (2), next (2), togglememory (20) | Direct no-argument handlers. Keep the original names and behavior. |

### Differential fixtures and decisions

| Semantic anchor and source (Chinese / English) | Observation and disposition |
| --- | --- |
| Yuri body setup 73 / 73 | First command columns 1–33. `yuri_body_00` starts at 16, layer 0 at 32, speed 0.1 and immediate true by default. Preserve the three distinct commands on this line. |
| Yuri cinematic clear 264 / 262 | `Shot23-i` at 27+8 supplies blend, layer defaults to -1 and speed to 1. `-s 0.3` remains unused. The blend key is absent. Review intent before changing the shot. |
| Tsumugi 194–197 / 194–197 and 236, 243 / 236, 243 | Actor Hide ignores `-spd 0.5`. Trailing semicolons on Little Tsumugi Hide and Show leave a literal right parenthesis token, with unchanged bool defaults. Natasha 146–148 in both languages has the same suffix on Show. Retain legacy results. |
| HondaS move 189 / 189 | Empty named `-y` falls through to positional -0.6 at 24+4. `-spe 0.5` is unused, speed is 1 and smooth is true. Do not infer a new alias. |
| Natasha Background15 358 / 354 | Missing closing parenthesis drops the final `e` at column 50. `tru` at 47+3 fails bool conversion, so immediate is false. A syntax repair would change timing and needs review. |

Each language has 15 explicit creations and 14 distinct names in chapter order. Honda Yuuichiro repeats at Honda 116 after Tsumugi 35. Tsumugi 331 calls `Honda Mon.Hide()` after declaring `Honda Mom` at 64. Dispatch checks `HasCharacter` before receiver injection. Keep this unresolved call off a new path pending validation of the live roster and author intent. No spelling substitution. All creation configs and prefab paths matched, and all 486 sprite keys resolved to non-null references in sprite or spriteSheet configs. Dialogue speakers without explicit configs (including narrator) can use defaults. Declaration order alone cannot prove live availability, layer validity or reconstruction after a load.

The opening scene recognizes all projected panel names. Case-insensitive Resources path checks found 22 unresolved nonempty blend inputs across both languages. Each pair below is Chinese / English. Yuri 68/68, 112/111, 264/262, 280/278, 298/296, 343/344 and 355/357 supply `Shot00`, `Shot20`, `Shot23-i`, `Shot23`, `Shot23`, `spd` and `Shot18`. Tsumugi 9/9 supplies `Shot01`. Honda 20/20, 267/267 and 288/288 supply `Shot27`, `Shot47` and `Shot47`. Review these as possible positional fallback, without assuming missing artwork. The three English SFX misses above remain. No additional path misses for projected background image/video alternatives, music or chapter pairs. Path checks do not establish asset type, case portability or playback.

## Next read-only slice

Keep the unresolved global calls, duplicate argument, uncertain receiver and missing keys out of new execution. Check live roster and layer boundaries, nested blocks, placeholder and injection provenance, interruption and termination behavior, valid ranges and units, and author-reviewed split mappings and stable IDs. Cover unused registrations separately. P3 timing decisions remain open. No production consumer or P5 change.
