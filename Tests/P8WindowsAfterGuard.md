# Windows trial after the route write guard

**Pin** `f264a5cb8f4b72768de2a406d08046b65c7fb927`. Core and Develop agreed on this revision before launch. The baseline comparison in [P8FullDemo.md](P8FullDemo.md) used 0f5045a, before the reveal teardown and legacy slot guards. This later build also includes the Editor opening restore source, guarded by UNITY_EDITOR. The separate preview and preference write candidates are absent.

The actual Windows x64 trial matched 2,093 ordered observations in Chinese and 2,092 in English. The two runner journeys each reported zero errors. The legacy journeys still reported four and five errors respectively. This comparison preserves those known differences. It is not a clean legacy run or approval to change the default.

## Exact inputs and launch

Follow [the original export and instrumented build procedure](P8FullDemo.md) with the pin above, Unity 6000.3.8f1 and a new P0Isolation identity beginning with GoldfishP8Route. Never use an existing project, profile or slot. Use the command-level CRLF settings and [P8SourceInputs.ps1](P8SourceInputs.ps1) as before. The evidence below used product GoldfishP8RouteF264Q0916.

1. Validate the 2,294 regular archive members against the Git tree excluding Appdata and gameData and their metas. Check all nine dialogue editions and exact mapping bytes. Save the original 247 rows including 235 scripts to `pristine.csv` with PowerShell 7.4+ Export-Csv. Retain a separate copy of the exact probe scripts and unmodified Core sources. Windows displayed Tsumugi in place of tsumugi for both the directory meta and Images.meta after import. The Git blobs with command-local conversion matched `d8f4c2626723b8365465fded1812f2cfd65f203c` and `513c08330dd6c9b325a612957b26b65ebde4b9f7`.
2. Copy only the three original trial helpers. Apply ResumeProbes.ps1 from this pin to the disposable project with -YuriRoute -PlayerRoute. The resulting changes were 11 sites in six files and the three helpers. Save the 250-row inventory to `inputs.csv`. Compare the full input list again just before Unity runs. The extra script is OpeningResume.cs. No component, scene, shader setting or dialogue was modified for this test.
3. Build once in a hidden batch Editor with -nographics, then run the standalone processes using real Direct3D 11 with -batchmode, -force-d3d11, -noaudio and hidden window style. Use the same build-result.json schema as the original check. Use the new explicit -AfterSlotGuard switch on the checks and launcher. The old pin remains the default for earlier evidence. The launch script rechecks the validated binary hashes before each start and creates a different empty profile for each process. Do not rerun against an occupied directory.

```powershell
# On a new verified build only
./Tests/P8DemoPlayerEvidence.ps1 -Root $root -AfterSlotGuard | Set-Content "$root/verified.json"
foreach ($locale in 'zh-Hans','en') {
    foreach ($owner in 'runner','legacy') {
        ./Tests/P8DemoLaunch.ps1 -Root $root -Locale $locale -Owner $owner -AfterSlotGuard
    }
}
# This final check is read-only and can also be re-run against retained output.
./Tests/P8DemoPlayerEvidence.ps1 -Root $root -AfterSlotGuard -IncludeJourneys
```

The inventory and IL checks are deliberately specific to this pin and compiler. The script inspects the compiled and packaged Assembly-CSharp without loading either one. It resolves VNManager.get_Session and GameSession.Route by token and checks that VNGameSave.get_LegacyWritesAllowed rejects a route. It verifies the early return before mutation in VNGameSave.Save and SaveLoadSlot.Save, Delete, OnConfirmSave and OnConfirmDelete. Offline controls on the 1f2e036 compiler inputs accepted the route-enabled assembly and rejected a default build whose getter always permits the legacy path. This establishes compiled wiring. See [the separate Editor slot checks](RouteSlotTrial.md) for actual save attempts. This Windows probe did not write or restore a slot.

## Windows observations

A single successful 431.24-second build reported 2,122,422,585 bytes. Addressables took 16.494 seconds. All nine bundles, both scenes, catalog `fbb379b58e91eec30a4c1efa2c14b84f` and 153 managed DLLs were checked. No managed reference to an Editor assembly was found. No OpeningResume, ResumeCapture or stage presenter activation type was in the player. All four launches used the same verified executable, assembly and content. All reported the RTX 2080 Ti. No main window handle was observed at 100 ms polling intervals.

| Locale | Session owner | Seconds | Commands | Text segments | Prompts | Errors | Warnings | Exit |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| zh-Hans | runner | 51.80 | 712 | 790 | 560 | 0 | 5 | 0 |
| zh-Hans | legacy | 47.50 | 712 | 790 | 560 | 4 | 1 | 0 |
| en | runner | 63.39 | 711 | 792 | 561 | 0 | 354 | 0 |
| en | legacy | 51.60 | 711 | 792 | 561 | 5 | 349 | 0 |

- Both owners reached the ending, confirmed Home and opened another game with the selected owner. The restart was Chinese in all four cases. Confirm advanced 3 to 7 with one history entry. Review returned to the live position at Honda 163 or Natasha 13 and retained 99 entries on the next append.
- Each run checked a prepared 3840 × 2160 muted ShotVedio01, positive decoded frame and live material binding. Chinese retained the video at 297. English showed Shot74 at 294. The target was released by Shot77 at 307 or 304. Each log retained one color primaries fallback warning. The probe did not assess color accuracy or final visible composition.
- Profiles were distinct and all four save directories stayed empty. The read ledger and its backup matched byte-for-byte between owners within each language.
- Legacy still failed on Tsumugi 331 and 333 in both languages. Chinese additionally hit the unsupported stop and duplicate -l at Natasha 63 and 292. English had three missing cue references at 30, 119 and 326. The runner reported those same omissions as diagnostics. The ordered comparison checks those exact legacy failures. Each English log also had 174 U+FFFD messages and 174 atlas messages. Each log had pre-existing missing-script diagnostics during scene entry and restart. The table reports probe counts during the observation window.
- No physical controls, audible mix, normal-speed pacing, final visible appearance, P7 Windows save activation or shipping build without probes were tested. Keep the default legacy route.

## Retained evidence

The original disposable build root was `C:\Users\10534\AppData\Local\Temp\Goldfish-P8-F264-0916`. A separate evidence copy under `G:\Inan\InanProject\Goldfish-P8-F264-0916` contains 15 files plus hashes.csv, including both input inventories, original build and player logs, process manifest, response file, profile digests, probe reference archive and reports. It contains no user saves. The runtime and executable remain in the disposable root.

| Artifact | SHA-256 |
| --- | --- |
| source.tar | `12BD2674A048A872F05DF63B064D6BBEB3B632D70CF8D184A01FA1B382B14CAD` |
| pristine.csv | `CCA51CAC3472F142E203A10FCC7224EB1701B85EE9265ECCB04D251CE3ADB3EC` |
| inputs.csv | `D01F845BE07C66C2B06941FF7D8C8E78BA546E4ED11C03EAFE74465680A18CA3` |
| build.log | `67FEF0B310F2644E93310A20413683B9D41324B3888F5E1563BCB1AB16A0853D` |
| Route.exe | `F61ED9E47D8B8211C7BCC4E6601516B1297473775C4AC3FD61D49754C78E8A3A` |
| Assembly-CSharp.dll | `CCB4015FD242D07CD55DF458DE257CE78B0DD2DF8612A644F950423C66298E84` |
| journeys.json | `7B3CC55123C61FCFBC8B5A2249105A36B2D2E74A28AC57AB3A2DB2D3CA2347EB` |
| hashes.csv | `5C6A54F7A12712B6E38F38ADE78E7249C6D56357401481773CEF5FA632FBFD15` |
