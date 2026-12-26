# Bilingual Yuri traversal

## Scope and controls

This opt-in trial starts with Main Menu → New Game and runs the whole Yuri edition, its authored Load and the first two Tsumugi prompts. It exercises the real DialogueSystem, speaker and text presenters, legacy handlers, history, auto reader and profile reader. StoryRunner writes the conversation position and records the next instruction. It owns waited commands and retains the original image and fade handles for asynchronous clears. Fast-forward or replacement retires those images only. It only lets the current step consume completion. Raw command names, argument tokens and wait flags must agree with the live parser and catalog before the first effect in each window. Unverified editions and unhandled line shapes stop with a source diagnostic. There is no mid-line fallback.

The trial preserves the legacy handler results for unused flags, empty targets, parser-discarded terminators and actor names requiring live resolution on the four pinned resource hashes only. It does not reinterpret those constructs. The test leaves at Tsumugi 5.1, replaces the old session and verifies the retired token and scheduler cannot carry over. An uninterrupted trial can complete that last wait, then stops. Revert by starting a fresh session without the flag. Real saves continue to use their original reader.

The Editor and a special standalone compile share the same runner and command scheduler. The standalone experiment requires `GOLDFISH_ROUTE_TRIAL`, a private product beginning with `GoldfishP8`, company `P0Isolation`, batch mode, the exact `-goldfishYuriRoute` argument and a new game from Main Menu. Do not define this symbol in project settings. The Editor test requires an isolated `GoldfishP6a` product. The normal player lacks the trial entry. The P6 state and P7 candidate adapters are still Editor-only. This traversal checks live presentation, not replacement of a full-route snapshot.

## Repeat from an isolated copy

1. Use a disposable project without Git metadata and the same package lock and Unity 6000.3.8f1. Start from an empty private profile. Keep the nine raw editions identical to the map and record the exact map bytes. For a Windows build run [the export gate](P8WindowsEvidence.md#exact-windows-input-gate) before Unity. Never reuse an Editor observation as evidence of a different map version.
2. Copy the P7 test partials and [YuriJourney.cs](Editor/YuriJourney.cs) from Tests/Editor to the disposable Assets root. The trial driver is excluded from live Assets. With Unity closed run `pwsh -NoProfile -File Tests/ResumeProbes.ps1 -Project <copy> -YuriRoute` from the matching worktree. That script checks entire file contents and adds six passive trace sites and two private path substitutions. Do not combine these calls with the P7 observation sites.
3. Run separate hidden processes with `-batchmode -nographics -noaudio -job-worker-count 1 -projectPath <copy> -executeMethod YuriJourney.Begin -logFile <fresh-log> -p8Profile <fresh-32-hex-guid>`. Omit `-quit`. Use `-p8English` for English. For each language, run once without the route flag and once with `-goldfishYuriRoute`. Never reuse a profile. Add `-p8Rapid` for fast reveals through the final speaker exchanges. At the registered Yuri prompt this mode also issues same-frame speaker requests for Asako and Yuri and verifies that the prompt token does not move. The speakers unregister before Tsumugi. A test at the later wait failed this precondition and was relocated. Without it the typewriter completes naturally at Chinese 427–441 and English 429–443. The tests invoke real menu and dialogue methods, accelerate game time and complete most text through TextArchitect. They simulate focus on the test scene only. They do not exercise physical devices, visible rendering or audible playback.
4. For each language run `pwsh -NoProfile -File Tests/CompareYuriJourney.ps1 -Legacy <old-log> -Runner <new-log> -Locale zh-Hans` or use `en`. Inspect the runtime errors, warnings and motion records independently. After closing the Editor run the same probe command with `-Remove` and check the four source files against the working tree.
5. Compare the exact ordered calls and argument digests, presented text, confirmation text and visible name digests, history counts, transition, six stage samples and final profile digest. Do not sort the event list. The log contains digests instead of copied story text. A steady sample requires the same prompt throughout observation, no pending speaker or mouth delays and no active actor or sprite transitions, layer counts settled, texture identity matching Resources and active track gain at its cap. The test user remains at that prompt while sampling. Story playback adds no waits for evidence.

## Outstanding routes

Yuri has no choices, text input or video. The separate P5 branch, P6 video and P7 restore checks are independent evidence. Tsumugi 331 and 333, Natasha 63 and Chinese Natasha 292 still require the [legacy contract](../Docs/Development/LegacyContracts.md). Preserve the unregistered calls, original actor spelling and duplicate flags pending author decisions. Verify sustained channel 1 separately from transient sound effects at the Honda to Natasha boundary. No chapter after the Tsumugi intro, ending, old-save conversion, foreground input, pacing, mix or visual approval follows from this check.

## Evidence boundaries

An early 24-frame sample missed images held on the transition material and observed partially faded actors. A second pass (`journey*3.log`) checked both texture bindings and layer opacity. On rapid input, both versions showed Shot25 and the same dialogue but the legacy run retained Asako's highlight where the runner highlighted Yuri. The legacy speaker coroutine can defer a change by 0.1 seconds and keep a random mouth timer for one to two seconds. A quiet layer alone cannot prove these tasks have ended. Counting the lifetime of entire parent iterators also timed out at English 215 when other speaker coroutines were superseded. The final controlled pass counts both kinds of armed delays and checks active color and sprite changes and also samples the preceding Asako prompt. Another Chinese rapid pair (5) differed at Asako 438 only, where the legacy run still highlighted Yuri. The trial now checks the latest request again after the speaker delay and the highlight operation. An older mouth timer cannot clear a newer animation on the same actor. The ordinary scheduler remains unchanged. The test does not discard mouth or highlight differences. It logs the first actionable actor flags, root alpha and audio gain separately from the settled state. Different frame counts, random expression durations and starting alphas are not a pixel or timing comparison.

Before retaining panel clear handles, one English runner process logged a late fade-out destruction at `GraphicObject.Destory` after Tsumugi 4. The older path also logs access to a destroyed RawImage during fade-in. A missing CanvasGroup in DOTween and missing U+FFFD glyphs in English are separate diagnostics. Keep the raw editions intact. See the P4 replacement findings for English source lines 127, 168, 253 and 273. Unity's startup SearchDatabase exception occurs before the runtime observer.

An offline Roslyn check compiled 146 runtime sources twice with the installed Unity references and editor symbols removed. Assembly metadata contained VNGameSave in both, StoryRunner and YuriRouteRequested only in the trial, no StageState or ResumeCandidate and no UnityEditor assembly references. This is a symbol and dependency check. It does not establish build stripping behavior or Windows startup. A new Windows export includes the additional ConversationManager.Yuri.cs source and needs a new manifest. The historical P8WindowsEvidence.ps1 script expects its own original source count.

## Integrated gate on 2026-12-26 UTC

Four private process logs are numbered 8. Each pair ran from Main Menu with the normal typewriter during the final speaker exchanges. Each language reached Tsumugi 3.1 then 5.1 exactly once. The route exercised the waited command at 4, history back and forward at 7, Auto at 9, Skip Unread at 11, scripted next at 29 and repeated same-frame confirmations. No slot was created during traversal.

| Edition | Ordered observations | Commands | Text segments | Confirmations | SHA-256 prefix of ordered lines | Ledger prefix |
| --- | ---: | ---: | ---: | ---: | --- | --- |
| zh-Hans | 665 | 202 | 281 | 174 | `9B307051FA63DC4A` | `237A31B958D9F734` |
| en | 666 | 203 | 281 | 174 | `523CB6563830B69A` | `C5D61EB9FA4A40DA` |

Use UTF-8 observation lines joined with LF and no final LF. The six samples cover Shot19, Honda, Asako, Yuri's return, Asako before Shot25 and Yuri with Shot25. At the first actionable 365.2/367.2, Asako and Yuri were still fading in, and channel 1 was below its gain cap. The trial measured Asako/Yuri at 0.575/0.642 in Chinese and 0.436/0.495 in English. Channel 1 was 0.034/1 and 0.023/1. Both actors reached alpha 1 without reversing. HondaL remained hidden and the looping Asako and Yuri track reached its cap. No time, gain or frame threshold is used to manufacture a matching picture. A different starting point in the fade is not a restored steady state.

The main sample pairs used the same private configuration and distinct profile roots. Raw read ledgers and backups matched per language. The control errors were destroyed RawImage accesses. Each English run logged 56 glyph and 56 atlas messages in addition to a DOTween CanvasGroup warning. The independently tracked menu issue predates the first dialogue.

The two additional rapid runs (7) retained the correct speaker at Chinese 438 and 441 and English 440 and 443. At first actionable 441/443, all three highlight flags could still be false. At natural settlement only Yuri was highlighted. The same-frame Asako then Yuri burst while already at the Yuri prompt passed without moving the cursor. These runs also matched all 665 and 666 observations against the corresponding controls (8), with zero runtime errors. The two normal trial runs passed 493 and 494 checks. Rapid runs passed 495 and 496. Control counts vary because the old cursor visits blank lines.

## Legacy rollback

Use the same guarded private paths, [YuriRollback.cs](Editor/YuriRollback.cs) and `-executeMethod YuriRollback.Begin` with a new profile for each run. With and without `-goldfishYuriRoute`, both `rollbackNormal1.log` and `rollbackRun1.log` passed 12 checks and reported zero runtime errors. The probe writes test-only legacy data via FileManager in private slots 79 and 80. It uses no screenshots, original player files or P7 container. This checks VNGameSave.Load. The slot thumbnail UI has a separate gate.

An out-of-range first cursor kept the live file, prompt and owner. In the normal launch, Route and Trial were both absent. In the trial, only Route owned commands on the original Chinese resource. Loading the valid legacy fixture retired the runner, its token and the scheduler. Route and Trial were absent, the old queue lacked source identity, and seen-only skipping remained unavailable. Two same-frame Next requests reached line 7 from 3, with both fixture files byte-identical. This is one in-game legacy shape per cold Editor start. It does not imply general cross-version migration or lossless restoration.

## Opt-in through Tsumugi

Use the same isolated copy and probes. Supply `-p8ThroughTsumugi` to both processes in each language. Add `-goldfishYuriRoute` only to the runner. Keep a different new `-p8Profile` for every process. Use `Tests/CompareYuriJourney.ps1 -ThroughTsumugi -Locale zh-Hans -Legacy <legacy.log> -Runner <runner.log>` or `-Locale en`. Without the extra switch the original endpoint stays Tsumugi 5. No chapter skip, edited script, injected Load or starting cursor is used.

After Tsumugi 5 the original runner trial would have had next index 5. The expanded route checks next index 7, skipping the two blank lines to physical row 8. Tsumugi 331 names an absent `Honda Mon`. Row 333 calls an unregistered `Honda Yuuichiro`. The legacy process logs these two errors. The runner consumes each as a separate unavailable command with a source warning. It never redirects the receiver, calls Hide on another actor or invents a completed effect. The command trace counts these two recorded rejections at their actual positions. It does not count them as successful dispatches. The comparator requires each diagnostic once in order and rejects other legacy errors.

The combined route reaches Honda 3 and 5 with two chapter exits. Four additional observations check the bound textures of Tsumugi 3 and 5 (Shot00 and Shot01) and Honda 3 and 5 (Shot923), continued absence of Mon and zero root opacity on Yuuichiro and Mom. The menu, history, skip, Auto, fast-forward, original six stage samples and retirement checks still run. The 354 authored calls, 400 presented segments and 270 prompt waits in each language include the opening samples of Honda. No choice or text input appears in these authored chapters.

## Four-chapter ending and sparse history

Add `-p8FullDemo -p8ReviewGaps` in place of `-p8ThroughTsumugi`. Use a hidden Unity 6000.3.8f1 Editor with `-batchmode -force-d3d11 -noaudio -job-worker-count 1`, the same isolated copy and observation sites, and a fresh 32-hex `-p8Profile` per process. Use `-p8English` for English. Run one new game without the runner flag and one with `-goldfishYuriRoute` in each language. The full switch alone does not activate the runner. Compare the corresponding original logs in order.

```powershell
pwsh -NoProfile -File Tests/CompareYuriJourney.ps1 -FullDemo -ReviewGaps -Locale zh-Hans -Legacy $zhControl -Runner $zhTrial
pwsh -NoProfile -File Tests/CompareYuriJourney.ps1 -FullDemo -ReviewGaps -Locale en -Legacy $enControl -Runner $enTrial
```

The journey continues through the real Honda → Natasha Load, all five manual append boundaries, the localized ending confirmation and its Home button. The driver simulates clicks, accelerates typing and uses an 8× clock. It samples actual bound Shot48 at N12/13/15, channel 1 at N64/73, independently observed Natasha cue starts and the video before and after replacement. At the video prompt the simulated reader stays until a nonzero frame decodes with the correct target and muted source. No runtime wait was added. The prompt trace includes the scripted quick line at Yuri 30. The independent QA control at `49e3f40` counts manual waits only.

The gap checks use 100 actual history objects. In Chinese, H163 → H160 → H163 → H164 checks Shot43 at depth 1. In English, N13 → N12 → N13 → N15 checks Shot48 at depth 0. Depth 20 must remain empty. Review and return preserve the prompt token and history references. The new input appends exactly one live record, leaving the previous 99 objects in order. This covers live navigation. No original save is loaded or rewritten.

The nine prior command errors are explicit compatibility decisions for this diagnostic route only. T331 and T333 are described above. Chinese N63 leaves the current song in place. Chinese N292 rejects a repeated layer flag and preserves the active video. English N30, N119 and N326 each reference an unavailable sound. Each rejected command consumes one step, emits a source warning and starts no media. The English N63 stop, N289 Shot74 and both languages' N62 cue remain ordinary commands. Neither script text nor intended future authoring is inferred from these samples.

## Live legacy save across a language boundary

For the separate old-format check, run the same fresh private D3D11 Editor setup with `-p8FullDemo -p8English -p8LegacyLocale` and no runner switch. Use a new `-p8Profile`. The test plays from Main Menu, writes a real inline English H351.2 through VNGameSave.Save in private slot 78, and reopens the identical bytes twice through MainMenu.LoadGame. The first load leaves the serialized Chinese menu default in place. The second uses the actual English selector. This is a route test, not a recommendation for language policy.

On `ba8879d`, `hondaInlineEn1.log` (SHA-256 prefix 598A2A317136) passed 1,538 checks and reached both N12.1 prompts. The two original Tsumugi errors occurred before saving. There were no additional errors during load. The encrypted record was 326,177 bytes (SHA-256 prefix 17804B2F5BA3) and stayed byte-identical after both loads and transitions. The separate JPEG is not evidence of preview validity.

| Menu on load | Inline H351.2 text SHA-256 prefix | History | Next source after H366 | N12.1 text SHA-256 prefix |
| --- | --- | ---: | --- | --- |
| zh-Hans | F2236A5C0FC7 | 100 | Natasha Dream DEMO, 3D40C88511DB | BD1046AEF9B6 |
| en | F2236A5C0FC7 | 100 | Natasha Dream DEMO_eng, 96FE5D454C26 | 9DAF68AD8208 |

Both loaded queues lacked source identity. Neither adopted StoryRunner. A fresh confirm reached the real Shot48 under the selected locale. The old record identifies neither a unique translation nor a continuity policy. No conversion, locale override, text replacement or read credit was added.

The matched post-repair controls `demoLegacyZh3.log` and `demoLegacyEn3.log` also passed `-FullDemo -ReviewGaps` comparisons against their trial peers at 2,093 and 2,092 observations. Both owners passed the sparse history checks and released the video target. For each language, the two controls and the trial produced identical ledger and backup bytes (Chinese C72C2349 / 8F2A2099, English F7206C6F / 9ECFF793).
