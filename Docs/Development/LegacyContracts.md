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

## Live presentation and source mapping at `7dde943` (2026-12-25 UTC)

Run [PresentationContracts.cs](../../Tests/Editor/PresentationContracts.cs) in the disposable Editor copy with `-executeMethod PresentationContracts.Begin`. This probe creates and destroys scene objects in Play Mode. It exercises selected commands at the first prompt and restores the opening conversation queue at cursor 2. It does not save, run a whole chapter, render a visual comparison or play a video. The test deliberately asserts several legacy failures. A successful result means those failures were reproduced.

Both `p4-live-evidence.log` and `p4-live-repeat.log` passed 69/69 with 76 identical ordered `P4c ` rows. Each observed exactly three destroyed-image exceptions and one rejected receiver with no unexpected errors during the probe. The earlier Unity Search indexing exception occurs before this observation window.

### Character boundaries

The probe follows creation order from the Chinese scripts through `CharacterManager.CreateCharacter`, without replaying the visibility options. It reuses that live roster for both language scans and checks prior declarations separately for each language. All 486 SetSprite calls resolve to an existing layer, renderer and sprite. Honda Mom has one layer and the other 13 characters each have four. This establishes structural availability, not full-route visibility.

- Honda 116 repeats the Tsumugi 35 creation. The manager warns, returns null and preserves the original Honda Yuuichiro. Dispatching the actual Tsumugi 331 Hide against this roster rejects Honda Mon even with Honda Mom present. Keep the receiver unresolved for author review.
- With Yuri hidden, the three commands from Yuri 73 set the face on layer 2. Immediate show retained the face. Default Hide retained the same receiver. Two overlapping sprite transitions ended on the latest face at full opacity, with both superseded renderers destroyed.
- DestroyAllCharacters removed all logical entries in the same frame. Creating Yuri again gave a distinct hidden root. After two frames the old root and renderer were gone and the new instance was still registered.

### Interruption controls

The probe runs the exact Honda 262 and 267 Shot47 commands on Cinematic layer 1 in both languages, omitting intervening dialogue. Each pair starts with an empty depth. The interrupt calls `StopCurrentProcess` during fade-in. Both cases wait 0.85 scaled seconds before clearing and 0.8 after. The final clear leaves no current or old graphic.

| Per language | Original renderer replaced | Destroyed RawImage exceptions |
| --- | --- | --- |
| Natural completion | Yes | 0 |
| Interrupted | Yes | 1 |

[CommandManager](../../Assets/_Main/Scripts/Core/Conmmands/CommandManager.cs) calls KillProcess on natural completion too. The termination callback reissues the texture immediately. On interruption, the previous fade still reaches [GraphicObject.Fading](../../Assets/_Main/Scripts/Core/Graphic%20Panels/GraphicObject.cs#L203). It clears old graphics before touching the destroyed renderer at line 204. This isolates a mechanism consistent with the P0 trace. It does not identify the cause of every media exception.

Three synthetic controls use Shot00 and Shot20 across two reserved test depths in the same panel.

1. Immediate replacement and clear released the first renderer and retained an empty depth. Stopping a slow Shot20 transition and starting a slower Shot00 fade let the stopped fade remove Shot20 while Shot00 was still fading. A third destroyed-image exception followed.
2. Immediately clearing a layer with two predecessors threw InvalidOperationException and left one live Shot20 predecessor. [GraphicLayer.Clear](../../Assets/_Main/Scripts/Core/Graphic%20Panels/GraphicLayer.cs) iterates the list that `GraphicObject.Destory` removes entries from.
3. A non-immediate clear during fade-in threw NullReferenceException and retained the current graphic. The fade-in guard at GraphicObject line 152 passes the fade-out handle to StopCoroutine.

### Source and branch controls

- The actual Load2 assignment on line 3 produced 60. Line 5 segment 1 retained `myVar = $myVar` through parsing and expanded to `myVar = 60` at the injection step. LL_Choice extracted the two result lines at physical lines 13 and 15. The separate PanelOwnership run covers branch settlement.
- Synthetic speech kept punctuation after variable expansion. For `wait($p4Probe),wait(1)` with 42, the second command starts at column 16 in the source and 10 in the expanded string. DialogueParser retained the raw line and bound 42 and 1. Preserve both coordinates. No command in this fixture was dispatched.
- The synthetic choice child covers physical lines 4–11. Its eight lines contain an if/else with a false condition. The probe temporarily swaps the in-memory queue, runs LL_Condition and restores the queue synchronously. At offset zero it entered the else body at index 6 and set parent progress to 7. At offset 3 it left the same child on top at local progress 6. The normal advance then landed on the closing brace at local 7, skipping the else body. [LL_Condition](../../Assets/_Main/Scripts/Core/LogicalLines/Types/LL_Condition.cs#L36) uses the absolute close index to look up a local next line and to set local progress. This is a nested fixture failure, not a failure of the flat flower sample.

## Nested returns and substitution at `aed7fee` (2026-12-25 UTC)

Run [BranchContracts.cs](../../Tests/Editor/BranchContracts.cs) using the disposable zh-Hans Editor setup above with `-executeMethod BranchContracts.Begin`. Compare the ordered `P4d ` lines in `p4-branch-evidence.log` and `p4-branch-repeat.log`. Both passed 78/78 with 83 identical rows. The expected diagnostics are one rejected overrun and two errors from repeated missing variables. The active file and opening cursor 2 stayed unchanged.

This test uses real LL_Choice execution, scene button callbacks, LL_Condition, conversation advancement and the [VNGameSave](../../Assets/_Main/Scripts/Core/VN%20System/VNGameSave.cs) queue encoder and reader. It temporarily substitutes an in-memory queue and supplies a synthetic TextAsset at a test-only key during synchronous reads. It consumes marker rows directly, mirroring the conversation loop's exhausted-parent check. No slot writes, successful session activation, physical input, full dialogue playback or locale change.

### Control and nested fixture

Coordinates below use zero-based inclusive file ranges and local progress. The active frame is first. For example, `6-14@0` is a nine-line child at its first line. Both real Load2 choices round-trip through the compressed reader. Their child ranges are 12–12 and 14–14. The parent is 0–147 at progress 16. Both return to physical line 17 after the child step.

The synthetic fixture selects the first option twice. The third frame contains an if/else with identical speech in each arm and an inner return marker. Before the condition, both source modes produce `6-14@0 | 3-18@15 | 0-22@22`. Test both arms on the original queue and after restoring the same snapshot.

| Path | True arm and return markers | False arm and return markers |
| --- | --- | --- |
| Original queue, either source mode | Speech at 8, outer, root | Outer, root |
| File-backed restore | Speech at 8, outer, root | Outer, root |
| Inline text restore | Speech at local 2, inner, outer, root | Speech at local 6, inner, outer, root |

- **Offset defect.** File-backed restoration retains offsets. LL_Condition mixes file and local indices. After a true result the queue is `8-8@0 | 6-14@10 | 3-18@15 | 0-22@22`. All four frames decode individually, but the suspended parent's progress 10 exceeds its count 9. TryBeginLoad rejects frame 1 and preserves the current session. A false result drops the conditional frame before entering the else arm.
- **Representation difference.** Inline restoration keeps all three bodies but resets their ranges to `0-8@0 | 0-15@15 | 0-22@22`. The condition now uses local coordinates. Both arms reach the inner marker. Treat the divergence as a migration risk. Do not select a preferred behavior based on the apparent success of one representation.
- **Source drift.** Inserting a line before the fixture keeps the numerical ranges valid but moves the saved condition to a choice marker and the true-arm speech to an opening brace. Shortening the source below the root end causes rejection. Bounds checks alone miss the insertion.

### Translation and stable identity

The actual Natasha resource round-trips the Chinese Background15 and clear pair on lines 358–359. The same two commands occur on English 354–355. Substituting the imported English text under the isolated key at the Chinese range decodes two blanks. This tests coordinate drift without switching the player's locale. Chinese line 27 has a speaker while English 27–28 split the speech without one.

A future mapping needs the chapter, branch path, node, segment, next instruction and each suspended return point. Store source version and separate raw and expanded positions for diagnostics. Identical arm text, shifted commands and translated splits rule out using line number or displayed text alone as identity. Keep ambiguous pairs for author review. No IDs assigned here.

### Placeholder boundaries

The runtime variable pattern and four registered tag spellings matched zero occurrences in the eight production files and 41 in Load2, including assignments. The following are isolated fixtures.

- Repeated getters evaluate right to left. A counter starting at zero displays `3/2/1` on its first three reads. Adjacent references both expand and a trailing period survives. A backslash or extra dollar remains before the expanded value. Neither escapes the reference.
- Negation flips bools and consumes the marker for other types. Repeated unknown variables remain literal with one error each. Tags expand before variables. A variable producing a tag and another variable does not trigger another pass.
- In `wait($p4Number),wait($p4Number),wait(1)` with 42, command starts move from columns 1, 17, 33 to 1, 10, 19. Inserted spaces split unquoted command arguments. Quoted spaces stay together. Changing 42 to 7 between speech segments changes the next expansion while the already parsed command retains 42.
- GetVariableData and SetVariableData on three fresh keys turn strings `007`, `false`, `plain` into integer, bool and string. The same interpolation with negation on the middle key changes from `007/false/plain` to `7/True/plain`. Existing bound variables may have different setter conversions.

### Video boundary from source and argument checks

Natasha 290 / 287 requests immediate ShotVedio01 on Cinematic depth 0 with no audio flag. The reader returns false for audio and the VideoClip overload defaults to true. [The layer handler](../../Assets/_Main/Scripts/Core/Conmmands/Database/Extensions/CDM_DatabaseExtension_GraphicPanels.cs#L170) passes the parsed flag on initial play. Only a non-immediate transition registers a termination call, which omits the audio argument. [GraphicData](../../Assets/_Main/Scripts/Core/History/Data%20Containers/GraphicData.cs#L99) captures useAudio but also omits it on restore. This is a source-level discrepancy. It does not establish audible output or an interruption on the authored immediate call. No video command was dispatched in this probe.

## Silent video lifecycle at `b496dee` (2026-12-25 UTC)

Copy [VideoContracts.cs](../../Tests/Editor/VideoContracts.cs) to the disposable project's `Assets/Editor`. Use a single hidden Editor with `-batchmode -force-d3d11 -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod VideoContracts.Begin -logFile <new-log>`. Omit `-nographics` because this probe checks decoded frames and created targets. The guard requires the isolated identity and `-noaudio`. Only the test process sets AudioListener volume to zero.

The probe runs selected production commands at the opening prompt, with separate synthetic controls. It does not advance the story, load a slot, change the locale or inspect pixels. Both `p4-video-evidence.log` and `p4-video-repeat.log` passed 98/98. 133 ordered `P4e ` lines matched. `VideoEvidence` records frame numbers, volumes and resource observations separately. Each run had 13 checks with a prepared, playing VideoPlayer at frame 2 or later and a created 3840 × 2160 target. The clip reported one audio track. No decoder errors were observed. The authored duplicate and two stale-renderer exceptions are expected baseline failures. The existing Unity Search indexing exception precedes the probe.

### Authored Natasha paths

Run the five commands per language below in order. The layer 1 setup settles first. Wait for the layer 0 video to advance, then allow one scaled second after the second Shot74 command before clearing depth 1. Omit intervening speech. Both languages initially route the looping ShotVedio01 to a muted AudioSource.

| Event | Chinese | English |
| --- | --- | --- |
| Shot74 setup at depth 1 | 284 | 281 |
| Immediate video at depth 0 | 290 | 287 |
| Second Shot74 | 292 rejects duplicate `-l` before dispatch to the layer. Video remains current. | 289 targets depth 0. Video moves to the old list during the fade and is retired. |
| Immediate clear at depth 1 | 296 leaves the original video and audio source live. | 293 leaves Shot74 at depth 0. The tracked video and audio source are gone. |
| Immediate Shot77 at depth 0 | 306 retires the video. | 303 replaces Shot74. |

This is an execution difference across languages. Preserve the original scripts and ask the author which layer and timing are intended before changing either.

### Mute state and termination

| Control | Observed result |
| --- | --- |
| Immediate video with omitted, true or false audio flag | Omitted and false start muted. True starts unmuted. Each flag persisted through the decode check. |
| Apply a saved graphic with the same name and opposite audio flag | Both directions retain the same player and its current mute state. |
| Clear the layer, then apply saved false or true | Both create a new unmuted player. The false value survives capture and JSON round-trip but is lost during application. |
| Fade in with explicit false, then allow normal completion | The initial player is muted. The termination callback replaces it with an unmuted player. No destroyed-image exception. |
| Stop the same fade early, or stop a slower fade after confirmed playback | Each stop reissues an unmuted player. Each stale fade later accesses a destroyed RawImage once. One player and one source survive each case. |

The history controls call GraphicData.Capture, round-trip the selected layer through JsonUtility and call GraphicData.Apply, the graphics step shared by HistoryState.Load and save activation. Other recovery steps were not exercised. The synthetic fades use speed 0.5 for natural and early stop, 0.1 for the playing stop. They do not represent the authored immediate call. These are component mute flags. Audible output, synchronization and transition appearance need human review.

### Lifetime and unload

The probe retains numeric identities only. It counts tracked objects in Resources.FindObjectsOfTypeAll and samples RenderTexture.IsCreated separately. After history, natural completion, early stop and playing stop the scene retained 7, 9, 11 and 13 target objects respectively. Only one tracked player and source were live at each checkpoint. In both runs 12 of the 13 targets reported created after the playing stop. Object count alone does not establish GPU memory usage.

- Load Main Menu via the same scene load as Home, omitting its preference write. After one second the player and audio source were gone. The last active target remained created, even after an explicit Resources.UnloadUnusedAssets. The prior manager compared equal to Unity null but retained a managed static reference. The clip was still in HistoryCache. These observations do not establish which reference retained the target.
- Both fresh openings had zero prior targets. Repeat Chinese line 290 in each opening. Leave the video active in one and immediately clear the layer after decoding in the other. Before the scene load both still had a target. Only the active case retained it after menu entry and explicit unload. The cleared case ended with no tracked targets.

The observations establish delayed release in this Editor sequence. They do not establish a permanent leak or standalone memory behavior.

## Command coverage at `31ffb48` (2026-12-25 UTC)

Copy [CommandCoverage.cs](../../Tests/Editor/CommandCoverage.cs) into the isolated copy's `Assets/Editor`. Run a hidden Editor with `-batchmode -nographics -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod CommandCoverage.Begin -logFile <new-log>`. Use the isolation checks above. Compare lines starting with `P4f `. Two runs each passed 37/37 with 98 identical rows. The Editor also logged the known SearchDatabase index exception outside the probe.

### Observed dispatch and termination

| Scope | Registered | Seen in eight production files | Unused there |
| --- | ---: | ---: | ---: |
| Global | 47 | 19 | 28 |
| Character | 12 | 10 | 2 |
| Sprite | 1 | 1 | 0 |

The registry trace includes delegate, signature and occurrence count. The scan classifies dotted calls by method in this corpus. It does not require a live receiver or successful binding. Of 1,423 events, three lack registrations (one `stop`, two `Honda Yuuichiro`). One registered call fails on duplicate arguments. See the 1,419 projections above. The probe confirmed shared delegates for global hide/show, stopvoice/stopsfx and movecharacter/actor move.

- Stepping the actual command iterator with two long delays dispatched one before blocking for `wait`, `[wait]Wait` and `[wait]process_1p`. Bare `Wait` and `process_1p` dispatched both. Stopping a blocking process allowed the next command. The group yielded a final frame. An unknown nonblocking `stop()` logged and continued. `[wait]stop()` logged and dereferenced a missing wrapper.
- With another process started after the waiter, setting the internal prompt flag stopped the **newer** process. The second prompt stopped the waiter. This exercises command ownership directly without hardware input or an assertion about the intended Skip policy.
- Natural completion of a 0.02 second wait called only the last of two attached termination actions. Explicit current-stop removed the last process and ran its action once. Empty current-stop threw `InvalidOperationException`. Stop-all ran two callbacks in insertion order and repeating it was harmless. Unloading to the menu marked the pending process done without running its callback. The opening cursor stayed at 2 before unload.
- Direct enumeration found scaled `WaitForSeconds` payloads of 0.25, 0 and −1. Empty and invalid text yielded nothing. The probe never scheduled a negative delay. Example `process` yielded six one-second waits, `process_1p(2)` three and negative or invalid integers none. Two arguments to `process_mp` yielded two two-second waits.

### Units and lifetime from source

Read this with [production lookup order](#production-lookup-order). Numbers below describe the current consumers and observed projections, including defaults. They do not define accepted ranges. [Authoring](Authoring.md) permits translated line splits and separates text timing, Auto and script waits. It gives no general numeric bounds or cancellation policy for these handlers.

`CommandManager` dispatches actions and iterators with zero parameters, the first string (empty if missing), or the argument array. Command keys are folded to lowercase. The implicit wait test in `ConversationManager.Line_RunCommands` uses exact spelling. An action can launch work that outlives dispatch. An iterator can only hold the wrapper for what it yields. After dialogue input the conversation loop stops outstanding processes. Command-only lines skip that cleanup. Neither wrapper completion nor a termination callback guarantees all child fades, tweens or audio have stopped.

| Production group | Current units, completion and stop boundaries |
| --- | --- |
| wait, next, chapter, Mainsecene, togglememory, killdotween | 60 projected waits span 0.1–1 scaled seconds. Next enables quick Auto. Chapter triggers the separate white fade with a three-second real-time wait. Mainsecene calls OnDemoFinish. Memory toggles its controller. KillAll reaches DOTween globally. Those five actions supply no completion fence. |
| Load | File key and enqueue flag. Starts or queues a conversation built from lines without its file identifier. Dispatch does not wait for chapter exit. |
| createcharacter, highlist, unhighlist, autohighlight | Actions create and optionally show, register or remove a name for highlighting, or toggle the highlighter. Enabling an animated creation does not wait for the show. |
| setposition, move, setscale, setpriority, setleft/right | Coordinates scale with available anchor span. Set x −0.22…1.73 and y −4.5…1.7, move x 0.22…3 and y −3.4…3. Clamping to 0…1 would change staging. All 16 moves read speed 1. Smooth interpolation uses speed × frame delta, otherwise 0.35 × speed anchor units per scaled second. Animated move yields motion and settles the target on termination. Uniform scale 1…3.6 can launch an independent 0.5 second tween. Priority is an integer (both 3). Facing is immediate. |
| Actor show/hide, highlight/unhighlight, SetSprite | Animated visibility yields the character routine, which starts a 0.3 second fade and yields one frame. The callback sets visibility. Highlight changes yield the transition and settle immediately on termination. Sprite indices span 0…3 across actors. Animated sprite replacement yields the transition with a final sprite callback. Its alpha step caches 3 × speed × initial frame delta. All 486 reads give speed 0.1, including immediate calls. |
| Global highlight/unhighlight | Production calls have no targets. With targets the iterator polls transition flags. The `-o` / `-only` flag (default false) can invert the effect on other actors. Review the callback's repeated selected list before promising settlement for others. |
| SetLayerMedia, ClearLayerMedia | Integer depth 0…20 for sets, −1…3 for clears (−1 means all). Set speeds 0.5…1.2, clear 0.5…1. Immediate bypasses transition. Opacity moves by 3 × speed per scaled second. Animated set yields the transition and can reissue the target on termination. Clear starts work without waiting for fade completion. See interruption and video probes above. |
| playsong, stopsong, playsfx, stopsfx | Actions. Track channel is an integer (all songs 1). Volume and start volume are source levels (1 and 0), pitch is a multiplier (1). Track level moves by 0.5 per scaled second. The parsed track immediate flag is not forwarded. Nonlooping effects schedule destruction at clip length / pitch + 1 seconds. Zero pitch needs a policy. Stop uses a channel or active track name for songs and a clip name for effects. |

### Unused registrations

These are source paths in `Core/Conmmands/Database/Extensions` and their consumers. Registration and delegate identity were observed. Only the example delays above were enumerated here. Do not enable an unused command on the strength of this inventory.

| Global unless qualified | Arguments, effects and limits |
| --- | --- |
| print, lambda, process and their _1p and _mp variants (9) | Print and lambda log with no argument, first string or all arguments. Process iterators use inclusive 0…5, inclusive 0…n for an integer or two seconds per argument. No completion callback. |
| showdb, hidedb, showui, hideui | Yield the container fade. Dialogue box takes no arguments. UI reads `-spd/-speed` 1 and `-i/-immediate` false. Canvas alpha moves by speed per scaled second. No command finalizer for separately hosted fades. |
| showmemory, hidememory, togglecrt | Actions open or close the memory root. CRT uses an absolute `-e/-enabled` boolean defaulting true despite its name. |
| setplayername, setalignment, setfontstyle, setspacingoptions | Actions. First string writes `activeFile.playerName`. Alignment `-a/-alignment` 1 center, 2 MidlineJustified, otherwise TopLeft. Style `-fs/-fontstyle` 1…4 toggles bold, italic, underline or strike, otherwise resets. Both integers default to 5. Spacing lowercases `-o/-options` and assigns `-n/-number` (float 0) directly to the TMP character, word, line or paragraph field. Unknown values warn. Missing option risks null dereference. |
| sort, movecharacter, show, hide | Sort reverses resolved names and assigns increasing priorities above remaining actors. Move takes the actor first. Both visibility keys call ShowAll. With no resolved actors they exit. Immediate defaults false. Animated calls poll reveal flags and register one visibility action per actor, of which only the last survives. |
| playambience, stopambience, playvoice, stopvoice | Actions. Ambience uses `-a/-ambience` and song parameters with channel 0. Empty stop selects 0, otherwise channel integer or name. Voice uses `-s/-SFX` in the voice directory with volume 1, pitch 1 and loop false. Stopvoice uses StopSFX's first case-insensitive clip match under the effects root. |
| Actor setcolor | `-c/-color` selects red, blue, green, black, yellow, cyan or magenta. Unknown names warn and return clear. Speed defaults 1 and immediate true. Animated execution starts an independent transition and exits the iterator with a final color action. |
| Actor facedarken | Requires a sprite actor and material `-m/-material`. Reads `-l/-layer` 0 but writes slots 0 and 1 regardless. Check single-layer actors. `-inty/-intensity` defaults 1, speed 1 intensity unit per scaled second. Yields one frame while the controller fades separately. No finalizer. |

### P4 evidence and decisions

| Diagnostic coverage | Legacy evidence | What remains |
| --- | --- | --- |
| Eight production scripts and separate Chinese sample | LegacyContracts 49/49 and earlier PanelOwnership 29/29. Source anchors and branch outcomes above. | Author review of different assets, effects, ordering and ambiguous split or repeated anchors. |
| Typed projections and dependencies | HandlerContracts 23/23. All 4,837 reads matched. | Resolve missing keys, malformed arguments, undeclared receivers, duplicate flags and unknown commands before routing affected content. Preserve accepted defaults. |
| Presentation and source positions | PresentationContracts 69/69, BranchContracts 78/78. | Legacy interruption, nested return and substitution defects need explicit compatibility decisions. File offsets alone cannot support safe restoration. |
| Video | Earlier VideoContracts 98/98 twice. | Mute loss, interrupted image access and release timing are baseline findings. Audiovisual judgment remains separate. |
| Dispatch and completion | CommandCoverage 37/37 twice. All 60 scoped registrations inventoried. | Decide supported aliases, numeric bounds, cancellation ownership and finalization. Do not infer author intent from global hide, ambiguous `-s`, duplicate `-l` or the observed wait spelling. |

The current read-only survey covers the requested inputs. No further broad replay is needed before review. P4 remains open. The probes are not shared typed registration, stable chapter/node/segment IDs or a maintained translation map. The plan lists a Chinese Story Validator as useful P4 tooling. A read-only reference or source navigator could proceed separately without selecting new behavior. Review blocking content and author mappings before implementing a new consumer. Keep P3 speed and Skip decisions separate. P5 requires both phases.

## Segment identity fixture at `14e74ec` (2026-12-25 UTC)

**Result.** The current game cannot establish durable read identity. A small, explicit mapping outside the scripts worked for the selected cases. All identifiers here are disposable examples. No author decisions, translation equivalences, production mappings or player data were created.

Run `pwsh -NoProfile -NonInteractive -File Tests/SegmentIdentity.ps1` from the repository root in a fresh PowerShell 7.4+ process. [The launcher](../../Tests/SegmentIdentity.ps1) compiles the existing DialogueParser, DialogueLine, DL data classes, Conversation and both legacy conversation DTOs with [the fixture](../../Tests/SegmentIdentity.cs) in memory. It reads only the named script samples into memory, checks their byte digests after CRLF normalization and applies edits to arrays. The vector stand-in supports speaker parsing. Command injection is a pass-through. No Unity import, logical dispatch, active variables, slot IO, Editor or player run. The JSON checks use System.Text.Json in memory. They establish a proposed representation only.

Two fresh PowerShell 7.7 runs each passed **37/37** with 38 identical ordered output rows including the exit summary. The earlier 29-check run preceded the extra source and profile cases. Compare with [BranchContracts](#translation-and-stable-identity) for the existing Unity queue behavior. The earlier raw Editor logs were unavailable in this checkout. No broad replay here.

| Case | Observation and limit |
| --- | --- |
| Natasha | The 358–359 action pair matches English 354–355. English 358–359 are blank. Neither action earns read credit. Explicit local speech spans 360, 361, 364 and 356, 357, 360 each restored read / unread / read. There is no automatic cross-language credit. |
| Uncertain translations | Chinese 27 has one narrator segment. English 27–28 yield two speakerless fragments. Row 64 has six versus seven segments. Leave these spans unmapped for author review. A synthetic approved split requires both units before the merged speech counts as read. A completed merge covers only its listed parts. |
| Load2 | Reward operations 13 and 15 precede the separate comparison at 18. Credit at narration 20 does not cover 24, a reward or a hypothetical English route. The earlier panel probe covers actual decisions and values. |
| Nested returns and edits | Identical arm text keeps distinct keys. A fixture checks the current key, next instruction and ordered outer returns against an explicit expected path after JSON reload. Changing the arm or dropping or reordering returns fails. Source substitution, insertion, edits that preserve line count and isolated child text invalidate the old binding. A reviewed rebind retains the existing unit after a move. A semantic revision loses old credit. The legacy nested execution defect remains. |
| Integrity | Duplicate keys, conflicting spans, repeated unit ownership within an edition and missing parts fail validation. A 103-entry profile retained the first key. Absent, incomplete or future profile objects supplied no credit. Disk recovery, damaged JSON, live advancement and cold restart remain untested. |

### Minimum mapping and next implementation

1. **Preserve origin first.** [VNManager.LoadGame](<../../Assets/_Main/Scripts/Core/VN System/VNManager.cs>) and [the Load command](../../Assets/_Main/Scripts/Core/Conmmands/Database/Extensions/CMD_DatabaseExtension_General.cs) construct `new Conversation(lines)`. FileManager selects the localized asset. These entry points discard its identity. Child arms carry at most a file and range. [VNGameSave](<../../Assets/_Main/Scripts/Core/VN System/VNGameSave.cs>) records inline lines and progress or a filename, range and progress. Neither layout proves the original edition, branch identity or segment. A cursor, displayed text, text hash, config flag or 100-entry history cannot certify reading.
2. **Next bounded change.** Add a read-only origin and mapping adapter in an isolated build, initially with test data only. Capture the actual resolved resource key, locale and verified imported edition at New Game and Load. Validate a versioned sidecar once against that exact source and parser contract. Map source spans to immutable chapter, branch path, node and segment keys. Pass the reviewed branch and return keys through choice and condition children. Expose the current key before each `BuildLineSegments` iteration, before waits or substitution. Keep ConversationManager as sole writer. Trace keys through both entry points, both Load2 arms and replacement. Reject stale or incomplete paths. Do not change Skip, scripts, slots or settings in this slice.
3. **Review and revision.** Use source coordinates only to locate spans inside a validated edition. Require a new review after any mismatch. Retain a unit ID and semantic revision for a verified move, mint fresh units for new meaning and never recycle removed IDs. Keep locale-specific units by default. Share only explicitly reviewed equivalences. Each merged segment requires every mapped unit. Reject ambiguity before binding. Preserve the active segment, next instruction and every return separately for future resume work. A read marker cannot prove a safe resume.
4. **Proposed ledger, pending verification.** Use a versioned profile set of unit IDs and semantic revisions independent of sessions, slots, gallery and preferences. Start empty on legacy installs. Never backfill from old saves or history. Migrate only explicitly reviewed equivalent units. Test in a disposable profile path under the existing runtime storage boundary. Write a temporary sibling, read it back, replace atomically and keep the last valid revision. Preserve corrupt or future files without overwriting them. Exercise interrupted writes, new game, slot rollback, language change, in-game load and cold restart. A missing or untrusted record yields no credit.
5. **Before enabling Skip.** As a candidate rule, sample prior credit before reveal and commit only after the active segment fully displays and is left through ordinary manual or Auto progression. Exclude previews, history, restoration, cancelled reveals and forced unread Skip. Test that completion cannot authorize its own skip. With Skip Unread off, unknown or incomplete credit stops Skip before force-completion or any automatic advance. With it on, unread dialogue is allowed. Neither setting bypasses manual choice or text submission. Validate the initial immediate prompt, normal and quick Skip waits and delayed callbacks against the same live segment. Keep resume-after-choice independent. Verify missing preferences and all four stored combinations in both scenes and after restart per the [P3 handoff](ArchitectureMigration.md#p3-handoff-for-the-next-thread-2026-12-25-utc). Leave saved choices intact.

## Live conversation provenance at `b211033` (2026-12-25 UTC)

**Runtime boundary.** [New Game](<../../Assets/_Main/Scripts/Core/VN System/VNManager.cs>) and [Load](../../Assets/_Main/Scripts/Core/Conmmands/Database/Extensions/CMD_DatabaseExtension_General.cs) now ask [FileManager](../../Assets/_Main/Scripts/Core/IO/FileManager.cs) for a conversation. Both use the same localized asset selection and line reader as before. The loader verifies the Resources key against the selected object, including the starting reference. The locale is captured at selection. The version is the uppercase SHA-256 of the exact imported TextAsset bytes. A different checkout line ending can change this version. The offline fixture normalizes CRLF for portability and its digests must never authorize live bindings.

[DialogueOrigin](../../Assets/_Main/Scripts/Core/Dialogue/Managers/DialogueOrigin.cs) retains the document and branch path in memory. Each child records actual parent indices while extracting its lines, the choice index or condition arm, the header and the observed parent resume line if in range. Choice indices are zero-based. Source lines and segments are one-based. The source snapshot guards against changes through `GetLines()`. [ConversationManager](../../Assets/_Main/Scripts/Core/Dialogue/Managers/ConversationManager.cs) owns advancement. `PendingSegment` identifies the upcoming segment during its signal wait. `CurrentSegment` takes over before substitution and reveal. Completion of the line, stop, replacement and release clear this observation. Neither field authorizes an advance.

The existing `Conversation.file` and ranges retain their original meaning. Inline saves stay inline. Restored inline and compressed conversations lack verified edition and branch evidence and receive no origin. Unverified references, arbitrary inline text and edited bodies cannot establish a new binding. A source coordinate, even within a verified document, is not a stable read ID.

### Reproduce in a disposable Editor

Start from the P0 exclusions with a fresh product under `P0Isolation`. Copy [OriginContracts.cs](../../Tests/Editor/OriginContracts.cs) into the copy's `Assets/Editor`. Run Unity 6000.3.8f1 with `-batchmode -nographics -noaudio -job-worker-count 2 -projectPath <copy> -executeMethod OriginContracts.Begin -logFile <fresh-log>`. Repeat with `-originEnglish`. Compare ordered `P4route ` rows and inspect `P4time ` separately. The probe selects the locale before Main Menu New Game, uses system prompts and invokes choice buttons. Each chapter transition uses the exact authored final Load command after a test-only wait(0.1). Intervening chapter content is omitted. The nested sample uses a temporary in-memory Resources provider. The baseline probe omitted the new source assertions and reward observer.

| Sample | Before | With provenance | Evidence |
| --- | ---: | ---: | --- |
| zh-Hans | 38/38 | 79/79 | 17 identical route rows including both flower choices and nested true and false paths |
| English | 12/12 | 29/29 | 6 identical route rows. No English Load2 invented |
| Both | 0.500 s | 0.500 s | Yuri line 8 timed append. The paired runs in each language reached Yuri 3.1, 7.1, 8.2, Tsumugi 3.1, Honda 3.1 and Natasha 12.1, then restored Yuri from an inline snapshot |

- The probe compares the actual TMP text with the parsed source and checks the active resource, version, line, part and branch. It verifies the unchanged inline JSON, absent legacy origins and stale source rejection. `P4route` records locale, chapter, row, part, local cursor and depth. Ordered UTF-8 rows joined by LF without a final separator have SHA-256 prefixes `CC99CFCC75E8E12A` and `1DBE3AC583060560` respectively.
- Load2 rewards executed on 13 and 15, with the choice parent resuming at 17. The condition on 18 visited 20 or 24 with parent resume 26. The next visible parent row was 28. The synthetic nested true path visited 9, 19, 23. Its innermost parent overrun had no valid return line. The false path visited 19 and 23. This preserves the previously observed skipped else and inner return.
- **Excluded controls.** Launching the exit as the first operation of a restarted conversation failed twice before the change. The second run reached Tsumugi 5 instead of 3 even with two seconds of settling before the restart. Both logged a destroyed RawImage. The short leading wait lets the caller retain its coroutine handle before Load replaces the queue. The timing association does not establish a cause or a full-route defect. No scheduling or presentation fix was attempted.

**Regression.** In the same isolated copy run BranchContracts (78/78), PanelOwnership (29/29, also 29/29 before), SessionReplacement with `-fixturePage7` on an empty page (22/22) and ReadingSources with the disposable default profile (65/65). Use the entry points and batch flags above with the corresponding class name. Auto measured 3.000, 2.250, 1.501, 1.001 and 0.500 seconds in ascending preference order. Both quick-read paths scheduled 0.5 seconds at multiplier 1. The existing Unity SearchDatabase exception occurred before Play. The offline fixture still passed 37/37. The copy and original matched for all eight scripts and Load2. The original 35 non-meta data files retained the same aggregate SHA-256 (prefix `A0EE32A958ECBAF4`, relative Windows paths in sorted order, a space and uppercase file hash per row, UTF-8 with LF separators). Local probe logs and disposable data are temporary.

**Next slice.** Bind a tiny reviewed manifest to this resource, locale, exact imported version and parser revision. Validate the complete branch and return path and segment span before exposing an immutable semantic key. Use the existing Natasha and Load2 samples, an insertion and a changed version as negative controls. Leave invalid, ambiguous and legacy-only observations unresolved. Only after that, exercise the separate versioned profile and recovery cases [above](#minimum-mapping-and-next-implementation) before authorizing any Skip behavior change.

## Versioned segment map at `484088b` (2026-12-25 UTC)

[DialogueSegmentMap](../../Assets/_Main/Scripts/Core/Dialogue/Managers/DialogueSegmentMap.cs) resolves explicit, locale-scoped units from a verified observation. [The manifest](../../Assets/_Main/Resources/DialogueSegmentMap.txt) is deliberately partial. Only 12 spans are listed. Nothing loads it automatically during gameplay. No save, preference, ledger or advancement change.

| Resource | Mapped one-based line.segment | Left unresolved |
| --- | --- | --- |
| Yuri, each language | 3.1, 7.1, 8.2 | Other segments including the first part of 8 |
| Natasha, zh-Hans | 360.1, 361.1 | Split narration at 27, pause at 64 and all other spans |
| Natasha, English | 356.1, 357.1 | 27–28, 64 and all other spans including 360 |
| testing/Load2, zh-Hans | 20.1 via If and 24.1 via Else | Reward operations, comparison, other speech and any English variant |

### Authoring and failure behavior

1. Edit only the separate UTF-8 manifest. Run **金鱼综合征/校验对白片段映射** in the Unity Editor. [The validator](../../Assets/_Testing/Scripts/Editor/DialogueMapValidation.cs) reports the first invalid manifest row or the number of validated spans. No generation, rewriting or Play is required. Confirm the route in a disposable playthrough and review the meaning separately.
2. Keep `goldfish-segments|1|dialogue-1` as the format and parser contract. Bump the parser revision with incompatible segment rules. Each document header contains the exact Resources key, locale and uppercase SHA-256 of imported bytes separated by pipes. Even a line-ending change can invalidate a version. Recheck every binding in that document before replacing a digest.
3. Each entry contains physical line, segment, root-to-leaf path and comma-separated units. Use `root` or slash-separated frames such as `Choice0@1>12/If@4>8`. Each frame records the observed arm, header row and first resumed parent row. Choice indices start at zero. The initial subset accepts standalone quoted speech, with a single pair of quotes and nonempty mapped parts. Use canonical positive integers. Blank and comment lines beginning with # are ignored after the header.
4. Use stable local keys such as `natasha/room/seat@1`. Each slash-separated component starts with a lowercase ASCII letter and may also contain digits and hyphens. Include at least chapter, node and unit. Keep a key for a verified move. Increment its semantic revision or mint new keys if the meaning changes. Never reuse a retired key. The resolver prefixes the locale, so equal spellings do not grant translation credit. No approved cross-language aliases exist.
5. A segment can cover several explicit units. A future ledger must require all of them. A reviewed split may retain previously recorded constituent units individually. If the old unit was indivisible, leave new parts unread until an explicit migration is reviewed. Never copy a single old ID onto both parts. Equal text alone grants nothing.

Use `TryCreate` with the imported manifest text and `Resources.Load<TextAsset>`. It rejects the entire candidate on an invalid header, stale edition, missing asset, unsupported span, repeated document, conflicting location or duplicate unit in one locale. Keep the result outside the per-frame loop. Call `Resolve(manager.conversation, manager.CurrentSegment)` at a segment boundary. The current conversation, edition, physical span and complete observed branch path must match. A null result supplies no read evidence. The static validator checks path syntax and bounds. Only execution checks actual arm and return equality. A successful lookup says nothing about completed reading, prompt ownership or permission to advance.

### Evidence and next work

- Run `pwsh -NoProfile -NonInteractive -File Tests/SegmentIdentity.ps1` on a matching checkout. The original 37 checks and [30 new checks](../../Tests/SegmentMapContracts.cs) passed against in-memory copies. The latter compile the production resolver with a minimal TextAsset adapter. They cover malformed and stale maps, identical speech, wrong locale, conflicting units, an edited live body, review after insertion, and positive and negative nested paths. The initial offline harness used the wrong SegmentSource arity. Only the test call was corrected.
- Use the [disposable OriginContracts procedure](#reproduce-in-a-disposable-editor) with the current test. Chinese passed 123/123 and English 54/54. Both invoked the actual Editor menu and resolved the listed local keys. The four additional Natasha checkpoints per language included unmapped 27 and the offset pair. Removing just these four checkpoints leaves the previous 17 and 6 route rows with identical digests. The timed append remained 0.500 seconds. The original Chinese control passed 79/79 before this change.
- The Chinese probe replaced only a synthetic in-memory resource. It verified a combined binding, an identical unmapped second line, rejection of a changed edition, no credit at an inserted line and explicit reassignment of two existing units to two separate parts. Legacy restore and the existing nested overrun yielded no binding. BranchContracts passed 78/78 and SessionReplacement passed 22/22 on disposable page 7. The existing SearchDatabase exception recurred before Play. No standalone or full-route acceptance.
- **Follow-up completed below.** Implement a versioned set of locale-scoped unit keys with an injectable disposable profile path, independent of scene, slot and settings. Verify idempotent updates, all-unit membership, missing legacy data, explicit revision migration, interrupted atomic replacement, preservation of corrupt and future files, slot rollback and a cold process restart. Use synthetic completion events. Keep unknown observations unread. Actual completion rules, translated credit and any change to Skip still require separate verification.

## Profile read ledger at `878660a` (2026-12-26 UTC)

[ReadLedger](../../Assets/_Main/Scripts/Core/IO/ReadLedger.cs) is opt-in. No production caller creates it or marks a live passage. There is no change to advancement, settings, history, save schema, gallery or the twelve-entry segment manifest. Those twelve bindings are a proof of resolution. The rest of the story remains unmapped and Skip-unread acceptance is open.

### Storage contract

- Give one profile owner the validated map and one ledger. The default root is `FilePaths.runtimePath`. The relative path is `Profile/read-ledger.dat` under `Assets/Appdata/` in Editor and `Application.persistentDataPath/appdata/` in a player. The second constructor accepts a disposable runtime root. Keep Editor profile data and its generated metadata out of commits.
- `HasRead` requires every unit of the resolved segment. `TryMark` returns true on a complete durable update or an already present set. Repeated marks do no I/O. A missing map, disputed source, stale observation, legacy inline queue or unlisted segment never grants credit. Reopen on map changes. Preserve unrelated keys across editions. A reviewed regrouping can retain the same units. A new semantic revision starts unread. No translation aliases, positional migration or reconstruction from slots or history.
- Version 1 is canonical ASCII with LF terminators and no BOM. First line `goldfish-read|1`, then zero or more unique locale-prefixed map units in ordinal order, then `sha256|` and 64 uppercase hex digits on one line. Hash all preceding bytes including LF. This detects accidental changes. It provides no authentication. Reject oversized files or updates above 16 MiB without eviction.
- A missing primary with no backup starts empty without creating a file. Malformed, inaccessible and unsupported files block marks and report no reads. A lone backup also blocks writes. Preserve originals and validate a copy of a known good backup in a separate root before considering explicit recovery. Never merge an unsupported format. There is no automatic recovery, migration or schema downgrade.
- Stage beside the primary with a unique name, flush and compare bytes, verify the opened snapshot is still current, then move into an empty path or replace with `.bak` holding the previous revision. A damaged or unsupported backup blocks replacement. Publish in memory only after commit. On failure check the return value and retry or reopen. Ignore abandoned stages and only remove the current writer's own failed stage. This is a single-writer snapshot. No live file watcher, concurrent writer protocol or physical power-loss guarantee.

### Reproduction and evidence

1. Use the [disposable Editor setup](#reproduce-in-a-disposable-editor) with a fresh `P0Isolation` product whose name starts with `P4Ledger`. Exclude Appdata and gameData. Copy [ProfileLifetime](../../Tests/Editor/ProfileLifetime.cs) into the copy's `Assets/Editor`. Run `-executeMethod ProfileLifetime.Begin -fixturePage7` to seed preferences, gallery and slot 49. This pre-change control passed 93/93.
2. With [ReadLedgerContracts](../../Tests/Editor/ReadLedgerContracts.cs) in the disposable Editor folder, run `-executeMethod ReadLedgerContracts.Begin` and wait for exit. Keep the project, its data and `Logs/ReadLedgerChecks`. Start a new Unity process with the same method and `-ledgerCold`. Use separate batch logs outside the copy and omit `-quit` during Play Mode checks. Discard only the disposable project after verification.
3. Unity 6000.3.8f1 on Windows, hidden Editor Play Mode. Writer PID 46972 passed 45/45. Detached samples used the imported map with both locales and separate synthetic split and revision maps. Actual menu load buttons restored encrypted slots 65, 66 and 65 again. Both fixtures predated the marks and used different names at the same opening. Neither legacy queue supplied provenance. Two Chinese units survived rollback, the matching English unit remained unread. Slot 49, 65 and 66 bytes, preferences and gallery matched the pre-mark hashes.
4. Cold PID 47800 passed 11/11, verifying before and after loading 65. The primary SHA-256 was `891F1C05D0027AFF9AC5A339D164E17FBF5C01B7FEFA55CB088F97A283528E48` in both processes. The backup held only the first unit. Independent disk roots exercised a blocked directory, exclusive lock, failed stage cleanup, retry, stale writer, abandoned stage, backup rotation and explicit recovery to a clean root. Bad checksum, empty, truncated, duplicate, unordered, invalid-key, unknown and future payloads were preserved. No forced termination or power-cut test.
5. ProfileLifetime cold passed 9/9, SessionReplacement 22/22 and SessionIsolation 51/51. Offline identity and map checks passed 37/37 and 30/30. The baseline SearchDatabase exception recurred before Play. No foreground or standalone run.

### Original recording investigation (completed below)

Trace the current segment after `BuildDialogue` returns in `ConversationManager.BuildLineSegments`, and compare this with the next accepted advance. Observe natural completion, forced reveal, timed append, Auto, quick-read, choice, input, history, interruption and session replacement. Record cancellation and owner changes before deciding which event can commit a read. Do not mark live progress yet. Expand reviewed story coverage separately and verify the Skip gate independently against the [approved policy](ArchitectureMigration.md#p3-handoff-for-the-next-thread-2026-12-25-utc).

## Recording completed speech at `47f57fb` (2026-12-26 UTC)

This supersedes the opt-in-only status above. The existing prompt event still owns advancement. The ledger is a side effect of consuming a qualified advance. It does not supply a Skip decision.

### Recording contract

- [DialogueSystem](../../Assets/_Main/Scripts/Core/Dialogue/DialogueSystem.cs) attributes an accepted manual confirm or an ordinary Auto dispatch only for the duration of that event. [AutoReader](../../Assets/_Main/Scripts/Core/Dialogue/AutoReader.cs) carries the presentation number captured by its ordinary timer. An old timer can still signal the legacy route, but it cannot give a replacement credit. Skip force-completion disqualifies the current presentation even if Skip later turns off.
- [ConversationManager](../../Assets/_Main/Scripts/Core/Dialogue/Managers/ConversationManager.cs) accepts credit only for a fresh signal during the actual advance wait. At consumption the manager still has to own the observed source, prompts must be enabled, reading must be unpaused and the dialogue canvases and typewriter must show complete nonempty target text. The resolver checks the current body, edition, locale, physical source and full branch route. The first eligible advance opens the profile ledger. Failed writes grant nothing and do not hold up play.
- A reveal request, completion of typing alone, an unconfirmed timed transition, generic system signal, fast Skip, panel response, history navigation, unknown origin or cancelled wait supplies no credit. Stop, replacement, release and new presentations invalidate pending attribution. A separate deliberate confirm after manual reveal can count. A prompt accepted and then cancelled before consumption cannot.
- The authored `next()` command starts quick reading on the **following** speech. Its system signal is uncredited. There is no assumed equivalence between that timer and ordinary Auto. A distinct manual takeover still requires an accepted advance. Leave other build methods and automatic-only transitions uncredited pending evidence. No changes to legacy prompt timing, speed, menu ownership, settings, manual choices or input submission.

### Isolated verification

Use the [disposable setup](#reproduce-in-a-disposable-editor) with a new `P0Isolation` product beginning with `P4Mark`. Exclude both data directories. Put [ReadCompletion](../../Tests/Editor/ReadCompletion.cs) in the copy's `Assets/Editor`. Start a new hidden Unity 6000.3.8f1 batch process for each step with a distinct log and `-executeMethod ReadCompletion.Begin`. Omit `-quit`. Use disposable slots 73 and 74 only.

1. Run with `-markControl` on the unmodified runtime at `47f57fb`. Expect no ledger. Then use the implementation with no extra flag. Each route passed 47/47. The live test supplies a thirteenth binding in memory only, for the Chinese Yuri line 30 targeted by `next()`. The file on disk is unchanged.
2. The nine `P4Trace` rows (UTF-8, LF joined) matched SHA-256 `7B8FFA97442E10ACB7A691D8106785C7ED44EEA33BFA4533FB4AD956FE3E14D0`. These compare displayed text, cursor and segment. Control and final measured 0.500 and 0.501 seconds for the timed append, 1.502 and 1.501 seconds for ordinary Auto. Existing 0.12 second tolerance.
3. Fast Skip during typing, history back and forward, replacing the target during Auto delay, immediate load after confirm, legacy queue advance and partial or completed reveal alone created no file. Manual reveal then confirm, natural typing then confirm, Auto after the timed append and an explicitly confirmed Load2 branch narration produced exactly four local keys. No credit for unmapped speech, the scripted quick target, returning from the branch, panel submission or going Home during typing. The choice and input panels both required manual action.
4. Keep the profile and run again with `-ledgerCold`. Writer PID 46292 and cold PID 42524 used the same ledger SHA-256 `DB8D8F615152EDDD6F8DA31D99DB743FFF2A3086091BAB09F45BF8945C290396`. Cold passed 8/8, including the encrypted slot 74 load. The shipped map and reopened ledger returned no credit for the inline queue. Reloading the same speech via the verified Yuri resource returned the existing credit.
5. OriginContracts passed 123/123 Chinese and 54/54 English. All 21 Chinese route rows matched the control. ReadingSources passed 65/65, PanelOwnership 29/29, SkipOwnership 11/11 and HistoryOwnership 21/21. Offline identity and map checks passed 37/37 and 30/30. The baseline SearchDatabase exception and TestDialogueFile warning recurred. No foreground or standalone run.

### Required later Skip acceptance case (unverified)

Historical plan. See the [implemented Skip checks](#skip-unread-at-b92cea0-2026-12-26-utc) for results.

The live marking route uses Yuri 8 with a timed `{wa 0.5}` append and only its second part mapped. OriginContracts resolves two `{a}` parts via generic signals without marking them. Neither verifies mixed read status within a line. The manual A signal waits for confirmation without clearing history. C waits and clears. WA delays and clears. WC delays without clearing. Do not use a history clear or the line cursor as evidence of a completed part.

1. Use a disposable resource containing `narrator "A{a}B"` with separately versioned, verified units for parts 1 and 2. Follow it with a manual choice and a text input, exercising both panels. Run separately per locale. Start empty, fully present A and deliberately confirm it. At the unchanged physical row, verify only A persisted, then interrupt B and reopen the profile.
2. With Skip-unread OFF, replay A under Skip. Stop on B with A intact and B readable. No queued fast prompt may consume B. Neither starting nor revealing B grants credit. A fresh deliberate advance after full display can mark B. Both panels must wait for explicit submission.
3. Restore the A-only fixture. With Skip-unread ON, fast traversal can pass B without marking it. Choice and input still need explicit submissions. Check the other locale remains unread and exercise resume-after-choice independently. Compare current and pending part IDs, the visible text and disk set at each boundary.

### Coverage handoff

Only **12** entries ship, ten across the eight main chapter files and two Chinese Load2 outcomes. Skip-unread remains open. A read-only inventory of the four chapter pairs used the v1 standalone speech predicate on each parsed part between the first and last quote. A possible confirmation point was counted for a final part or one followed by an A or C signal. These counts describe syntax only. They do not prove execution, branch ownership, translation equivalence or read eligibility.

| Chapter | Candidate parts zh-Hans / en | Possible confirmation points zh-Hans / en |
| --- | --- | --- |
| Yuri | 267 / 222 | 169 / 162 |
| Tsumugi | 102 / 99 | 89 / 89 |
| Honda | 142 / 138 | 131 / 130 |
| Natasha | 194 / 192 | 161 / 160 |

Next, produce a per-locale inventory starting with both Yuri resources. Retain the reviewed keys, assign independent explicit units for newly verified spans and compare manifest coverage with actual route traces and missing or rejected parts. Report automatic-only transitions, empty trailing signals, command mixtures, repeated text and unresolved routes separately. Keep version mismatch and old queues unknown. Repeat per chapter, reviewing Natasha splits and offsets separately. No positional or text-based translation credit. Defer the Skip gate to a separate change.

## Yuri coverage at `15d01dc` (2026-12-26 UTC)

The [manifest](../../Assets/_Main/Resources/DialogueSegmentMap.txt) preserves all twelve existing assignments. It adds 323 explicit local keys and now has 335 entries. Yuri has 329 of these. Natasha still has four, Chinese Load2 two. Tsumugi and Honda are unmapped. No Skip policy switch, script edits, runtime code or player preference changes.

### Inventory and exclusions

| Pinned Yuri edition | zh-Hans | en |
| --- | ---: | ---: |
| Physical rows (excluding a trailing newline) | 459 | 461 |
| Blank / command rows | 99 / 188 | 100 / 189 |
| Dialogue rows | 172 | 172 |
| Parsed nonempty parts | 267 | 223 |
| Nonempty parts before an S / WA automatic transition | 49 / 49 | 24 / 36 |
| Nonempty parts at a confirmation boundary | 169 | 163 |
| Authored quick target at line 30 | 1 | 1 |
| Unsupported extra quote at line 257 | 0 | 1 |
| Mapped / supported independent confirmations | 168 / 168 | 161 / 161 |
| Mapped / all nonempty parts | 168 / 267 | 161 / 223 |
| Empty parts outside that denominator, including empty final parts | 12 (3 final) | 56 (9 final) |

The parser returns English 257 as speech despite an extra closing quote. This explains the one additional candidate beyond the earlier standalone-quote estimate. Leave it unbound. Line 29 starts `next()` for line 30. Reserve the latter for a separate quick-read decision even though deliberate manual takeover is possible. Do not transfer a final wait on an empty speed reset to a previous nonempty part. Unlisted and changed sources remain unknown.

The [inventory](../../Tests/ChapterCoverage.cs) calls the production parser, validates the complete manifest and resolves every candidate on the matching source. The following signal determines the current part's wait. A and C require confirmation of the current part before appending or clearing. S, WA and WC supply no such confirmation. Only the last part receives the line-end wait. Neither Yuri edition has a manual A or C boundary, choice, input or conditional route. This allocator accepts only pinned linear editions and rejects logical lines. Load2 and the nested test remain separate route checks. Never use a root fallback for unknown branches.

### Reproduce without editing assets

Run in a fresh PowerShell 7.4+ process from the checkout. No live game data is needed.

- `pwsh -NoProfile -NonInteractive -File Tests/SegmentIdentity.ps1` verifies both editions and the existing identity and map fixtures. A missing, unexpected or reused assignment, changed version, changed ID or failed insertion or split challenge fails the run.
- Add `-YuriInventory` for deterministic CSV on stdout. Rows include locale, one-based physical row, part, starting signal, confirmation boundary, disposition and resolved locale-scoped unit. Part zero identifies blank and command rows. The key is empty for every exclusion.
- Add `-ProposeYuri` alone to print the initial proposal on stdout. It accepts only the exact twelve-entry seed or the identical expanded result. A one-time allocator uses separate opaque token pools per resource and locale. The runtime reads the persisted assignments. No ID is computed from the live cursor, text or another language. Never pipe the output to the input asset. Future edits require review of the source pins and affected bindings. Preserve reviewed units, explicitly version semantic changes and reject stale or uncertain matches.

### Unity sampling

Use the [disposable setup](#reproduce-in-a-disposable-editor) with a fresh product beginning with `P4Mark`. Use the current [OriginContracts](../../Tests/Editor/OriginContracts.cs) in a new hidden Editor process per locale. Run [ReadCompletion](../../Tests/Editor/ReadCompletion.cs) normally and again with `-ledgerCold` on the same disposable data. Do not run these in a working player profile.

- Offline CSV reproduced 1,134 records plus a header twice with SHA-256 `87FC625F44EBE581F32DBB63A7DFEB85DD60888392037647B874328A299C06BB` (UTF-8 with LF). Replaying the proposal matched the final asset byte for byte. Removing only the new assignments reproduced the original seed. Both editions rejected inserted and split source variants.
- The Chinese control passed 123/123. All 21 original Chinese route observations matched. Both languages sampled the opening and eight further checkpoints directly on the live resource. Lines 19 and 21 display identical answers under distinct keys. Line 110 resolves part 2 in Chinese and part 1 in English. Line 257 resolves only in Chinese. Lines 16 and 30 intentionally yield no unit. Both timed appends measured 0.500 seconds. Existing Load2 arms, branch returns, nested occurrences and the edited synthetic fixture passed. These samples do not constitute uninterrupted chapter playthroughs.
- In the Chinese marking run the isolated map includes three temporary bindings, one quick target and the two parts of `narrator "A{a}B"`. A deliberate confirm on A appended B on the same row, displayed AB and left the history count unchanged. The ledger went from six to seven keys, adding only A. Interrupting B left B unread. The following input remained closed. Writer PID 50988 and cold PID 44848 preserved ledger SHA-256 `DD9CAF69E33F3C29F7CD09A60D9B8FC013720AEC561A451A5E4D156EC7A10817`. Separate choice and input steps required manual submission. This covers the marking prerequisite only. The two Skip settings still require their own replay tests.
- The first disposable import exposed CS0165 in the extended test, followed by a failed fixture lookup before the temporary provider was installed. Both were fixed in the test by registering the provider before validation inside the cleanup scope. The existing Unity SearchDatabase exception also appeared on the baseline. No player build or foreground interaction.

Isolated Unity Editor checks passed 156/156 Chinese, 87/87 English, 51/51 completion and 8/8 cold load. Offline checks passed 37/37 and 30/30. No production script or runtime changes.

### Next chapter

Start with Tsumugi in both locales. Inventory the exact parser output including empty tails and mixed commands. Require explicit review of any branch frames before allocating units. Reuse all accepted assignments and append a separate edition-specific proposal for new spans. Validate repeated speech, authored timers, exclusions and the chapter return in the disposable Editor. Continue with Honda, then reconcile Natasha's split and displaced passages per locale. Keep the [mixed-read append gate](#required-later-skip-acceptance-case-unverified) separate.

## Tsumugi and Honda coverage at `a24c5e4` (2026-12-26 UTC)

The [manifest](../../Assets/_Main/Resources/DialogueSegmentMap.txt) keeps the original 335 bindings as an unchanged prefix and adds four pinned editions, for 774 total. The two chapters have no authored choice, input, condition, manual A or C signal, or `next()` command. Their confirmation points are line-end waits. S and WA transitions have no independent confirmation. Do not transfer a wait on an empty final part to the preceding speech.

| Edition | Spoken rows | Nonempty parts | Before S / WA | Nonempty confirmation candidates | Mapped / eligible | Empty parts (final) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Tsumugi zh-Hans | 96 | 102 | 10 / 3 | 89 | 89 / 89 | 17 (7) |
| Tsumugi en | 96 | 100 | 7 / 3 | 90 | 89 / 89 | 19 (6) |
| Honda zh-Hans | 131 | 142 | 7 / 4 | 131 | 131 / 131 | 19 (0) |
| Honda en | 131 | 139 | 5 / 3 | 131 | 130 / 130 | 22 (0) |

Tsumugi English 277 contains internal double quotes around `Hagoromo`. Honda English 8 includes a quotation beginning with `Revive the Honda family`. The legacy parser stops at the first internal closing delimiter. Each truncated fragment reaches a line-end wait and counts as a candidate. Preserve both texts and leave them unknown until a separate authoring review. Their Chinese counterparts have independent local keys. Command-only rows never get units.

### Reproduction and compatibility

- Run `pwsh -NoProfile -NonInteractive -File Tests/SegmentIdentity.ps1` in a fresh PowerShell 7.4+ process. [ChapterCoverage](../../Tests/ChapterCoverage.cs) calls the production parser and resolver on all six pinned editions. It challenges both an insertion and a split at the first eligible speech in each source. The old map must fail validation and a previously opened resolver must reject the changed origin.
- Add `-ChapterInventory` for deterministic CSV by chapter and locale. Each part includes its incoming signal, wait, reason and resolved unit. Part zero denotes a blank or command. Add `-ProposeChapters` alone to replay the one-time allocation on the exact 335-entry seed or its approved expansion. The tool prints to stdout only. Preserve the manifest as the identity authority. Do not regenerate IDs on edits. The previous Yuri-only inventory and replay switches remain supported.
- In the [disposable Editor setup](#reproduce-in-a-disposable-editor), put [OriginContracts](../../Tests/Editor/OriginContracts.cs) in the copy's Editor folder. Start a fresh profile and run `-executeMethod OriginContracts.Begin -chapterRead` for Chinese. Keep the same profile, add `-originEnglish` and use a fresh process and log for English. The switch exercises manual confirmation and requires unused entry units for that locale. Omit it to run the route checks without crediting chapter entries.

The six-edition inventory reproduced 2,646 records plus the CSV header twice (SHA-256 `3F3CA2656C703232BC258942C71584F579F6B0FF7CE9DF69354092003D295639`, UTF-8 and LF). The two proposals from the seed and replay on the expanded file matched SHA-256 `37467E852B5587D85849221B9F1FB1E466B93D2D03B0B4DBACAC37D7804F2B0A`. The previously recorded Yuri CSV digest also matched. Any changed source, seed or unreviewed assignment requires explicit review.

The probes entered through Main Menu and used the previous chapter's authored Load command. Each entry finished typing at row 3 without credit. A manual confirm advanced through the intervening command to row 5, leaving row 5 unread. The shared disposable ledger contained only the four distinct entry keys after both processes. The English checks reproduced both truncated lines with no binding. On Tsumugi 24 the Chinese closing punctuation remains a mapped final part, while the empty English speed reset is unbound. On Honda 72 and 334 identical pauses resolved to distinct units in each language. In Chinese, the two Load2 outcomes at rows 20 and 24 returned to row 28. The nested fixture returned through depths 4, 2 and 1. Uninterrupted chapter playthroughs remain unverified.

Isolated Unity 6000.3.8f1 batch Play Mode passed 156/156 Chinese control checks, 189/189 expanded Chinese checks and 122/122 expanded English checks. All 29 original Chinese route checkpoints matched, including the cursor and depth. All processes exited 0. The same Unity SearchDatabase ArgumentOutOfRangeException appeared before Play in the control and both expanded runs. Offline identity and map checks passed 37/37 and 30/30. No standalone or foreground test ran.

### Remaining coverage

Inventory both Natasha resources independently. Preserve the four reviewed room keys, challenge the 27 versus 27–28 split, timed differences around 64, and the 360–361 versus 356–357 displacement. Report unsupported quotes and commands without repairing them. For Chinese Load2 retain both existing outcomes, exercise both choice arms and the condition returns, and validate any new unit against its actual ancestry. Never assign a root key to a nested line or invent an English resource. Preserve the separate [Skip acceptance case](#required-later-skip-acceptance-case-unverified).

## Natasha and Load2 coverage at `589eb25` (2026-12-26 UTC)

The [manifest](../../Assets/_Main/Resources/DialogueSegmentMap.txt) adds 317 main-route and 26 sample bindings. Removing those two allocation pools reproduces all 774 prior entries exactly, including four locale-qualified room keys and both flower results. The new total is 1,117. No authored text, preference, ledger rule or advancement code changed.

### Coverage boundary

Main Menu and Game Scene are the enabled scenes. The [visual novel configuration](<../../Assets/_Main/Configuration/Visual Novel Configuration.asset>) selects Yuri through its StartingFile GUID. VNManager, FileManager and the registered Load handler select the localized text. Both authored chains go from Yuri to Tsumugi to Honda to Natasha, then Mainsecene(). The 36 text resources under Dialogue Files include these eight, the Chinese testing/Load2 sample, and 27 other files outside this route. A GUID scan of tracked scenes, prefabs and assets also found FlowChartChoice pointing at Yuri and the disabled Game Scene TestDialogueFile component pointing at Natasha. Neither supplies an additional production entry. Legacy slot references and dynamically supplied conversations may still lack verified origins.

| Resource | Nonempty parts | Independent nonempty waits | Mapped / eligible | Before S / WA / WC | Empty |
| --- | ---: | ---: | ---: | ---: | ---: |
| Yuri zh-Hans | 267 | 168 | 168 / 168 | 49 / 49 / 0 | 12 |
| Yuri en | 223 | 162 | 161 / 161 | 24 / 36 / 0 | 56 |
| Tsumugi zh-Hans | 102 | 89 | 89 / 89 | 10 / 3 / 0 | 17 |
| Tsumugi en | 100 | 90 | 89 / 89 | 7 / 3 / 0 | 19 |
| Honda zh-Hans | 142 | 131 | 131 / 131 | 7 / 4 / 0 | 19 |
| Honda en | 139 | 131 | 130 / 130 | 5 / 3 / 0 | 22 |
| Natasha zh-Hans | 194 | 161 | 161 / 161 | 3 / 29 / 1 | 37 |
| Natasha en | 194 | 162 | 160 / 160 | 3 / 28 / 1 | 39 |
| Main route | 1,361 | 1,094 | 1,089 / 1,089 | 108 / 155 / 2 | 221 |
| Load2 zh-Hans, separate | 35 | 35 | 28 / 28 | 0 / 0 / 0 | 0 |

The parser produces 1,086 nonempty line ends plus ten manual append waits. Two line ends at Yuri 30 are targets of scripted quick reading, leaving 1,094 independent waits. Five English waits stay unknown. Internal quotes truncate Yuri 257, Tsumugi 277 and Honda 8. Natasha 27 and 28 each lack a matching delimiter, so the parser displays two raw fragments. Chinese 27 is one verified unit. All 265 nonempty automatic transitions, 221 empty parts and two quick targets have no binding. No cross-language credit.

Natasha has five manual append waits per language. At row 64 only part 6 in Chinese and part 7 in English are eligible. Timed prefixes have no independent confirmation. The room pair stays at 360 and 361 in Chinese and 356 and 357 in English. The later mapped English 360 is a different utterance.

### Branch sample

The [offline route checks](../../Tests/RouteCoverage.cs) apply only to this pinned sample. Exclude 26 blanks, ten assignments, one choice, two options, twelve conditions and 62 structural lines. Of 35 displayed candidates, the five unquoted headings (28, 83, 102, 115, 125) and the escaped quotation at 146 fall outside the resolver's standalone quote contract. The false arm at 71 has no verified execution with finite stable operands for `numberThree <= numberThree`. It stays unknown. The remaining five root and 23 conditional units require the verified resource, edition, locale, row, part and route. Conditional rows fail at root, under the wrong arm or with the wrong return.

The Editor probe exercises both actual choice buttons and verifies the assignments at 13 and 15, the return at 17 and the independent condition at 18. Its results at 20 and 24 return to 26, then the heading at 28. The sample omits initial values for later comparison exercises. Two explicitly seeded states cover both reachable paths, including changing the boolean inputs between AND, OR and negation. These inputs exist only in the probe. The existing nested fixture still misses the inner return and false arm. No production mapping is inferred from that synthetic case. Its observed positive path returns through depths 4, 2 and 1. A separate two-arm fixture resolves identical speech to distinct local keys and checks both returns without extending the shipped map.

### Reproduce and verify

Run `pwsh -NoProfile -NonInteractive -File Tests/SegmentIdentity.ps1` in a fresh PowerShell 7.4+ process. Use one switch at a time for stdout. `-ChapterInventory` now reports route evidence for all nine resources. Two runs produced 3,921 records plus the header, SHA-256 `DEDE5D8624ED3F8180FDD14C9C611FBB030B1141179D7C4F792F53B173513E7E` with UTF-8 and LF. The Yuri-only CSV digest still matches.

Two `-ProposeChapters` runs from the 774-entry seed and a replay on the expanded manifest matched SHA-256 `BBED03461D303B480A5B6A48C504ABD5332A369A9484AFA77B09F8C7E1041D6E`. The tool only prints the approved allocation. The default suite rejects changed or missing keys, changed room IDs and altered editions. Inserting a line or splitting speech in each of the nine sources invalidates both map creation and lookup against the changed origin. Review edits explicitly. Preserve old IDs only on verified continuity.

Use the [disposable Editor setup](#reproduce-in-a-disposable-editor) and [OriginContracts](../../Tests/Editor/OriginContracts.cs). With fresh chapter keys, start separate batch processes using `-executeMethod OriginContracts.Begin -routeRead`, then add `-originEnglish` for English. Keep this isolated profile. Replace both flags with `-routeReplay` for Chinese cold replay. An initial test compilation exposed a local name collision. Renaming the test variable fixed it before Play.

The probe starts at Main Menu, uses authored chapter exits and seeks to selected lines. It checks the independent room keys and the five Chinese versus six English 0.8 second waits. At Chinese 35 and English 36, the first of three parts finishes naturally. A manual confirm advances to the second part, and a system prompt advances to the third. Replaying the same line finds only the first part read. Both Load2 choices recorded their own outcomes after manual confirmation. The remaining comparison exercises used system prompts. All 28 mapped sample keys resolved in Play. Cold replay matched all 85 Chinese route rows and left the four-key ledger byte-identical (file SHA-256 `28AE8835FC78713AD6D74F835EDBE2B3C8AB84BC2E750A2640305EBA3DFE433E`). This verifies recording and replay only. Mixed-read Skip is still unimplemented.

Isolated Unity 6000.3.8f1 batch Play Mode passed 177/177 Chinese control, 468/468 Chinese, 164/164 English and 468/468 Chinese cold replay. Offline identity and map checks passed 37/37 and 30/30. All 34 original Chinese route rows matched. The baseline SearchDatabase exception recurred before Play. No foreground, standalone or full playthrough check ran.

### Next bounded Skip check

Historical plan. See the [implemented Skip checks](#skip-unread-at-b92cea0-2026-12-26-utc) for results.

- Inspect both scenes' actual toggle bindings and localized wording, especially `StopSkipBeforeChoice`. Restore both existing preferences without emitting change events. Set each from its own verified control value once. Exercise missing config and all four saved combinations in both scenes and across restart. Preserve both false defaults and existing true values.
- Preflight the active presentation before `AutoReader.AutoRead` dispatches its initial prompt or forces reveal. Recheck on each new part, before fast completion and again after any delay. Tie pending advancement to the same presentation. With Skip Unread off, stop on unknown or unread speech and leave normal reveal and manual confirmation intact. Test stopping at the second part of the real Natasha append and the [mixed-read fixture](#required-later-skip-acceptance-case-unverified). Keep ordinary Auto and scripted quick reading independent.
- With Skip Unread on, fast passage still grants no credit. Both modes must yield to manual choice and text submission. Respect the separate continuation flag only after a deliberate answer, then recheck the branch entry before any fast prompt. Test read, unread and unknown entries, repeated input, reload and both locales. Keep P3 and P4 open.

## Skip Unread at `b92cea0` (2026-12-26 UTC)

### Runtime and settings

[ConversationManager](../../Assets/_Main/Scripts/Core/Dialogue/Managers/ConversationManager.cs) distinguishes speech in progress from a gap between presentations. Legacy or unmapped speech can be visible without a verified source. A missing map, unsupported edition, unknown branch or unavailable ledger supplies no credit. Skip and recording share the same lazily opened profile ledger. No save migration or preference reset occurs.

[AutoReader](../../Assets/_Main/Scripts/Core/Dialogue/AutoReader.cs) checks the active presentation before the initial prompt or force-completion. Each subsequent fast pass captures the presentation number. It rechecks the number and preference after the 0.05 second delay, discards expired work and dispatches a non-crediting prompt only at a live advance wait. A command can be hurried only while its operation is pending, so a delayed command prompt cannot spill into speech. Changing modes cancels the old coroutine. Only a successfully prepared replacement slot cancels pending Skip. Menu, history, focus and panel ownership remain with the existing input routes.

With Skip Unread off, only verified read speech may be accelerated. An unknown automatic prefix or empty speed reset cannot borrow the next or previous unit. Normal authored progression can still run. On permits fast passage without credit. A choice or text request always waits for a manual submission. The existing choice handler cancels active Skip after a selection when continuation is false. True keeps it active subject to the next presentation check. It never starts Skip. Normal Auto retains its own curve. Scripted `next()` keeps its one-shot schedule when unread skipping is off, including when reached from read speech. Fast one-shot completion remains uncredited.

The two localized entries in the UI string table use keys 1531639840768 (skip unread) and 1646337277952 (stop before an option). The latter label also mentions Auto. The existing preference and choice handler control Skip continuation only. Ordinary Auto behavior is unchanged. [ConfigMenu](../../Assets/_Main/Scripts/Core/Menus/Pages/ConfigMenu.cs) subscribes once to the two runtime value events and unsubscribes on destruction. [VN_Configuration.Load](<../../Assets/_Main/Scripts/Core/VN System/Data Containers/VN_Configuration.cs>) restores via `SetIsOnWithoutNotify`. Existing public button callbacks and field names remain available.

| Stored skip unread / continue | Skip unread checked | Stop before option checked | After manual choice while skipping |
| --- | --- | --- | --- |
| 00 (also missing config) | No | Yes | Manual |
| 01 | No | No | Continue only through verified read speech |
| 10 | Yes | Yes | Manual |
| 11 | Yes | No | May continue through unread speech |

### Isolated reproduction

Use the [disposable Editor procedure](#reproduce-in-a-disposable-editor) with a unique product beginning with `P4Mark`. Exclude real Appdata, gameData and their sidecars. Copy [SkipPolicy.cs](../../Tests/Editor/SkipPolicy.cs) into the copy's Assets/Editor. Use a new empty test profile. Run a separate hidden 6000.3.8f1 batch process for each row with `-executeMethod SkipPolicy.Begin`, keeping test data between rows. The probe changes only isolated settings and progress.

| Arguments | Startup | Saved | Checks |
| --- | --- | --- | ---: |
| `-prefsMissing -exerciseSkip` | Missing | 01 | 131 |
| `-prefs01 -originEnglish -exerciseSkip` | 01 | 10 | 147 |
| `-prefs10 -replaySkip` | 10 | 11 | 179 |
| `-prefs11 -originEnglish -replaySkip` | 11 | 00 | 177 |
| `-prefs00` | 00 | 00 | 91 |

The baseline used the original SkipOwnership timing route with a temporary observer. Both scenes initially showed both checks on with both defaults false. Changing either toggle did not update the corresponding stored value. An unversioned reveal could be skipped with the default off. The new probe checks flag values, rendered checkmark alpha and pointer clicks on both live scene controls. It restores all four combinations without callbacks and verifies one event per click. Each process reads the previous process's saved flags. The selection event and text accept button are driven through their actual callbacks. No physical input or desktop capture is involved.

### Observations

- Natasha 35 (zh-Hans) and 36 (en) each presented three parts on one line. Manual completion marked the first and third. A system prompt advanced the second without credit. With Skip Unread off, starting at the fully displayed first part issued one prompt. The second part typed normally, retained the prefix, stayed visible with the continue prompt and left part three pending. The complete prefix plus second part measured 11 and 40 characters respectively. Turning Skip Unread on to pass part two and replaying with it off left that part unread. The same traces repeated after cold start. The four Natasha keys remained unchanged through both replays. The initial pair of processes left nine keys. The two cold replays added only B for each panel and the first answer for each locale, bringing the total to 15.
- First activation at a fresh opening, during typing, at a timed prefix and at its tail stayed manual. Replacing speech during a fast delay sent no stale prompt. Changing the preference during the delay prevented advancement. English Yuri 257, Tsumugi 277, Honda 8 and Natasha 27 and 28 refused Skip both while typing and at the wait. A changed in-memory edition of previously read speech stayed unknown. An old inline slot could not reuse the read identity of its visible text.
- Each locale also used in-memory `A{a}B` fixtures before a choice and a text request. After marking only A and interrupting B, each new process saw only A for that fixture. With the setting off, AB stayed intact at B without opening the panel. With it on, the panel opened and waited without changing the ledger bytes. Another replay with the setting off still stopped on B. A manual advance recorded B exactly once. After deliberate completion of both parts, all four combinations reached each panel without making a selection or entering text. The test submitted the actual panel buttons. With continuation enabled and unread skipping off, a previously read answer advanced to the unknown return while the identical-looking unread answer stayed manual. With continuation disabled both settings stopped after the selection. History review cancelled active Skip and returning did not restart it.
- Chinese Yuri 28 ends on verified speech. English 28 ends on an empty, uncredited speed reset. With unread skipping off, Chinese Skip reached `next()` and English required manual confirmation. Both then used the normal authored timer. With unread skipping on, the fast one-shot took 0.053 seconds in both languages. The following line returned to manual reading. The timing probe measured ordinary Auto delays of 3.000, 2.250, 1.501, 1.001 and 0.501 seconds. Both regular scripted quick-read schedules were 0.5 seconds at multiplier 1. The Skip control remained 0.050 seconds before and after.

### Regression record

The 12 regression runs passed 381/381 checks. The offline identity and map checks passed 37/37 and 30/30.

| Editor entry | Checks passed |
| --- | ---: |
| SkipOwnership | 11 |
| ReadCompletion | 55 |
| ReadCompletion cold | 9 |
| ReadingSources | 65 |
| AutoOwnership | 32 |
| PanelOwnership | 29 |
| HistoryOwnership | 21 |
| PromptInput | 18 |
| MenuInput | 17 |
| SessionReplacement | 22 |
| ProfileLifetime | 93 |
| ProfileLifetime cold | 9 |

The original SceneConfirm run stopped before Play because its hash-pinned P0 Yuri slot at cursor 218 was unavailable. The real slot did not match and was never copied. A separate temporary OpeningConfirm variant captured an inline slot at the first New Game wait, verified its bytes on each load and passed 30/30 checks. It exercised held Enter, overlapping Space, neutral release and a fresh press across New Game, in-game load and Home to load. All three routes used the opening transition from cursor 2 to 6. This leaves the historical cursor 218 fixture unverified in this batch.

Use the existing Editor test entry points in the same isolated setup. SkipOwnership explicitly enables fast unread passage for its unversioned timing control. Run ReadCompletion with a fresh ledger and empty fixture slot 74, then `-ledgerCold` on the same data. Use fresh test data for the configuration chain and the remaining profile fixtures. SessionReplacement used `-fixturePage8`. ProfileLifetime used `-fixturePage7`, then the same flag with `-verifyProfile`.

Two stale test expectations were corrected in isolation. The earlier completion fixture omitted the now-mapped Load2 row 5, and the first English quick probe assumed Yuri 28 ended on eligible speech. The corrected probes assert the actual source boundaries. The known Unity SearchDatabase exception and TestDialogueFile warning appeared outside the probes. No standalone build, physical input, uninterrupted full playthrough or human review ran. Verify the visible bilingual labels, pacing, focus recovery and held input on desktop before closing manual acceptance.

## Shared command contract at `06df63e` (2026-12-26 UTC)

### Consumer API

[CommandCatalog](../../Assets/_Main/Scripts/Core/Conmmands/CommandCatalog.cs) snapshots the registrations performed by [CommandManager](../../Assets/_Main/Scripts/Core/Conmmands/CommandManager.cs). The same extension methods build a private root for tools. The character extension attaches its two scopes to the supplied root. Rebuilding a catalog never calls a story handler or changes the active registry. Keep new registration methods free of scene side effects.

```csharp
var catalog = COMMANDS.CommandCatalog.Create();
var sprite = catalog.Find("character_sprite", "setSprite");
var commands = catalog.Project(resourcePath, physicalLineNumber, originalLine);
foreach (var call in commands)
{
    var flags = call.Issues;
    var fields = call.Definition?.Arguments;
    var values = call.Values;
}
```

Cache one catalog per inspection. Use `CommandManager.instance.Contracts` to include live registrations. Find uses an empty scope for global commands, exact scope keys and the registry's current-culture lowercase method lookup. Definitions expose registration spelling, scope, handler, coroutine shape, same-scope shared delegates, target policy, minimum input count, lookup start, ordered fields and stop metadata. Aliases describe shared handlers. Each registration remains independently addressable. For example global hide uses ShowAll, while actor hide uses Hide. The catalog does not add a new spelling for either one.

[CommandProjection](../../Assets/_Main/Scripts/Core/Conmmands/CommandProjection.cs) consumes a resource path including the locale suffix, one-based physical line number and unmodified line. Record each call's one-based ordinal, column and Raw length. NameColumn excludes the wait prefix. Token columns and lengths count UTF-16 code units including quotes. Retain the original line for separators and surrounding whitespace. These positions are local to this revision. They confer no read identity.

- Read the field type, default, aliases in precedence order, unit, range and lookup kind from `Arguments`. A null range or unit means unverified. Never infer a slider or clamp based on a sample value. Spacing, alignment and font codes reflect the existing DialogueSystem branches. A track selector returns an integer channel or a string key. A sprite speed suppresses the immediate lookup and forces a transition.
- Lookup values come from the real [CommandParameters](../../Assets/_Main/Scripts/Core/Conmmands/CommandParameters.cs) reader with optional source tracing. A supplied value links to its exact token and optional named flag. A missing value uses the handler fallback. Negative numbers, empty flags, duplicate flags, case and consumption order retain their legacy behavior. When a flag has no value, the source points at the flag itself. Preserve unused flags and the complete token list.
- Wait matches the parsed prefix or exact lowercase `wait`. The legacy waiter stops the latest active process on a prompt, which can be a different process. A conditional finalizer records a handler that can attach a termination callback. This does not promise that the callback is attached or safe, or that skipping settles the intended operation. The existing finalization and unload rules still apply.
- Treat issues as review data. A candidate receiver needs the actual cast, declaration order and type. Actor lists depend on live targets. Zero targets can short-circuit. The projection does not load assets or predict effects. Invalid direct values, unknown handlers, duplicate flags, discarded terminators, malformed fragments, session substitutions and opaque handlers must remain visible to the author. Keep their original text. Do not enable automatic rewriting, execution or translation mapping from this output.
- The raw suffix comes from DialogueParser before TagManager. Quoted commas still split under DL_COMMAND_DATA. A malformed or dynamic line supplies no trusted typed values. Non-command dialogue, assignments and logical blocks remain with their own parsers. The Workbench must retain enclosing branch context when presenting the per-line results. Internal issue flags are stable programmatic diagnostics for this version. Localize any Editor guidance into Chinese.

### Evidence

Unity 6000.3.8f1 hidden batch passed detached construction and a sample projection before Play Mode with no live manager. [HandlerContracts](../../Tests/Editor/HandlerContracts.cs) passed 38/38 through Main Menu and Game Scene, including the original 23 checks. [CommandCoverage](../../Tests/Editor/CommandCoverage.cs) passed 37/37. Offline parser, identity and map regressions passed 37/37 and 30/30. The first schema probe compared two null token references as a receiver. Correcting the comparison in the test exposed no runtime difference. The existing SearchDatabase indexing exception recurred outside the tests.

| Resource | Chinese commands | English commands | Waits per language |
| --- | ---: | ---: | ---: |
| Yuri | 199 | 200 | 11 |
| Tsumugi | 152 | 151 | 5 |
| Honda | 141 | 141 | 4 |
| Natasha | 220 | 219 | 10 |

The 148 physical Load2 rows yielded zero commands. Logical conditions stayed out of the command catalog. The two languages yielded 1,423 source rows, 1,419 typed rows, 4,837 lookup comparisons with zero differences, 60 waits, 12 discarded terminators and eight empty target lists. Tsumugi 333 in both languages and Chinese Natasha 63 remain unregistered. Chinese Natasha 292 still rejects repeated `-l`. The previous 3,716-row trace shape gained 15 policy checks for 3,731 rows. This is a comparison against recorded counts and the independent in-process oracle.

The existing projection oracle remains independent. It checks the new typed values, defaults, successful reads, flag order and token spans against the legacy reader and the original source-based expectation. The opening stayed at cursor 2. The tests do not run scanned story handlers. A separate dispatch regression covers live waiting, overlapping commands, termination and teardown.

### Limits before P5

No scheduling or Skip path consumes the projection. Keep unresolved content on the legacy runner. The three unknown calls, duplicate flag, truncated endings, uncertain actor targets, missing media and the previously observed Shot47 interruption fault remain open. The projection describes current behavior. Author decisions on intended aliases, corrections, numeric bounds and cancellation guarantees still require explicit evidence. No desktop, standalone or complete story acceptance ran.
